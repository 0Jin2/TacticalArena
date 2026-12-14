using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// AlarmBadge : 버튼 오른쪽 위의 알림 표시(빨간 ! 아이콘)를 켜고 끈다
//
//   알림 종류 (Alarm Type)
//     Mail          : 보상을 받지 않은 우편이 있을 때     (UPpanel > MAIL)
//     NoticeEvent   : 안 읽은 공지사항 / 이벤트가 있을 때 (UPpanel > NOTICE)
//     FriendRequest : 받은 친구 요청이 있을 때           (DownPanel > Social_BT, 친구 창의 친구 요청 탭)
//
//   - badgeObject 오브젝트를 켜고 끄기만 합니다. (지금은 각 버튼 안의 NotificationIC = Image_Alarm 그림)
//     그림을 바꾸려면 그 오브젝트의 Image 에 다른 스프라이트를 넣거나, 글자(NEW 등)로 바꿔도 그대로 동작합니다.
//   - 서버 호출 아끼기 : 앱을 켜고 로비에 처음 들어왔을 때 종류별로 한 번만 확인하고,
//     그 뒤로는 뒤끝 실시간 알림(새 우편 / 새 공지·이벤트 / 친구 요청)이 오면 서버에 묻지 않고 표시만 켭니다.
//
//  배치: 알림을 보여 줄 버튼 오브젝트에 붙이고, Alarm Type 과 Badge Object 를 고른다.
// ─────────────────────────────────────────────────────────────────────────────

public enum AlarmType
{
    Mail,           // 우편
    NoticeEvent,    // 공지사항 · 이벤트
    FriendRequest   // 친구 요청
}

public class AlarmBadge : MonoBehaviour
{
    [SerializeField] private AlarmType alarmType;      // 어떤 알림을 보여 줄지
    [SerializeField] private GameObject badgeObject;   // 켜고 끌 알림 표시 오브젝트

    private void Awake()
    {
        GameSettingsRuntime.Ensure();   // 서버 응답을 메인 스레드로 넘겨 주는 도우미
    }

    private void OnEnable()
    {
        switch (alarmType)
        {
            case AlarmType.Mail: MailService.BadgeChanged += OnMailChanged; break;
            case AlarmType.NoticeEvent: NoticeEventPopup.UnreadChanged += Refresh; break;
            case AlarmType.FriendRequest: FriendAlarm.Changed += Refresh; break;
        }
        Refresh();
    }

    private void Start()
    {
        // 앱을 켠 뒤 처음 로비에 왔을 때만 서버에 확인 (여러 버튼이 불러도 한 번만 확인함)
        switch (alarmType)
        {
            case AlarmType.Mail: MailService.CheckOnLobbyEnter(); break;
            case AlarmType.NoticeEvent: NoticeEventPopup.CheckOnLobbyEnter(); break;
            case AlarmType.FriendRequest: FriendAlarm.CheckOnLobbyEnter(); break;
        }
    }

    private void OnDisable()
    {
        MailService.BadgeChanged -= OnMailChanged;
        NoticeEventPopup.UnreadChanged -= Refresh;
        FriendAlarm.Changed -= Refresh;
    }

    private void OnMailChanged(bool hasNew)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (badgeObject == null) return;
        bool on;
        switch (alarmType)
        {
            case AlarmType.Mail: on = MailService.HasUnclaimed; break;
            case AlarmType.NoticeEvent: on = NoticeEventPopup.HasUnread; break;
            case AlarmType.FriendRequest: on = FriendAlarm.HasRequests; break;
            default: on = false; break;
        }
        if (badgeObject.activeSelf != on) badgeObject.SetActive(on);
    }
}
