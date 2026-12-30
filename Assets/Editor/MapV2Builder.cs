using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 메뉴 Tools > TAA > 맵 v2 만들기 : 기획서 v2 의 6개 맵을 씬에 다시 배치한다. (여러 번 실행해도 같은 결과)
public static class MapV2Builder
{
    private const float Cell = 0.625f;
    private const string SceneFolder = "Assets/Scenes/PlayScene/Maps/";

    private static Sprite hazardSprite, solidSprite, coverSprite, oneWaySprite, killSprite;
    private static float charHeight;
    private static int slot;

    private struct R
    {
        public string kind; public float x, y, w, h;
    }

    [MenuItem("Tools/TAA/맵 v2 만들기")]
    public static void BuildAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        hazardSprite = Load("26812314f17547af8c8157c8f6d069f2");
        solidSprite = Load("90a8cc55969c466ca8fe56be71da4606");
        coverSprite = Load("2202de2fe3d4491dafdbda538b5f48a8");
        oneWaySprite = Load("441c9cfab3a349768feb25c83cefb2fa");
        killSprite = Load("5f55544755dfffc44b89ba8eac67d3bf");
        charHeight = MeasureCharacter();
        foreach (var map in MapV2Data.Maps) Build(map);
        AssetDatabase.SaveAssets();
        Debug.Log("[MapV2] 6개 맵 완료");
    }

    private static Sprite Load(string guid)
    {
        var path = AssetDatabase.GUIDToAssetPath(guid);
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s == null) Debug.LogWarning("[MapV2] 그림을 못 찾음: " + guid);
        return s;
    }

    // 엄폐 높이(0.5 / 1 / 2 "캐릭터 키")를 실제 캐릭터 크기에 맞추기 위해 키를 잰다.
    private static float MeasureCharacter()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Character/ParkJinHyuk/CharacterPrefab/ParkJinHyuk.prefab");
        var go = (GameObject)Object.Instantiate(prefab);
        var body = go.GetComponent<CapsuleCollider2D>();
        float colliderHeight = body.size.y * Mathf.Abs(go.transform.lossyScale.y);
        float feet = go.transform.position.y, top = feet;
        var root = go.transform.Find("UnitRoot");
        foreach (var r in (root != null ? root : go.transform).GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (r.sprite == null || !r.enabled || r.name.Contains("Shadow") || r.name.Contains("Weapon")) continue;
            top = Mathf.Max(top, r.bounds.max.y);
        }
        Object.DestroyImmediate(go);
        float height = Mathf.Clamp(top - feet, colliderHeight, Cell);
        Debug.Log("[MapV2] 캐릭터 키: 충돌 상자 " + colliderHeight.ToString("F3") + " / 그림 " + (top - feet).ToString("F3") + " / 적용 " + height.ToString("F3"));
        return height;
    }

    private static void Build(string map)
    {
        var scene = EditorSceneManager.OpenScene(SceneFolder + map + ".unity");
        var list = Parse(MapV2Data.Get(map));
        var size = list.First(r => r.kind == "size");
        float W = size.w, H = size.h;
        var origin = new Vector2(-W * Cell * 0.5f, -H * Cell * 0.5f);
        slot = 1;

        foreach (var old in scene.GetRootGameObjects())
            if (old.name.StartsWith("Map_") || old.name.StartsWith("KillZone")) Object.DestroyImmediate(old);

        var root = new GameObject("Map_" + map);
        var solid = Child(root, "Solid"); var oneWay = Child(root, "OneWay"); var cover = Child(root, "Cover");
        var objects = Child(root, "Objects"); var kill = Child(root, "KillZones");
        objects.AddComponent<MapObjectGroup>();
        int ground = LayerMask.NameToLayer(GameLayers.GroundName);

        foreach (var r in list)
        {
            var s = new Vector2(r.w, r.h) * Cell;
            var c = origin + new Vector2(r.x + r.w * 0.5f, r.y + r.h * 0.5f) * Cell;
            float floor = origin.y + r.y * Cell;
            switch (r.kind)
            {
                case "solid":
                    Box(solid, "Solid", c, s, solidSprite, Color.white, -50, ground, false);
                    break;
                case "oneway":
                    var p = Box(oneWay, "OneWay", c, s, oneWaySprite, Color.white, -48, ground, false);
                    p.AddComponent<PlatformEffector2D>().surfaceArc = 180f;
                    p.GetComponent<BoxCollider2D>().usedByEffector = true;
                    break;
                case "low":
                case "key":
                case "high":
                    float ch = charHeight * (r.kind == "low" ? 0.5f : r.kind == "key" ? 1f : 2f);
                    var tint = r.kind == "low" ? new Color(1f, 0.95f, 0.75f) : r.kind == "key" ? Color.white : new Color(1f, 0.82f, 0.65f);
                    Box(cover, "Cover_" + r.kind, new Vector2(c.x, floor + ch * 0.5f), new Vector2(s.x, ch), coverSprite, tint, -49, ground, false);
                    break;
                case "wall":
                    Wall(objects, map, c, s, ground);
                    break;
                case "haz":
                    Hazard(objects, map, r, c, s, floor);
                    break;
                case "dead":
                    // 구덩이 위쪽 반 칸은 비워 두고 즉사 구역을 둔다.
                    Kill(kill, new Vector2(c.x, floor + (s.y - Cell * 0.5f) * 0.5f), new Vector2(s.x, s.y - Cell * 0.5f));
                    break;
            }
        }
        // 맵 밖으로 떨어지는 경우를 위한 바닥 아래 안전망
        Kill(kill, new Vector2(0f, origin.y - 3f), new Vector2(W * Cell + 10f, 2f));

        PlaceBounds(scene.GetRootGameObjects(), W, H);
        PlaceSpawns(scene.GetRootGameObjects(), list, origin, W);
        PlaceSites(scene.GetRootGameObjects(), list, origin);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[MapV2] " + map + " " + W + "x" + H + "칸, 오브젝트 " + (slot - 1) + "개");
    }

    private static List<R> Parse(string data)
    {
        var list = new List<R>();
        foreach (var row in data.Split(';'))
        {
            var p = row.Split(',');
            var f = p.Skip(1).Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            list.Add(new R { kind = p[0], x = f[0], y = f[1], w = f[2], h = f[3] });
        }
        return list;
    }

    private static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        return go;
    }

    private static GameObject Box(GameObject parent, string name, Vector2 center, Vector2 size, Sprite sprite, Color color, int order, int layer, bool trigger)
    {
        var go = Child(parent, name);
        go.transform.position = center;
        go.layer = layer;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = order;
        sr.drawMode = SpriteDrawMode.Tiled;
        sr.size = size;
        var col = go.AddComponent<BoxCollider2D>();
        col.size = size;
        col.offset = Vector2.zero;
        col.isTrigger = trigger;
        return go;
    }

    private static MapObject Add(GameObject go, MapObjectType type, Vector2 size)
    {
        var o = go.AddComponent<MapObject>();
        o.type = type;
        o.size = size;
        o.slot = (byte)slot++;
        return o;
    }

    private static void Wall(GameObject parent, string map, Vector2 c, Vector2 s, int ground)
    {
        // 벽 몸통은 Default 레이어(총알이 피해를 줄 수 있게), 윗면만 Ground(올라설 수 있게)
        var go = Box(parent, "BreakableWall", c, s, coverSprite, new Color(0.85f, 0.45f, 0.6f), -47, 0, false);
        var top = Child(go, "Top");
        top.layer = ground;
        top.transform.localPosition = new Vector3(0f, s.y * 0.5f - 0.02f, 0f);
        top.AddComponent<BoxCollider2D>().size = new Vector2(s.x, 0.04f);
        var o = Add(go, MapObjectType.Wall, s);
        o.maxHp = map == "TDM_B_Rooftops" ? 250 : map == "CTF_B_NeonMarket" ? 300 : map.StartsWith("BOMB") ? 500 : 400;
        o.respawnSeconds = map.StartsWith("BOMB") ? 0f : 60f;       // 폭탄 모드는 라운드 시작 때 복구
    }

    // 구상도의 위험물은 크기로 종류를 구분한다. (문서의 오브젝트 표와 같은 규격)
    private static void Hazard(GameObject parent, string map, R r, Vector2 c, Vector2 s, float floor)
    {
        bool Is(float w, float h) { return Mathf.Abs(r.w - w) < 0.2f && Mathf.Abs(r.h - h) < 0.2f; }
        var orange = new Color(1f, 0.55f, 0.2f);
        var purple = new Color(0.65f, 0.5f, 1f);
        var trigger = 0;
        float charScale = charHeight / Cell;
        MapObject o;

        if (Is(1.2f, 1.2f))                       // 드럼통 · 변압기 · 연료통
        {
            var bs = s * charScale;
            o = Add(Box(parent, "Explosive", new Vector2(c.x, floor + bs.y * 0.5f), bs, hazardSprite, orange, -46, trigger, true), MapObjectType.Barrel, bs);
            bool transformer = map == "TDM_B_Rooftops";
            o.maxHp = transformer ? 3 : 1;
            o.damage = transformer ? 70 : 60;
            o.radius = 3f * Cell;
            o.respawnSeconds = 30f;
        }
        else if (Is(1.2f, 0.5f) || Is(1f, 0.5f))  // 지뢰
        {
            o = Add(Box(parent, "Mine", c, s, hazardSprite, new Color(1f, 0.3f, 0.3f), -46, trigger, true), MapObjectType.Mine, s);
            o.damage = 60; o.radius = 2f * Cell;
        }
        else if (Is(1.5f, 1.5f))                  // 벌집
        {
            o = Add(Box(parent, "BeeHive", c, s, hazardSprite, new Color(1f, 0.85f, 0.2f), -46, trigger, true), MapObjectType.Hive, s);
            o.damage = 10; o.radius = 3f * Cell; o.respawnSeconds = 30f;
        }
        else if (Is(2f, 1.5f))                    // 네온 간판
        {
            o = Add(Box(parent, "NeonSign", c, s, hazardSprite, new Color(0.3f, 0.95f, 1f), -46, trigger, true), MapObjectType.FallingSign, s);
            o.damage = 40; o.radius = 3f * Cell; o.respawnSeconds = 30f;
        }
        else if (Is(4f, 0.6f) && map == "CTF_A_Temple")   // 가시 구덩이
        {
            o = Add(Box(parent, "Spikes", c, s, hazardSprite, new Color(0.9f, 0.9f, 0.9f), -46, trigger, true), MapObjectType.Spike, s);
            o.damage = 50;
        }
        else                                       // 증기 · 스파크 · 감전 케이블 · 전기 바닥 · 독 덩굴
        {
            var color = r.h > 0.7f && map == "CTF_A_Temple" ? new Color(0.45f, 0.9f, 0.3f) : purple;
            o = Add(Box(parent, "Periodic", c, s, hazardSprite, color, -46, trigger, true), MapObjectType.Periodic, s);
            if (map == "TDM_A_Foundry") { o.damage = 20; o.onSeconds = 3f; o.offSeconds = 3f; }
            else if (map == "CTF_A_Temple") { o.damage = 15; o.offSeconds = 0f; }
            else if (Is(5f, 0.4f)) { o.damage = 25; o.onSeconds = 3f; o.offSeconds = 3f; }
            else { o.damage = 25; o.onSeconds = 2f; o.offSeconds = 3f; }
        }

        // 총으로 쏘는 대상이 아닌 함정(지뢰·가시·증기·전기)은 충돌 상자를 없애서 총알이 통과하게 한다.
        if (o.type == MapObjectType.Mine || o.type == MapObjectType.Spike || o.type == MapObjectType.Periodic)
            Object.DestroyImmediate(o.GetComponent<BoxCollider2D>());
    }

    private static void Kill(GameObject parent, Vector2 center, Vector2 size)
    {
        var go = Child(parent, "KillZone");
        go.transform.position = center;
        go.layer = LayerMask.NameToLayer("Ignore Raycast");
        go.transform.localScale = new Vector3(size.x, size.y, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = killSprite;
        sr.color = new Color(0.82f, 0.17f, 0.22f);
        sr.sortingOrder = -100;
        var col = go.AddComponent<BoxCollider2D>();
        col.size = Vector2.one;
        col.isTrigger = true;
        go.AddComponent<NetKillZone>();
    }

    private static Transform Find(GameObject[] roots, string name)
    {
        var go = roots.FirstOrDefault(g => g != null && g.name == name);
        return go != null ? go.transform : null;
    }

    private static void PlaceBounds(GameObject[] roots, float w, float h)
    {
        var t = Find(roots, "CameraBounds");
        if (t == null) { Debug.LogWarning("[MapV2] CameraBounds 없음"); return; }
        t.position = Vector3.zero;
        t.GetComponent<BoxCollider2D>().size = new Vector2(w, h) * Cell;
    }

    // 팀마다 스폰 칸(초록)에 고르게 놓는다. 왼쪽 = Red, 오른쪽 = Blue
    private static void PlaceSpawns(GameObject[] roots, List<R> list, Vector2 origin, float width)
    {
        var parent = Find(roots, "Team_SawnPonit");
        if (parent == null) { Debug.LogWarning("[MapV2] 스폰 묶음 없음"); return; }
        foreach (var team in new[] { "Red", "Blue" })
        {
            var rects = list.Where(r => r.kind == "spawn" && (r.x < width * 0.5f) == (team == "Red")).OrderBy(r => r.y).ToList();
            var points = parent.Cast<Transform>().Where(t => t.name.StartsWith(team)).OrderBy(t => t.name).ToList();
            if (rects.Count == 0) continue;
            for (int i = 0; i < points.Count; i++)
            {
                var r = rects[i % rects.Count];
                int inRect = (points.Count + rects.Count - 1 - i % rects.Count) / rects.Count;
                float k = (i / rects.Count + 0.5f) / inRect;
                points[i].position = new Vector3(origin.x + (r.x + r.w * k) * Cell, origin.y + r.y * Cell + 0.05f, 0f);
            }
        }
    }

    private static void PlaceSites(GameObject[] roots, List<R> list, Vector2 origin)
    {
        var sites = list.Where(r => r.kind == "site").ToList();
        if (sites.Count < 2) return;

        var bombs = Find(roots, "BombSites");
        if (bombs != null)
        {
            // 문서: A = 데크(높은 곳), B = 지상
            var ordered = sites.OrderByDescending(r => r.y).ToList();
            var names = new[] { "BombSite_A", "BombSite_B" };
            for (int i = 0; i < 2; i++)
            {
                var t = bombs.Find(names[i]);
                var r = ordered[i];
                var s = new Vector2(r.w, r.h) * Cell;
                t.position = origin + new Vector2(r.x + r.w * 0.5f, r.y + r.h * 0.5f) * Cell;
                t.GetComponent<BoxCollider2D>().size = s;
                var zone = t.Find("Zone"); if (zone != null) zone.localScale = new Vector3(s.x, s.y, 1f);
                var bomb = t.Find("Bomb"); if (bomb != null) bomb.localPosition = new Vector3(0f, -s.y * 0.5f + 0.2f, 0f);
            }
        }

        var flags = Find(roots, "FlagZones");
        if (flags != null)
        {
            var ordered = sites.OrderBy(r => r.x).ToList();
            var names = new[] { "RED_Base", "BLUE_Base" };
            for (int i = 0; i < 2; i++)
            {
                var r = ordered[i];
                flags.Find(names[i]).position = new Vector3(origin.x + (r.x + r.w * 0.5f) * Cell, origin.y + r.y * Cell + 1f, 0f);
            }
        }
    }
}
