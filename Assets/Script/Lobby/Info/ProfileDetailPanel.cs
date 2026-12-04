using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 게임 기록 한 줄 (모드 / 맵 / 승패 / 킬 / 데스)
[System.Serializable]
public class GameRecordEntry
{
    public string modeName;   // 예: 클래식
    public string mapName;    // 예: 우주선
    public bool isWin;
    public int kills;
    public int deaths;
}

// 프로필 탭 아래쪽에 보일 전적 요약
[System.Serializable]
public class PlayerStatsSummary
{
    public string bestRankName = "";   // 비어 있으면 "기록 없음"
    public Sprite bestRankIcon;        // 비어 있으면 기본(언랭크) 아이콘
    public int totalKills;
    public int totalDeaths;
    public int wins;
    public int losses;
}

// ─────────────────────────────────────────────────────────────────────────────
// ProfileDetailPanel : 프로필을 누르면 열리는 상세 정보 창
//   [프로필] 탭  : 위쪽에 아이콘/테두리, 닉네임, 레벨, EXP / 아래쪽에 최고 랭크, 킬뎃, 승률
//   [게임 기록] 탭 : 플레이한 모드/맵, 승/패, 킬/데스 목록
//
//  지금은 전적을 저장하는 기능이 없어서 "기록 없음 / 0" 으로 보입니다. (UI + 표시 기능만 구현)
//  나중에 서버나 기기에 저장된 전적을 불러오면 SetStats(...) / SetRecords(...) 로 넣어 주면 그대로 화면에 나옵니다.
//
//  배치: ProfileDetail_BG (창 전체, 처음엔 꺼져 있음)
// ─────────────────────────────────────────────────────────────────────────────
public class ProfileDetailPanel : MonoBehaviour
{
    [Header("창 전체 (어두운 배경 포함)")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private UITabGroup tabGroup;

    [Header("프로필 탭 - 위쪽 기본 정보")]
    [SerializeField] private Image iconImage;
    [SerializeField] private Image frameImage;
    [SerializeField] private TMP_Text nicknameText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private Image expFillImage;
    [SerializeField] private TMP_Text expText;

    [Header("프로필 탭 - 전적 요약")]
    [SerializeField] private Image bestRankIcon;
    [SerializeField] private TMP_Text bestRankText;
    [SerializeField] private TMP_Text kdText;          // 0.00
    [SerializeField] private TMP_Text killDeathText;   // 0 킬 · 0 데스
    [SerializeField] private TMP_Text winRateText;     // 0%
    [SerializeField] private TMP_Text winLoseText;     // 0승 0패
    [SerializeField] private Sprite unrankedIcon;

    [Header("게임 기록 탭")]
    [SerializeField] private Transform recordListContent;    // 기록 줄이 쌓일 곳 (Vertical Layout Group)
    [SerializeField] private GameObject recordItemTemplate;  // 기록 한 줄 견본 (꺼져 있음)
    [SerializeField] private GameObject emptyRecordObject;   // 기록이 없을 때 보일 안내 글자
    [SerializeField] private Color winColor = new Color(0.16f, 0.45f, 0.85f, 1f);
    [SerializeField] private Color loseColor = new Color(0.85f, 0.25f, 0.25f, 1f);

    private readonly List<GameRecordEntry> records = new List<GameRecordEntry>();
    private PlayerStatsSummary stats = new PlayerStatsSummary();
    private LobbyProfileUI source;

    private GameObject Root => popupRoot != null ? popupRoot : gameObject;

    // 창 열기 (로비 프로필을 누르면 LobbyProfileUI 가 불러 줌)
    public void Open(LobbyProfileUI from)
    {
        source = from;
        Root.SetActive(true);
        if (tabGroup != null) tabGroup.Select(0);
        Refresh();
    }

    public void Close()
    {
        Root.SetActive(false);
    }

    // ── 나중에 저장 기능이 생기면 이 두 함수로 데이터를 넣어 주세요 ──
    public void SetStats(PlayerStatsSummary newStats)
    {
        stats = newStats ?? new PlayerStatsSummary();
        if (Root.activeInHierarchy) RefreshStats();
    }

    public void SetRecords(IEnumerable<GameRecordEntry> newRecords)
    {
        records.Clear();
        if (newRecords != null) records.AddRange(newRecords);
        if (Root.activeInHierarchy) RefreshRecords();
    }

    private void Refresh()
    {
        RefreshHeader();
        RefreshStats();
        RefreshRecords();
    }

    // 위쪽 기본 정보 : 로비 프로필과 같은 내용을 그대로 보여 준다
    private void RefreshHeader()
    {
        if (source == null) return;

        if (iconImage != null && source.IconSprite != null) iconImage.sprite = source.IconSprite;
        if (frameImage != null && source.FrameSprite != null) frameImage.sprite = source.FrameSprite;
        if (nicknameText != null) nicknameText.text = source.Nickname;
        if (levelText != null) levelText.text = $"Lv. {source.Level}";

        int need = source.RequiredExp;
        if (expFillImage != null) expFillImage.fillAmount = need > 0 ? Mathf.Clamp01((float)source.CurrentExp / need) : 0f;
        if (expText != null) expText.text = $"EXP {source.CurrentExp} / {need}";
    }

    // 아래쪽 전적 요약 : 최고 랭크 / 킬뎃 / 승률
    private void RefreshStats()
    {
        bool hasRank = !string.IsNullOrEmpty(stats.bestRankName);
        if (bestRankText != null) bestRankText.text = hasRank ? stats.bestRankName : "기록 없음";
        if (bestRankIcon != null)
        {
            Sprite icon = hasRank && stats.bestRankIcon != null ? stats.bestRankIcon : unrankedIcon;
            if (icon != null) bestRankIcon.sprite = icon;
            bestRankIcon.color = hasRank ? Color.white : new Color(1f, 1f, 1f, 0.35f);   // 기록이 없으면 흐리게
        }

        // 킬뎃 = 킬 ÷ 데스 (데스가 0 이면 킬 수 그대로)
        float kd = stats.totalDeaths > 0 ? (float)stats.totalKills / stats.totalDeaths : stats.totalKills;
        if (kdText != null) kdText.text = kd.ToString("0.00");
        if (killDeathText != null) killDeathText.text = $"{stats.totalKills} 킬 · {stats.totalDeaths} 데스";

        // 승률 = 승 ÷ (승 + 패)
        int games = stats.wins + stats.losses;
        int winRate = games > 0 ? Mathf.RoundToInt(stats.wins * 100f / games) : 0;
        if (winRateText != null) winRateText.text = $"{winRate}%";
        if (winLoseText != null) winLoseText.text = $"{stats.wins}승 {stats.losses}패";
    }

    // 게임 기록 목록 : 견본 한 줄을 기록 수만큼 복제해서 채운다
    private void RefreshRecords()
    {
        if (recordItemTemplate != null) recordItemTemplate.SetActive(false);
        LobbyUIUtil.ClearSpawned(recordListContent, recordItemTemplate);

        if (emptyRecordObject != null) emptyRecordObject.SetActive(records.Count == 0);

        foreach (GameRecordEntry record in records)
        {
            GameObject row = LobbyUIUtil.Spawn(recordItemTemplate, recordListContent);
            if (row == null) break;
            Transform t = row.transform;

            LobbyUIUtil.SetText(t, "ModeText", record.modeName);
            LobbyUIUtil.SetText(t, "MapText", record.mapName);
            LobbyUIUtil.SetText(t, "KDText", $"{record.kills} / {record.deaths}");

            TMP_Text result = LobbyUIUtil.Find<TMP_Text>(t, "ResultText");
            if (result != null)
            {
                result.text = record.isWin ? "승리" : "패배";
                result.color = record.isWin ? winColor : loseColor;
            }
        }
    }
}
