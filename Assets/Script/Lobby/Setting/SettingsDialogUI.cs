using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// SettingsDialogUI : 설정 팝업 위에 뜨는 작은 확인/안내 창
//
//   확인 창 : ShowConfirm("게임방에서 나가시겠습니까?", "나가기", "취소", 나갈 때 할 일)  → 버튼 2개
//   안내 창 : ShowNotice("이용약관이 아직 준비되지 않았어요.")                           → 버튼 1개 (확인)
//
//  배치: SettingPopup_BG > SettingsDialog_BG (처음엔 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────

public class SettingsDialogUI : MonoBehaviour
{
    [SerializeField] private TMP_Text messageText;   // 안내 문구
    [SerializeField] private Button yesButton;       // 오른쪽 버튼 (예 / 확인)
    [SerializeField] private TMP_Text yesLabel;
    [SerializeField] private Button noButton;        // 왼쪽 버튼 (아니오 / 취소)
    [SerializeField] private TMP_Text noLabel;

    private Action onYes;
    private bool initialized;
    private Vector2 yesPosition;   // 버튼 2개일 때 예 버튼 위치 (1개일 때는 가운데로 옮겼다가 되돌림)

    private void Awake()
    {
        Init();
    }

    private void Init()
    {
        if (initialized) return;
        initialized = true;
        if (yesButton != null)
        {
            yesButton.onClick.AddListener(OnClickYes);
            var rect = yesButton.transform as RectTransform;
            if (rect != null) yesPosition = rect.anchoredPosition;
        }
        if (noButton != null) noButton.onClick.AddListener(Close);
    }

    /// <summary>버튼 2개 확인 창</summary>
    public void ShowConfirm(string message, string yesText, string noText, Action onYesAction)
    {
        gameObject.SetActive(true);
        Init();
        onYes = onYesAction;
        if (messageText != null) messageText.text = message;
        if (yesLabel != null) yesLabel.text = yesText;
        if (noLabel != null) noLabel.text = noText;
        if (noButton != null) noButton.gameObject.SetActive(true);
        SetYesPosition(yesPosition);
    }

    /// <summary>버튼 1개 안내 창</summary>
    public void ShowNotice(string message, string okText = "확인")
    {
        gameObject.SetActive(true);
        Init();
        onYes = null;
        if (messageText != null) messageText.text = message;
        if (yesLabel != null) yesLabel.text = okText;
        if (noButton != null) noButton.gameObject.SetActive(false);
        SetYesPosition(new Vector2(0f, yesPosition.y));
    }

    public void Close()
    {
        onYes = null;
        gameObject.SetActive(false);
    }

    private void OnClickYes()
    {
        var action = onYes;
        Close();
        if (action != null) action();
    }

    private void SetYesPosition(Vector2 position)
    {
        var rect = yesButton != null ? yesButton.transform as RectTransform : null;
        if (rect != null) rect.anchoredPosition = position;
    }
}
