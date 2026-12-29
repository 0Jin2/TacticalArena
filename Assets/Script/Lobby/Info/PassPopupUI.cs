using System;
using System.Collections.Generic;
using System.Globalization;
using BackEnd;
using LitJson;
using UnityEngine;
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
//  보상표·미션·가격·내 진행도는 전부 서버 펑션 "Shop" 에서 읽어 옵니다. (콘솔 PassReward / Mission / GameConfig 차트)
//  보상 지급과 젬 차감도 서버가 합니다. 앱은 "받기 / 구매" 요청만 보냅니다.
//
//  배치: PassPopup_BG (창 전체, 처음엔 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────
public class PassPopupUI : MonoBehaviour
{
    [Header("창 전체 (어두운 배경 포함)")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private UITabGroup tabGroup;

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

    [Header("보상 그림")]
    [SerializeField] private Sprite goldIcon;
    [SerializeField] private Sprite jemIcon;

    [Header("색")]
    [SerializeField] private Color reachedColor = Color.white;
    [SerializeField] private Color lockedColor = new Color(0.55f, 0.55f, 0.6f, 1f);

    // ── 서버에서 받은 진행 상황 ──
    private int passLevel = 0;
    private int passExp = 0;
    private bool hasPremium = false;
    private readonly Dictionary<string, int> missionProgress = new Dictionary<string, int>();
    private readonly HashSet<string> claimedMissions = new HashSet<string>();
    private readonly HashSet<int> claimedFree = new HashSet<int>();
    private readonly HashSet<int> claimedPremium = new HashSet<int>();
    private readonly Dictionary<PassReward, string> rewardTypes = new Dictionary<PassReward, string>();
    private bool loaded;
    private bool busy;              // 서버 응답을 기다리는 중
    private float buyConfirmUntil;  // 구매 버튼을 한 번 더 눌러야 하는 시간

    private PassSeasonData data;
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
        buyConfirmUntil = 0f;
        loaded = false;
        data = ScriptableObject.CreateInstance<PassSeasonData>();   // 읽는 동안은 빈 화면
        data.seasonName = "불러오는 중...";
        data.seasonEndKst = string.Empty;
        busy = false;
        shown = null;
        JsonData cached = ShopServer.Cached("pass");
        if (cached != null)   // 미리 받아 둔 값을 바로 보여 준다
        {
            Notice(string.Empty);
            Redraw();
            return;
        }
        RefreshAll();
        Send("pass", new Param(), null);
    }

    private JsonData shown;

    private void OnEnable() { ShopServer.Changed += Redraw; }
    private void OnDisable() { ShopServer.Changed -= Redraw; }

    private void Redraw()
    {
        JsonData json = ShopServer.Cached("pass");
        if (!Root.activeInHierarchy || json == null || json == shown) return;
        shown = json;
        Read(json["pass"]);
    }

    public void Close()
    {
        Root.SetActive(false);
    }

    // ── 서버 요청 ──
    private void Send(string action, Param param, Action<JsonData> ok)
    {
        if (busy) return;
        busy = true;
        Notice(string.Empty);
        ShopServer.Call(action, param, json =>
        {
            busy = false;
            if (this == null) return;
            Redraw();
            if (ok != null) ok(json);
        }, error =>
        {
            busy = false;
            if (this == null) return;
            Notice(ErrorText(error));
        });
    }

    private void Read(JsonData pass)
    {
        passLevel = Number(pass, "level");
        passExp = Number(pass, "xp");
        hasPremium = string.Equals(pass["premium"].ToString(), "true", StringComparison.OrdinalIgnoreCase);

        claimedFree.Clear();
        claimedPremium.Clear();
        for (int i = 0; i < pass["claimedFree"].Count; i++) claimedFree.Add(int.Parse(pass["claimedFree"][i].ToString()));
        for (int i = 0; i < pass["claimedPremium"].Count; i++) claimedPremium.Add(int.Parse(pass["claimedPremium"][i].ToString()));

        data = ScriptableObject.CreateInstance<PassSeasonData>();
        data.seasonName = "시즌 " + Number(pass, "season");
        data.seasonEndKst = string.Empty;   // 시즌 종료일은 시즌 기능(6단계)에서
        data.expPerLevel = Number(pass, "perLevel");
        data.premiumGemPrice = Number(pass, "price");

        rewardTypes.Clear();
        JsonData rewards = pass["rewards"];
        for (int i = 0; i < rewards.Count; i++)
            data.tiers.Add(new PassRewardTier
            {
                level = Number(rewards[i], "level"),
                freeReward = ReadReward(rewards[i], "free"),
                premiumReward = ReadReward(rewards[i], "premium"),
            });

        missionProgress.Clear();
        claimedMissions.Clear();
        JsonData missions = pass["missions"];
        for (int i = 0; i < missions.Count; i++)
        {
            string id = missions[i]["id"].ToString();
            data.dailyMissions.Add(new PassMissionData
            {
                missionId = id, title = missions[i]["title"].ToString(),
                goal = Number(missions[i], "goal"), rewardExp = Number(missions[i], "passXp"),
            });
            missionProgress[id] = Number(missions[i], "progress");
            if (string.Equals(missions[i]["claimed"].ToString(), "true", StringComparison.OrdinalIgnoreCase)) claimedMissions.Add(id);
        }

        loaded = true;
        if (Root.activeInHierarchy) RefreshAll();
    }

    private PassReward ReadReward(JsonData line, string side)
    {
        string type = line[side + "Type"].ToString();
        var reward = new PassReward
        {
            rewardName = line[side + "Name"].ToString(),
            icon = type == "GOLD" ? goldIcon : type == "JEM" ? jemIcon : null,
            amount = type == "GOLD" || type == "JEM" ? Number(line, side + "Amount") : 0,
        };
        rewardTypes[reward] = type;
        return reward;
    }

    private static int Number(JsonData obj, string key) { return int.Parse(obj[key].ToString()); }

    private void Notice(string message)
    {
        if (noticeText != null) noticeText.text = message;
    }

    private static string ErrorText(string error)
    {
        if (error == "not enough jem") return "젬이 부족합니다.";
        if (error == "already claimed") return "이미 받은 보상입니다.";
        if (error == "nothing to claim") return "받을 보상이 없습니다.";
        return "서버에 연결하지 못했습니다. 잠시 후 다시 시도해 주세요.";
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
        float scroll = rewardScroll != null ? rewardScroll.horizontalNormalizedPosition : 0f;
        BuildRewardList();
        BuildMissionList();
        if (rewardScroll != null) rewardScroll.horizontalNormalizedPosition = Mathf.Clamp01(scroll);
    }

    private void RefreshHeader()
    {
        if (seasonNameText != null) seasonNameText.text = data.seasonName;
        if (passLevelText != null) passLevelText.text = $"Lv.{passLevel}";

        int need = Mathf.Max(1, data.expPerLevel);
        if (passExpFill != null) passExpFill.fillAmount = Mathf.Clamp01((float)passExp / need);
        if (passExpText != null) passExpText.text = $"{passExp} / {need}";

        if (premiumPriceText != null) premiumPriceText.text = data.premiumGemPrice.ToString();
        if (premiumBuyButton != null) premiumBuyButton.gameObject.SetActive(loaded && !hasPremium);
        if (premiumOwnedObject != null) premiumOwnedObject.SetActive(loaded && hasPremium);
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

            FillRewardSlot(t, "Free", tier.freeReward, reached, claimedFree.Contains(tier.level));
            FillRewardSlot(t, "Premium", tier.premiumReward, reached && hasPremium, claimedPremium.Contains(tier.level));
        }
    }

    // prefix = "Free" 또는 "Premium" → FreeIcon / FreeAmount / FreeLock 같은 이름의 자식을 채움
    //   받을 수 있는 칸은 "받기"로 보이고, 누르면 받을 수 있는 보상을 모두 받는다
    private void FillRewardSlot(Transform column, string prefix, PassReward reward, bool unlocked, bool claimed)
    {
        bool hasReward = reward != null && (reward.icon != null || reward.amount > 0 || !string.IsNullOrEmpty(reward.rewardName));
        bool claimable = hasReward && unlocked && !claimed;
        Image icon = LobbyUIUtil.Find<Image>(column, prefix + "Icon");
        if (icon != null)
        {
            icon.sprite = hasReward ? reward.icon : null;
            icon.enabled = hasReward && reward.icon != null;
            icon.color = unlocked && !claimed ? reachedColor : lockedColor;
        }

        string type = string.Empty;
        if (hasReward) rewardTypes.TryGetValue(reward, out type);
        string label = !hasReward ? string.Empty
            : reward.amount > 0 ? $"x{reward.amount}"
            : type == "CHARACTER" ? "영웅" : "스킨";
        string shown = claimed ? "받음" : claimable ? $"<color=#FFD34D>받기 {label}</color>" : label;
        LobbyUIUtil.SetText(column, prefix + "Amount", shown);
        LobbyUIUtil.SetActive(column, prefix + "Lock", hasReward && !unlocked);

        Transform slot = LobbyUIUtil.FindDeep(column, prefix + "Slot");
        if (slot == null || !hasReward) return;
        Graphic graphic = slot.GetComponent<Graphic>();
        if (graphic == null)
        {
            Image clear = slot.gameObject.AddComponent<Image>();
            clear.color = Color.clear;
            graphic = clear;
        }
        graphic.raycastTarget = true;
        Button button = slot.GetComponent<Button>();
        if (button == null) button = slot.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.RemoveAllListeners();
        string rewardName = reward.amount > 0 ? $"{reward.rewardName} {reward.amount}" : reward.rewardName;
        bool premiumSlot = prefix == "Premium";
        button.onClick.AddListener(() =>
        {
            if (claimable) Send("claimPass", new Param(), ShowClaimed);
            else if (claimed) Notice($"{rewardName} : 이미 받았습니다.");
            else if (premiumSlot && !hasPremium) Notice($"{rewardName} : 프리미엄 패스 보상입니다.");
            else Notice($"{rewardName} : 패스 레벨을 올리면 받을 수 있습니다.");
        });
    }

    private void ShowClaimed(JsonData json)
    {
        var got = new List<string>();
        if (Number(json, "addGold") > 0) got.Add("골드 " + Number(json, "addGold"));
        if (Number(json, "addJem") > 0) got.Add("젬 " + Number(json, "addJem"));
        for (int i = 0; i < json["addItems"].Count; i++) got.Add(json["addItems"][i].ToString());
        Notice(string.Join(", ", got) + " 받았습니다.");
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
            bool claimedToday = claimedMissions.Contains(mission.missionId);

            LobbyUIUtil.SetText(t, "TitleText", mission.title);
            LobbyUIUtil.SetText(t, "ProgressText", $"{Mathf.Min(progress, goal)} / {goal}");
            LobbyUIUtil.SetText(t, "RewardText", $"+{mission.rewardExp} EXP");

            Image fill = LobbyUIUtil.Find<Image>(t, "ProgressFill");
            if (fill != null) fill.fillAmount = Mathf.Clamp01((float)progress / goal);

            Button claim = LobbyUIUtil.Find<Button>(t, "ClaimButton");
            if (claim != null)
            {
                claim.interactable = done && !claimedToday;
                string id = mission.missionId;
                int exp = mission.rewardExp;
                claim.onClick.RemoveAllListeners();
                claim.onClick.AddListener(() =>
                {
                    var param = new Param();
                    param.Add("missionId", id);
                    Send("claimMission", param, json => Notice($"패스 경험치 +{exp}"));
                });
            }
            LobbyUIUtil.SetText(t, "ClaimText", claimedToday ? "완료" : done ? "받기" : "진행 중");
        }
    }

    // 젬이 실수로 나가지 않게 한 번 더 눌러야 구매
    private void OnClickPremiumBuy()
    {
        if (!loaded || busy) return;
        if (Time.unscaledTime > buyConfirmUntil)
        {
            buyConfirmUntil = Time.unscaledTime + 4f;
            Notice($"젬 {data.premiumGemPrice}개로 구매하려면 한 번 더 누르세요.");
            return;
        }
        buyConfirmUntil = 0f;
        Send("buyPass", new Param(), json => Notice("프리미엄 패스를 구매했습니다."));
    }
}
