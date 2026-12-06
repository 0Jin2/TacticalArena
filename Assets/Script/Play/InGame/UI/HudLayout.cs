using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// HudLayout : 조작 UI(조이스틱·버튼)의 위치/크기를 설정에 맞게 바꿔 주는 부품
//
//   GameHud 가 Awake 에서 붙이고 조작 버튼들을 등록한다. 씬에 직접 배치할 필요 없음.
//   씬에 놓인 처음 배치를 "기본 배치"로 기억해 두고, 설정이 바뀔 때마다 그 위에 다시 계산한다.
//
//   버튼 배치 편집 : 편집 화면(HudLayoutEditor)에서 옮긴 위치를 기본 배치 대신 쓴다.
//                    저장 값은 "오른손·UI 크기 100%" 기준이라 왼손 모드/크기를 바꿔도 그대로 따라간다.
//   UI 크기       : 화면 모서리 기준으로 버튼 크기와 모서리까지의 거리를 함께 키우거나 줄인다.
//   조이스틱 크기 : 조이스틱만 추가로 키우거나 줄인다.
//   왼손 모드     : 좌우를 뒤집는다. (조이스틱은 오른쪽, 공격·점프 버튼은 왼쪽)
//                   조작 버튼의 부모(Canvas/Control)가 화면 가로 전체에 걸쳐 있어야 정확히 뒤집힌다.
// ─────────────────────────────────────────────────────────────────────────────

public class HudLayout : MonoBehaviour
{
    public const string Joystick = "joystick";
    public const string Jump = "jump";
    public const string Attack = "attack";
    public const string Reload = "reload";
    public const string Skill = "skill";
    public const string Bomb = "bomb";

    public class Entry
    {
        public string Key;
        public RectTransform Rect;
        public Vector2 AnchorMin;
        public Vector2 AnchorMax;
        public Vector2 Pivot;
        public Vector2 Position;   // 씬에 놓인 기본 위치
        public Vector3 Scale;
    }

    private readonly List<Entry> entries = new List<Entry>();

    public IList<Entry> Entries { get { return entries; } }

    /// <summary>조작 UI 하나를 등록한다. 지금 배치가 기본 배치로 기억된다.</summary>
    public void Register(string key, GameObject target)
    {
        if (target == null) return;
        var rect = target.transform as RectTransform;
        if (rect == null) return;
        if (entries.Exists(e => e.Rect == rect)) return;

        entries.Add(new Entry
        {
            Key = key,
            Rect = rect,
            AnchorMin = rect.anchorMin,
            AnchorMax = rect.anchorMax,
            Pivot = rect.pivot,
            Position = rect.anchoredPosition,
            Scale = rect.localScale,
        });
    }

    public Entry Find(string key)
    {
        return entries.Find(e => e.Key == key);
    }

    private void OnEnable()
    {
        GameSettings.Changed += Apply;
    }

    private void OnDisable()
    {
        GameSettings.Changed -= Apply;
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 배치 계산

    /// <summary>지금 설정으로 배치를 다시 계산한다.</summary>
    public void Apply()
    {
        foreach (var e in entries)
        {
            if (e.Rect == null) continue;
            ApplyEntry(e, BasePosition(e));
        }
    }

    /// <summary>편집 결과가 있으면 그 위치, 없으면 기본 위치 (오른손·100% 기준)</summary>
    private static Vector2 BasePosition(Entry e)
    {
        var list = GameSettings.Data.hudLayout;
        if (list != null)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].key == e.Key) return new Vector2(list[i].x, list[i].y);
        }
        return e.Position;
    }

    private static void ApplyEntry(Entry e, Vector2 basePosition)
    {
        bool leftHanded = GameSettings.Data.leftHanded;
        float uiScale = GameSettings.UiScale;
        float sizeScale = uiScale * (e.Key == Joystick ? GameSettings.JoystickSize : 1f);

        Vector2 anchorMin = e.AnchorMin;
        Vector2 anchorMax = e.AnchorMax;
        Vector2 pivot = e.Pivot;
        Vector2 position = basePosition * uiScale;

        if (leftHanded)
        {
            anchorMin.x = 1f - e.AnchorMax.x;
            anchorMax.x = 1f - e.AnchorMin.x;
            pivot.x = 1f - e.Pivot.x;
            position.x = -position.x;
        }

        e.Rect.anchorMin = anchorMin;
        e.Rect.anchorMax = anchorMax;
        e.Rect.pivot = pivot;
        e.Rect.anchoredPosition = position;
        e.Rect.localScale = e.Scale * sizeScale;
    }

    /// <summary>지금 화면에 놓인 위치를 저장용 기준 좌표(오른손·100%)로 바꾼다.</summary>
    public static Vector2 ToBasePosition(Entry e)
    {
        Vector2 p = e.Rect.anchoredPosition / Mathf.Max(0.01f, GameSettings.UiScale);
        if (GameSettings.Data.leftHanded) p.x = -p.x;
        return p;
    }

    /// <summary>지금 화면에 놓인 위치들을 편집 결과로 저장한다.</summary>
    public void SaveCurrentAsCustom()
    {
        var slots = new List<HudSlot>();
        foreach (var e in entries)
        {
            if (e.Rect == null) continue;
            Vector2 p = ToBasePosition(e);
            slots.Add(new HudSlot { key = e.Key, x = p.x, y = p.y });
        }
        GameSettings.Modify(d => d.hudLayout = slots);
    }

    /// <summary>편집 결과를 지우고 씬의 기본 배치로 되돌린다.</summary>
    public void ResetCustom()
    {
        GameSettings.Modify(d => d.hudLayout = new List<HudSlot>());
    }

    #endregion
}
