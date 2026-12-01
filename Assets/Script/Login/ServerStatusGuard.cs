using System;
using System.Collections.Generic;
using BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 서버 점검 / 버전 확인 담당 (로그인 씬, 로비 씬에 하나씩 배치)
///
/// [하는 일]
/// 1) 뒤끝 콘솔 > 서버 설정 > 프로젝트 상태가 "점검"이면
///    → "서버 점검이 시작되었습니다. 접속을 종료하겠습니다." 팝업
/// 2) 뒤끝 콘솔 > 버전 관리에 등록된 최신 버전과 지금 앱 버전(Application.version)이 다르면
///    → "새로운 버전이 출시되었습니다. 접속을 종료하겠습니다." 팝업
/// 3) 팝업의 [예] 버튼을 누르면 앱을 종료합니다.
///
/// [언제 검사하나]
/// - 로그인 씬 : Tap to Start를 눌렀을 때 (Login_Lobby가 CheckBeforeEnter 호출)
/// - 로비 씬   : 로비에 들어왔을 때 / 정해진 시간마다 / 앱을 내렸다가 다시 켰을 때
///               + 콘솔에서 점검으로 바꾸는 순간 실시간 알림(OnServerStatusChanged)
///               + 점검 중 서버 요청이 실패할 때(OnMaintenanceError)
/// </summary>
public class ServerStatusGuard : MonoBehaviour
{
    public static ServerStatusGuard Instance { get; private set; }

    [Header("팝업 UI")]
    [Tooltip("알림 팝업 전체 (처음에는 꺼져 있어야 함)")]
    [SerializeField] private GameObject popupRoot;
    [Tooltip("알림 문구를 표시할 텍스트")]
    [SerializeField] private TextMeshProUGUI messageText;
    [Tooltip("[예] 버튼 - 누르면 앱 종료")]
    [SerializeField] private Button confirmButton;

    [Header("검사 시점")]
    [Tooltip("씬이 시작되자마자 검사할지 (로비: 켬 / 로그인: 끔)")]
    [SerializeField] private bool checkOnStart = false;
    [Tooltip("몇 분마다 다시 검사할지 (0이면 반복 검사 안 함)")]
    [SerializeField] private float recheckIntervalMinutes = 0f;
    [Tooltip("앱을 내렸다가 다시 켰을 때 검사할지")]
    [SerializeField] private bool checkOnResume = false;
    [Tooltip("실시간 점검 알림 + 점검 에러 감지 사용 (로비: 켬 / 로그인: 끔)")]
    [SerializeField] private bool listenRealtime = false;
    [Tooltip("서버 응답을 최대 몇 초까지 기다릴지 (넘으면 통과 처리)")]
    [SerializeField] private float responseTimeoutSeconds = 8f;

    [Header("문구")]
    [TextArea(2, 4)]
    [SerializeField] private string versionMessage = "새로운 버전이 출시되었습니다.\n접속을 종료하겠습니다.";
    [TextArea(2, 4)]
    [SerializeField] private string maintenanceMessage = "서버 점검이 시작되었습니다.\n접속을 종료하겠습니다.";

    /// <summary>팝업이 떠서 접속을 막고 있는 중인지</summary>
    public bool IsBlocking { get; private set; }

    /// <summary>서버에 확인 요청을 보내고 답을 기다리는 중인지</summary>
    public bool IsChecking { get; private set; }

    // 뒤끝 핸들러(OnMaintenanceError, OnServerStatusChanged)는 하나만 등록되므로
    // 어떤 Guard가 등록했는지 기억해 둔다.
    private static ServerStatusGuard handlerOwner;

    // 뒤끝 콜백은 다른 스레드에서 올 수 있어서, 메인 스레드(Update)에서 처리하도록 줄 세운다.
    private readonly Queue<Action> mainThreadQueue = new Queue<Action>();
    private readonly object queueLock = new object();

    private readonly List<Action<bool>> waitingCallbacks = new List<Action<bool>>();
    private int checkToken;
    private float checkDeadline;
    private float nextRecheckTime = -1f;
    private bool startCheckPending;

    private const int ServerStatusMaintenance = 2; // 0: 온라인, 1: 오프라인, 2: 점검

    private void Awake()
    {
        Instance = this;

        if (popupRoot != null) popupRoot.SetActive(false);
        if (confirmButton != null) confirmButton.onClick.AddListener(QuitGame);
    }

    private void Start()
    {
        startCheckPending = checkOnStart;
        ScheduleNextRecheck();
    }

    private void Update()
    {
        // 1) 뒤끝 초기화가 끝났으면 실시간 핸들러 등록
        if (listenRealtime && handlerOwner != this) TryRegisterHandlers();

        // 2) 다른 스레드에서 온 결과를 메인 스레드에서 처리
        while (true)
        {
            Action action = null;
            lock (queueLock)
            {
                if (mainThreadQueue.Count > 0) action = mainThreadQueue.Dequeue();
            }
            if (action == null) break;
            action.Invoke();
        }

        // 3) 응답이 너무 오래 안 오면 통과 처리 (게임이 멈춘 것처럼 보이지 않게)
        if (IsChecking && Time.unscaledTime >= checkDeadline)
        {
            Debug.LogWarning("[ServerStatusGuard] 서버 응답 시간 초과 - 통과 처리");
            FinishCheck(true);
        }

        if (IsBlocking) return;

        // 4) 씬 시작 검사 (뒤끝 초기화가 끝난 뒤에)
        if (startCheckPending && Backend.IsInitialized)
        {
            startCheckPending = false;
            RunCheck(null);
        }

        // 5) 주기 검사
        if (nextRecheckTime > 0f && Time.unscaledTime >= nextRecheckTime)
        {
            ScheduleNextRecheck();
            RunCheck(null);
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused || !checkOnResume || IsBlocking) return;
        RunCheck(null);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (handlerOwner == this) UnregisterHandlers();
        if (confirmButton != null) confirmButton.onClick.RemoveListener(QuitGame);
    }

    // ───────────────────────── 외부에서 쓰는 함수 ─────────────────────────

    /// <summary>
    /// 로비로 들어가기 전에 점검/버전을 확인합니다.
    /// done(true)  : 들어가도 됨
    /// done(false) : 팝업을 띄웠음 (들어가면 안 됨)
    /// </summary>
    public void CheckBeforeEnter(Action<bool> done)
    {
        RunCheck(done);
    }

    // ───────────────────────── 검사 흐름 ─────────────────────────

    private void RunCheck(Action<bool> done)
    {
        if (IsBlocking)
        {
            done?.Invoke(false);
            return;
        }

        if (done != null) waitingCallbacks.Add(done);
        if (IsChecking) return; // 이미 확인 중이면 결과만 같이 받는다

        if (!Backend.IsInitialized)
        {
            // 뒤끝이 아직 준비되지 않아 확인할 수 없으면 막지 않는다.
            FinishCheck(true);
            return;
        }

        IsChecking = true;
        int token = ++checkToken;
        checkDeadline = Time.unscaledTime + Mathf.Max(1f, responseTimeoutSeconds);

        // 1단계: 서버 상태(점검 여부) 확인
        try
        {
            Backend.Utils.GetServerStatus(bro => Enqueue(() => OnServerStatusResult(bro, token)));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[ServerStatusGuard] GetServerStatus 호출 실패: " + e.Message);
            FinishCheck(true);
        }
    }

    private void OnServerStatusResult(BackendReturnObject bro, int token)
    {
        if (!IsChecking || token != checkToken) return; // 시간 초과 등으로 이미 끝난 검사

        if (bro.IsSuccess())
        {
            int status = ReadInt(bro, "serverStatus", 0);
            if (status == ServerStatusMaintenance)
            {
                ShowPopup(maintenanceMessage);
                return;
            }
        }
        else if (IsMaintenanceError(bro))
        {
            ShowPopup(maintenanceMessage);
            return;
        }
        else
        {
            Debug.LogWarning("[ServerStatusGuard] 서버 상태 확인 실패: " + bro);
        }

        // 2단계: 버전 확인
#if UNITY_EDITOR
        // 에디터에서는 뒤끝이 버전 정보를 주지 않으므로(Not Available OS) 건너뛴다.
        FinishCheck(true);
#else
        try
        {
            Backend.Utils.GetLatestVersion(vbro => Enqueue(() => OnLatestVersionResult(vbro, token)));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[ServerStatusGuard] GetLatestVersion 호출 실패: " + e.Message);
            FinishCheck(true);
        }
#endif
    }

    private void OnLatestVersionResult(BackendReturnObject bro, int token)
    {
        if (!IsChecking || token != checkToken) return;

        if (!bro.IsSuccess())
        {
            if (IsMaintenanceError(bro))
            {
                ShowPopup(maintenanceMessage);
                return;
            }

            // 콘솔에 버전이 등록되지 않은 경우(404) 등은 막지 않는다.
            Debug.LogWarning("[ServerStatusGuard] 최신 버전 확인 실패(통과 처리): " + bro);
            FinishCheck(true);
            return;
        }

        string latestVersion = ReadString(bro, "version");
        string myVersion = Application.version;

        if (!string.IsNullOrEmpty(latestVersion) && IsDifferentVersion(myVersion, latestVersion))
        {
            Debug.Log($"[ServerStatusGuard] 버전 다름 - 내 버전: {myVersion}, 서버 버전: {latestVersion}");
            ShowPopup(versionMessage);
            return;
        }

        FinishCheck(true);
    }

    private void FinishCheck(bool canEnter)
    {
        IsChecking = false;
        checkToken++; // 늦게 도착하는 응답은 무시

        if (waitingCallbacks.Count == 0) return;
        var callbacks = new List<Action<bool>>(waitingCallbacks);
        waitingCallbacks.Clear();
        foreach (var cb in callbacks)
        {
            try { cb?.Invoke(canEnter); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    // ───────────────────────── 팝업 ─────────────────────────

    private void ShowPopup(string message)
    {
        if (IsBlocking) return;
        IsBlocking = true;

        if (messageText != null) messageText.text = message;
        if (popupRoot != null) popupRoot.SetActive(true);

        FinishCheck(false);
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ───────────────────────── 실시간 감지 (로비) ─────────────────────────

    private void TryRegisterHandlers()
    {
        if (!Backend.IsInitialized) return;

        try
        {
            // 점검 중에 서버 요청을 보내면 실패하면서 호출됨
            Backend.ErrorHandler.OnMaintenanceError = OnMaintenanceErrorHandler;
            // 콘솔에서 프로젝트 상태를 바꾸는 순간 호출됨 (알림 서버 연결 필요 - ServerManager가 연결)
            Backend.Notification.OnServerStatusChanged = OnServerStatusChangedHandler;
            handlerOwner = this;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[ServerStatusGuard] 핸들러 등록 실패: " + e.Message);
            listenRealtime = false; // 매 프레임 재시도하지 않도록
        }
    }

    private void UnregisterHandlers()
    {
        try
        {
            Backend.ErrorHandler.OnMaintenanceError = null;
            Backend.Notification.OnServerStatusChanged = null;
        }
        catch (Exception) { }
        handlerOwner = null;
    }

    private void OnMaintenanceErrorHandler()
    {
        Enqueue(() => ShowPopup(maintenanceMessage));
    }

    private void OnServerStatusChangedHandler(BackEnd.Socketio.ServerStatusType status)
    {
        if (status == BackEnd.Socketio.ServerStatusType.Maintenance)
        {
            Enqueue(() => ShowPopup(maintenanceMessage));
        }
    }

    // ───────────────────────── 도우미 함수 ─────────────────────────

    private void Enqueue(Action action)
    {
        lock (queueLock)
        {
            mainThreadQueue.Enqueue(action);
        }
    }

    private void ScheduleNextRecheck()
    {
        nextRecheckTime = recheckIntervalMinutes > 0f
            ? Time.unscaledTime + recheckIntervalMinutes * 60f
            : -1f;
    }

    private static bool IsMaintenanceError(BackendReturnObject bro)
    {
        // 점검 중 응답: 401 / BadUnauthorizedException / bad serverStatus: maintenance
        string message = bro.GetMessage() ?? string.Empty;
        return bro.GetStatusCode() == "401" &&
               message.IndexOf("maintenance", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string ReadString(BackendReturnObject bro, string key)
    {
        try
        {
            var json = bro.GetReturnValuetoJSON();
            if (json == null || !json.ContainsKey(key) || json[key] == null) return null;
            return json[key].ToString().Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static int ReadInt(BackendReturnObject bro, string key, int fallback)
    {
        string value = ReadString(bro, key);
        return int.TryParse(value, out int result) ? result : fallback;
    }

    /// <summary>
    /// "1.0.3" 과 "1.0.3.0" 처럼 자리수만 다른 경우는 같은 버전으로 봅니다.
    /// 숫자가 하나라도 다르면 다른 버전입니다.
    /// </summary>
    private static bool IsDifferentVersion(string a, string b)
    {
        string[] pa = (a ?? string.Empty).Trim().Split('.');
        string[] pb = (b ?? string.Empty).Trim().Split('.');
        int length = Mathf.Max(pa.Length, pb.Length);

        for (int i = 0; i < length; i++)
        {
            string sa = i < pa.Length ? pa[i].Trim() : "0";
            string sb = i < pb.Length ? pb[i].Trim() : "0";

            bool na = int.TryParse(sa, out int ia);
            bool nb = int.TryParse(sb, out int ib);

            if (na && nb)
            {
                if (ia != ib) return true;
            }
            else if (!string.Equals(sa, sb, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
