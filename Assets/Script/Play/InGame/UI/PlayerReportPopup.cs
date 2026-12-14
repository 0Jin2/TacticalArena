using System;
using System.Collections;
using System.Collections.Generic;
using BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// PlayerReportPopup : 유저 신고 창 (게임 중 / 로비 채팅 공용 스크립트)
//
//  ▶ 게임 중 (TDM / BOMB / CTF / FALL 씬의 ReportPopup_BG, 종류 = InGame)
//    - 현황판(MatchStatus_ITEM) / 결과 화면(ResultMemberItem) 의 [신고] 버튼으로 열린다.
//    - 신고 사유 : 플레이 관련만 (고의 트롤링, 탈주, 잠수, 불법 프로그램, 버그 악용, 기타)
//    - 같은 경기에서 같은 유저는 한 번만 신고할 수 있다.
//
//  ▶ 로비 채팅 (LobbyPage 씬의 ChatReportPopup_BG, 종류 = LobbyChat)
//    - 로비 채팅 줄의 [신고] 버튼으로 열린다. (내 메시지에는 버튼이 없음)
//    - 신고 사유 : 채팅 관련만 (욕설·비하, 도배·스팸, 음란·불쾌한 내용, 광고·사기, 개인정보 노출, 기타)
//    - 같은 메시지는 한 번만 신고할 수 있다.
//
//  ▶ 접수 : 뒤끝 1:1 문의 (유형 "신고") → 뒤끝 콘솔 > 1:1 문의 에서 확인
//    제목 : [인게임 신고] 닉네임 - 사유   /   [채팅 신고] 닉네임 - 사유
//    내용 : 신고 대상, 사유, 상세 내용, 모드/방 정보 또는 신고한 채팅 내용·시각·메시지 번호, 신고한 유저
//
//  사유 목록은 인스펙터의 Reasons 에서 바꿀 수 있습니다. (씬마다 따로)
// ─────────────────────────────────────────────────────────────────────────────

public class PlayerReportPopup : MonoBehaviour
{
    public enum ReportKind
    {
        InGame,      // 게임 중 플레이 신고
        LobbyChat,   // 로비 채팅 신고
    }

    /// <summary>로비 채팅 신고에 필요한 정보</summary>
    public class ChatTarget
    {
        public string Nickname;
        public string Message;
        public string Time;       // 채팅 시각 (UTC, 뒤끝챗이 준 값)
        public string Channel;    // 채널 그룹/이름/번호
        public ulong Index;       // 메시지 번호
        public string Tag;        // 메시지 태그
        public Sprite Icon;       // 프로필 그림
    }

    [Header("이 창의 종류")]
    [SerializeField] private ReportKind kind = ReportKind.InGame;

    [Header("공통")]
    [SerializeField] private Button closeButton;           // 오른쪽 위 X
    [SerializeField] private Button cancelButton;          // [취소]
    [SerializeField] private GameObject toastRoot;         // 결과 안내 (잠깐 보였다가 사라짐)
    [SerializeField] private TMP_Text toastText;
    [SerializeField] private float toastSeconds = 2f;

    [Header("신고 대상 카드")]
    [SerializeField] private Image targetIcon;             // 캐릭터 아이콘 / 프로필 그림
    [SerializeField] private TMP_Text targetName;          // 닉네임
    [SerializeField] private Image badgeImage;             // 오른쪽 작은 표시 (상대 팀 / 같은 팀 / 로비 채팅)
    [SerializeField] private TMP_Text badgeText;
    [SerializeField] private TMP_Text targetSubText;       // 게임 중 : 모드 / 로비 : 신고할 채팅 내용
    [SerializeField] private Color enemyColor = new Color(0.86f, 0.27f, 0.25f, 1f);   // 상대 팀 표시 색
    [SerializeField] private Color allyColor = new Color(0.25f, 0.47f, 0.86f, 1f);    // 같은 팀 표시 색
    [SerializeField] private Color chatColor = new Color(0.36f, 0.4f, 0.5f, 1f);      // 로비 채팅 표시 색

    [Header("신고 사유 (하나만 고름)")]
    [SerializeField] private RectTransform reasonContainer; // 사유 버튼이 들어가는 곳
    [SerializeField] private Button reasonChipTemplate;     // 사유 버튼 견본 (꺼져 있음. 안에 "Selected" 오브젝트들 = 골랐을 때만 켜짐)
    [SerializeField] private Color chipTextColor = new Color(0.086f, 0.106f, 0.161f, 1f);
    [SerializeField] private Color chipSelectedTextColor = new Color(1f, 0.85f, 0.4f, 1f);
    [SerializeField] private List<string> reasons = new List<string>
    {
        "고의 트롤링", "탈주", "잠수 (플레이 안 함)", "불법 프로그램", "버그 악용", "기타",
    };

    [Header("상세 내용 (선택)")]
    [SerializeField] private TMP_InputField detailInput;
    [SerializeField] private TMP_Text detailCountText;     // "0/200"
    [SerializeField] private int detailMaxLength = 200;

    [Header("신고하기")]
    [SerializeField] private Button submitButton;          // 사유를 고르기 전에는 눌리지 않음
    [SerializeField] private TMP_Text submitButtonText;
    [SerializeField] private string submitLabel = "신고하기";

    private static PlayerReportPopup current;

    private readonly List<Button> chips = new List<Button>();
    private readonly HashSet<string> reported = new HashSet<string>();   // 이미 신고한 대상 (유저 또는 메시지)
    private int selectedReason = -1;
    private string targetNickname;
    private bool targetIsAlly;
    private ChatTarget chatTarget;
    private bool sending;
    private bool initialized;
    private Coroutine toastRoutine;

    // ─────────────────────────────────────────────────────────────────────
    // 열기
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>게임 중 신고 창 열기 (현황판 / 결과 화면의 [신고] 버튼)</summary>
    public static bool Open(string nickname, bool isAlly, Sprite icon = null)
    {
        if (string.IsNullOrEmpty(nickname)) return false;
        PlayerReportPopup popup = Find();
        if (popup == null) return false;
        popup.ShowInGame(nickname, isAlly, icon);
        return true;
    }

    /// <summary>로비 채팅 신고 창 열기 (채팅 줄의 [신고] 버튼)</summary>
    public static bool OpenChat(ChatTarget target)
    {
        if (target == null || string.IsNullOrEmpty(target.Nickname)) return false;
        PlayerReportPopup popup = Find();
        if (popup == null) return false;
        popup.ShowChat(target);
        return true;
    }

    private static PlayerReportPopup Find()
    {
        if (current == null) current = FindFirstObjectByType<PlayerReportPopup>(FindObjectsInactive.Include);
        if (current == null) Debug.LogWarning("[신고] 이 씬에 신고 창(PlayerReportPopup)이 없어요.");
        return current;
    }

    private void Awake()
    {
        current = this;
        Init();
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
        if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        if (submitButton != null) submitButton.onClick.AddListener(OnClickSubmit);
        if (detailInput != null)
        {
            detailInput.characterLimit = detailMaxLength;
            detailInput.lineType = TMP_InputField.LineType.MultiLineNewline;
            detailInput.onValueChanged.AddListener(_ => UpdateCount());
        }

        if (reasonChipTemplate != null && reasonContainer != null)
        {
            reasonChipTemplate.gameObject.SetActive(false);
            for (int i = 0; i < reasons.Count; i++)
            {
                int index = i;
                Button chip = Instantiate(reasonChipTemplate, reasonContainer);
                chip.name = "Reason_" + i;
                chip.gameObject.SetActive(true);
                TMP_Text label = chip.GetComponentInChildren<TMP_Text>(true);
                if (label != null) label.text = reasons[i];
                chip.onClick.AddListener(() => SelectReason(index));
                chips.Add(chip);
            }
        }
    }

    private void ShowInGame(string nickname, bool isAlly, Sprite icon)
    {
        targetNickname = nickname;
        targetIsAlly = isAlly;
        chatTarget = null;
        SetCard(nickname, icon, isAlly ? "같은 팀" : "상대 팀", isAlly ? allyColor : enemyColor, MatchText());
        ShowCommon("p:" + nickname, "이번 경기에서 이미 신고한 유저예요.");
    }

    private void ShowChat(ChatTarget target)
    {
        targetNickname = target.Nickname;
        targetIsAlly = false;
        chatTarget = target;
        string message = string.IsNullOrEmpty(target.Message) ? "" : target.Message.Replace("<", "<​");
        SetCard(target.Nickname, target.Icon, "로비 채팅", chatColor, "“" + message + "”");
        ShowCommon("c:" + target.Index + "|" + target.Tag, "이미 신고한 메시지예요.");
    }

    private void ShowCommon(string key, string alreadyText)
    {
        Init();
        selectedReason = -1;
        if (detailInput != null) detailInput.text = "";
        RefreshChips();
        UpdateCount();
        sending = false;
        if (toastRoot != null) toastRoot.SetActive(false);
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        RefreshSubmit();
        if (reported.Contains(key)) ShowToast(alreadyText);
    }

    private void SetCard(string nickname, Sprite icon, string badge, Color badgeColor, string sub)
    {
        if (targetName != null) targetName.text = nickname.Replace("<", "<​");
        if (targetIcon != null)
        {
            targetIcon.sprite = icon;
            targetIcon.enabled = icon != null;   // 그림이 없으면 흰 네모가 보이지 않게 끈다
        }
        if (badgeText != null) badgeText.text = badge;
        if (badgeImage != null) badgeImage.color = badgeColor;
        if (targetSubText != null) targetSubText.text = sub;
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastRoutine = null;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 사유 고르기
    // ─────────────────────────────────────────────────────────────────────

    private void SelectReason(int index)
    {
        selectedReason = index;
        RefreshChips();
        RefreshSubmit();
    }

    private void RefreshChips()
    {
        for (int i = 0; i < chips.Count; i++)
        {
            bool on = i == selectedReason;
            foreach (Transform t in chips[i].GetComponentsInChildren<Transform>(true))
                if (t.name == "Selected") t.gameObject.SetActive(on);
            TMP_Text label = chips[i].GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.color = on ? chipSelectedTextColor : chipTextColor;
        }
    }

    private void UpdateCount()
    {
        if (detailCountText != null && detailInput != null)
            detailCountText.text = detailInput.text.Length + "/" + detailMaxLength;
    }

    private string CurrentKey
    {
        get
        {
            if (kind == ReportKind.LobbyChat && chatTarget != null) return "c:" + chatTarget.Index + "|" + chatTarget.Tag;
            return "p:" + targetNickname;
        }
    }

    // [신고하기] 는 사유를 골랐고, 보내는 중이 아니고, 아직 신고하지 않은 대상일 때만 눌린다
    private void RefreshSubmit()
    {
        bool ready = selectedReason >= 0 && !sending && !reported.Contains(CurrentKey);
        if (submitButton != null) submitButton.interactable = ready;
        if (submitButtonText != null) submitButtonText.text = sending ? "보내는 중..." : submitLabel;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 신고 보내기 (뒤끝 1:1 문의 - 신고 유형)
    // ─────────────────────────────────────────────────────────────────────

    private void OnClickSubmit()
    {
        if (sending || string.IsNullOrEmpty(targetNickname)) return;
        string key = CurrentKey;
        if (reported.Contains(key)) return;
        if (selectedReason < 0 || selectedReason >= reasons.Count) { ShowToast("신고 사유를 골라 주세요."); return; }
        if (!LoggedIn) { ShowToast("로그인 정보가 없어 신고할 수 없어요."); return; }

        string reason = reasons[selectedReason];
        string detail = detailInput != null ? detailInput.text.Trim() : "";
        bool chat = kind == ReportKind.LobbyChat && chatTarget != null;
        string title = (chat ? "[채팅 신고] " : "[인게임 신고] ") + targetNickname + " - " + reason;
        string content = chat ? BuildChatContent(reason, detail) : BuildInGameContent(reason, detail);

        sending = true;
        RefreshSubmit();
        Backend.Question.SendQuestion(QuestionType.Report, title, content, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null) return;
            sending = false;
            if (bro != null && bro.IsSuccess())
            {
                reported.Add(key);
                RefreshSubmit();
                ShowToast("신고가 접수됐어요. 확인 후 조치할게요.");
                if (isActiveAndEnabled) StartCoroutine(CloseLater(1.2f));
            }
            else
            {
                RefreshSubmit();
                Debug.LogWarning("[신고] 접수 실패: " + bro);
                string code = bro != null ? bro.GetStatusCode() : "";
                ShowToast("신고를 보내지 못했어요. 잠시 후 다시 시도해 주세요." + (string.IsNullOrEmpty(code) ? "" : "\n(오류 " + code + ")"));
            }
        }));
    }

    private string BuildInGameContent(string reason, string detail)
    {
        InGameNet net = InGameNet.Instance;
        string room = net != null && !string.IsNullOrEmpty(net.RoomToken) ? net.RoomToken : "-";

        return "구분: 인게임 플레이 신고\n"
             + "신고 대상 닉네임: " + targetNickname + "\n"
             + "관계: " + (targetIsAlly ? "같은 팀" : "상대 팀") + "\n"
             + "신고 사유: " + reason + "\n"
             + "상세 내용: " + (string.IsNullOrEmpty(detail) ? "(없음)" : detail) + "\n"
             + "----------\n"
             + "모드: " + MatchText() + "\n"
             + "신고 시각: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n"
             + "방 정보: " + room + "\n"
             + "신고한 유저: " + MyNickname();
    }

    private string BuildChatContent(string reason, string detail)
    {
        return "구분: 로비 채팅 신고\n"
             + "신고 대상 닉네임: " + targetNickname + "\n"
             + "신고 사유: " + reason + "\n"
             + "상세 내용: " + (string.IsNullOrEmpty(detail) ? "(없음)" : detail) + "\n"
             + "----------\n"
             + "신고한 채팅: " + chatTarget.Message + "\n"
             + "채팅 시각(UTC): " + (string.IsNullOrEmpty(chatTarget.Time) ? "-" : chatTarget.Time) + "\n"
             + "채널: " + (string.IsNullOrEmpty(chatTarget.Channel) ? "-" : chatTarget.Channel) + "\n"
             + "메시지 번호: " + chatTarget.Index + " / 태그: " + chatTarget.Tag + "\n"
             + "신고 시각: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n"
             + "신고한 유저: " + MyNickname();
    }

    private static string MatchText()
    {
        InGameNet net = InGameNet.Instance;
        if (net == null) return "-";
        string mode = string.IsNullOrEmpty(net.SceneName) ? net.Mode.ToString() : net.SceneName;
        return mode + " · " + (net.IsRankMatch ? "랭크전" : "일반전");
    }

    private static string MyNickname()
    {
        try { return Backend.UserNickName; } catch (Exception) { return "-"; }
    }

    private IEnumerator CloseLater(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        Close();
    }

    private void ShowToast(string message)
    {
        if (toastRoot == null || toastText == null || !isActiveAndEnabled) return;
        toastText.text = message;
        toastRoot.SetActive(true);
        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastRoutine = StartCoroutine(HideToastLater());
    }

    private IEnumerator HideToastLater()
    {
        yield return new WaitForSecondsRealtime(toastSeconds);
        if (toastRoot != null) toastRoot.SetActive(false);
        toastRoutine = null;
    }

    private static bool LoggedIn
    {
        get
        {
            try { return Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate); }
            catch (Exception) { return false; }
        }
    }
}
