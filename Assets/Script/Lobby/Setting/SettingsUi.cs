using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// SettingsUi : 설정 화면을 코드로 그릴 때 쓰는 작은 UI 도구 모음
//   씬/프리팹을 고치지 않고도 로비·게임 씬 어디서든 같은 설정 창을 띄우기 위해 쓴다.
// ─────────────────────────────────────────────────────────────────────────────

public static class SettingsUi
{
    public static readonly Color WindowColor = new Color(0.11f, 0.12f, 0.15f, 0.98f);
    public static readonly Color RowColor = new Color(1f, 1f, 1f, 0.04f);
    public static readonly Color ButtonColor = new Color(0.25f, 0.27f, 0.32f, 1f);
    public static readonly Color OnColor = new Color(0.2f, 0.6f, 0.35f, 1f);
    public static readonly Color AccentColor = new Color(0.95f, 0.65f, 0.15f, 1f);
    public static readonly Color HeaderColor = new Color(1f, 0.8f, 0.3f, 1f);
    public static readonly Color DisabledText = new Color(1f, 1f, 1f, 0.35f);

    private static TMP_FontAsset cachedFont;

    /// <summary>한글이 들어 있는 TMP 폰트를 찾는다. (씬에 있는 글자들이 쓰는 폰트 우선)</summary>
    public static TMP_FontAsset FindKoreanFont()
    {
        if (cachedFont != null) return cachedFont;

        var texts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var t in texts)
        {
            if (t == null || t.font == null) continue;
            if (t.font.HasCharacter('설', true)) { cachedFont = t.font; return cachedFont; }
        }
        foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (f != null && f.HasCharacter('설', true)) { cachedFont = f; return cachedFont; }
        }
        cachedFont = TMP_Settings.defaultFontAsset;
        return cachedFont;
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;   // UI
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static void Stretch(RectTransform rect, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    public static Image Image(RectTransform rect, Color color, bool raycast = true)
    {
        var img = rect.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    public static TextMeshProUGUI Text(Transform parent, string text, float size, TextAlignmentOptions align)
    {
        var rect = Rect("Text", parent);
        Stretch(rect);
        var t = rect.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = FindKoreanFont();
        t.text = text;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        return t;
    }

    public static Button Button(Transform parent, string label, Vector2 size, Color color, Action onClick, out TextMeshProUGUI text, float fontSize = 34f)
    {
        var rect = Rect("Button_" + label, parent);
        rect.sizeDelta = size;
        var img = Image(rect, color);
        var btn = rect.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.5f);
        btn.colors = colors;
        if (onClick != null) btn.onClick.AddListener(() => onClick());

        var le = rect.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = size.x;
        le.preferredHeight = size.y;

        text = Text(rect, label, fontSize, TextAlignmentOptions.Center);
        return btn;
    }

    /// <summary>0~1 가로 슬라이더</summary>
    public static Slider Slider(Transform parent, float width, float height)
    {
        var root = Rect("Slider", parent);
        root.sizeDelta = new Vector2(width, height);
        var le = root.gameObject.AddComponent<LayoutElement>();
        le.preferredWidth = width;
        le.preferredHeight = height;

        var bg = Rect("Background", root);
        Stretch(bg, 0f, 0f, height * 0.35f, height * 0.35f);
        Image(bg, new Color(0f, 0f, 0f, 0.5f));

        var fillArea = Rect("Fill Area", root);
        Stretch(fillArea, 0f, 0f, height * 0.35f, height * 0.35f);
        var fill = Rect("Fill", fillArea);
        fill.sizeDelta = Vector2.zero;
        Image(fill, AccentColor, false);

        var handleArea = Rect("Handle Slide Area", root);
        Stretch(handleArea, height * 0.35f, height * 0.35f, 0f, 0f);
        var handle = Rect("Handle", handleArea);
        handle.sizeDelta = new Vector2(height * 0.7f, 0f);
        var handleImg = Image(handle, Color.white);

        var slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImg;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        return slider;
    }

    /// <summary>클릭을 받으려면 EventSystem 이 필요하다. 씬에 없으면 만든다.</summary>
    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }
}
