using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// MailRewardSlot : 우편 상세 화면의 "첨부 보상" 한 칸
//
//   [테두리(등급 색)] 안에 [아이콘], 아이콘 오른쪽 아래 [개수], 칸 아래 [이름]
//   지금 받을 수 없는 아이템이면 잠김 표시 오브젝트를 켠다.
//
//  배치: MailPopup > ... > DetailPanel > RewardScroll > Viewport > Content > RewardSlotTemplate (견본, 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────

public class MailRewardSlot : MonoBehaviour
{
    [SerializeField] private Image frame;             // 테두리 (등급 색으로 바뀜)
    [SerializeField] private Image icon;              // 아이템 아이콘
    [SerializeField] private TMP_Text countText;      // 개수 (아이콘 오른쪽 아래)
    [SerializeField] private GameObject countRoot;    // 개수 배경 (개수가 없으면 꺼짐)
    [SerializeField] private TMP_Text nameText;       // 이름
    [SerializeField] private GameObject lockedMark;   // 지금 받을 수 없는 아이템 표시
    [SerializeField] private bool tintFrameByGrade = true;   // 등급에 따라 테두리 색 바꾸기

    public void Setup(MailReward reward)
    {
        if (icon != null)
        {
            Sprite sprite = ItemIconDatabase.Find(reward.iconKey, reward.itemId);
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }
        if (frame != null && tintFrameByGrade) frame.color = ItemIconDatabase.GradeColor(reward.grade);
        string count = MailboxUI.CountText(reward);
        if (countText != null) countText.text = count;
        if (countRoot != null) countRoot.SetActive(count.Length > 0);
        if (nameText != null) nameText.text = reward.itemName;
        if (lockedMark != null) lockedMark.SetActive(!reward.CanGrant);
    }
}
