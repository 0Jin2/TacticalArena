using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Tools > TAA > 게임 화면 재배치 : 플레이 씬 4개의 점수판·알림·현황판·결과창을 정리하고 저장한다.
//   여러 번 눌러도 같은 결과가 된다. 조작 버튼(HudLayout)은 건드리지 않는다.
public static class PlayHudBuilder
{
    private static readonly string[] Scenes =
    {
        "Assets/Scenes/PlayScene/TDM.unity", "Assets/Scenes/PlayScene/BOMB.unity",
        "Assets/Scenes/PlayScene/CTF.unity", "Assets/Scenes/PlayScene/FALL.unity",
    };

    private static TMP_FontAsset font;

    [MenuItem("Tools/TAA/게임 화면 재배치")]
    public static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string opened = EditorSceneManager.GetActiveScene().path;
        foreach (string path in Scenes)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var hud = Object.FindFirstObjectByType<GameHud>(FindObjectsInactive.Include);
            if (hud == null) { Debug.LogError("[TAA] GameHud 없음: " + path); continue; }
            Build(hud);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[TAA] 게임 화면 재배치 완료: " + path);
        }
        if (!string.IsNullOrEmpty(opened)) EditorSceneManager.OpenScene(opened);
    }

    private static void Build(GameHud hud)
    {
        var canvas = hud.transform;
        var mode = Find(canvas, "GameplayUI/PlayStatus/ModeText");
        font = mode != null ? mode.GetComponent<TMP_Text>().font : null;

        // ── 위 가운데 점수판 : [우리 점수] [남은 시간] [상대 점수] ──
        var status = Find(canvas, "GameplayUI/PlayStatus");
        if (status != null) Rect(status, 0.5f, 1f, 0.5f, 1f, 0, -8, 640, 100);
        if (mode != null)
        {
            Rect(mode, 0.5f, 1f, 0.5f, 1f, 0, -2, 340, 26);
            Style(mode.GetComponent<TMP_Text>(), 20, TextAlignmentOptions.Center);
        }
        Score(Find(canvas, "GameplayUI/PlayStatus/BLUE_ScoreText"), 0f, 16);
        Score(Find(canvas, "GameplayUI/PlayStatus/RED_ScoreText"), 1f, -16);

        var timer = Find(canvas, "GameplayUI/Play_Timer");
        if (timer != null)
        {
            Rect(timer, 0.5f, 1f, 0.5f, 1f, 0, -38, 170, 64);
            var label = timer.Find("Label");
            if (label != null) label.gameObject.SetActive(false);
            var number = timer.Find("SelectionTimerText") as RectTransform;
            if (number != null)
            {
                Stretch(number);
                Style(number.GetComponent<TMP_Text>(), 50, TextAlignmentOptions.Center);
            }
        }

        var so = new SerializedObject(hud);
        so.FindProperty("blueScoreFormat").stringValue = "<color=#5A9AFF>우리 {0}</color>";
        so.FindProperty("redScoreFormat").stringValue = "<color=#FF5A5A>{0} 상대</color>";

        // ── 오른쪽 위 : 설정 · 이모트 · 퀵채팅, 그 아래 킬 알림 ──
        SmallButton(Find(canvas, "Emote/Emote_BT"), -114, 60);
        SmallButton(Find(canvas, "QuickChat/QuickChat_BT"), -220, 0);
        Panel(Find(canvas, "Emote/EmotePanel"));
        Panel(Find(canvas, "QuickChat/QuickChatPanel"));

        var feed = Find(canvas, "GameplayUI/Kill_Feed");
        if (feed != null)
        {
            Rect(feed, 1f, 1f, 1f, 1f, -12, -120, 466, 318);
            feed.localScale = new Vector3(0.85f, 0.85f, 1f);
            var layout = feed.GetComponent<VerticalLayoutGroup>();
            if (layout != null) layout.childAlignment = TextAnchor.UpperRight;
        }

        BuildStatusBoard(canvas);
        BuildResult(canvas, so);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ── 전투 현황판 ──
    private static void BuildStatusBoard(Transform canvas)
    {
        var board = Find(canvas, "Match_STATUS");
        if (board == null) return;

        var back = Box(board, "Board", 0.5f, 0.5f, 0, 0, 960, 640, new Color(0.06f, 0.08f, 0.12f, 0.9f));
        back.SetAsFirstSibling();
        Label(back, "Title", 0.5f, 1f, 0, -18, 900, 44, "전투 현황", 36, Color.white);
        Label(back, "OurTitle", 0.5f, 1f, -230, -78, 400, 34, "우리 팀   (킬 / 데스)", 24, new Color(0.35f, 0.6f, 1f));
        Label(back, "EnemyTitle", 0.5f, 1f, 230, -78, 400, 34, "상대 팀   (킬 / 데스)", 24, new Color(1f, 0.35f, 0.35f));
        Label(back, "Hint", 0.5f, 0f, 0, 12, 900, 28, "화면을 누르면 닫혀요", 20, new Color(1f, 1f, 1f, 0.6f));

        Column(Find(canvas, "Match_STATUS/BLUE_STATUS"), -230);   // 우리 팀 = 왼쪽 (점수판과 같은 방향)
        Column(Find(canvas, "Match_STATUS/RED_STATUS"), 230);
    }

    private static void Column(RectTransform column, float x)
    {
        if (column == null) return;
        column.anchorMin = column.anchorMax = new Vector2(0.5f, 0.5f);
        column.pivot = new Vector2(0.5f, 1f);
        column.anchoredPosition = new Vector2(x, 190);
    }

    // ── 결과 화면 : 아래에 골드 / 경험치 / 랭크 점수 ──
    private static void BuildResult(Transform canvas, SerializedObject hud)
    {
        var panel = Find(canvas, "ResultPanel");
        if (panel == null) return;

        var old = panel.Find("MyRewardText");
        if (old != null) old.gameObject.SetActive(false);

        var row = panel.Find("RewardRow") as RectTransform;
        if (row != null) Object.DestroyImmediate(row.gameObject);
        row = New("RewardRow", panel);
        Rect(row, 0.5f, 0f, 0.5f, 0f, 0, 24, 1100, 170);

        var gold = Card(row, "Gold", -350, "골드", new Color(1f, 0.82f, 0.25f));
        var exp = Card(row, "Exp", 0, "경험치", new Color(0.45f, 1f, 0.55f));
        var rank = Card(row, "Rank", 350, "랭크 점수", new Color(0.55f, 0.75f, 1f));
        var status = Label(row, "Status", 0.5f, 0f, 0, 0, 1000, 28, "", 20, new Color(1f, 1f, 1f, 0.75f));

        var view = panel.GetComponent<ResultRewardUI>();
        if (view == null) view = panel.gameObject.AddComponent<ResultRewardUI>();
        var so = new SerializedObject(view);
        so.FindProperty("goldText").objectReferenceValue = gold;
        so.FindProperty("expText").objectReferenceValue = exp;
        so.FindProperty("rankText").objectReferenceValue = rank;
        so.FindProperty("statusText").objectReferenceValue = status;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static TMP_Text Card(RectTransform row, string name, float x, string title, Color color)
    {
        var card = Box(row, name, 0.5f, 0f, x, 34, 320, 136, new Color(0.06f, 0.08f, 0.12f, 0.95f));
        Label(card, "Title", 0.5f, 1f, 0, -8, 300, 30, title, 24, Color.white);
        var value = Label(card, "Value", 0.5f, 0f, 0, 6, 300, 92, "-", 48, color);
        value.lineSpacing = -15;
        return value;
    }

    // ── 도구 ──
    private static void Score(RectTransform text, float side, float x)
    {
        if (text == null) return;
        Rect(text, side, 0.5f, side, 0.5f, x, -8, 210, 56);
        Style(text.GetComponent<TMP_Text>(), 38, side < 0.5f ? TextAlignmentOptions.Left : TextAlignmentOptions.Right);
    }

    private static void SmallButton(RectTransform button, float x, float iconSize)
    {
        if (button == null) return;
        Rect(button, 1f, 1f, 1f, 1f, x, -14, 96, 96);
        var icon = button.Find("Icon") as RectTransform;
        if (icon != null && iconSize > 0) icon.sizeDelta = new Vector2(iconSize, iconSize);
    }

    private static void Panel(RectTransform panel)
    {
        if (panel != null) Rect(panel, 1f, 1f, 1f, 1f, -12, -120, panel.sizeDelta.x, panel.sizeDelta.y);
    }

    private static RectTransform Find(Transform root, string path) { return root.Find(path) as RectTransform; }

    private static RectTransform New(string name, Transform parent)
    {
        var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rt.gameObject.layer = parent.gameObject.layer;
        rt.SetParent(parent, false);
        return rt;
    }

    private static RectTransform Box(Transform parent, string name, float ax, float ay, float x, float y, float w, float h, Color color)
    {
        var old = parent.Find(name);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var rt = New(name, parent);
        Rect(rt, ax, ay, ax, ay, x, y, w, h);
        var image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return rt;
    }

    private static TMP_Text Label(Transform parent, string name, float ax, float ay, float x, float y, float w, float h, string value, float size, Color color)
    {
        var rt = New(name, parent);
        Rect(rt, ax, ay, ax, ay, x, y, w, h);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = value;
        text.color = color;
        text.raycastTarget = false;
        Style(text, size, TextAlignmentOptions.Center);
        return text;
    }

    private static void Style(TMP_Text text, float size, TextAlignmentOptions align)
    {
        if (text == null) return;
        text.enableAutoSizing = false;
        text.fontSize = size;
        text.alignment = align;
    }

    // 기준점(anchor)과 중심점(pivot)을 같은 값으로 두고 위치·크기를 정한다
    private static void Rect(RectTransform rt, float minX, float minY, float maxX, float maxY, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(minX, minY);
        rt.anchorMax = new Vector2(maxX, maxY);
        rt.pivot = new Vector2(maxX, maxY);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
