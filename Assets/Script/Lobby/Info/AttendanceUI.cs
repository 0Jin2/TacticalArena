using System;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// AttendanceUI : 로비 [출석 보상] 창(Attendance_BG)의 7일 연속 출석
//   - 보상 값은 콘솔 AttendanceReward 차트, 지급과 연속 일수 계산은 서버 펑션 "Shop" 이 한다.
//   - 하루라도 빠지면 1일차부터, 7일차를 받은 다음 날에도 1일차부터 다시 시작한다. (한국 시간 0시 기준)
//   - 로비에서 미리 받아 둔 값을 바로 보여 준다. (ShopServer.Cached)
//   - 로비에 들어올 때 오늘 보상을 아직 안 받았으면 창이 저절로 열린다. (AutoOpen)
//  배치: Attendance_BG (자식 이름 Day_1 ~ Day_7, Claim_BT, Guide 를 이름으로 찾는다)
// ─────────────────────────────────────────────────────────────────────────────
public class AttendanceUI : MonoBehaviour
{
    [SerializeField] private Sprite goldIcon;
    [SerializeField] private Sprite jemIcon;

    private const string GuideText = "7일 연속 출석하면 마지막 날 젬!\n하루라도 빠지면 1일차부터 시작해요";

    private Button claimButton;
    private bool busy;
    private int request;   // 창을 닫았다 다시 열면 이전 응답은 버린다

    private static bool checking;

    /// <summary>로비에 들어왔을 때 : 오늘 출석 보상을 안 받았으면 창을 맨 앞에 연다</summary>
    public static void AutoOpen()
    {
        if (checking) return;
        checking = true;
        Action<bool> open = ok =>
        {
            checking = false;
            JsonData json = ShopServer.Cached("attendance");
            if (json == null) return;
            if (string.Equals(json["attendance"]["claimed"].ToString(), "true", StringComparison.OrdinalIgnoreCase)) return;

            // 창이 꺼져 있어도 찾는다. 로비를 벗어났으면 못 찾으므로 아무 일도 안 한다.
            AttendanceUI popup = FindFirstObjectByType<AttendanceUI>(FindObjectsInactive.Include);
            if (popup == null) return;

            // 다른 팝업보다 앞에, 단 로딩 화면과 서버 점검 안내보다는 뒤에 둔다
            Transform self = popup.transform;
            self.SetAsLastSibling();
            Transform loading = self.parent != null ? self.parent.Find("LoadingPanel") : null;
            if (loading != null) self.SetSiblingIndex(loading.GetSiblingIndex());
            popup.gameObject.SetActive(true);
        };
        if (ShopServer.Cached("attendance") != null) open(true);
        else ShopServer.Fetch("attendance", open);
    }

    private void Awake()
    {
        claimButton = LobbyUIUtil.Find<Button>(transform, "Claim_BT");
        if (claimButton != null) claimButton.onClick.AddListener(Claim);
    }

    private void OnEnable()
    {
        busy = false;
        LobbyUIUtil.SetText(transform, "Guide", GuideText);
        JsonData cached = ShopServer.Cached("attendance");
        if (cached != null) { request++; Show(cached["attendance"]); return; }
        ShowEmpty();
        Send("attendance", "불러오는 중...", null);
    }

    private void Claim()
    {
        Send("claimAttendance", "받는 중...", json => LobbyUIUtil.SetText(transform, "Guide", "오늘 출석 보상을 받았어요!\n내일 또 와 주세요"));
    }

    private void Send(string action, string waiting, Action<JsonData> ok)
    {
        if (busy) return;
        busy = true;
        SetButton(waiting, false);
        int mine = ++request;
        ShopServer.Call(action, new Param(), json =>
        {
            if (this == null || mine != request) return;
            busy = false;
            Show(json["attendance"]);
            if (ok != null) ok(json);
        }, error =>
        {
            if (this == null || mine != request) return;
            busy = false;
            LobbyUIUtil.SetText(transform, "Guide", "서버에 연결하지 못했어요.\n창을 닫았다가 다시 열어 주세요");
            SetButton("다시 열어 주세요", false);
        });
    }

    private void Show(JsonData state)
    {
        int today = int.Parse(state["day"].ToString());
        bool claimed = string.Equals(state["claimed"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
        JsonData rewards = state["rewards"];
        for (int i = 0; i < rewards.Count; i++)
        {
            int day = int.Parse(rewards[i]["day"].ToString());
            Transform cell = LobbyUIUtil.FindDeep(transform, "Day_" + day);
            if (cell == null) continue;
            bool gold = rewards[i]["currency"].ToString() == "gold";
            LobbyUIUtil.SetSprite(cell, "RewardIcon", gold ? goldIcon : jemIcon);
            LobbyUIUtil.SetText(cell, "AmountText", rewards[i]["amount"].ToString());
            LobbyUIUtil.SetActive(cell, "TodayMark", day == today);
            LobbyUIUtil.SetActive(cell, "ClaimedMark", day < today || (day == today && claimed));
        }
        SetButton(claimed ? "오늘은 받았어요" : "오늘 보상 받기", !claimed);
    }

    private void ShowEmpty()
    {
        for (int day = 1; day <= 7; day++)
        {
            Transform cell = LobbyUIUtil.FindDeep(transform, "Day_" + day);
            if (cell == null) continue;
            LobbyUIUtil.SetText(cell, "AmountText", "-");
            LobbyUIUtil.SetActive(cell, "TodayMark", false);
            LobbyUIUtil.SetActive(cell, "ClaimedMark", false);
        }
    }

    private void SetButton(string label, bool usable)
    {
        if (claimButton == null) return;
        claimButton.interactable = usable;
        TMP_Text text = claimButton.GetComponentInChildren<TMP_Text>(true);
        if (text != null) text.text = label;
    }
}
