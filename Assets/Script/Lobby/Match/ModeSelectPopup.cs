using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ─────────────────────────────────────────────────────────────────────────────
// ModeSelectPopup : 로비의 [모드/맵 선택] 버튼 + 모드 선택 창
//
//  1) 로비의 모드 버튼(ModeSelection)을 누르면 모드 선택 창이 열린다.
//  2) 창 안의 세로로 긴 버튼 [랭크] [클래식] [아케이드] 중 하나를 누르면
//     - 로비 모드 버튼의 글자(Mode_Type) 가 RANK / CLASSIC / ARCADE 로 바뀌고
//     - 아랫줄 설명(Mode_TEXT)과 일러스트도 그 모드 것으로 바뀐다.
//  3) 매칭 시작(PlayBT)을 누르면 BACKEND_MATCH 가 Mode_Type 글자를 읽어서
//     그 모드의 매치 카드로 매칭한다. → 고른 모드대로 매칭 종류가 바뀜
//  4) 고른 모드는 기기에 저장해 두고, 다음에 로비에 들어오면 그대로 보여 준다.
//  5) 각 모드 버튼 오른쪽 위 [?] 버튼을 누르면 모드 설명 창이 열린다.
//     - 이 플레이 방식으로 매칭되면 어떤 모드가 랜덤으로 나오는지 (Included Modes 목록)
//     - 플레이 방식은 어떤지 (Play Style Description 글)
//     설명 내용은 인스펙터의 Modes 목록에서 바로 고칠 수 있습니다.
//  ※ 매칭 중에는 모드를 바꿀 수 없다. (매칭을 먼저 취소해야 함)
//
//  배치: 로비의 ModeSelection 오브젝트 (항상 켜져 있는 오브젝트여야 처음 모드가 적용됨)
// ─────────────────────────────────────────────────────────────────────────────
public class ModeSelectPopup : MonoBehaviour
{
    // 설명 창에 보일 "랜덤으로 나오는 모드" 한 줄
    [System.Serializable]
    public class IncludedMode
    {
        public string modeName;              // 예: 팀 데스매치
        public string playerInfo;            // 예: 4 vs 4 · 10분
        [TextArea(2, 5)] public string rule; // 간단한 규칙 설명
    }

    [System.Serializable]
    public class ModeEntry
    {
        [Tooltip("BACKEND_MATCH 가 읽는 글자. CLASSIC / ARCADE / RANK 중 하나 (철자 정확히!)")]
        public string modeKey = "CLASSIC";
        public string displayName;           // 창 안 버튼에 보일 이름 (예: 클래식)
        public string subtitle;              // 로비 모드 버튼 아랫줄 글자 (예: 팀데스매치)
        public Sprite illustration;          // 모드 일러스트 (로비 버튼 + 창 안 버튼에 같이 쓰임)
        public Button selectButton;          // 창 안의 세로로 긴 버튼
        public Image buttonIllustration;     // 창 안 버튼의 일러스트 Image
        public GameObject selectedMark;      // "선택됨" 표시

        [Header("? 버튼 / 설명 창 내용")]
        public Button infoButton;                                          // 버튼 오른쪽 위 [?] 버튼
        public List<IncludedMode> includedModes = new List<IncludedMode>(); // 매칭 시 랜덤으로 나오는 모드
        [TextArea(4, 12)] public string playStyleDescription;              // 플레이 방식 설명
    }

    [Header("로비의 모드/맵 선택 버튼")]
    [SerializeField] private Button openButton;          // 누르면 창이 열릴 버튼 (Mode_Info)
    [SerializeField] private TMP_Text modeTypeText;      // Mode_Type (BACKEND_MATCH 가 읽는 글자)
    [SerializeField] private TMP_Text modeSubText;       // Mode_TEXT
    [SerializeField] private Image lobbyIllustration;    // 로비 모드 버튼 안 일러스트

    [Header("모드 선택 창")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private TMP_Text noticeText;        // 매칭 중 안내 문구
    [SerializeField] private List<ModeEntry> modes = new List<ModeEntry>();
    [SerializeField] private string defaultModeKey = "CLASSIC";

    [Header("모드 설명 창 ([?] 버튼)")]
    [SerializeField] private GameObject infoPopupRoot;          // 설명 창 전체 (어두운 배경 포함)
    [SerializeField] private TMP_Text infoTitleText;            // 모드 이름 (예: 랭크)
    [SerializeField] private TMP_Text infoKeyText;              // 영문 이름 (예: RANK)
    [SerializeField] private Image infoIllustration;            // 왼쪽 일러스트
    [SerializeField] private ScrollRect infoScroll;             // 설명 스크롤
    [SerializeField] private Transform infoModeListContent;     // 모드 줄이 쌓일 곳
    [SerializeField] private GameObject infoModeItemTemplate;   // 모드 한 줄 견본 (꺼져 있음)
    [SerializeField] private TMP_Text infoPlayStyleText;        // 플레이 방식 설명 글
    [SerializeField] private string playerInfoColor = "#E7AE57"; // 인원/시간 글자색

    private const string SavedModeKey = "TAA_SelectedMatchMode";   // 기기에 저장할 때 쓰는 이름

    public string CurrentModeKey { get; private set; }

    private void Awake()
    {
        if (openButton != null) openButton.onClick.AddListener(Open);

        foreach (ModeEntry mode in modes)
        {
            string key = mode.modeKey;   // 람다 안에서 쓸 값을 따로 저장
            if (mode.selectButton != null) mode.selectButton.onClick.AddListener(() => OnClickMode(key));
            if (mode.infoButton != null) mode.infoButton.onClick.AddListener(() => OpenInfo(key));
        }
    }

    private void Start()
    {
        // 창 안 버튼들에 일러스트 넣기
        foreach (ModeEntry mode in modes)
        {
            if (mode.buttonIllustration == null || mode.illustration == null) continue;
            mode.buttonIllustration.sprite = mode.illustration;
            LobbyUIUtil.FitEnvelope(mode.buttonIllustration);
        }

        // 지난번에 고른 모드 불러오기 (없으면 기본 모드)
        string saved = PlayerPrefs.GetString(SavedModeKey, defaultModeKey);
        if (FindMode(saved) == null) saved = defaultModeKey;
        ApplyMode(saved, false);
    }

    // 로비 모드 버튼 → 창 열기
    public void Open()
    {
        if (popupRoot == null) return;
        popupRoot.SetActive(true);
        if (noticeText != null) noticeText.text = IsMatchBusy() ? "매칭 중에는 모드를 바꿀 수 없어요." : string.Empty;
        RefreshSelectedMarks();
    }

    public void Close()
    {
        if (popupRoot != null) popupRoot.SetActive(false);
    }

    // 창 안의 모드 버튼을 눌렀을 때
    public void OnClickMode(string modeKey)
    {
        if (IsMatchBusy())
        {
            if (noticeText != null) noticeText.text = "매칭 중에는 모드를 바꿀 수 없어요.\n매칭을 먼저 취소해 주세요.";
            return;
        }

        ApplyMode(modeKey, true);
        Close();
    }

    // [?] 버튼 → 이 플레이 방식의 설명 창 열기
    public void OpenInfo(string modeKey)
    {
        ModeEntry mode = FindMode(modeKey);
        if (mode == null || infoPopupRoot == null) return;

        infoPopupRoot.SetActive(true);
        if (infoTitleText != null) infoTitleText.text = mode.displayName;
        if (infoKeyText != null) infoKeyText.text = mode.modeKey.ToUpperInvariant();
        if (infoIllustration != null && mode.illustration != null)
        {
            infoIllustration.sprite = mode.illustration;
            LobbyUIUtil.FitEnvelope(infoIllustration);
        }

        // 랜덤으로 나오는 모드 목록 : 견본 한 줄을 모드 수만큼 복제
        if (infoModeItemTemplate != null) infoModeItemTemplate.SetActive(false);
        LobbyUIUtil.ClearSpawned(infoModeListContent, infoModeItemTemplate);
        foreach (IncludedMode included in mode.includedModes)
        {
            GameObject row = LobbyUIUtil.Spawn(infoModeItemTemplate, infoModeListContent);
            if (row == null) break;
            LobbyUIUtil.SetText(row.transform, "NameText", $"<b>{included.modeName}</b>   <color={playerInfoColor}>{included.playerInfo}</color>");
            LobbyUIUtil.SetText(row.transform, "RuleText", included.rule);
        }

        if (infoPlayStyleText != null) infoPlayStyleText.text = mode.playStyleDescription;

        // 스크롤을 맨 위로
        if (infoScroll != null)
        {
            Canvas.ForceUpdateCanvases();
            infoScroll.StopMovement();
            infoScroll.verticalNormalizedPosition = 1f;
        }
    }

    public void CloseInfo()
    {
        if (infoPopupRoot != null) infoPopupRoot.SetActive(false);
    }

    // 매칭을 찾는 중이거나 게임에 들어가는 중인지
    private bool IsMatchBusy()
    {
        BACKEND_MATCH match = BACKEND_MATCH.Instance;
        return match != null && (match.IsMatchSearchActive || match.IsEnteringGame);
    }

    private ModeEntry FindMode(string modeKey)
    {
        foreach (ModeEntry mode in modes)
            if (string.Equals(mode.modeKey, modeKey, System.StringComparison.OrdinalIgnoreCase)) return mode;
        return null;
    }

    private void ApplyMode(string modeKey, bool save)
    {
        ModeEntry mode = FindMode(modeKey);
        if (mode == null) return;

        CurrentModeKey = mode.modeKey;
        if (modeTypeText != null) modeTypeText.text = mode.modeKey.ToUpperInvariant();   // BACKEND_MATCH 가 이 글자를 읽음
        if (modeSubText != null) modeSubText.text = mode.subtitle;
        if (lobbyIllustration != null && mode.illustration != null)
        {
            lobbyIllustration.sprite = mode.illustration;
            lobbyIllustration.enabled = true;
            LobbyUIUtil.FitEnvelope(lobbyIllustration);
        }

        if (save)
        {
            PlayerPrefs.SetString(SavedModeKey, mode.modeKey);
            PlayerPrefs.Save();
        }

        RefreshSelectedMarks();
    }

    private void RefreshSelectedMarks()
    {
        foreach (ModeEntry mode in modes)
            if (mode.selectedMark != null) mode.selectedMark.SetActive(mode.modeKey == CurrentModeKey);
    }
}
