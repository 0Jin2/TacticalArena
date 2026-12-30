using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// HudLayout : 조작 UI(조이스틱·버튼)의 위치/크기를 저장된 설정에 맞게 바꿔 주는 부품
//
//   GameHud 가 Awake 에서 붙이고 조작 버튼들을 등록한다. 씬에 직접 배치할 필요 없음.
//   씬에 놓인 처음 배치를 "기본 배치"로 기억해 두고, 설정이 바뀔 때마다 그 위에 다시 계산한다.
//
//   버튼 배치 편집 : 편집 화면(HudLayoutEditor)에서 정한 버튼별 위치와 크기를 기본 배치 대신 쓴다.
//                    (GameSettings.hudLayout → 뒤끝 Settings 테이블 options 칸에 저장되어 다시 켜도 적용된다)
//   크기(scale)    : 기본 크기의 배율. 1 = 기본 크기. 버튼의 pivot 을 기준으로 커지고 작아진다.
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

    /// <summary>저장된 설정으로 배치(위치·크기)를 다시 계산한다.</summary>
    public void Apply()
    {
        foreach (var e in entries)
        {
            if (e.Rect == null) continue;
            ApplyEntry(e);
        }
    }

    /// <summary>저장된 편집 결과 한 칸 (없으면 null)</summary>
    private static HudSlot FindSlot(string key)
    {
        var list = GameSettings.Data.hudLayout;
        if (list != null)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].key == key) return list[i];
        }
        return null;
    }

    private static void ApplyEntry(Entry e)
    {
        var slot = FindSlot(e.Key);
        Vector2 position = slot != null ? new Vector2(slot.x, slot.y) : e.Position;
        float scale = slot != null && slot.scale > 0f ? slot.scale : 1f;

        e.Rect.anchorMin = e.AnchorMin;
        e.Rect.anchorMax = e.AnchorMax;
        e.Rect.pivot = e.Pivot;
        e.Rect.anchoredPosition = position;
        e.Rect.localScale = e.Scale * scale;
    }

    /// <summary>지금 이 버튼의 크기 배율 (기본 크기 = 1)</summary>
    public static float CurrentScale(Entry e)
    {
        float baseX = Mathf.Abs(e.Scale.x) < 0.0001f ? 1f : e.Scale.x;
        return e.Rect.localScale.x / baseX;
    }

    /// <summary>이 버튼의 크기 배율을 바꾼다. (저장은 SaveCurrentAsCustom)</summary>
    public static void SetScale(Entry e, float scale)
    {
        e.Rect.localScale = e.Scale * scale;
    }

    /// <summary>지금 화면에 놓인 위치·크기를 편집 결과로 저장한다. (기기 + 뒤끝 Settings 테이블)</summary>
    public void SaveCurrentAsCustom()
    {
        var slots = new List<HudSlot>();
        foreach (var e in entries)
        {
            if (e.Rect == null) continue;
            Vector2 p = e.Rect.anchoredPosition;
            slots.Add(new HudSlot { key = e.Key, x = p.x, y = p.y, scale = CurrentScale(e) });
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
