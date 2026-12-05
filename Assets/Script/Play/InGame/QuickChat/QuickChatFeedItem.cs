using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// QuickChatFeedItem : 팀 메시지 기록 한 줄 (킬로그와 비슷한 모양)
//   [캐릭터 아이콘][닉네임][퀵 메시지 내용]
//   배경색은 QuickChatManager 가 TeamColorSettings 색(나 = 노랑 / 같은 팀 = 파랑)으로 넣어 준다.
//   생성/삭제는 QuickChatManager 가 한다.
// ─────────────────────────────────────────────────────────────────────────────

public class QuickChatFeedItem : MonoBehaviour
{
    public Image background;       // 줄 배경
    public Image characterIcon;    // 보낸 사람의 캐릭터 아이콘
    public TMP_Text nicknameText;  // 보낸 사람 닉네임
    public TMP_Text messageText;   // 퀵 메시지 내용
    public CanvasGroup group;      // 사라질 때 흐려지게 하는 용도

    public void Set(Sprite icon, string nickname, string message, Color backgroundColor)
    {
        if (characterIcon != null)
        {
            characterIcon.sprite = icon;
            characterIcon.enabled = icon != null;   // 아이콘이 없으면 흰 네모가 보이지 않게 끈다
        }
        if (nicknameText != null) nicknameText.text = nickname ?? string.Empty;
        if (messageText != null) messageText.text = message ?? string.Empty;
        if (background != null) background.color = backgroundColor;
        SetAlpha(1f);
    }

    public void SetAlpha(float alpha)
    {
        if (group != null) group.alpha = Mathf.Clamp01(alpha);
    }
}
