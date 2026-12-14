using System;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// ItemIconDatabase : 아이템 아이콘(그림)을 한곳에 모아 둔 설정 파일
//
//   뒤끝 차트에는 그림을 넣을 수 없어서, 차트에는 iconKey(아이콘 이름표)만 적고
//   실제 그림은 이 파일에서 "iconKey → 스프라이트" 로 연결한다.
//   우편함, 보상 칸 등 아이템 그림이 필요한 곳은 모두 이 파일에서 그림을 찾는다.
//
//   사용법
//     - 이 파일은 Assets/Resources/ItemIconDatabase 에셋으로 이미 만들어 두었습니다.
//       (지금 게임에서 쓰고 있는 아이콘으로 미리 채워 둠)
//     - 아이콘을 바꾸려면: 그 에셋을 클릭 → 인스펙터의 Icons 목록에서 key 를 찾아 Icon 칸에 새 스프라이트를 끌어다 놓기
//     - 아이템을 새로 만들면: 차트에 한 줄 추가 + 여기 Icons 목록에 같은 key 로 한 줄 추가
//     - 에셋 이름과 위치(Resources 폴더)를 바꾸지 마세요. 스크립트가 이 이름으로 찾습니다.
// ─────────────────────────────────────────────────────────────────────────────

[CreateAssetMenu(fileName = "ItemIconDatabase", menuName = "TAA/Item Icon Database")]
public class ItemIconDatabase : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public string key;    // 차트의 iconKey (보통 itemId 와 같음)
        public Sprite icon;   // 보여 줄 그림
    }

    [Header("아이콘을 찾지 못했을 때 대신 보여 줄 그림")]
    public Sprite fallbackIcon;

    [Header("우편 종류 아이콘 (우편 목록 왼쪽)")]
    public Sprite adminMailIcon;    // 관리자 우편
    public Sprite couponMailIcon;   // 쿠폰 우편
    public Sprite rankMailIcon;     // 랭킹 보상 우편

    [Header("등급 색 (보상 칸 테두리 색)")]
    public Color standardColor = new Color(0.86f, 0.84f, 0.78f, 1f);  // Standard (기본)
    public Color rareColor = new Color(0.38f, 0.62f, 1f, 1f);         // Rare (파랑)
    public Color epicColor = new Color(0.72f, 0.45f, 1f, 1f);         // Epic (보라)
    public Color legendColor = new Color(1f, 0.74f, 0.25f, 1f);       // Legend (금색)

    [Header("아이템 아이콘 목록 (key = 차트의 iconKey)")]
    public List<Entry> icons = new List<Entry>();

    private static ItemIconDatabase cached;
    private Dictionary<string, Sprite> map;

    /// <summary>Resources/ItemIconDatabase 에셋 (없으면 null)</summary>
    public static ItemIconDatabase Instance
    {
        get
        {
            if (cached == null) cached = Resources.Load<ItemIconDatabase>("ItemIconDatabase");
            return cached;
        }
    }

    /// <summary>key 들을 순서대로 찾아 처음 나온 그림을 돌려준다. 하나도 없으면 fallbackIcon.</summary>
    public static Sprite Find(params string[] keys)
    {
        ItemIconDatabase db = Instance;
        if (db == null) return null;
        if (keys != null)
        {
            foreach (string key in keys)
            {
                Sprite sprite = db.Get(key);
                if (sprite != null) return sprite;
            }
        }
        return db.fallbackIcon;
    }

    /// <summary>등급 이름(Standard / Rare / Epic / Legend)에 맞는 색</summary>
    public static Color GradeColor(string grade)
    {
        ItemIconDatabase db = Instance;
        if (db == null) return Color.white;
        switch ((grade ?? "").Trim().ToLowerInvariant())
        {
            case "rare": return db.rareColor;
            case "epic": return db.epicColor;
            case "legend":
            case "legendary": return db.legendColor;
            default: return db.standardColor;
        }
    }

    /// <summary>key 에 연결된 그림 (대소문자 구분 안 함). 없으면 null.</summary>
    public Sprite Get(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (map == null)
        {
            map = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry entry in icons)
            {
                if (entry == null || string.IsNullOrEmpty(entry.key) || entry.icon == null) continue;
                map[entry.key.Trim()] = entry.icon;
            }
        }
        Sprite sprite;
        return map.TryGetValue(key.Trim(), out sprite) ? sprite : null;
    }

    // 인스펙터에서 값을 바꾸면 다음에 찾을 때 목록을 새로 만든다
    private void OnValidate()
    {
        map = null;
    }
}
