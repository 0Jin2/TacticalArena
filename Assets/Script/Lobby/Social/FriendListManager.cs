using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using BackEnd;
using LitJson;

public class FriendListManager : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Transform friendListContent;         // 스크롤뷰 Content 영역
    [SerializeField] private GameObject friendListItemPrefab;       // 친구 목록 항목 프리팹

    // 친구 목록 데이터
    private List<FriendData> friendList = new List<FriendData>();

    // 중복 방지용 닉네임 set (추가)
    private HashSet<string> nicknameSet = new HashSet<string>();

    public bool IsFriendExists(string nickname)
    {
        return friendList.Any(friend => friend.Nickname == nickname);
    }

    public void AddFriend(FriendData newFriend)
    {
        if (nicknameSet.Contains(newFriend.Nickname))
        {
            Debug.LogWarning($"이미 친구 목록에 있는 닉네임: {newFriend.Nickname}");
            return;
        }
        friendList.Add(newFriend);
        nicknameSet.Add(newFriend.Nickname);
        UpdateFriendListUI();
    }

    // 받아 둔 목록을 바로 보여 주고, 상대가 바꾼 것이 있는지만 뒤에서 확인한다
    private void OnEnable()
    {
        FriendCache.FriendsChanged += Redraw;
        Redraw();
        FriendCache.LoadFriends();
    }

    private void OnDisable()
    {
        FriendCache.FriendsChanged -= Redraw;
    }

    private void Redraw()
    {
        friendList = new List<FriendData>(FriendCache.Friends);
        UpdateFriendListUI();
    }

    public void RemoveFriend(string inDate)
    {
        if (string.IsNullOrEmpty(inDate))
        {
            Debug.LogError("❌ [ERROR] 삭제할 친구 inDate가 올바르지 않음.");
            return;
        }

        Debug.Log($"🔍 [DEBUG] Backend.Friend.BreakFriend() 실행 - inDate: {inDate}");

        Backend.Friend.BreakFriend(inDate, callback =>
        {
            if (callback.IsSuccess())
            {
                Debug.Log($"✅ 친구 삭제 성공: {inDate}");
                GameSettingsRuntime.RunOnMainThread(() => FriendCache.RemoveFriend(inDate));
            }
            else
            {
                Debug.LogError($"❌ 친구 삭제 실패: {callback.GetErrorCode()} - {callback.GetMessage()}");
            }
        });
    }

    public void FetchFriendList()
    {
        FriendCache.LoadFriends();
    }

    private void UpdateFriendListUI()
    {
        // UI 모두 제거(고정 오브젝트는 유지)
        foreach (Transform child in friendListContent)
        {
            if (child.GetComponent<DontDestroyOnRefresh>() == null)
            {
                Destroy(child.gameObject);
            }
        }
        nicknameSet.Clear();

        // 중복 체크: 이미 있는 닉네임이면 아이템 생성을 패스
        foreach (FriendData friend in friendList)
        {
            if (nicknameSet.Contains(friend.Nickname))
                continue;

            GameObject itemObj = Instantiate(friendListItemPrefab, friendListContent);
            FriendListItem item = itemObj.GetComponent<FriendListItem>();
            if (item != null)
            {
                item.SetData(friend, this);
                nicknameSet.Add(friend.Nickname);
            }
        }
    }
}
