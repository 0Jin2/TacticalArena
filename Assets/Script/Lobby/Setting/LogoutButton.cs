using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// LogoutButton : 로비 설정 팝업의 로그아웃 버튼
//   버튼을 누르면 "로그아웃 하시겠습니까?" 확인 팝업을 띄운다.
//    - 아니오 : 팝업만 닫고 로비에 그대로 있는다.
//    - 예     : 뒤끝 로그아웃 + 저장된 로그인 방식 삭제(GPGS_BACKEND.Logout) 후 로그인 씬으로 돌아간다.
//               저장된 로그인 방식이 지워지므로 게임을 껐다 켜도 자동 로그인(구글 배너)이 되지 않고
//               로그인 방식 선택 화면부터 시작한다.
//
//  씬을 넘어 유지되던(DontDestroyOnLoad) 오브젝트 정리
//   - PlayerManager (UserInfoManager / UserCharacterDataManager / AdRewardManager)
//       : 이전 계정의 재화·보유 캐릭터·광고 횟수를 들고 있으므로 지운다.
//         다시 로그인해서 로비에 들어오면 로비 씬의 PlayerManager 가 새 계정 정보로 다시 만들어진다.
//   - GPGS_BACKEND : 로그인 씬에 새로 생기므로 이전 것을 지운다. (안 지우면 로그아웃할 때마다 하나씩 쌓인다)
//
//  배치: 로그아웃 버튼 오브젝트 (Button 과 같은 오브젝트). 버튼 클릭은 코드에서 연결하므로 OnClick 연결 불필요.
// ─────────────────────────────────────────────────────────────────────────────

[RequireComponent(typeof(Button))]
public class LogoutButton : MonoBehaviour
{
    [SerializeField] private string loginSceneName = "LoginPage";  // 로그아웃 후 이동할 로그인 씬 이름

    [Header("로그아웃 확인 팝업")]
    [SerializeField] private GameObject confirmPopup;   // 확인 팝업 전체 (어두운 배경 포함)
    [SerializeField] private Button yesButton;          // 예 → 로그아웃
    [SerializeField] private Button noButton;           // 아니오 → 팝업만 닫기

    private bool isLoggingOut = false;  // 두 번 눌림 방지

    private void Awake()
    {
        GetComponent<Button>().onClick.AddListener(OpenConfirm);
        if (yesButton != null) yesButton.onClick.AddListener(OnClickYes);
        if (noButton != null) noButton.onClick.AddListener(CloseConfirm);
        if (confirmPopup != null) confirmPopup.SetActive(false);
    }

    // 로그아웃 버튼 → 확인 팝업 열기
    public void OpenConfirm()
    {
        if (isLoggingOut) return;

        if (confirmPopup == null)
        {
            Debug.LogWarning("[LogoutButton] 확인 팝업이 연결되지 않아 바로 로그아웃합니다.");
            OnClickYes();
            return;
        }

        confirmPopup.SetActive(true);
    }

    // 아니오 → 팝업만 닫기
    public void CloseConfirm()
    {
        if (confirmPopup != null) confirmPopup.SetActive(false);
    }

    // 예 → 로그아웃 진행
    public void OnClickYes()
    {
        if (isLoggingOut) return;
        isLoggingOut = true;

        // 1) 뒤끝 로그아웃 + 저장된 로그인 방식 삭제 (다음 실행부터 로그인 방식 선택 화면)
        GPGS_BACKEND.Logout();

        // 2) 이전 계정 정보를 들고 있는 유지 오브젝트 정리
        if (UserInfoManager.Instance != null)
            Destroy(UserInfoManager.Instance.gameObject);

        var oldLogin = FindAnyObjectByType<GPGS_BACKEND>();
        if (oldLogin != null)
            Destroy(oldLogin.gameObject);

        // 3) 로그인 씬으로 이동
        SceneManager.LoadScene(loginSceneName);
    }
}
