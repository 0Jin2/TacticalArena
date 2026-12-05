using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// QuickChatUI : 퀵채팅 버튼 + 퀵 메시지 목록 창 (게임 화면 왼쪽)
//
//  - [퀵채팅] 버튼을 누르면 지금 모드(BOMB 은 공격/수비 역할)에 맞는 메시지 목록(최대 8개)이 열린다.
//  - 메시지를 누르면 보내고 창이 닫힌다. 버튼을 다시 누르거나 Auto Close Seconds 가 지나도 닫힌다.
//  - 내 캐릭터가 죽어 있으면 버튼이 흐려지고 눌리지 않는다. (보낸 뒤 쿨타임은 버튼에 시계 방향으로 표시)
//  - 경기 중(Playing)에만 버튼과 팀 메시지 기록이 보인다.
//  - 목록 줄 배경색은 TeamColorSettings 의 "나" 색을 따른다.
//
//  배치: 각 플레이 씬 Canvas > QuickChat 오브젝트 (QuickChatManager 와 같은 오브젝트)
// ─────────────────────────────────────────────────────────────────────────────

public class QuickChatUI : MonoBehaviour
{
    [Header("연결")]
    public QuickChatManager manager;

    [Header("퀵채팅 버튼")]
    public Button openButton;          // 퀵채팅 버튼
    public CanvasGroup buttonGroup;    // 못 쓸 때 흐리게
    public Image cooldownFill;         // 쿨타임 표시 (Image Type = Filled, Radial 360)
    [Range(0f, 1f)] public float disabledAlpha = 0.35f;   // 죽었을 때 등 못 쓸 때 버튼 투명도

    [Header("퀵 메시지 목록 창")]
    public GameObject panel;           // 목록 창 전체
    public TMP_Text titleText;         // 창 제목 (예: 퀵 메시지 · 공격팀)
    public Transform listContent;      // 메시지 줄이 쌓일 곳 (Vertical Layout Group)
    public GameObject optionTemplate;  // 메시지 한 줄 견본 (꺼져 있음) : 자식 "Number", "Text" (TMP)
    public float autoCloseSeconds = 4f;                    // 아무것도 안 누르면 자동으로 닫히는 시간
    [Range(0f, 1f)] public float optionBackgroundAlpha = 0.85f;   // 줄 배경 투명도 (색은 TeamColorSettings 의 "나" 색)
    public Color optionTextColor = new Color(0.08f, 0.09f, 0.12f, 1f);

    [Header("경기 중에만 보일 오브젝트 (버튼, 팀 메시지 기록)")]
    public GameObject[] playingOnly;

    private readonly List<GameObject> spawnedOptions = new List<GameObject>();
    private QuickChatList openedList;
    private float closeAt;
    private int lastPlaying = -1;   // -1 = 아직 한 번도 적용 안 함, 0 = 경기 중 아님, 1 = 경기 중

    private void Awake()
    {
        if (manager == null) manager = GetComponent<QuickChatManager>();
        if (openButton != null) openButton.onClick.AddListener(TogglePanel);
        if (optionTemplate != null) optionTemplate.SetActive(false);
        if (panel != null) panel.SetActive(false);
    }

    private void Update()
    {
        if (manager == null) return;

        // 경기 중에만 버튼/기록 표시
        bool playing = manager.IsPlayingPhase;
        int playingState = playing ? 1 : 0;
        if (playingState != lastPlaying)
        {
            lastPlaying = playingState;
            if (playingOnly != null)
                foreach (var go in playingOnly) if (go != null) go.SetActive(playing);
        }

        // 버튼 상태 (죽었으면 흐리게 + 못 누름)
        bool canUse = manager.CanUse;
        bool ready = canUse && manager.CooldownRemaining <= 0f;
        if (openButton != null) openButton.interactable = ready;
        if (buttonGroup != null) buttonGroup.alpha = canUse ? 1f : disabledAlpha;
        if (cooldownFill != null) cooldownFill.fillAmount = canUse ? manager.CooldownRatio : 0f;

        // 목록 창이 열려 있을 때
        if (panel != null && panel.activeSelf)
        {
            if (!canUse || Time.unscaledTime >= closeAt) { ClosePanel(); return; }
            if (manager.CurrentList != openedList) BuildOptions();   // BOMB 라운드가 바뀌어 공수가 바뀐 경우
        }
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
        BuildOptions();
        closeAt = Time.unscaledTime + Mathf.Max(1f, autoCloseSeconds);
    }

    public void ClosePanel()
    {
        if (panel != null) panel.SetActive(false);
    }

    // 지금 목록(모드 / 공수)에 맞게 메시지 줄을 다시 만든다
    private void BuildOptions()
    {
        foreach (var go in spawnedOptions) if (go != null) Destroy(go);
        spawnedOptions.Clear();

        var set = manager.chatSet;
        if (set == null || optionTemplate == null || listContent == null) return;

        openedList = manager.CurrentList;
        if (titleText != null) titleText.text = set.GetTitle(openedList);

        Color background = TeamView.Settings != null ? TeamView.Settings.selfColor : Color.white;
        background.a = optionBackgroundAlpha;

        int count = set.CountOf(openedList);
        for (int i = 0; i < count; i++)
        {
            string text = set.GetText(openedList, i);
            if (text == null) continue;

            GameObject row = Instantiate(optionTemplate, listContent);
            row.SetActive(true);
            spawnedOptions.Add(row);

            var image = row.GetComponent<Image>();
            if (image != null) image.color = background;
            SetChildText(row.transform, "Number", (i + 1).ToString());
            SetChildText(row.transform, "Text", text);

            var button = row.GetComponent<Button>();
            if (button != null)
            {
                QuickChatList list = openedList;
                int index = i;   // 람다 안에서 쓸 번호를 따로 저장
                button.onClick.AddListener(() => OnPick(list, index));
            }
        }
    }

    private void OnPick(QuickChatList list, int index)
    {
        if (manager != null) manager.TrySend(list, index);
        ClosePanel();
    }

    private void SetChildText(Transform row, string childName, string value)
    {
        Transform child = row.Find(childName);
        var text = child != null ? child.GetComponent<TMP_Text>() : null;
        if (text == null) return;
        text.text = value;
        text.color = optionTextColor;
    }
}
