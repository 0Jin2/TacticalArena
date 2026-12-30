using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// HudLayoutEditor : 버튼 배치 편집 화면 (설정의 "버튼 배치 - 편집")
//
//   게임 중 : 조작 버튼마다 반투명 틀이 씌워지고, 틀을 끌면 실제 버튼이 따라 움직인다.
//   크기   : 버튼을 누르면 선택되고(진하게 표시), 위쪽 "크기" 슬라이더로 선택한 버튼의 크기를 바꾼다.
//   로비    : 조작 버튼이 없으므로 게임 씬과 같은 기본 배치(PreviewSlots)로 미리보기 버튼을 만들어 편집한다.
//   저장   : 지금 위치·크기를 GameSettings(hudLayout)에 저장 → 기기와 뒤끝 Settings 테이블에 남아 껐다 켜도 그대로
//   초기화 : 씬의 기본 배치로 되돌림 (저장까지 됨)
//   취소   : 편집 전 배치로 되돌리고 닫기
// ─────────────────────────────────────────────────────────────────────────────

public class HudLayoutEditor : MonoBehaviour
{
    private static HudLayoutEditor current;

    private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
    {
        { HudLayout.Joystick, "이동" },
        { HudLayout.Jump, "점프" },
        { HudLayout.Attack, "공격" },
        { HudLayout.Reload, "재장전" },
        { HudLayout.Skill, "스킬" },
        { HudLayout.Bomb, "폭탄" },
    };

    // 로비 미리보기용 기본 배치 (게임 씬 Canvas/Control 과 같은 값: 모서리 기준 위치, 크기)
    private struct PreviewSlot
    {
        public string Key; public Vector2 Anchor; public Vector2 Position; public Vector2 Size;
        public PreviewSlot(string key, Vector2 anchor, Vector2 position, Vector2 size) { Key = key; Anchor = anchor; Position = position; Size = size; }
    }

    private static readonly PreviewSlot[] PreviewSlots =
    {
        new PreviewSlot(HudLayout.Joystick, new Vector2(0f, 0f), new Vector2(290f, 250f), new Vector2(300f, 300f)),
        new PreviewSlot(HudLayout.Jump, new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(200f, 200f)),
        new PreviewSlot(HudLayout.Attack, new Vector2(1f, 0f), new Vector2(-265f, 168f), new Vector2(200f, 200f)),
        new PreviewSlot(HudLayout.Reload, new Vector2(1f, 0f), new Vector2(-482f, 88f), new Vector2(200f, 200f)),
        new PreviewSlot(HudLayout.Skill, new Vector2(1f, 0f), new Vector2(-50f, 362f), new Vector2(200f, 200f)),
        new PreviewSlot(HudLayout.Bomb, new Vector2(1f, 0f), new Vector2(-705f, 60f), new Vector2(200f, 200f)),
    };

    private class Proxy
    {
        public HudLayout.Entry Entry;
        public RectTransform Frame;
        public bool WasActive;
        public Image FrameImage;
    }

    private static readonly Color FrameColor = new Color(1f, 0.8f, 0.3f, 0.25f);
    private static readonly Color FrameSelectedColor = new Color(1f, 0.8f, 0.3f, 0.6f);

    private GameHud hud;
    private HudLayout layout;
    private RectTransform root;
    private Camera hudCamera;
    private Rect view;   // 게임 화면이 그려지는 16:9 영역 (UI 크기의 기준)
    private readonly List<Proxy> proxies = new List<Proxy>();
    private Proxy selected;
    private Slider sizeSlider;
    private TextMeshProUGUI sizeLabel;

    /// <summary>편집 화면 열기. 게임 중이면 실제 버튼을, 로비면 미리보기 버튼을 편집한다.</summary>
    public static void Open()
    {
        if (current != null) return;
        SettingsUi.EnsureEventSystem();
        var go = new GameObject("HudLayoutEditor", typeof(RectTransform));
        current = go.AddComponent<HudLayoutEditor>();
        var hud = GameHud.Instance;
        current.Build(hud != null && hud.Layout != null ? hud : null);
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 화면 만들기

    private void Build(GameHud targetHud)
    {
        hud = targetHud;

        gameObject.layer = 5;
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 700;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        // 게임 UI 와 같은 크기가 되도록 16:9 영역을 기준으로 배율을 정한다. 버튼은 화면 전체에 놓을 수 있다.
        view = WideScreen.GameView(Screen.width, Screen.height);
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = view.width / 1920f;
        gameObject.AddComponent<GraphicRaycaster>();
        root = (RectTransform)transform;

        // 게임 조작을 막는 어두운 바탕 (로비 미리보기는 더 어둡게)
        var dim = SettingsUi.Rect("Dim", transform);
        SettingsUi.Stretch(dim);
        SettingsUi.Image(dim, new Color(0f, 0f, 0f, hud != null ? 0.45f : 0.85f));

        layout = hud != null ? hud.Layout : BuildPreview();

        var guide = SettingsUi.Rect("Guide", transform);
        guide.anchorMin = new Vector2(0f, 1f);
        guide.anchorMax = new Vector2(1f, 1f);
        guide.pivot = new Vector2(0.5f, 1f);
        guide.sizeDelta = new Vector2(0f, 90f);
        guide.anchoredPosition = new Vector2(0f, -150f);
        SettingsUi.Text(guide, "버튼을 끌어서 위치를, 아래 슬라이더로 크기를 정하세요", 44f, TextAlignmentOptions.Center);

        var bar = SettingsUi.Rect("Buttons", transform);
        bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 1f);
        bar.pivot = new Vector2(0.5f, 1f);
        bar.sizeDelta = new Vector2(900f, 90f);
        bar.anchoredPosition = new Vector2(0f, -40f);
        var h = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleCenter;
        h.spacing = 20f;
        h.childControlWidth = false;
        h.childControlHeight = false;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;

        TextMeshProUGUI label;
        SettingsUi.Button(bar, "초기화", new Vector2(220f, 84f), SettingsUi.ButtonColor, OnReset, out label);
        SettingsUi.Button(bar, "취소", new Vector2(220f, 84f), SettingsUi.ButtonColor, OnCancel, out label);
        SettingsUi.Button(bar, "저장", new Vector2(220f, 84f), SettingsUi.AccentColor, OnSave, out label);

        BuildSizePanel();

        foreach (var e in layout.Entries)
        {
            if (e.Rect == null || (hud != null && !hud.IsControlUsed(e.Key))) continue;

            if (hudCamera == null)
            {
                var hudCanvas = e.Rect.GetComponentInParent<Canvas>();
                if (hudCanvas != null) hudCanvas = hudCanvas.rootCanvas;
                hudCamera = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
            }

            var proxy = new Proxy { Entry = e, WasActive = e.Rect.gameObject.activeSelf };
            if (!proxy.WasActive) e.Rect.gameObject.SetActive(true);   // 숨어 있던 버튼도 편집 중엔 보이게

            proxy.Frame = SettingsUi.Rect("Frame_" + e.Key, transform);
            proxy.Frame.anchorMin = proxy.Frame.anchorMax = new Vector2(0.5f, 0.5f);
            proxy.FrameImage = SettingsUi.Image(proxy.Frame, FrameColor);
            var t = SettingsUi.Text(proxy.Frame, LabelOf(e.Key), 36f, TextAlignmentOptions.Center);
            t.color = SettingsUi.HeaderColor;

            var handle = proxy.Frame.gameObject.AddComponent<DragHandle>();
            var captured = proxy;
            handle.Dragged = data => MoveControl(captured, data);
            handle.Pressed = () => Select(captured);
            proxies.Add(proxy);
        }

        if (proxies.Count > 0) Select(proxies[0]);
        guide.SetAsLastSibling();
        sizePanel.SetAsLastSibling();
        bar.SetAsLastSibling();
        LateUpdate();
    }

    private RectTransform sizePanel;

    /// <summary>위쪽 "크기" 슬라이더 : 선택한 버튼의 크기를 바꾼다.</summary>
    private void BuildSizePanel()
    {
        sizePanel = SettingsUi.Rect("SizePanel", transform);
        sizePanel.anchorMin = sizePanel.anchorMax = new Vector2(0.5f, 1f);
        sizePanel.pivot = new Vector2(0.5f, 1f);
        sizePanel.sizeDelta = new Vector2(1000f, 90f);
        sizePanel.anchoredPosition = new Vector2(0f, -250f);
        SettingsUi.Image(sizePanel, new Color(0f, 0f, 0f, 0.55f), false);

        var h = sizePanel.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleCenter;
        h.spacing = 30f;
        h.padding = new RectOffset(30, 30, 0, 0);
        h.childControlWidth = false;
        h.childControlHeight = false;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;

        var textRect = SettingsUi.Rect("SizeText", sizePanel);
        textRect.sizeDelta = new Vector2(380f, 70f);
        var le = textRect.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = 380f;
        le.preferredHeight = 70f;
        sizeLabel = SettingsUi.Text(textRect, "", 38f, TextAlignmentOptions.MidlineLeft);

        sizeSlider = SettingsUi.Slider(sizePanel, 520f, 60f);
        sizeSlider.minValue = GameSettings.HudScaleMin;
        sizeSlider.maxValue = GameSettings.HudScaleMax;
        sizeSlider.wholeNumbers = false;
        sizeSlider.SetValueWithoutNotify(1f);
        sizeSlider.onValueChanged.AddListener(OnSizeChanged);
    }

    private void Select(Proxy p)
    {
        selected = p;
        foreach (var other in proxies)
            if (other.FrameImage != null) other.FrameImage.color = other == p ? FrameSelectedColor : FrameColor;
        RefreshSizeUi();
    }

    /// <summary>슬라이더·글자를 선택한 버튼의 지금 크기에 맞춘다.</summary>
    private void RefreshSizeUi()
    {
        if (sizeSlider == null) return;
        sizeSlider.interactable = selected != null;
        if (selected == null || selected.Entry.Rect == null)
        {
            sizeLabel.text = "크기";
            return;
        }

        float scale = Mathf.Clamp(HudLayout.CurrentScale(selected.Entry), GameSettings.HudScaleMin, GameSettings.HudScaleMax);
        sizeSlider.SetValueWithoutNotify(scale);
        sizeLabel.text = LabelOf(selected.Entry.Key) + " 크기 " + Mathf.RoundToInt(scale * 100f) + "%";
    }

    private static string LabelOf(string key)
    {
        string text;
        return Labels.TryGetValue(key, out text) ? text : key;
    }

    private void OnSizeChanged(float value)
    {
        if (selected == null || selected.Entry.Rect == null) return;
        HudLayout.SetScale(selected.Entry, value);
        KeepOnScreen(selected.Entry.Rect);   // 커져서 화면 밖으로 나가면 안쪽으로 밀어 넣는다.
        sizeLabel.text = LabelOf(selected.Entry.Key) + " 크기 " + Mathf.RoundToInt(value * 100f) + "%";
    }

    /// <summary>로비: 게임 씬과 같은 모양의 조작 영역과 미리보기 버튼을 만든다.</summary>
    private HudLayout BuildPreview()
    {
        // 게임 씬 Canvas/Control 과 같은 영역 (화면 아래, 가로 전체, 높이 650)
        var control = SettingsUi.Rect("PreviewControl", transform);
        control.anchorMin = new Vector2(0f, 0f);
        control.anchorMax = new Vector2(1f, 0f);
        control.pivot = new Vector2(0.5f, 0f);
        control.sizeDelta = new Vector2(0f, 650f);

        var previewLayout = gameObject.AddComponent<HudLayout>();
        foreach (var slot in PreviewSlots)
        {
            var r = SettingsUi.Rect("Preview_" + slot.Key, control);
            r.anchorMin = r.anchorMax = r.pivot = slot.Anchor;
            r.anchoredPosition = slot.Position;
            r.sizeDelta = slot.Size;
            SettingsUi.Image(r, new Color(1f, 1f, 1f, 0.18f), false);
            previewLayout.Register(slot.Key, r.gameObject);
        }
        previewLayout.Apply();
        return previewLayout;
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 끌기

    private void LateUpdate()
    {
        // 틀이 실제 버튼의 화면 위치를 따라가게 한다.
        var corners = new Vector3[4];
        foreach (var p in proxies)
        {
            if (p.Entry.Rect == null || p.Frame == null) continue;
            p.Entry.Rect.GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(hudCamera, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(hudCamera, corners[2]);

            Vector2 lmin, lmax;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, min, null, out lmin);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, max, null, out lmax);
            p.Frame.anchoredPosition = (lmin + lmax) * 0.5f;
            p.Frame.sizeDelta = new Vector2(Mathf.Abs(lmax.x - lmin.x), Mathf.Abs(lmax.y - lmin.y));
        }
    }

    private void MoveControl(Proxy p, PointerEventData data)
    {
        var rect = p.Entry.Rect;
        var parent = rect.parent as RectTransform;
        if (parent == null) return;

        rect.anchoredPosition += ScreenDeltaToLocal(parent, data.position - data.delta, data.position);
        KeepOnScreen(rect);
    }

    /// <summary>버튼이 화면 밖으로 나가지 않게 되돌린다.</summary>
    private void KeepOnScreen(RectTransform rect)
    {
        var parent = rect.parent as RectTransform;
        if (parent == null) return;

        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(hudCamera, corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(hudCamera, corners[2]);
        Vector2 push = Vector2.zero;
        if (min.x < 0f) push.x = -min.x; else if (max.x > Screen.width) push.x = Screen.width - max.x;
        if (min.y < 0f) push.y = -min.y; else if (max.y > Screen.height) push.y = Screen.height - max.y;
        if (push != Vector2.zero)
            rect.anchoredPosition += ScreenDeltaToLocal(parent, min, min + push);
    }

    private Vector2 ScreenDeltaToLocal(RectTransform parent, Vector2 fromScreen, Vector2 toScreen)
    {
        Vector2 a, b;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, fromScreen, hudCamera, out a);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, toScreen, hudCamera, out b);
        return b - a;
    }

    private class DragHandle : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler
    {
        public Action<PointerEventData> Dragged;
        public Action Pressed;
        public void OnPointerDown(PointerEventData eventData) { if (Pressed != null) Pressed(); }
        public void OnBeginDrag(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData) { if (Dragged != null) Dragged(eventData); }
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 버튼

    private void OnSave()
    {
        layout.SaveCurrentAsCustom();
        GameSettings.PushToServer();
        Close();
    }

    private void OnReset()
    {
        layout.ResetCustom();
        RefreshSizeUi();
    }

    private void OnCancel()
    {
        layout.Apply();
        Close();
    }

    private void Close()
    {
        foreach (var p in proxies)
            if (p.Entry.Rect != null && !p.WasActive) p.Entry.Rect.gameObject.SetActive(false);
        Destroy(gameObject);
    }

    #endregion
}
