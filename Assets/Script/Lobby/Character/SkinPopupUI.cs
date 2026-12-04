using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// SkinPopupUI : 상점 V2 의 [캐릭터 스킨] / [무기 스킨] 버튼을 누르면 열리는 스킨 창
//   같은 스크립트를 캐릭터 스킨 창, 무기 스킨 창 두 곳에 붙이고 Kind 만 다르게 설정합니다.
//
//  화면 구성
//   - 왼쪽 : 스킨 칸 목록 (기본 스킨 + 앞으로 나올 스킨 + "준비 중" 칸)
//   - 오른쪽 : 고른 스킨 큰 그림, 이름, 상태, 버튼(착용 중 / 구매 / 출시 예정)
//
//  아직 스킨 데이터와 구매·착용 저장 기능은 없습니다. (UI 먼저 구현)
//  스킨이 나오면 Extra Skins 목록에 넣으면 칸이 자동으로 생깁니다. (나중에 뒤끝 차트로 옮겨도 같은 구조)
//
//  배치: CharacterSkin_BG / WeaponSkin_BG (창 전체, 처음엔 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────
public class SkinPopupUI : MonoBehaviour
{
    public enum SkinKind { Character, Weapon }

    [System.Serializable]
    public class SkinItem
    {
        public string skinId;
        public string skinName;
        public Sprite preview;
        public int gemPrice;
        public bool owned;
    }

    [SerializeField] private SkinKind kind = SkinKind.Character;

    [Header("창 전체 (어두운 배경 포함)")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private TMP_Text targetNameText;     // "OOO 의 캐릭터 스킨"

    [Header("스킨 칸 목록")]
    [SerializeField] private Transform slotContent;        // 스킨 칸이 쌓일 곳 (Grid Layout Group)
    [SerializeField] private GameObject slotTemplate;      // 스킨 칸 견본 (꺼져 있음)
    [SerializeField] private int comingSoonSlotCount = 5;  // "준비 중" 빈칸 개수
    [SerializeField] private Sprite comingSoonSprite;      // "준비 중" 칸 그림 (자물쇠 등)
    [SerializeField] private List<SkinItem> extraSkins = new List<SkinItem>();   // 앞으로 나올 스킨

    [Header("오른쪽 미리보기")]
    [SerializeField] private Image previewImage;
    [SerializeField] private TMP_Text previewNameText;
    [SerializeField] private TMP_Text previewStateText;
    [SerializeField] private Button actionButton;
    [SerializeField] private TMP_Text actionButtonText;

    private readonly List<SkinItem> items = new List<SkinItem>();
    private readonly List<GameObject> spawned = new List<GameObject>();
    private int equippedIndex;

    private GameObject Root => popupRoot != null ? popupRoot : gameObject;

    // 상점에서 [캐릭터 스킨] / [무기 스킨] 버튼을 누르면 불림
    public void Open(CharacterDisplayData data, Sprite portrait)
    {
        Root.SetActive(true);
        string characterName = data != null ? data.characterName : string.Empty;
        if (targetNameText != null)
            targetNameText.text = kind == SkinKind.Character ? $"{characterName} 의 캐릭터 스킨" : $"{characterName} 의 무기 스킨";

        items.Clear();
        items.Add(new SkinItem
        {
            skinId = "default",
            skinName = kind == SkinKind.Character ? "기본 스킨" : "기본 무기",
            preview = kind == SkinKind.Character ? portrait : (data != null ? data.weaponImage : null),
            owned = true,
        });
        items.AddRange(extraSkins);
        for (int i = 0; i < comingSoonSlotCount; i++)
            items.Add(new SkinItem { skinId = "", skinName = "준비 중", preview = comingSoonSprite, owned = false });

        equippedIndex = 0;   // 지금은 기본 스킨만 착용 가능
        BuildSlots();
        SelectSlot(0);
    }

    public void Close()
    {
        Root.SetActive(false);
    }

    private void BuildSlots()
    {
        if (slotTemplate != null) slotTemplate.SetActive(false);
        LobbyUIUtil.ClearSpawned(slotContent, slotTemplate);
        spawned.Clear();

        for (int i = 0; i < items.Count; i++)
        {
            GameObject slot = LobbyUIUtil.Spawn(slotTemplate, slotContent);
            if (slot == null) break;
            Transform t = slot.transform;
            SkinItem item = items[i];
            bool comingSoon = string.IsNullOrEmpty(item.skinId);

            LobbyUIUtil.SetSprite(t, "Preview", item.preview);
            LobbyUIUtil.SetText(t, "NameText", item.skinName);
            LobbyUIUtil.SetActive(t, "LockOverlay", !item.owned);
            LobbyUIUtil.SetActive(t, "EquippedBadge", i == equippedIndex);

            Button button = slot.GetComponent<Button>();
            int index = i;
            if (button != null)
            {
                button.onClick.AddListener(() => SelectSlot(index));
                button.interactable = !comingSoon;
            }
            spawned.Add(slot);
        }
    }

    private void SelectSlot(int index)
    {
        if (index < 0 || index >= items.Count) return;
        SkinItem item = items[index];

        for (int i = 0; i < spawned.Count; i++)
            if (spawned[i] != null) LobbyUIUtil.SetActive(spawned[i].transform, "SelectedFrame", i == index);

        if (previewImage != null)
        {
            previewImage.sprite = item.preview;
            previewImage.enabled = item.preview != null;
        }
        if (previewNameText != null) previewNameText.text = item.skinName;

        string state;
        string buttonText;
        bool buttonOn;
        if (index == equippedIndex) { state = "착용 중"; buttonText = "착용 중"; buttonOn = false; }
        else if (item.owned) { state = "보유"; buttonText = "착용하기"; buttonOn = false; }   // 착용 저장 기능은 추후
        else if (!string.IsNullOrEmpty(item.skinId)) { state = $"젬 {item.gemPrice}"; buttonText = "구매 준비 중"; buttonOn = false; }
        else { state = "출시 예정"; buttonText = "출시 예정"; buttonOn = false; }

        if (previewStateText != null) previewStateText.text = state;
        if (actionButtonText != null) actionButtonText.text = buttonText;
        if (actionButton != null) actionButton.interactable = buttonOn;
    }
}
