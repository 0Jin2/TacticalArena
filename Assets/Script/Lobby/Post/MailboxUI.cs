using System;
using System.Collections;
using System.Collections.Generic;
using BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// MailboxUI : 우편함 팝업 (왼쪽 = 우편 목록, 오른쪽 = 선택한 우편 내용 + 첨부 보상 + [받기], 아래 = [모두 받기])
//
//   열 때마다 서버에서 우편 목록을 새로 불러온다. (관리자 / 쿠폰 / 랭킹 보상)
//     - 이미 있는 줄은 내용만 바꾸고, 새 우편은 줄을 새로 만들고, 없어진 우편의 줄은 지운다.
//       (매번 전부 지우고 다시 만들지 않음)
//     - 같은 우편은 절대 두 줄로 보이지 않는다. (MailService 가 우편마다 이름표 하나로 관리)
//     - 버튼을 연달아 눌러 팝업을 여닫으면, minRefreshInterval 초 안에는 방금 받은 목록을 그대로 쓴다.
//       (서버 호출 비용 절약. 0 으로 바꾸면 열 때마다 무조건 새로 불러옴)
//   안 읽은 우편에는 NEW 표시가 켜지고, 우편을 눌러 내용을 보면 NEW 가 꺼진다.
//   로비 우편 버튼의 ! 표시는 읽음과 상관없이, 보상을 받지 않은 우편이 하나라도 남아 있으면 항상 켜져 있다.
//
//  배치: Canvas > MailPopup (처음엔 꺼져 있음)
//        로비 UPpanel > MAIL 버튼이 이 오브젝트를 켜고, X_BT 가 끈다.
// ─────────────────────────────────────────────────────────────────────────────

public class MailboxUI : MonoBehaviour
{
    [Header("목록")]
    [SerializeField] private ScrollRect listScroll;          // 우편 목록 스크롤
    [SerializeField] private RectTransform listContent;      // 줄들이 들어가는 곳
    [SerializeField] private MailItemView itemTemplate;      // 줄 견본 (꺼져 있음)
    [SerializeField] private TMP_Text countText;             // 오른쪽 위 "우편 3개"
    [SerializeField] private GameObject emptyState;          // 우편이 하나도 없을 때 켜짐
    [SerializeField] private GameObject loadingState;        // 처음 불러오는 동안 켜짐

    [Header("선택한 우편 내용")]
    [SerializeField] private GameObject detailRoot;          // 오른쪽 내용 판 (우편이 없으면 꺼짐)
    [SerializeField] private TMP_Text detailTitle;
    [SerializeField] private TMP_Text detailInfo;            // 보낸 사람 · 날짜 · 남은 기간
    [SerializeField] private TMP_Text detailBody;
    [SerializeField] private ScrollRect bodyScroll;
    [SerializeField] private GameObject rewardRoot;          // "첨부 보상" 제목 + 보상 칸 (보상이 없으면 꺼짐)
    [SerializeField] private RectTransform rewardContent;    // 보상 칸이 들어가는 곳
    [SerializeField] private MailRewardSlot rewardSlotTemplate;   // 보상 칸 견본 (꺼져 있음)
    [SerializeField] private GameObject lockedNote;          // "업데이트 후 받을 수 있어요" (받을 수 없는 우편일 때 켜짐)
    [SerializeField] private Button claimButton;             // [받기]
    [SerializeField] private TMP_Text claimButtonText;

    [Header("아래")]
    [SerializeField] private Button claimAllButton;          // [모두 받기]
    [SerializeField] private GameObject toastRoot;           // 결과 안내 (잠깐 보였다가 사라짐)
    [SerializeField] private TMP_Text toastText;
    [SerializeField] private float toastSeconds = 2.5f;

    [Header("서버 호출 절약")]
    [Tooltip("이 시간(초) 안에 팝업을 다시 열면 서버에 다시 묻지 않고 방금 받은 목록을 쓴다. 0 = 열 때마다 새로 불러오기")]
    [SerializeField] private float minRefreshInterval = 5f;

    [Header("문구")]
    [SerializeField] private string countFormat = "우편 {0}개";
    [SerializeField] private string claimLabel = "받기";
    [SerializeField] private string confirmLabel = "확인";      // 보상이 없는 우편 (확인하면 사라짐)
    [SerializeField] private string loadFailMessage = "우편을 불러오지 못했어요. 잠시 후 다시 열어 주세요.";

    private readonly Dictionary<string, MailItemView> rows = new Dictionary<string, MailItemView>();
    private readonly List<MailRewardSlot> slotPool = new List<MailRewardSlot>();
    private string selectedKey;
    private int selectedIndex;
    private bool busy;
    private Coroutine toastRoutine;
    private bool initialized;

    private void Awake()
    {
        Init();
    }

    private void Init()
    {
        if (initialized) return;
        initialized = true;
        GameSettingsRuntime.Ensure();
        if (itemTemplate != null) itemTemplate.gameObject.SetActive(false);
        if (rewardSlotTemplate != null) rewardSlotTemplate.gameObject.SetActive(false);
        if (claimButton != null) claimButton.onClick.AddListener(OnClickClaim);
        if (claimAllButton != null) claimAllButton.onClick.AddListener(OnClickClaimAll);
    }

    private void OnEnable()
    {
        Init();
        MailService.MailsChanged += Rebuild;
        MailService.NewMailArrived += OnNewMailArrived;
        if (toastRoot != null) toastRoot.SetActive(false);
        if (listScroll != null) listScroll.verticalNormalizedPosition = 1f;

        bool recent = MailService.HasLoaded
                      && !MailService.HasPendingNew
                      && Time.unscaledTime - MailService.LastRefreshTime < minRefreshInterval;
        if (recent)
        {
            AfterRefresh(true);
        }
        else
        {
            Rebuild();   // 갖고 있던 목록을 먼저 보여 주고
            MailService.Refresh(AfterRefresh);   // 서버에서 새로 불러온다
        }
    }

    private void OnDisable()
    {
        MailService.MailsChanged -= Rebuild;
        MailService.NewMailArrived -= OnNewMailArrived;
        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastRoutine = null;
        if (toastRoot != null) toastRoot.SetActive(false);
    }

    private void OnNewMailArrived()
    {
        if (isActiveAndEnabled) MailService.Refresh(AfterRefresh);   // 팝업을 보고 있을 때 새 우편이 오면 바로 반영
    }

    private void AfterRefresh(bool ok)
    {
        if (this == null || !isActiveAndEnabled) return;
        if (ok) MailService.ClearPending();   // 서버 목록을 새로 받았으니 실시간 알림 대기 표시는 끄기 (남은 우편이 있으면 ! 는 계속 켜짐)
        Rebuild();
        if (!ok && MailService.Mails.Count == 0) ShowToast(loadFailMessage);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 목록 그리기 (바뀐 부분만)
    // ─────────────────────────────────────────────────────────────────────

    private void Rebuild()
    {
        if (this == null) return;
        IReadOnlyList<MailData> mails = MailService.Mails;

        // 1) 없어진 우편의 줄 지우기
        var alive = new HashSet<string>();
        foreach (MailData mail in mails) alive.Add(mail.Key);
        var remove = new List<string>();
        foreach (KeyValuePair<string, MailItemView> pair in rows)
            if (!alive.Contains(pair.Key)) remove.Add(pair.Key);
        foreach (string key in remove)
        {
            MailItemView view = rows[key];
            rows.Remove(key);
            if (view != null)
            {
                view.gameObject.SetActive(false);   // 같은 프레임에 목록에서 바로 빠지도록 먼저 끈다
                Destroy(view.gameObject);
            }
        }

        // 2) 선택 유지 (선택한 우편이 사라졌으면 같은 자리의 우편 선택)
        if (mails.Count == 0) selectedKey = null;
        else if (selectedKey == null || !alive.Contains(selectedKey))
            selectedKey = mails[Mathf.Clamp(selectedIndex, 0, mails.Count - 1)].Key;
        MailService.MarkSeen(FindMail(selectedKey));   // 내용이 보이는 우편은 읽음

        // 3) 있는 줄은 내용만 바꾸고, 새 우편은 줄 만들기 + 순서 맞추기
        int baseIndex = itemTemplate != null && itemTemplate.transform.parent == listContent ? 1 : 0;
        for (int i = 0; i < mails.Count; i++)
        {
            MailData mail = mails[i];
            MailItemView view;
            if (!rows.TryGetValue(mail.Key, out view) || view == null)
            {
                if (itemTemplate == null || listContent == null) break;
                view = Instantiate(itemTemplate, listContent);
                view.gameObject.SetActive(true);
                view.name = "Mail_" + i;
                rows[mail.Key] = view;
            }
            if (mail.Key == selectedKey) selectedIndex = i;
            view.Setup(mail, MailService.IsNew(mail), mail.Key == selectedKey, OnRowClicked);
            view.transform.SetSiblingIndex(baseIndex + i);
        }

        bool loading = MailService.IsRefreshing && mails.Count == 0;
        if (countText != null) countText.text = string.Format(countFormat, mails.Count);
        if (loadingState != null) loadingState.SetActive(loading);
        if (emptyState != null) emptyState.SetActive(!loading && mails.Count == 0);
        if (listScroll != null) listScroll.gameObject.SetActive(mails.Count > 0);

        ShowDetail(FindMail(selectedKey));
        RefreshButtons();
    }

    private void OnRowClicked(MailItemView view)
    {
        if (view == null || view.Mail == null) return;
        selectedKey = view.Key;
        MailService.MarkSeen(view.Mail);   // 열어 본 우편은 읽음 → NEW 끄기
        view.SetNew(false);
        foreach (KeyValuePair<string, MailItemView> pair in rows)
            if (pair.Value != null) pair.Value.SetSelected(pair.Key == selectedKey);

        IReadOnlyList<MailData> mails = MailService.Mails;
        for (int i = 0; i < mails.Count; i++)
            if (mails[i].Key == selectedKey) selectedIndex = i;

        ShowDetail(view.Mail);
        RefreshButtons();
    }

    private MailData FindMail(string key)
    {
        if (key == null) return null;
        foreach (MailData mail in MailService.Mails)
            if (mail.Key == key) return mail;
        return null;
    }

    private void ShowDetail(MailData mail)
    {
        if (detailRoot != null) detailRoot.SetActive(mail != null);
        if (mail == null) return;

        if (detailTitle != null) detailTitle.text = mail.title;
        if (detailInfo != null)
        {
            string date = mail.sentDate > DateTime.MinValue ? mail.sentDate.ToLocalTime().ToString("yyyy.MM.dd") : "";
            string remain = RemainText(mail.expirationDate);
            var parts = new List<string> { "보낸 사람: " + mail.sender };
            if (date.Length > 0) parts.Add(date);
            if (remain.Length > 0) parts.Add(remain);
            detailInfo.text = string.Join("   ", parts.ToArray());
        }
        if (detailBody != null) detailBody.text = mail.content;
        if (bodyScroll != null) bodyScroll.verticalNormalizedPosition = 1f;

        // 첨부 보상 칸 (있는 칸은 다시 쓰고, 모자라면 만들고, 남으면 끈다)
        bool hasReward = mail.rewards.Count > 0;
        if (rewardRoot != null) rewardRoot.SetActive(hasReward);
        for (int i = 0; i < mail.rewards.Count; i++)
        {
            if (i >= slotPool.Count)
            {
                if (rewardSlotTemplate == null || rewardContent == null) break;
                MailRewardSlot slot = Instantiate(rewardSlotTemplate, rewardContent);
                slot.name = "RewardSlot_" + i;
                slotPool.Add(slot);
            }
            slotPool[i].gameObject.SetActive(true);
            slotPool[i].Setup(mail.rewards[i]);
        }
        for (int i = mail.rewards.Count; i < slotPool.Count; i++) slotPool[i].gameObject.SetActive(false);

        if (lockedNote != null) lockedNote.SetActive(!mail.CanClaim);
        if (claimButtonText != null) claimButtonText.text = hasReward ? claimLabel : confirmLabel;
    }

    private void RefreshButtons()
    {
        MailData selected = FindMail(selectedKey);
        bool working = busy || MailService.IsClaiming;
        if (claimButton != null) claimButton.interactable = !working && selected != null && selected.CanClaim;

        bool any = false;
        foreach (MailData mail in MailService.Mails)
            if (mail.CanClaim) { any = true; break; }
        if (claimAllButton != null) claimAllButton.interactable = !working && any;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 받기
    // ─────────────────────────────────────────────────────────────────────

    private void OnClickClaim()
    {
        MailData mail = FindMail(selectedKey);
        if (mail == null || busy) return;
        busy = true;
        RefreshButtons();
        MailService.Claim(mail, (ok, message) =>
        {
            busy = false;
            if (this == null) return;
            RefreshButtons();
            if (!string.IsNullOrEmpty(message)) ShowToast(message);
        });
    }

    private void OnClickClaimAll()
    {
        if (busy) return;
        busy = true;
        RefreshButtons();
        MailService.ClaimAll((ok, message) =>
        {
            busy = false;
            if (this == null) return;
            RefreshButtons();
            if (!string.IsNullOrEmpty(message)) ShowToast(message);
        });
    }

    private void ShowToast(string message)
    {
        if (toastRoot == null || toastText == null || !isActiveAndEnabled) return;
        toastText.text = message;
        toastRoot.SetActive(true);
        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastRoutine = StartCoroutine(HideToastLater());
    }

    private IEnumerator HideToastLater()
    {
        yield return new WaitForSecondsRealtime(toastSeconds);
        if (toastRoot != null) toastRoot.SetActive(false);
        toastRoutine = null;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 줄 / 칸에서 같이 쓰는 표시 규칙
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>우편 종류 아이콘 (ItemIconDatabase 에서 바꿀 수 있음)</summary>
    public static Sprite TypeIcon(PostType type)
    {
        ItemIconDatabase db = ItemIconDatabase.Instance;
        if (db == null) return null;
        switch (type)
        {
            case PostType.Coupon: return db.couponMailIcon != null ? db.couponMailIcon : db.adminMailIcon;
            case PostType.Rank: return db.rankMailIcon != null ? db.rankMailIcon : db.adminMailIcon;
            default: return db.adminMailIcon;
        }
    }

    /// <summary>"6일 남음" / "5시간 남음" / "30분 남음" (기한이 없으면 빈 글자)</summary>
    public static string RemainText(DateTime expirationUtc)
    {
        if (expirationUtc == DateTime.MaxValue) return "";
        TimeSpan left = expirationUtc - DateTime.UtcNow;
        if (left.TotalDays >= 1) return (int)left.TotalDays + "일 남음";
        if (left.TotalHours >= 1) return (int)left.TotalHours + "시간 남음";
        return Mathf.Max(1, (int)left.TotalMinutes) + "분 남음";
    }

    /// <summary>보상 개수 글자 ("x1,000"). 캐릭터처럼 1개뿐인 것은 빈 글자.</summary>
    public static string CountText(MailReward reward)
    {
        if (reward == null) return "";
        if (reward.count <= 1 && reward.itemType != "GOLD" && reward.itemType != "JEM") return "";
        return "x" + reward.count.ToString("N0");
    }
}
