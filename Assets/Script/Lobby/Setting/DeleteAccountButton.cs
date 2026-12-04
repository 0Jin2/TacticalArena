using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using BackEnd;

// ─────────────────────────────────────────────────────────────────────────────
// DeleteAccountButton : 로비 설정 팝업의 [회원탈퇴] 버튼
//   버튼을 누르면 "정말 탈퇴하시겠습니까?" 확인 팝업을 띄운다.
//    - 아니오 : 팝업만 닫는다.
//    - 예     : 뒤끝 회원탈퇴(WithdrawAccount) → 성공하면 이 기기의 로그인 정보 정리 → 로그인 씬으로 이동
//
//  Grace Hours (유예 시간)
//    0  = 바로 탈퇴 (뒤끝 기준 최대 1시간 안에 탈퇴 처리 완료)
//    1~ = 그 시간 동안 탈퇴 대기. 대기 중에 다시 로그인하면 탈퇴가 취소된다.
//         이 경우 다시 로그인할 수 있도록 기기의 게스트 정보는 지우지 않는다.
//
//  정리하는 것 (로그아웃 버튼과 같은 방식)
//   - 이 기기에 저장된 게스트 계정 정보 (유예 0 일 때) → 다음 게스트 로그인은 새 계정으로 시작
//   - 저장된 로그인 방식 (자동 로그인 안 되게)
//   - 이전 계정 정보를 들고 있던 유지 오브젝트 (PlayerManager, GPGS_BACKEND)
//
//  배치: 회원탈퇴 버튼 오브젝트 (Button 과 같은 오브젝트). 버튼 클릭은 코드에서 연결하므로 OnClick 연결 불필요.
// ─────────────────────────────────────────────────────────────────────────────
[RequireComponent(typeof(Button))]
public class DeleteAccountButton : MonoBehaviour
{
    [SerializeField] private string loginSceneName = "LoginPage";   // 탈퇴 후 이동할 로그인 씬 이름
    [Tooltip("0 = 바로 탈퇴, 1 이상 = 그 시간(시간 단위) 동안 탈퇴 대기")]
    [SerializeField] private int graceHours = 0;

    [Header("탈퇴 확인 팝업")]
    [SerializeField] private GameObject confirmPopup;   // 확인 팝업 전체 (어두운 배경 포함)
    [SerializeField] private TMP_Text messageText;      // 안내 문구
    [SerializeField] private Button yesButton;          // 예 → 탈퇴
    [SerializeField] private Button noButton;           // 아니오 → 팝업만 닫기
    [TextArea]
    [SerializeField] private string confirmMessage = "정말 탈퇴하시겠습니까?\n모든 데이터가 삭제되며 복구할 수 없습니다.";

    private bool isWithdrawing = false;   // 두 번 눌림 방지

    private void Awake()
    {
        GetComponent<Button>().onClick.AddListener(OpenConfirm);
        if (yesButton != null) yesButton.onClick.AddListener(OnClickYes);
        if (noButton != null) noButton.onClick.AddListener(CloseConfirm);
        if (confirmPopup != null) confirmPopup.SetActive(false);
    }

    // 회원탈퇴 버튼 → 확인 팝업 열기
    public void OpenConfirm()
    {
        if (isWithdrawing) return;
        if (confirmPopup == null)
        {
            Debug.LogWarning("[DeleteAccountButton] 확인 팝업이 연결되지 않았습니다. 실수로 탈퇴되지 않도록 아무것도 하지 않습니다.");
            return;
        }

        if (messageText != null) messageText.text = confirmMessage;
        SetButtonsInteractable(true);
        confirmPopup.SetActive(true);
    }

    // 아니오 → 팝업만 닫기
    public void CloseConfirm()
    {
        if (isWithdrawing) return;
        if (confirmPopup != null) confirmPopup.SetActive(false);
    }

    // 예 → 탈퇴 진행
    public void OnClickYes()
    {
        if (isWithdrawing) return;
        StartCoroutine(WithdrawRoutine());
    }

    private IEnumerator WithdrawRoutine()
    {
        isWithdrawing = true;
        SetButtonsInteractable(false);
        if (messageText != null) messageText.text = "탈퇴 처리 중입니다...";
        yield return null;   // 안내 문구가 화면에 먼저 그려지도록 한 프레임 쉼

        // 1) 뒤끝 회원탈퇴
        BackendReturnObject bro = graceHours > 0
            ? Backend.BMember.WithdrawAccount(graceHours)
            : Backend.BMember.WithdrawAccount();

        if (!bro.IsSuccess())
        {
            Debug.LogError($"[DeleteAccountButton] 회원탈퇴 실패: {bro.GetErrorCode()} - {bro.GetMessage()}");
            if (messageText != null) messageText.text = $"탈퇴에 실패했습니다.\n잠시 후 다시 시도해 주세요.\n({bro.GetErrorCode()})";
            isWithdrawing = false;
            SetButtonsInteractable(true);
            yield break;
        }

        Debug.Log("[DeleteAccountButton] 회원탈퇴 성공");

        // 2) 이 기기에 남은 로그인 정보 정리
        if (graceHours <= 0)
            Backend.BMember.DeleteGuestInfo();   // 게스트 계정이면 다음 게스트 로그인은 새 계정으로
        GPGS_BACKEND.Logout();                    // 저장된 로그인 방식 삭제 (자동 로그인 방지)

        // 3) 이전 계정 정보를 들고 있는 유지 오브젝트 정리
        if (UserInfoManager.Instance != null)
            Destroy(UserInfoManager.Instance.gameObject);

        var oldLogin = FindAnyObjectByType<GPGS_BACKEND>();
        if (oldLogin != null)
            Destroy(oldLogin.gameObject);

        // 4) 로그인 씬으로 이동
        SceneManager.LoadScene(loginSceneName);
    }

    private void SetButtonsInteractable(bool interactable)
    {
        if (yesButton != null) yesButton.interactable = interactable;
        if (noButton != null) noButton.interactable = interactable;
    }
}
