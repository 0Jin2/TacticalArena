using BackEnd;
using BackEnd.Tcp;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// ─────────────────────────────────────────────────────────────────────────────
// BACKEND_MATCH (파티 부분) : 뒤끝 매치 "대기방"을 파티로 쓴다.
//
//  파티가 돌아가는 순서
//   1) 로비에 들어오면 매칭 서버에 미리 접속해 둔다. (접속해 있어야 다른 유저의 초대를 받을 수 있음)
//   2) 초대하기 : 대기방이 없으면 만들고(내가 파티장), 닉네임으로 초대를 보낸다. (Backend.Match.InviteUser)
//   3) 초대 받기 : 초대 팝업(PartyInviteReceivedUI)이 뜬다. 수락하면 그 대기방에 들어간다.
//                  설정 > 파티 초대 받기가 꺼져 있으면 자동으로 거절한다.
//   4) 같이 매칭 : 파티장이 [플레이]를 누르면 대기방 전체가 한 팀으로 매칭된다. 파티원은 파티장을 따라간다.
//   5) 경기 후   : 로비에 돌아오면 파티장이 방을 다시 만들고 같은 파티원을 다시 초대한다. (파티원은 자동 수락)
//
//  알아 둘 점 (뒤끝 매치 규칙)
//   - 매칭 신청은 파티장(방을 만든 사람)만 할 수 있다.
//   - 2명 이상이면 "팀전(TeamOnTeam)" 매치 카드만 신청할 수 있고, 파티 인원은 한 팀 인원 이하여야 한다.
//   - 매칭 중에는 대기방을 나갈 수 없다.
//
//  배치: 따로 붙일 필요 없음. 로비의 BACKEND_MATCH 오브젝트에 이미 붙어 있는 스크립트의 일부입니다.
// ─────────────────────────────────────────────────────────────────────────────

public partial class BACKEND_MATCH
{
    [Header("파티 (대기방 초대)")]
    [Tooltip("파티 최대 인원 (로비 파티 창의 칸 수와 맞추기)")]
    [SerializeField] private int partyMaxSize = 4;
    [Tooltip("경기 후 로비에서 파티원을 다시 모을 때 기다리는 최대 시간(초)")]
    [SerializeField] private float partyRestoreWaitSeconds = 90f;
    [Tooltip("경기 후 아직 안 돌아온 파티원에게 초대를 다시 보내는 간격(초)")]
    [SerializeField] private float partyReinviteIntervalSeconds = 4f;
    [Tooltip("로비에서 매칭 서버 접속이 끊겼을 때 다시 접속을 시도하는 간격(초)")]
    [SerializeField] private float lobbyReconnectSeconds = 5f;
    [SerializeField] private string partyLobbySceneName = "LobbyPage";
    [SerializeField] private string partyLoginSceneName = "LoginPage";

    /// <summary>파티원 한 명</summary>
    public class PartyMember
    {
        public string Nickname;
        public bool IsHost;
    }

    /// <summary>받은 파티 초대</summary>
    public class PartyInvite
    {
        public SessionId RoomId;
        public string RoomToken;
        public string HostNickname;
    }

    /// <summary>파티 인원/파티장이 바뀌면 알림 (파티 창이 다시 그린다)</summary>
    public static event Action PartyChanged;
    /// <summary>초대 결과 (닉네임, 성공 여부, 안내 문구) - 초대 창이 안내 문구로 보여 준다</summary>
    public static event Action<string, bool, string> PartyInviteResult;

    private const string PartyMsgPrefix = "TAA|";            // 대기방 채팅으로 보내는 파티 신호 머리말
    private const string PartyMsgStart = "TAA|START|";       // 파티장이 매칭 시작 (+ 모드)
    private const string PartyMsgCancel = "TAA|CANCEL";      // 파티장이 매칭 취소
    private const string PartyMsgRankReady = "TAA|RANKREADY|"; // 파티원이 랭크 조건 충족 여부를 알림 (+ Y/N)
    private readonly Dictionary<string, bool> partyRankReady = new Dictionary<string, bool>();   // 닉네임 → 충족 여부
    private const string PartyMsgEntryAsk = "TAA|ENTRYASK|";   // 파티장이 입장 서버 확인을 요청 (+ 모드)
    private const string PartyMsgEntry = "TAA|ENTRY|";          // 파티원의 서버 확인 결과 (+ Y/N)
    private readonly Dictionary<string, bool> partyEntry = new Dictionary<string, bool>();       // 닉네임 → 입장 가능

    private readonly List<PartyMember> partyMembers = new List<PartyMember>();
    private string partyHostNickname;          // 지금 대기방의 파티장 닉네임
    private bool partyMemberMatching;          // 파티원: 파티장이 시작한 매칭을 따라가는 중
    private string partyMemberModeHint;        // 파티장이 알려 준 모드 (CLASSIC / ARCADE / RANK)
    private bool partyInLobby;
    private bool partySceneDirty = true;
    private float nextLobbyConnectAt;
    private float partyKeepRoomUntil;          // 초대를 보낸 직후에는 아직 혼자여도 방을 유지
    private string acceptingFromHost;          // 수락한 초대의 파티장 (방에 들어가면 파티장으로 기록)
    private PartyInvite pendingPartyInvite;    // 팝업에 띄운 초대

    private readonly Queue<string> partyInvitesWaitingForRoom = new Queue<string>();   // 방이 만들어지면 보낼 초대
    private readonly Queue<string> partyInvitesInFlight = new Queue<string>();         // 보낸 순서대로 결과가 온다
    private readonly HashSet<string> silentPartyInvites = new HashSet<string>();       // 결과 안내를 띄우지 않는 초대 (다시 모으기)

    // 경기 후 파티 다시 모으기
    private bool partyWasInLastMatch;
    private bool restorePending;
    private bool restoreDeadlineSet;
    private float restoreDeadline;
    private float nextRestoreInviteAt;
    private string restoreHostNickname;
    private readonly List<string> restoreMemberNicknames = new List<string>();

    // 파티원이 매칭 카드를 찾을 수 있게 저장해 둔 매치 카드 목록
    private readonly List<MatchCardInfo> cachedMatchCards = new List<MatchCardInfo>();
    private bool matchCardsLoading;

    // ── 밖에서 읽는 값 ─────────────────────────────────────────────────────

    /// <summary>파티 초대를 주고받을 수 있는 상태인가 (매칭 서버 접속됨)</summary>
    public bool IsPartyConnected => matchServerAuthenticated;
    /// <summary>다른 사람과 같은 대기방(파티)에 있는가</summary>
    public bool IsInParty => waitingRoomCreated && partyMembers.Count >= 2;
    /// <summary>다른 사람이 파티장인 파티에 들어가 있는가</summary>
    public bool IsPartyMember => waitingRoomCreated && !string.IsNullOrEmpty(partyHostNickname) && !SameNick(partyHostNickname, MyNickname);
    /// <summary>매칭 중이거나 게임에 들어가는 중인가 (이때는 초대/나가기 불가)</summary>
    public bool IsPartyBusy => isMatchSearchActive || enteringGame || matchRequestSent;
    public int PartyMaxSize => Mathf.Max(1, partyMaxSize);
    public IReadOnlyList<PartyMember> PartyMembers => partyMembers;
    public string PartyHostNickname => partyHostNickname;
    public PartyInvite PendingPartyInvite => pendingPartyInvite;

    private int PartySizeForDisplay => waitingRoomCreated ? Mathf.Max(1, partyMembers.Count) : 1;
    private bool PartyWasInLastMatch => partyWasInLastMatch;
    private string PartyIdlePlayLabel => IsPartyMember ? "파티장 대기" : "플레이";

    // 파티방은 매칭을 취소/실패해도 남겨 둔다. 혼자 쓰던 방만 나간다.
    private bool PartyKeepsRoom => waitingRoomCreated &&
        (partyMembers.Count >= 2 || IsPartyMember || Time.unscaledTime < partyKeepRoomUntil || restorePending);

    public static string MyNickname
    {
        get
        {
            string nickname = null;
            try { if (Backend.IsInitialized) nickname = Backend.UserNickName; }
            catch (Exception) { nickname = null; }
            if (string.IsNullOrEmpty(nickname)) nickname = GPGS_BACKEND.MyNickname;
            return nickname ?? string.Empty;
        }
    }

    private static bool SameNick(string a, string b)
    {
        return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.Ordinal);
    }

    private bool HasPartyMember(string nickname)
    {
        foreach (var member in partyMembers)
            if (SameNick(member.Nickname, nickname)) return true;
        return false;
    }

    // ── 시작 / 끝 ──────────────────────────────────────────────────────────

    private void PartyAwake()
    {
        SceneManager.sceneLoaded -= PartyOnSceneLoaded;
        SceneManager.sceneLoaded += PartyOnSceneLoaded;
        partySceneDirty = true;
    }

    private void PartyOnDestroy()
    {
        SceneManager.sceneLoaded -= PartyOnSceneLoaded;
    }

    private void PartyOnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        partySceneDirty = true;   // 다음 Update 에서 로비 진입/이탈을 확인한다
    }

    private void RegisterPartyEvents()
    {
        Backend.Match.OnMatchMakingRoomInvite -= HandlePartyInviteSent;
        Backend.Match.OnMatchMakingRoomInvite += HandlePartyInviteSent;
        Backend.Match.OnMatchMakingRoomSomeoneInvited -= HandlePartyInvited;
        Backend.Match.OnMatchMakingRoomSomeoneInvited += HandlePartyInvited;
        Backend.Match.OnMatchMakingRoomInviteResponse -= HandlePartyInviteAnswered;
        Backend.Match.OnMatchMakingRoomInviteResponse += HandlePartyInviteAnswered;
        Backend.Match.OnMatchMakingRoomUserList -= HandlePartyUserList;
        Backend.Match.OnMatchMakingRoomUserList += HandlePartyUserList;
        Backend.Match.OnMatchMakingRoomJoin -= HandlePartyUserJoined;
        Backend.Match.OnMatchMakingRoomJoin += HandlePartyUserJoined;
        Backend.Match.OnMatchMakingRoomLeave -= HandlePartyUserLeft;
        Backend.Match.OnMatchMakingRoomLeave += HandlePartyUserLeft;
        Backend.Match.OnMatchMakingRoomDestory -= HandlePartyRoomDestroyed;
        Backend.Match.OnMatchMakingRoomDestory += HandlePartyRoomDestroyed;
        Backend.Match.OnMatchMakingRoomChat -= HandlePartyRoomChat;
        Backend.Match.OnMatchMakingRoomChat += HandlePartyRoomChat;
        Debug.Log("[BACKEND_MATCH] Party (waiting-room invite) events registered.");
    }

    // ── 매 프레임 ──────────────────────────────────────────────────────────

    private void PartyUpdate()
    {
        if (partySceneDirty)
        {
            partySceneDirty = false;
            string sceneName = SceneManager.GetActiveScene().name;
            bool lobby = sceneName == partyLobbySceneName;
            if (lobby && !partyInLobby) { partyInLobby = true; PartyOnLobbyEntered(); }
            else if (!lobby && partyInLobby) { partyInLobby = false; PartyOnLobbyLeft(sceneName); }
            else if (!lobby && sceneName == partyLoginSceneName) PartyDisconnectAll();
        }

        if (!partyInLobby) return;
        float now = Time.unscaledTime;

        // 1) 로비에 있는 동안 매칭 서버 접속 유지 (파티 초대를 받으려면 필요)
        if (isAuthenticated && !matchServerAuthenticated && !matchServerSocketRequested &&
            !isMatchSearchActive && !enteringGame && now >= nextLobbyConnectAt)
        {
            nextLobbyConnectAt = now + Mathf.Max(1f, lobbyReconnectSeconds);
            ConnectLobbyMatchServer();
        }

        // 2) 경기 후 파티 다시 모으기
        if (restorePending) UpdatePartyRestore(now);
    }

    private void ConnectLobbyMatchServer()
    {
        try
        {
            ErrorInfo errorInfo;
            bool accepted = Backend.Match.JoinMatchMakingServer(out errorInfo);
            if (!accepted)
            {
                Debug.LogWarning("[BACKEND_MATCH] Lobby match-server connection request failed: " + (errorInfo != null ? errorInfo.Reason : ""));
                return;
            }
            matchServerSocketRequested = true;
            pollMatchEvents = true;
            Debug.Log("[BACKEND_MATCH] Connecting to the match server for the lobby (party invites).");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] Lobby match-server connection exception: " + exception.Message);
        }
    }

    // ── 로비 들어옴 / 나감 ─────────────────────────────────────────────────

    private void PartyOnLobbyEntered()
    {
        Debug.Log("[BACKEND_MATCH] Lobby entered.");
        if (!isAuthenticated) BeginBackendInitialization();   // 로그아웃 후 다시 로그인한 경우

        // 경기를 마치고 돌아왔다: 지난 매칭 상태를 정리해야 [플레이]를 다시 누를 수 있다.
        if (enteringGame || gameStartHandled || sceneLoadCommitted) ResetAfterGame();

        if (restorePending)
        {
            restoreDeadlineSet = true;
            restoreDeadline = Time.unscaledTime + Mathf.Max(10f, partyRestoreWaitSeconds);
            nextRestoreInviteAt = 0f;
        }

        nextLobbyConnectAt = 0f;   // 바로 접속 시도
        if (matchServerAuthenticated) LoadMatchCardsIfNeeded();
        RaisePartyChanged();
    }

    private void PartyOnLobbyLeft(string sceneName)
    {
        // 로그인 화면으로 갔다 = 로그아웃 / 회원 탈퇴 → 파티와 매칭 서버 접속을 모두 정리
        if (sceneName == partyLoginSceneName) PartyDisconnectAll();
        ClosePendingPartyInvite(true);
    }

    private void PartyDisconnectAll()
    {
        Debug.Log("[BACKEND_MATCH] Left to the login scene. Clearing the party and the match-server connection.");
        EndPartyRestore();
        ClosePendingPartyInvite(true);
        try { if (waitingRoomCreated) Backend.Match.LeaveMatchRoom(); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] LeaveMatchRoom exception: " + exception.Message); }
        try { if (matchServerAuthenticated || matchServerSocketRequested) Backend.Match.LeaveMatchMakingServer(); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] LeaveMatchMakingServer exception: " + exception.Message); }

        matchServerSocketRequested = false;
        matchServerAuthenticated = false;
        waitingRoomCreationRequested = false;
        waitingRoomCreated = false;
        isAuthenticated = false;
        backendInitialized = false;
        partyMembers.Clear();
        partyHostNickname = null;
        partyInvitesWaitingForRoom.Clear();
        partyInvitesInFlight.Clear();
        silentPartyInvites.Clear();
        cachedMatchCards.Clear();
        RaisePartyChanged();
    }

    // 경기 후 로비로 돌아왔을 때 매칭 상태 정리 (매칭 서버 접속은 살아 있으면 그대로 쓴다)
    private void ResetAfterGame()
    {
        Debug.Log("[BACKEND_MATCH] Back in the lobby after a game. Resetting the match state.");
        if (enterRoutine != null) { StopCoroutine(enterRoutine); enterRoutine = null; }

        isMatchSearchActive = false;
        enteringGame = false;
        gameStartHandled = false;
        sceneLoadCommitted = false;
        rematchInProgress = false;
        matchRequestSent = false;
        cancellationRequested = false;
        partyMemberMatching = false;
        waitingRoomCreationRequested = false;
        waitingRoomCreated = false;          // 매칭이 성사될 때 대기방은 이미 나왔다
        gameServerJoinRequested = false;     // 결과 화면/나가기 버튼이 인게임 서버에서 이미 나왔다
        matchSuccessAt = -1f;
        selectedMatchCard = null;
        matchedRoomInfo = null;
        matchedCardInDate = null;
        joinedGameSessionIds.Clear();
        joinedGameRecords.Clear();
        partyMembers.Clear();
        partyHostNickname = null;
        partyMemberModeHint = null;

        StopStages();
        SetPlayButtonLabel("플레이");
        SetMatchPanelVisible(false);
        UpdatePlayButtonInteractable();
    }

    // ── 매칭 서버 / 대기방 상태 변화 (BACKEND_MATCH.cs 에서 부름) ──────────

    private void PartyOnMatchServerConnection(bool connected)
    {
        if (connected)
        {
            LoadMatchCardsIfNeeded();
            return;
        }

        // 파티 중에 예기치 않게 끊겼으면, 다시 접속한 뒤 파티를 다시 모은다.
        if (partyMembers.Count >= 2 && !enteringGame && !restorePending)
        {
            RememberPartyForRestore();
            restoreDeadlineSet = true;
            restoreDeadline = Time.unscaledTime + Mathf.Max(10f, partyRestoreWaitSeconds);
            nextRestoreInviteAt = 0f;
        }

        partyMembers.Clear();
        partyHostNickname = null;
        partyInvitesInFlight.Clear();
        if (partyMemberMatching) EndMemberMatching(null);
        RaisePartyChanged();
    }

    private void PartyOnRoomCreated(bool success)
    {
        if (!success)
        {
            while (partyInvitesWaitingForRoom.Count > 0)
            {
                string nickname = partyInvitesWaitingForRoom.Dequeue();
                ReportInviteResult(nickname, false, "파티방을 만들지 못했어요. 잠시 후 다시 시도해 주세요.");
            }
            return;
        }

        // 내가 방장인 새 대기방
        partyHostNickname = MyNickname;
        partyMembers.Clear();
        partyMembers.Add(new PartyMember { Nickname = partyHostNickname, IsHost = true });

        while (partyInvitesWaitingForRoom.Count > 0) SendPartyInvite(partyInvitesWaitingForRoom.Dequeue(), false);
        RaisePartyChanged();
    }

    private void PartyOnRoomLeftByMe()
    {
        partyMembers.Clear();
        partyHostNickname = null;
        RaisePartyChanged();
    }

    // 매칭 성사 후 게임에 들어가려고 대기방을 나왔다. (파티 정보는 경기 후 다시 모으려고 기억해 둠)
    private void PartyOnLeftRoomForGame()
    {
        partyMembers.Clear();
        partyHostNickname = null;
        PartyChanged?.Invoke();
    }

    // ── 경기 후 파티 다시 모으기 ───────────────────────────────────────────

    // 매칭이 성사된 순간 호출: 파티로 매칭됐으면 기억해 둔다.
    private void PartyRememberForAfterGame()
    {
        partyWasInLastMatch = waitingRoomCreated && partyMembers.Count >= 2;
        if (partyWasInLastMatch) RememberPartyForRestore();
        else EndPartyRestore();
    }

    private void RememberPartyForRestore()
    {
        restorePending = true;
        restoreDeadlineSet = false;   // 로비에 돌아온 뒤부터 시간을 잰다
        restoreHostNickname = partyHostNickname;
        restoreMemberNicknames.Clear();
        foreach (var member in partyMembers)
            if (!SameNick(member.Nickname, restoreHostNickname)) restoreMemberNicknames.Add(member.Nickname);
        Debug.Log("[BACKEND_MATCH] Party remembered for after the game. Host=" + restoreHostNickname + ", members=" + string.Join(",", restoreMemberNicknames));
    }

    // 매칭 완료 후 씬 이동 전에 누가 끊긴 경우: 로비에서 바로 파티를 다시 모은다.
    private void PartyStartRestoreNow()
    {
        if (!restorePending) return;
        restoreDeadlineSet = true;
        restoreDeadline = Time.unscaledTime + Mathf.Max(10f, partyRestoreWaitSeconds);
        nextRestoreInviteAt = 0f;
        partyWasInLastMatch = false;
    }

    private void EndPartyRestore()
    {
        restorePending = false;
        restoreDeadlineSet = false;
        restoreHostNickname = null;
        restoreMemberNicknames.Clear();
        partyWasInLastMatch = false;
    }

    private void UpdatePartyRestore(float now)
    {
        if (!restoreDeadlineSet) return;   // 아직 로비에 돌아오지 않음

        if (now > restoreDeadline)
        {
            Debug.Log("[BACKEND_MATCH] Party restore timed out.");
            EndPartyRestore();
            return;
        }

        // 파티원은 파티장의 초대를 기다린다. (오면 자동 수락)
        if (!SameNick(restoreHostNickname, MyNickname)) return;
        if (!matchServerAuthenticated || IsPartyBusy) return;

        // 파티장: 방을 다시 만들고
        if (!waitingRoomCreated)
        {
            if (!waitingRoomCreationRequested)
            {
                waitingRoomCreationRequested = true;
                Debug.Log("[BACKEND_MATCH] Re-creating the party room after the game.");
                Backend.Match.CreateMatchRoom();
            }
            return;
        }

        // 아직 안 들어온 파티원을 다시 초대한다.
        bool missing = false;
        foreach (string nickname in restoreMemberNicknames)
            if (!HasPartyMember(nickname)) { missing = true; break; }

        if (!missing)
        {
            Debug.Log("[BACKEND_MATCH] Party restored after the game.");
            EndPartyRestore();
            return;
        }

        if (now < nextRestoreInviteAt) return;
        nextRestoreInviteAt = now + Mathf.Max(1f, partyReinviteIntervalSeconds);
        foreach (string nickname in restoreMemberNicknames)
            if (!HasPartyMember(nickname)) SendPartyInvite(nickname, true);
    }

    // ── 초대 보내기 ────────────────────────────────────────────────────────

    /// <summary>닉네임으로 파티 초대 (초대 창의 [초대] 버튼)</summary>
    public void InviteToParty(string nickname)
    {
        nickname = (nickname ?? string.Empty).Trim();
        string problem = null;
        if (nickname.Length == 0) problem = "초대할 닉네임을 입력해 주세요.";
        else if (SameNick(nickname, MyNickname)) problem = "나 자신은 초대할 수 없어요.";
        else if (HasPartyMember(nickname)) problem = nickname + "님은 이미 파티에 있어요.";
        else if (IsPartyMember) problem = "파티 초대는 파티장만 할 수 있어요.";
        else if (IsPartyBusy) problem = "매칭 중에는 초대할 수 없어요.";
        else if (PartySizeForDisplay >= PartyMaxSize) problem = "파티가 가득 찼어요. (최대 " + PartyMaxSize + "명)";
        else if (!matchServerAuthenticated) problem = "서버에 연결하는 중이에요. 잠시 후 다시 시도해 주세요.";

        if (problem != null)
        {
            ReportInviteResult(nickname, false, problem);
            return;
        }

        partyKeepRoomUntil = Time.unscaledTime + 60f;   // 상대가 수락할 때까지 혼자여도 방 유지

        if (!waitingRoomCreated)
        {
            // 방(파티)이 없으면 먼저 만들고, 만들어지면 초대를 보낸다.
            partyInvitesWaitingForRoom.Enqueue(nickname);
            if (!waitingRoomCreationRequested)
            {
                waitingRoomCreationRequested = true;
                Debug.Log("[BACKEND_MATCH] Creating a party room to invite " + nickname + ".");
                Backend.Match.CreateMatchRoom();
            }
            return;
        }

        SendPartyInvite(nickname, false);
    }

    private void SendPartyInvite(string nickname, bool silent)
    {
        if (silent) silentPartyInvites.Add(nickname);
        else silentPartyInvites.Remove(nickname);
        partyInvitesInFlight.Enqueue(nickname);
        Debug.Log("[BACKEND_MATCH] InviteUser: " + nickname);
        Backend.Match.InviteUser(nickname);
    }

    // 초대를 보낸 결과 (상대가 수락했는지는 알 수 없고, 초대가 전달됐는지만 알 수 있다)
    private void HandlePartyInviteSent(MatchMakingInteractionEventArgs args)
    {
        string nickname = partyInvitesInFlight.Count > 0 ? partyInvitesInFlight.Dequeue() : string.Empty;
        bool silent = silentPartyInvites.Remove(nickname);
        Debug.Log("[BACKEND_MATCH] OnMatchMakingRoomInvite: " + nickname + " → " + args.ErrInfo + " / " + args.Reason);
        if (silent) return;

        string message;
        bool success = args.ErrInfo == ErrorCode.Success;
        if (success) message = nickname + "님에게 파티 초대를 보냈어요.";
        else if (args.ErrInfo == ErrorCode.Match_Making_NotFoundGamer) message = nickname + "님은 지금 로비에 접속해 있지 않아요.";
        else if (args.ErrInfo == ErrorCode.Match_Making_AlreadyJoinedRoom) message = nickname + "님은 이미 다른 파티에 있어요.";
        else if (args.ErrInfo == ErrorCode.Match_Making_NotJoinedRoom) message = "파티방이 없어 초대하지 못했어요. 다시 시도해 주세요.";
        else message = "초대하지 못했어요. (" + args.ErrInfo + ")";
        ReportInviteResult(nickname, success, message);
    }

    private void ReportInviteResult(string nickname, bool success, string message)
    {
        Debug.Log("[BACKEND_MATCH] Party invite result: " + message);
        PartyInviteResult?.Invoke(nickname, success, message);
    }

    // ── 초대 받기 ──────────────────────────────────────────────────────────

    private void HandlePartyInvited(MatchMakingInvitedRoomEventArgs args)
    {
        if (args == null || args.ErrInfo != ErrorCode.Success) return;
        string host = args.InviteUserInfo != null ? args.InviteUserInfo.m_nickName : string.Empty;
        Debug.Log("[BACKEND_MATCH] Party invite received from " + host);

        // 경기 후 다시 모으기: 같은 파티장의 초대는 묻지 않고 수락한다.
        if (restorePending && SameNick(host, restoreHostNickname) && partyInLobby && !IsPartyBusy && !IsInParty)
        {
            Debug.Log("[BACKEND_MATCH] Auto-accepting the party host's invite after the game.");
            AcceptPartyInvite(args.RoomId, args.RoomToken, host);
            return;
        }

        string declineReason = null;
        if (!partyInLobby) declineReason = "not in the lobby";
        else if (IsPartyBusy) declineReason = "matchmaking in progress";
        else if (IsInParty) declineReason = "already in a party";
        else if (!GameSettings.Data.partyInvite) declineReason = "party invites are turned off in settings";
        else if (pendingPartyInvite != null) declineReason = "another invite is open";

        var ui = declineReason == null ? FindFirstObjectByType<PartyInviteReceivedUI>(FindObjectsInactive.Include) : null;
        if (declineReason == null && ui == null) declineReason = "no invite popup in this scene";

        if (declineReason != null)
        {
            Debug.Log("[BACKEND_MATCH] Declining the party invite: " + declineReason);
            DeclinePartyInvite(args.RoomId, args.RoomToken);
            return;
        }

        pendingPartyInvite = new PartyInvite { RoomId = args.RoomId, RoomToken = args.RoomToken, HostNickname = host };
        ui.Show(pendingPartyInvite);
    }

    /// <summary>초대 팝업의 [수락] / [거절] (시간이 지나면 거절)</summary>
    public void AnswerPartyInvite(PartyInvite invite, bool accept)
    {
        if (invite == null || invite != pendingPartyInvite) return;
        pendingPartyInvite = null;

        if (!accept)
        {
            DeclinePartyInvite(invite.RoomId, invite.RoomToken);
            return;
        }

        if (IsPartyBusy)
        {
            DeclinePartyInvite(invite.RoomId, invite.RoomToken);
            PartyNotice("매칭 중에는 파티에 참가할 수 없어요.");
            return;
        }

        AcceptPartyInvite(invite.RoomId, invite.RoomToken, invite.HostNickname);
    }

    private void AcceptPartyInvite(SessionId roomId, string roomToken, string host)
    {
        try
        {
            // 혼자 쓰던 대기방이 있으면 먼저 나간다. (방은 하나만 들어갈 수 있음)
            if (waitingRoomCreated)
            {
                Backend.Match.LeaveMatchRoom();
                waitingRoomCreated = false;
                partyMembers.Clear();
                partyHostNickname = null;
            }
            acceptingFromHost = host;
            Backend.Match.AcceptInvitation(roomId, roomToken);
        }
        catch (Exception exception)
        {
            acceptingFromHost = null;
            Debug.LogWarning("[BACKEND_MATCH] AcceptInvitation exception: " + exception.Message);
            PartyNotice("파티에 참가하지 못했어요.");
        }
    }

    private void DeclinePartyInvite(SessionId roomId, string roomToken)
    {
        try { Backend.Match.DeclineInvitation(roomId, roomToken); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] DeclineInvitation exception: " + exception.Message); }
    }

    // 초대 팝업을 닫는다 (decline = true 면 거절도 보냄)
    private void ClosePendingPartyInvite(bool decline)
    {
        if (pendingPartyInvite == null) return;
        var invite = pendingPartyInvite;
        pendingPartyInvite = null;
        if (decline) DeclinePartyInvite(invite.RoomId, invite.RoomToken);
    }

    // 내가 보낸 수락/거절의 결과
    private void HandlePartyInviteAnswered(MatchMakingInteractionEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnMatchMakingRoomInviteResponse: " + args.ErrInfo + " / " + args.Reason);
        if (string.IsNullOrEmpty(acceptingFromHost)) return;   // 거절 결과는 따로 안내하지 않음
        if (args.ErrInfo != ErrorCode.Success)
        {
            acceptingFromHost = null;
            PartyNotice("파티에 참가하지 못했어요. 초대가 만료됐을 수 있어요.");
        }
    }

    // ── 대기방(파티) 안의 변화 ─────────────────────────────────────────────

    // 내가 다른 사람의 대기방에 들어갔다 (방 안의 전체 명단)
    private void HandlePartyUserList(MatchMakingGamerInfoListInRoomEventArgs args)
    {
        if (args == null || args.ErrInfo != ErrorCode.Success) return;

        waitingRoomCreated = true;
        waitingRoomCreationRequested = false;
        if (!string.IsNullOrEmpty(acceptingFromHost)) partyHostNickname = acceptingFromHost;
        acceptingFromHost = null;

        partyMembers.Clear();
        if (args.UserInfos != null)
        {
            foreach (var user in args.UserInfos)
            {
                if (user == null || string.IsNullOrEmpty(user.m_nickName)) continue;
                partyMembers.Add(new PartyMember { Nickname = user.m_nickName, IsHost = SameNick(user.m_nickName, partyHostNickname) });
            }
        }
        if (!HasPartyMember(MyNickname)) partyMembers.Add(new PartyMember { Nickname = MyNickname, IsHost = false });
        SortPartyMembers();
        partyRankReady.Clear();
        PartySendRankReady();

        bool restored = restorePending && SameNick(partyHostNickname, restoreHostNickname);
        if (restored) EndPartyRestore();
        PartyNotice(restored ? "파티에 다시 모였어요." : partyHostNickname + "님의 파티에 참가했어요.");
        RaisePartyChanged();
    }

    // 누군가 내 대기방에 들어왔다
    private void HandlePartyUserJoined(MatchMakingGamerInfoInRoomEventArgs args)
    {
        if (args == null || args.ErrInfo != ErrorCode.Success || args.UserInfo == null) return;
        string nickname = args.UserInfo.m_nickName;
        if (string.IsNullOrEmpty(nickname) || HasPartyMember(nickname)) return;

        partyMembers.Add(new PartyMember { Nickname = nickname, IsHost = SameNick(nickname, partyHostNickname) });
        SortPartyMembers();
        partyRankReady.Remove(nickname);   // 새로 들어온 사람은 알림을 다시 받는다
        if (!SameNick(nickname, MyNickname)) PartyNotice(nickname + "님이 파티에 들어왔어요.");
        RaisePartyChanged();
    }

    // 누군가 대기방을 나갔다 (나 자신, 강퇴, 파티장 퇴장으로 방이 사라진 경우 포함)
    private void HandlePartyUserLeft(MatchMakingGamerInfoInRoomEventArgs args)
    {
        if (args == null || args.UserInfo == null) return;
        if (enteringGame || sceneLoadCommitted) return;   // 매칭 성사 후 다 같이 방을 나오는 것 (정상)

        string nickname = args.UserInfo.m_nickName;
        if (SameNick(nickname, MyNickname))
        {
            waitingRoomCreated = false;
            PartyOnRoomLeftByMe();
            return;
        }

        if (IsPartyMember && SameNick(nickname, partyHostNickname))
        {
            // 파티장이 나가면 대기방이 사라진다.
            waitingRoomCreated = false;
            partyMembers.Clear();
            partyHostNickname = null;
            if (partyMemberMatching) EndMemberMatching(null);
            PartyNotice("파티장이 나가서 파티가 해산됐어요.");
            RaisePartyChanged();
            return;
        }

        partyMembers.RemoveAll(member => SameNick(member.Nickname, nickname));
        PartyNotice(nickname + "님이 파티를 나갔어요.");
        RaisePartyChanged();
    }

    private void HandlePartyRoomDestroyed(MatchMakingInteractionEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnMatchMakingRoomDestory: " + (args != null ? args.ErrInfo.ToString() : ""));
        if (enteringGame || sceneLoadCommitted || !waitingRoomCreated) return;

        bool wasMember = IsPartyMember;
        waitingRoomCreated = false;
        partyMembers.Clear();
        partyHostNickname = null;
        if (partyMemberMatching) EndMemberMatching(null);
        if (wasMember) PartyNotice("파티가 해산됐어요.");
        RaisePartyChanged();
    }

    // 파티장이 대기방 채팅으로 보낸 신호 (매칭 시작 / 취소)
    private void HandlePartyRoomChat(MatchChatEventArgs args)
    {
        if (args == null || string.IsNullOrEmpty(args.Message) || !args.Message.StartsWith(PartyMsgPrefix, StringComparison.Ordinal)) return;
        string from = args.From != null ? args.From.NickName : string.Empty;
        if (args.Message.StartsWith(PartyMsgRankReady, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(from)) partyRankReady[from] = args.Message.EndsWith("Y", StringComparison.Ordinal);
            return;
        }
        if (args.Message.StartsWith(PartyMsgEntry, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(from)) partyEntry[from] = args.Message.EndsWith("Y", StringComparison.Ordinal);
            return;
        }
        if (!IsPartyMember || !SameNick(from, partyHostNickname)) return;

        if (args.Message.StartsWith(PartyMsgEntryAsk, StringComparison.Ordinal))
        {
            PartyAnswerEntry(args.Message.Substring(PartyMsgEntryAsk.Length));
            return;
        }

        if (args.Message.StartsWith(PartyMsgStart, StringComparison.Ordinal))
        {
            partyMemberModeHint = args.Message.Substring(PartyMsgStart.Length);
            BeginMemberMatching(null, partyMemberModeHint);   // 이미 따라가는 중이면 모드만 갱신
        }
        else if (args.Message == PartyMsgCancel)
        {
            if (partyMemberMatching && !enteringGame) EndMemberMatching("파티장이 매칭을 취소했어요.");
        }
    }

    private void SortPartyMembers()
    {
        // 파티장이 맨 앞
        partyMembers.Sort((a, b) => (b.IsHost ? 1 : 0).CompareTo(a.IsHost ? 1 : 0));
    }

    // ── 파티 나가기 ────────────────────────────────────────────────────────

    /// <summary>파티 창의 [나가기]</summary>
    public void LeaveParty()
    {
        if (IsPartyBusy)
        {
            PartyNotice("매칭 중에는 파티를 나갈 수 없어요.");
            return;
        }

        EndPartyRestore();
        partyKeepRoomUntil = 0f;
        try { if (waitingRoomCreated) Backend.Match.LeaveMatchRoom(); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] LeaveMatchRoom exception: " + exception.Message); }
        waitingRoomCreated = false;
        partyMembers.Clear();
        partyHostNickname = null;
        PartyNotice("파티를 나갔어요.");
        RaisePartyChanged();
    }

    // ── 같이 매칭 ──────────────────────────────────────────────────────────

    // [플레이]를 누르면 먼저 부른다. true 면 BACKEND_MATCH 가 더 진행하지 않는다.
    private bool PartyHandlesPlayButton()
    {
        if (partyMemberMatching) return true;   // 파티원은 파티장이 시작한 매칭을 취소할 수 없다
        if (IsPartyMember && !isMatchSearchActive)
        {
            PartyNotice("매칭은 파티장만 시작할 수 있어요.");
            return true;
        }
        return false;
    }

    // 파티로 매칭할 수 있는지 확인 (문제가 있으면 안내 문구, 없으면 null)
    private string CheckPartyCanMatch(MatchCardInfo card)
    {
        int size = waitingRoomCreated ? partyMembers.Count : 1;
        if (size <= 1 || card == null) return null;
        if (card.matchModeType != MatchModeType.TeamOnTeam)
            return "이 모드의 매치 카드가 팀전(TeamOnTeam)이 아니라서 파티로 매칭할 수 없어요.";
        int teamSize = card.matchHeadCount / 2;
        if (size > teamSize)
            return "파티 인원(" + size + "명)이 이 모드의 한 팀 인원(" + teamSize + "명)보다 많아요.";
        return null;
    }

    // 파티원: 내 랭크 조건 충족 여부를 파티장에게 알린다
    private void PartySendRankReady()
    {
        try { Backend.Match.ChatToMatchRoom(PartyMsgRankReady + (MatchEntryRule.MeetsRankRequirement() ? "Y" : "N")); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] ChatToMatchRoom exception: " + exception.Message); }
    }

    /// <summary>파티장 기준: 랭크 조건을 못 채운(또는 아직 확인 안 된) 파티원 닉네임. 없으면 null</summary>
    public string FirstPartyMemberNotRankReady()
    {
        if (!IsInParty) return null;
        foreach (var member in partyMembers)
        {
            if (SameNick(member.Nickname, MyNickname)) continue;
            if (!partyRankReady.TryGetValue(member.Nickname, out bool ready) || !ready) return member.Nickname;
        }
        return null;
    }

    // 파티장: 파티원 각자에게 서버 입장 확인을 시킨다
    private void PartyAskEntry(string mode)
    {
        partyEntry.Clear();
        try { Backend.Match.ChatToMatchRoom(PartyMsgEntryAsk + mode); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] ChatToMatchRoom exception: " + exception.Message); }
    }

    // 파티원: 내 것을 확인해서 결과를 알려 준다
    private void PartyAnswerEntry(string mode)
    {
        MatchEntryRule.CheckServer(mode, problem =>
        {
            if (problem != null) PartyNotice(problem);
            if (!IsPartyMember) return;
            try { Backend.Match.ChatToMatchRoom(PartyMsgEntry + (problem == null ? "Y" : "N")); }
            catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] ChatToMatchRoom exception: " + exception.Message); }
        });
    }

    private bool PartyAllEntryReplied()
    {
        foreach (var member in partyMembers)
            if (!SameNick(member.Nickname, MyNickname) && !partyEntry.ContainsKey(member.Nickname)) return false;
        return true;
    }

    // 입장할 수 없거나 답이 없는 파티원. 없으면 null
    private string PartyFirstEntryBlocked()
    {
        foreach (var member in partyMembers)
        {
            if (SameNick(member.Nickname, MyNickname)) continue;
            if (!partyEntry.TryGetValue(member.Nickname, out bool ok) || !ok) return member.Nickname;
        }
        return null;
    }

    private void PartyBroadcastMatchStart()
    {
        if (!waitingRoomCreated || partyMembers.Count < 2 || IsPartyMember) return;
        try { Backend.Match.ChatToMatchRoom(PartyMsgStart + selectedMode); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] ChatToMatchRoom exception: " + exception.Message); }
    }

    private void PartyBroadcastMatchCancel()
    {
        if (!waitingRoomCreated || partyMembers.Count < 2 || IsPartyMember) return;
        try { Backend.Match.ChatToMatchRoom(PartyMsgCancel); }
        catch (Exception exception) { Debug.LogWarning("[BACKEND_MATCH] ChatToMatchRoom exception: " + exception.Message); }
    }

    // 파티원: 파티장이 시작한 매칭을 따라간다. (매칭 현황판을 띄우고 성사되면 같이 입장)
    private void BeginMemberMatching(string cardInDate, string modeText)
    {
        if (isMatchSearchActive)
        {
            UpdateMemberMatchInfo(cardInDate, modeText);   // 이미 따라가는 중이면 모드/카드 정보만 갱신
            return;
        }

        selectedMatchCard = null;
        ResolveMemberMode(cardInDate, modeText);

        currentOperationId++;
        partyMemberMatching = true;
        isMatchSearchActive = true;
        GameChartData.Load();   // 긴급 잠금 차트 최신화
        cancellationRequested = false;
        enteringGame = false;
        gameStartHandled = false;
        matchRequestSent = false;
        sceneLoadCommitted = false;
        rematchInProgress = false;
        gameServerJoinRequested = false;
        matchSuccessAt = -1f;
        matchedRoomInfo = null;
        matchedCardInDate = null;
        joinedGameSessionIds.Clear();
        joinedGameRecords.Clear();

        Debug.Log("[BACKEND_MATCH] Following the party host's matchmaking. Mode=" + selectedMode + ", card=" + (selectedMatchCard != null ? selectedMatchCard.inDate : cardInDate));
        SetPlayButtonLabel("파티 매칭 중");
        UpdatePlayButtonInteractable();
        SetMatchPanelVisible(true);
        StartStages();
        AdvanceStage(MatchStage.Searching);
    }

    // 파티원의 모드/매치 카드 정하기 : 성사된 매치 카드(inDate)가 가장 정확하고, 없으면 파티장이 알려 준 모드
    private void ResolveMemberMode(string cardInDate, string modeText)
    {
        TacticalMatchMode mode;
        if (!TryModeFromCardInDate(cardInDate, out mode) && !TryParseModeText(modeText ?? partyMemberModeHint, out mode))
            mode = selectedMode;
        selectedMode = mode;

        string inDate = !string.IsNullOrEmpty(cardInDate) ? cardInDate : GetConfiguredInDate(mode);
        MatchCardInfo card = FindCachedMatchCard(inDate);
        if (card != null || !string.IsNullOrEmpty(cardInDate)) selectedMatchCard = card;
    }

    // 매칭을 따라가는 중에 새 정보(파티장의 모드 알림 / 성사된 카드)가 오면 갱신
    private void UpdateMemberMatchInfo(string cardInDate, string modeText)
    {
        if (!partyMemberMatching) return;
        if (string.IsNullOrEmpty(cardInDate) && string.IsNullOrEmpty(modeText)) return;
        ResolveMemberMode(cardInDate, modeText);
        Debug.Log("[BACKEND_MATCH] Party member match info updated. Mode=" + selectedMode + ", card=" + (selectedMatchCard != null ? selectedMatchCard.inDate : cardInDate));
        RefreshStageText();
    }

    // 매칭이 실패했을 때 (BACKEND_MATCH.FailMatchFlow 에서 부름): 파티로 성사됐던 매칭이면 로비에서 파티를 다시 모은다.
    private void PartyOnMatchFailed()
    {
        partyMemberModeHint = null;
        if (restorePending && !restoreDeadlineSet) PartyStartRestoreNow();
    }

    private void EndMemberMatching(string notice)
    {
        partyMemberMatching = false;
        partyMemberModeHint = null;
        isMatchSearchActive = false;
        matchRequestSent = false;
        cancellationRequested = false;
        selectedMatchCard = null;
        StopStages();
        SetMatchPanelVisible(false);
        SetPlayButtonLabel(PartyIdlePlayLabel);
        UpdatePlayButtonInteractable();
        if (!string.IsNullOrEmpty(notice)) PartyNotice(notice);
    }

    private static bool TryParseModeText(string text, out TacticalMatchMode mode)
    {
        mode = TacticalMatchMode.CLASSIC;
        if (string.IsNullOrEmpty(text)) return false;
        return Enum.TryParse(text.Trim(), true, out mode);
    }

    private bool TryModeFromCardInDate(string inDate, out TacticalMatchMode mode)
    {
        mode = TacticalMatchMode.CLASSIC;
        if (string.IsNullOrEmpty(inDate)) return false;
        string target = inDate.Trim();
        if (target == (classicMatchCardInDate ?? string.Empty).Trim()) { mode = TacticalMatchMode.CLASSIC; return true; }
        if (target == (arcadeMatchCardInDate ?? string.Empty).Trim()) { mode = TacticalMatchMode.ARCADE; return true; }
        if (target == (rankMatchCardInDate ?? string.Empty).Trim()) { mode = TacticalMatchMode.RANK; return true; }
        string scene = SceneOfCard(target);   // 맵별 카드
        if (scene != null && classicMapSceneNames.Contains(scene)) { mode = TacticalMatchMode.CLASSIC; return true; }
        if (scene != null && arcadeMapSceneNames.Contains(scene)) { mode = TacticalMatchMode.ARCADE; return true; }
        return false;
    }

    // ── 매치 카드 저장 (파티원이 성사된 카드 정보를 알 수 있게) ────────────

    private void LoadMatchCardsIfNeeded()
    {
        if (cachedMatchCards.Count > 0 || matchCardsLoading) return;
        matchCardsLoading = true;
        GameSettingsRuntime.Ensure();
        Backend.Match.GetMatchList(callback => GameSettingsRuntime.RunOnMainThread(() =>
        {
            matchCardsLoading = false;
            if (callback != null && callback.IsSuccess()) CacheMatchCards(callback);
        }));
    }

    private void CacheMatchCards(BackendReturnObject callback)
    {
        try
        {
            LitJson.JsonData rows = callback.FlattenRows();
            if (rows == null || !rows.IsArray) return;
            cachedMatchCards.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                MatchCardInfo card;
                if (TryParseMatchCardRow(rows[i], out card) && card != null) cachedMatchCards.Add(card);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] Could not cache match cards: " + exception.Message);
        }
    }

    private MatchCardInfo FindCachedMatchCard(string inDate)
    {
        if (string.IsNullOrEmpty(inDate)) return null;
        string target = inDate.Trim();
        foreach (var card in cachedMatchCards) if (card.inDate == target) return card;

        // 저장된 목록에 없으면 한 번 바로 받아 온다.
        try
        {
            BackendReturnObject bro = Backend.Match.GetMatchList();
            if (bro != null && bro.IsSuccess()) CacheMatchCards(bro);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] GetMatchList (sync) exception: " + exception.Message);
        }
        foreach (var card in cachedMatchCards) if (card.inDate == target) return card;
        return null;
    }

    // ── 공통 ───────────────────────────────────────────────────────────────

    private void RaisePartyChanged()
    {
        if (partyInLobby && !isMatchSearchActive && !enteringGame)   // 로비의 [플레이] 버튼 글자만 바꾼다
        {
            SetPlayButtonLabel(PartyIdlePlayLabel);
            UpdatePlayButtonInteractable();
        }
        PartyChanged?.Invoke();
    }

    private static void PartyNotice(string text)
    {
        Debug.Log("[BACKEND_MATCH] Party: " + text);
        LobbyChat.PostNotice(text);   // 로비 채팅에 [안내] 로 표시
    }
}
