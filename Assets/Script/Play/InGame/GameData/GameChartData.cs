using System.Collections.Generic;
using System.Globalization;
using BackEnd;
using UnityEngine;
using UnityEngine.SceneManagement;

// ─────────────────────────────────────────────────────────────────────────────
// GameChartData : 뒤끝 콘솔 차트(HeroStat / WeaponStat / EmergencyLock)를 읽어 게임에 적용한다.
//   - 씬이 바뀔 때마다 최신 차트를 다시 읽는다. (인스펙터 연결 필요 없음)
//   - 차트를 못 읽으면 기존 값(프리팹 / 스탯 에셋)을 그대로 쓴다.
// ─────────────────────────────────────────────────────────────────────────────
public static class GameChartData
{
    public class Hero { public int hp; public float speed, cooldown, duration; }
    public class Weapon { public int damage, pellet, magazine; public float interval, reload; }

    private static Dictionary<string, Hero> heroes = new Dictionary<string, Hero>();
    private static Dictionary<string, Weapon> weapons = new Dictionary<string, Weapon>();
    private static Dictionary<string, string> heroLocks = new Dictionary<string, string>();   // 영웅 ID → 안내 문구
    private static HashSet<string> mapLocks = new HashSet<string>();                          // 맵 씬 이름

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "LoginPage") Load();   // 로그인 전에는 차트를 읽을 수 없다
    }

    public static void Load()
    {
        if (!Backend.IsInitialized) return;

        Backend.CDN.Content.Table.Get(list =>
        {
            if (!list.IsSuccess()) { Debug.LogWarning("[Chart] 차트 목록 읽기 실패: " + list); return; }

            var targets = list.GetContentTableItemList().FindAll(
                c => c.chartName == "HeroStat" || c.chartName == "WeaponStat" || c.chartName == "EmergencyLock");
            if (targets.Count == 0) return;

            Backend.CDN.Content.Get(targets, (total, remain, file) => { }, bro =>
            {
                if (!bro.IsSuccess()) { Debug.LogWarning("[Chart] 차트 읽기 실패: " + bro); return; }
                foreach (var item in bro.GetContentList()) Apply(item);
            });
        });
    }

    private static void Apply(BackEnd.Content.ContentItem item)
    {
        string name = item.chartName;
        try
        {
            var rows = item.contentJson;
            if (name == "HeroStat")
            {
                var map = new Dictionary<string, Hero>();
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    map[r["characterKey"].ToString()] = new Hero
                    {
                        hp = (int)Num(r["hp"].ToString()), speed = Num(r["speed"].ToString()),
                        cooldown = Num(r["cooldown"].ToString()), duration = Num(r["duration"].ToString())
                    };
                }
                heroes = map;
            }
            else if (name == "WeaponStat")
            {
                var map = new Dictionary<string, Weapon>();
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    map[r["characterKey"].ToString()] = new Weapon
                    {
                        damage = (int)Num(r["damage"].ToString()), pellet = (int)Num(r["pellet"].ToString()),
                        magazine = (int)Num(r["magazine"].ToString()), interval = Num(r["interval"].ToString()),
                        reload = Num(r["reload"].ToString())
                    };
                }
                weapons = map;
            }
            else
            {
                var hero = new Dictionary<string, string>();
                var maps = new HashSet<string>();
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    if (r["locked"].ToString().Trim().ToUpperInvariant() != "Y") continue;
                    if (r["type"].ToString() == "character") hero[r["key"].ToString()] = r["message"].ToString();
                    else if (r["type"].ToString() == "map") maps.Add(r["key"].ToString());
                }
                heroLocks = hero;
                mapLocks = maps;
            }
            Debug.Log("[Chart] " + name + " 적용 (" + rows.Count + "줄)");
        }
        catch (System.Exception e) { Debug.LogError("[Chart] " + name + " 내용 오류: " + e.Message); }
    }

    private static float Num(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    /// <summary>차트 값을 덮어쓴 "복사본" 스탯을 만든다. 원본 에셋은 바꾸지 않는다.</summary>
    public static CharacterStatData BuildStat(string characterId, CharacterStatData source)
    {
        if (source == null || string.IsNullOrEmpty(characterId)) return source;
        bool hasHero = heroes.TryGetValue(characterId, out var h);
        bool hasWeapon = weapons.TryGetValue(characterId, out var w);
        if (!hasHero && !hasWeapon) return source;

        var copy = Object.Instantiate(source);
        if (hasHero)
        {
            if (h.hp > 0) copy.maxHP = h.hp;
            if (h.speed > 0f) copy.moveSpeed = h.speed;
            if (h.cooldown > 0f) copy.skillCooldown = h.cooldown;
        }
        if (hasWeapon)
        {
            if (w.pellet > 0) copy.pelletCount = w.pellet;
            if (w.magazine > 0) copy.magazineSize = w.magazine;
            if (w.interval > 0f) copy.attackCooldown = w.interval;
            if (w.reload > 0f) copy.reloadTime = w.reload;
        }
        return copy;
    }

    public static float SkillDuration(string characterId)
    {
        return !string.IsNullOrEmpty(characterId) && heroes.TryGetValue(characterId, out var h) ? h.duration : 0f;
    }

    /// <summary>기본 총알 1발 피해. 차트가 없으면 0</summary>
    public static int WeaponDamage(string characterId)
    {
        return !string.IsNullOrEmpty(characterId) && weapons.TryGetValue(characterId, out var w) ? w.damage : 0;
    }

    public static bool IsHeroLocked(string characterId)
    {
        return !string.IsNullOrEmpty(characterId) && heroLocks.ContainsKey(characterId);
    }

    public static string HeroLockMessage(string characterId)
    {
        return IsHeroLocked(characterId) ? heroLocks[characterId] : string.Empty;
    }

    /// <summary>잠긴 맵을 뺀 목록. 전부 잠겼으면 원래 목록을 돌려준다.</summary>
    public static List<string> OpenMaps(List<string> scenes)
    {
        if (scenes == null || mapLocks.Count == 0) return scenes;
        var open = scenes.FindAll(s => !mapLocks.Contains(s));
        return open.Count > 0 ? open : scenes;
    }
}
