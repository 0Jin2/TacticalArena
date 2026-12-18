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
//   - 다른 유저의 [프로필] 그림을 누르면 그 유저의 프로필 창(UserProfilePopup)이 열린다.
//   - 만들기/재사용은 LobbyChat 이 한다. (줄 견본은 LobbyChat > Content > ChatRowTemplate, 꺼진 상태)
// ─────────────────────────────────────────────────────────────────────────────

public class LobbyChatRow : MonoBehaviour
{
    public Image profileIcon;       // 프로필 그림
    public Image profileFrame;      // 프로필 테두리
    public TMP_Text nicknameText;   // 닉네임
    public TMP_Text messageText;    // 메시지
    public Button reportButton;     // [신고] (다른 유저 메시지에만)
    public Button profileButton;    // 프로필 그림 누르기 (다른 유저 메시지에만 → 프로필 창)

    public Sprite ProfileSprite { get { return profileIcon != null ? profileIcon.sprite : null; } }
    public Sprite FrameSprite { get { return profileFrame != null ? profileFrame.sprite : null; } }

    public void Set(string nickname, string message, Color nameColor, bool canReport, Action onReport, Action onProfile = null)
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

        if (profileButton != null)
        {
            profileButton.onClick.RemoveAllListeners();
            profileButton.interactable = onProfile != null;
            if (onProfile != null) profileButton.onClick.AddListener(() => onProfile());
        }
    }

    public void SetMessage(string message)
    {
        if (messageText != null) messageText.text = message ?? string.Empty;
    }
}
