using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// EmoteUI : 이모트 버튼 + 이모트 고르는 창 (퀵채팅 버튼 바로 위)
//
//  - [이모트] 버튼을 누르면 이모트 그림 목록(3칸씩)이 버튼 왼쪽에 열린다.
//  - 그림을 누르면 보내고 창이 닫힌다. 버튼을 다시 누르거나 Auto Close Seconds 가 지나도 닫힌다.
//  - 내 캐릭터가 죽어 있으면 버튼이 흐려지고 눌리지 않는다. (보낸 뒤 쿨타임은 버튼에 시계 방향으로 표시)
//  - 경기 중(Playing)에만 버튼이 보인다.
//
//  배치: 각 플레이 씬 Canvas > Emote 오브젝트 (EmoteManager 와 같은 오브젝트)
// ─────────────────────────────────────────────────────────────────────────────

public class EmoteUI : MonoBehaviour
{
    [Header("연결")]
    public EmoteManager manager;

    [Header("이모트 버튼")]
    public Button openButton;          // 이모트 버튼
    public CanvasGroup buttonGroup;    // 못 쓸 때 흐리게
    public Image cooldownFill;         // 쿨타임 표시 (Image Type = Filled, Radial 360)
    [Range(0f, 1f)] public float disabledAlpha = 0.35f;

    [Header("이모트 고르는 창")]
    public GameObject panel;           // 창 전체
    public Transform gridContent;      // 그림 칸이 쌓일 곳 (Grid Layout Group)
    public GameObject slotTemplate;    // 그림 한 칸 견본 (꺼져 있음) : 자식 "Icon" (Image)
    public float autoCloseSeconds = 4f;

    [Header("경기 중에만 보일 오브젝트 (버튼)")]
    public GameObject[] playingOnly;

    private readonly List<GameObject> spawnedSlots = new List<GameObject>();
    private float closeAt;
    private int lastPlaying = -1;

    private void Awake()
    {
        if (manager == null) manager = GetComponent<EmoteManager>();
        if (openButton != null) openButton.onClick.AddListener(TogglePanel);
        if (slotTemplate != null) slotTemplate.SetActive(false);
        if (panel != null) panel.SetActive(false);
    }

    private void Update()
    {
        if (manager == null) return;

        bool playing = manager.IsPlayingPhase;
        int playingState = playing ? 1 : 0;
        if (playingState != lastPlaying)
        {
            lastPlaying = playingState;
            if (playingOnly != null)
                foreach (var go in playingOnly) if (go != null) go.SetActive(playing);
        }

        bool canUse = manager.CanUse;
        bool ready = canUse && manager.CooldownRemaining <= 0f;
        if (openButton != null) openButton.interactable = ready;
        if (buttonGroup != null) buttonGroup.alpha = canUse ? 1f : disabledAlpha;
        if (cooldownFill != null) cooldownFill.fillAmount = canUse ? manager.CooldownRatio : 0f;

        if (panel != null && panel.activeSelf && (!canUse || Time.unscaledTime >= closeAt)) ClosePanel();
    }

    public void TogglePanel()
    {
        if (panel == null) return;
        if (panel.activeSelf) ClosePanel();
        else OpenPanel();
    }

    public void OpenPanel()
    {
        if (panel == null || manager == null || !manager.CanUse) return;
        panel.SetActive(true);
        if (spawnedSlots.Count != manager.Count) BuildSlots();
        closeAt = Time.unscaledTime + Mathf.Max(1f, autoCloseSeconds);
    }

    public void ClosePanel()
    {
        if (panel != null) panel.SetActive(false);
    }

    private void BuildSlots()
    {
        foreach (var go in spawnedSlots) if (go != null) Destroy(go);
        spawnedSlots.Clear();
        if (slotTemplate == null || gridContent == null) return;

        for (int i = 0; i < manager.Count; i++)
        {
            Sprite sprite = manager.GetSprite(i);
            if (sprite == null) continue;

            GameObject slot = Instantiate(slotTemplate, gridContent);
            slot.name = "Emote_" + (i + 1);
            slot.SetActive(true);
            spawnedSlots.Add(slot);

            Transform iconT = slot.transform.Find("Icon");
            Image iconImage = iconT != null ? iconT.GetComponent<Image>() : null;
            if (iconImage != null)
            {
                iconImage.sprite = sprite;
                iconImage.preserveAspect = true;
            }

            Button button = slot.GetComponent<Button>();
            if (button != null)
            {
                int index = i;
                button.onClick.AddListener(() => OnPick(index));
            }
        }
    }

    private void OnPick(int index)
    {
        if (manager != null) manager.TrySend(index);
        ClosePanel();
    }
}
