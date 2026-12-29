using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// LobbyToast : 화면 가운데 위에 잠깐 떴다 사라지는 알림.
//   LobbyToast.Show("문구", 글꼴을 빌려 올 TMP 글자);  오브젝트에 직접 붙이지 않는다.
// ─────────────────────────────────────────────────────────────────────────────
public class LobbyToast : MonoBehaviour
{
    private static LobbyToast instance;
    private TextMeshProUGUI label;
    private CanvasGroup group;
    private Coroutine hiding;

    public static void Show(string message, TMP_Text fontSource)
    {
        if (instance == null) instance = Build(fontSource);
        instance.label.text = message;
        instance.group.alpha = 1f;
        if (instance.hiding != null) instance.StopCoroutine(instance.hiding);
        instance.hiding = instance.StartCoroutine(instance.Hide());
    }

    private static LobbyToast Build(TMP_Text fontSource)
    {
        var root = new GameObject("LobbyToast", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(root.transform, false);
        var rect = (RectTransform)box.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.72f);
        rect.sizeDelta = new Vector2(900f, 110f);
        var image = box.GetComponent<Image>();
        image.color = new Color(0.06f, 0.08f, 0.12f, 0.92f);
        image.raycastTarget = false;

        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(box.transform, false);
        var textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        if (fontSource != null && fontSource.font != null) text.font = fontSource.font;
        text.fontSize = 40f;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;

        var toast = root.AddComponent<LobbyToast>();
        toast.label = text;
        toast.group = root.GetComponent<CanvasGroup>();
        toast.group.blocksRaycasts = false;
        return toast;
    }

    private IEnumerator Hide()
    {
        yield return new WaitForSecondsRealtime(2f);
        for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
        {
            group.alpha = 1f - t / 0.3f;
            yield return null;
        }
        group.alpha = 0f;
        hiding = null;
    }
}
