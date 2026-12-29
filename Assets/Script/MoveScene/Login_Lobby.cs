using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using BackEnd;

public class Login_Lobby : MonoBehaviour
{
    public GameObject loadingScreen;  // 로딩 화면 UI 오브젝트
    public TextMeshProUGUI loadingMessage;  // TextMeshPro UI 컴포넌트
    public string[] randomMessages;  // 로딩 중 출력할 메시지 리스트

    private bool isLoading = false;

    void Update()
    {
        // 마우스 왼쪽 클릭 감지
        if (Input.GetMouseButtonDown(0) && !isLoading)
        {
            // 점검/버전 알림 팝업이 떠 있으면 터치를 무시
            ServerStatusGuard guard = ServerStatusGuard.Instance;
            if (guard != null && guard.IsBlocking) return;

            isLoading = true;

            if (guard == null)
            {
                StartLoadingScene("LobbyPage"); // 로드할 씬 이름
                return;
            }

            // 로비로 가기 전에 서버 점검 / 버전 확인
            guard.CheckBeforeEnter(canEnter =>
            {
                if (canEnter)
                {
                    StartLoadingScene("LobbyPage"); // 로드할 씬 이름
                }
                // canEnter == false 이면 알림 팝업이 떠 있으므로 로비로 이동하지 않음
            });
        }
    }

    public void StartLoadingScene(string sceneName)
    {
        loadingScreen.SetActive(true); // 로딩 화면 활성화
        StartCoroutine(ShowRandomLoadingMessages()); // 랜덤 메시지 출력
        StartCoroutine(LoadSceneAsync(sceneName)); // 씬 로드 시작
    }

    private IEnumerator LoadSceneAsync(string sceneName)
    {
        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
        operation.allowSceneActivation = false; // 로딩 완료 후 수동 전환

        float minDisplayTime = 3f; // 최소 유지 시간
        float elapsed = 0f;

        // 로비의 창들에 보여 줄 값을 로딩 화면이 떠 있는 동안 미리 받는다
        // 전부 받을 때까지 로비로 넘어가지 않는다 (로그인 전이면 받을 것이 없으므로 그냥 넘어감)
        bool loggedIn = Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate);
        bool ready = !loggedIn;
        if (loggedIn)
        {
            StartCoroutine(PreloadUntilReady(() => ready = true));
            FriendCache.Preload();
        }

        while (!operation.isDone)
        {
            elapsed += Time.deltaTime;

            if (operation.progress >= 0.9f && elapsed >= minDisplayTime && ready)
            {
                Debug.Log("로딩 완료 및 최소 표시 시간 충족");
                operation.allowSceneActivation = true; // 씬 전환 허용
            }

            yield return null; // 다음 프레임까지 대기
        }

        loadingScreen.SetActive(false); // 로딩 화면 비활성화 (필요시)
    }

    // 정보를 다 받을 때까지 기다린다. 실패하면 3초 뒤에 다시 요청한다.
    private IEnumerator PreloadUntilReady(System.Action done)
    {
        bool success = false;
        while (!success)
        {
            bool answered = false;
            ShopServer.Preload(ok => { success = ok; answered = true; });
            yield return new WaitUntil(() => answered);
            if (!success)
            {
                // 기다리는 사이에 서버 점검이 시작됐을 수 있다 → 점검이면 알림 팝업이 뜬다
                if (ServerStatusGuard.Instance != null) ServerStatusGuard.Instance.CheckBeforeEnter(_ => { });
                yield return new WaitForSecondsRealtime(3f);
            }
        }
        done();
    }

    private IEnumerator ShowRandomLoadingMessages()
    {
        while (true)
        {
            // 랜덤 메시지 선택
            string randomMessage = randomMessages[Random.Range(0, randomMessages.Length)];
            loadingMessage.text = randomMessage; // 메시지 출력

            yield return new WaitForSeconds(2f); // 메시지 변경 간격 (2초)
        }
    }
}
