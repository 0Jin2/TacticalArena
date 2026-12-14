using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// LobbyChatRow : 로비 채팅의 유저 메시지 한 줄
//
//   [프로필] 닉네임 [신고]
//            메시지 내용 (길면 여러 줄)
//
//   - 내 메시지에는 [신고] 버튼이 나오지 않는다.
//   - 만들기/재사용은 LobbyChat 이 한다. (줄 견본은 LobbyChat > Content > ChatRowTemplate, 꺼진 상태)
// ─────────────────────────────────────────────────────────────────────────────

public class LobbyChatRow : MonoBehaviour
{
    public Image profileIcon;       // 프로필 그림
    public TMP_Text nicknameText;   // 닉네임
    public TMP_Text messageText;    // 메시지
    public Button reportButton;     // [신고] (다른 유저 메시지에만)

    public Sprite ProfileSprite { get { return profileIcon != null ? profileIcon.sprite : null; } }

    public void Set(string nickname, string message, Color nameColor, bool canReport, Action onReport)
    {
        if (nicknameText != null)
        {
            nicknameText.text = nickname ?? string.Empty;
            nicknameText.color = nameColor;
        }
        SetMessage(message);

        if (reportButton != null)
        {
            reportButton.gameObject.SetActive(canReport);
            reportButton.onClick.RemoveAllListeners();
            if (canReport && onReport != null) reportButton.onClick.AddListener(() => onReport());
        }
    }

    public void SetMessage(string message)
    {
        if (messageText != null) messageText.text = message ?? string.Empty;
    }
}
