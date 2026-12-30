using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// ShopPopupV2 : 로비 [상점] 버튼을 누르면 열리는 새 캐릭터 상점 (버전 2)
//   기존 HeroPopup 은 그대로 두고, HeroPopup 이 쓰던 데이터(CharacterDisplayData / CharacterInfo)와
//   스프라이트를 그대로 가져다 새로 만든 창입니다.
//
//  화면 구성
//   - 왼쪽 위 : 역할 탭 [탱커] [딜러] [서포터] → 누르면 아래 캐릭터 버튼들이 그 역할 캐릭터로 바뀜
//   - 왼쪽 아래 : 캐릭터 버튼 목록 (보유 여부 / 잠금 표시)
//   - 오른쪽 : 고른 캐릭터의 미리보기, 체력·이동속도, 무기·스킬 설명, 가격(골드/젬)
//              [캐릭터 스킨] [무기 스킨] 버튼 → 각 스킨 창 열기
//   - 구매 버튼 → "구매하시겠습니까?" 확인 창 → 예 → 재화 차감 + 캐릭터 해금 → "구매 완료" 안내
//     (이미 보유 / 재화 부족이면 안내 창만 띄움)
//
//  배치: ShopV2_BG (창 전체, 처음엔 꺼져 있음). 로비 상점 버튼(Character_BT)의 OnClick 에서 Open() 을 부름.
// ─────────────────────────────────────────────────────────────────────────────
public class ShopPopupV2 : MonoBehaviour
{
    public enum CharacterRole { Tank, Deal, Support }

    [System.Serializable]
    public class ShopCharacterEntry
    {
        public CharacterDisplayData displayData;   // 이름 / 능력치 / 가격 (HeroPopup 과 같은 데이터)
        public CharacterInfo characterInfo;        // 미리보기용 UI 프리팹 (HeroPopup 과 같은 데이터)
        public Sprite portrait;                    // 캐릭터 버튼에 보일 그림
        public CharacterRole role;
    }

    [System.Serializable]
    public class RoleTab
    {
        public CharacterRole role;
        public string roleName;          // 탱커 / 딜러 / 서포터
        public Button button;
        public Image icon;
        public TMP_Text label;
        public GameObject selectedMark;
    }

    [Header("창 전체 (어두운 배경 포함)")]
    [SerializeField] private GameObject popupRoot;

    [Header("캐릭터 목록")]
    [SerializeField] private List<ShopCharacterEntry> characters = new List<ShopCharacterEntry>();
    [SerializeField] private List<RoleTab> roleTabs = new List<RoleTab>();
    [SerializeField] private Transform slotContent;        // 캐릭터 버튼이 쌓일 곳 (Grid Layout Group)
    [SerializeField] private GameObject slotTemplate;      // 캐릭터 버튼 견본 (꺼져 있음)
    [SerializeField] private Color tabOnColor = Color.white;
    [SerializeField] private Color tabOffColor = new Color(0.45f, 0.48f, 0.55f, 1f);

    [Header("고른 캐릭터 정보")]
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private Image roleIcon;
    [SerializeField] private TMP_Text roleText;
    [SerializeField] private Transform uiPrefabRoot;       // 캐릭터 미리보기 프리팹이 생길 곳 (HeroPopup 과 같은 방식)
    [SerializeField] private Image portraitFallback;       // 미리보기 프리팹이 없을 때 보일 그림
    [SerializeField] private TMP_Text hpText;
    [SerializeField] private Image hpFill;
    [SerializeField] private TMP_Text speedText;
    [SerializeField] private Image speedFill;
    [SerializeField] private float hpBarMax = 200f;        // 체력 막대가 꽉 차는 값
    [SerializeField] private float speedBarMax = 10f;      // 이동속도 막대가 꽉 차는 값
    [SerializeField] private Image weaponIcon;
    [SerializeField] private TMP_Text weaponDescText;
    [SerializeField] private Image skillIcon;
    [SerializeField] private TMP_Text skillDescText;

    [Header("가격 / 구매")]
    [SerializeField] private GameObject buyGroup;          // 구매 버튼 묶음 (보유 중이면 숨김)
    [SerializeField] private Button goldBuyButton;
    [SerializeField] private TMP_Text goldPriceText;
    [SerializeField] private Button jemBuyButton;
    [SerializeField] private TMP_Text jemPriceText;
    [SerializeField] private GameObject ownedLabel;        // "보유 중"
    [SerializeField] private Color goldPriceColor = new Color(0.906f, 0.682f, 0.341f, 1f);   // 골드 가격 글자색
    [SerializeField] private Color jemPriceColor = new Color(0.396f, 0.671f, 0.831f, 1f);    // 젬 가격 글자색
    [SerializeField] private Color priceLackColor = new Color(0.95f, 0.35f, 0.35f, 1f);      // 재화가 모자랄 때 글자색

    [Header("스킨 창")]
    [SerializeField] private Button characterSkinButton;
    [SerializeField] private Button weaponSkinButton;
    [SerializeField] private SkinPopupUI characterSkinPopup;
    [SerializeField] private SkinPopupUI weaponSkinPopup;

    [Header("구매 확인 / 안내 창")]
    [SerializeField] private GameObject confirmRoot;
    [SerializeField] private TMP_Text confirmMessageText;
    [SerializeField] private Button confirmYesButton;      // 예 (구매)
    [SerializeField] private Button confirmNoButton;       // 아니오
    [SerializeField] private Button confirmOkButton;       // 확인 (안내만 할 때)
    [SerializeField] private float purchaseTimeoutSeconds = 10f;

    private CharacterRole currentRole = CharacterRole.Tank;
    private ShopCharacterEntry selected;
    private readonly List<KeyValuePair<ShopCharacterEntry, GameObject>> spawnedSlots = new List<KeyValuePair<ShopCharacterEntry, GameObject>>();
    private System.Action pendingConfirmAction;
    private bool isBuying;
    private int purchaseCount;   // 구매 시도 번호 (시간 초과 검사용)

    private GameObject Root => popupRoot != null ? popupRoot : gameObject;

    private void Awake()
    {
        foreach (RoleTab tab in roleTabs)
        {
            CharacterRole role = tab.role;   // 람다 안에서 쓸 값을 따로 저장
            if (tab.button != null) tab.button.onClick.AddListener(() => SelectRole(role));
        }

        if (goldBuyButton != null) goldBuyButton.onClick.AddListener(() => OnClickBuy(true));
        if (jemBuyButton != null) jemBuyButton.onClick.AddListener(() => OnClickBuy(false));
        if (characterSkinButton != null) characterSkinButton.onClick.AddListener(OnClickCharacterSkin);
        if (weaponSkinButton != null) weaponSkinButton.onClick.AddListener(OnClickWeaponSkin);

        if (confirmYesButton != null) confirmYesButton.onClick.AddListener(OnClickConfirmYes);
        if (confirmNoButton != null) confirmNoButton.onClick.AddListener(CloseConfirm);
        if (confirmOkButton != null) confirmOkButton.onClick.AddListener(CloseConfirm);
    }

    private void OnEnable()
    {
        if (UserInfoManager.Instance != null) UserInfoManager.Instance.onCurrencyChanged += OnCurrencyChanged;
    }

    private void OnDisable()
    {
        if (UserInfoManager.Instance != null) UserInfoManager.Instance.onCurrencyChanged -= OnCurrencyChanged;
        isBuying = false;
    }

    // 로비 [상점] 버튼 → 창 열기
    public void Open()
    {
        Root.SetActive(true);
        if (confirmRoot != null) confirmRoot.SetActive(false);
        SelectRole(currentRole, true);
    }

    public void Close()
    {
        CloseConfirm();
        Root.SetActive(false);
    }

    // ── 역할 탭 ──
    public void SelectRole(CharacterRole role) => SelectRole(role, false);

    private void SelectRole(CharacterRole role, bool keepSelection)
    {
        currentRole = role;

        foreach (RoleTab tab in roleTabs)
        {
            bool on = tab.role == role;
            if (tab.icon != null) tab.icon.color = on ? tabOnColor : tabOffColor;
            if (tab.label != null) tab.label.color = on ? tabOnColor : tabOffColor;
            if (tab.selectedMark != null) tab.selectedMark.SetActive(on);
        }

        BuildSlots();

        ShopCharacterEntry first = null;
        foreach (ShopCharacterEntry entry in characters)
        {
            if (entry.role != role || entry.displayData == null) continue;
            if (keepSelection && entry == selected) { first = entry; break; }
            if (first == null) first = entry;
        }
        SelectCharacter(first);
    }

    // 지금 역할의 캐릭터 수만큼 견본 버튼을 복제
    private void BuildSlots()
    {
        if (slotTemplate != null) slotTemplate.SetActive(false);
        // 역할군별 캐릭터 버튼은 왼쪽 위부터 순서대로 놓는다
        var grid = slotContent != null ? slotContent.GetComponent<GridLayoutGroup>() : null;
        if (grid != null)
        {
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.childAlignment = TextAnchor.UpperLeft;
        }
        LobbyUIUtil.ClearSpawned(slotContent, slotTemplate);
        spawnedSlots.Clear();

        foreach (ShopCharacterEntry entry in characters)
        {
            if (entry.role != currentRole || entry.displayData == null) continue;

            GameObject slot = LobbyUIUtil.Spawn(slotTemplate, slotContent);
            if (slot == null) break;
            Transform t = slot.transform;

            Image portrait = LobbyUIUtil.Find<Image>(t, "Portrait");
            if (portrait != null && entry.portrait != null) portrait.sprite = entry.portrait;
            LobbyUIUtil.SetText(t, "NameText", entry.displayData.characterName);

            Button button = slot.GetComponent<Button>();
            ShopCharacterEntry captured = entry;
            if (button != null) button.onClick.AddListener(() => SelectCharacter(captured));

            spawnedSlots.Add(new KeyValuePair<ShopCharacterEntry, GameObject>(entry, slot));
        }
        RefreshSlotStates();
    }

    // 보유 / 잠금 / 선택 표시 다시 그리기
    private void RefreshSlotStates()
    {
        foreach (var pair in spawnedSlots)
        {
            if (pair.Value == null) continue;
            Transform t = pair.Value.transform;
            bool owned = IsOwned(pair.Key);
            LobbyUIUtil.SetActive(t, "LockOverlay", !owned);
            LobbyUIUtil.SetActive(t, "OwnedBadge", owned);
            LobbyUIUtil.SetActive(t, "SelectedFrame", pair.Key == selected);
            // 이미 선택된 캐릭터는 다시 눌리지 않는다 (색은 그대로)
            Button button = pair.Value.GetComponent<Button>();
            if (button != null)
            {
                button.transition = Selectable.Transition.None;
                button.interactable = pair.Key != selected;
            }
        }
    }

    // ── 캐릭터 선택 → 오른쪽 정보 갱신 ──
    public void SelectCharacter(ShopCharacterEntry entry)
    {
        selected = entry;
        RefreshSlotStates();
        RefreshDetail();
    }

    private void RefreshDetail()
    {
        CharacterDisplayData data = selected != null ? selected.displayData : null;

        if (nameText != null) nameText.text = data != null ? data.characterName : string.Empty;

        RoleTab tab = selected != null ? FindRoleTab(selected.role) : null;
        if (roleIcon != null) { roleIcon.sprite = tab != null && tab.icon != null ? tab.icon.sprite : null; roleIcon.enabled = roleIcon.sprite != null; }
        if (roleText != null) roleText.text = tab != null ? tab.roleName : string.Empty;

        if (hpText != null) hpText.text = data != null ? data.maxHP.ToString() : "-";
        if (hpFill != null) hpFill.fillAmount = data != null && hpBarMax > 0 ? Mathf.Clamp01(data.maxHP / hpBarMax) : 0f;
        if (speedText != null) speedText.text = data != null ? data.moveSpeed.ToString("0.#") : "-";
        if (speedFill != null) speedFill.fillAmount = data != null && speedBarMax > 0 ? Mathf.Clamp01(data.moveSpeed / speedBarMax) : 0f;

        if (weaponIcon != null && data != null && data.weaponImage != null) weaponIcon.sprite = data.weaponImage;
        if (weaponDescText != null) weaponDescText.text = data != null ? data.weaponDescription : string.Empty;
        if (skillIcon != null && data != null && data.skillIcon != null) skillIcon.sprite = data.skillIcon;
        if (skillDescText != null) skillDescText.text = data != null ? data.skillDescription : string.Empty;

        RefreshPreview();
        RefreshBuyState();
    }

    // 미리보기 : HeroPopup 처럼 CharacterInfo 의 UI 프리팹을 생성 (없으면 그림으로 대신)
    private void RefreshPreview()
    {
        if (uiPrefabRoot != null)
        {
            for (int i = uiPrefabRoot.childCount - 1; i >= 0; i--)
                Destroy(uiPrefabRoot.GetChild(i).gameObject);
        }

        bool spawned = false;
        if (selected != null && selected.characterInfo != null && selected.characterInfo.uiPrefab != null && uiPrefabRoot != null)
        {
            var preview = Instantiate(selected.characterInfo.uiPrefab, uiPrefabRoot);
            preview.transform.localPosition = Vector3.zero;
            preview.transform.localRotation = Quaternion.identity;
            BringToFront(preview);
            FitIntoPreviewArea(preview);
            spawned = true;
        }

        if (portraitFallback != null)
        {
            portraitFallback.sprite = selected != null ? selected.portrait : null;
            portraitFallback.enabled = !spawned && portraitFallback.sprite != null;
        }
    }

    // 캐릭터 그림(SpriteRenderer)이 팝업 배경 뒤로 숨지 않게, 팝업 캔버스보다 한 칸 앞에 그린다
    private void BringToFront(GameObject preview)
    {
        Canvas canvas = uiPrefabRoot.GetComponentInParent<Canvas>(true);
        if (canvas == null) return;
        var group = preview.GetComponent<UnityEngine.Rendering.SortingGroup>();
        if (group == null) group = preview.AddComponent<UnityEngine.Rendering.SortingGroup>();
        group.sortingLayerID = canvas.sortingLayerID;
        group.sortingOrder = canvas.sortingOrder + 1;
    }

    // 캐릭터 그림을 미리보기 칸 크기에 맞춰 줄이고 가운데에 놓는다
    private void FitIntoPreviewArea(GameObject preview)
    {
        var area = uiPrefabRoot.parent as RectTransform;
        if (area == null) return;
        Bounds body;
        if (!TryGetBodyBounds(preview, out body)) return;

        var corners = new Vector3[4];
        area.GetWorldCorners(corners);
        float width = Mathf.Abs(corners[2].x - corners[0].x);
        float height = Mathf.Abs(corners[2].y - corners[0].y);
        if (width <= 0f || height <= 0f || body.size.x <= 0f || body.size.y <= 0f) return;

        float ratio = Mathf.Min(width / body.size.x, height / body.size.y) * 0.85f;
        preview.transform.localScale = Vector3.Scale(preview.transform.localScale, new Vector3(ratio, ratio, 1f));

        if (!TryGetBodyBounds(preview, out body)) return;
        Vector3 move = (corners[0] + corners[2]) * 0.5f - body.center;
        move.z = 0f;
        preview.transform.position += move;
    }

    // 그림자·이펙트를 뺀 캐릭터 그림 전체의 크기
    private static bool TryGetBodyBounds(GameObject preview, out Bounds body)
    {
        body = new Bounds();
        bool found = false;
        foreach (SpriteRenderer r in preview.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (!r.enabled || r.sprite == null || r.color.a <= 0.01f) continue;
            string n = r.name;
            if (n.Contains("Shadow") || n.Contains("AURA") || n.Contains("SMOKE")) continue;
            if (!found) { body = r.bounds; found = true; }
            else body.Encapsulate(r.bounds);
        }
        return found;
    }

    private void RefreshBuyState()
    {
        CharacterDisplayData data = selected != null ? selected.displayData : null;
        bool owned = selected != null && IsOwned(selected);

        if (ownedLabel != null) ownedLabel.SetActive(data != null && owned);
        if (buyGroup != null) buyGroup.SetActive(data != null && !owned);
        if (data == null) return;

        int gold = UserInfoManager.Instance != null ? UserInfoManager.Instance.GetGold() : 0;
        int jem = UserInfoManager.Instance != null ? UserInfoManager.Instance.GetJem() : 0;

        int goldPrice = GoldPrice(data);
        int gemPrice = GemPrice(data);
        if (goldPriceText != null) { goldPriceText.text = goldPrice.ToString(); goldPriceText.color = gold >= goldPrice ? goldPriceColor : priceLackColor; }
        if (jemPriceText != null) { jemPriceText.text = gemPrice.ToString(); jemPriceText.color = jem >= gemPrice ? jemPriceColor : priceLackColor; }
        if (goldBuyButton != null) goldBuyButton.gameObject.SetActive(goldPrice > 0);
        if (jemBuyButton != null) jemBuyButton.gameObject.SetActive(gemPrice > 0);
    }

    private void OnCurrencyChanged(int gold, int jem)
    {
        if (Root.activeInHierarchy) RefreshBuyState();
    }

    private bool IsOwned(ShopCharacterEntry entry)
    {
        if (entry == null || entry.displayData == null || UserCharacterDataManager.Instance == null) return false;
        return !UserCharacterDataManager.Instance.IsCharacterLocked(entry.displayData.characterDataKey);
    }

    private RoleTab FindRoleTab(CharacterRole role)
    {
        foreach (RoleTab tab in roleTabs) if (tab.role == role) return tab;
        return null;
    }

    // ── 구매 ──
    private void OnClickBuy(bool payWithGold)
    {
        if (selected == null || selected.displayData == null || isBuying) return;
        CharacterDisplayData data = selected.displayData;

        if (UserInfoManager.Instance == null || UserCharacterDataManager.Instance == null)
        {
            ShowNotice("유저 정보를 불러오는 중이에요.\n잠시 후 다시 시도해 주세요.");
            return;
        }
        if (IsOwned(selected))
        {
            ShowNotice("이미 보유한 캐릭터예요.");
            return;
        }

        string currency = payWithGold ? "골드" : "젬";
        int price = payWithGold ? GoldPrice(data) : GemPrice(data);
        int have = payWithGold ? UserInfoManager.Instance.GetGold() : UserInfoManager.Instance.GetJem();

        if (have < price)
        {
            ShowNotice($"{currency}가 부족해요.\n(보유 {have} / 필요 {price})");
            return;
        }

        ShowConfirm($"{data.characterName}\n{currency} {price}개로 구매하시겠습니까?", () => DoBuy(payWithGold));
    }

    private void DoBuy(bool payWithGold)
    {
        ShopCharacterEntry target = selected;
        CharacterDisplayData data = target.displayData;
        isBuying = true;
        ShowNotice("구매 처리 중...", false);

        int thisPurchase = ++purchaseCount;
        StartCoroutine(PurchaseTimeout(thisPurchase));

        var param = new BackEnd.Param();
        param.Add("heroKey", data.characterDataKey);
        param.Add("currency", payWithGold ? "gold" : "jem");
        ShopServer.Call("buyHero", param, json =>
        {
            isBuying = false;
            purchaseCount++;   // 이전 시간 초과 검사를 무효로 만듦
            SyncOldShopLockIcons(data.characterDataKey);
            RefreshSlotStates();
            RefreshBuyState();
            ShowNotice($"{data.characterName} 구매 완료!");
        }, error =>
        {
            isBuying = false;
            purchaseCount++;
            ShopServer.Refresh(ok => { RefreshSlotStates(); RefreshBuyState(); });
            ShowNotice("구매에 실패했어요.\n잠시 후 다시 시도해 주세요.");
        });
    }

    // 가격의 원본은 콘솔 Character 차트 (못 읽었으면 에셋 값)
    private static int GoldPrice(CharacterDisplayData data) { return ShopServer.Price(data.characterDataKey, true, data.goldPrice); }
    private static int GemPrice(CharacterDisplayData data) { return ShopServer.Price(data.characterDataKey, false, data.gemPrice); }

    // 서버 응답이 오지 않으면 일정 시간 뒤 실패 안내
    private IEnumerator PurchaseTimeout(int purchaseId)
    {
        yield return new WaitForSecondsRealtime(purchaseTimeoutSeconds);
        if (!isBuying || purchaseId != purchaseCount) yield break;
        isBuying = false;
        ShowNotice("구매에 실패했어요.\n잠시 후 다시 시도해 주세요.");
    }

    // 기존 HeroPopup 의 캐릭터 버튼 잠금 아이콘도 같이 풀어 준다 (꺼져 있는 것 포함)
    private void SyncOldShopLockIcons(string characterKey)
    {
        var oldButtons = FindObjectsByType<CharacterSelectButtonUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var btn in oldButtons)
        {
            if (btn.displayData != null && btn.displayData.characterDataKey == characterKey)
                btn.UnlockAndHideLockIcon();
        }
    }

    // ── 스킨 창 ──
    private void OnClickCharacterSkin()
    {
        if (selected == null || characterSkinPopup == null) return;
        characterSkinPopup.Open(selected.displayData, selected.portrait);
    }

    private void OnClickWeaponSkin()
    {
        if (selected == null || weaponSkinPopup == null) return;
        weaponSkinPopup.Open(selected.displayData, selected.portrait);
    }

    // ── 확인 / 안내 창 ──
    private void ShowConfirm(string message, System.Action onYes)
    {
        pendingConfirmAction = onYes;
        SetConfirmButtons(true, false);
        if (confirmMessageText != null) confirmMessageText.text = message;
        if (confirmRoot != null) confirmRoot.SetActive(true);
    }

    private void ShowNotice(string message, bool showOk = true)
    {
        pendingConfirmAction = null;
        SetConfirmButtons(false, showOk);
        if (confirmMessageText != null) confirmMessageText.text = message;
        if (confirmRoot != null) confirmRoot.SetActive(true);
    }

    private void SetConfirmButtons(bool yesNo, bool ok)
    {
        if (confirmYesButton != null) confirmYesButton.gameObject.SetActive(yesNo);
        if (confirmNoButton != null) confirmNoButton.gameObject.SetActive(yesNo);
        if (confirmOkButton != null) confirmOkButton.gameObject.SetActive(ok);
    }

    private void OnClickConfirmYes()
    {
        System.Action action = pendingConfirmAction;
        pendingConfirmAction = null;
        action?.Invoke();
    }

    private void CloseConfirm()
    {
        if (isBuying) return;   // 구매 처리 중에는 닫지 않음
        pendingConfirmAction = null;
        if (confirmRoot != null) confirmRoot.SetActive(false);
    }
}
