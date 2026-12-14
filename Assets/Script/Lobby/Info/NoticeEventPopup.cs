using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// NoticeEventPopup : 로비의 공지사항 · 이벤트 팝업
//
//   - 뒤끝 콘솔 > 공지사항 / 이벤트에 "공개"로 등록한 글을 불러와서 보여 준다.
//       공지사항 탭 : Backend.Notice.NoticeListV2  (글이 없으면 옛 방식 NoticeList 로 한 번 더 확인)
//       이벤트 탭   : Backend.Event.EventListV2    (글이 없으면 옛 방식 EventList 로 한 번 더 확인)
//       ※ 지금 뒤끝 콘솔(다국어 공지)에 쓴 글은 V2 로만 받아진다. 옛 NoticeList 는 [Legacy] 기능.
//       이미 끝난 이벤트는 빼고 보여 준다.
//   - 왼쪽 목록에서 글을 누르면 오른쪽에 제목 · 날짜 · 배너 이미지 · 내용 · [자세히 보기] 링크가 나온다.
//   - 처음 보는 글에는 NEW 표시 (본 글은 이 기기에 기억)
//   - 로비 상단 공지 버튼의 ! 표시 : 안 읽은 공지/이벤트가 있으면 켜진다. (AlarmBadge 가 HasUnread 를 보고 켬)
//       콘솔에서 새 공지/이벤트를 올리면 실시간 알림으로 서버에 묻지 않고 바로 켜진다.
//   - 자동 팝업 : 앱을 켜고 로비에 처음 들어왔을 때, 글이 하나라도 있으면 자동으로 열린다.
//                 [오늘 하루 보지 않기]를 체크하면 오늘은 자동으로 열리지 않는다. (상단 공지 아이콘으로는 언제든 열 수 있음)
//
//  배치: Notice_BG 에 붙인다. 탭 전환은 같은 오브젝트의 UITabGroup 이 한다.
//        안쪽 UI 는 이름으로 자동으로 찾는다.
//        (NoticeContent / EventContent 각각: ListScroll/.../Content/NoticeItemTemplate(TitleText, DateText, NewBadge),
//         DetailPanel(DetailTitle, DetailDate, Banner(BannerHint), BodyScroll/.../BodyText, Link_BT), 그리고 TodayHide_Toggle)
// ─────────────────────────────────────────────────────────────────────────────

public class NoticeEventPopup : MonoBehaviour
{
    [Header("탭 내용 (비워 두면 이름으로 자동 연결)")]
    [SerializeField] private GameObject noticeContent;     // 공지사항 탭 내용 (NoticeContent)
    [SerializeField] private GameObject eventContent;      // 이벤트 탭 내용 (EventContent)
    [SerializeField] private Toggle todayHideToggle;       // 오늘 하루 보지 않기

    [Header("설정")]
    [SerializeField] private int loadCount = 20;                           // 한 번에 불러올 글 수
    [SerializeField] private bool autoOpenOnFirstLobby = true;             // 앱 실행 후 첫 로비 진입 때 자동으로 열기
    [SerializeField] private float cacheSeconds = 300f;                    // 이 시간 안에는 다시 불러오지 않음
    [SerializeField] private string imageHost = "https://upload-console.thebackend.io";   // 뒤끝 이미지 주소 (안 되면 http 로 다시 시도)
    [SerializeField] private Color selectedItemColor = new Color(1f, 0.85f, 0.35f, 1f);

    [Header("문구")]
    [SerializeField] private string loadingText = "불러오는 중...";
    [SerializeField] private string emptyNoticeText = "등록된 공지사항이 없어요.";
    [SerializeField] private string emptyEventText = "진행 중인 이벤트가 없어요.";
    [SerializeField] private string failText = "불러오지 못했어요. 잠시 후 다시 열어 주세요.";
    [SerializeField] private string defaultLinkText = "자세히 보기";

    private const string HideDateKey = "TAA_NoticeHideDate";
    private const string ReadKey = "TAA_NoticeRead";

    // 글 하나
    private class Entry
    {
        public string InDate;
        public string Title;
        public string Body;
        public string DateText;
        public string ImageKey;
        public string LinkUrl;
        public string LinkName;
    }

    // 탭 하나의 화면 부품
    private class Tab
    {
        public bool IsEvent;
        public GameObject Root;
        public GameObject Template;
        public Color TemplateColor;
        public TMP_Text DetailTitle;
        public TMP_Text DetailDate;
        public Image Banner;
        public GameObject BannerHint;
        public RectTransform BodyScroll;
        public TMP_Text BodyText;
        public Button LinkButton;
        public TMP_Text LinkLabel;
        public Vector2 BodyPos;
        public Vector2 BodySize;
        public Vector2 BannerPos;
        public readonly List<GameObject> Items = new List<GameObject>();
        public Entry Selected;
    }

    // 앱이 켜져 있는 동안 기억하는 목록 (팝업을 다시 열 때 바로 보여 줌)
    private static List<Entry> notices;
    private static List<Entry> events;
    private static bool noticeFailed;
    private static bool eventFailed;
    private static float loadedAt = -9999f;
    private static bool loading;
    private static event Action ListsLoaded;
    private static bool autoOpenedThisRun;
    private static bool pendingNew;          // 실시간 알림으로 새 공지/이벤트가 왔다는 표시

    /// <summary>안 읽은 공지/이벤트 상태가 바뀌었을 때 (로비 공지 버튼의 ! 표시용)</summary>
    public static event Action UnreadChanged;

    /// <summary>안 읽은 공지/이벤트가 있는가</summary>
    public static bool HasUnread
    {
        get
        {
            if (pendingNew) return true;
            if (notices != null) foreach (var entry in notices) if (!IsRead(entry.InDate)) return true;
            if (events != null) foreach (var entry in events) if (!IsRead(entry.InDate)) return true;
            return false;
        }
    }

    /// <summary>
    /// 로비에 들어올 때 부른다 (AlarmBadge). 목록이 아직 없을 때만 불러온다.
    /// (자동 팝업이 이미 불러왔거나 불러오는 중이면 서버에 다시 묻지 않는다)
    /// </summary>
    public static void CheckOnLobbyEnter()
    {
        if (!IsLoggedIn()) return;
        LoadLists(false, RaiseUnread);
    }

    /// <summary>뒤끝 실시간 알림 "새 공지/이벤트" 때 부른다. 어느 스레드에서 불러도 된다.</summary>
    public static void NotifyNewPost()
    {
        GameSettingsRuntime.RunOnMainThread(() =>
        {
            pendingNew = true;
            loadedAt = -9999f;   // 다음에 팝업을 열면 서버에서 새로 불러오기
            RaiseUnread();
        });
    }

    private static void RaiseUnread()
    {
        UnreadChanged?.Invoke();
    }

    private Tab noticeTab;
    private Tab eventTab;
    private bool bound;
    private Coroutine imageRoutine;
    private readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();

    // ── 자동 팝업 (로비에 들어오면 확인) ────────────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallAutoOpen()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);   // 처음 열린 씬도 확인
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (autoOpenedThisRun) return;
        var popup = FindFirstObjectByType<NoticeEventPopup>(FindObjectsInactive.Include);
        if (popup == null || !popup.autoOpenOnFirstLobby) return;
        if (!IsLoggedIn()) return;

        autoOpenedThisRun = true;   // 앱 실행 후 한 번만
        if (IsHiddenToday()) return;

        LoadLists(false, () =>
        {
            if (popup == null) return;
            int count = (notices != null ? notices.Count : 0) + (events != null ? events.Count : 0);
            if (count > 0) popup.gameObject.SetActive(true);
        });
    }

    private static bool IsLoggedIn()
    {
        try { return Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate); }
        catch (Exception) { return false; }
    }

    private static string Today { get { return DateTime.Now.ToString("yyyyMMdd"); } }

    private static bool IsHiddenToday()
    {
        return PlayerPrefs.GetString(HideDateKey, string.Empty) == Today;
    }

    // ── 창 열기 / 닫기 ─────────────────────────────────────────────────────

    private void Awake()
    {
        Bind();
    }

    private void OnEnable()
    {
        Bind();
        if (todayHideToggle != null) todayHideToggle.SetIsOnWithoutNotify(IsHiddenToday());

        ListsLoaded += ShowLists;
        // 저장해 둔 목록이 비어 있거나 실패했으면(콘솔에 방금 글을 올렸을 수 있음) 열 때마다 다시 불러온다.
        bool hasAny = notices != null && events != null && notices.Count + events.Count > 0;
        bool fresh = hasAny && !noticeFailed && !eventFailed && Time.unscaledTime - loadedAt < cacheSeconds;
        if (fresh) ShowLists();
        else
        {
            ShowLoading(noticeTab);
            ShowLoading(eventTab);
            LoadLists(true, null);
        }
    }

    private void OnDisable()
    {
        ListsLoaded -= ShowLists;
        if (imageRoutine != null) { StopCoroutine(imageRoutine); imageRoutine = null; }
    }

    private void Bind()
    {
        if (bound) return;
        bound = true;

        if (noticeContent == null) { var t = LobbyUIUtil.FindDeep(transform, "NoticeContent"); if (t != null) noticeContent = t.gameObject; }
        if (eventContent == null) { var t = LobbyUIUtil.FindDeep(transform, "EventContent"); if (t != null) eventContent = t.gameObject; }
        if (todayHideToggle == null) todayHideToggle = LobbyUIUtil.Find<Toggle>(transform, "TodayHide_Toggle");

        noticeTab = BindTab(noticeContent, false);
        eventTab = BindTab(eventContent, true);

        if (todayHideToggle != null) todayHideToggle.onValueChanged.AddListener(OnTodayHideChanged);
    }

    private Tab BindTab(GameObject root, bool isEvent)
    {
        var tab = new Tab { IsEvent = isEvent, Root = root };
        if (root == null) return tab;
        Transform r = root.transform;

        Transform template = LobbyUIUtil.FindDeep(r, "NoticeItemTemplate");
        if (template != null)
        {
            tab.Template = template.gameObject;
            tab.Template.SetActive(false);
            var image = tab.Template.GetComponent<Image>();
            tab.TemplateColor = image != null ? image.color : Color.white;
        }

        tab.DetailTitle = LobbyUIUtil.Find<TMP_Text>(r, "DetailTitle");
        tab.DetailDate = LobbyUIUtil.Find<TMP_Text>(r, "DetailDate");
        tab.Banner = LobbyUIUtil.Find<Image>(r, "Banner");
        Transform hint = LobbyUIUtil.FindDeep(r, "BannerHint");
        tab.BannerHint = hint != null ? hint.gameObject : null;
        Transform bodyScroll = LobbyUIUtil.FindDeep(r, "BodyScroll");
        tab.BodyScroll = bodyScroll as RectTransform;
        tab.BodyText = LobbyUIUtil.Find<TMP_Text>(r, "BodyText");
        tab.LinkButton = LobbyUIUtil.Find<Button>(r, "Link_BT");
        tab.LinkLabel = tab.LinkButton != null ? tab.LinkButton.GetComponentInChildren<TMP_Text>(true) : null;

        if (tab.BodyScroll != null) { tab.BodyPos = tab.BodyScroll.anchoredPosition; tab.BodySize = tab.BodyScroll.sizeDelta; }
        if (tab.Banner != null) tab.BannerPos = tab.Banner.rectTransform.anchoredPosition;
        if (tab.LinkButton != null) tab.LinkButton.onClick.AddListener(() => OpenLink(tab));
        return tab;
    }

    private void OnTodayHideChanged(bool on)
    {
        if (on) PlayerPrefs.SetString(HideDateKey, Today);
        else PlayerPrefs.DeleteKey(HideDateKey);
        PlayerPrefs.Save();
    }

    // ── 불러오기 ───────────────────────────────────────────────────────────

    private static void LoadLists(bool force, Action done)
    {
        if (done != null) ListsLoaded += OneShot(done);
        if (loading) return;
        if (!force && notices != null && events != null)
        {
            ListsLoaded?.Invoke();
            return;
        }

        loading = true;
        int waiting = 2;
        Action finishOne = () =>
        {
            waiting--;
            if (waiting > 0) return;
            loading = false;
            loadedAt = Time.unscaledTime;
            if (!noticeFailed || !eventFailed) pendingNew = false;   // 새 글은 이제 목록에 NEW 로 들어 있음
            ListsLoaded?.Invoke();
            RaiseUnread();
        };

        GameSettingsRuntime.Ensure();
        int count = 20;
        var popup = FindFirstObjectByType<NoticeEventPopup>(FindObjectsInactive.Include);
        if (popup != null) count = Mathf.Clamp(popup.loadCount, 1, 50);

        // 공지사항 : V2 → (없으면) 옛 방식
        Backend.Notice.NoticeListV2(count, v2 => GameSettingsRuntime.RunOnMainThread(() =>
        {
            List<Entry> list = Receive(v2, false, "공지사항 V2");
            if (list != null && list.Count > 0)
            {
                notices = list;
                noticeFailed = false;
                finishOne();
                return;
            }

            Backend.Notice.NoticeList(count, v1 => GameSettingsRuntime.RunOnMainThread(() =>
            {
                List<Entry> legacy = Receive(v1, false, "공지사항 (옛 방식)");
                notices = legacy ?? list ?? new List<Entry>();
                noticeFailed = legacy == null && list == null;   // 두 번 다 실패했을 때만 "불러오지 못했어요"
                finishOne();
            }));
        }));

        // 이벤트 : V2 → (없으면) 옛 방식
        Backend.Event.EventListV2(count, v2 => GameSettingsRuntime.RunOnMainThread(() =>
        {
            List<Entry> list = Receive(v2, true, "이벤트 V2");
            if (list != null && list.Count > 0)
            {
                events = list;
                eventFailed = false;
                finishOne();
                return;
            }

            Backend.Event.EventList(count, v1 => GameSettingsRuntime.RunOnMainThread(() =>
            {
                List<Entry> legacy = Receive(v1, true, "이벤트 (옛 방식)");
                events = legacy ?? list ?? new List<Entry>();
                eventFailed = legacy == null && list == null;
                finishOne();
            }));
        }));
    }

    // 응답 하나 처리: 성공이면 글 목록, 실패면 null (콘솔 로그에 이유를 남김)
    private static List<Entry> Receive(BackendReturnObject bro, bool isEvent, string label)
    {
        if (bro == null || !bro.IsSuccess())
        {
            Debug.LogWarning("[NoticeEventPopup] " + label + " 불러오기 실패: " + bro);
            return null;
        }
        List<Entry> list = ParseRows(bro, isEvent);
        Debug.Log("[NoticeEventPopup] " + label + " : " + list.Count + "개");
        return list;
    }

    // 한 번만 실행되고 스스로 빠지는 알림
    private static Action OneShot(Action action)
    {
        Action wrapper = null;
        wrapper = () =>
        {
            ListsLoaded -= wrapper;
            action();
        };
        return wrapper;
    }

    // 뒤끝 응답 → 글 목록
    //  공지 : title, content, postingDate, imageKey, linkUrl, linkButtonName, inDate
    //  이벤트 : title(또는 eventTitle), content, contentImageKey, popUpImageKey, startDate, endDate, linkUrl, linkButtonName, inDate
    //          (새 형식은 content 안에 title/content/이미지/링크가 들어 있음 → 둘 다 읽는다)
    private static List<Entry> ParseRows(BackendReturnObject bro, bool isEvent)
    {
        var list = new List<Entry>();
        try
        {
            JsonData json = bro.GetReturnValuetoJSON();
            JsonData rows = json != null && json.IsObject && json.ContainsKey("rows") ? Unwrap(json["rows"]) : null;
            for (int i = 0; rows != null && rows.IsArray && i < rows.Count; i++)
            {
                JsonData row = Unwrap(rows[i]);
                if (row == null || !row.IsObject) continue;

                // 비공개(isPublic = n)로 표시된 글은 혹시 섞여 와도 보여 주지 않는다
                string isPublic = Read(row, "isPublic");
                if (string.Equals(isPublic, "n", StringComparison.OrdinalIgnoreCase) || string.Equals(isPublic, "false", StringComparison.OrdinalIgnoreCase)) continue;

                // V2 는 제목/내용/이미지/링크가 content 안에 들어 있다
                JsonData content = row.ContainsKey("content") ? Unwrap(row["content"]) : null;
                JsonData inner = content != null && content.IsObject ? content : null;

                var entry = new Entry
                {
                    InDate = First(Read(row, "inDate"), Read(row, "uuid")),
                    Title = First(Read(inner, "title"), Read(row, "title"), Read(row, "noticeTitle"), Read(row, "eventTitle")),
                    Body = First(Read(inner, "content"), inner == null ? Read(row, "content") : null),
                    ImageKey = isEvent
                        ? First(Read(inner, "contentImageKey"), Read(row, "contentImageKey"), Read(inner, "popUpImageKey"), Read(row, "popUpImageKey"))
                        : First(Read(inner, "imageKey"), Read(row, "imageKey")),
                    LinkUrl = First(Read(inner, "linkUrl"), Read(row, "linkUrl")),
                    LinkName = First(Read(inner, "linkButtonName"), Read(row, "linkButtonName")),
                };

                if (isEvent)
                {
                    DateTime start, end;
                    bool hasStart = TryParseDate(First(Read(row, "startDate"), Read(inner, "startDate")), out start);
                    string endText = First(Read(row, "endDate"), Read(inner, "endDate"));
                    bool hasEnd = TryParseDate(endText, out end);
                    if (hasEnd && endText.Length <= 10) end = end.Date.AddDays(1).AddSeconds(-1);   // 날짜만 있으면 그날 끝까지
                    if (hasEnd && end < DateTime.Now) continue;   // 끝난 이벤트는 빼기
                    if (hasStart && hasEnd) entry.DateText = start.ToString("yyyy.MM.dd") + " ~ " + end.ToString("yyyy.MM.dd");
                    else entry.DateText = FormatDate(First(Read(row, "postingDate"), Read(row, "startDate")));
                }
                else
                {
                    entry.DateText = FormatDate(Read(row, "postingDate"));
                }

                if (string.IsNullOrEmpty(entry.Title)) entry.Title = isEvent ? "이벤트" : "공지사항";
                list.Add(entry);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[NoticeEventPopup] 글 목록을 읽지 못했어요: " + exception.Message);
        }
        return list;
    }

    private static string Read(JsonData obj, string key)
    {
        if (obj == null || !obj.IsObject || !obj.ContainsKey(key) || obj[key] == null) return null;
        JsonData value = Unwrap(obj[key]);
        if (value == null || value.IsObject || value.IsArray) return null;
        string text = value.ToString();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    // 뒤끝 형식 {"S":"글자"}, {"N":"1"}, {"M":{...}}, {"L":[...]}, {"BOOL":true} 를 풀어서 안의 값만 꺼낸다
    private static JsonData Unwrap(JsonData value)
    {
        for (int guard = 0; guard < 4 && value != null && value.IsObject && value.Count == 1; guard++)
        {
            if (value.ContainsKey("S")) value = value["S"];
            else if (value.ContainsKey("N")) value = value["N"];
            else if (value.ContainsKey("M")) value = value["M"];
            else if (value.ContainsKey("L")) value = value["L"];
            else if (value.ContainsKey("BOOL")) value = value["BOOL"];
            else break;
        }
        return value;
    }

    private static string First(params string[] values)
    {
        foreach (string value in values) if (!string.IsNullOrEmpty(value)) return value;
        return null;
    }

    private static bool TryParseDate(string text, out DateTime time)
    {
        time = default(DateTime);
        if (string.IsNullOrEmpty(text)) return false;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out time)) return false;
        time = time.ToLocalTime();
        return true;
    }

    private static string FormatDate(string text)
    {
        DateTime time;
        return TryParseDate(text, out time) ? time.ToString("yyyy.MM.dd") : (text ?? string.Empty);
    }

    // ── 화면 그리기 ────────────────────────────────────────────────────────

    private void ShowLoading(Tab tab)
    {
        if (tab == null) return;
        ClearItems(tab);
        ShowDetail(tab, null, loadingText);
    }

    private void ShowLists()
    {
        if (this == null || !isActiveAndEnabled) return;
        Fill(noticeTab, notices, noticeFailed ? failText : emptyNoticeText);
        Fill(eventTab, events, eventFailed ? failText : emptyEventText);
    }

    private void Fill(Tab tab, List<Entry> entries, string emptyText)
    {
        if (tab == null || tab.Template == null) return;
        ClearItems(tab);

        Transform parent = tab.Template.transform.parent;
        if (entries != null)
        {
            foreach (var entry in entries)
            {
                GameObject item = LobbyUIUtil.Spawn(tab.Template, parent);
                if (item == null) continue;
                tab.Items.Add(item);
                LobbyUIUtil.SetText(item.transform, "TitleText", entry.Title);
                LobbyUIUtil.SetText(item.transform, "DateText", entry.DateText ?? string.Empty);
                LobbyUIUtil.SetActive(item.transform, "NewBadge", !IsRead(entry.InDate));

                var button = item.GetComponent<Button>();
                if (button == null) button = item.AddComponent<Button>();
                Entry captured = entry;   // 람다 안에서 쓸 글을 따로 저장
                button.onClick.AddListener(() => Select(tab, captured));
            }
        }

        if (entries == null || entries.Count == 0) ShowDetail(tab, null, emptyText);
        else Select(tab, entries[0]);
    }

    private void ClearItems(Tab tab)
    {
        foreach (var item in tab.Items) if (item != null) { item.SetActive(false); Destroy(item); }
        tab.Items.Clear();
        tab.Selected = null;
    }

    private void Select(Tab tab, Entry entry)
    {
        tab.Selected = entry;
        MarkRead(entry.InDate);

        // 고른 줄 강조 + NEW 지우기
        var list = tab.IsEvent ? events : notices;
        for (int i = 0; i < tab.Items.Count; i++)
        {
            bool selected = list != null && i < list.Count && list[i] == entry;
            var image = tab.Items[i].GetComponent<Image>();
            if (image != null) image.color = selected ? selectedItemColor : tab.TemplateColor;
            if (selected) LobbyUIUtil.SetActive(tab.Items[i].transform, "NewBadge", false);
        }

        ShowDetail(tab, entry, null);
    }

    private void ShowDetail(Tab tab, Entry entry, string message)
    {
        if (tab == null) return;

        if (tab.DetailTitle != null) tab.DetailTitle.text = entry != null ? entry.Title : (message ?? string.Empty);
        if (tab.DetailDate != null) tab.DetailDate.text = entry != null ? (entry.DateText ?? string.Empty) : string.Empty;
        SetBody(tab, entry != null ? (entry.Body ?? string.Empty) : string.Empty);

        bool hasLink = entry != null && !string.IsNullOrEmpty(entry.LinkUrl);
        if (tab.LinkButton != null) tab.LinkButton.gameObject.SetActive(hasLink);
        if (hasLink && tab.LinkLabel != null) tab.LinkLabel.text = string.IsNullOrEmpty(entry.LinkName) ? defaultLinkText : entry.LinkName;

        ShowBanner(tab, entry != null ? entry.ImageKey : null);
    }

    // 내용 길이에 맞춰 글 상자 높이를 늘린다 (스크롤로 읽을 수 있게)
    private void SetBody(Tab tab, string text)
    {
        if (tab.BodyText == null) return;
        tab.BodyText.text = text;
        RectTransform rt = tab.BodyText.rectTransform;
        float width = rt.rect.width > 1f ? rt.rect.width : rt.sizeDelta.x;
        float height = Mathf.Max(1f, tab.BodyText.GetPreferredValues(text, width, 0f).y);
        rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        var content = rt.parent as RectTransform;
        if (content != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, 0f);   // 맨 위부터
        }
    }

    // 배너 이미지: 있으면 받아서 보여 주고, 없으면 배너 칸을 숨기고 내용 칸을 위로 늘린다.
    private void ShowBanner(Tab tab, string imageKey)
    {
        if (tab.Banner == null) return;
        if (imageRoutine != null) { StopCoroutine(imageRoutine); imageRoutine = null; }

        bool hasImage = !string.IsNullOrEmpty(imageKey);
        tab.Banner.gameObject.SetActive(hasImage);
        if (tab.BodyScroll != null)
        {
            if (hasImage)
            {
                tab.BodyScroll.anchoredPosition = tab.BodyPos;
                tab.BodyScroll.sizeDelta = tab.BodySize;
            }
            else
            {
                float gain = tab.BannerPos.y - tab.BodyPos.y;   // 배너가 차지하던 높이만큼 위로
                tab.BodyScroll.anchoredPosition = new Vector2(tab.BodyPos.x, tab.BannerPos.y);
                tab.BodyScroll.sizeDelta = new Vector2(tab.BodySize.x, tab.BodySize.y + Mathf.Max(0f, gain));
            }
        }
        if (!hasImage) return;

        Sprite cached;
        if (spriteCache.TryGetValue(imageKey, out cached))
        {
            SetBannerSprite(tab, cached);
            return;
        }

        SetBannerSprite(tab, null);
        if (isActiveAndEnabled) imageRoutine = StartCoroutine(Co_LoadBanner(tab, imageKey));
    }

    private void SetBannerSprite(Tab tab, Sprite sprite)
    {
        tab.Banner.sprite = sprite;
        tab.Banner.color = sprite != null ? Color.white : new Color(0.12f, 0.14f, 0.2f, 1f);
        tab.Banner.preserveAspect = true;
        if (tab.BannerHint != null) tab.BannerHint.SetActive(sprite == null);
        if (sprite == null && tab.BannerHint != null)
        {
            var hint = tab.BannerHint.GetComponent<TMP_Text>();
            if (hint != null) hint.text = loadingText;
        }
    }

    private IEnumerator Co_LoadBanner(Tab tab, string imageKey)
    {
        string path = imageKey.StartsWith("/") ? imageKey : "/" + imageKey;
        string[] urls = imageKey.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? new[] { imageKey }
            : new[] { imageHost.TrimEnd('/') + path, imageHost.Replace("https://", "http://").TrimEnd('/') + path };

        foreach (string url in urls)
        {
            using (var request = UnityWebRequestTexture.GetTexture(url))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success) continue;

                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                if (texture == null) continue;
                var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                spriteCache[imageKey] = sprite;
                if (tab.Selected != null && tab.Selected.ImageKey == imageKey) SetBannerSprite(tab, sprite);
                imageRoutine = null;
                yield break;
            }
        }

        // 못 받았으면 배너 칸에 안내만
        if (tab.BannerHint != null)
        {
            tab.BannerHint.SetActive(true);
            var hint = tab.BannerHint.GetComponent<TMP_Text>();
            if (hint != null) hint.text = "이미지를 불러오지 못했어요.";
        }
        imageRoutine = null;
    }

    private void OpenLink(Tab tab)
    {
        if (tab == null || tab.Selected == null || string.IsNullOrEmpty(tab.Selected.LinkUrl)) return;
        Application.OpenURL(tab.Selected.LinkUrl);
    }

    // ── 읽음 표시 (NEW) ────────────────────────────────────────────────────

    private static HashSet<string> readSet;

    private static HashSet<string> ReadSet
    {
        get
        {
            if (readSet == null)
                readSet = new HashSet<string>(PlayerPrefs.GetString(ReadKey, string.Empty).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
            return readSet;
        }
    }

    private static bool IsRead(string inDate)
    {
        return string.IsNullOrEmpty(inDate) || ReadSet.Contains(inDate);
    }

    private static void MarkRead(string inDate)
    {
        if (string.IsNullOrEmpty(inDate) || !ReadSet.Add(inDate)) return;
        // 너무 길어지지 않게 최근 100개만 기억
        var all = new List<string>(ReadSet);
        if (all.Count > 100) all.RemoveRange(0, all.Count - 100);
        PlayerPrefs.SetString(ReadKey, string.Join("|", all));
        PlayerPrefs.Save();
        RaiseUnread();
    }
}
