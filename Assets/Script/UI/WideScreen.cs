using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// WideScreen : 16:9 보다 넓은(또는 긴) 화면 처리. 씬에 배치할 필요 없음.
//
//   로그인·로비 : 16:9 그대로 (CameraResolution)
//   게임 씬     : 맵이 보이는 범위와 점수판 등은 16:9 그대로(모두 같은 시야),
//                 조작 버튼(Canvas/Control)만 검은 여백까지 쓸 수 있게 한다.
// ─────────────────────────────────────────────────────────────────────────────
public static class WideScreen
{
    private const float GameAspect = 16f / 9f;

    /// <summary>화면 한가운데의 16:9 영역 (화면 픽셀)</summary>
    public static Rect GameView(float screenWidth, float screenHeight)
    {
        float width = Mathf.Min(screenWidth, screenHeight * GameAspect);
        float height = width / GameAspect;
        return new Rect((screenWidth - width) * 0.5f, (screenHeight - height) * 0.5f, width, height);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Awake 뒤, Start 앞에 불린다. (조이스틱이 Start 에서 캔버스 설정을 읽기 전에 바꿔야 한다)
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            var canvas = root.GetComponent<Canvas>();
            if (canvas == null) continue;

            var control = canvas.transform.Find("Control");
            if (control != null) WidenControls(canvas, control, Screen.width, Screen.height);
        }
    }

    // ── 게임 씬 ─────────────────────────────────────────────────────────────
    /// <summary>
    /// HUD 캔버스를 화면 전체로 넓히고, Control(조작 버튼)을 뺀 나머지는 16:9 틀 안에 넣는다.
    /// 그리는 순서는 그대로다.
    /// </summary>
    public static void WidenControls(Canvas canvas, Transform control, float screenWidth, float screenHeight)
    {
        Rect view = GameView(screenWidth, screenHeight);
        var children = new List<Transform>();
        foreach (Transform child in canvas.transform) children.Add(child);
        int controlIndex = control.GetSiblingIndex();

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = view.width / 1920f;
        }

        var back = NewArea(canvas, "View16x9_Back", view, screenWidth, screenHeight);
        var front = NewArea(canvas, "View16x9_Front", view, screenWidth, screenHeight);
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] == control) continue;
            children[i].SetParent(i < controlIndex ? back : front, false);
        }
        back.SetSiblingIndex(0);
        control.SetSiblingIndex(1);
        front.SetSiblingIndex(2);

        // 설정 창·결과창 같은 것이 떠 있을 때는 여백의 버튼도 숨긴다.
        var hider = canvas.gameObject.AddComponent<WideControlHider>();
        hider.Setup(control, front, back);
    }

    private static Transform NewArea(Canvas canvas, string name, Rect view, float screenWidth, float screenHeight)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = canvas.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = new Vector2(view.xMin / screenWidth, view.yMin / screenHeight);
        rect.anchorMax = new Vector2(view.xMax / screenWidth, view.yMax / screenHeight);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }
}

public class WideControlHider : MonoBehaviour
{
    private static readonly string[] BlockingPanels =
        { "SettingPopup_BG", "ReportPopup_BG", "Match_STATUS", "ResultPanel", "SelectionPanel", "IntroPanel", "LoadingPanel" };

    private readonly List<GameObject> panels = new List<GameObject>();
    private CanvasGroup group;

    public void Setup(Transform control, params Transform[] areas)
    {
        group = control.GetComponent<CanvasGroup>();
        if (group == null) group = control.gameObject.AddComponent<CanvasGroup>();
        foreach (var area in areas)
            foreach (var name in BlockingPanels)
            {
                var panel = area.Find(name);
                if (panel != null) panels.Add(panel.gameObject);
            }
    }

    private void LateUpdate()
    {
        if (group == null) return;
        bool blocked = false;
        foreach (var p in panels)
            if (p != null && p.activeInHierarchy) { blocked = true; break; }

        group.alpha = blocked ? 0f : 1f;
        group.blocksRaycasts = !blocked;
    }
}
