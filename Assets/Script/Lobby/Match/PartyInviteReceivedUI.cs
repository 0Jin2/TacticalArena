using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// PartyInviteReceivedUI : 다른 유저에게서 파티 초대를 받으면 뜨는 팝업
//
//   - "OOO님이 파티에 초대했어요."  [거절] [수락]
//   - 아래 막대(ExpFill)가 줄어들고, 시간이 다 되면 자동으로 거절한다.
//   - 설정 > 파티 초대 받기가 꺼져 있으면 BACKEND_MATCH 가 이 팝업을 띄우지 않고 바로 거절한다.
//
//  배치: PartyInviteReceived_BG 에 붙인다. (처음엔 꺼져 있음. BACKEND_MATCH 가 찾아서 Show 를 부른다)
//        안쪽 UI 는 이름으로 자동으로 찾는다. (Message, Yes_BT, No_BT, TimerBar/ExpFill, TimerBar/ExpText)
// ─────────────────────────────────────────────────────────────────────────────

public class PartyInviteReceivedUI : MonoBehaviour
{
    [Header("UI (비워 두면 이름으로 자동 연결)")]
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private Button acceptButton;     // [수락]
    [SerializeField] private Button declineButton;    // [거절]
    [SerializeField] private Image timerFill;         // 남은 시간 막대 (Image Type = Filled 가 아니면 가로 크기로 줄인다)
    [SerializeField] private TMP_Text timerText;      // 남은 시간 글자

    [Header("설정")]
    [SerializeField] private float answerSeconds = 15f;                       // 이 시간 안에 답하지 않으면 거절
    [SerializeField] private string messageFormat = "{0}님이 파티에 초대했어요.";

    private BACKEND_MATCH.PartyInvite invite;
    private float endsAt;
    private bool bound;
    private Vector2 fillBaseSize;
    private bool fillSized;

    private void Bind()
    {
        if (bound) return;
        bound = true;

        if (messageText == null) messageText = LobbyUIUtil.Find<TMP_Text>(transform, "Message");
        if (acceptButton == null) acceptButton = LobbyUIUtil.Find<Button>(transform, "Yes_BT");
        if (declineButton == null) declineButton = LobbyUIUtil.Find<Button>(transform, "No_BT");
        if (timerFill == null) timerFill = LobbyUIUtil.Find<Image>(transform, "ExpFill");
        if (timerText == null) timerText = LobbyUIUtil.Find<TMP_Text>(transform, "ExpText");

        if (acceptButton != null) acceptButton.onClick.AddListener(() => Answer(true));
        if (declineButton != null) declineButton.onClick.AddListener(() => Answer(false));
        if (timerFill != null && timerFill.type != Image.Type.Filled)
        {
            fillBaseSize = timerFill.rectTransform.sizeDelta;
            fillSized = true;
        }
    }

    /// <summary>초대 팝업 띄우기 (BACKEND_MATCH 가 부름)</summary>
    public void Show(BACKEND_MATCH.PartyInvite newInvite)
    {
        Bind();
        invite = newInvite;
        endsAt = Time.unscaledTime + Mathf.Max(3f, answerSeconds);
        if (messageText != null) messageText.text = string.Format(messageFormat, newInvite != null ? newInvite.HostNickname : "");
        UpdateTimer();
        gameObject.SetActive(true);
    }

    private void Update()
    {
        if (invite == null) return;

        // 매칭이 시작되는 등으로 초대가 더 이상 유효하지 않으면 닫는다.
        var match = BACKEND_MATCH.Instance;
        if (match == null || match.PendingPartyInvite != invite)
        {
            invite = null;
            gameObject.SetActive(false);
            return;
        }

        UpdateTimer();
        if (Time.unscaledTime >= endsAt) Answer(false);
    }

    private void UpdateTimer()
    {
        float total = Mathf.Max(3f, answerSeconds);
        float left = Mathf.Max(0f, endsAt - Time.unscaledTime);
        float ratio = Mathf.Clamp01(left / total);

        if (timerFill != null)
        {
            if (fillSized) timerFill.rectTransform.sizeDelta = new Vector2(fillBaseSize.x * ratio, fillBaseSize.y);
            else timerFill.fillAmount = ratio;
        }
        if (timerText != null) timerText.text = Mathf.CeilToInt(left) + "초";
    }

    private void Answer(bool accept)
    {
        var answered = invite;
        invite = null;
        gameObject.SetActive(false);
        if (answered != null && BACKEND_MATCH.Instance != null) BACKEND_MATCH.Instance.AnswerPartyInvite(answered, accept);
    }

    // 다른 방법으로 창이 닫혔으면(예: 거절 버튼의 SetActive) 거절로 처리
    private void OnDisable()
    {
        if (invite == null) return;
        var answered = invite;
        invite = null;
        if (BACKEND_MATCH.Instance != null) BACKEND_MATCH.Instance.AnswerPartyInvite(answered, false);
    }
}
