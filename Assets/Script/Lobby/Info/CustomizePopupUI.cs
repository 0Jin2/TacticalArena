using System.Collections.Generic;
using LitJson;
using BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// CustomizePopupUI : 커스터마이즈 창 (프로필 상세 → 커스터마이즈)
//   아이콘 = 내가 가진 영웅의 얼굴, 프레임 = 기본 + 획득한 프레임.
//   이모트는 모두 기본 제공, 이펙트는 아직 아이템이 없다.
//   Customize_BG 오브젝트에 붙인다. (Tools > TAA > 커스터마이즈 창 연결)
// ─────────────────────────────────────────────────────────────────────────────
public class CustomizePopupUI : MonoBehaviour
{
    [SerializeField] private CharacterCatalog heroCatalog;
    [SerializeField] private Sprite defaultFrame;
    [SerializeField] private TMP_FontAsset font;

    [Header("탭 순서: 아이콘 / 프레임 / 이모트 / 이펙트")]
    [SerializeField] private Toggle[] tabs;
    [SerializeField] private RectTransform[] contents;     // 각 탭의 Scroll Content
    [SerializeField] private GameObject[] slotTemplates;   // 각 탭의 SlotTemplate

    [Header("오른쪽 미리보기")]
    [SerializeField] private Image previewImage;
    [SerializeField] private TMP_Text previewName;
    [SerializeField] private TMP_Text previewState;
    [SerializeField] private Button actionButton;
    [SerializeField] private TMP_Text actionText;

    private readonly List<GameObject> slots = new List<GameObject>();
    private int tab;
    private string selected;
    private bool busy;

    private void Awake()
    {
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            if (tabs[i] != null) tabs[i].onValueChanged.AddListener(on => { if (on) Show(index); });
        }
        if (actionButton != null) actionButton.onClick.AddListener(Equip);
    }

    private void OnEnable()
    {
        ShopServer.Changed += Redraw;
        ShopServer.RefreshIfStale();
        busy = false;
        Show(0);
    }

    private void OnDisable()
    {
        ShopServer.Changed -= Redraw;
    }

    private void Show(int index)
    {
        tab = index;
        selected = null;
        Redraw();
    }

    private string SlotName { get { return tab == 0 ? "icon" : "frame"; } }
    private string Equipped { get { return tab == 0 ? ShopServer.ProfileIcon : ShopServer.ProfileFrame; } }

    private void Redraw()
    {
        foreach (var go in slots) Destroy(go);
        slots.Clear();

        var ids = new List<string>();
        if (tab == 0 && heroCatalog != null)
        {
            foreach (var hero in heroCatalog.characters)
                if (hero != null && ShopServer.HasHero(hero.characterId)) ids.Add(hero.characterId);
        }
        else if (tab == 1)
        {
            ids.Add("frame_basic");
            foreach (var item in ShopServer.ProfileItems)
                if (item.StartsWith("frame") && item != "frame_basic") ids.Add(item);
        }

        if (selected == null || !ids.Contains(selected))
            selected = ids.Contains(Equipped) ? Equipped : (ids.Count > 0 ? ids[0] : null);

        if (tab < contents.Length && contents[tab] != null && slotTemplates[tab] != null)
            foreach (var id in ids) CreateSlot(id);

        RefreshPreview();
    }

    private void CreateSlot(string id)
    {
        var go = Instantiate(slotTemplates[tab], contents[tab]);
        go.SetActive(true);
        slots.Add(go);

        var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        Place(icon.rectTransform, go.transform, 0.1f, 0.28f, 0.9f, 0.95f);
        icon.sprite = SpriteOf(id);
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        var label = new GameObject("Name", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        Place(label.rectTransform, go.transform, 0.04f, 0.03f, 0.96f, 0.27f);
        if (font != null) label.font = font;
        label.text = id == Equipped ? "장착 중" : NameOf(id);
        label.color = id == Equipped ? new Color(0.45f, 1f, 0.55f) : Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 1f;
        label.fontSizeMax = 40f;
        label.raycastTarget = false;

        var button = go.GetComponent<Button>();
        if (button != null) button.onClick.AddListener(() => { selected = id; RefreshPreview(); });
    }

    private static void Place(RectTransform rt, Transform parent, float x0, float y0, float x1, float y1)
    {
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private Sprite SpriteOf(string id)
    {
        if (tab == 1) return defaultFrame;
        return heroCatalog != null ? heroCatalog.GetIcon(id) : null;
    }

    private string NameOf(string id)
    {
        if (tab == 1) return id == "frame_basic" ? "기본 프레임" : id;
        var hero = heroCatalog != null ? heroCatalog.Get(id) : null;
        return hero != null ? hero.characterName : id;
    }

    private void RefreshPreview()
    {
        bool has = selected != null;
        if (previewImage != null)
        {
            previewImage.sprite = has ? SpriteOf(selected) : null;
            previewImage.enabled = previewImage.sprite != null;
            previewImage.preserveAspect = true;
        }

        string name = has ? NameOf(selected) : (tab == 2 ? "이모트" : tab == 3 ? "이펙트" : "아이템 없음");
        string state = has ? (selected == Equipped ? "장착 중" : "보유 중")
                     : tab == 2 ? "모두 기본 제공" : tab == 3 ? "보유한 이펙트 없음" : "";
        if (previewName != null) previewName.text = name;
        if (previewState != null) previewState.text = state;

        bool canEquip = has && selected != Equipped && !busy;
        if (actionButton != null)
        {
            actionButton.gameObject.SetActive(has);
            actionButton.interactable = canEquip;
        }
        if (actionText != null) actionText.text = has && selected == Equipped ? "장착 중" : "장착";
    }

    private void Equip()
    {
        if (busy || selected == null || selected == Equipped) return;
        busy = true;
        RefreshPreview();

        var param = new Param();
        param.Add("slot", SlotName);
        param.Add("itemId", selected);
        ShopServer.Call("equip", param,
            json => { busy = false; if (this != null && isActiveAndEnabled) Redraw(); },
            error =>
            {
                busy = false;
                if (this == null) return;
                RefreshPreview();
                LobbyToast.Show("장착하지 못했어요. 잠시 뒤 다시 시도해 주세요.", previewName);
            });
    }
}
