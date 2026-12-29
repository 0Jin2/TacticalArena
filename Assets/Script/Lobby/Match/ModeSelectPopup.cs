using System;
using System.Collections.Generic;
using System.Globalization;
using BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// ModeSelectPopup : 로비의 [모드] 버튼 + 모드 선택 페이지
//
//  화면 구성 (모바일 슈팅 게임에서 흔한 "왼쪽 세로 탭 / 오른쪽 미리보기 + 모드·맵" 구조)
//   - 왼쪽   : 플레이 방식 아이콘 버튼 3개 (아이콘 + 아래 글자)  [랭크] [클래식] [아케이드]
//   - 오른쪽 : 큰 미리보기(맵 그림 + 맵 이름 + 영문 이름 + 인원/시간/규격 + 맵 설명)
//             → [모드] 아이콘 버튼 줄 (아이콘 + 아래 글자) → [맵] 카드 줄 → [선택 완료]
//   - 미리보기 오른쪽 위 [?] : 그 플레이 방식의 자세한 설명
//   - 창 오른쪽 위 [훈련장] : 기존 훈련장 확인 창을 연다
//
//  플레이 방식별 규칙 (인스펙터 Categories 에서 바꿀 수 있음)
//   - 랭크     : 팀 데스매치 · 폭탄 설치 / 모드와 맵이 랜덤 (고를 수 없음 = Random Only)
//   - 클래식   : 팀 데스매치 · 폭탄 설치 / 모드와 맵을 직접 고르거나 랜덤
//   - 아케이드 : 폴 · 깃발 탈취          / 모드와 맵을 직접 고르거나 랜덤
//   ※ 모드가 랜덤이면 맵 고르는 줄이 사라지고 "모드가 랜덤으로 선택되었습니다." 안내가 나온다.
//
//  랭크 화면 (Categories 에서 Show Rank Panel 을 켠 플레이 방식 = 랭크)
//   - 미리보기 · 모드 줄 · 맵 줄 대신 큰 그림 + [매칭되는 모드] + [시즌 시작일 · 몇 달 뒤 종료] + 설명 글
//   - 아래 : 내 티어(아이콘 · 이름 · 점수) + 다음 티어까지 점수 게이지
//   - 시즌 정보 : 인스펙터 [랭크 시즌] (시즌 이름 / 시작일 yyyy-MM-dd / 기간(개월) / 설명)
//   - 티어 표 : 인스펙터 Tiers (이름 / 최소 점수 / 아이콘 / 색) — 기획서 기준 브론즈~루비
//   - 내 점수 : 뒤끝 UserInfo 테이블의 rankPoint 칸을 읽는다. 아직 값이 없으면 시작 점수(1,000점)로 보여 준다.
//     ※ 랭크 경기 후 점수를 저장하는 기능은 아직 없음 (랭크 결과 작업 때 rankPoint 에 저장하면 여기 그대로 보임)
//
//  [선택 완료]를 눌러야 적용된다. (X 로 닫으면 바뀌지 않음)
//   → 로비 모드 버튼의 Mode_Type 글자가 RANK / CLASSIC / ARCADE 로 바뀌고 (BACKEND_MATCH 가 이 글자로 매칭)
//     아랫줄(Mode_TEXT)에 "팀 데스매치 · 폐제철소" 처럼 고른 모드와 맵이 보인다.
//   → 고른 내용은 기기에 저장되어 다음에 로비에 들어와도 그대로 보인다.
//  ※ 매칭 중에는 바꿀 수 없다. (매칭을 먼저 취소해야 함)
//
//  ※ 지금 매칭은 아직 플레이 방식(RANK/CLASSIC/ARCADE) 단위로만 잡힌다.
//    고른 모드/맵을 실제 매칭에 쓰려면 매칭 쪽 작업이 필요하다. (SelectedGameModeId / SelectedMapId / GetCandidateScenes 사용)
//
//  모드 · 맵 데이터 : 인스펙터의 Game Modes 목록
//   (모드 이름/영문/인원·시간/규칙/그림 + 맵 목록[맵 ID, 이름, 영문, 씬 이름, 그림, 규격, 설명, 강조색])
//   맵 내용은 맵 컨셉 & 레벨 디자인 기획서(클래식 · 아케이드)를 따른다.
//  배치: 로비의 ModeSelection 오브젝트 (항상 켜져 있어야 처음 모드가 적용됨)
// ─────────────────────────────────────────────────────────────────────────────
public class ModeSelectPopup : MonoBehaviour
{
    [Serializable]
    public class MapEntry
    {
        [Tooltip("맵 구분 ID (예: TDM-A). 저장/선택에 쓰이므로 겹치면 안 됨")]
        public string mapId = "TDM-A";
        public string mapName = "폐제철소";        // 카드 / 미리보기 이름
        public string englishName = "FOUNDRY";     // 영문 이름
        [Tooltip("실제 씬 파일 이름. 아직 씬이 없으면 비워 두세요")]
        public string sceneName;
        public Sprite thumbnail;                    // 맵 컨셉 그림
        public string sizeInfo = "64×28칸 · 좌우 대칭";   // 규격
        [TextArea(2, 4)] public string description; // 맵 한 줄 설명
        public Color accentColor = new Color(1f, 0.7f, 0.28f, 1f);   // 영문 이름 색 (맵 팔레트 강조색)
    }

    [Serializable]
    public class GameModeEntry
    {
        [Tooltip("모드 구분 이름 (TDM / BOMB / CTF / FALL)")]
        public string modeId = "TDM";
        public string displayName = "팀 데스매치";       // 카드에 보일 이름
        public string englishName = "TEAM DEATHMATCH";   // 영문 이름
        public string playerInfo = "4 vs 4 · 10분";      // 인원 / 시간
        [TextArea(2, 5)] public string rule;              // 규칙 설명
        public Sprite thumbnail;                          // 모드 미리보기 그림 (맵을 안 골랐을 때)
        public Sprite icon;                               // 모드 버튼 아이콘
        public List<MapEntry> maps = new List<MapEntry>();
    }

    [Serializable]
    public class CategoryEntry
    {
        [Tooltip("BACKEND_MATCH 가 읽는 글자. CLASSIC / ARCADE / RANK 중 하나 (철자 정확히!)")]
        public string modeKey = "CLASSIC";
        public string displayName = "클래식";      // 카드 / 미리보기 왼쪽 위 표시
        public string subtitle;                     // 카드 아랫줄 (예: 팀 데스매치 · 폭탄 설치)
        public string tagline;                      // 미리보기 왼쪽 위 한 줄 설명
        public Sprite illustration;                 // 미리보기 + 로비 모드 버튼 일러스트
        public Sprite icon;                         // 왼쪽 플레이 방식 버튼 아이콘
        [Tooltip("켜면 모드와 맵을 고를 수 없고 항상 랜덤 (랭크)")]
        public bool randomOnly;
        [Tooltip("이 플레이 방식에 들어가는 모드 (Game Modes 의 Mode Id)")]
        public List<string> gameModeIds = new List<string>();
        [TextArea(4, 12)] public string playStyleDescription;   // [?] 설명
        [Tooltip("켜면 모드 · 맵 줄 대신 랭크 화면(시즌 정보 + 내 티어)을 보여 줌 (랭크)")]
        public bool showRankPanel;
    }

    [Serializable]
    public class TierEntry
    {
        public string tierName = "브론즈";
        [Tooltip("이 점수 이상이면 이 티어 (위에서부터 낮은 티어 순서로 적기)")]
        public int minPoint;
        public Sprite icon;
        public Color color = Color.white;   // 티어 이름 · 게이지 색
    }

    [Header("로비의 모드 버튼")]
    [SerializeField] private Button openButton;          // 누르면 페이지가 열림 (Mode_Info)
    [SerializeField] private TMP_Text modeTypeText;      // Mode_Type (BACKEND_MATCH 가 읽는 글자)
    [SerializeField] private TMP_Text modeSubText;       // Mode_TEXT (고른 모드 · 맵)
    [SerializeField] private Image lobbyIllustration;    // 로비 모드 버튼 안 일러스트

    [Header("모드 선택 페이지")]
    [SerializeField] private GameObject pageRoot;        // 페이지 전체 (처음엔 꺼져 있음)
    [SerializeField] private Image backdropImage;        // 페이지 뒤 배경 그림 (고른 맵/모드)
    [SerializeField] private Button closeButton;         // X (적용하지 않고 닫기)
    [SerializeField] private Button confirmButton;       // [선택 완료]
    [SerializeField] private TMP_Text noticeText;        // 매칭 중 안내 문구

    [Header("왼쪽 : 플레이 방식 버튼 (아이콘 + 아래 글자)")]
    [SerializeField] private Transform categoryContainer;
    [SerializeField] private Button categoryTemplate;    // 버튼 견본 (꺼져 있음). 자식 : Icon / Label / SelectedMark

    [Header("오른쪽 위 : 미리보기")]
    [SerializeField] private Image bannerImage;          // 큰 그림 (마스크 안)
    [SerializeField] private TMP_Text categoryChipText;  // 왼쪽 위 작은 표시 (예: 클래식)
    [SerializeField] private TMP_Text categoryTaglineText;
    [SerializeField] private TMP_Text bannerTitleText;   // 맵 이름 / 모드 이름 / 랜덤
    [SerializeField] private TMP_Text bannerEnglishText; // 영문 이름
    [SerializeField] private TMP_Text bannerInfoText;    // 인원 · 시간 · 규격
    [SerializeField] private TMP_Text bannerDescText;    // 맵 설명 / 모드 규칙
    [SerializeField] private Button infoButton;          // [?]

    [Header("모드 버튼 줄 (아이콘 + 아래 글자)")]
    [SerializeField] private Transform modeContainer;
    [SerializeField] private Button modeCardTemplate;    // 버튼 견본 (꺼져 있음). 자식 : Icon / Label / SelectedMark / Dim
    [SerializeField] private Sprite randomIcon;          // [랜덤] 버튼 아이콘
    [SerializeField] private TMP_Text modeHintText;

    [Header("맵 카드 줄 (모드가 랜덤이면 통째로 숨김)")]
    [SerializeField] private GameObject mapSectionRoot;
    [SerializeField] private Transform mapContainer;
    [SerializeField] private Button mapCardTemplate;     // 카드 견본 (꺼져 있음)
    [SerializeField] private TMP_Text mapHintText;

    [Header("모드가 랜덤일 때 맵 자리에 보이는 안내")]
    [SerializeField] private GameObject randomNoticeRoot;
    [SerializeField] private TMP_Text randomNoticeText;
    [SerializeField] private TMP_Text randomNoticeSubText;
    [SerializeField] private string randomNoticeMessage = "모드가 랜덤으로 선택되었습니다.";

    [Header("랭크 화면 (Show Rank Panel 을 켠 플레이 방식일 때)")]
    [SerializeField] private GameObject rankViewRoot;          // 랭크 화면 전체
    [SerializeField] private GameObject[] normalViewObjects;   // 랭크 화면일 때 숨길 것 (미리보기 · 모드 글자 · 모드 줄)
    [SerializeField] private Image rankBannerImage;            // 큰 그림
    [SerializeField] private TMP_Text rankChipText;            // 왼쪽 위 작은 표시 (랭크)
    [SerializeField] private TMP_Text rankTaglineText;
    [SerializeField] private Transform rankModeContainer;      // 매칭되는 모드 (아이콘 + 이름)
    [SerializeField] private GameObject rankModeChipTemplate;  // 견본 (꺼져 있음). 자식 : Icon / Label
    [SerializeField] private TMP_Text rankSeasonText;          // 시즌 시작일 · 기간 · 종료일
    [SerializeField] private TMP_Text rankDescText;            // 설명 글
    [SerializeField] private Image tierIconImage;              // 내 티어 아이콘
    [SerializeField] private TMP_Text tierNameText;            // 내 티어 이름
    [SerializeField] private TMP_Text tierPointText;           // 내 점수
    [SerializeField] private Image tierGaugeFill;              // 점수 게이지 (Image Type = Filled)
    [SerializeField] private TMP_Text tierGaugeText;           // 1,000 / 1,500
    [SerializeField] private TMP_Text tierNextText;            // 다음 티어 실버까지 500점

    [Header("랭크 시즌")]
    [SerializeField] private string seasonName = "시즌 1";
    [Tooltip("시즌 시작일 (yyyy-MM-dd 형식, 예: 2027-01-01)")]
    [SerializeField] private string seasonStartDate = "2027-01-01";
    [SerializeField] private int seasonLengthMonths = 2;      // 시작하고 몇 달 뒤 종료
    [TextArea(3, 8)] [SerializeField] private string rankDescription;

    [Header("랭크 티어 / 점수")]
    [SerializeField] private List<TierEntry> tiers = new List<TierEntry>();
    [SerializeField] private int rankStartPoint = 1000;               // 점수가 아직 없을 때 (시즌 시작 점수)

    [Header("자세히 보기 ([?])")]
    [SerializeField] private GameObject detailRoot;
    [SerializeField] private TMP_Text detailTitleText;
    [SerializeField] private TMP_Text detailBodyText;
    [SerializeField] private Button detailCloseButton;

    [Header("데이터")]
    [SerializeField] private List<GameModeEntry> gameModes = new List<GameModeEntry>();
    [SerializeField] private List<CategoryEntry> categories = new List<CategoryEntry>();
    [SerializeField] private string defaultModeKey = "CLASSIC";
    [SerializeField] private string randomLabel = "랜덤";
    [SerializeField] private string randomMapLabel = "랜덤 맵";
    [SerializeField] private Color defaultAccentColor = new Color(1f, 0.82f, 0.3f, 1f);   // 영문 이름 기본 색
    [SerializeField] private Color cardSubColor = new Color(0.8f, 0.82f, 0.87f, 1f);      // 카드 아랫줄 기본 색
    [SerializeField] private Color tileLabelColor = new Color(0.8f, 0.82f, 0.87f, 1f);    // 아이콘 버튼 글자 색
    [SerializeField] private Color tileSelectedLabelColor = new Color(1f, 0.82f, 0.3f, 1f); // 고른 아이콘 버튼 글자 색

    private const string SavedModeKey = "TAA_SelectedMatchMode";   // 고른 플레이 방식 (예전과 같은 이름)
    private const string SavedPrefix = "TAA_ModeSel_";               // + RANK_Mode / RANK_Map ...

    public static ModeSelectPopup Instance { get; private set; }

    /// <summary>적용된 플레이 방식 (RANK / CLASSIC / ARCADE)</summary>
    public string CurrentModeKey { get; private set; }

    /// <summary>적용된 모드 (TDM / BOMB / CTF / FALL). 빈 글자 = 랜덤</summary>
    public string SelectedGameModeId { get { return LoadMode(CurrentModeKey); } }

    /// <summary>적용된 맵 ID (예: TDM-A). 빈 글자 = 랜덤</summary>
    public string SelectedMapId { get { return LoadMap(CurrentModeKey); } }

    // 페이지에서 보고 있는 (아직 적용 전) 선택
    private string viewKey;
    private string pendingMode;
    private string pendingMap;
    private bool categoriesBuilt;

    // 내 랭크 점수 (페이지를 열 때마다 서버에서 다시 읽음)
    private int rankPoint;
    private bool rankPointLoaded;
    private bool rankPointLoading;

    private void Awake()
    {
        Instance = this;
        if (openButton != null) openButton.onClick.AddListener(Open);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (confirmButton != null) confirmButton.onClick.AddListener(Confirm);
        if (infoButton != null) infoButton.onClick.AddListener(OpenDetail);
        if (detailCloseButton != null) detailCloseButton.onClick.AddListener(CloseDetail);

        if (categoryTemplate != null) categoryTemplate.gameObject.SetActive(false);
        if (modeCardTemplate != null) modeCardTemplate.gameObject.SetActive(false);
        if (mapCardTemplate != null) mapCardTemplate.gameObject.SetActive(false);
        if (detailRoot != null) detailRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        string saved = PlayerPrefs.GetString(SavedModeKey, defaultModeKey);
        if (FindCategory(saved) == null) saved = defaultModeKey;
        ApplyToLobby(saved);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 열기 / 닫기 / 적용
    // ─────────────────────────────────────────────────────────────────────

    public void Open()
    {
        if (pageRoot == null) return;
        if (IsPartyMember()) { LobbyToast.Show(MemberNotice, noticeText); return; }
        pageRoot.SetActive(true);
        if (detailRoot != null) detailRoot.SetActive(false);
        if (noticeText != null) noticeText.text = IsMatchBusy() ? "매칭 중에는 모드를 바꿀 수 없어요." : string.Empty;
        rankPointLoaded = false;   // 경기 후 바뀌었을 수 있으니 열 때마다 다시 읽기
        BuildCategories();
        SelectCategory(string.IsNullOrEmpty(CurrentModeKey) ? defaultModeKey : CurrentModeKey);
    }

    public void Close()
    {
        if (pageRoot != null) pageRoot.SetActive(false);
    }

    // [선택 완료]
    public void Confirm()
    {
        if (IsMatchBusy())
        {
            if (noticeText != null) noticeText.text = "매칭 중에는 모드를 바꿀 수 없어요. 매칭을 먼저 취소해 주세요.";
            return;
        }
        if (IsPartyMember()) { LobbyToast.Show(MemberNotice, noticeText); Close(); return; }
        CategoryEntry category = FindCategory(viewKey);
        if (category == null) return;

        string entryProblem = MatchEntryRule.Check(category.modeKey);   // 파티 인원, 랭크 조건
        if (entryProblem != null)
        {
            if (noticeText != null) noticeText.text = entryProblem;
            return;
        }

        PlayerPrefs.SetString(SavedModeKey, category.modeKey);
        PlayerPrefs.SetString(SavedPrefix + category.modeKey + "_Mode", category.randomOnly ? "" : pendingMode ?? "");
        PlayerPrefs.SetString(SavedPrefix + category.modeKey + "_Map", category.randomOnly ? "" : pendingMap ?? "");
        PlayerPrefs.Save();

        ApplyToLobby(category.modeKey);
        Close();
    }

    // 로비 모드 버튼에 적용된 선택을 보여 준다
    private void ApplyToLobby(string modeKey)
    {
        CategoryEntry category = FindCategory(modeKey);
        if (category == null) return;

        CurrentModeKey = category.modeKey;
        if (modeTypeText != null) modeTypeText.text = category.modeKey.ToUpperInvariant();   // BACKEND_MATCH 가 이 글자를 읽음
        if (modeSubText != null) modeSubText.text = SummaryText(category, LoadMode(category.modeKey), LoadMap(category.modeKey));
        if (lobbyIllustration != null && category.illustration != null)
        {
            lobbyIllustration.sprite = category.illustration;
            lobbyIllustration.enabled = true;
            LobbyUIUtil.FitEnvelope(lobbyIllustration);
        }
    }

    // "팀 데스매치 · 폐제철소" / "랜덤 모드" / "모드 · 맵 랜덤"
    private string SummaryText(CategoryEntry category, string modeId, string mapId)
    {
        if (category.randomOnly) return "모드 · 맵 " + randomLabel;
        GameModeEntry mode = FindGameMode(modeId);
        if (mode == null) return randomLabel + " 모드";
        MapEntry map = FindMap(mode, mapId);
        return mode.displayName + " · " + (map != null ? map.mapName : randomMapLabel);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 왼쪽 : 플레이 방식
    // ─────────────────────────────────────────────────────────────────────

    private void BuildCategories()
    {
        if (categoriesBuilt || categoryTemplate == null || categoryContainer == null) return;
        categoriesBuilt = true;

        foreach (CategoryEntry category in categories)
        {
            GameObject card = LobbyUIUtil.Spawn(categoryTemplate.gameObject, categoryContainer);
            if (card == null) break;
            card.name = "Category_" + category.modeKey;
            SetTile(card.transform, category.displayName, category.icon, false);
            string key = category.modeKey;
            card.GetComponent<Button>().onClick.AddListener(() => SelectCategory(key));
        }
    }

    public void SelectCategory(string modeKey)
    {
        CategoryEntry category = FindCategory(modeKey);
        if (category == null) return;
        viewKey = category.modeKey;
        pendingMode = category.randomOnly ? "" : LoadMode(category.modeKey);
        pendingMap = category.randomOnly ? "" : LoadMap(category.modeKey);
        if (detailRoot != null) detailRoot.SetActive(false);
        Refresh();
    }

    // ─────────────────────────────────────────────────────────────────────
    // 오른쪽 : 모드 / 맵
    // ─────────────────────────────────────────────────────────────────────

    private void SelectMode(string modeId)
    {
        CategoryEntry category = FindCategory(viewKey);
        if (category == null || category.randomOnly) return;
        if (pendingMode == modeId) return;
        pendingMode = modeId;
        pendingMap = "";   // 모드가 바뀌면 맵은 랜덤부터
        Refresh();
    }

    private void SelectMap(string mapId)
    {
        CategoryEntry category = FindCategory(viewKey);
        if (category == null || category.randomOnly || string.IsNullOrEmpty(pendingMode)) return;
        pendingMap = mapId;
        Refresh();
    }

    private void Refresh()
    {
        CategoryEntry category = FindCategory(viewKey);
        if (category == null) return;

        // 왼쪽 카드 선택 표시
        if (categoryContainer != null)
        {
            foreach (Transform child in categoryContainer)
            {
                if (categoryTemplate != null && child == categoryTemplate.transform) continue;
                SetTileSelected(child, child.name == "Category_" + category.modeKey);

                // 지금 들어갈 수 없는 방식은 글자를 회색으로
                TMP_Text label = LobbyUIUtil.Find<TMP_Text>(child, "Label");
                if (label != null && MatchEntryRule.Check(child.name.Substring("Category_".Length)) != null)
                    label.color = Color.gray;
            }
        }
        if (noticeText != null && !IsMatchBusy()) noticeText.text = MatchEntryRule.Check(category.modeKey) ?? string.Empty;

        // 랭크 화면 : 모드 · 맵 줄 대신 시즌 정보 + 내 티어
        bool rankView = category.showRankPanel && rankViewRoot != null;
        if (rankViewRoot != null) rankViewRoot.SetActive(rankView);
        if (normalViewObjects != null)
        {
            foreach (GameObject go in normalViewObjects)
                if (go != null) go.SetActive(!rankView);
        }
        if (rankView)
        {
            if (mapSectionRoot != null) mapSectionRoot.SetActive(false);
            if (randomNoticeRoot != null) randomNoticeRoot.SetActive(false);
            RefreshRankView(category);
            return;
        }

        GameModeEntry pickedMode = category.randomOnly ? null : FindGameMode(pendingMode);
        bool modeRandom = pickedMode == null;
        MapEntry pickedMap = modeRandom ? null : FindMap(pickedMode, pendingMap);

        // 모드 카드 : 모드들 + [랜덤]
        LobbyUIUtil.ClearSpawned(modeContainer, modeCardTemplate != null ? modeCardTemplate.gameObject : null);
        foreach (string id in category.gameModeIds)
        {
            GameModeEntry mode = FindGameMode(id);
            if (mode == null) continue;
            Button card = SpawnTile(modeCardTemplate, modeContainer, mode.displayName, mode.icon, pickedMode == mode, category.randomOnly);
            if (card != null)
            {
                string modeId = mode.modeId;
                card.onClick.AddListener(() => SelectMode(modeId));
            }
        }
        Button randomMode = SpawnTile(modeCardTemplate, modeContainer, randomLabel, randomIcon, modeRandom, false);
        if (randomMode != null) randomMode.onClick.AddListener(() => SelectMode(""));

        if (modeHintText != null)
            modeHintText.text = category.randomOnly ? "랭크전은 모드와 맵이 랜덤으로 정해져요" : "모드를 고르거나 랜덤으로 두세요";

        // 맵 카드 (모드가 랜덤이면 맵 줄을 숨기고 안내만)
        if (mapSectionRoot != null) mapSectionRoot.SetActive(!modeRandom);
        if (randomNoticeRoot != null) randomNoticeRoot.SetActive(modeRandom);
        if (modeRandom)
        {
            if (randomNoticeText != null) randomNoticeText.text = randomNoticeMessage;
            if (randomNoticeSubText != null) randomNoticeSubText.text = ModeListText(category) + " 중 하나의 모드와 맵이 정해져요.";
        }
        else
        {
            LobbyUIUtil.ClearSpawned(mapContainer, mapCardTemplate != null ? mapCardTemplate.gameObject : null);
            foreach (MapEntry map in pickedMode.maps)
            {
                Button card = SpawnCard(mapCardTemplate, mapContainer, map.mapName, map.englishName, map.accentColor, map.mapId,
                                        map.thumbnail != null ? map.thumbnail : pickedMode.thumbnail, false, pickedMap == map, false);
                if (card != null)
                {
                    string mapId = map.mapId;
                    card.onClick.AddListener(() => SelectMap(mapId));
                }
            }
            Button randomMap = SpawnCard(mapCardTemplate, mapContainer, randomMapLabel, pickedMode.displayName, cardSubColor, "RANDOM",
                                         null, true, pickedMap == null, false);
            if (randomMap != null) randomMap.onClick.AddListener(() => SelectMap(""));
            if (mapHintText != null) mapHintText.text = "맵을 고르거나 랜덤으로 두세요";
        }

        RefreshBanner(category, pickedMode, pickedMap);
    }

    // 큰 미리보기 + 뒤 배경
    private void RefreshBanner(CategoryEntry category, GameModeEntry mode, MapEntry map)
    {
        Sprite picture;
        string title, english, info, desc;
        Color accent = defaultAccentColor;

        if (map != null)
        {
            picture = map.thumbnail != null ? map.thumbnail : mode.thumbnail;
            title = map.mapName;
            english = map.englishName;
            info = mode.displayName + " · " + mode.playerInfo + (string.IsNullOrEmpty(map.sizeInfo) ? "" : " · " + map.sizeInfo);
            desc = string.IsNullOrEmpty(map.description) ? mode.rule : map.description;
            accent = map.accentColor;
        }
        else if (mode != null)
        {
            picture = mode.thumbnail;
            title = mode.displayName;
            english = mode.englishName;
            info = mode.playerInfo + " · " + randomMapLabel;
            desc = mode.rule;
        }
        else
        {
            picture = category.illustration;
            title = randomLabel + " 모드";
            english = "RANDOM";
            info = ModeListText(category);
            desc = randomNoticeMessage + " 경기마다 모드와 맵이 랜덤으로 정해져요.";
        }

        if (categoryChipText != null) categoryChipText.text = category.displayName;
        if (categoryTaglineText != null) categoryTaglineText.text = category.tagline;
        if (bannerTitleText != null) bannerTitleText.text = title;
        if (bannerEnglishText != null)
        {
            bannerEnglishText.text = english;
            bannerEnglishText.color = accent;
        }
        if (bannerInfoText != null) bannerInfoText.text = info;
        if (bannerDescText != null) bannerDescText.text = desc;
        SetPicture(bannerImage, picture);
        SetPicture(backdropImage, picture);
    }

    private static void SetPicture(Image image, Sprite sprite)
    {
        if (image == null) return;
        image.sprite = sprite;
        image.enabled = sprite != null;
        if (sprite != null) LobbyUIUtil.FitEnvelope(image);
    }

    private string ModeListText(CategoryEntry category)
    {
        var names = new List<string>();
        foreach (string id in category.gameModeIds)
        {
            GameModeEntry mode = FindGameMode(id);
            if (mode != null) names.Add(mode.displayName);
        }
        return string.Join(" · ", names);
    }

    // 아이콘 버튼 하나 만들기 (견본 복제). dim = 고를 수 없는 버튼 (어둡게)
    private Button SpawnTile(Button template, Transform parent, string label, Sprite icon, bool selected, bool dim)
    {
        if (template == null || parent == null) return null;
        GameObject go = LobbyUIUtil.Spawn(template.gameObject, parent);
        if (go == null) return null;
        SetTile(go.transform, label, icon, selected);
        LobbyUIUtil.SetActive(go.transform, "Dim", dim);

        Button button = go.GetComponent<Button>();
        if (button != null)
        {
            button.onClick.RemoveAllListeners();
            button.interactable = !dim;
        }
        return button;
    }

    // 아이콘 버튼 내용 (아이콘 + 아래 글자)
    private void SetTile(Transform tile, string label, Sprite icon, bool selected)
    {
        LobbyUIUtil.SetText(tile, "Label", label);
        LobbyUIUtil.SetSprite(tile, "Icon", icon);
        SetTileSelected(tile, selected);
    }

    // 고른 버튼 : 금색 테두리 + 금색 글자
    private void SetTileSelected(Transform tile, bool selected)
    {
        LobbyUIUtil.SetActive(tile, "SelectedMark", selected);
        TMP_Text label = LobbyUIUtil.Find<TMP_Text>(tile, "Label");
        if (label != null) label.color = selected ? tileSelectedLabelColor : tileLabelColor;
    }

    // 맵 카드 한 장 만들기 (견본 복제). dim = 고를 수 없는 카드 (어둡게)
    private Button SpawnCard(Button template, Transform parent, string title, string sub, Color subColor, string key,
                             Sprite thumbnail, bool random, bool selected, bool dim)
    {
        if (template == null || parent == null) return null;
        GameObject go = LobbyUIUtil.Spawn(template.gameObject, parent);
        if (go == null) return null;
        Transform t = go.transform;
        LobbyUIUtil.SetText(t, "ModeName", title);
        LobbyUIUtil.SetText(t, "ModeDesc", sub);
        TMP_Text subText = LobbyUIUtil.Find<TMP_Text>(t, "ModeDesc");
        if (subText != null) subText.color = subColor;
        LobbyUIUtil.SetText(t, "ModeKey", random ? "RANDOM" : key);
        SetIllust(t, thumbnail, random);
        LobbyUIUtil.SetActive(t, "RandomMark", random);
        LobbyUIUtil.SetActive(t, "SelectedMark", selected);
        LobbyUIUtil.SetActive(t, "Dim", dim);

        Button button = go.GetComponent<Button>();
        if (button != null)
        {
            button.onClick.RemoveAllListeners();
            button.interactable = !dim;
        }
        return button;
    }

    private static void SetIllust(Transform card, Sprite sprite, bool random)
    {
        Image illust = LobbyUIUtil.Find<Image>(card, "Illust");
        if (illust == null) return;
        illust.sprite = sprite;
        illust.enabled = sprite != null && !random;
        if (illust.enabled) LobbyUIUtil.FitEnvelope(illust);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 랭크 화면
    // ─────────────────────────────────────────────────────────────────────

    private void RefreshRankView(CategoryEntry category)
    {
        SetPicture(rankBannerImage, category.illustration);
        if (rankChipText != null) rankChipText.text = category.displayName;
        if (rankTaglineText != null) rankTaglineText.text = category.tagline;

        // 매칭되는 모드 (아이콘 + 이름)
        if (rankModeContainer != null && rankModeChipTemplate != null)
        {
            rankModeChipTemplate.SetActive(false);
            LobbyUIUtil.ClearSpawned(rankModeContainer, rankModeChipTemplate);
            foreach (string id in category.gameModeIds)
            {
                GameModeEntry mode = FindGameMode(id);
                if (mode == null) continue;
                GameObject chip = LobbyUIUtil.Spawn(rankModeChipTemplate, rankModeContainer);
                if (chip == null) continue;
                LobbyUIUtil.SetText(chip.transform, "Label", mode.displayName);
                LobbyUIUtil.SetSprite(chip.transform, "Icon", mode.icon);
            }
        }

        if (rankSeasonText != null) rankSeasonText.text = SeasonText();
        if (rankDescText != null) rankDescText.text = rankDescription;

        if (rankPointLoaded) ShowTier(rankPoint);
        else LoadRankPoint();
    }

    // "시즌 1 · 2027.01.01 시작 · 2개월 뒤 종료 (2027.02.28까지)"
    private string SeasonText()
    {
        DateTime start;
        if (DateTime.TryParseExact((seasonStartDate ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
        {
            DateTime end = start.AddMonths(seasonLengthMonths).AddDays(-1);
            return seasonName + " · " + start.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture) + " 시작 · "
                   + seasonLengthMonths + "개월 뒤 종료 (" + end.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture) + "까지)";
        }
        return seasonName + " · 기간 " + seasonLengthMonths + "개월";
    }

    // 서버(user_rank)의 랭크 점수 읽기
    private void LoadRankPoint()
    {
        if (rankPointLoading) return;
        rankPointLoading = true;
        SetTierLoading("불러오는 중...");

        ShopServer.Refresh(ok =>
        {
            rankPointLoading = false;
            if (this == null) return;

            if (!ok)
            {
                SetTierLoading("점수를 불러오지 못했어요");
                return;
            }

            rankPoint = ShopServer.RankPoint;
            rankPointLoaded = true;

            CategoryEntry category = FindCategory(viewKey);
            if (pageRoot != null && pageRoot.activeInHierarchy && category != null && category.showRankPanel) ShowTier(rankPoint);
        });
    }

    private void SetTierLoading(string message)
    {
        TierEntry first = tiers.Count > 0 ? tiers[0] : null;
        if (tierIconImage != null)
        {
            tierIconImage.sprite = first != null ? first.icon : null;
            tierIconImage.enabled = tierIconImage.sprite != null;
            tierIconImage.color = new Color(1f, 1f, 1f, 0.35f);
        }
        if (tierNameText != null) tierNameText.text = "-";
        if (tierPointText != null) tierPointText.text = string.Empty;
        if (tierGaugeFill != null) tierGaugeFill.fillAmount = 0f;
        if (tierGaugeText != null) tierGaugeText.text = string.Empty;
        if (tierNextText != null) tierNextText.text = message;
    }

    // 내 티어 + 다음 티어까지 게이지
    private void ShowTier(int point)
    {
        if (tiers.Count == 0) return;
        int index = 0;
        for (int i = 0; i < tiers.Count; i++)
            if (point >= tiers[i].minPoint) index = i;
        TierEntry tier = tiers[index];
        TierEntry next = index + 1 < tiers.Count ? tiers[index + 1] : null;

        if (tierIconImage != null)
        {
            tierIconImage.sprite = tier.icon;
            tierIconImage.enabled = tier.icon != null;
            tierIconImage.color = Color.white;
        }
        if (tierNameText != null)
        {
            tierNameText.text = tier.tierName;
            tierNameText.color = tier.color;
        }
        if (tierPointText != null) tierPointText.text = point.ToString("N0", CultureInfo.InvariantCulture) + "점";

        float fill = 1f;
        if (next != null)
        {
            int range = Mathf.Max(1, next.minPoint - tier.minPoint);
            fill = Mathf.Clamp01((point - tier.minPoint) / (float)range);
            if (tierGaugeText != null)
                tierGaugeText.text = point.ToString("N0", CultureInfo.InvariantCulture) + " / " + next.minPoint.ToString("N0", CultureInfo.InvariantCulture);
            if (tierNextText != null)
                tierNextText.text = "다음 티어 " + next.tierName + "까지 " + (next.minPoint - point).ToString("N0", CultureInfo.InvariantCulture) + "점";
        }
        else
        {
            if (tierGaugeText != null) tierGaugeText.text = point.ToString("N0", CultureInfo.InvariantCulture);
            if (tierNextText != null) tierNextText.text = "최고 티어예요!";
        }
        if (tierGaugeFill != null)
        {
            tierGaugeFill.fillAmount = fill;
            tierGaugeFill.color = tier.color;
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // [?] 자세히 보기
    // ─────────────────────────────────────────────────────────────────────

    private void OpenDetail()
    {
        CategoryEntry category = FindCategory(viewKey);
        if (category == null || detailRoot == null) return;
        detailRoot.SetActive(true);
        if (detailTitleText != null) detailTitleText.text = category.displayName + " 플레이 방식";
        if (detailBodyText != null) detailBodyText.text = category.playStyleDescription;
    }

    private void CloseDetail()
    {
        if (detailRoot != null) detailRoot.SetActive(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 매칭 쪽에서 쓸 수 있는 정보
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 적용된 선택으로 나올 수 있는 씬 이름 목록. (씬 이름이 비어 있는 맵은 뺀다)
    /// 맵을 골랐으면 그 맵 1개, 모드만 골랐으면 그 모드의 맵 전부, 랜덤이면 플레이 방식의 모든 맵.
    /// </summary>
    public List<string> GetCandidateScenes()
    {
        var result = new List<string>();
        CategoryEntry category = FindCategory(CurrentModeKey);
        if (category == null) return result;

        string modeId = category.randomOnly ? "" : SelectedGameModeId;
        string mapId = category.randomOnly ? "" : SelectedMapId;
        foreach (string id in category.gameModeIds)
        {
            if (!string.IsNullOrEmpty(modeId) && id != modeId) continue;
            GameModeEntry mode = FindGameMode(id);
            if (mode == null) continue;
            foreach (MapEntry map in mode.maps)
            {
                if (!string.IsNullOrEmpty(mapId) && map.mapId != mapId) continue;
                if (!string.IsNullOrEmpty(map.sceneName) && !result.Contains(map.sceneName)) result.Add(map.sceneName);
            }
        }
        return result;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 도우미
    // ─────────────────────────────────────────────────────────────────────

    private const string MemberNotice = "파티장만 모드를 선택할 수 있습니다.";

    private bool IsPartyMember()
    {
        BACKEND_MATCH match = BACKEND_MATCH.Instance;
        return match != null && match.IsPartyMember;
    }

    // 매칭을 찾는 중이거나 게임에 들어가는 중인지
    private bool IsMatchBusy()
    {
        BACKEND_MATCH match = BACKEND_MATCH.Instance;
        return match != null && (match.IsMatchSearchActive || match.IsEnteringGame);
    }

    private string LoadMode(string categoryKey)
    {
        CategoryEntry category = FindCategory(categoryKey);
        if (category == null || category.randomOnly) return "";
        string id = PlayerPrefs.GetString(SavedPrefix + category.modeKey + "_Mode", "");
        return category.gameModeIds.Contains(id) && FindGameMode(id) != null ? id : "";
    }

    private string LoadMap(string categoryKey)
    {
        CategoryEntry category = FindCategory(categoryKey);
        GameModeEntry mode = FindGameMode(LoadMode(categoryKey));
        if (category == null || mode == null) return "";
        string mapId = PlayerPrefs.GetString(SavedPrefix + category.modeKey + "_Map", "");
        return FindMap(mode, mapId) != null ? mapId : "";
    }

    private CategoryEntry FindCategory(string modeKey)
    {
        if (string.IsNullOrEmpty(modeKey)) return null;
        foreach (CategoryEntry c in categories)
            if (string.Equals(c.modeKey, modeKey, StringComparison.OrdinalIgnoreCase)) return c;
        return null;
    }

    private GameModeEntry FindGameMode(string modeId)
    {
        if (string.IsNullOrEmpty(modeId)) return null;
        foreach (GameModeEntry m in gameModes)
            if (string.Equals(m.modeId, modeId, StringComparison.OrdinalIgnoreCase)) return m;
        return null;
    }

    private static MapEntry FindMap(GameModeEntry mode, string mapId)
    {
        if (mode == null || string.IsNullOrEmpty(mapId)) return null;
        foreach (MapEntry map in mode.maps)
            if (map.mapId == mapId) return map;
        return null;
    }
}
