using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// QuickChatBubble : 캐릭터 머리 위 퀵 메시지 말풍선 (월드 공간 Canvas)
//   - 같은 팀(나 포함)의 기기에서만 QuickChatManager 가 만든다. → 상대 팀 화면에는 생기지 않음
//   - 캐릭터의 자식이 아니라 따로 떠 있으면서 매 프레임 캐릭터 머리 위(닉네임 위)를 따라간다.
//     그래서 캐릭터가 좌우로 돌아도 글자가 뒤집히지 않는다.
//   - 색은 TeamColorSettings (나 = 노랑 / 같은 팀 = 파랑)
// ─────────────────────────────────────────────────────────────────────────────

public class QuickChatBubble : MonoBehaviour
{
    [Header("연결")]
    public Image body;             // 말풍선 몸통
    public Image tail;             // 말풍선 꼬리
    public TMP_Text messageText;   // 메시지 글자
    public CanvasGroup group;      // 나타나기/사라지기 연출용

    [Header("위치")]
    [Tooltip("닉네임(머리 위 이름표)보다 얼마나 위에 띄울지 (월드 단위)")]
    public float aboveNameTag = 0.12f;
    [Tooltip("이름표를 못 찾았을 때 캐릭터 발밑 기준 높이 (월드 단위)")]
    public float fallbackHeight = 0.62f;

    [Header("연출")]
    public float popSeconds = 0.12f;   // 커지며 나타나는 시간
    public float fadeSeconds = 0.3f;   // 흐려지며 사라지는 시간

    private PlayerEntity target;
    private Transform nameTag;
    private float hideAt;
    private float shownAt;
    private Vector3 baseScale;

    private void Awake()
    {
        baseScale = transform.localScale;
        if (group == null) group = GetComponent<CanvasGroup>();
    }

    public void Show(PlayerEntity entity, string message, Color color, float seconds)
    {
        if (target != entity)
        {
            target = entity;
            var tag = entity != null ? entity.GetComponentInChildren<PlayerNameTag>(true) : null;
            nameTag = tag != null ? tag.transform : null;
        }

        if (messageText != null) messageText.text = message ?? string.Empty;
        if (body != null) body.color = color;
        if (tail != null) tail.color = color;

        shownAt = Time.time;
        hideAt = Time.time + Mathf.Max(0.1f, seconds);
        gameObject.SetActive(true);
        FollowTarget();
        UpdateLook();
    }

    private void LateUpdate()
    {
        // 캐릭터가 사라졌으면(나감/디스폰) 말풍선도 지운다
        if (target == null || !target.IsPresent)
        {
            Destroy(gameObject);
            return;
        }

        FollowTarget();
        UpdateLook();

        if (Time.time >= hideAt + fadeSeconds) gameObject.SetActive(false);   // 다음 메시지 때 다시 켜서 재사용
    }

    private void FollowTarget()
    {
        if (target == null) return;
        Vector3 position = nameTag != null
            ? nameTag.position + Vector3.up * aboveNameTag
            : target.transform.position + Vector3.up * fallbackHeight;
        transform.position = position;
        transform.rotation = Quaternion.identity;
    }

    // 나타날 때 살짝 커지고, 끝날 때 흐려진다
    private void UpdateLook()
    {
        float pop = popSeconds > 0f ? Mathf.Clamp01((Time.time - shownAt) / popSeconds) : 1f;
        float scale = Mathf.Lerp(0.6f, 1f, pop);
        transform.localScale = baseScale * scale;

        if (group != null)
        {
            float fade = Time.time > hideAt && fadeSeconds > 0f ? 1f - Mathf.Clamp01((Time.time - hideAt) / fadeSeconds) : 1f;
            group.alpha = fade;
        }
    }
}
