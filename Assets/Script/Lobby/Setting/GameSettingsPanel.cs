using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// GameSettingsPanel : 게임 중 설정 창 (코드로 그리는 화면. 로비는 디자인된 SettingPopup 을 SettingsPopupBinder 가 연결)
//
//   열기 : GameSettingsPanel.Open()  (게임 중 오른쪽 위 "설정" 버튼)
//   닫기 : 오른쪽 위 X 또는 바깥 어두운 곳 터치. 닫을 때 서버에도 저장한다.
//   값은 바꾸는 즉시 GameSettings 에 저장·적용된다.
//
//   항목을 늘리려면 BuildRows() 에 ToggleRow / ChoiceRow / SliderRow 한 줄을 추가하면 된다.
// ─────────────────────────────────────────────────────────────────────────────

public class GameSettingsPanel : MonoBehaviour
{
    private static GameSettingsPanel current;

    public static bool IsOpen { get { return current != null; } }

    /// <summary>창이 닫힌 직후</summary>
    public static event Action Closed;

    private const float RowHeight = 96f;
    private const float LabelSize = 36f;

    private RectTransform content;
    private readonly List<Action> refreshers = new List<Action>();
    private int rowIndex;

    public static void Open()
    {
        if (current != null) return;
        SettingsUi.EnsureEventSystem();
        var go = new GameObject("GameSettingsPanel", typeof(RectTransform));
        current = go.AddComponent<GameSettingsPanel>();
        current.Build();
    }

    public static void Close()
    {
        if (current == null) return;
        GameSettings.PushToServer();
        Destroy(current.gameObject);
        current = null;
        if (Closed != null) Closed();
    }

    private void OnDestroy()
    {
        GameSettings.Changed -= RefreshAll;
        if (current == this) current = null;
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 창 뼈대

    private void Build()
    {
        gameObject.layer = 5;
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 800;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        // 바깥 어두운 배경 (누르면 닫힘)
        var dim = SettingsUi.Rect("Dim", transform);
        SettingsUi.Stretch(dim);
        SettingsUi.Image(dim, new Color(0f, 0f, 0f, 0.65f));
        dim.gameObject.AddComponent<Button>().onClick.AddListener(Close);

        // 창
        var window = SettingsUi.Rect("Window", transform);
        window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
        window.sizeDelta = new Vector2(1280f, 960f);
        SettingsUi.Image(window, SettingsUi.WindowColor);

        // 제목
        var title = SettingsUi.Rect("Title", window);
        title.anchorMin = new Vector2(0f, 1f);
        title.anchorMax = new Vector2(1f, 1f);
        title.pivot = new Vector2(0.5f, 1f);
        title.sizeDelta = new Vector2(0f, 110f);
        SettingsUi.Text(title, "설정", 52f, TextAlignmentOptions.Center);

        TextMeshProUGUI closeLabel;
        var closeBtn = SettingsUi.Button(window, "X", new Vector2(90f, 90f), SettingsUi.ButtonColor, Close, out closeLabel, 44f);
        var closeRect = (RectTransform)closeBtn.transform;
        closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(1f, 1f);
        closeRect.anchoredPosition = new Vector2(-12f, -10f);

        // 아래 버튼줄
        var footer = SettingsUi.Rect("Footer", window);
        footer.anchorMin = new Vector2(0f, 0f);
        footer.anchorMax = new Vector2(1f, 0f);
        footer.pivot = new Vector2(0.5f, 0f);
        footer.sizeDelta = new Vector2(-48f, 100f);
        footer.anchoredPosition = new Vector2(0f, 12f);
        var footerLayout = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
        footerLayout.childAlignment = TextAnchor.MiddleRight;
        footerLayout.spacing = 16f;
        footerLayout.childControlWidth = false;
        footerLayout.childControlHeight = false;
        footerLayout.childForceExpandWidth = false;
        footerLayout.childForceExpandHeight = false;
        BuildFooter(footer);

        // 스크롤 영역
        var viewport = SettingsUi.Rect("Viewport", window);
        SettingsUi.Stretch(viewport, 24f, 24f, 116f, 124f);
        viewport.gameObject.AddComponent<RectMask2D>();
        SettingsUi.Image(viewport, new Color(0f, 0f, 0f, 0f));   // 빈 곳을 잡아도 스크롤되도록

        content = SettingsUi.Rect("Content", viewport);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(0, 0, 0, 12);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        BuildRows();
        RefreshAll();
        GameSettings.Changed += RefreshAll;
    }

    private void BuildFooter(RectTransform footer)
    {
        TextMeshProUGUI label;
        SettingsUi.Button(footer, "기본값으로", new Vector2(260f, 80f), SettingsUi.ButtonColor, GameSettings.ResetToDefault, out label);
        SettingsUi.Button(footer, "닫기", new Vector2(220f, 80f), SettingsUi.AccentColor, Close, out label);
    }

    private void RefreshAll()
    {
        for (int i = 0; i < refreshers.Count; i++) refreshers[i]();
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 항목 목록

    private void BuildRows()
    {
        // 로비 설정 팝업(SettingPopup)과 같은 순서
        Section("게임 플레이");
        ToggleRow("자동 재장전", d => d.autoReload, (d, v) => d.autoReload = v);
        ToggleRow("진동", d => d.vibration, (d, v) => d.vibration = v);
        ToggleRow("화면 흔들림", d => d.shakeEnabled, (d, v) => d.shakeEnabled = v);
        SliderRow("흔들림 강도", d => d.shakeStrength, (d, v) => d.shakeStrength = v, d => d.shakeEnabled);
        ToggleRow("데미지 숫자 표시", d => d.showDamageNumbers, (d, v) => d.showDamageNumbers = v);
        ToggleRow("체력 숫자 표시", d => d.showHpNumbers, (d, v) => d.showHpNumbers = v);
        ToggleRow("핑 / FPS 표시", d => d.showPingFps, (d, v) => d.showPingFps = v);

        Section("그래픽");
        ChoiceRow("그래픽 품질", GameSettings.GraphicsQualityNames, d => d.graphicsQuality, (d, v) => d.graphicsQuality = v);

        Section("조작");
        ToggleRow("왼손 모드", d => d.leftHanded, (d, v) => d.leftHanded = v);
        ChoiceRow("조이스틱 방식", GameSettings.JoystickTypeNames, d => d.joystickType, (d, v) => d.joystickType = v);
        SliderRow("조이스틱 크기", d => d.joystickSize, (d, v) => d.joystickSize = v);
        SliderRow("조이스틱 감도", d => d.joystickSensitivity, (d, v) => d.joystickSensitivity = v);
        ActionRow("버튼 배치", "편집", () => { Close(); HudLayoutEditor.Open(); });

        Section("접근성");
        ChoiceRow("색약 모드", GameSettings.ColorBlindNames, d => d.colorBlindMode, (d, v) => d.colorBlindMode = v);
        SliderRow("UI 크기", d => d.uiScale, (d, v) => d.uiScale = v);

        Section("사운드");
        SliderRow("명중음 볼륨", d => d.hitSoundVolume, (d, v) => d.hitSoundVolume = v);
        SliderRow("킬 사운드 볼륨", d => d.killSoundVolume, (d, v) => d.killSoundVolume = v);
        ToggleRow("백그라운드 음소거", d => d.muteInBackground, (d, v) => d.muteInBackground = v);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 줄 만들기

    private void Section(string title)
    {
        var rect = SettingsUi.Rect("Section_" + title, content);
        var le = rect.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = 76f;
        var t = SettingsUi.Text(rect, title, 40f, TextAlignmentOptions.BottomLeft);
        t.color = SettingsUi.HeaderColor;
        t.rectTransform.offsetMin = new Vector2(16f, 8f);
        rowIndex = 0;
    }

    /// <summary>왼쪽 이름 + 오른쪽 조작부(가로 정렬) 한 줄</summary>
    private RectTransform Row(string label, out TextMeshProUGUI labelText)
    {
        var rect = SettingsUi.Rect("Row_" + label, content);
        var le = rect.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = RowHeight;
        SettingsUi.Image(rect, rowIndex++ % 2 == 0 ? SettingsUi.RowColor : new Color(0f, 0f, 0f, 0f), false);

        labelText = SettingsUi.Text(rect, label, LabelSize, TextAlignmentOptions.Left);
        labelText.rectTransform.offsetMin = new Vector2(28f, 0f);

        var controls = SettingsUi.Rect("Controls", rect);
        controls.anchorMin = new Vector2(0.4f, 0f);
        controls.anchorMax = new Vector2(1f, 1f);
        controls.offsetMin = Vector2.zero;
        controls.offsetMax = new Vector2(-20f, 0f);
        var h = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleRight;
        h.spacing = 10f;
        h.childControlWidth = false;
        h.childControlHeight = false;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        return controls;
    }

    private void ToggleRow(string label, Func<GameSettingsData, bool> get, Action<GameSettingsData, bool> set)
    {
        TextMeshProUGUI labelText;
        var controls = Row(label, out labelText);

        TextMeshProUGUI stateText;
        Button btn = null;
        btn = SettingsUi.Button(controls, "켜짐", new Vector2(220f, 72f), SettingsUi.OnColor, () =>
        {
            bool next = !get(GameSettings.Data);
            GameSettings.Modify(d => set(d, next));
        }, out stateText);

        var img = (Image)btn.targetGraphic;
        refreshers.Add(() =>
        {
            bool on = get(GameSettings.Data);
            stateText.text = on ? "켜짐" : "꺼짐";
            img.color = on ? SettingsUi.OnColor : SettingsUi.ButtonColor;
        });
    }

    /// <summary>여러 값 중 하나 고르기 (버튼 나란히)</summary>
    private void ChoiceRow(string label, string[] options, Func<GameSettingsData, int> get, Action<GameSettingsData, int> set,
        Func<GameSettingsData, bool> enabledWhen = null)
    {
        TextMeshProUGUI labelText;
        var controls = Row(label, out labelText);

        var buttons = new Button[options.Length];
        var images = new Image[options.Length];
        float width = options.Length > 4 ? 130f : options.Length > 3 ? 150f : 180f;
        for (int i = 0; i < options.Length; i++)
        {
            int value = i;
            TextMeshProUGUI t;
            buttons[i] = SettingsUi.Button(controls, options[i], new Vector2(width, 72f), SettingsUi.ButtonColor,
                () => GameSettings.Modify(d => set(d, value)), out t, 32f);
            images[i] = (Image)buttons[i].targetGraphic;
        }

        refreshers.Add(() =>
        {
            var d = GameSettings.Data;
            int selected = get(d);
            bool enabled = enabledWhen == null || enabledWhen(d);
            labelText.color = enabled ? Color.white : SettingsUi.DisabledText;
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].interactable = enabled;
                images[i].color = i == selected ? SettingsUi.AccentColor : SettingsUi.ButtonColor;
            }
        });
    }

    /// <summary>0~1 슬라이더 (오른쪽에 % 표시)</summary>
    private void SliderRow(string label, Func<GameSettingsData, float> get, Action<GameSettingsData, float> set,
        Func<GameSettingsData, bool> enabledWhen = null)
    {
        TextMeshProUGUI labelText;
        var controls = Row(label, out labelText);

        var slider = SettingsUi.Slider(controls, 440f, 56f);
        var valueRect = SettingsUi.Rect("Value", controls);
        valueRect.sizeDelta = new Vector2(120f, 72f);
        var valueText = SettingsUi.Text(valueRect, "100%", 32f, TextAlignmentOptions.Right);

        bool refreshing = false;
        slider.onValueChanged.AddListener(v =>
        {
            valueText.text = Mathf.RoundToInt(v * 100f) + "%";
            if (refreshing) return;
            GameSettings.Modify(d => set(d, v));
        });

        refreshers.Add(() =>
        {
            refreshing = true;
            var d = GameSettings.Data;
            float v = get(d);
            slider.value = v;
            bool enabled = enabledWhen == null || enabledWhen(d);
            slider.interactable = enabled;
            labelText.color = enabled ? Color.white : SettingsUi.DisabledText;
            valueText.text = Mathf.RoundToInt(v * 100f) + "%";
            refreshing = false;
        });
    }

    /// <summary>오른쪽에 버튼 하나 (화면 이동 등). enabledWhen 이 false 면 버튼을 막고 disabledLabel 을 보여 준다.</summary>
    private void ActionRow(string label, string buttonLabel, Action onClick, Func<bool> enabledWhen = null, string disabledLabel = null)
    {
        TextMeshProUGUI labelText;
        var controls = Row(label, out labelText);
        TextMeshProUGUI t;
        var btn = SettingsUi.Button(controls, buttonLabel, new Vector2(220f, 72f), SettingsUi.ButtonColor, onClick, out t);

        if (enabledWhen == null) return;
        refreshers.Add(() =>
        {
            bool enabled = enabledWhen();
            btn.interactable = enabled;
            labelText.text = enabled || string.IsNullOrEmpty(disabledLabel) ? label : disabledLabel;
            labelText.color = enabled ? Color.white : SettingsUi.DisabledText;
        });
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 여는 버튼

    /// <summary>
    /// parent 안에 "설정" 글자 버튼을 만든다. (디자인된 버튼이 없을 때 쓰는 기본 버튼)
    /// anchor 기준 위치(anchoredPosition)에 놓인다.
    /// </summary>
    public static Button CreateOpenButton(Transform parent, string label, Vector2 size, Vector2 anchor, Vector2 anchoredPosition)
    {
        TextMeshProUGUI t;
        var btn = SettingsUi.Button(parent, label, size, new Color(0.11f, 0.12f, 0.15f, 0.85f), Open, out t, 32f);
        btn.name = "GameSettingsOpenButton";
        var rect = (RectTransform)btn.transform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = anchoredPosition;
        return btn;
    }

    #endregion
}
