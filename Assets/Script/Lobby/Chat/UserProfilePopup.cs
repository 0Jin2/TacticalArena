using System;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// UserProfilePopup : 로비 채팅에서 다른 유저의 프로필 그림을 누르면 열리는 "그 유저의 프로필" 창
//
//  화면 (내 프로필 상세 창과 같은 모양, [게임 기록] 탭 없이 프로필만)
//   - 위쪽 : 프로필 그림, 닉네임, 레벨
//            [친구 추가] [차단] [신고] 버튼 + 결과 안내 한 줄
//   - 아래쪽 : 최고 랭크 / 킬·데스 / 승률 카드
//              (아직 전적을 저장하는 기능이 없어서 "기록 없음 / 0" 으로 보인다)
//
//  버튼
//   - [친구 추가] : 뒤끝 친구 요청 (닉네임 → 유저 찾기 → 친구 요청)
//   - [차단]      : 뒤끝챗 차단 (서버에 저장). 차단하면 그 유저의 채팅이 로비 채팅에 보이지 않는다.
//                   이미 차단한 유저면 [차단 해제] 로 바뀐다.
//   - [신고]      : 이 창을 닫고, 누른 채팅 메시지로 채팅 신고 창을 연다. (채팅 관련 사유만)
//
//  레벨 : 뒤끝 UserInfo 테이블의 level 칸 (다른 유저 데이터를 읽으므로 콘솔에서 테이블이 "공개" 여야 함)
//
//  배치: UserProfile_BG (창 전체, 처음엔 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────

public class UserProfilePopup : MonoBehaviour
{
    [Header("창")]
    [SerializeField] private GameObject popupRoot;      // 창 전체 (비우면 이 오브젝트)
    [SerializeField] private Button closeButton;        // 오른쪽 위 X

    [Header("위쪽 기본 정보")]
    [SerializeField] private Image iconImage;
    [SerializeField] private Image frameImage;
    [SerializeField] private TMP_Text nicknameText;
    [SerializeField] private TMP_Text levelText;

    [Header("버튼")]
    [SerializeField] private Button friendButton;       // [친구 추가]
    [SerializeField] private TMP_Text friendButtonText;
    [SerializeField] private Button blockButton;        // [차단] / [차단 해제]
    [SerializeField] private TMP_Text blockButtonText;
    [SerializeField] private Button reportButton;       // [신고]
    [SerializeField] private TMP_Text statusText;       // 결과 안내 한 줄

    [Header("전적 요약 (아직 저장 기능 없음 → 기록 없음 / 0)")]
    [SerializeField] private Image bestRankIcon;
    [SerializeField] private TMP_Text bestRankText;
    [SerializeField] private TMP_Text kdText;
    [SerializeField] private TMP_Text killDeathText;
    [SerializeField] private TMP_Text winRateText;
    [SerializeField] private TMP_Text winLoseText;
    [SerializeField] private Sprite unrankedIcon;

    [Header("설정")]
    [SerializeField] private string userInfoTable = "UserInfo";   // 레벨을 읽을 뒤끝 테이블
    [SerializeField] private Color normalStatusColor = new Color(0.25f, 0.3f, 0.42f, 1f);
    [SerializeField] private Color errorStatusColor = new Color(0.85f, 0.25f, 0.25f, 1f);

    private static UserProfilePopup current;

    private string nickname;
    private string targetInDate;          // 친구 요청에 쓰는 유저 inDate (닉네임으로 찾음)
    private PlayerReportPopup.ChatTarget reportTarget;
    private bool friendBusy;
    private bool friendRequested;
    private bool blockBusy;
    private int openSerial;               // 창을 다시 열었을 때 예전 서버 응답을 무시하기 위한 번호
    private bool initialized;

    private GameObject Root => popupRoot != null ? popupRoot : gameObject;

    // ─────────────────────────────────────────────────────────────────────
    // 열기 / 닫기
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>다른 유저의 프로필 창 열기 (로비 채팅 줄의 프로필 그림)</summary>
    public static bool Open(string nickname, Sprite icon, Sprite frame, PlayerReportPopup.ChatTarget reportTarget)
    {
        if (string.IsNullOrEmpty(nickname)) return false;
        if (current == null) current = FindFirstObjectByType<UserProfilePopup>(FindObjectsInactive.Include);
        if (current == null)
        {
            Debug.LogWarning("[UserProfilePopup] 이 씬에 유저 프로필 창이 없어요.");
            return false;
        }
        current.Show(nickname, icon, frame, reportTarget);
        return true;
    }

    private void Awake()
    {
        current = this;
        Init();
    }

    private void OnEnable()
    {
        LobbyChat.BlockChanged += OnBlockChanged;
    }

    private void OnDisable()
    {
        LobbyChat.BlockChanged -= OnBlockChanged;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }

    private void Init()
    {
        if (initialized) return;
        initialized = true;
        GameSettingsRuntime.Ensure();

        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (friendButton != null) friendButton.onClick.AddListener(OnClickFriend);
        if (blockButton != null) blockButton.onClick.AddListener(OnClickBlock);
        if (reportButton != null) reportButton.onClick.AddListener(OnClickReport);
    }

    private void Show(string targetNickname, Sprite icon, Sprite frame, PlayerReportPopup.ChatTarget target)
    {
        Init();
        openSerial++;
        nickname = targetNickname;
        reportTarget = target;
        targetInDate = null;
        friendBusy = false;
        friendRequested = false;
        blockBusy = false;

        if (iconImage != null && icon != null) iconImage.sprite = icon;
        if (frameImage != null && frame != null) frameImage.sprite = frame;
        if (nicknameText != null) nicknameText.text = nickname;
        if (levelText != null) levelText.text = "Lv. -";

        ShowEmptyStats();
        SetStatus("", false);
        RefreshButtons();

        Root.SetActive(true);
        LoadUser(openSerial);
    }

    public void Close()
    {
        Root.SetActive(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 유저 정보 (inDate + 레벨)
    // ─────────────────────────────────────────────────────────────────────

    private void LoadUser(int serial)
    {
        if (!Backend.IsInitialized) return;
        string target = nickname;

        Backend.Social.GetUserInfoByNickName(target, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null || serial != openSerial) return;
            try
            {
                if (bro != null && bro.IsSuccess())
                {
                    JsonData json = bro.GetReturnValuetoJSON();
                    if (json != null && json.ContainsKey("row") && json["row"].ContainsKey("inDate"))
                        targetInDate = json["row"]["inDate"].ToString();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[UserProfilePopup] 유저 정보를 읽지 못했어요: " + e.Message);
            }

            if (string.IsNullOrEmpty(targetInDate)) return;
            LoadLevel(serial, targetInDate);
        }));
    }

    private void LoadLevel(int serial, string inDate)
    {
        Where where = new Where();
        where.Equal("owner_inDate", inDate);
        Backend.GameData.Get(userInfoTable, where, 1, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null || serial != openSerial) return;
            try
            {
                if (bro == null || !bro.IsSuccess()) return;
                JsonData rows = bro.FlattenRows();
                if (rows == null || rows.Count == 0 || !rows[0].ContainsKey("level")) return;
                int level;
                if (int.TryParse(rows[0]["level"].ToString(), out level) && levelText != null)
                    levelText.text = "Lv. " + level;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[UserProfilePopup] 레벨을 읽지 못했어요: " + e.Message);
            }
        }));
    }

    // 아직 전적 저장 기능이 없어서 빈 값으로 보여 준다
    private void ShowEmptyStats()
    {
        if (bestRankText != null) bestRankText.text = "기록 없음";
        if (bestRankIcon != null)
        {
            if (unrankedIcon != null) bestRankIcon.sprite = unrankedIcon;
            bestRankIcon.color = new Color(1f, 1f, 1f, 0.35f);
        }
        if (kdText != null) kdText.text = "0.00";
        if (killDeathText != null) killDeathText.text = "0 킬 · 0 데스";
        if (winRateText != null) winRateText.text = "0%";
        if (winLoseText != null) winLoseText.text = "0승 0패";
    }

    // ─────────────────────────────────────────────────────────────────────
    // [친구 추가]
    // ─────────────────────────────────────────────────────────────────────

    private void OnClickFriend()
    {
        if (friendBusy || friendRequested) return;
        if (!Backend.IsInitialized)
        {
            SetStatus("로그인 후 이용할 수 있어요.", true);
            return;
        }

        friendBusy = true;
        RefreshButtons();
        SetStatus("친구 신청을 보내는 중...", false);

        int serial = openSerial;
        if (!string.IsNullOrEmpty(targetInDate))
        {
            SendFriendRequest(serial, targetInDate);
            return;
        }

        // 아직 유저를 못 찾았으면 닉네임으로 먼저 찾는다
        Backend.Social.GetUserInfoByNickName(nickname, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null || serial != openSerial) return;
            string inDate = null;
            try
            {
                if (bro != null && bro.IsSuccess())
                {
                    JsonData json = bro.GetReturnValuetoJSON();
                    if (json != null && json.ContainsKey("row") && json["row"].ContainsKey("inDate"))
                        inDate = json["row"]["inDate"].ToString();
                }
            }
            catch (Exception) { inDate = null; }

            if (string.IsNullOrEmpty(inDate))
            {
                friendBusy = false;
                RefreshButtons();
                SetStatus("유저를 찾지 못했어요.", true);
                return;
            }
            targetInDate = inDate;
            SendFriendRequest(serial, inDate);
        }));
    }

    private void SendFriendRequest(int serial, string inDate)
    {
        Backend.Friend.RequestFriend(inDate, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null || serial != openSerial) return;
            friendBusy = false;

            if (bro != null && bro.IsSuccess())
            {
                friendRequested = true;
                SetStatus("친구 신청을 보냈어요.", false);
            }
            else
            {
                Debug.LogWarning("[UserProfilePopup] 친구 신청 실패: " + bro);
                string status = bro != null ? bro.GetStatusCode() : "";
                if (status == "409") friendRequested = true;   // 이미 신청했거나 이미 친구
                SetStatus(FriendFailText(status), status != "409");
            }
            RefreshButtons();
        }));
    }

    private static string FriendFailText(string status)
    {
        if (status == "409") return "이미 친구 신청을 보냈거나 이미 친구예요.";
        if (status == "412") return "친구 목록 또는 신청 목록이 가득 찼어요.";
        if (status == "403") return "지금은 친구 신청을 할 수 없어요.";
        if (status == "404") return "유저를 찾지 못했어요.";
        return "친구 신청에 실패했어요. (" + status + ")";
    }

    // ─────────────────────────────────────────────────────────────────────
    // [차단] / [차단 해제]
    // ─────────────────────────────────────────────────────────────────────

    private void OnClickBlock()
    {
        if (blockBusy || string.IsNullOrEmpty(nickname)) return;

        bool blocked = LobbyChat.IsBlocked(nickname);
        bool sent = blocked ? LobbyChat.Unblock(nickname) : LobbyChat.Block(nickname);
        if (!sent)
        {
            SetStatus("채팅에 연결된 뒤 이용할 수 있어요.", true);
            return;
        }

        blockBusy = true;
        SetStatus(blocked ? "차단을 해제하는 중..." : "차단하는 중...", false);
        RefreshButtons();
    }

    // LobbyChat 이 차단 결과를 알려 줌
    private void OnBlockChanged(string gamerName, bool ok, string message)
    {
        if (gamerName != nickname) return;
        blockBusy = false;
        if (!string.IsNullOrEmpty(message)) SetStatus(message, !ok);
        RefreshButtons();
    }

    // ─────────────────────────────────────────────────────────────────────
    // [신고]
    // ─────────────────────────────────────────────────────────────────────

    private void OnClickReport()
    {
        PlayerReportPopup.ChatTarget target = reportTarget;
        if (target == null) target = new PlayerReportPopup.ChatTarget { Nickname = nickname, Icon = iconImage != null ? iconImage.sprite : null };

        Close();
        if (!PlayerReportPopup.OpenChat(target)) LobbyChat.PostNotice("신고 창을 열지 못했어요.");
    }

    // ─────────────────────────────────────────────────────────────────────
    // 화면
    // ─────────────────────────────────────────────────────────────────────

    private void RefreshButtons()
    {
        if (friendButton != null) friendButton.interactable = !friendBusy && !friendRequested;
        if (friendButtonText != null) friendButtonText.text = friendRequested ? "신청 완료" : "친구 추가";

        bool blocked = !string.IsNullOrEmpty(nickname) && LobbyChat.IsBlocked(nickname);
        if (blockButton != null) blockButton.interactable = !blockBusy;
        if (blockButtonText != null) blockButtonText.text = blocked ? "차단 해제" : "차단";
    }

    private void SetStatus(string message, bool error)
    {
        if (statusText == null) return;
        statusText.text = message ?? "";
        statusText.color = error ? errorStatusColor : normalStatusColor;
    }
}
