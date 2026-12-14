using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// CustomerCenterRow : 고객센터 창 [내 문의] 탭 목록의 한 줄
//
//   제목
//   날짜                       답변 대기 / 답변 완료
//   선택 표시는 "오브젝트를 켜고 끄는" 방식이라 안의 그림을 바꿔도 그대로 동작합니다.
//
//  배치: CustomerCenterPopup 프리팹 > ... > ListScroll > Viewport > Content > QuestionItemTemplate (견본, 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────

public class CustomerCenterRow : MonoBehaviour
{
    [SerializeField] private Button button;              // 줄 전체 버튼
    [SerializeField] private TMP_Text titleText;         // 제목
    [SerializeField] private TMP_Text dateText;          // 날짜
    [SerializeField] private TMP_Text statusText;        // 답변 대기 / 답변 완료
    [SerializeField] private GameObject selectedMark;    // 선택됐을 때 켜지는 오브젝트

    private Action<CustomerCenterRow> onClick;

    public string Key { get; private set; }

    private void Awake()
    {
        if (button != null) button.onClick.AddListener(() => { if (onClick != null) onClick(this); });
    }

    public void Setup(string key, string title, string date, string status, Color statusColor, bool selected, Action<CustomerCenterRow> click)
    {
        Key = key;
        onClick = click;
        if (titleText != null) titleText.text = title;
        if (dateText != null) dateText.text = date;
        if (statusText != null)
        {
            statusText.text = status;
            statusText.color = statusColor;
        }
        SetSelected(selected);
    }

    public void SetSelected(bool on)
    {
        if (selectedMark != null) selectedMark.SetActive(on);
    }
}
