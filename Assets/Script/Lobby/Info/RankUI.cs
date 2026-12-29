using System;
using System.Globalization;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// RankUI : 로비 [RANK] 창(Rank_BG)의 내 랭크 · 리더보드 · 시즌 보상
//   - 값은 모두 서버 펑션 "Shop" 의 rank 동작에서 읽는다. (시즌/티어 = Season 차트, 순위 = 리더보드 SeasonRank,
//     보상 = SeasonReward 차트). 보상 지급은 시즌이 끝나면 리더보드가 우편으로 보낸다.
//   - 탭 전환은 같은 오브젝트의 UITabGroup 이 한다. 여기서는 내용만 채운다.
//   - 로비에서 미리 받아 둔 값을 바로 보여 준다. (ShopServer.Cached) 화면의 글자/줄은 자식 이름으로 찾는다.
// ─────────────────────────────────────────────────────────────────────────────
public class RankUI : MonoBehaviour
{
    private int request;   // 창을 닫았다 다시 열면 이전 응답은 버린다

    private Transform myRank, board, reward;
    private JsonData shown;   // 지금 화면에 그린 값

    private void Awake()
    {
        myRank = LobbyUIUtil.FindDeep(transform, "MyRankContent");
        board = LobbyUIUtil.FindDeep(transform, "LeaderboardContent");
        reward = LobbyUIUtil.FindDeep(transform, "SeasonRewardContent");
    }

    private void OnDisable()
    {
        ShopServer.Changed -= Redraw;
    }

    private void Redraw()
    {
        JsonData json = ShopServer.Cached("rank");
        if (json == null || json == shown) return;
        shown = json;
        Show(json);
    }

    private void OnEnable()
    {
        ShopServer.Changed += Redraw;
        shown = null;
        if (ShopServer.Cached("rank") != null) { request++; Redraw(); return; }
        ShowEmpty("랭킹 정보를 불러오는 중이에요...");
        int mine = ++request;
        ShopServer.Call("rank", new Param(), json =>
        {
            if (this == null || mine != request) return;
            Redraw();
        }, error =>
        {
            if (this == null || mine != request) return;
            ShowEmpty("랭킹 정보를 불러오지 못했어요.\n창을 닫았다가 다시 열어 주세요");
        });
    }

    // ── 화면 채우기 ─────────────────────────────────────────────
    private void Show(JsonData json)
    {
        ShowMyRank(json);
        ShowBoard(json);
        ShowRewards(json);
    }

    private void ShowMyRank(JsonData json)
    {
        int point = Int(json, "rankPoint");
        JsonData tiers = json["tiers"];
        int now = 0;
        for (int i = 0; i < tiers.Count; i++)
            if (Int(tiers[i], "minPoint") <= point) now = i;

        LobbyUIUtil.SetText(myRank, "SeasonText", "시즌 " + Int(json, "season"));
        LobbyUIUtil.SetText(myRank, "TierName", TierKorean(tiers.Count > 0 ? tiers[now]["tier"].ToString() : ""));
        LobbyUIUtil.SetText(myRank, "PointText", point.ToString("N0") + " RP");
        LobbyUIUtil.SetText(myRank, "SeasonTime", TimeLeft(json["endDate"].ToString()));

        // 다음 티어까지
        float fill = 1f;
        string value = "최고 티어예요";
        if (now + 1 < tiers.Count)
        {
            int from = Int(tiers[now], "minPoint"), to = Int(tiers[now + 1], "minPoint");
            fill = Mathf.Clamp01((point - from) / (float)Mathf.Max(1, to - from));
            value = (point - from).ToString("N0") + " / " + (to - from).ToString("N0") + " RP";
        }
        LobbyUIUtil.SetText(myRank, "ProgressValue", value);
        LobbyUIUtil.SetText(myRank, "ExpText", Mathf.FloorToInt(fill * 100f) + "%");
        Image bar = LobbyUIUtil.Find<Image>(myRank, "ExpFill");
        if (bar != null) bar.fillAmount = fill;

        // 전적은 시즌이 아니라 지금까지 전체 기록이다
        int plays = Int(json, "plays"), wins = Int(json, "wins");
        Card("SeasonPlayCard", "누적 경기", plays.ToString("N0"), wins + "승 " + Mathf.Max(0, plays - wins) + "패");
        Card("WinRateCard", "승률", (plays > 0 ? Mathf.RoundToInt(wins * 100f / plays) : 0) + "%", "전체 경기");
        string best = json["bestTier"].ToString();
        Card("BestTierCard", "최고 티어", best.Length > 0 ? TierKorean(best) : "-", "역대 최고");

        LobbyUIUtil.SetText(myRank, "RuleText",
            "· 승리 +" + Int(json, "winPoint") + " RP / 패배 " + Int(json, "losePoint") + " RP (무승부는 패배)\n" +
            "· 입장 조건: Lv." + Int(json, "minLevel") + " 이상, 캐릭터 " + Int(json, "minHeroes") + "개 보유\n" +
            "· 같은 팀 안에서 같은 캐릭터는 선택할 수 없어요\n" +
            "· 시즌이 끝나면 최종 순위 보상을 우편으로 지급해요");
    }

    private void Card(string card, string title, string value, string sub)
    {
        Transform t = LobbyUIUtil.FindDeep(myRank, card);
        if (t == null) return;
        LobbyUIUtil.SetText(t, "Title", title);
        LobbyUIUtil.SetText(t, "Value", value);
        LobbyUIUtil.SetText(t, "Sub", sub);
    }

    private void ShowBoard(JsonData json)
    {
        JsonData tiers = json["tiers"], top = json["top"];
        Transform content, template;
        if (!Rows(board, "RankItemTemplate", out content, out template)) return;

        for (int i = 0; i < top.Count; i++)
        {
            GameObject row = LobbyUIUtil.Spawn(template.gameObject, content);
            int point = Int(top[i], "point");
            Row(row.transform, Int(top[i], "rank").ToString(), top[i]["nickname"] != null ? top[i]["nickname"].ToString() : "-",
                TierKorean(TierOf(tiers, point)), point.ToString("N0"));
        }

        bool none = json["board"].ToString() != "ok";
        Empty(top.Count == 0, none ? "리더보드를 준비 중이에요" : "아직 순위에 오른 사람이 없어요.\n랭크 매치를 하면 순위에 올라가요");

        Transform my = LobbyUIUtil.FindDeep(board, "MyRankRow");
        if (my != null)
        {
            int rank = Int(json, "myRank"), point = Int(json, "rankPoint");
            string nickname = Backend.UserNickName;
            Row(my, rank > 0 ? rank.ToString() : "-", string.IsNullOrEmpty(nickname) ? "나" : nickname,
                TierKorean(TierOf(tiers, point)), point.ToString("N0"));
        }
    }

    private void ShowRewards(JsonData json)
    {
        LobbyUIUtil.SetText(reward, "Guide", "시즌이 끝나면 최종 순위에 따라 보상이 우편으로 지급돼요.");
        Transform content, template;
        if (!Rows(reward, "RewardItemTemplate", out content, out template)) return;

        JsonData rewards = json["rewards"];
        for (int i = 0; i < rewards.Count; i++)
        {
            GameObject row = LobbyUIUtil.Spawn(template.gameObject, content);
            string label = rewards[i]["name"].ToString().Replace("시즌 ", "").Replace(" 보상", "");
            LobbyUIUtil.SetText(row.transform, "TierName", label);
            LobbyUIUtil.SetText(row.transform, "RewardText",
                "골드 " + Int(rewards[i], "gold").ToString("N0") + " · 젬 " + Int(rewards[i], "jem").ToString("N0"));
            LobbyUIUtil.SetActive(row.transform, "TierIcon", false);   // 순위 보상이라 티어 그림은 쓰지 않는다
        }
    }

    private void ShowEmpty(string message)
    {
        LobbyUIUtil.SetText(myRank, "TierName", "-");
        LobbyUIUtil.SetText(myRank, "PointText", "- RP");
        LobbyUIUtil.SetText(myRank, "SeasonTime", "");
        LobbyUIUtil.SetText(myRank, "ProgressValue", "-");

        Transform content, template;
        Rows(board, "RankItemTemplate", out content, out template);
        Rows(reward, "RewardItemTemplate", out content, out template);
        Empty(true, message);

        Transform my = LobbyUIUtil.FindDeep(board, "MyRankRow");
        if (my != null) Row(my, "-", "나", "-", "-");
    }

    // ── 도우미 ──────────────────────────────────────────────────
    private static bool Rows(Transform area, string templateName, out Transform content, out Transform template)
    {
        template = LobbyUIUtil.FindDeep(area, templateName);
        content = template != null ? template.parent : null;
        if (template == null) return false;
        LobbyUIUtil.ClearSpawned(content, template.gameObject);
        return true;
    }

    private void Empty(bool show, string message)
    {
        LobbyUIUtil.SetText(board, "EmptyText", message);
        LobbyUIUtil.SetActive(board, "EmptyText", show);
    }

    private static void Row(Transform row, string rank, string nickname, string tier, string point)
    {
        LobbyUIUtil.SetText(row, "RankText", rank);
        LobbyUIUtil.SetText(row, "NickText", nickname);
        LobbyUIUtil.SetText(row, "TierText", tier);
        LobbyUIUtil.SetText(row, "PointText", point);
    }

    private static string TierOf(JsonData tiers, int point)
    {
        string tier = "";
        for (int i = 0; i < tiers.Count; i++)
            if (Int(tiers[i], "minPoint") <= point) tier = tiers[i]["tier"].ToString();
        return tier;
    }

    private static string TierKorean(string tier)
    {
        switch (tier)
        {
            case "BRONZE": return "브론즈";
            case "SILVER": return "실버";
            case "GOLD": return "골드";
            case "CROWN": return "크라운";
            case "DIAMOND": return "다이아";
            case "RUBY": return "루비";
            default: return "-";
        }
    }

    // endDate = 다음 시즌이 시작하는 날(한국 시간 0시). 비어 있으면 아직 정식 출시 전
    private static string TimeLeft(string endDate)
    {
        DateTime end;
        if (!DateTime.TryParseExact(endDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out end))
            return "정식 출시 전 (프리시즌)";
        TimeSpan left = end - DateTime.UtcNow.AddHours(9);
        if (left.TotalSeconds <= 0) return "곧 다음 시즌이 시작돼요";
        return "남은 기간 " + (int)left.TotalDays + "일 " + left.Hours + "시간";
    }

    private static int Int(JsonData data, string key) { return int.Parse(data[key].ToString()); }
}
