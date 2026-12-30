using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// UIPopupFx : 팝업이 켜질 때 톡 튀어나오는 연출. UIFx 가 자동으로 붙인다.
//   화면 전체를 덮는 배경은 그대로 두고 가운데 창만 키운다.
// ─────────────────────────────────────────────────────────────────────────────
public class UIPopupFx : MonoBehaviour
{
    private const float Seconds = 0.22f;
    private CanvasGroup group;
    private float baseAlpha = 1f;
    private float shownAt;
    private List<Transform> targets;
    private List<Vector3> scales;

    public static List<Transform> ScaleTargets(RectTransform root)
    {
        var list = new List<Transform>();
        if (!Stretched(root)) { list.Add(root); return list; }
        foreach (Transform child in root)
        {
            var rt = child as RectTransform;
            if (rt != null && !Stretched(rt)) list.Add(rt);
        }
        return list;
    }

    private static bool Stretched(RectTransform rt) { return rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one; }

    private void OnEnable()
    {
        group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        baseAlpha = group.alpha;
        shownAt = Time.unscaledTime;
        targets = ScaleTargets((RectTransform)transform);
        scales = targets.ConvertAll(t => t.localScale);
        StartCoroutine(Open());
    }

    private IEnumerator Open()
    {
        float time = 0f;
        while (time < Seconds)
        {
            group.alpha = baseAlpha * Mathf.Clamp01(time / (Seconds * 0.6f));
            float s = Mathf.LerpUnclamped(0.86f, 1f, UIFx.EaseOutBack(time / Seconds));
            for (int i = 0; i < targets.Count; i++) if (targets[i] != null) targets[i].localScale = scales[i] * s;
            yield return null;
            time += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
        }
        Restore();
    }

    private void Restore()
    {
        if (group != null) group.alpha = baseAlpha;
        if (targets == null) return;
        for (int i = 0; i < targets.Count; i++) if (targets[i] != null) targets[i].localScale = scales[i];
    }

    private void OnDisable()
    {
        Restore();
        if (Time.unscaledTime - shownAt > 0.1f) UIFx.Closed(this);
    }
}
