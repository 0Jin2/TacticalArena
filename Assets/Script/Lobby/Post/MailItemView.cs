using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// MailItemView : 우편 목록의 한 줄
//
//   [종류 아이콘] 제목                 +n [첫 보상 아이콘]
//                 보낸 사람 · n일 남음          (아이콘 오른쪽 아래에 개수)
//   NEW 표시 / 선택 표시 / 잠김 표시는 "오브젝트를 켜고 끄는" 방식이라
//   그 오브젝트 안의 글자나 그림을 마음대로 바꿔도 그대로 동작합니다.
//
//  배치: MailPopup > MailWindow > MailContent > ListScroll > Viewport > Content > MailItemTemplate (견본, 꺼져 있음)
//        MailboxUI 가 견본을 복제해서 우편 수만큼 줄을 만든다.
// ─────────────────────────────────────────────────────────────────────────────

public class MailItemView : MonoBehaviour
{
    [SerializeField] private Button button;              // 줄 전체 버튼
    [SerializeField] private GameObject selectedMark;    // 선택됐을 때 켜지는 오브젝트
    [SerializeField] private Image typeIcon;             // 우편 종류 아이콘 (관리자 / 쿠폰 / 랭킹)
    [SerializeField] private TMP_Text titleText;         // 제목
    [SerializeField] private TMP_Text infoText;          // 보낸 사람 · n일 남음
    [SerializeField] private GameObject rewardRoot;      // 보상 미리보기 묶음 (보상이 없으면 꺼짐)
    [SerializeField] private Image rewardIcon;           // 첫 번째 보상 아이콘
    [SerializeField] private TMP_Text rewardCountText;   // 첫 번째 보상 개수 (아이콘 오른쪽 아래)
    [SerializeField] private GameObject rewardCountRoot; // 개수 배경 (개수가 없으면 꺼짐)
    [SerializeField] private TMP_Text moreText;          // 보상이 더 있으면 "+2"
    [SerializeField] private GameObject newBadge;        // NEW 표시 (새 우편일 때 켜짐)
    [SerializeField] private GameObject lockedMark;      // 지금 받을 수 없는 보상이 있을 때 켜짐

    private Action<MailItemView> onClick;

    public string Key { get; private set; }
    public MailData Mail { get; private set; }

    private void Awake()
    {
        if (button != null) button.onClick.AddListener(HandleClick);
    }

    private void HandleClick()
    {
        if (onClick != null) onClick(this);
    }

    public void Setup(MailData mail, bool isNew, bool selected, Action<MailItemView> click)
    {
        Mail = mail;
        Key = mail.Key;
        onClick = click;

        if (typeIcon != null)
        {
            Sprite sprite = MailboxUI.TypeIcon(mail.type);
            typeIcon.sprite = sprite;
            typeIcon.enabled = sprite != null;
        }
        if (titleText != null) titleText.text = mail.title;
        if (infoText != null)
        {
            string remain = MailboxUI.RemainText(mail.expirationDate);
            infoText.text = string.IsNullOrEmpty(remain) ? mail.sender : mail.sender + " · " + remain;
        }

        bool hasReward = mail.rewards.Count > 0;
        if (rewardRoot != null) rewardRoot.SetActive(hasReward);
        if (hasReward)
        {
            MailReward first = mail.rewards[0];
            if (rewardIcon != null)
            {
                Sprite sprite = ItemIconDatabase.Find(first.iconKey, first.itemId);
                rewardIcon.sprite = sprite;
                rewardIcon.enabled = sprite != null;
            }
            string count = MailboxUI.CountText(first);
            if (rewardCountText != null) rewardCountText.text = count;
            if (rewardCountRoot != null) rewardCountRoot.SetActive(count.Length > 0);
            if (moreText != null)
            {
                int more = mail.rewards.Count - 1;
                moreText.gameObject.SetActive(more > 0);
                moreText.text = "+" + more;
            }
        }

        SetNew(isNew);
        SetSelected(selected);
        if (lockedMark != null) lockedMark.SetActive(!mail.CanClaim);
    }

    public void SetSelected(bool on)
    {
        if (selectedMark != null) selectedMark.SetActive(on);
    }

    public void SetNew(bool on)
    {
        if (newBadge != null) newBadge.SetActive(on);
    }
}
