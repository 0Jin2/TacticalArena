using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// CustomerCenterPopup : 고객센터 (1:1 문의) 창  ─ 설정 > 계정 > 고객센터 [문의]
//
//   [문의하기] 탭 : 문의 유형 고르기 → 제목 / 내용 쓰기 → [보내기]
//                  보낸 문의는 뒤끝 콘솔 > 1:1 문의 에 바로 올라갑니다. (Backend.Question.SendQuestion)
//   [내 문의] 탭  : 내가 보낸 문의 목록과 운영팀 답변 보기 (콘솔에서 답변을 달면 여기에 보임)
//
//   창은 로비 씬(LobbyPage)의 Canvas > CustomerCenterPopup 오브젝트입니다. (로비에서만 사용, 게임 중 설정에는 없음)
//   디자인을 바꾸려면 로비 씬에서 그 오브젝트를 고치면 됩니다. (오브젝트 이름은 바꿔도 되고, 인스펙터 연결만 유지)
//
//   서버 호출 아끼기
//     - 문의 목록은 [내 문의] 탭을 열 때만 불러오고, listReloadSeconds 초 동안은 다시 묻지 않는다.
//       (문의를 새로 보냈으면 다음에 탭을 열 때 새로 불러온다)
//     - 콘솔의 기본 문의 양식은 앱을 켠 뒤 한 번만 불러온다.
//
//  열기 : CustomerCenterPopup.Open()   (SettingsPopupBinder 의 고객센터 버튼이 부름)
// ─────────────────────────────────────────────────────────────────────────────

public class CustomerCenterPopup : MonoBehaviour
{
    [Serializable]
    public class TypeEntry
    {
        public QuestionType type;   // 뒤끝 문의 유형
        public string label;        // 버튼에 보일 이름
    }

    private class Entry
    {
        public string inDate;
        public string title;
        public string content;
        public string answer;
        public string type;
        public DateTime date;
        public bool Answered { get { return !string.IsNullOrEmpty(answer); } }
    }

    [Header("공통")]
    [SerializeField] private Button closeButton;             // 오른쪽 위 X
    [SerializeField] private UITabGroup tabGroup;            // 0 = 문의하기, 1 = 내 문의
    [SerializeField] private GameObject toastRoot;           // 결과 안내 (잠깐 보였다가 사라짐)
    [SerializeField] private TMP_Text toastText;
    [SerializeField] private float toastSeconds = 2.5f;

    [Header("문의하기 - 문의 유형")]
    [SerializeField] private RectTransform typeContainer;    // 유형 버튼이 들어가는 곳
    [SerializeField] private Button typeChipTemplate;        // 유형 버튼 견본 (꺼져 있음. 안에 "Text", "Selected" 오브젝트)
    [SerializeField] private Color chipTextColor = new Color(0.086f, 0.106f, 0.161f, 1f);
    [SerializeField] private Color chipSelectedTextColor = new Color(1f, 0.85f, 0.4f, 1f);
    [SerializeField] private List<TypeEntry> types = new List<TypeEntry>
    {
        new TypeEntry { type = QuestionType.Account, label = "계정" },
        new TypeEntry { type = QuestionType.Payment, label = "결제" },
        new TypeEntry { type = QuestionType.Restore, label = "복구" },
        new TypeEntry { type = QuestionType.GameQuestion, label = "게임 문의" },
        new TypeEntry { type = QuestionType.Bug, label = "버그 제보" },
        new TypeEntry { type = QuestionType.Report, label = "신고" },
        new TypeEntry { type = QuestionType.SetupOrExecute, label = "설치·실행" },
        new TypeEntry { type = QuestionType.Event, label = "이벤트" },
        new TypeEntry { type = QuestionType.Suggestions, label = "건의 사항" },
        new TypeEntry { type = QuestionType.Etc, label = "기타" },
    };

    [Header("문의하기 - 제목 / 내용")]
    [SerializeField] private TMP_InputField titleInput;
    [SerializeField] private TMP_Text titleCountText;        // "0/40"
    [SerializeField] private int titleMaxLength = 40;
    [SerializeField] private TMP_InputField contentInput;
    [SerializeField] private TMP_Text contentCountText;      // "0/1000"
    [SerializeField] private int contentMaxLength = 1000;
    [SerializeField] private Button sendButton;
    [SerializeField] private TMP_Text sendButtonText;
    [Tooltip("뒤끝 콘솔 > 1:1 문의 > 기본 문의 양식이 있으면 내용 칸에 미리 채운다")]
    [SerializeField] private bool useConsoleForm = true;

    [Header("내 문의 - 목록")]
    [SerializeField] private ScrollRect listScroll;
    [SerializeField] private RectTransform listContent;
    [SerializeField] private CustomerCenterRow rowTemplate;  // 줄 견본 (꺼져 있음)
    [SerializeField] private Button loadMoreButton;          // 문의가 10개보다 많을 때 [더 보기]
    [SerializeField] private GameObject emptyState;          // 문의가 없을 때
    [SerializeField] private GameObject loadingState;        // 불러오는 중
    [SerializeField] private string waitingLabel = "답변 대기";
    [SerializeField] private string answeredLabel = "답변 완료";
    [SerializeField] private Color waitingColor = new Color(0.62f, 0.66f, 0.72f, 1f);
    [SerializeField] private Color answeredColor = new Color(0.45f, 0.85f, 0.5f, 1f);
    [Tooltip("이 시간(초) 안에 [내 문의]를 다시 열면 서버에 묻지 않고 방금 받은 목록을 보여 준다")]
    [SerializeField] private float listReloadSeconds = 60f;

    [Header("내 문의 - 내용")]
    [SerializeField] private GameObject detailRoot;
    [SerializeField] private TMP_Text detailTitle;
    [SerializeField] private TMP_Text detailInfo;            // 유형 · 날짜 · 답변 상태
    [SerializeField] private TMP_Text questionText;          // 내가 쓴 내용
    [SerializeField] private TMP_Text answerText;            // 운영팀 답변
    [SerializeField] private ScrollRect bodyScroll;
    [SerializeField] private string noAnswerText = "아직 답변이 없어요.\n운영팀이 답변을 달면 여기에서 확인할 수 있어요.";

    private static CustomerCenterPopup current;

    // 목록 저장 (창을 닫았다 열어도 유지, 계정이 바뀌면 비움)
    private static readonly List<Entry> cachedList = new List<Entry>();
    private static string cachedFirstKey;
    private static string cachedOwner;
    private static float cachedAt = -9999f;
    private static bool listDirty = true;
    private static string consoleForm;
    private static bool formRequested;

    private readonly List<Button> chips = new List<Button>();
    private readonly List<CustomerCenterRow> rows = new List<CustomerCenterRow>();
    private int selectedTypeIndex = -1;
    private string selectedKey;
    private bool sending;
    private bool loadingList;
    private Coroutine toastRoutine;
    private bool initialized;

    // ─────────────────────────────────────────────────────────────────────
    // 열기 / 닫기
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>고객센터 창을 연다 (로비 씬에 있는 창). 이 씬에 창이 없으면 false.</summary>
    public static bool Open()
    {
        GameSettingsRuntime.Ensure();
        if (current == null) current = FindFirstObjectByType<CustomerCenterPopup>(FindObjectsInactive.Include);
        if (current == null) return false;
        current.gameObject.SetActive(true);
        return true;
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    private void Awake()
    {
        Init();
    }

    private void Init()
    {
        if (initialized) return;
        initialized = true;

        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (sendButton != null) sendButton.onClick.AddListener(OnClickSend);
        if (loadMoreButton != null) loadMoreButton.onClick.AddListener(OnClickLoadMore);
        if (tabGroup != null) tabGroup.onTabChanged.AddListener(OnTabChanged);
        if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);

        if (titleInput != null)
        {
            titleInput.characterLimit = titleMaxLength;
            titleInput.onValueChanged.AddListener(_ => UpdateCounters());
        }
        if (contentInput != null)
        {
            contentInput.characterLimit = contentMaxLength;
            contentInput.lineType = TMP_InputField.LineType.MultiLineNewline;
            contentInput.onValueChanged.AddListener(_ => UpdateCounters());
        }

        BuildTypeChips();
        UpdateCounters();
    }

    private void OnEnable()
    {
        Init();
        if (toastRoot != null) toastRoot.SetActive(false);
        CheckOwner();
        SetSending(false);

        if (!LoggedIn)
        {
            ShowToast("로그인 후 문의할 수 있어요.");
            if (sendButton != null) sendButton.interactable = false;
            return;
        }
        LoadConsoleForm();
    }

    private void OnDisable()
    {
        if (toastRoutine != null) StopCoroutine(toastRoutine);
        toastRoutine = null;
    }

    private void OnTabChanged(int index)
    {
        if (index == 1) LoadList(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 문의하기
    // ─────────────────────────────────────────────────────────────────────

    private void BuildTypeChips()
    {
        if (typeChipTemplate == null || typeContainer == null) return;
        typeChipTemplate.gameObject.SetActive(false);
        for (int i = 0; i < types.Count; i++)
        {
            int index = i;
            Button chip = Instantiate(typeChipTemplate, typeContainer);
            chip.name = "Type_" + types[i].type;
            chip.gameObject.SetActive(true);
            TMP_Text label = chip.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = types[i].label;
            chip.onClick.AddListener(() => SelectType(index));
            chips.Add(chip);
        }
        RefreshChips();
    }

    private void SelectType(int index)
    {
        selectedTypeIndex = index;
        RefreshChips();
    }

    private void RefreshChips()
    {
        for (int i = 0; i < chips.Count; i++)
        {
            bool on = i == selectedTypeIndex;
            Transform mark = chips[i].transform.Find("Selected");
            if (mark != null) mark.gameObject.SetActive(on);
            TMP_Text label = chips[i].GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.color = on ? chipSelectedTextColor : chipTextColor;
        }
    }

    private void UpdateCounters()
    {
        if (titleCountText != null && titleInput != null)
            titleCountText.text = titleInput.text.Length + "/" + titleMaxLength;
        if (contentCountText != null && contentInput != null)
            contentCountText.text = contentInput.text.Length + "/" + contentMaxLength;
    }

    /// <summary>콘솔 > 1:1 문의 > 기본 문의 양식 (있으면 내용 칸에 미리 채움). 앱 실행 중 한 번만 불러온다.</summary>
    private void LoadConsoleForm()
    {
        if (!useConsoleForm) return;
        if (formRequested)
        {
            FillForm();
            return;
        }
        formRequested = true;
        Backend.Question.GetDefaultQuestionForm(bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (bro != null && bro.IsSuccess())
            {
                JsonData json = SafeJson(bro);
                consoleForm = Str(json, "form");
            }
            if (this != null) FillForm();
        }));
    }

    private void FillForm()
    {
        if (string.IsNullOrEmpty(consoleForm) || contentInput == null) return;
        if (string.IsNullOrEmpty(contentInput.text)) contentInput.text = consoleForm;
    }

    private void OnClickSend()
    {
        if (sending) return;
        if (!LoggedIn)
        {
            ShowToast("로그인 후 문의할 수 있어요.");
            return;
        }

        string title = titleInput != null ? titleInput.text.Trim() : "";
        string content = contentInput != null ? contentInput.text.Trim() : "";

        if (selectedTypeIndex < 0 || selectedTypeIndex >= types.Count) { ShowToast("문의 유형을 골라 주세요."); return; }
        if (title.Length < 2) { ShowToast("제목을 2글자 이상 적어 주세요."); return; }
        if (content.Length < 5 || (!string.IsNullOrEmpty(consoleForm) && content == consoleForm.Trim()))
        {
            ShowToast("문의 내용을 자세히 적어 주세요.");
            return;
        }

        QuestionType type = types[selectedTypeIndex].type;
        SetSending(true);
        Backend.Question.SendQuestion(type, title, content, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null) return;
            SetSending(false);
            if (bro != null && bro.IsSuccess())
            {
                listDirty = true;   // 다음에 [내 문의]를 열면 새로 불러오기
                if (titleInput != null) titleInput.text = "";
                if (contentInput != null) contentInput.text = "";
                FillForm();
                selectedTypeIndex = -1;
                RefreshChips();
                UpdateCounters();
                ShowToast("문의가 접수됐어요!\n답변은 [내 문의] 탭에서 확인할 수 있어요.");
            }
            else
            {
                Debug.LogWarning("[고객센터] 문의 보내기 실패: " + bro);
                ShowToast("문의를 보내지 못했어요. 잠시 후 다시 시도해 주세요." + ErrorCode(bro));
            }
        }));
    }

    private void SetSending(bool on)
    {
        sending = on;
        if (sendButton != null) sendButton.interactable = !on && LoggedIn;
        if (sendButtonText != null) sendButtonText.text = on ? "보내는 중..." : "보내기";
    }

    // ─────────────────────────────────────────────────────────────────────
    // 내 문의
    // ─────────────────────────────────────────────────────────────────────

    private void LoadList(bool force)
    {
        if (loadingList) return;
        CheckOwner();
        bool fresh = !listDirty && Time.unscaledTime - cachedAt < listReloadSeconds;
        if (!force && fresh)
        {
            RenderList();
            return;
        }
        if (!LoggedIn)
        {
            RenderList();
            return;
        }

        loadingList = true;
        if (cachedList.Count == 0 && loadingState != null) loadingState.SetActive(true);
        if (emptyState != null) emptyState.SetActive(false);

        Backend.Question.GetQuestionList(bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            loadingList = false;
            if (bro != null && bro.IsSuccess())
            {
                cachedList.Clear();
                AddRows(bro);
                cachedFirstKey = SafeFirstKey(bro);
                cachedAt = Time.unscaledTime;
                listDirty = false;
            }
            else
            {
                Debug.LogWarning("[고객센터] 문의 목록 불러오기 실패: " + bro);
                if (this != null && isActiveAndEnabled) ShowToast("문의 내역을 불러오지 못했어요." + ErrorCode(bro));
            }
            if (this != null) RenderList();
        }));
    }

    private void OnClickLoadMore()
    {
        if (loadingList || string.IsNullOrEmpty(cachedFirstKey)) return;
        loadingList = true;
        if (loadMoreButton != null) loadMoreButton.interactable = false;

        Backend.Question.GetQuestionList(cachedFirstKey, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            loadingList = false;
            if (loadMoreButton != null) loadMoreButton.interactable = true;
            if (bro != null && bro.IsSuccess())
            {
                AddRows(bro);
                string next = SafeFirstKey(bro);
                cachedFirstKey = next == cachedFirstKey ? null : next;   // 같은 키가 또 오면 끝으로 본다
            }
            else
            {
                Debug.LogWarning("[고객센터] 문의 목록 더 불러오기 실패: " + bro);
                if (this != null && isActiveAndEnabled) ShowToast("문의 내역을 더 불러오지 못했어요." + ErrorCode(bro));
            }
            if (this != null) RenderList();
        }));
    }

    private static void AddRows(BackendReturnObject bro)
    {
        JsonData rowsJson = null;
        try { rowsJson = bro.Rows(); }
        catch (Exception) { }
        if (rowsJson == null || !rowsJson.IsArray) return;

        var seen = new HashSet<string>();
        foreach (Entry e in cachedList) seen.Add(e.inDate);
        for (int i = 0; i < rowsJson.Count; i++)
        {
            JsonData row = rowsJson[i];
            string inDate = Str(row, "inDate");
            if (string.IsNullOrEmpty(inDate) || seen.Contains(inDate)) continue;   // 같은 문의는 한 번만
            seen.Add(inDate);
            var entry = new Entry
            {
                inDate = inDate,
                title = Str(row, "title") ?? "(제목 없음)",
                content = Str(row, "content") ?? "",
                answer = Str(row, "answer"),
                type = Str(row, "type") ?? Str(row, "questionType") ?? "",
                date = ParseDate(inDate),
            };
            cachedList.Add(entry);
        }
        cachedList.Sort((a, b) => b.date.CompareTo(a.date));
    }

    private void RenderList()
    {
        if (loadingState != null) loadingState.SetActive(false);
        bool empty = cachedList.Count == 0;
        if (emptyState != null) emptyState.SetActive(empty);
        if (listScroll != null) listScroll.gameObject.SetActive(!empty);

        if (selectedKey == null || cachedList.Find(e => e.inDate == selectedKey) == null)
            selectedKey = empty ? null : cachedList[0].inDate;

        // 있는 줄은 다시 쓰고, 모자라면 만들고, 남으면 끈다
        int baseIndex = rowTemplate != null && rowTemplate.transform.parent == listContent ? 1 : 0;
        for (int i = 0; i < cachedList.Count; i++)
        {
            if (i >= rows.Count)
            {
                if (rowTemplate == null || listContent == null) break;
                CustomerCenterRow row = Instantiate(rowTemplate, listContent);
                row.name = "Question_" + i;
                rows.Add(row);
            }
            Entry e = cachedList[i];
            CustomerCenterRow view = rows[i];
            view.gameObject.SetActive(true);
            view.transform.SetSiblingIndex(baseIndex + i);
            view.Setup(e.inDate, e.title, e.date.ToLocalTime().ToString("yyyy.MM.dd"),
                       e.Answered ? answeredLabel : waitingLabel, e.Answered ? answeredColor : waitingColor,
                       e.inDate == selectedKey, OnRowClicked);
        }
        for (int i = cachedList.Count; i < rows.Count; i++) rows[i].gameObject.SetActive(false);

        if (loadMoreButton != null)
        {
            loadMoreButton.gameObject.SetActive(!empty && !string.IsNullOrEmpty(cachedFirstKey));
            loadMoreButton.transform.SetAsLastSibling();
        }

        ShowDetail(cachedList.Find(e => e.inDate == selectedKey));
    }

    private void OnRowClicked(CustomerCenterRow view)
    {
        selectedKey = view.Key;
        foreach (CustomerCenterRow row in rows) row.SetSelected(row.Key == selectedKey && row.gameObject.activeSelf);
        ShowDetail(cachedList.Find(e => e.inDate == selectedKey));
    }

    private void ShowDetail(Entry e)
    {
        if (detailRoot != null) detailRoot.SetActive(e != null);
        if (e == null) return;

        if (detailTitle != null) detailTitle.text = e.title;
        if (detailInfo != null)
            detailInfo.text = TypeLabel(e.type) + "   " + e.date.ToLocalTime().ToString("yyyy.MM.dd HH:mm") + "   " + (e.Answered ? answeredLabel : waitingLabel);
        if (questionText != null) questionText.text = e.content;
        if (answerText != null)
        {
            answerText.text = e.Answered ? e.answer : noAnswerText;
            answerText.color = e.Answered ? Color.white : waitingColor;
        }
        if (bodyScroll != null) bodyScroll.verticalNormalizedPosition = 1f;
    }

    private string TypeLabel(string type)
    {
        foreach (TypeEntry t in types)
            if (string.Equals(t.type.ToString(), type, StringComparison.OrdinalIgnoreCase)) return t.label;
        return string.IsNullOrEmpty(type) ? "문의" : type;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 도우미
    // ─────────────────────────────────────────────────────────────────────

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

    private static bool LoggedIn
    {
        get
        {
            try { return Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate); }
            catch (Exception) { return false; }
        }
    }

    /// <summary>계정이 바뀌면 예전 계정의 문의 목록을 비운다</summary>
    private static void CheckOwner()
    {
        string user = null;
        try { user = LoggedIn ? Backend.UserInDate : null; }
        catch (Exception) { }
        if (user == cachedOwner) return;
        cachedOwner = user;
        cachedList.Clear();
        cachedFirstKey = null;
        cachedAt = -9999f;
        listDirty = true;
    }

    private static string ErrorCode(BackendReturnObject bro)
    {
        if (bro == null) return "";
        string code = bro.GetStatusCode();
        return string.IsNullOrEmpty(code) ? "" : "\n(오류 " + code + ")";
    }

    private static string SafeFirstKey(BackendReturnObject bro)
    {
        try { return bro.FirstKeystring(); }
        catch (Exception) { return null; }
    }

    private static JsonData SafeJson(BackendReturnObject bro)
    {
        try { return bro.GetReturnValuetoJSON(); }
        catch (Exception) { return null; }
    }

    /// <summary>값 읽기 ({"S":"글자"} 처럼 한 번 더 싸여 있어도 꺼내 준다)</summary>
    private static string Str(JsonData obj, string key)
    {
        if (obj == null || !obj.IsObject || !obj.ContainsKey(key) || obj[key] == null) return null;
        JsonData value = obj[key];
        if (value.IsObject)
        {
            foreach (string k in new[] { "S", "N", "BOOL" })
                if (value.ContainsKey(k) && value[k] != null) return value[k].ToString();
            return null;
        }
        string text = value.ToString();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static DateTime ParseDate(string text)
    {
        DateTime date;
        if (!string.IsNullOrEmpty(text) &&
            DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out date))
            return date;
        return DateTime.UtcNow;
    }
}
