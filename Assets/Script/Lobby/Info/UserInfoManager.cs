using UnityEngine;
using TMPro;
using BackEnd;
using System;
using UnityEngine.SceneManagement;

public class UserInfoManager : MonoBehaviour
{
    public static UserInfoManager Instance { get; private set; }

    public TMP_Text nicknameText;
    public TMP_Text levelText;
    public TMP_Text goldText;
    public TMP_Text jemText;

    public Action<int, int> onCurrencyChanged;

    public int GetGold() { return ShopServer.Gold; }
    public int GetJem() { return ShopServer.Jem; }
    public int Level { get { return ShopServer.Level; } }   // 랭크 입장 조건 확인용

    // 서버 값을 아직 못 읽었을 때는 "완료"로 본다 (읽기 전에 튜토리얼 팝업이 뜨지 않게)
    public bool IsTutorialCompleted { get { return tutorialLocal || !ShopServer.Loaded || ShopServer.TutorialDone; } }

    private bool tutorialLocal;   // 방금 완료해서 서버 저장을 기다리는 중

    public Action OnTutorialDataLoaded;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        ShopServer.Changed += Show;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        ShopServer.Changed -= Show;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // ✅ 로비 씬에서는 UI 참조 재설정 + 전체 유저 데이터 갱신
        if (scene.name == "LobbyPage")
        {
            Debug.Log("🏠 로비 씬 재진입 → 유저 정보 새로고침");

            ReassignUIReferencesIfNeeded();
            LoadUserData();
            AttendanceUI.AutoOpen();   // 오늘 출석 보상을 아직 안 받았으면 먼저 보여 준다
        }
    }

    //private void Start()
    //{
    //    ReassignUIReferencesIfNeeded();
    //    LoadUserData();
    //}

    private void ReassignUIReferencesIfNeeded()
    {
        if (nicknameText == null)
            nicknameText = GameObject.Find("NicknameText")?.GetComponent<TMP_Text>();

        if (levelText == null)
            levelText = GameObject.Find("LevelText")?.GetComponent<TMP_Text>();

        if (goldText == null)
            goldText = GameObject.Find("GoldText")?.GetComponent<TMP_Text>();

        if (jemText == null)
            jemText = GameObject.Find("JemText")?.GetComponent<TMP_Text>();
    }

    public void LoadUserData()
    {
        ShowNickname();
        if (ShopServer.Loaded) Show();   // 가지고 있던 값을 먼저 보여 주고
        if (!ShopServer.JustPreloaded)   // 로딩 화면에서 방금 받았으면 또 받지 않는다
        {
            ShopServer.Preload();
            FriendCache.Preload();
        }
    }

    public void SetTutorialCompleted()
    {
        tutorialLocal = true;
        OnTutorialDataLoaded?.Invoke();
        ShopServer.Call("tutorial", new Param(), null, error => Debug.LogError("튜토리얼 완료 저장 실패: " + error));
    }

    private void ShowNickname()
    {
        if (nicknameText == null) return;
        string nickname = Backend.UserNickName;   // 로그인할 때 받아 둔 값 (서버에 다시 묻지 않음)
        nicknameText.text = !string.IsNullOrEmpty(nickname) ? nickname : "닉네임 없음";
    }

    // 서버 값이 바뀔 때마다 화면 갱신
    private void Show()
    {
        if (!ShopServer.Loaded) return;
        if (levelText != null) levelText.text = ShopServer.Level.ToString();
        if (goldText != null) goldText.text = ShopServer.Gold.ToString();
        if (jemText != null) jemText.text = ShopServer.Jem.ToString();
        onCurrencyChanged?.Invoke(ShopServer.Gold, ShopServer.Jem);
        OnTutorialDataLoaded?.Invoke();
    }
}
