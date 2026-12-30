using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ResultPopup : MonoBehaviour
{
    [SerializeField] private TMP_Text messageText;      // ¸Ş½ÃÁö¸¦ Ç¥½ÃÇÒ ÅØ½ºÆ® ÄÄÆ÷³ÍÆ®
    [SerializeField] private float fadeDuration = 2f; // ÆäÀÌµå ¾Æ¿ô¿¡ °É¸®´Â ½Ã°£(ÃÊ)

    private CanvasGroup canvasGroup;

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
    }

    public void SetMessage(string message)
    {
        if (messageText != null)
            messageText.text = message;
    }

    private void OnEnable()
    {
        if (GetComponent<UIPopupFx>() == null) StartCoroutine(Pop());
        StartCoroutine(FadeOutAndDestroy());
    }

    // ì•Œë¦¼ì´ í†¡ íŠ€ì–´ë‚˜ì˜¤ëŠ” ì—°ì¶œ
    private IEnumerator Pop()
    {
        Vector3 normal = transform.localScale;
        for (float t = 0f; t < 0.2f; t += Time.unscaledDeltaTime)
        {
            transform.localScale = normal * Mathf.LerpUnclamped(0.8f, 1f, UIFx.EaseOutBack(t / 0.2f));
            yield return null;
        }
        transform.localScale = normal;
    }

    private IEnumerator FadeOutAndDestroy()
    {
        float timer = 0f;
        while (timer < fadeDuration)
        {
            timer += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(1f, 0f, timer / fadeDuration);
            yield return null;
        }
        Destroy(gameObject);
    }
}
