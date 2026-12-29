using System.Collections;
using BackEnd;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// LobbyReturn : 게임 → 로비로 돌아갈 때 쓰는 곳. 오브젝트에 붙이지 않는다.
//   ① 로딩 패널을 띄우고 ② 경기 보상 요청이 끝나길 기다린 뒤 ③ 로비를 열고
//   ④ 점검 확인 (점검 중이면 알림 팝업) ⑤ 내 정보를 다 받으면 로딩 패널을 닫는다.
// ─────────────────────────────────────────────────────────────────────────────
public class LobbyReturn : MonoBehaviour
{
    private const float MinShowSeconds = 1.5f;
    private const float RewardWaitSeconds = 60f;

    private static bool running;
    private GameObject view;

    public static void Go(string sceneName)
    {
        if (running) return;
        running = true;
        var runner = new GameObject("LobbyReturn").AddComponent<LobbyReturn>();
        DontDestroyOnLoad(runner.gameObject);
        runner.StartCoroutine(runner.Run(sceneName));
    }

    private IEnumerator Run(string sceneName)
    {
        ShowView();
        float shownAt = Time.realtimeSinceStartup;
        bool loggedIn = Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate);

        // 경기 보상 요청이 끝날 때까지 (오래 걸리면 로비를 먼저 열고, 요청은 뒤에서 계속된다)
        while (loggedIn && MatchServer.Busy && Time.realtimeSinceStartup - shownAt < RewardWaitSeconds)
            yield return null;

        yield return SceneManager.LoadSceneAsync(sceneName);
        yield return null;   // 로비의 점검 확인 도구가 준비되도록 한 프레임

        if (loggedIn) yield return CheckAndLoad();

        while (Time.realtimeSinceStartup - shownAt < MinShowSeconds) yield return null;
        Close();
    }

    // 점검 중이면 그만둔다 (로비의 알림 팝업이 보인다). 아니면 내 정보를 다 받을 때까지 기다린다.
    private IEnumerator CheckAndLoad()
    {
        ServerStatusGuard guard = ServerStatusGuard.Instance;
        bool ready = false;
        while (!ready)
        {
            if (guard != null)
            {
                bool answered = false, canEnter = true;
                guard.CheckBeforeEnter(ok => { canEnter = ok; answered = true; });
                while (!answered && !guard.IsBlocking) yield return null;
                if (guard.IsBlocking || !canEnter) yield break;
            }

            bool loaded = false;
            ShopServer.Preload(ok => { ready = ok; loaded = true; });
            while (!loaded)
            {
                if (guard != null && guard.IsBlocking) yield break;
                yield return null;
            }
            if (!ready) yield return new WaitForSecondsRealtime(3f);
        }
    }

    private void ShowView()
    {
        var prefab = Resources.Load<GameObject>("ReturnLoading");
        if (prefab != null)
        {
            view = Instantiate(prefab);
        }
        else   // 프리팹이 없으면 어두운 화면만
        {
            Debug.LogWarning("[LobbyReturn] Resources/ReturnLoading 프리팹이 없습니다. (메뉴 Tools > TAA > 로딩창 프리팹 만들기)");
            view = new GameObject("ReturnLoading", typeof(Canvas), typeof(GraphicRaycaster));
            var canvas = view.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var image = new GameObject("Background", typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(view.transform, false);
            image.color = Color.black;
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.sizeDelta = Vector2.zero;
        }
        DontDestroyOnLoad(view);
    }

    private void Close()
    {
        running = false;
        if (view != null) Destroy(view);
        Destroy(gameObject);
    }
}
