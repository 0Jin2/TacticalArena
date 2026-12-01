using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// FlagPickupZone : 깃발이 놓인 자리 (기존 FlagPickupZone 대체)
//   ownerTeam 의 깃발 자리. 상대 팀 "내 캐릭터"가 minStaySeconds 이상 머물면 호스트에게 탈취를 요청한다.
//   (판정은 호스트가 한다. 이미 누가 들고 있으면 거절됨)
//   Collider2D 는 Trigger 로 자동 설정.
//   flagVisual 을 연결하면 누군가 이 깃발을 들고 간 동안 자리의 깃발 그림을 숨기고,
//   깃발이 제자리로 돌아오면(득점/운반자 사망/이탈) 다시 보여 준다.
// ─────────────────────────────────────────────────────────────────────────────

[RequireComponent(typeof(Collider2D))]
public class FlagPickupZone : MonoBehaviour
{
    [Header("깃발 자리 설정")]
    [Tooltip("이 자리에 놓인 깃발의 주인 팀")]
    public NetTeam ownerTeam = NetTeam.Red;  // 이 자리에 놓인 깃발의 주인 팀

    [Header("탈취 판정")]
    [Tooltip("자리에 이만큼 머물러야 탈취를 요청합니다. (너무 짧으면 스쳐 지나가도 탈취됨)")]
    public float minStaySeconds = 0.05f;  // 이 시간(초) 이상 머물러야 탈취 (너무 짧으면 스쳐도 탈취)

    [Header("깃발 그림")]
    [Tooltip("이 자리에 꽂혀 있는 깃발 그림. 누군가 들고 가면 숨기고, 제자리로 돌아오면 다시 보여 줍니다. (비워 두면 아무것도 하지 않음)")]
    public GameObject flagVisual;  // 자리에 꽂힌 깃발 그림 (들고 간 동안 숨김)

    private float stayStart = -1f;

    private void Reset()
    {
        var col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
        gameObject.layer = LayerMask.NameToLayer("Default");
    }

    private void Awake()
    {
        var col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Update()
    {
        if (flagVisual == null) return;

        // 누군가 이 깃발을 들고 있으면 숨기고, 아무도 안 들고 있으면(제자리) 보여 준다.
        var mode = FlagMode.Instance;
        bool atBase = mode == null || mode.CarrierOf(ownerTeam) == 0;
        if (flagVisual.activeSelf != atBase) flagVisual.SetActive(atBase);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        var entity = other.GetComponentInParent<PlayerEntity>();
        if (entity == null || !entity.IsMine) return;           // 내 캐릭터만 요청 (남의 캐릭터는 그쪽 기기가 요청)

        if (stayStart < 0f) stayStart = Time.time;
        if (Time.time - stayStart < minStaySeconds) return;

        var mode = FlagMode.Instance;
        if (mode != null) mode.RequestPickup(ownerTeam);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        var entity = other.GetComponentInParent<PlayerEntity>();
        if (entity != null && entity.IsMine) stayStart = -1f;
    }

    private void OnDisable()
    {
        stayStart = -1f;
    }
}
