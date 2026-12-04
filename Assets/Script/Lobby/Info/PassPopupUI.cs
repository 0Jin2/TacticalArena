using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// PassPopupUI : 로비 프로필 아래 [패스] 버튼을 누르면 열리는 시즌 패스 창
//
//  화면 구성
//   - 위쪽 : 시즌 이름, 남은 기간, 패스 레벨, 패스 경험치 막대, 프리미엄 패스 구매 버튼
//   - [보상] 탭 : 레벨마다 무료 보상(위 줄) / 프리미엄 보상(아래 줄)이 가로로 쭉 이어진 목록
//   - [일일 미션] 탭 : 오늘의 미션 목록 (진행도 막대, 보상 경험치, 받기 버튼) + 초기화까지 남은 시간
//
//  시즌마다 바뀌는 내용(보상, 미션, 기간, 가격)은 전부 PassSeasonData 에 들어 있습니다.
//  Season Data 칸이 비어 있으면 화면 확인용 "임시 데이터"로 채웁니다.
//
//  아직 패스 진행도(레벨/경험치/미션 진행)를 저장하는 기능은 없습니다. (UI 먼저 구현)
//  나중에 저장 기능을 만들면 SetProgress(...) / SetMissionProgress(...) 로 값을 넣어 주면 됩니다.
//
//  배치: PassPopup_BG (창 전체, 처음엔 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────
public class PassPopupUI : MonoBehaviour
{
    [Header("창 전체 (어두운 배경 포함)")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private UITabGroup tabGroup;

    [Header("시즌 데이터 (비어 있으면 임시 데이터)")]
    [SerializeField] private PassSeasonData seasonData;

    [Header("위쪽 시즌 정보")]
    [SerializeField] private TMP_Text seasonNameText;
    [SerializeField] private TMP_Text seasonTimeText;
    [SerializeField] private TMP_Text passLevelText;
    [SerializeField] private Image passExpFill;
    [SerializeField] private TMP_Text passExpText;
    [SerializeField] private Button premiumBuyButton;
    [SerializeField] private TMP_Text premiumPriceText;
    [SerializeField] private GameObject premiumOwnedObject;   // 프리미엄 구매 후 보일 표시
    [SerializeField] private TMP_Text noticeText;             // 짧은 안내 문구

    [Header("보상 탭")]
    [SerializeField] private ScrollRect rewardScroll;
    [SerializeField] private Transform rewardListContent;     // 레벨 칸이 쌓일 곳 (Horizontal Layout Group)
    [SerializeField] private GameObject rewardColumnTemplate; // 레벨 1칸 견본 (꺼져 있음)

    [Header("일일 미션 탭")]
    [SerializeField] private Transform missionListContent;    // 미션 줄이 쌓일 곳 (Vertical Layout Group)
    [SerializeField] private GameObject missionItemTemplate;  // 미션 1줄 견본 (꺼져 있음)
    [SerializeField] private TMP_Text missionResetText;

    [Header("임시 데이터용 보상 그림")]
    [SerializeField] private Sprite goldIcon;
    [SerializeField] private Sprite jemIcon;

    [Header("색")]
    [SerializeField] private Color reachedColor = Color.white;
    [SerializeField] private Color lockedColor = new Color(0.55f, 0.55f, 0.6f, 1f);

    [Header("나중에 연결할 기능 (지금은 비워 둬도 됨)")]
    public UnityEvent onClickPremiumBuy = new UnityEvent();          // 프리미엄 구매 버튼
    public UnityEvent<string> onClickClaimMission = new UnityEvent<string>();  // 미션 보상 받기 (미션 ID)

    // ── 진행 상황 (지금은 저장 기능이 없어서 기본값) ──
    private int passLevel = 0;
    private int passExp = 0;
    private bool hasPremium = false;
    private readonly Dictionary<string, int> missionProgress = new Dictionary<string, int>();

    private PassSeasonData data;
    private PassSeasonData placeholderData;
    private float timerAccumulator;

    private GameObject Root => popupRoot != null ? popupRoot : gameObject;

    private void Awake()
    {
        if (premiumBuyButton != null) premiumBuyButton.onClick.AddListener(OnClickPremiumBuy);
    }

    // [패스] 버튼 → 창 열기
    public void Open()
    {
        Root.SetActive(true);
        if (tabGroup != null) tabGroup.Select(0);
        if (noticeText != null) noticeText.text = string.Empty;
        if (seasonData != null) data = seasonData;
        else
        {
            if (placeholderData == null) placeholderData = CreatePlaceholderData();
            data = placeholderData;
        }
        RefreshAll();
    }

    public void Close()
    {
        Root.SetActive(false);
    }

    // ── 나중에 저장 기능이 생기면 쓰는 함수 ──
    public void SetProgress(int level, int exp, bool premium)
    {
        passLevel = Mathf.Max(0, level);
        passExp = Mathf.Max(0, exp);
        hasPremium = premium;
        if (Root.activeInHierarchy) RefreshAll();
    }

    public void SetMissionProgress(string missionId, int progress)
    {
        missionProgress[missionId] = Mathf.Max(0, progress);
        if (Root.activeInHierarchy) BuildMissionList();
    }

    private void Update()
    {
        // 남은 시간 글자는 1초에 한 번만 다시 쓴다
        timerAccumulator += Time.unscaledDeltaTime;
        if (timerAccumulator < 1f) return;
        timerAccumulator = 0f;
        RefreshTimers();
    }

    private void RefreshAll()
    {
        RefreshHeader();
        RefreshTimers();
        BuildRewardList();
        BuildMissionList();
    }

    private void RefreshHeader()
    {
        if (seasonNameText != null) seasonNameText.text = data.seasonName;
        if (passLevelText != null) passLevelText.text = $"Lv.{passLevel}";

        int need = Mathf.Max(1, data.expPerLevel);
        if (passExpFill != null) passExpFill.fillAmount = Mathf.Clamp01((float)passExp / need);
        if (passExpText != null) passExpText.text = $"{passExp} / {need}";

        if (premiumPriceText != null) premiumPriceText.text = data.premiumGemPrice.ToString();
        if (premiumBuyButton != null) premiumBuyButton.gameObject.SetActive(!hasPremium);
        if (premiumOwnedObject != null) premiumOwnedObject.SetActive(hasPremium);
    }

    private void RefreshTimers()
    {
        if (data == null) return;
        DateTime nowKst = DateTime.UtcNow.AddHours(9);   // 한국 시간 기준

        if (seasonTimeText != null)
        {
            if (DateTime.TryParseExact(data.seasonEndKst, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime endKst))
            {
                TimeSpan left = endKst - nowKst;
                seasonTimeText.text = left.TotalSeconds > 0 ? $"남은 기간  {left.Days}일 {left.Hours}시간" : "시즌 종료";
            }
            else
            {
                seasonTimeText.text = string.Empty;
            }
        }

        if (missionResetText != null)
        {
            TimeSpan untilReset = nowKst.Date.AddDays(1) - nowKst;   // 다음 오전 0시까지
            missionResetText.text = $"초기화까지 {untilReset.Hours:00}:{untilReset.Minutes:00}:{untilReset.Seconds:00}";
        }
    }

    // [보상] 탭 : 레벨 수만큼 견본 칸을 복제
    private void BuildRewardList()
    {
        if (rewardColumnTemplate != null) rewardColumnTemplate.SetActive(false);
        LobbyUIUtil.ClearSpawned(rewardListContent, rewardColumnTemplate);

        foreach (PassRewardTier tier in data.tiers)
        {
            GameObject column = LobbyUIUtil.Spawn(rewardColumnTemplate, rewardListContent);
            if (column == null) break;
            Transform t = column.transform;
            bool reached = passLevel >= tier.level;

            LobbyUIUtil.SetText(t, "TierLevelText", tier.level.ToString());
            LobbyUIUtil.SetActive(t, "ReachedMark", reached);

            FillRewardSlot(t, "Free", tier.freeReward, reached);
            FillRewardSlot(t, "Premium", tier.premiumReward, reached && hasPremium);
        }

        if (rewardScroll != null) rewardScroll.horizontalNormalizedPosition = 0f;
    }

    // prefix = "Free" 또는 "Premium" → FreeIcon / FreeAmount / FreeLock 같은 이름의 자식을 채움
    private void FillRewardSlot(Transform column, string prefix, PassReward reward, bool unlocked)
    {
        bool hasReward = reward != null && (reward.icon != null || reward.amount > 0 || !string.IsNullOrEmpty(reward.rewardName));
        Image icon = LobbyUIUtil.Find<Image>(column, prefix + "Icon");
        if (icon != null)
        {
            icon.sprite = hasReward ? reward.icon : null;
            icon.enabled = hasReward && reward.icon != null;
            icon.color = unlocked ? reachedColor : lockedColor;
        }

        string amount = !hasReward ? string.Empty
            : (reward.amount > 0 ? $"x{reward.amount}" : reward.rewardName);
        LobbyUIUtil.SetText(column, prefix + "Amount", amount);
        LobbyUIUtil.SetActive(column, prefix + "Lock", hasReward && !unlocked);
    }

    // [일일 미션] 탭 : 미션 수만큼 견본 줄을 복제
    private void BuildMissionList()
    {
        if (missionItemTemplate != null) missionItemTemplate.SetActive(false);
        LobbyUIUtil.ClearSpawned(missionListContent, missionItemTemplate);

        foreach (PassMissionData mission in data.dailyMissions)
        {
            GameObject row = LobbyUIUtil.Spawn(missionItemTemplate, missionListContent);
            if (row == null) break;
            Transform t = row.transform;

            int goal = Mathf.Max(1, mission.goal);
            missionProgress.TryGetValue(mission.missionId ?? string.Empty, out int progress);
            bool done = progress >= goal;

            LobbyUIUtil.SetText(t, "TitleText", mission.title);
            LobbyUIUtil.SetText(t, "ProgressText", $"{Mathf.Min(progress, goal)} / {goal}");
            LobbyUIUtil.SetText(t, "RewardText", $"+{mission.rewardExp} EXP");

            Image fill = LobbyUIUtil.Find<Image>(t, "ProgressFill");
            if (fill != null) fill.fillAmount = Mathf.Clamp01((float)progress / goal);

            Button claim = LobbyUIUtil.Find<Button>(t, "ClaimButton");
            if (claim != null)
            {
                claim.interactable = done;
                string id = mission.missionId;
                claim.onClick.RemoveAllListeners();
                claim.onClick.AddListener(() => onClickClaimMission.Invoke(id));
            }
            LobbyUIUtil.SetText(t, "ClaimText", done ? "받기" : "진행 중");
        }
    }

    private void OnClickPremiumBuy()
    {
        if (onClickPremiumBuy.GetPersistentEventCount() == 0 && noticeText != null)
            noticeText.text = "프리미엄 패스 구매는 준비 중입니다.";
        onClickPremiumBuy.Invoke();
    }

    // Season Data 가 비어 있을 때 화면 확인용으로 쓰는 임시 데이터
    private PassSeasonData CreatePlaceholderData()
    {
        PassSeasonData temp = ScriptableObject.CreateInstance<PassSeasonData>();
        DateTime nowKst = DateTime.UtcNow.AddHours(9);
        DateTime nextMonth = new DateTime(nowKst.Year, nowKst.Month, 1).AddMonths(1).AddMinutes(-1);

        temp.seasonId = "TEMP";
        temp.seasonName = "시즌 1 (임시 데이터)";
        temp.seasonEndKst = nextMonth.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        temp.expPerLevel = 1000;
        temp.premiumGemPrice = 980;

        for (int level = 1; level <= 30; level++)
        {
            bool bigReward = level % 5 == 0;
            temp.tiers.Add(new PassRewardTier
            {
                level = level,
                freeReward = bigReward
                    ? new PassReward { rewardName = "젬", icon = jemIcon, amount = 20 }
                    : new PassReward { rewardName = "골드", icon = goldIcon, amount = 200 },
                premiumReward = bigReward
                    ? new PassReward { rewardName = "젬", icon = jemIcon, amount = 100 }
                    : new PassReward { rewardName = "골드", icon = goldIcon, amount = 600 },
            });
        }

        temp.dailyMissions.Add(new PassMissionData { missionId = "daily_play3", title = "게임 3판 플레이하기", goal = 3, rewardExp = 150 });
        temp.dailyMissions.Add(new PassMissionData { missionId = "daily_kill10", title = "적 10명 처치하기", goal = 10, rewardExp = 150 });
        temp.dailyMissions.Add(new PassMissionData { missionId = "daily_win1", title = "게임 1회 승리하기", goal = 1, rewardExp = 200 });
        temp.dailyMissions.Add(new PassMissionData { missionId = "daily_rank1", title = "랭크 모드 1판 플레이하기", goal = 1, rewardExp = 100 });
        return temp;
    }
}
