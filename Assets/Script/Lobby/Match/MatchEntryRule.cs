// ─────────────────────────────────────────────────────────────────────────────
// MatchEntryRule : 매칭 입장 조건
//   - 아케이드(3대3) : 4명 파티는 매칭할 수 없다.
//   - 랭크 : 레벨 5 이상 + 영웅 4개 이상 (파티는 전원)
// ※ Check 는 화면 안내용(앱에서 확인), CheckServer 는 매칭 직전의 서버 확인(탈주 벌칙 포함).
// ─────────────────────────────────────────────────────────────────────────────
public static class MatchEntryRule
{
    public const int ArcadeMaxParty = 3;
    public const int RankMinLevel = 5;
    public const int RankMinHeroes = 4;

    private static readonly string[] HeroKeys = { "Rubell", "ChulWoo", "Jairo", "Leon", "JinHyuk", "Mirei", "SeoHee" };

    /// <summary>내가 랭크 조건(레벨, 영웅 수)을 채웠는가</summary>
    public static bool MeetsRankRequirement()
    {
        var info = UserInfoManager.Instance;
        var heroes = UserCharacterDataManager.Instance;
        if (info == null || heroes == null || info.Level < RankMinLevel) return false;

        int owned = 0;
        foreach (var key in HeroKeys)
            if (!heroes.IsCharacterLocked(key)) owned++;
        return owned >= RankMinHeroes;
    }

    /// <summary>modeKey(CLASSIC / ARCADE / RANK)로 매칭할 수 없으면 이유, 가능하면 null</summary>
    public static string Check(string modeKey)
    {
        string mode = (modeKey ?? string.Empty).Trim().ToUpperInvariant();
        var match = BACKEND_MATCH.Instance;

        if (mode == "ARCADE" && match != null && match.IsInParty && match.PartyMembers.Count > ArcadeMaxParty)
            return "아케이드는 3대3이라 " + match.PartyMembers.Count + "명 파티로는 할 수 없어요.";

        if (mode == "RANK")
        {
            if (!MeetsRankRequirement())
                return "랭크는 레벨 " + RankMinLevel + " 이상, 영웅 " + RankMinHeroes + "개 이상이어야 해요.";
            string member = match != null ? match.FirstPartyMemberNotRankReady() : null;
            if (member != null)
                return member + "님이 랭크 조건(레벨 " + RankMinLevel + ", 영웅 " + RankMinHeroes + "개)을 채우지 못했어요.";
        }
        return null;
    }

    /// <summary>
    /// 서버에 물어본다 (탈주 벌칙 적용 + 벌칙 시간 · 랭크 조건 확인). done(null) = 입장 가능, 아니면 이유.
    /// </summary>
    public static void CheckServer(string modeKey, System.Action<string> done)
    {
        var param = new BackEnd.Param();
        param.Add("mode", (modeKey ?? string.Empty).Trim().ToUpperInvariant());
        ShopServer.Call("checkEntry", param,
            json =>
            {
                if (json.ContainsKey("allowed") && string.Equals(json["allowed"].ToString(), "true", System.StringComparison.OrdinalIgnoreCase))
                {
                    done(null);
                    return;
                }
                string why = json.ContainsKey("why") ? json["why"].ToString() : string.Empty;
                int seconds = 0;
                if (json.ContainsKey("banSeconds")) int.TryParse(json["banSeconds"].ToString(), out seconds);

                if (why == "ban") done("탈주 벌칙 중이에요. " + TimeText(seconds) + " 뒤에 매칭할 수 있어요.");
                else if (why == "level") done("랭크는 레벨 " + RankMinLevel + " 이상이어야 해요.");
                else if (why == "heroes") done("랭크는 영웅 " + RankMinHeroes + "개 이상이어야 해요.");
                else done("지금은 입장할 수 없어요.");
            },
            error => done("입장 확인에 실패했어요. 잠시 후 다시 눌러 주세요."));
    }

    private static string TimeText(int seconds)
    {
        if (seconds >= 3600) return (seconds / 3600) + "시간 " + (seconds % 3600 / 60) + "분";
        if (seconds >= 60) return (seconds / 60) + "분 " + (seconds % 60) + "초";
        return seconds + "초";
    }
}
