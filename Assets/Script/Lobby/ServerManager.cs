using UnityEngine;
using BackEnd;
using System;
using System.Collections.Generic;
using UnityEngine.UI;

public class ServerManager : MonoBehaviour
{
    private static ServerManager instance;

    public static ServerManager Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject obj = new GameObject("ServerManager");
                instance = obj.AddComponent<ServerManager>();
                DontDestroyOnLoad(obj);
            }
            return instance;
        }
    }

    // 우편(새 우편 표시, 목록 확인)은 MailService / MailBadge / MailboxUI 가 담당합니다.
    // 여기서는 실시간 알림이 오면 MailService 에 알려 주기만 합니다.

    private Queue<Action> mainThreadQueue = new Queue<Action>();

    private void Start()
    {
        ConnectToNotificationServer();
    }

    private void Update()
    {
        if (mainThreadQueue.Count > 0)
        {
            mainThreadQueue.Dequeue().Invoke();
        }
    }

    private void ConnectToNotificationServer()
    {
        Backend.Notification.Connect();
        Backend.Notification.OnAuthorize = (result, reason) =>
        {
            if (result)
            {
                Debug.Log("✅ 실시간 알림 서버 연결 성공");
            }
            else
            {
                Debug.LogError($"❌ 실시간 알림 서버 연결 실패: {reason}");
            }
        };

        Backend.Notification.OnReceivedFriendRequest = () =>
        {
            Debug.Log("🔔 친구 요청 도착! UI 갱신 요청");
            FriendAlarm.NotifyNewRequest(); // 친구 버튼에 ! 표시
            mainThreadQueue.Enqueue(() => FindObjectOfType<FriendRequestManager>()?.FetchReceivedRequests());
        };

        Backend.Notification.OnAcceptedFriendRequest = () =>
        {
            Debug.Log("✅ 친구 요청 수락! 친구 목록 갱신 요청");
            mainThreadQueue.Enqueue(() => FindObjectOfType<FriendListManager>()?.FetchFriendList());
        };

        Backend.Notification.OnRejectedFriendRequest = () =>
        {
            Debug.Log("❌ 친구 요청 거절됨");
            mainThreadQueue.Enqueue(() => FindObjectOfType<FriendRequestManager>()?.FetchReceivedRequests());
        };

        Backend.Notification.OnReceivedUserPost = () =>
        {
            Debug.Log("📨 새로운 우편이 도착했습니다!");
            MailService.NotifyNewPost(); // 서버에 묻지 않고 새 우편 표시만 켬
        };

        // 콘솔에서 관리자 우편을 보냈을 때 (바로 보내기 / 예약 / 반복)
        Backend.Notification.OnNewPostCreated = (repeatType, text1, text2, text3) =>
        {
            Debug.Log("📨 새 관리자 우편 알림 (" + repeatType + ")");
            MailService.NotifyNewPost(); // 서버에 묻지 않고 새 우편 표시만 켬
        };

        // 콘솔에서 새 공지사항 / 이벤트를 올렸을 때 → 공지 버튼에 ! 표시 (서버에 묻지 않음)
        Backend.Notification.OnNewNoticeCreated = (text1, text2) => NoticeEventPopup.NotifyNewPost();
        Backend.Notification.OnNewEventCreated = (text1, text2) => NoticeEventPopup.NotifyNewPost();
    }

    private void OnDestroy()
    {
        // 게임 화면에 가 있어도 친구 요청 ! 표시는 켜지도록 표시만 하는 알림으로 바꿔 둔다
        Backend.Notification.OnReceivedFriendRequest = () => FriendAlarm.NotifyNewRequest();
        Backend.Notification.OnAcceptedFriendRequest = null;
        Backend.Notification.OnRejectedFriendRequest = null;
        Backend.Notification.OnReceivedUserPost = null;
        // OnNewPostCreated / OnNewNoticeCreated / OnNewEventCreated 는 지우지 않는다
        // (게임 화면에 있어도 ! 표시가 켜지도록. 받는 쪽은 씬이 바뀌어도 남아 있는 static 코드)
    }

    private void OnApplicationQuit()
    {
        // 실시간 알림 서버 해제
        Backend.Notification.DisConnect();
    }
}

