using UnityEngine;
using UnityEngine.UI;
using TMPro;
using BackEnd;
using LitJson;
using System.Text.RegularExpressions;

public class FriendAddPopupManager : MonoBehaviour
{
    [Header("UI 요소")]
    [SerializeField] private TMP_InputField friendNicknameInput;
    [SerializeField] private Button friendAddButton;
    [SerializeField] private GameObject infoPrefab;
    [SerializeField] private Transform popupParent;

    private string myNickname;
    private string myInDate;

    private void Start()
    {
        if (friendAddButton != null)
            friendAddButton.onClick.AddListener(OnFriendAddButtonClicked);

        LoadMyInfo();
    }

    private void LoadMyInfo()
    {
        BackendReturnObject bro = Backend.BMember.GetUserInfo();
        if (bro.IsSuccess())
        {
            JsonData userInfo = bro.GetReturnValuetoJSON();
            myInDate = userInfo["row"]["inDate"].ToString();
            myNickname = userInfo["row"]["nickname"].ToString();
        }
        else
        {
            Debug.LogError("유저 정보를 불러오는 데 실패했습니다:" + bro.GetMessage());
        }
    }

    private void OnFriendAddButtonClicked()
    {
        string targetNickname = friendNicknameInput.text.Trim();
        Debug.Log($"[DEBUG] 입력된 닉네임: {targetNickname}");

        // 1. 닉네임 입력 확인
        //    (예전에는 "한글/영문만" 규칙으로 걸러서 숫자가 들어간 실제 닉네임(예: Test1234)을 찾지 못했다.
        //     닉네임이 실제로 있는지는 아래에서 뒤끝 서버가 확인하므로, 여기서는 비었는지만 본다)
        if (!IsValidNickname(targetNickname))
        {
            ShowInfoMessage("친구로 추가할 닉네임을 입력하세요.");
            return;
        }

        // 2. 내 닉네임과 동일 체크
        if (targetNickname == myNickname)
        {
            ShowInfoMessage("자신에게 친구 요청을 보낼 수 없습니다.");
            return;
        }

        GameSettingsRuntime.Ensure();
        // 뒤끝 응답은 다른 스레드에서 올 수 있어서, 화면(안내 팝업)을 다루는 처리는 메인 스레드로 넘긴다.
        Backend.Social.GetUserInfoByNickName(targetNickname, userInfoCallback => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (userInfoCallback.IsSuccess())
            {
                JsonData userInfo = userInfoCallback.GetReturnValuetoJSON();
                if (userInfo.ContainsKey("row") && userInfo["row"].ContainsKey("inDate"))
                {
                    string friendInDate = userInfo["row"]["inDate"].ToString();
                    SendFriendRequest(friendInDate);
                }
                else
                {
                    ShowInfoMessage("닉네임이 실존하지 않습니다.");
                }
            }
            else
            {
                Debug.LogWarning("[FriendAdd] 닉네임 검색 실패: " + userInfoCallback);
                ShowInfoMessage("닉네임이 실존하지 않습니다.");
            }
        }));
    }

    private void SendFriendRequest(string friendInDate)
    {
        Backend.Friend.RequestFriend(friendInDate, friendCallback => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (friendCallback.IsSuccess())
            {
                ShowInfoMessage("친구 신청 완료");
                FetchSentRequests();
            }
            else
            {
                // 실패 이유를 알려 준다 (콘솔 로그에도 남김)
                Debug.LogWarning("[FriendAdd] 친구 신청 실패: " + friendCallback);
                ShowInfoMessage(GetRequestFailMessage(friendCallback));
            }
        }));
    }

    // 뒤끝 친구 요청 실패 코드 → 안내 문구
    private string GetRequestFailMessage(BackendReturnObject bro)
    {
        string status = bro.GetStatusCode();
        if (status == "409") return "이미 친구 신청을 보냈거나 이미 친구입니다.";
        if (status == "412") return "친구 목록 또는 신청 목록이 가득 찼습니다.";
        if (status == "403") return "친구 기능이 꺼져 있습니다. (뒤끝 콘솔 > 소셜 관리 > 최대 친구 수 확인)";
        if (status == "404") return "닉네임이 실존하지 않습니다.";
        return "친구 신청 실패 (" + status + ")";
    }

    private void FetchSentRequests()
    {
        Backend.Friend.GetSentRequestList(sentRequestCallback => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (sentRequestCallback.IsSuccess())
            {
                FindFirstObjectByType<FriendRequestManager>()?.FetchReceivedRequests();
            }
        }));
    }

    private void ShowInfoMessage(string message)
    {
        if (infoPrefab != null && popupParent != null)
        {
            GameObject infoObj = Instantiate(infoPrefab, popupParent);
            ResultPopup resultPopup = infoObj.GetComponent<ResultPopup>();
            if (resultPopup != null)
                resultPopup.SetMessage(message);
        }
    }

    private bool IsValidNickname(string nickname)
    {
        // 비어 있지 않고, 띄어쓰기가 없으면 검색한다. (실제 닉네임인지는 뒤끝 서버가 확인)
        if (string.IsNullOrEmpty(nickname)) return false;
        return !Regex.IsMatch(nickname, @"\s");
    }
}
