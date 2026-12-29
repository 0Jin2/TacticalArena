using BackEnd;
using BackEnd.Tcp;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if UNITY_ANDROID && !UNITY_EDITOR
using GooglePlayGames;
using GooglePlayGames.BasicApi;
#endif

// 파티 기능은 BACKEND_MATCH_Party.cs 에 나눠 적었습니다. (같은 클래스를 두 파일로 나눔 = partial)
public partial class BACKEND_MATCH : MonoBehaviour
{
    public enum TacticalMatchMode
    {
        CLASSIC,
        ARCADE,
        RANK
    }

    [Serializable]
    private class MatchCardInfo
    {
        public string inDate;
        public string title;
        public string matchTypeName;
        public string matchModeTypeName;
        public int matchHeadCount;
        public MatchType matchType;
        public MatchModeType matchModeType;
    }

    private static BACKEND_MATCH instance;
    public static BACKEND_MATCH Instance => instance;

    [Header("매칭 UI (로비 화면의 매칭 버튼 / 상태 표시)")]
    [SerializeField] private Button playButton;               // 매칭 시작/취소 버튼
    [SerializeField] private TMP_Text playButtonLabel;        // 매칭 버튼 안의 글자 (상황에 따라 "게임 시작"/"매칭 취소" 등으로 바뀜)
    [Tooltip("The selected mode text must be exactly CLASSIC, ARCADE, or RANK (case-insensitive).")]
    [SerializeField] private TMP_Text selectedMatchModeText;  // 지금 고른 모드 글자 (CLASSIC / ARCADE / RANK 중 하나여야 함)
    [SerializeField] private GameObject matchStatusPanel;     // 매칭 중일 때 켜지는 상태 패널
    [SerializeField] private TMP_Text matchStatusTitleText;   // 매칭 상태 패널의 제목 글자
    [SerializeField] private TMP_Text matchPlayerCountText;   // 모인 인원 수 글자 (예: 3 / 8)
    [SerializeField] private TMP_Text matchProgressText;      // 매칭 진행 상황 글자 (대기 시간 등)

    [Header("매치 카드 inDate (뒤끝 콘솔에서 복사해 붙여 넣기)")]
    [SerializeField] private string classicMatchCardInDate;  // 클래식 매치 카드 inDate (뒤끝 콘솔 > 매치 카드에서 복사)
    [SerializeField] private string arcadeMatchCardInDate;   // 아케이드 매치 카드 inDate (뒤끝 콘솔에서 복사)
    [SerializeField] private string rankMatchCardInDate;     // 랭크 매치 카드 inDate (뒤끝 콘솔에서 복사)

    [Header("모드별 맵 씬 이름 (모든 유저가 같은 순서로 넣어야 함)")]
    [SerializeField] private List<string> classicMapSceneNames = new List<string>();  // 클래식으로 매칭됐을 때 열릴 씬 이름 목록 (씬 파일 이름과 똑같이)
    [SerializeField] private List<string> arcadeMapSceneNames = new List<string>();   // 아케이드로 매칭됐을 때 열릴 씬 이름 목록
    [SerializeField] private List<string> rankMapSceneNames = new List<string>();     // 랭크로 매칭됐을 때 열릴 씬 이름 목록

    // 맵마다 따로 있는 매치 카드(대기열). 고른 맵의 대기열에서만 찾으므로 다른 맵이 걸리지 않는다.
    [Serializable] public class MapCard { public string sceneName; public string cardInDate; }
    [SerializeField] private List<MapCard> mapCards = new List<MapCard>();
    private const long cardSlotSeconds = 20;   // 랜덤 선택: 이 시간마다 다음 맵의 대기열로 옮겨 다닌다
    private bool rotatingCard;                 // 대기열을 옮기는 중
    private float rotateStartedAt, nextRotateCheckAt;
    private string searchInDate;               // 지금 매칭 중인 카드

    [Header("Scene Loading (모두 로딩이 끝나면 같이 입장)")]
    [Tooltip("(선택) 인게임 씬을 불러오는 동안 켜 둘 패널 오브젝트(처음엔 꺼 두세요). 비워 두면 검은 화면 + LOADING 글자를 자동으로 만들어 보여 줍니다.")]
    [SerializeField] private GameObject loadingPanel;           // (선택) 인게임 씬을 불러오는 동안 보여 줄 로딩 패널
    [Tooltip("내 로딩이 끝난 뒤 다른 유저를 기다리는 최대 시간(초). 넘으면 기다리지 않고 입장합니다.")]
    [SerializeField] private float sceneLoadSyncTimeout = 30f;  // 내 로딩이 끝난 뒤 다른 유저를 기다리는 최대 시간(초)

    [Header("매칭 현황판 문구 (4단계: 대기방 생성 → 상대 찾기 → 매칭 완료 → 전장 입장)")]
    [SerializeField] private string stageCreatingRoomText = "대기방 생성 중...";     // 1단계: 매칭 서버 연결 ~ 대기방 생성
    [SerializeField] private string stageSearchingText = "상대 찾는 중...";          // 2단계: 상대 플레이어 찾는 중
    [SerializeField] private string stageMatchedText = "매칭 완료!";                // 3단계: 매칭 성사 ~ 게임방에 모이는 중
    [SerializeField] private string stageEnteringText = "전장에 들어가는 중...";     // 4단계(마지막): 씬 이동 직전 (로딩 패널에도 이 문구 표시)
    [SerializeField] private string rematchNoticeText = "연결이 끊긴 플레이어가 있어 다시 매칭합니다.";  // 매칭 완료 후 누군가 끊겼을 때 안내
    [Tooltip("각 단계 문구를 최소 이 시간(초) 보여 준 뒤 다음 단계로 넘긴다. (문구가 너무 빨리 지나가지 않게)")]
    [SerializeField] private float minStageSeconds = 0.8f;      // 각 단계 문구를 보여 주는 최소 시간(초)
    [Tooltip("'전장에 들어가는 중' 문구를 최소 이 시간(초) 보여 준 뒤 씬을 불러오기 시작한다.")]
    [SerializeField] private float minEnteringSeconds = 1f;     // 마지막 문구를 보여 주는 최소 시간(초)

    [Header("매칭 완료 후 끊김 → 다시 매칭")]
    [Tooltip("매칭 완료 후 이 시간(초) 안에 모든 참가자가 게임방에 모이지 않으면(누군가 튕김) 다시 매칭한다.")]
    [SerializeField] private float gameRoomGatherTimeout = 15f;  // 게임방에 모두 모일 때까지 기다리는 최대 시간(초)
    [SerializeField] private float rematchDelaySeconds = 1.5f;   // 재매칭 안내를 보여 준 뒤 다시 매칭을 시작하기까지 시간(초)

    [Header("디버그 로그")]
    [SerializeField] private bool logVerboseMatchEvents = true;  // 켜면 매칭 과정 로그를 자세히 출력 (문제를 찾을 때만 켜기)

    private bool isPrimaryInstance;
    private bool backendInitializationStarted;
    private bool backendInitialized;
    private bool loginInProgress;
    private bool isAuthenticated;
    private bool isMatchSearchActive;
    private bool matchServerSocketRequested;
    private bool matchServerAuthenticated;
    private bool waitingRoomCreationRequested;
    private bool waitingRoomCreated;
    private bool matchRequestSent;
    private bool cancellationRequested;
    private bool enteringGame;
    private bool gameStartHandled;
    private bool pollMatchEvents;
    private bool loginButtonListenerAdded;
    private bool playButtonListenerAdded;

    // 매칭 현황판 단계 (문구가 너무 빨리 지나가지 않게 화면 단계는 실제 단계를 한 칸씩 따라간다)
    private enum MatchStage { None = 0, CreatingRoom = 1, Searching = 2, Matched = 3, Entering = 4 }
    private MatchStage targetStage;        // 실제로 진행된 단계
    private MatchStage shownStage;         // 지금 화면에 보이는 단계
    private float shownStageAt;            // 지금 단계를 화면에 띄운 시각
    private bool sceneLoadCommitted;       // 씬 불러오기를 시작했는가 (이후 끊김은 인게임 재접속 처리에 맡긴다)
    private bool rematchInProgress;        // 끊김으로 다시 매칭을 준비하는 중
    private bool gameServerJoinRequested;  // 인게임 서버에 접속을 요청했는가 (정리할 때 나가야 함)
    private float matchSuccessAt = -1f;    // 매칭이 성사된 시각 (-1 = 아직)
    private Coroutine enterRoutine;        // "전장에 들어가는 중" 대기 코루틴

    private int currentOperationId;
    private TacticalMatchMode selectedMode;
    private MatchCardInfo selectedMatchCard;
    private string matchedCardInDate;
    private MatchInGameRoomInfo matchedRoomInfo;
    private readonly HashSet<string> joinedGameSessionIds = new HashSet<string>();
    private readonly Dictionary<string, MatchUserGameRecord> joinedGameRecords = new Dictionary<string, MatchUserGameRecord>();

    // 인게임 씬(팀데스매치 등)에서 참가자 정보를 읽기 위한 공개 프로퍼티
    public IReadOnlyCollection<MatchUserGameRecord> GameRecords => joinedGameRecords.Values;
    public int MatchHeadCount => selectedMatchCard != null ? selectedMatchCard.matchHeadCount : joinedGameRecords.Count;
    public TacticalMatchMode SelectedMode => selectedMode;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.Log("[BACKEND_MATCH] Duplicate component detected. Passing scene references to the persistent instance.");
            instance.AbsorbSceneReferences(this);
            Destroy(this);
            return;
        }

        instance = this;
        isPrimaryInstance = true;
        DontDestroyOnLoad(gameObject);
        RegisterMatchEvents();
        RegisterPartyEvents();   // 파티(대기방 초대) 이벤트
        PartyAwake();            // 로비 진입 감지 (경기 후 상태 정리 + 파티 다시 모으기)
        SetupPlayButton();
        SetMatchPanelVisible(false);
        SetPlayButtonLabel("플레이");
        UpdatePlayButtonInteractable();
        BeginBackendInitialization();
        Debug.Log("[BACKEND_MATCH] Awake completed. This component is now the persistent controller.");
    }

    private void Start()
    {
        if (!isPrimaryInstance) return;
        Debug.Log("[BACKEND_MATCH] Start completed.");
    }

    private void Update()
    {
        if (isPrimaryInstance)
        {
            UpdateStageDisplay();
            CheckGameRoomGatherTimeout();
            PartyUpdate();   // 로비 매칭 서버 접속 유지 + 경기 후 파티 다시 모으기
        }

        if (isPrimaryInstance)
        {
            UpdateCardRotation();
            UpdatePartyMemberPlayButton();
        }

        if (isPrimaryInstance && pollMatchEvents)
        {
            try
            {
                Backend.Match.Poll();
            }
            catch (Exception exception)
            {
                Debug.LogError("[BACKEND_MATCH] Backend.Match.Poll exception: " + exception);
            }
        }
    }

    private void OnDestroy()
    {
        if (!isPrimaryInstance) return;
        if (instance == this) instance = null;
        PartyOnDestroy();
        // Do not call Backend.Match.LeaveMatchMakingServer here. Scene transitions must not tear down
        // the persistent match connection before OnMatchInGameStart has been received.
        Debug.Log("[BACKEND_MATCH] Persistent controller destroyed.");
    }

    private void BeginBackendInitialization()
    {
        Debug.Log("[BACKEND_MATCH] 기존 뒤끝 로그인 상태 확인 시작");

        try
        {
            // Backend.InitializeAsync()를 다시 호출하지 않는다.
            // 기존 GPGS_BACKEND에서 로그인과 초기화를 완료한 상태를 확인한다.
            BackendReturnObject userInfo = Backend.BMember.GetUserInfo();

            if (userInfo != null && userInfo.IsSuccess())
            {
                backendInitialized = true;
                isAuthenticated = true;

                Debug.Log("[BACKEND_MATCH] 기존 뒤끝 로그인 상태 확인 성공");
            }
            else
            {
                backendInitialized = false;
                isAuthenticated = false;

                Debug.LogWarning(
                    "[BACKEND_MATCH] 로그인 상태 확인 실패: "
                    + (userInfo == null ? "userInfo가 null입니다." : userInfo.ToString())
                );
            }
        }
        catch (System.Exception exception)
        {
            backendInitialized = false;
            isAuthenticated = false;

            Debug.LogError(
                "[BACKEND_MATCH] 로그인 상태 확인 예외: " + exception
            );
        }

        UpdatePlayButtonInteractable();
    }

    #region Map queues

    private string SceneOfCard(string inDate)
    {
        var card = mapCards.Find(c => c.cardInDate == inDate);
        return card != null ? card.sceneName : null;
    }

    private static long CardSlot() { return DateTimeOffset.UtcNow.ToUnixTimeSeconds() / cardSlotSeconds; }

    /// <summary>
    /// 지금 신청할 매치 카드. 맵을 골랐으면 그 맵의 카드, 랜덤이면 시간에 따라 후보를 돌아가며 고른다.
    /// 모두 같은 시계를 쓰므로 랜덤인 사람들은 같은 시간에 같은 대기열에 모인다.
    /// </summary>
    private string ChooseCardInDate(TacticalMatchMode mode, out string problem)
    {
        problem = null;
        if (mode == TacticalMatchMode.RANK) return rankMatchCardInDate;   // 랭크는 모드·맵 랜덤
        List<string> all = GetSceneList(mode);
        var cards = mapCards.FindAll(c => all.Contains(c.sceneName));
        if (cards.Count == 0) return GetConfiguredInDate(mode);

        List<string> open = GameChartData.OpenMaps(all);
        var popup = FindFirstObjectByType<ModeSelectPopup>(FindObjectsInactive.Include);
        List<string> picked = popup != null ? popup.GetCandidateScenes().FindAll(all.Contains) : all;
        if (picked.Count == 0) picked = all;
        var candidates = cards.FindAll(c => picked.Contains(c.sceneName) && open.Contains(c.sceneName));
        if (candidates.Count == 0)
        {
            problem = "선택한 맵은 지금 점검 중이에요. 다른 맵을 골라 주세요.";
            return null;
        }

        long slot = CardSlot();
        MapCard shared = cards[(int)(slot % cards.Count)];
        if (candidates.Contains(shared)) return shared.cardInDate;
        return candidates[(int)(slot % candidates.Count)].cardInDate;
    }

    // 혼자 매칭 중이고 랜덤(후보가 여러 개)이면, 시간이 바뀔 때 다음 맵의 대기열로 옮긴다. 파티는 옮기지 않는다.
    private void UpdateCardRotation()
    {
        if (rotatingCard && Time.unscaledTime - rotateStartedAt > 8f) rotatingCard = false;
        if (Time.unscaledTime < nextRotateCheckAt) return;
        nextRotateCheckAt = Time.unscaledTime + 1f;
        if (rotatingCard || !isMatchSearchActive || !matchRequestSent || cancellationRequested || enteringGame) return;
        if (partyMemberMatching || IsInParty || selectedMatchCard == null) return;
        string problem;
        string next = ChooseCardInDate(selectedMode, out problem);
        if (string.IsNullOrEmpty(next) || next == selectedMatchCard.inDate || FindCachedMatchCard(next) == null) return;
        rotatingCard = true;
        rotateStartedAt = Time.unscaledTime;
        searchInDate = next;
        Backend.Match.CancelMatchMaking();   // 취소가 확인되면 다음 카드로 다시 신청한다
    }

    // 파티원: 플레이 버튼을 살짝 어둡게 하고 누를 수 없게 한다.
    private bool playButtonDimmed;
    private void UpdatePartyMemberPlayButton()
    {
        if (playButton == null) return;
        bool member = IsPartyMember;
        if (member == playButtonDimmed && (!member || !playButton.interactable)) return;
        playButtonDimmed = member;
        var group = playButton.GetComponent<CanvasGroup>();
        if (group == null) group = playButton.gameObject.AddComponent<CanvasGroup>();
        group.alpha = member ? 0.55f : 1f;
        UpdatePlayButtonInteractable();
    }

    #endregion

    #region Match setup and UI

    private void SetupPlayButton()
    {
        if (playButton == null || playButtonListenerAdded) return;
        playButton.onClick.RemoveListener(OnPlayButtonClicked);
        playButton.onClick.AddListener(OnPlayButtonClicked);
        playButtonListenerAdded = true;
        Debug.Log("[BACKEND_MATCH] Play / matchmaking-cancel button listener registered.");
    }

    private void UpdatePlayButtonInteractable()
    {
        if (playButton == null)
        {
            // 인게임 씬에서 테스트 매칭용으로 생성된 경우에는 버튼이 없다.
            Debug.LogWarning("[BACKEND_MATCH] Play Button이 Inspector에 연결되지 않았습니다.");
            return;
        }

        // 로그인 확인은 기존 로그인 스크립트에서 처리한다.
        // 매칭 중에는 취소할 수 있어야 하므로 매칭 상태를 조건에 넣지 않는다.
        playButton.interactable = !enteringGame && !partyMemberMatching && !IsPartyMember;   // 파티원은 매칭을 시작·취소할 수 없다

        Debug.Log(
            "[BACKEND_MATCH] Play Button interactable = "
            + playButton.interactable
            + ", enteringGame = " + enteringGame
        );
    }

    private void SetPlayButtonLabel(string value)
    {
        if (playButtonLabel != null) playButtonLabel.text = value;
        else if (playButton != null)
        {
            TMP_Text childText = playButton.GetComponentInChildren<TMP_Text>(true);
            if (childText != null) childText.text = value;
        }
        Debug.Log("[BACKEND_MATCH] Play button label updated: " + value);
    }

    private void SetMatchPanelVisible(bool visible)
    {
        if (matchStatusPanel != null) matchStatusPanel.SetActive(visible);
        Debug.Log("[BACKEND_MATCH] Match status panel active = " + visible);
    }

    private void SetMatchStatus(string title, string playerCount, string progress)
    {
        if (matchStatusTitleText != null) matchStatusTitleText.text = title;
        if (matchPlayerCountText != null) matchPlayerCountText.text = playerCount;
        if (matchProgressText != null) matchProgressText.text = progress;
        Debug.Log("[BACKEND_MATCH] Match UI updated | title=" + title + " | players=" + playerCount + " | progress=" + progress);
    }

    // ── 매칭 현황판 4단계 ──────────────────────────────────────────────────────

    // 새 매칭 시작: 1단계를 바로 보여 준다.
    private void StartStages()
    {
        targetStage = MatchStage.CreatingRoom;
        ShowStage(MatchStage.CreatingRoom);
    }

    // 단계 진행 (뒤로는 가지 않음). 화면은 Update 에서 최소 시간을 지키며 한 칸씩 따라간다.
    private void AdvanceStage(MatchStage stage)
    {
        if (stage > targetStage) targetStage = stage;
        // 취소 요청과 매칭 성사가 엇갈린 경우처럼 단계 표시가 멈춰 있으면 바로 그 단계를 보여 준다.
        if (shownStage == MatchStage.None && targetStage != MatchStage.None) ShowStage(targetStage);
    }

    // 매칭 취소/오류/재매칭 안내처럼 4단계가 아닌 문구를 띄울 때 단계 표시를 멈춘다.
    private void StopStages()
    {
        targetStage = MatchStage.None;
        shownStage = MatchStage.None;
    }

    private void UpdateStageDisplay()
    {
        if (shownStage == MatchStage.None || shownStage >= targetStage) return;
        if (Time.unscaledTime - shownStageAt < minStageSeconds) return;
        ShowStage(shownStage + 1);
    }

    private void ShowStage(MatchStage stage)
    {
        shownStage = stage;
        shownStageAt = Time.unscaledTime;
        RefreshStageText();
    }

    private void RefreshStageText()
    {
        if (shownStage == MatchStage.None) return;

        string title = GetModeDisplayName(selectedMode) + " 매칭";
        string count = string.Empty;   // 1단계는 인원 표시 없음, 2단계부터 모집 인원 표시
        string progress;
        switch (shownStage)
        {
            case MatchStage.CreatingRoom: progress = stageCreatingRoomText; break;
            case MatchStage.Searching: progress = stageSearchingText; count = GetGatheredCountText(); break;
            case MatchStage.Matched: progress = stageMatchedText; count = GetGatheredCountText(); break;
            default: progress = stageEnteringText; count = GetGatheredCountText(); break;
        }
        SetMatchStatus(title, count, progress);
    }

    // 모집 인원 "모인 수 / 필요 인원"
    //  2단계(상대 찾는 중): 뒤끝 서버는 매칭이 잡히기 전까지 몇 명을 찾았는지 알려 주지 않는다. → 대기방에 있는 나(1명)만 센다.
    //  3단계(매칭 완료)   : 게임방에 접속한 인원 (1명 아래로는 내려가지 않음)
    //  4단계(전장 입장)   : 모두 모임
    private string GetGatheredCountText()
    {
        int target = selectedMatchCard != null ? selectedMatchCard.matchHeadCount : Mathf.Max(joinedGameSessionIds.Count, 1);
        int gathered;
        if (shownStage == MatchStage.Entering) gathered = target;
        else if (shownStage == MatchStage.Matched) gathered = Mathf.Clamp(joinedGameSessionIds.Count, 1, target);
        else gathered = Mathf.Clamp(PartySizeForDisplay, 1, target);   // 찾는 중: 대기방(파티)에 있는 인원
        return gathered + " / " + target;
    }

    private void OnPlayButtonClicked()
    {
        Debug.Log("[BACKEND_MATCH] Main play button clicked.");
        if (PartyHandlesPlayButton()) return;   // 파티원: 매칭은 파티장만 시작할 수 있다
        if (checkingEntry) return;              // 서버에서 입장 확인 중

        // 로비에서는 파티 초대를 받으려고 매칭 서버 접속을 계속 유지한다.
        // 그래서 "접속 중"이 아니라 "매칭을 찾는 중"일 때만 버튼을 취소로 처리한다.
        if (isMatchSearchActive || matchRequestSent)
        {
            Debug.Log("[BACKEND_MATCH] Match flow is active. Treating button click as cancellation.");
            CancelCurrentMatchSearch();
            return;
        }

        if (!backendInitialized || !isAuthenticated)
        {
            Debug.LogWarning("[BACKEND_MATCH] Match search blocked: backend initialization or login is incomplete.");
            SetMatchStatus("로그인이 필요합니다", "-", "먼저 로그인을 완료해 주세요.");
            SetMatchPanelVisible(true);
            return;
        }

        if (!TryReadSelectedMode(out selectedMode))
        {
            SetMatchStatus("게임 모드를 확인해 주세요", "-", "모드 텍스트는 CLASSIC, ARCADE, RANK 중 하나여야 합니다.");
            SetMatchPanelVisible(true);
            return;
        }

        string entryProblem = MatchEntryRule.Check(selectedMode.ToString());
        if (entryProblem != null)
        {
            SetMatchStatus("입장할 수 없어요", "-", entryProblem);
            SetMatchPanelVisible(true);
            PartyNotice(entryProblem);
            return;
        }

        StartCoroutine(CheckEntryThenSearch());
    }

    private bool checkingEntry;

    // 서버 확인(나 → 파티원)을 통과해야 매칭을 시작한다.
    private IEnumerator CheckEntryThenSearch()
    {
        checkingEntry = true;
        string mode = selectedMode.ToString();
        SetMatchStatus("입장 확인 중", "-", "잠시만 기다려 주세요.");
        SetMatchPanelVisible(true);

        // 점검 / 버전 확인 (점검 중이면 알림 팝업이 뜨고 매칭하지 않는다)
        ServerStatusGuard guard = ServerStatusGuard.Instance;
        if (guard != null)
        {
            bool answered = false, canEnter = true;
            guard.CheckBeforeEnter(ok => { canEnter = ok; answered = true; });
            while (!answered && !guard.IsBlocking) yield return null;
            if (guard.IsBlocking || !canEnter)
            {
                checkingEntry = false;
                SetMatchPanelVisible(false);
                yield break;
            }
        }

        bool done = false;
        string problem = null;
        MatchEntryRule.CheckServer(mode, result => { problem = result; done = true; });
        float limit = Time.realtimeSinceStartup + 15f;
        while (!done && Time.realtimeSinceStartup < limit) yield return null;
        if (!done) problem = "입장 확인에 실패했어요. 잠시 후 다시 눌러 주세요.";

        if (problem == null && IsInParty && !IsPartyMember)
        {
            PartyAskEntry(mode);
            limit = Time.realtimeSinceStartup + 15f;
            while (!PartyAllEntryReplied() && Time.realtimeSinceStartup < limit) yield return null;
            string member = PartyFirstEntryBlocked();
            if (member != null) problem = member + "님이 지금은 입장할 수 없어요.";
        }

        checkingEntry = false;
        // 확인하는 사이에 파티원이 되었거나 매칭이 시작됐으면 그만둔다
        if (IsPartyMember || isMatchSearchActive || enteringGame) yield break;

        if (problem != null)
        {
            SetMatchStatus("입장할 수 없어요", "-", problem);
            SetMatchPanelVisible(true);
            PartyNotice(problem);
            yield break;
        }

        selectedMode = (TacticalMatchMode)System.Enum.Parse(typeof(TacticalMatchMode), mode);
        BeginMatchSearch();
    }

    public bool IsMatchSearchActive => isMatchSearchActive;
    public bool IsEnteringGame => enteringGame;
    public bool IsPollingMatchEvents => pollMatchEvents;   // InGameNet이 Poll 중복 호출을 피하기 위해 확인

    public void CancelMatchSearch()
    {
        CancelCurrentMatchSearch();
    }

    // 인게임 씬을 에디터에서 바로 실행했을 때 로비 없이 매칭하기 위한 진입점
    public bool StartMatchSearchForTest(TacticalMatchMode mode, string matchCardInDate, string sceneName)
    {
        if (isMatchSearchActive || enteringGame) return true;

        BeginBackendInitialization();
        if (!backendInitialized || !isAuthenticated)
        {
            Debug.LogWarning("[BACKEND_MATCH] 테스트 매칭 불가: 뒤끝 로그인 상태가 아닙니다.");
            return false;
        }

        selectedMode = mode;
        switch (mode)
        {
            case TacticalMatchMode.CLASSIC: classicMatchCardInDate = matchCardInDate; classicMapSceneNames = new List<string> { sceneName }; break;
            case TacticalMatchMode.ARCADE: arcadeMatchCardInDate = matchCardInDate; arcadeMapSceneNames = new List<string> { sceneName }; break;
            case TacticalMatchMode.RANK: rankMatchCardInDate = matchCardInDate; rankMapSceneNames = new List<string> { sceneName }; break;
        }

        BeginMatchSearch();
        return isMatchSearchActive;
    }

    private void BeginMatchSearch()
    {
        rotatingCard = false;
        string cardProblem;
        string configuredInDate = ChooseCardInDate(selectedMode, out cardProblem);
        if (cardProblem != null)
        {
            isMatchSearchActive = false;
            rematchInProgress = false;
            SetPlayButtonLabel(PartyIdlePlayLabel);
            SetMatchStatus(GetModeDisplayName(selectedMode) + " 매칭", "-", cardProblem);
            SetMatchPanelVisible(true);
            UpdatePlayButtonInteractable();
            return;
        }
        searchInDate = configuredInDate;
        if (string.IsNullOrWhiteSpace(configuredInDate))
        {
            Debug.LogError("[BACKEND_MATCH] The selected mode has no inDate configured in the Inspector: " + selectedMode);
            SetMatchStatus(GetModeDisplayName(selectedMode) + " 매칭", "-", "인스펙터에서 해당 모드의 inDate를 입력해 주세요.");
            SetMatchPanelVisible(true);
            return;
        }

        if (!ValidateSceneList(selectedMode))
        {
            SetMatchStatus(GetModeDisplayName(selectedMode) + " 매칭", "-", "해당 모드의 맵 씬 목록을 확인해 주세요.");
            SetMatchPanelVisible(true);
            return;
        }

        currentOperationId++;
        int thisOperation = currentOperationId;
        isMatchSearchActive = true;
        GameChartData.Load();   // 긴급 잠금 차트 최신화
        cancellationRequested = false;
        enteringGame = false;
        gameStartHandled = false;
        // 매칭 서버 접속 / 대기방(파티) 상태는 실제 상태 그대로 둔다. (로비에서 미리 접속해 두고, 파티방이 있으면 그 방으로 매칭)
        matchRequestSent = false;
        partyMemberMatching = false;
        selectedMatchCard = null;
        matchedRoomInfo = null;
        matchedCardInDate = null;
        joinedGameSessionIds.Clear();
        joinedGameRecords.Clear();
        sceneLoadCommitted = false;
        rematchInProgress = false;
        gameServerJoinRequested = false;
        matchSuccessAt = -1f;

        SetPlayButtonLabel("매칭취소");
        UpdatePlayButtonInteractable();
        SetMatchPanelVisible(true);
        StartStages();   // 1단계: 대기방 생성 중
        Debug.Log("[BACKEND_MATCH] Starting match search. Mode=" + selectedMode + ", inDate=" + configuredInDate + ", operation=" + thisOperation);

        Backend.Match.GetMatchList(callback =>
        {
            Debug.Log("[BACKEND_MATCH] GetMatchList callback received: " + callback);
            if (thisOperation != currentOperationId || cancellationRequested || !isMatchSearchActive)
            {
                Debug.LogWarning("[BACKEND_MATCH] Ignoring stale GetMatchList callback because search was cancelled or replaced.");
                return;
            }

            if (!callback.IsSuccess())
            {
                FailMatchFlow("매치 카드 목록을 가져오지 못했습니다.", callback.ToString());
                return;
            }

            if (!TryFindMatchCard(callback, configuredInDate, out selectedMatchCard))
            {
                FailMatchFlow("해당 inDate의 매치 카드를 찾지 못했습니다.", "inDate=" + configuredInDate + ". 콘솔에서 값을 다시 확인해 주세요.");
                return;
            }

            Debug.Log("[BACKEND_MATCH] Matched card found. Title=" + selectedMatchCard.title +
                      ", inDate=" + selectedMatchCard.inDate +
                      ", type=" + selectedMatchCard.matchTypeName +
                      ", mode=" + selectedMatchCard.matchModeTypeName +
                      ", target players=" + selectedMatchCard.matchHeadCount);

            CacheMatchCards(callback);   // 파티원이 매칭 카드를 찾을 수 있게 저장

            // 로비에서 이미 매칭 서버에 접속해 있으면 바로 대기방 단계로 간다.
            if (matchServerAuthenticated) ProceedToRoomAndRequest();
            else if (matchServerSocketRequested) Debug.Log("[BACKEND_MATCH] Lobby match-server connection is in progress. Continuing after it completes.");
            else RequestMatchMakingServerConnection();
        });
    }

    private bool TryReadSelectedMode(out TacticalMatchMode mode)
    {
        mode = TacticalMatchMode.CLASSIC;
        if (selectedMatchModeText == null)
        {
            Debug.LogError("[BACKEND_MATCH] Selected mode TMP reference is missing in the Inspector.");
            return false;
        }

        string modeText = selectedMatchModeText.text.Trim().ToUpperInvariant();
        Debug.Log("[BACKEND_MATCH] Reading selected mode from TMP text: '" + modeText + "'.");
        switch (modeText)
        {
            case "CLASSIC": mode = TacticalMatchMode.CLASSIC; return true;
            case "ARCADE": mode = TacticalMatchMode.ARCADE; return true;
            case "RANK": mode = TacticalMatchMode.RANK; return true;
            default:
                Debug.LogError("[BACKEND_MATCH] Unsupported selected mode text: " + modeText);
                return false;
        }
    }

    private string GetConfiguredInDate(TacticalMatchMode mode)
    {
        switch (mode)
        {
            case TacticalMatchMode.CLASSIC: return classicMatchCardInDate;
            case TacticalMatchMode.ARCADE: return arcadeMatchCardInDate;
            case TacticalMatchMode.RANK: return rankMatchCardInDate;
            default: return string.Empty;
        }
    }

    private string GetModeDisplayName(TacticalMatchMode mode)
    {
        switch (mode)
        {
            case TacticalMatchMode.CLASSIC: return "클래식";
            case TacticalMatchMode.ARCADE: return "아케이드";
            case TacticalMatchMode.RANK: return "랭크";
            default: return "알 수 없는 모드";
        }
    }

    private List<string> GetSceneList(TacticalMatchMode mode)
    {
        switch (mode)
        {
            case TacticalMatchMode.CLASSIC: return classicMapSceneNames;
            case TacticalMatchMode.ARCADE: return arcadeMapSceneNames;
            case TacticalMatchMode.RANK: return rankMapSceneNames;
            default: return null;
        }
    }

    private bool ValidateSceneList(TacticalMatchMode mode)
    {
        List<string> scenes = GetSceneList(mode);
        if (scenes == null || scenes.Count == 0)
        {
            Debug.LogError("[BACKEND_MATCH] No scene names configured for mode: " + mode);
            return false;
        }

        for (int i = 0; i < scenes.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(scenes[i]))
            {
                Debug.LogError("[BACKEND_MATCH] Empty scene name at index " + i + " for mode " + mode);
                return false;
            }
            if (!Application.CanStreamedLevelBeLoaded(scenes[i]))
            {
                Debug.LogError("[BACKEND_MATCH] Scene is not in Build Settings / Build Profiles: " + scenes[i]);
                return false;
            }
        }
        Debug.Log("[BACKEND_MATCH] Scene list validated for " + mode + ". Count=" + scenes.Count);
        return true;
    }

    private bool TryFindMatchCard(BackendReturnObject callback, string targetInDate, out MatchCardInfo card)
    {
        card = null;
        try
        {
            LitJson.JsonData rows = callback.FlattenRows();
            Debug.Log("[BACKEND_MATCH] GetMatchList returned " + (rows == null ? 0 : rows.Count) + " flattened card(s).");
            if (rows == null || !rows.IsArray) return false;

            for (int index = 0; index < rows.Count; index++)
            {
                LitJson.JsonData row = rows[index];
                string inDate = ReadJsonField(row, "inDate");
                if (!string.Equals(inDate, targetInDate.Trim(), StringComparison.Ordinal)) continue;
                return TryParseMatchCardRow(row, out card);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[BACKEND_MATCH] Error parsing GetMatchList: " + exception);
        }
        return false;
    }

    // 매치 카드 한 줄을 읽는다. (TryFindMatchCard 와 파티 카드 저장에서 같이 사용)
    private bool TryParseMatchCardRow(LitJson.JsonData row, out MatchCardInfo card)
    {
        card = null;
        try
        {
            {
                string inDate = ReadJsonField(row, "inDate");
                string matchTypeText = ReadJsonField(row, "matchType");
                string matchModeText = ReadJsonField(row, "matchModeType");
                string headCountText = ReadJsonField(row, "matchHeadCount");
                int headCount;
                if (!int.TryParse(headCountText, out headCount) || headCount < 1)
                {
                    Debug.LogError("[BACKEND_MATCH] Invalid matchHeadCount in card " + inDate + ": " + headCountText);
                    return false;
                }

                MatchType parsedMatchType;
                MatchModeType parsedModeType;
                if (!Enum.TryParse(matchTypeText, true, out parsedMatchType))
                {
                    Debug.LogError("[BACKEND_MATCH] Unknown MatchType in match card: " + matchTypeText);
                    return false;
                }
                if (!Enum.TryParse(matchModeText, true, out parsedModeType))
                {
                    Debug.LogError("[BACKEND_MATCH] Unknown MatchModeType in match card: " + matchModeText);
                    return false;
                }

                card = new MatchCardInfo
                {
                    inDate = inDate,
                    title = ReadJsonField(row, "matchTitle"),
                    matchTypeName = matchTypeText,
                    matchModeTypeName = matchModeText,
                    matchHeadCount = headCount,
                    matchType = parsedMatchType,
                    matchModeType = parsedModeType
                };
                return true;
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[BACKEND_MATCH] Error parsing a match card row: " + exception);
        }
        return false;
    }

    private string ReadJsonField(LitJson.JsonData row, string key)
    {
        if (row == null || !row.IsObject || !row.ContainsKey(key)) return string.Empty;
        LitJson.JsonData value = row[key];
        if (value == null) return string.Empty;

        // FlattenRows normally returns simple values, but also tolerate the wrapped Dynamo-style format.
        if (value.IsObject)
        {
            if (value.ContainsKey("S")) return value["S"].ToString();
            if (value.ContainsKey("N")) return value["N"].ToString();
            if (value.ContainsKey("BOOL")) return value["BOOL"].ToString();
        }
        return value.ToString();
    }

    #endregion

    #region Matchmaking server events

    private void RegisterMatchEvents()
    {
        Backend.Match.OnJoinMatchMakingServer -= HandleJoinMatchMakingServer;
        Backend.Match.OnJoinMatchMakingServer += HandleJoinMatchMakingServer;
        Backend.Match.OnLeaveMatchMakingServer -= HandleLeaveMatchMakingServer;
        Backend.Match.OnLeaveMatchMakingServer += HandleLeaveMatchMakingServer;
        Backend.Match.OnMatchMakingRoomCreate -= HandleMatchMakingRoomCreate;
        Backend.Match.OnMatchMakingRoomCreate += HandleMatchMakingRoomCreate;
        Backend.Match.OnMatchMakingResponse -= HandleMatchMakingResponse;
        Backend.Match.OnMatchMakingResponse += HandleMatchMakingResponse;
        Backend.Match.OnSessionJoinInServer -= HandleSessionJoinInGameServer;
        Backend.Match.OnSessionJoinInServer += HandleSessionJoinInGameServer;
        Backend.Match.OnSessionListInServer -= HandleSessionListInGameServer;
        Backend.Match.OnSessionListInServer += HandleSessionListInGameServer;
        Backend.Match.OnMatchInGameAccess -= HandleMatchInGameAccess;
        Backend.Match.OnMatchInGameAccess += HandleMatchInGameAccess;
        Backend.Match.OnMatchInGameStart -= HandleMatchInGameStart;
        Backend.Match.OnMatchInGameStart += HandleMatchInGameStart;
        // 매칭 완료 후 씬 이동 전 끊김 감지 (인게임 중 끊김은 NetConnectionManager 가 따로 처리)
        Backend.Match.OnSessionOffline -= HandleSessionOfflineBeforeGame;
        Backend.Match.OnSessionOffline += HandleSessionOfflineBeforeGame;
        Backend.Match.OnLeaveInGameServer -= HandleLeaveInGameServerBeforeGame;
        Backend.Match.OnLeaveInGameServer += HandleLeaveInGameServerBeforeGame;
        Debug.Log("[BACKEND_MATCH] BACKND Match events registered.");
    }

    private void RequestMatchMakingServerConnection()
    {
        if (cancellationRequested || !isMatchSearchActive)
        {
            Debug.LogWarning("[BACKEND_MATCH] Skipping match-server connection because cancellation was requested.");
            FinishCancellationLocally();
            return;
        }

        Debug.Log("[BACKEND_MATCH] Calling Backend.Match.JoinMatchMakingServer().");
        ErrorInfo errorInfo;
        bool socketRequestAccepted = Backend.Match.JoinMatchMakingServer(out errorInfo);
        if (!socketRequestAccepted)
        {
            Debug.LogError("[BACKEND_MATCH] JoinMatchMakingServer request failed: " + errorInfo.Reason + " / " + errorInfo.Category);
            FailMatchFlow("매칭 서버 연결에 실패했습니다.", errorInfo.Reason);
            return;
        }

        matchServerSocketRequested = true;
        pollMatchEvents = true;
        Debug.Log("[BACKEND_MATCH] Match-server socket accepted. Waiting for OnJoinMatchMakingServer auth event. " + errorInfo.Reason);
    }

    private void HandleJoinMatchMakingServer(JoinChannelEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnJoinMatchMakingServer event received: " + args.ErrInfo.Reason + " / " + args.ErrInfo.Category);
        matchServerSocketRequested = false;
        if (args.ErrInfo.Category != ErrorCode.Success)
        {
            matchServerAuthenticated = false;
            PartyOnMatchServerConnection(false);
            if (isMatchSearchActive && !cancellationRequested) FailMatchFlow("매칭 서버 인증에 실패했습니다.", args.ErrInfo.Reason);
            else if (cancellationRequested) FinishCancellationLocally();
            else Debug.LogWarning("[BACKEND_MATCH] Lobby match-server connection failed. It will retry later. " + args.ErrInfo.Reason);
            return;
        }

        matchServerAuthenticated = true;
        PartyOnMatchServerConnection(true);

        // 로비 접속(파티 초대 받기용)만 한 경우: 여기서 끝
        if (!isMatchSearchActive && !cancellationRequested)
        {
            Debug.Log("[BACKEND_MATCH] Connected to the match server for the lobby (party invites).");
            return;
        }

        if (cancellationRequested || !isMatchSearchActive)
        {
            Debug.Log("[BACKEND_MATCH] Match server connected after cancellation. Keeping the lobby connection.");
            FinishCancelKeepConnection();
            return;
        }

        ProceedToRoomAndRequest();
    }

    // 매칭 서버에 접속된 상태에서: 대기방이 없으면 만들고, 있으면(파티방) 바로 매칭을 신청한다.
    private void ProceedToRoomAndRequest()
    {
        if (cancellationRequested || !isMatchSearchActive) return;

        if (waitingRoomCreated)
        {
            RequestMatchNow();
            return;
        }

        if (waitingRoomCreationRequested)
        {
            Debug.Log("[BACKEND_MATCH] Waiting-room creation is already underway; the match request will follow.");
            return;
        }

        waitingRoomCreationRequested = true;
        Debug.Log("[BACKEND_MATCH] Calling Backend.Match.CreateMatchRoom().");
        Backend.Match.CreateMatchRoom();
    }

    // 매칭 서버 연결이 끊겼다 (직접 나간 경우 포함)
    private void HandleLeaveMatchMakingServer(LeaveChannelEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnLeaveMatchMakingServer event received: " + (args != null && args.ErrInfo != null ? args.ErrInfo.Reason : ""));
        matchServerSocketRequested = false;
        matchServerAuthenticated = false;
        waitingRoomCreationRequested = false;
        waitingRoomCreated = false;
        PartyOnMatchServerConnection(false);

        // 매칭을 찾는 중에 끊겼으면 매칭을 멈춘다. (매칭 성사 뒤에는 인게임 서버로 진행하므로 상관없음)
        if (isMatchSearchActive && !enteringGame && !rematchInProgress && !cancellationRequested)
            FailMatchFlow("매칭 서버 연결이 끊어졌습니다.", "잠시 후 다시 시도해 주세요.");
    }

    private void HandleMatchMakingRoomCreate(MatchMakingInteractionEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnMatchMakingRoomCreate event received: " + args.ErrInfo);
        waitingRoomCreationRequested = false;
        if (args.ErrInfo != ErrorCode.Success)
        {
            PartyOnRoomCreated(false);
            if (isMatchSearchActive && !cancellationRequested) FailMatchFlow("대기방 생성에 실패했습니다.", args.ErrInfo.ToString());
            else if (cancellationRequested) FinishCancelKeepConnection();
            return;
        }

        waitingRoomCreated = true;
        PartyOnRoomCreated(true);   // 내가 방장인 대기방(파티방)이 생겼다

        // 파티 초대용으로 만든 방: 매칭은 하지 않는다.
        if (!isMatchSearchActive && !cancellationRequested) return;

        if (cancellationRequested || !isMatchSearchActive)
        {
            Debug.Log("[BACKEND_MATCH] Waiting room was created after cancellation.");
            FinishCancelKeepConnection();
            return;
        }

        RequestMatchNow();
    }

    // 대기방이 준비된 상태에서 매칭을 신청한다. (혼자면 혼자, 파티방이면 파티원과 같이)
    private void RequestMatchNow()
    {
        if (selectedMatchCard == null)
        {
            FailMatchFlow("매치 카드 정보가 없습니다.", "대기방은 준비됐지만 선택된 카드 데이터가 null입니다.");
            return;
        }

        string partyProblem = CheckPartyCanMatch(selectedMatchCard);
        if (!string.IsNullOrEmpty(partyProblem))
        {
            FailMatchFlow("파티로 매칭할 수 없습니다.", partyProblem);
            return;
        }

        matchRequestSent = true;
        SetPlayButtonLabel("매칭취소");
        AdvanceStage(MatchStage.Searching);   // 2단계: 상대 찾는 중
        PartyBroadcastMatchStart();           // 파티원에게 "매칭 시작" 알림
        Debug.Log("[BACKEND_MATCH] Calling RequestMatchMaking. Type=" + selectedMatchCard.matchType +
                  ", ModeType=" + selectedMatchCard.matchModeType + ", inDate=" + selectedMatchCard.inDate +
                  ", party=" + PartySizeForDisplay);
        Backend.Match.RequestMatchMaking(selectedMatchCard.matchType, selectedMatchCard.matchModeType, selectedMatchCard.inDate);
    }

    private void HandleMatchMakingResponse(MatchMakingResponseEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnMatchMakingResponse event received. ErrInfo=" + args.ErrInfo +
                  ", Reason=" + args.Reason + ", MatchCardIndate=" + args.MatchCardIndate);

        if (args.ErrInfo == ErrorCode.Match_InProgress)
        {
            if (!isMatchSearchActive && IsPartyMember) BeginMemberMatching(null, null);   // 파티장이 매칭을 시작했다
            Debug.Log("[BACKEND_MATCH] Matchmaking request accepted. The server is searching for opponents.");
            if (!cancellationRequested && selectedMatchCard != null) AdvanceStage(MatchStage.Searching);
            return;
        }

        if (args.ErrInfo == ErrorCode.Match_MatchMakingCanceled)
        {
            Debug.Log("[BACKEND_MATCH] Matchmaking cancellation confirmed by server.");
            matchRequestSent = false;
            if (rotatingCard && !cancellationRequested && !partyMemberMatching)
            {
                rotatingCard = false;
                MatchCardInfo next = FindCachedMatchCard(searchInDate);
                if (next != null) selectedMatchCard = next;
                RequestMatchNow();
                return;
            }
            rotatingCard = false;
            if (partyMemberMatching)
            {
                EndMemberMatching("파티장이 매칭을 취소했어요.");
                return;
            }
            PartyBroadcastMatchCancel();   // 파티원에게 "매칭 취소" 알림
            FinishCancelKeepConnection();  // 매칭 서버 접속은 유지, 파티방이면 방도 유지
            return;
        }

        if (args.ErrInfo != ErrorCode.Success)
        {
            FailMatchFlow("매칭 처리 중 오류가 발생했습니다.", args.Reason + " / " + args.ErrInfo);
            return;
        }

        // 파티원: 파티장이 시작한 매칭이 성사됐다. (매칭 시작 알림을 놓쳤어도 여기서 따라간다)
        if (IsPartyMember) BeginMemberMatching(args.MatchCardIndate, null);   // 이미 따라가는 중이면 성사된 카드로 모드만 확정
        rotatingCard = false;
        PartyRememberForAfterGame();   // 경기가 끝나고 로비에 돌아오면 파티를 다시 모은다

        // Match success wins a race against a cancellation request: the server has already matched us.
        cancellationRequested = false;
        isMatchSearchActive = true;
        GameChartData.Load();   // 긴급 잠금 차트 최신화
        matchRequestSent = false;
        enteringGame = true;
        matchedCardInDate = string.IsNullOrEmpty(args.MatchCardIndate) ? (selectedMatchCard != null ? selectedMatchCard.inDate : string.Empty) : args.MatchCardIndate;
        matchedRoomInfo = args.RoomInfo;
        matchSuccessAt = Time.unscaledTime;
        sceneLoadCommitted = false;
        AdvanceStage(MatchStage.Matched);   // 3단계: 매칭 완료
        SetPlayButtonLabel("방 입장 중...");
        if (playButton != null) playButton.interactable = false;
        Debug.Log("[BACKEND_MATCH] Match established. Shared inDate=" + matchedCardInDate +
                  ", room token=" + (matchedRoomInfo == null ? "null" : matchedRoomInfo.m_inGameRoomToken));

        if (matchedRoomInfo == null || matchedRoomInfo.m_inGameServerEndPoint == null)
        {
            FailMatchFlow("매칭은 성사됐지만 인게임 서버 정보가 없습니다.", "RoomInfo 또는 Endpoint가 null입니다.");
            return;
        }

        // Once the match is established, leave the matchmaking room before entering the in-game server.
        try
        {
            if (waitingRoomCreated)
            {
                Debug.Log("[BACKEND_MATCH] Leaving the matchmaking waiting room after match success.");
                Backend.Match.LeaveMatchRoom();
                waitingRoomCreated = false;
                PartyOnLeftRoomForGame();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] LeaveMatchRoom warning after match success: " + exception.Message);
        }

        ConnectToInGameServer();
    }

    private void ConnectToInGameServer()
    {
        if (matchedRoomInfo == null || matchedRoomInfo.m_inGameServerEndPoint == null)
        {
            FailMatchFlow("인게임 서버 정보가 없습니다.", "매칭 응답의 RoomInfo를 확인해 주세요.");
            return;
        }

        var endpoint = matchedRoomInfo.m_inGameServerEndPoint;
        Debug.Log("[BACKEND_MATCH] Calling JoinGameServer. Address=" + endpoint.m_address + ", Port=" + endpoint.m_port);
        ErrorInfo errorInfo;
        bool socketAccepted = Backend.Match.JoinGameServer(endpoint.m_address, endpoint.m_port, false, out errorInfo);
        if (!socketAccepted)
        {
            Debug.LogError("[BACKEND_MATCH] JoinGameServer request failed: " + errorInfo.Reason + " / " + errorInfo.Category);
            FailMatchFlow("게임 서버 연결 요청에 실패했습니다.", errorInfo.Reason);
            return;
        }

        gameServerJoinRequested = true;
        pollMatchEvents = true;
        Debug.Log("[BACKEND_MATCH] In-game server socket accepted; waiting for OnSessionJoinInServer.");
    }

    private void HandleSessionJoinInGameServer(JoinChannelEventArgs args)
    {
        // 재접속(JoinGameServer isReconnect=true) 중에는 JoinGameRoom을 호출하면 InvalidOperation 오류가 난다. NetConnectionManager가 처리한다.
        if (InGameNet.IsReconnecting) return;
        if (!enteringGame || sceneLoadCommitted) return;   // 매칭 완료 전이거나(재매칭 등) 이미 입장 진행 중이면 무시
        Debug.Log("[BACKEND_MATCH] OnSessionJoinInServer event received: " + args.ErrInfo.Reason + " / " + args.ErrInfo.Category);
        if (args.ErrInfo.Category != ErrorCode.Success)
        {
            FailMatchFlow("게임 서버 인증에 실패했습니다.", args.ErrInfo.Reason);
            return;
        }

        if (matchedRoomInfo == null || string.IsNullOrEmpty(matchedRoomInfo.m_inGameRoomToken))
        {
            FailMatchFlow("게임방 토큰이 없습니다.", "OnSessionJoinInServer 성공 후 RoomToken을 확인할 수 없습니다.");
            return;
        }

        Debug.Log("[BACKEND_MATCH] In-game server authenticated. Calling JoinGameRoom with server-issued room token.");
        Backend.Match.JoinGameRoom(matchedRoomInfo.m_inGameRoomToken);
    }

    private void HandleSessionListInGameServer(MatchInGameSessionListEventArgs args)
    {
        // 재접속 때 받는 유저 목록은 InGameNet이 처리한다. (매칭 UI/실패 처리가 끼어들지 않게 한다)
        if (InGameNet.IsReconnecting) return;
        if (!enteringGame || sceneLoadCommitted) return;   // 매칭 완료 전이거나(재매칭 등) 이미 입장 진행 중이면 무시
        Debug.Log("[BACKEND_MATCH] OnSessionListInServer event received: " + args.ErrInfo);
        if (args.ErrInfo != ErrorCode.Success)
        {
            FailMatchFlow("게임방 접속 후 유저 목록을 받지 못했습니다.", args.ErrInfo.ToString());
            return;
        }

        joinedGameSessionIds.Clear();
        joinedGameRecords.Clear();
        if (args.GameRecords != null)
        {
            foreach (MatchUserGameRecord record in args.GameRecords)
            {
                if (record == null || record.m_sessionId == null) continue;
                joinedGameSessionIds.Add(record.m_sessionId.ToString());
                joinedGameRecords[record.m_sessionId.ToString()] = record;
            }
        }
        UpdateInGamePlayerCount("게임방에 접속했습니다. 다른 참가자의 접속을 기다립니다.");
        Debug.Log("[BACKEND_MATCH] Initial in-game session list received. Connected players=" + joinedGameSessionIds.Count);
    }

    private void HandleMatchInGameAccess(MatchInGameSessionEventArgs args)
    {
        Debug.Log("[BACKEND_MATCH] OnMatchInGameAccess event received: " + args.ErrInfo);
        if (!enteringGame || sceneLoadCommitted) return;   // 매칭 완료 전이거나(재매칭 등) 이미 입장 진행 중이면 무시
        if (args.ErrInfo != ErrorCode.Success || args.GameRecord == null || args.GameRecord.m_sessionId == null)
        {
            Debug.LogWarning("[BACKEND_MATCH] Ignoring incomplete in-game access event.");
            return;
        }

        string sessionId = args.GameRecord.m_sessionId.ToString();
        bool added = joinedGameSessionIds.Add(sessionId);
        joinedGameRecords[sessionId] = args.GameRecord;
        if (added)
        {
            Debug.Log("[BACKEND_MATCH] Player connected to the game room. Session=" + sessionId + ", count=" + joinedGameSessionIds.Count);
            UpdateInGamePlayerCount("참가 플레이어가 게임방에 접속했습니다.");
        }
        else
        {
            Debug.Log("[BACKEND_MATCH] Duplicate game-room access event ignored for session=" + sessionId);
        }
    }

    // 게임방에 모인 인원이 바뀌면 3~4단계의 인원 글자만 갱신한다. (문구는 그대로)
    private void UpdateInGamePlayerCount(string logMessage)
    {
        Debug.Log("[BACKEND_MATCH] " + logMessage + " (" + joinedGameSessionIds.Count + ")");
        if (shownStage >= MatchStage.Matched) RefreshStageText();
    }

    private void HandleMatchInGameStart()
    {
        Debug.Log("[BACKEND_MATCH] OnMatchInGameStart event received from BACKND.");
        if (!enteringGame || rematchInProgress)
        {
            Debug.LogWarning("[BACKEND_MATCH] OnMatchInGameStart ignored: no matched room (cancelled or re-matching).");
            return;
        }
        if (gameStartHandled)
        {
            Debug.LogWarning("[BACKEND_MATCH] Duplicate OnMatchInGameStart event ignored.");
            return;
        }
        gameStartHandled = true;

        List<string> sceneNames = GameChartData.OpenMaps(GetSceneList(selectedMode));   // 긴급 잠금 맵 제외
        if (sceneNames == null || sceneNames.Count == 0)
        {
            FailMatchFlow("게임 시작 이벤트를 받았지만 맵 목록이 비어 있습니다.", "모드=" + selectedMode);
            return;
        }

        string roomToken = matchedRoomInfo != null ? matchedRoomInfo.m_inGameRoomToken : string.Empty;
        int sceneIndex = GetStableSceneIndex(roomToken + "|" + matchedCardInDate + "|" + selectedMode, sceneNames.Count);
        string chosenScene = sceneNames[sceneIndex];
        string cardScene = SceneOfCard(matchedCardInDate);   // 맵별 대기열에서 성사됐으면 그 카드의 맵
        if (!string.IsNullOrEmpty(cardScene)) { chosenScene = cardScene; sceneNames = new List<string> { cardScene }; }
        foreach (string name in sceneNames)
        {
            if (Application.CanStreamedLevelBeLoaded(name)) continue;
            FailMatchFlow("선택한 맵 씬을 불러올 수 없습니다.", name + " 씬을 Build Settings / Build Profiles에 추가해 주세요.");
            return;
        }

        isMatchSearchActive = false;
        enteringGame = true;
        SetPlayButtonLabel("게임 입장 중...");
        AdvanceStage(MatchStage.Entering);   // 4단계: 전장에 들어가는 중
        Debug.Log("[BACKEND_MATCH] Game start. RoomToken=" + roomToken + ", inDate=" + matchedCardInDate + ", mode=" + selectedMode);
        // 참가자 명단(세션ID/닉네임) 수집 + 레드/블루 팀 배정을 마친 뒤 씬을 이동한다. (씬이 바뀌어도 InGameNet은 유지)
        // 매치 카드 방식(Point = 랭크전 / MMR = 일반)도 함께 넘긴다. 캐릭터 선택에서 팀원 중복 선택 금지 여부를 정할 때 쓴다.
        MatchType matchedCardType = selectedMatchCard != null ? selectedMatchCard.matchType : MatchType.MMR;
        InGameNet.Ensure().PrepareFromMatch(joinedGameRecords.Values, selectedMode, chosenScene, roomToken, matchedCardInDate, matchedCardType);

        // "전장에 들어가는 중" 을 최소 minEnteringSeconds 보여 준 뒤 씬을 불러온다. 그 사이 누가 끊기면 다시 매칭한다.
        // 씬을 미리 불러 두고, 모든 참가자가 불러오기를 끝냈을 때 같이 이동한다. (먼저 들어가서 기다리는 유저가 생기지 않게)
        enterRoutine = StartCoroutine(Co_EnterBattlefield(chosenScene));
    }


    private IEnumerator Co_EnterBattlefield(string sceneName)
    {
        // 4단계 문구가 실제로 화면에 뜬 뒤 최소 시간을 기다린다. (앞 단계 문구도 최소 시간씩 보여 준 다음)
        while (shownStage < MatchStage.Entering || Time.unscaledTime - shownStageAt < minEnteringSeconds)
        {
            if (shownStage == MatchStage.None) ShowStage(MatchStage.Entering);   // 단계 표시가 멈췄어도 마지막 문구는 반드시 보여 준다
            yield return null;
        }

        enterRoutine = null;
        sceneLoadCommitted = true;   // 여기부터는 씬을 불러온다. (이후 끊김은 인게임 재접속/이탈 처리가 담당)
        yield return Co_LoadMatchSceneTogether(sceneName);
    }

    // ── 매칭 완료 후 끊김 → 다시 매칭 ──────────────────────────────────────────

    // 매칭 완료 후 씬을 불러오기 전에 누군가(나 포함) 접속이 끊겼다.
    private void HandleSessionOfflineBeforeGame(MatchInGameSessionEventArgs args)
    {
        if (!enteringGame || sceneLoadCommitted || rematchInProgress || InGameNet.IsReconnecting) return;
        string who = args != null && args.GameRecord != null ? args.GameRecord.m_nickname : "?";
        RestartMatchAfterDrop("참가자 연결 끊김: " + who);
    }

    // 매칭 완료 후 씬을 불러오기 전에 내 인게임 서버 연결이 끊겼다.
    private void HandleLeaveInGameServerBeforeGame(MatchInGameSessionEventArgs args)
    {
        if (!enteringGame || sceneLoadCommitted || rematchInProgress || InGameNet.IsReconnecting) return;
        RestartMatchAfterDrop("인게임 서버 연결 끊김");
    }

    // 매칭 완료 후 일정 시간 안에 모든 참가자가 게임방에 모이지 않았다. (누군가 접속 도중 튕김)
    private void CheckGameRoomGatherTimeout()
    {
        if (!enteringGame || gameStartHandled || rematchInProgress || matchSuccessAt < 0f) return;
        if (Time.unscaledTime - matchSuccessAt < gameRoomGatherTimeout) return;
        RestartMatchAfterDrop("게임방에 모든 참가자가 모이지 않음 (" + gameRoomGatherTimeout + "초)");
    }

    // 지금 매칭을 정리하고, 안내 문구를 잠깐 보여 준 뒤 처음부터 다시 매칭한다.
    private void RestartMatchAfterDrop(string reason)
    {
        if (rematchInProgress) return;
        rematchInProgress = true;
        Debug.LogWarning("[BACKEND_MATCH] 씬 이동 전 끊김 감지 → 다시 매칭합니다. 이유: " + reason);

        if (enterRoutine != null) { StopCoroutine(enterRoutine); enterRoutine = null; }

        // 인게임 준비 정리 (재접속 관리자가 끊김으로 착각하지 않도록 먼저 매치를 닫는다)
        enteringGame = false;
        gameStartHandled = false;
        if (InGameNet.Instance != null && InGameNet.Instance.HasActiveMatch) InGameNet.Instance.EndMatch();

        // 서버 정리: 게임 서버 → 대기방 → 매칭 서버
        LeaveAllMatchServers();

        matchServerSocketRequested = false;
        matchServerAuthenticated = false;
        waitingRoomCreationRequested = false;
        waitingRoomCreated = false;
        matchRequestSent = false;
        cancellationRequested = false;
        matchedRoomInfo = null;
        matchedCardInDate = null;
        matchSuccessAt = -1f;
        joinedGameSessionIds.Clear();
        joinedGameRecords.Clear();

        // 파티로 매칭된 경우: 각자 혼자 다시 매칭하지 않고, 로비에서 파티를 다시 모은 뒤 파티장이 다시 시작한다.
        if (PartyWasInLastMatch)
        {
            FinishCancellationLocally();
            SetMatchStatus(GetModeDisplayName(selectedMode) + " 매칭", "-", "연결이 끊긴 플레이어가 있어 매칭이 취소됐어요.\n파티를 다시 모으는 중이에요.");
            SetMatchPanelVisible(true);
            PartyStartRestoreNow();
            return;
        }

        // 매칭은 계속 진행 중인 상태로 둔다. (이 사이에 버튼을 누르면 취소된다)
        isMatchSearchActive = true;
        GameChartData.Load();   // 긴급 잠금 차트 최신화
        currentOperationId++;
        int restartOperation = currentOperationId;

        StopStages();
        SetPlayButtonLabel("매칭취소");
        UpdatePlayButtonInteractable();
        SetMatchPanelVisible(true);
        SetMatchStatus(GetModeDisplayName(selectedMode) + " 매칭", string.Empty, rematchNoticeText);

        StartCoroutine(Co_RestartMatchSearch(restartOperation));
    }

    private IEnumerator Co_RestartMatchSearch(int restartOperation)
    {
        yield return new WaitForSecondsRealtime(rematchDelaySeconds);   // 서버 정리 시간 + 안내 문구 보여 주기
        rematchInProgress = false;

        // 기다리는 동안 매칭을 취소했으면 다시 시작하지 않는다.
        if (restartOperation != currentOperationId || !isMatchSearchActive) yield break;
        BeginMatchSearch();
    }

    private void LeaveAllMatchServers()
    {
        try
        {
            if (gameServerJoinRequested) Backend.Match.LeaveGameServer();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] LeaveGameServer exception: " + exception.Message);
        }
        gameServerJoinRequested = false;

        try
        {
            if (waitingRoomCreated) Backend.Match.LeaveMatchRoom();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] LeaveMatchRoom exception: " + exception.Message);
        }

        try
        {
            if (matchServerSocketRequested || matchServerAuthenticated) Backend.Match.LeaveMatchMakingServer();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] LeaveMatchMakingServer exception: " + exception.Message);
        }
    }

    // 인스펙터의 Loading Panel(GameObject)에 끌어다 놓은 패널을 쓴다. 패널에 MatchLoadingPanel 이 없으면 자동으로 붙인다.
    // 비워 두면 검은 화면 + LOADING 글자를 자동으로 만든다.
    private MatchLoadingPanel ResolveLoadingPanel()
    {
        if (loadingPanel != null)
        {
            var controller = loadingPanel.GetComponent<MatchLoadingPanel>();
            if (controller == null) controller = loadingPanel.AddComponent<MatchLoadingPanel>();
            controller.panelRoot = loadingPanel;
            return controller;
        }

        var go = new GameObject("MatchLoadingPanel(auto)");
        return go.AddComponent<MatchLoadingPanel>();
    }

    private IEnumerator Co_LoadMatchSceneTogether(string sceneName)
    {
        var panel = ResolveLoadingPanel();
        if (loadingPanel != null)
        {
            // 직접 만든 로딩 패널이면 마지막 문구를 "전장에 들어가는 중..." 으로 통일한다. (자동 생성 화면은 한글 폰트가 없어 영어 유지)
            panel.loadingMessage = stageEnteringText;
            panel.waitingMessage = stageEnteringText;
        }
        panel.Show();

        var net = InGameNet.Ensure();
        var operation = SceneManager.LoadSceneAsync(sceneName);
        if (operation == null)
        {
            Debug.LogError("[BACKEND_MATCH] LoadSceneAsync 실패: " + sceneName);
            SceneManager.LoadScene(sceneName);
            yield break;
        }
        operation.allowSceneActivation = false;        // 90% 에서 멈추고 입장 신호를 기다린다

        while (operation.progress < 0.9f)
        {
            panel.SetProgress(Mathf.Clamp01(operation.progress / 0.9f));
            yield return null;
        }
        panel.SetProgress(1f);

        // 내 로딩 끝 → 모두에게 알리고, 모두 끝날 때까지 기다린다.
        net.ReportSceneLoaded(sceneLoadSyncTimeout + 10f);
        Debug.Log("[BACKEND_MATCH] 씬 로딩 완료(" + sceneName + "). 다른 유저를 기다립니다.");

        float waitStart = Time.unscaledTime;
        while (!net.AllSceneLoaded && Time.unscaledTime - waitStart < sceneLoadSyncTimeout)
        {
            panel.SetWaiting(net.SceneLoadedCount, net.SceneLoadTargetCount);
            yield return null;
        }

        if (!net.AllSceneLoaded)
            Debug.LogWarning("[BACKEND_MATCH] 일부 유저의 로딩 완료 신호를 못 받았지만 대기 시간(" + sceneLoadSyncTimeout + "초)이 지나 입장합니다.");
        else
            Debug.Log("[BACKEND_MATCH] 모든 유저 로딩 완료. 인게임 씬으로 이동합니다.");

        panel.SetWaiting(net.SceneLoadedCount, net.SceneLoadTargetCount);
        operation.allowSceneActivation = true;
    }

    #endregion

    #region Cancellation and errors

    private void CancelCurrentMatchSearch()
    {
        if (!isMatchSearchActive && !matchRequestSent)
        {
            Debug.LogWarning("[BACKEND_MATCH] Cancel requested, but there is no active match search.");
            return;
        }

        if (partyMemberMatching)
        {
            Debug.Log("[BACKEND_MATCH] Party members cannot cancel the host's matchmaking.");
            return;
        }

        Debug.Log("[BACKEND_MATCH] Cancellation requested by the player.");
        cancellationRequested = true;
        currentOperationId++;
        StopStages();
        SetMatchStatus(GetModeDisplayName(selectedMode) + " 매칭 취소", "-", "매칭 취소 요청을 처리하고 있습니다.");

        if (rotatingCard)
        {
            rotatingCard = false;   // 이미 취소 요청을 보냈으므로 응답만 기다린다
            return;
        }

        if (matchRequestSent)
        {
            Debug.Log("[BACKEND_MATCH] Calling Backend.Match.CancelMatchMaking().");
            Backend.Match.CancelMatchMaking();
            // Keep polling until OnMatchMakingResponse returns Match_MatchMakingCanceled.
            return;
        }

        if (waitingRoomCreationRequested || matchServerSocketRequested)
        {
            Debug.Log("[BACKEND_MATCH] Waiting for the pending server event so the cancellation can be finished safely.");
            return;
        }

        FinishCancelKeepConnection();
    }

    // 매칭 취소 마무리: 매칭 서버 접속은 유지한다. (로비에서 파티 초대를 받기 위해)
    // 혼자 쓰던 대기방은 나가고, 파티방이면 파티가 유지되도록 그대로 둔다.
    private void FinishCancelKeepConnection()
    {
        try
        {
            if (waitingRoomCreated && !PartyKeepsRoom)
            {
                Debug.Log("[BACKEND_MATCH] Leaving the solo waiting room (keeping the match-server connection).");
                Backend.Match.LeaveMatchRoom();
                waitingRoomCreated = false;
                PartyOnRoomLeftByMe();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] LeaveMatchRoom exception: " + exception.Message);
        }

        Debug.Log("[BACKEND_MATCH] Match search state reset after cancellation (connection kept).");
        isMatchSearchActive = false;
        waitingRoomCreationRequested = false;
        matchRequestSent = false;
        cancellationRequested = false;
        enteringGame = false;
        gameStartHandled = false;
        rematchInProgress = false;
        partyMemberMatching = false;
        matchSuccessAt = -1f;
        selectedMatchCard = null;
        matchedRoomInfo = null;
        matchedCardInDate = null;
        StopStages();
        SetPlayButtonLabel(PartyIdlePlayLabel);
        SetMatchPanelVisible(false);
        UpdatePlayButtonInteractable();
    }

    private void LeaveWaitingRoomThenServer()
    {
        try
        {
            if (waitingRoomCreated)
            {
                Debug.Log("[BACKEND_MATCH] Leaving matchmaking waiting room.");
                Backend.Match.LeaveMatchRoom();
                waitingRoomCreated = false;
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[BACKEND_MATCH] LeaveMatchRoom exception: " + exception);
        }
        LeaveMatchMakingServerAndReset();
    }

    private void LeaveMatchMakingServerAndReset()
    {
        try
        {
            if (matchServerSocketRequested || matchServerAuthenticated)
            {
                Debug.Log("[BACKEND_MATCH] Calling Backend.Match.LeaveMatchMakingServer().");
                Backend.Match.LeaveMatchMakingServer();
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[BACKEND_MATCH] LeaveMatchMakingServer exception: " + exception);
        }

        FinishCancellationLocally();
    }

    private void FinishCancellationLocally()
    {
        Debug.Log("[BACKEND_MATCH] Match search state reset after cancellation.");
        isMatchSearchActive = false;
        matchServerSocketRequested = false;
        matchServerAuthenticated = false;
        waitingRoomCreationRequested = false;
        waitingRoomCreated = false;
        matchRequestSent = false;
        cancellationRequested = false;
        enteringGame = false;
        rematchInProgress = false;
        partyMemberMatching = false;
        matchSuccessAt = -1f;
        selectedMatchCard = null;
        matchedRoomInfo = null;
        matchedCardInDate = null;
        StopStages();
        SetPlayButtonLabel(PartyIdlePlayLabel);
        SetMatchPanelVisible(false);
        UpdatePlayButtonInteractable();
    }

    private void FailMatchFlow(string userMessage, string detail)
    {
        Debug.LogError("[BACKEND_MATCH] Match flow failed: " + userMessage + " | Detail: " + detail);
        isMatchSearchActive = false;
        cancellationRequested = true;
        matchRequestSent = false;
        StopStages();
        if (enterRoutine != null) { StopCoroutine(enterRoutine); enterRoutine = null; }
        try
        {
            // 매칭 완료 후 실패했다면 인게임 서버에서도 나가야 다시 매칭할 수 있다.
            if (gameServerJoinRequested) Backend.Match.LeaveGameServer();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] Cleanup LeaveGameServer exception: " + exception.Message);
        }
        gameServerJoinRequested = false;
        matchSuccessAt = -1f;
        try
        {
            // 혼자 쓰던 대기방은 나간다. 파티방은 파티가 유지되도록 남겨 둔다.
            if (waitingRoomCreated && !PartyKeepsRoom)
            {
                Backend.Match.LeaveMatchRoom();
                waitingRoomCreated = false;
                PartyOnRoomLeftByMe();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[BACKEND_MATCH] Cleanup LeaveMatchRoom exception: " + exception.Message);
        }
        // 매칭 서버 접속은 유지한다. (로비에서 파티 초대를 받기 위해. 끊겨 있으면 로비가 다시 접속한다)

        waitingRoomCreationRequested = false;
        enteringGame = false;
        gameStartHandled = false;
        rematchInProgress = false;
        cancellationRequested = false;
        partyMemberMatching = false;
        PartyOnMatchFailed();
        SetPlayButtonLabel(PartyIdlePlayLabel);
        SetMatchStatus("매칭 오류", "-", userMessage + "\n" + detail);
        SetMatchPanelVisible(true);
        UpdatePlayButtonInteractable();
    }

    #endregion

    #region Shared scene selection

    private int GetStableSceneIndex(string sharedKey, int sceneCount)
    {
        if (sceneCount <= 1) return 0;

        // Stable FNV-1a hash: unlike string.GetHashCode(), this produces the same result on every client.
        unchecked
        {
            uint hash = 2166136261;
            string value = string.IsNullOrEmpty(sharedKey) ? "TacticalArenaFallback" : sharedKey;
            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash *= 16777619;
            }
            return (int)(hash % (uint)sceneCount);
        }
    }

    #endregion

    #region Scene reference transfer

    private void AbsorbSceneReferences(BACKEND_MATCH sceneComponent)
    {
        if (sceneComponent == null) return;
        Debug.Log("[BACKEND_MATCH] Absorbing Inspector references from scene component: " + sceneComponent.gameObject.name);

        if (sceneComponent.playButton != null) playButton = sceneComponent.playButton;
        if (sceneComponent.playButtonLabel != null) playButtonLabel = sceneComponent.playButtonLabel;
        if (sceneComponent.selectedMatchModeText != null) selectedMatchModeText = sceneComponent.selectedMatchModeText;
        if (sceneComponent.matchStatusPanel != null) matchStatusPanel = sceneComponent.matchStatusPanel;
        if (sceneComponent.matchStatusTitleText != null) matchStatusTitleText = sceneComponent.matchStatusTitleText;
        if (sceneComponent.matchPlayerCountText != null) matchPlayerCountText = sceneComponent.matchPlayerCountText;
        if (sceneComponent.matchProgressText != null) matchProgressText = sceneComponent.matchProgressText;
        if (sceneComponent.loadingPanel != null) loadingPanel = sceneComponent.loadingPanel;

        if (!string.IsNullOrWhiteSpace(sceneComponent.classicMatchCardInDate)) classicMatchCardInDate = sceneComponent.classicMatchCardInDate;
        if (!string.IsNullOrWhiteSpace(sceneComponent.arcadeMatchCardInDate)) arcadeMatchCardInDate = sceneComponent.arcadeMatchCardInDate;
        if (!string.IsNullOrWhiteSpace(sceneComponent.rankMatchCardInDate)) rankMatchCardInDate = sceneComponent.rankMatchCardInDate;
        if (sceneComponent.classicMapSceneNames != null && sceneComponent.classicMapSceneNames.Count > 0) classicMapSceneNames = new List<string>(sceneComponent.classicMapSceneNames);
        if (sceneComponent.arcadeMapSceneNames != null && sceneComponent.arcadeMapSceneNames.Count > 0) arcadeMapSceneNames = new List<string>(sceneComponent.arcadeMapSceneNames);
        if (sceneComponent.rankMapSceneNames != null && sceneComponent.rankMapSceneNames.Count > 0) rankMapSceneNames = new List<string>(sceneComponent.rankMapSceneNames);
        if (sceneComponent.mapCards != null && sceneComponent.mapCards.Count > 0) mapCards = new List<MapCard>(sceneComponent.mapCards);

        if (sceneComponent.playButton != null) playButtonListenerAdded = false;
        SetupPlayButton();
        UpdatePlayButtonInteractable();
        Debug.Log("[BACKEND_MATCH] Scene UI references transferred successfully.");
    }

    #endregion
}
