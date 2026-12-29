using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using BackEnd;
using LitJson;

public class FriendRequestManager : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Transform friendRequestContent;         // 친구 요청 스크롤뷰 Content
    [SerializeField] private GameObject friendRequestItemPrefab;       // 친구 요청 항목 프리팹

    private List<FriendData> friendRequestList = new List<FriendData>();
    private HashSet<string> nicknameSet = new HashSet<string>();

    // 받아 둔 요청을 바로 보여 주고, 새 요청이 있는지만 뒤에서 확인한다
    private void OnEnable()
    {
        FriendCache.RequestsChanged += Redraw;
        Redraw();
        FriendCache.LoadRequests();
    }

    private void OnDisable()
    {
        FriendCache.RequestsChanged -= Redraw;
    }

    private void Redraw()
    {
        friendRequestList = new List<FriendData>(FriendCache.Requests);
        UpdateFriendRequestUI();
    }

    // 중복 검사
    public bool IsFriendRequestExists(string nickname)
    {
        return nicknameSet.Contains(nickname);
    }

    public void AddFriendRequest(FriendData newRequest)
    {
        if (nicknameSet.Contains(newRequest.Nickname))
        {
            Debug.LogWarning($"이미 요청 목록에 있는 유저:{newRequest.Nickname}");
            return;
        }
        friendRequestList.Add(newRequest);
        nicknameSet.Add(newRequest.Nickname);
        UpdateFriendRequestUI();
    }

    private void UpdateFriendRequestUI()
    {
        foreach (Transform child in friendRequestContent)
        {
            if (child.GetComponent<DontDestroyOnRefresh>() == null)
            {
                Destroy(child.gameObject);
            }
        }
        nicknameSet.Clear();

        foreach (FriendData request in friendRequestList)
        {
            if (nicknameSet.Contains(request.Nickname))
                continue;

            GameObject itemObj = Instantiate(friendRequestItemPrefab, friendRequestContent);
            FriendRequestItem item = itemObj.GetComponent<FriendRequestItem>();
            if (item != null)
            {
                item.SetData(request, this);
                nicknameSet.Add(request.Nickname);
            }
        }
    }

    public void AcceptFriendRequest(string inDate)
    {
        Backend.Friend.AcceptFriend(inDate, result =>
        {
            if (result.IsSuccess())
            {
                Debug.Log($"✅ 친구 요청 수락 성공: {inDate}");
                GameSettingsRuntime.RunOnMainThread(FriendAlarm.RequestHandled);   // ! 표시용 요청 수 줄이기
                GameSettingsRuntime.RunOnMainThread(() =>
                {
                    RemoveFriendRequest(inDate);
                    FriendCache.LoadFriends();   // 친구가 늘었으니 목록을 다시 받는다
                });
            }
            else
            {
                Debug.LogError($"❌ 친구 요청 수락 실패: {result.GetErrorCode()} - {result.GetMessage()}");
            }
        });
    }


    public void DeclineFriendRequest(string inDate)
    {
        Backend.Friend.RejectFriend(inDate, callback =>
        {
            if (callback.IsSuccess())
            {
                Debug.Log($"❌ 친구 요청 거절 성공: {inDate}");
                GameSettingsRuntime.RunOnMainThread(() => RemoveFriendRequest(inDate));
            }
            else
            {
                Debug.LogError($"❌ 친구 요청 거절 실패: {callback.GetErrorCode()} - {callback.GetMessage()}");
            }
        });
    }


    private void RemoveFriendRequest(string inDate)
    {
        FriendCache.RemoveRequest(inDate);
    }

    public void FetchReceivedRequests()
    {
        FriendCache.LoadRequests();
    }
}
