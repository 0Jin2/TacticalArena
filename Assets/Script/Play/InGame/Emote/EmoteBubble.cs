using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// EmoteBubble : 캐릭터 머리 위 이모트 (월드 공간 Canvas)
//   - 캐릭터의 자식이 아니라 따로 떠 있으면서 매 프레임 캐릭터 머리 위(닉네임 위)를 따라간다.
//   - 나타날 때 통통 튀듯 커지고, 살짝 떠오른 뒤 흐려지며 사라진다.
//   - 만들기/재사용은 EmoteManager 가 한다. (한 사람당 1개)
// ─────────────────────────────────────────────────────────────────────────────

public class EmoteBubble : MonoBehaviour
{
    [Header("연결")]
    public Image icon;             // 이모트 그림
    public CanvasGroup group;      // 사라지기 연출용

    [Header("위치")]
    [Tooltip("닉네임(머리 위 이름표)보다 얼마나 위에 띄울지 (월드 단위)")]
    public float aboveNameTag = 0.1f;
    [Tooltip("이름표를 못 찾았을 때 캐릭터 발밑 기준 높이 (월드 단위)")]
    public float fallbackHeight = 0.62f;
    [Tooltip("보이는 동안 위로 떠오르는 거리 (월드 단위)")]
    public float floatHeight = 0.08f;

    [Header("연출")]
    public float popSeconds = 0.25f;   // 통통 튀며 나타나는 시간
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

    public void Show(PlayerEntity entity, Sprite sprite, float seconds)
    {
        if (target != entity)
        {
            target = entity;
            var tag = entity != null ? entity.GetComponentInChildren<PlayerNameTag>(true) : null;
            nameTag = tag != null ? tag.transform : null;
        }

        if (icon != null)
        {
            icon.sprite = sprite;
            icon.preserveAspect = true;
        }

        shownAt = Time.time;
        hideAt = Time.time + Mathf.Max(0.1f, seconds);
        gameObject.SetActive(true);
        FollowTarget();
        UpdateLook();
    }

    private void LateUpdate()
    {
        // 캐릭터가 사라졌으면(나감/디스폰) 이모트도 지운다
        if (target == null || !target.IsPresent)
        {
            Destroy(gameObject);
            return;
        }

        FollowTarget();
        UpdateLook();

        if (Time.time >= hideAt + fadeSeconds) gameObject.SetActive(false);   // 다음 이모트 때 다시 켜서 재사용
    }

    private void FollowTarget()
    {
        if (target == null) return;
        Vector3 position = nameTag != null
            ? nameTag.position + Vector3.up * aboveNameTag
            : target.transform.position + Vector3.up * fallbackHeight;

        float total = Mathf.Max(0.01f, hideAt - shownAt);
        float rise = Mathf.Clamp01((Time.time - shownAt) / total) * floatHeight;
        transform.position = position + Vector3.up * rise;
        transform.rotation = Quaternion.identity;
    }

    // 통통 튀며 나타나고(0 → 1.2 → 1), 끝날 때 흐려진다
    private void UpdateLook()
    {
        float t = popSeconds > 0f ? Mathf.Clamp01((Time.time - shownAt) / popSeconds) : 1f;
        float scale = t < 0.6f ? Mathf.Lerp(0.3f, 1.2f, t / 0.6f) : Mathf.Lerp(1.2f, 1f, (t - 0.6f) / 0.4f);
        transform.localScale = baseScale * scale;

        if (group != null)
        {
            float fade = Time.time > hideAt && fadeSeconds > 0f ? 1f - Mathf.Clamp01((Time.time - hideAt) / fadeSeconds) : 1f;
            group.alpha = fade;
        }
    }
}
