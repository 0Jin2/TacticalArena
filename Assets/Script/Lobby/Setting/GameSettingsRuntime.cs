using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// GameSettingsRuntime : 씬이 바뀌어도 계속 살아 있는 설정 도우미 (GameSettings 가 자동 생성)
//
//   1) 백그라운드 음소거 : 앱이 포커스를 잃으면 전체 소리를 끄고, 돌아오면 되살린다.
//   2) 핑·FPS 표시       : 화면 왼쪽 위에 작은 글자로 표시.
//                          핑은 게임 중 연결 확인(NetConnectionManager 의 Ping 에코) 왕복 시간을 쓴다.
//   3) 설정 서버 저장     : 값을 바꾸고 1초가 지나면 뒤끝에 저장 (GameSettings.Tick)
//                          앱이 내려가거나 꺼질 때, 씬을 옮길 때는 바로 저장
//   4) 오디오 믹서       : 씬이 열릴 때마다 볼륨을 다시 적용하고, 믹서에 연결 안 된 AudioSource 를 연결
//   5) 뒤끝 응답 처리     : 뒤끝 응답(다른 스레드에서 올 수 있음)을 메인 스레드에서 처리하도록 넘겨 준다.
// ─────────────────────────────────────────────────────────────────────────────

public class GameSettingsRuntime : MonoBehaviour
{
    private static GameSettingsRuntime instance;

    private const float FpsSampleSeconds = 0.5f;

    private bool focused = true;
    private float savedListenerVolume = 1f;
    private bool mutedByFocus;

    private Canvas overlayCanvas;
    private TextMeshProUGUI overlayText;
    private int frameCount;
    private float frameTime;
    private float fps;

    // 다른 스레드에서 넘어온 일 (뒤끝 응답 등)
    private static readonly Queue<Action> mainThreadQueue = new Queue<Action>();
    private static readonly object queueLock = new object();

    /// <summary>뒤끝 응답처럼 다른 스레드에서 올 수 있는 일을 메인 스레드(다음 프레임)에서 실행</summary>
    public static void RunOnMainThread(Action action)
    {
        if (action == null) return;
        lock (queueLock) mainThreadQueue.Enqueue(action);
    }

    public static void Ensure()
    {
        if (instance != null) return;
        var go = new GameObject("GameSettingsRuntime");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GameSettingsRuntime>();
    }

    private void Awake()
    {
        GameSettings.Changed += HandleSettingsChanged;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        SceneManager.activeSceneChanged += HandleActiveSceneChanged;
    }

    private void Start()
    {
        // 첫 씬은 이 오브젝트가 생기기 전에 열렸으므로 여기서 한 번 처리
        RefreshAudio();
    }

    private void OnDestroy()
    {
        GameSettings.Changed -= HandleSettingsChanged;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
        if (instance == this) instance = null;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshAudio();
    }

    private void HandleActiveSceneChanged(Scene from, Scene to)
    {
        GameSettings.FlushToServer();   // 씬을 옮기기 직전 변경은 기다리지 않고 저장
    }

    private static void RefreshAudio()
    {
        GameAudio.RouteUnassignedSources();
        GameAudio.ApplyVolumes(GameSettings.Data);
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) GameSettings.FlushToServer();
    }

    private void OnApplicationQuit()
    {
        GameSettings.FlushToServer();
    }

    private void HandleSettingsChanged()
    {
        ApplyFocusMute();
        if (overlayCanvas != null) overlayCanvas.gameObject.SetActive(OverlayWanted);
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 백그라운드 음소거

    private void OnApplicationFocus(bool hasFocus)
    {
        focused = hasFocus;
        ApplyFocusMute();
    }

    private void ApplyFocusMute()
    {
        bool shouldMute = !focused && GameSettings.Data.muteInBackground;
        if (shouldMute == mutedByFocus) return;

        if (shouldMute)
        {
            savedListenerVolume = AudioListener.volume;
            AudioListener.volume = 0f;
        }
        else
        {
            AudioListener.volume = savedListenerVolume;
        }
        mutedByFocus = shouldMute;
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 핑·FPS 표시

    private static bool OverlayWanted
    {
        get { return GameSettings.Data.showPingFps; }
    }

    private void Update()
    {
        RunQueuedActions();
        GameSettings.Tick();
        UpdateOverlay();
    }

    private static void RunQueuedActions()
    {
        while (true)
        {
            Action action;
            lock (queueLock)
            {
                if (mainThreadQueue.Count == 0) return;
                action = mainThreadQueue.Dequeue();
            }
            try { action(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    private void UpdateOverlay()
    {
        frameCount++;
        frameTime += Time.unscaledDeltaTime;
        if (frameTime < FpsSampleSeconds) return;

        fps = frameCount / frameTime;
        frameCount = 0;
        frameTime = 0f;

        if (!OverlayWanted)
        {
            if (overlayCanvas != null && overlayCanvas.gameObject.activeSelf) overlayCanvas.gameObject.SetActive(false);
            return;
        }

        EnsureOverlay();
        overlayCanvas.gameObject.SetActive(true);
        overlayText.text = BuildOverlayText();
    }

    private string BuildOverlayText()
    {
        string text = "FPS " + Mathf.RoundToInt(fps);

        // 핑은 게임 중에만
        {
            var net = InGameNet.Instance;
            if (net != null && net.HasActiveMatch && !net.IsOfflineTest)
            {
                int ping = NetConnectionManager.LastPingMs;
                string pingText = ping >= 0 ? ping + "ms" : "-";
                string color = ping < 0 ? "#FFFFFF" : ping < 80 ? "#7CFC7C" : ping < 150 ? "#FFD34D" : "#FF6B6B";
                if (text.Length > 0) text += "   ";
                text += "PING <color=" + color + ">" + pingText + "</color>";
            }
        }
        return text;
    }

    private void EnsureOverlay()
    {
        if (overlayCanvas != null) return;

        var root = new GameObject("PingFpsOverlay", typeof(RectTransform));
        root.transform.SetParent(transform, false);
        overlayCanvas = root.AddComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = 900;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(root.transform, false);
        var rect = (RectTransform)textGo.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f + SafeLeft(), -12f);
        rect.sizeDelta = new Vector2(600f, 40f);

        overlayText = textGo.AddComponent<TextMeshProUGUI>();
        overlayText.font = SettingsUi.FindKoreanFont();
        overlayText.fontSize = 26f;
        overlayText.color = new Color(1f, 1f, 1f, 0.9f);
        overlayText.raycastTarget = false;
        overlayText.richText = true;
        overlayText.alignment = TextAlignmentOptions.TopLeft;
    }

    /// <summary>노치 영역만큼 왼쪽 여백 (기준 해상도 단위)</summary>
    private static float SafeLeft()
    {
        if (Screen.width <= 0) return 0f;
        return Screen.safeArea.xMin / Screen.width * 1920f;
    }

    #endregion
}
