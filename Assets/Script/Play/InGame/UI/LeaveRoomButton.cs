using System;
using BackEnd;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// LeaveRoomButton : 게임 중 설정 팝업의 [게임방 나가기] 버튼
//   (로비 설정 팝업의 로그아웃 / 회원탈퇴 버튼 자리에 들어간 버튼)
//
//   누르면 "게임방에서 나가시겠습니까?" 확인 창 → [나가기]
//     1) 재접속 시도를 멈추고 진행 중 매치 기록을 지운다. (로비로 가도 다시 이 경기로 끌려오지 않게)
//     2) 뒤끝 게임 서버에서 나간다. → 같은 방 유저들에게는 "이탈"로 처리된다.
//     3) 바뀐 설정을 서버에 저장하고 로비 씬으로 이동한다.
//   경기 중에 나가면 이번 경기 보상은 받을 수 없다. (보상은 결과 화면에서 지급되므로)
//
//  배치: 각 모드 씬의 SettingPopup_BG > SettingPopup > LeaveRoom_BT (Button 과 같은 오브젝트)
// ─────────────────────────────────────────────────────────────────────────────

[RequireComponent(typeof(Button))]
public class LeaveRoomButton : MonoBehaviour
{
    [SerializeField] private SettingsDialogUI confirmDialog;   // 확인 창 (비우면 바로 나감)
    [Tooltip("비워 두면 이 씬 ModeConfig 의 로비 씬 이름(없으면 LobbyPage)")]
    [SerializeField] private string lobbySceneOverride = "";

    [Header("문구")]
    [SerializeField] private string confirmMessage = "게임방에서 나가시겠습니까?\n경기 중에 나가면 이번 경기 보상을 받을 수 없어요.";
    [SerializeField] private string leaveText = "나가기";
    [SerializeField] private string cancelText = "취소";

    private bool leaving;   // 두 번 눌림 방지

    private void Awake()
    {
        GetComponent<Button>().onClick.AddListener(OnClick);
    }

    private void OnClick()
    {
        if (leaving) return;
        if (confirmDialog != null) confirmDialog.ShowConfirm(confirmMessage, leaveText, cancelText, Leave);
        else Leave();
    }

    public void Leave()
    {
        if (leaving) return;
        leaving = true;

        // 1) 정상 종료로 처리 → 끊김으로 보고 재접속하지 않음 + 진행 중 매치 저장 정보 삭제
        var net = InGameNet.Instance;
        if (net != null && net.Connection != null) net.Connection.NotifyMatchEnded();
        InGameNet.ClearSavedMatch();

        // 2) 게임 서버에서 나가기
        try { if (Backend.IsInitialized) Backend.Match.LeaveGameServer(); }
        catch (Exception exception) { Debug.LogWarning("[LeaveRoomButton] LeaveGameServer 예외: " + exception.Message); }

        // 3) 설정 저장 후 로비로
        GameSettings.FlushToServer();

        string scene = lobbySceneOverride;
        if (string.IsNullOrEmpty(scene))
        {
            var flow = MatchFlow.Instance;
            scene = flow != null && flow.Config != null && !string.IsNullOrEmpty(flow.Config.lobbySceneName)
                ? flow.Config.lobbySceneName : "LobbyPage";
        }
        SceneManager.LoadScene(scene);
    }
}
