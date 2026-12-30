using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// PopupBackdropClose : 블러 처리된 팝업 배경을 눌러도 팝업이 닫히게 한다. UIFx 가 팝업에 자동으로 붙인다.
//
//   - 팝업 맨 뒤의 "블러 재질(Custom/UI Background Blur 등)" 이 입혀진 배경 이미지를 찾아 눌림을 받는다.
//   - 창 안쪽·버튼을 누른 것은 닫지 않는다. 눌렀다 뗀 자리가 모두 배경일 때만 닫는다.
//   - 닫을 때는 팝업의 X 버튼(X_BT, X, Close_BT, Close)을 누른 것과 똑같이 처리한다.
//     X 버튼이 없는 팝업(필수 선택창, 결과창 등)은 닫지 않는다.
//   - 배경 자체가 이미 버튼이면(설정 팝업) 그 버튼이 처리하므로 붙이지 않는다.
// ─────────────────────────────────────────────────────────────────────────────
public class PopupBackdropClose : MonoBehaviour, IPointerClickHandler
{
    private static readonly HashSet<string> NeverClose = new HashSet<string>
    {
        "ResultPanel", "NicknamePanel", "ServerNotice_BG", "LeavePenalty_BG"
    };

    private static readonly string[] CloseButtonNames = { "X_BT", "X", "Close_BT", "Close" };

    private RectTransform popup;

    public static void TryAttach(GameObject popupObject)
    {
        if (popupObject == null || NeverClose.Contains(popupObject.name)) return;
        var popupRect = popupObject.transform as RectTransform;
        if (popupRect == null) return;

        var backdrop = FindBlurBackdrop(popupRect);
        if (backdrop == null) return;
        if (backdrop.GetComponent<Button>() != null) return;                 // 이미 버튼이면 그쪽에서 처리
        if (backdrop.GetComponent<PopupBackdropClose>() != null) return;

        var graphic = backdrop.GetComponent<Graphic>();
        if (graphic != null && !graphic.raycastTarget) graphic.raycastTarget = true;   // 눌림을 받아야 한다.

        var handler = backdrop.gameObject.AddComponent<PopupBackdropClose>();
        handler.popup = popupRect;
    }

    /// <summary>팝업 자신 또는 바로 아래 자식 중 화면 전체를 덮는 블러 이미지</summary>
    private static RectTransform FindBlurBackdrop(RectTransform popupRect)
    {
        if (IsBlurBackdrop(popupRect)) return popupRect;
        foreach (Transform child in popupRect)
        {
            var rt = child as RectTransform;
            if (rt != null && IsBlurBackdrop(rt)) return rt;
        }
        return null;
    }

    private static bool IsBlurBackdrop(RectTransform rt)
    {
        if (rt.anchorMin != Vector2.zero || rt.anchorMax != Vector2.one) return false;
        var g = rt.GetComponent<Graphic>();
        if (g == null || g.material == null || g.material.shader == null) return false;
        return g.material.shader.name.IndexOf("Blur", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.dragging) return;
        // 눌렀을 때와 뗐을 때 모두 배경 자신을 눌렀어야 한다. (자식 창/버튼의 눌림이 위로 올라온 경우는 제외)
        if (eventData.pointerPressRaycast.gameObject != gameObject) return;
        if (eventData.pointerCurrentRaycast.gameObject != gameObject) return;
        if (IsInsideWindow(eventData)) return;

        var close = FindCloseButton();
        if (close != null) close.onClick.Invoke();
    }

    /// <summary>누른 자리가 팝업 창(화면 전체가 아닌 자식) 안쪽이면 true</summary>
    private bool IsInsideWindow(PointerEventData eventData)
    {
        if (popup == null) return false;
        foreach (var window in UIPopupFx.ScaleTargets(popup))
        {
            var rt = window as RectTransform;
            if (rt == null || rt == transform || !rt.gameObject.activeInHierarchy) continue;
            if (rt.GetComponent<Button>() != null) continue;   // X 버튼 자리는 창으로 보지 않는다.
            if (RectTransformUtility.RectangleContainsScreenPoint(rt, eventData.position, eventData.pressEventCamera)) return true;
        }
        return false;
    }

    private Button FindCloseButton()
    {
        if (popup == null) return null;
        // 팝업 바로 아래 → 그 아래 순서로 찾는다. (너무 깊이 들어가 다른 버튼을 누르지 않도록 2단계까지)
        var queue = new List<Transform> { popup };
        int depth = 0;
        while (queue.Count > 0 && depth < 3)
        {
            var next = new List<Transform>();
            foreach (var parent in queue)
            {
                foreach (Transform child in parent)
                {
                    if (!child.gameObject.activeInHierarchy) continue;
                    for (int i = 0; i < CloseButtonNames.Length; i++)
                    {
                        if (child.name != CloseButtonNames[i]) continue;
                        var button = child.GetComponent<Button>();
                        if (button != null && button.interactable) return button;
                    }
                    next.Add(child);
                }
            }
            queue = next;
            depth++;
        }
        return null;
    }
}
