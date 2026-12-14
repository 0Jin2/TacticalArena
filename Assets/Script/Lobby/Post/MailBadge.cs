using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// MailBadge : (지금은 쓰지 않음 → AlarmBadge 로 바뀜. 이 파일은 지워도 됩니다)
//             로비의 우편 버튼(MAIL)에 "새 우편" 표시를 켜고 끈다
//
//   - badgeObject 오브젝트를 켜고 끄기만 합니다.
//     지금은 MAIL 버튼 안의 NotificationIC(! 아이콘)이 연결되어 있습니다.
//     NEW 글자나 다른 그림으로 바꾸고 싶으면 그 오브젝트 안의 그림/글자만 바꾸거나,
//     다른 오브젝트를 만들어 badgeObject 칸에 끌어다 놓으면 됩니다.
//   - 앱을 켜고 로비에 처음 들어왔을 때 한 번만 서버에 우편이 있는지 확인합니다.
//     그 뒤로는 뒤끝 실시간 알림(새 우편)이 오면 서버에 묻지 않고 표시만 켭니다.
//   - 우편 팝업을 열면 표시가 꺼집니다.
//
//  배치: UPpanel > MAIL
// ─────────────────────────────────────────────────────────────────────────────

public class MailBadge : MonoBehaviour
{
    [SerializeField] private GameObject badgeObject;   // 새 우편 표시 오브젝트 (! 아이콘 / NEW 글자 등)

    private void Awake()
    {
        GameSettingsRuntime.Ensure();   // 서버 응답을 메인 스레드로 넘겨 주는 도우미
    }

    private void OnEnable()
    {
        MailService.BadgeChanged += Apply;
        Apply(MailService.HasUnclaimed);
    }

    private void Start()
    {
        MailService.CheckOnLobbyEnter();
    }

    private void OnDisable()
    {
        MailService.BadgeChanged -= Apply;
    }

    private void Apply(bool hasNew)
    {
        if (badgeObject != null) badgeObject.SetActive(hasNew);
    }
}
