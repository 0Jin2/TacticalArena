using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// FloatingJoystickZone : 조이스틱 방식 "유동"
//
//   조이스틱 쪽 화면(오른손 기준 왼쪽 45%)을 누르면 누른 자리로 조이스틱이 옮겨 와서 바로 조작되고,
//   손을 떼면 원래 자리로 돌아간다. 방식이 "고정"이면 터치를 막지 않고 그대로 통과시킨다.
//   GameHud 가 조이스틱 옆에 자동으로 만든다.
// ─────────────────────────────────────────────────────────────────────────────

[RequireComponent(typeof(RectTransform))]
public class FloatingJoystickZone : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    private const float ZoneWidth = 0.45f;   // 조작 영역 가로 비율

    private Joystick joystick;
    private RectTransform joystickRect;
    private RectTransform background;
    private HudLayout layout;
    private Image image;
    private RectTransform rect;
    private bool dragging;

    public static FloatingJoystickZone Create(Joystick joystick, HudLayout layout)
    {
        if (joystick == null) return null;
        var joyRect = joystick.transform as RectTransform;
        if (joyRect == null || joyRect.parent == null) return null;

        var go = new GameObject("JoystickZone", typeof(RectTransform));
        go.layer = joystick.gameObject.layer;
        go.transform.SetParent(joyRect.parent, false);
        go.transform.SetSiblingIndex(0);   // 다른 버튼보다 뒤 (버튼 터치가 우선)

        var zone = go.AddComponent<FloatingJoystickZone>();
        zone.joystick = joystick;
        zone.joystickRect = joyRect;
        zone.layout = layout;
        zone.rect = (RectTransform)go.transform;
        zone.image = go.AddComponent<Image>();
        zone.image.color = new Color(0f, 0f, 0f, 0f);

        var field = typeof(Joystick).GetField("background", BindingFlags.Instance | BindingFlags.NonPublic);
        zone.background = field != null ? field.GetValue(joystick) as RectTransform : null;
        if (zone.background == null) zone.background = joyRect;

        zone.Refresh();
        return zone;
    }

    private void OnEnable()
    {
        GameSettings.Changed += Refresh;
    }

    private void OnDisable()
    {
        GameSettings.Changed -= Refresh;
        if (dragging) Release(null);
    }

    private bool Floating { get { return GameSettings.Data.joystickType == 1; } }

    private void Update()
    {
        // 조이스틱이 숨겨진 동안(캐릭터 선택 등)에는 다른 UI 터치를 막지 않는다.
        bool active = Floating && joystick != null && joystick.gameObject.activeInHierarchy;
        if (image != null && image.raycastTarget != active) image.raycastTarget = active;
    }

    private void Refresh()
    {
        if (rect == null) return;

        bool left = GameSettings.Data.leftHanded;
        rect.anchorMin = new Vector2(left ? 1f - ZoneWidth : 0f, 0f);
        rect.anchorMax = new Vector2(left ? 1f : ZoneWidth, 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!Floating || joystick == null || !joystick.gameObject.activeInHierarchy) return;

        Vector3 world;
        var parent = joystickRect.parent as RectTransform;
        if (parent != null && RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, eventData.position, eventData.pressEventCamera, out world))
            joystickRect.position += world - background.position;   // 조이스틱 가운데를 누른 자리로

        dragging = true;
        joystick.OnPointerDown(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (dragging) joystick.OnDrag(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (dragging) Release(eventData);
    }

    private void Release(PointerEventData eventData)
    {
        dragging = false;
        if (joystick != null && eventData != null) joystick.OnPointerUp(eventData);
        if (layout != null) layout.Apply();   // 원래 자리로
    }
}
