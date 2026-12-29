using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Amazon.Lambda.Core;
using BackEnd;
using BACKND.Database;
using BACKND.Database.Exceptions;
using Newtonsoft.Json.Linq;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.Json.JsonSerializer))]

namespace BackendFunction
{
    // Shop : 재화가 바뀌는 일은 모두 여기(서버)에서 한다. 앱은 "무엇을 할지"만 보내고 가격은 보내지 않는다.
    //   action = get                           : 내 골드·젬·영웅·레벨·랭크 점수·가격표 읽기
    //   action = claimMail   (postType, inDates)  : 우편을 받고 보상 지급
    //   action = coupon      (code)               : 쿠폰 사용 후 지급
    //   action = purchase    (receipt)            : 구글 영수증 검증 후 젬 지급
    //   action = startMatch  (matchId, mode, queue, map, roster) : 경기와 참가자 등록
    //   action = reportMatch (matchId, winner, hero, stats)      : 각자 결과 보고
    //   action = claimMatch  (matchId, winner, stats)            : 과반이 같으면 골드·경험치·랭크·전적·숙련도 지급
    //   action = checkEntry  (mode)               : 탈주 벌칙을 적용하고, 매칭에 들어갈 수 있는지 확인
    //   action = pass                              : 시즌 패스 상태(레벨·보상표·일일 미션) 읽기
    //   action = claimMission (missionId)          : 일일 미션 보상(패스 XP) 받기
    //   action = buyPass                           : 젬으로 프리미엄 패스 구매
    //   action = claimPass                         : 도달한 레벨의 패스 보상 모두 받기
    //   action = attendance                        : 7일 연속 출석 상태 읽기
    //   action = claimAttendance                   : 오늘 출석 보상 받기
    //   action = rank                              : 시즌·티어·리더보드·시즌 보상 읽기
    //   action = tutorial                         : 튜토리얼 완료 저장
    //   action = profile     (nickname)           : 다른 유저의 레벨 보기
    //   action = buyHero     (heroKey, currency = gold | jem)
    //   action = exchangeGem (itemId)          : 젬 → 골드
    //   action = adReward    (itemId = ad_gold | ad_jem) : 하루 횟수 제한 (한국 날짜)
    //   action = equip       (slot = icon | frame | favoriteHero, itemId)
    public class BFunc
    {
        static readonly Client Db = new Client("01a2bb9b-f231-7c33-b675-e99bfdb8bf18");

        public async Task<Stream> Function(Stream stream, ILambdaContext context)
        {
            try { Backend.Initialize(ref stream); }
            catch (Exception e) { return Error("initialize " + e.Message); }

            try
            {
                chartList = null;
                Charts.Clear();   // 차트는 한 번 실행하는 동안만 기억한다 (실행 시간 절약)
                switch (Arg("action"))
                {
                    case "get": return await Get();
                    case "claimMail": return await ClaimMail(Arg("postType"), Arg("inDates"));
                    case "coupon": return await Coupon(Arg("code"));
                    case "purchase": return await Purchase(Arg("receipt"));
                    case "startMatch": return await StartMatch(Arg("matchId"), Arg("mode"), Arg("queue"), Arg("map"), Arg("roster"));
                    case "reportMatch": return await ReportMatch(Arg("matchId"), Arg("winner"), Arg("hero"), Arg("stats"));
                    case "claimMatch": return await ClaimMatchReward(Arg("matchId"), Arg("winner"), Arg("stats"));
                    case "checkEntry": return await CheckEntry(Arg("mode"));
                    case "pass": return await PassState();
                    case "claimMission": return await ClaimMission(Arg("missionId"));
                    case "buyPass": return await BuyPass();
                    case "claimPass": return await ClaimPass();
                    case "attendance": return await AttendanceState();
                    case "claimAttendance": return await ClaimAttendance();
                    case "rank": return await RankState();
                    case "tutorial": return await Tutorial();
                    case "profile": return await Profile(Arg("nickname"));
                    case "buyHero": return await BuyHero(Arg("heroKey"), Arg("currency"));
                    case "exchangeGem": return await ExchangeGem(Arg("itemId"));
                    case "adReward": return await AdReward(Arg("itemId"));
                    case "equip": return await Equip(Arg("slot"), Arg("itemId"));
                    default: return Error("unknown action");
                }
            }
            catch (DatabaseException e) { return Error("database " + e.FailureKind + ": " + e.Message); }
            catch (Exception e) { return Error(e.Message); }
        }

        // ── 내 정보 읽기 ─────────────────────────────────────────────
        static async Task<Stream> Get()
        {
            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
            var info = await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault();
            if (wallet == null || inven == null || info == null) return Error("no user data");
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            bool sameDay = mission != null && mission.Date == Today();
            var rank = await LoadRank();
            await SyncNickname(rank);

            var prices = new JObject();
            foreach (var r in Rows("Character"))
                if (r["itemType"].ToString() == "CHARACTER")
                    prices[r["characterKey"].ToString()] = new JObject { ["gold"] = Int(r, "priceGold"), ["jem"] = Int(r, "priceJem") };

            var iap = new JObject();
            foreach (var r in Rows("IAPProduct")) iap[r["productId"].ToString()] = Int(r, "jem");

            var ads = new JObject();
            foreach (var r in Rows("AdReward")) ads[r["itemId"].ToString()] = new JObject { ["amount"] = Int(r, "amount"), ["limit"] = Int(r, "dailyLimit") };

            var exchange = new JObject();
            foreach (var r in Rows("GemExchange")) exchange[r["itemId"].ToString()] = new JObject { ["gold"] = Int(r, "gold"), ["jem"] = Int(r, "jemPrice") };

            return Ok(new JObject
            {
                ["gold"] = wallet.Gold, ["jem"] = wallet.Jem,
                ["heroes"] = Heroes(inven.OwnedCharacters),
                ["profileIcon"] = inven.ProfileIconId ?? "",
                ["profileFrame"] = inven.ProfileFrameId ?? "frame_basic",
                ["profileItems"] = new JArray((inven.OwnedProfileItems ?? new HashSet<string>()).ToArray()),
                ["level"] = info.Level, ["tutorialDone"] = info.TutorialDone,
                ["rankPoint"] = rank != null ? rank.RankPoint : 1000,
                ["adGold"] = sameDay ? mission.AdGold : 0, ["adJem"] = sameDay ? mission.AdJem : 0,
                ["prices"] = prices, ["iap"] = iap, ["ads"] = ads, ["exchange"] = exchange
            });
        }

        // 닉네임을 바꿨거나 처음 만든 뒤에도 남에게 보이는 표(user_stats, user_rank)의 닉네임을 맞춘다
        static async Task SyncNickname(UserRank rank)
        {
            var user = Backend.BMember.GetUserInfoV2();
            if (!user.IsSuccess()) return;
            string nickname = user.GetReturnValuetoJSON()["row"]["nickname"]?.ToString();
            if (string.IsNullOrEmpty(nickname)) return;

            var stats = await Db.From<UserStats>().OfCurrentUser().FirstOrDefault();
            if (stats != null && stats.Nickname != nickname)
            {
                int statsId = stats.Id;
                await Db.From<UserStats>().OfCurrentUser().Where(x => x.Id == statsId).Set(x => x.Nickname, nickname).Update();
            }
            if (rank != null && rank.Nickname != nickname)
            {
                int rankId = rank.Id;
                await Db.From<UserRank>().OfCurrentUser().Where(x => x.Id == rankId).Set(x => x.Nickname, nickname).Update();
            }
        }

        // ── 우편 받기 ────────────────────────────────────────────────
        static async Task<Stream> ClaimMail(string postType, string inDates)
        {
            PostType type;
            if (postType == "Admin") type = PostType.Admin;
            else if (postType == "Coupon") type = PostType.Coupon;
            else if (postType == "Rank") type = PostType.Rank;
            else return Error("bad post type");

            var list = Backend.UPost.GetPostList(type, 100);
            if (!list.IsSuccess()) return Error("post list failed");
            var posts = list.GetReturnValuetoJSON()["postList"];

            var reward = new Reward();
            var claimed = new JArray();
            var gone = new JArray();
            foreach (string inDate in inDates.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Distinct().Take(10))
            {
                LitJson.JsonData post = null;
                for (int i = 0; i < posts.Count; i++)
                    if (posts[i]["inDate"].ToString() == inDate) { post = posts[i]; break; }
                if (post == null) { gone.Add(inDate); continue; }

                // 지급할 수 없는 아이템이 하나라도 있으면 받지 않고 우편을 남겨 둔다
                var one = new Reward();
                bool ok = true;
                if (post.ContainsKey("items"))
                    for (int i = 0; i < post["items"].Count; i++) ok &= one.Add(post["items"][i]["item"], Count(post["items"][i]));
                else if (post.ContainsKey("item")) ok = one.Add(post["item"], Count(post));
                if (!ok) continue;

                if (!Backend.UPost.ReceivePostItem(type, inDate).IsSuccess()) continue;   // 받는 순간 우편은 지워진다
                reward.Merge(one);
                claimed.Add(inDate);
            }

            if (claimed.Count == 0) return Ok(new JObject { ["claimed"] = claimed, ["gone"] = gone });
            var body = await Grant(reward, "mail " + postType + " " + string.Join(",", claimed));
            if (body == null) return Error("grant failed");
            body["claimed"] = claimed;
            body["gone"] = gone;
            return Ok(body);
        }

        // ── 쿠폰 ────────────────────────────────────────────────────
        static async Task<Stream> Coupon(string code)
        {
            if (code.Length == 0 || code.Length > 40) return Error("invalid coupon");
            if (await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault() == null) return Error("no user data");

            var bro = Backend.Coupon.UseCoupon(code);
            if (!bro.IsSuccess()) return Error(bro.GetStatusCode() == "404" ? "invalid coupon" : "coupon failed " + bro.GetStatusCode());

            var json = bro.GetReturnValuetoJSON();
            var reward = new Reward();
            if (json.ContainsKey("itemObject"))
                for (int i = 0; i < json["itemObject"].Count; i++) reward.Add(json["itemObject"][i]["item"], Count(json["itemObject"][i]));
            else if (json.ContainsKey("items")) reward.Add(json["items"], Count(json));

            var body = await Grant(reward, "coupon " + code);
            return body == null ? Error("grant failed") : Ok(body);
        }

        // ── 인앱 결제 ────────────────────────────────────────────────
        // 순서 : ① 상품 확인 → ② 구글 영수증 검증 → ③ "검증됨(pending)" 기록 → ④ 젬 지급과 "완료(done)"를 한 번에 저장
        // 중간에 끊겨도 앱이 같은 영수증을 다시 보내면 기록을 보고 이어서 처리한다. 두 번 지급되지 않는다.
        static async Task<Stream> Purchase(string receipt)
        {
            string productId, token, orderId;
            try
            {
                var root = JObject.Parse(receipt);
                if ((string)root["Store"] != "GooglePlay") return Error("test receipt");
                var inner = JObject.Parse((string)JObject.Parse((string)root["Payload"])["json"]);
                productId = (string)inner["productId"];
                token = (string)inner["purchaseToken"];
                orderId = (string)inner["orderId"] ?? string.Empty;
            }
            catch (Exception) { return Error("bad receipt"); }
            if (string.IsNullOrEmpty(productId) || string.IsNullOrEmpty(token)) return Error("bad receipt");

            string hash = Hash(token);
            var mine = await Db.From<UserPurchase>().OfCurrentUser().Where(x => x.TokenHash == hash).FirstOrDefault();

            if (mine == null)
            {
                if (await Db.From<UserPurchase>().Where(x => x.TokenHash == hash).FirstOrDefault() != null) return Error("receipt used");

                var row = FindRow("IAPProduct", r => r["productId"].ToString() == productId);
                if (row == null) return Error("unknown product");

                var valid = Backend.Receipt.IsValidateGooglePurchase(receipt, "TAA gem", false);
                if (!valid.IsSuccess()) return Error("receipt invalid " + valid.GetStatusCode() + " " + valid.GetMessage());

                await Db.From<UserPurchase>().OfCurrentUser().Insert(new UserPurchase
                {
                    OrderId = orderId, TokenHash = hash, ProductId = productId, Jem = Int(row, "jem"), Status = "pending", ProcessedAt = DateTime.UtcNow
                });
                mine = await Db.From<UserPurchase>().OfCurrentUser().Where(x => x.TokenHash == hash).FirstOrDefault();
                if (mine == null) return Error("purchase record failed");
            }

            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            if (wallet == null) return Error("no user data");
            if (mine.Status == "done") return Ok(new JObject { ["gold"] = wallet.Gold, ["jem"] = wallet.Jem, ["added"] = 0 });

            int gold = wallet.Gold, jem = wallet.Jem, walletId = wallet.Id, purchaseId = mine.Id;
            int newJem = checked(jem + mine.Jem);
            var result = await Db.Transaction()
                .From<UserPurchase>().OfCurrentUser()
                    .Where(x => x.Id == purchaseId && x.Status == "pending")   // 이미 처리됐으면 전부 취소
                    .Set(x => x.Status, "done").Set(x => x.ProcessedAt, DateTime.UtcNow).Update()
                .From<UserCurrency>().OfCurrentUser()
                    .Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                    .Set(x => x.Jem, newJem).Update()
                .From<GameLog>().Insert(Log("purchase " + mine.ProductId + " " + orderId, 0, mine.Jem, gold, newJem))
                .Commit();

            if (!result.Success) return Error("failed: " + result.Error);
            return Ok(new JObject { ["gold"] = gold, ["jem"] = newJem, ["added"] = mine.Jem });
        }

        // ── 경기 ① 등록 (캐릭터 선택이 시작될 때 참가자 각자가 부른다) ──────────
        static async Task<Stream> StartMatch(string matchId, string mode, string queue, string map, string rosterJson)
        {
            if (!ValidMatchId(matchId)) return Error("reject bad match");
            if (mode != "CLASSIC" && mode != "ARCADE") return Error("reject bad mode");
            if (map.Length == 0 || map.Length > 40) return Error("reject bad map");
            if (IsLocked("map", map)) return Error("reject locked map");

            var roster = new Roster { Ranked = queue == "RANK", Players = new List<RosterPlayer>() };
            foreach (var p in JArray.Parse(rosterJson))
                roster.Players.Add(new RosterPlayer { Name = (string)p["n"], Team = (int)p["t"] });
            // 인원과 맵은 MatchRule 차트가 정한다. 팀마다 정확히 teamSize 명이어야 한다. (클라이언트를 고쳐도 통과 못 함)
            var rule = FindRow("MatchRule", r => r["mode"].ToString() == mode);
            if (rule == null) return Error("reject no match rule");
            if (!rule["maps"].ToString().Split(';').Contains(map)) return Error("reject unknown map");
            int teamSize = Int(rule, "teamSize");
            if (roster.Players.Count != teamSize * 2 || roster.Players.Count(p => p.Team == 1) != teamSize) return Error("reject bad roster");
            if (roster.Players.Any(p => string.IsNullOrEmpty(p.Name) || (p.Team != 1 && p.Team != 2))) return Error("reject bad roster");
            if (roster.Players.Select(p => p.Name).Distinct().Count() != roster.Players.Count) return Error("reject bad roster");
            if (roster.Players.Select(p => p.Team).Distinct().Count() != 2) return Error("reject bad roster");

            string nickname = CallerNickname();
            var self = roster.Players.FirstOrDefault(p => p.Name == nickname);
            if (self == null) return Error("reject not in roster");

            string key = PlayerKey(matchId, nickname);
            var mine = await Db.From<MatchPlayer>().Where(x => x.PlayerKey == key).FirstOrDefault();
            if (mine != null) return mine.GamerId == CallerId() ? Ok(new JObject()) : Error("reject not mine");

            var session = await Db.From<MatchSession>().Where(x => x.MatchId == matchId).FirstOrDefault();
            if (session == null)
            {
                await Db.From<MatchSession>().Insert(new MatchSession
                {
                    MatchId = matchId, Mode = mode, Map = map, Roster = roster, StartedAt = DateTime.UtcNow, Status = "playing"
                });
            }
            else if (session.Mode != mode || session.Map != map || !SameRoster(session.Roster, roster)) return Error("reject different match");

            // 짧은 시간에 경기를 여러 개 만들어 보상을 모으는 것을 막는다 (40초에 한 번)
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            int now = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool sameDay = mission != null && mission.Date == Today();
            var progress = sameDay && mission.Progress != null ? mission.Progress : new Dictionary<string, int>();
            if (progress.TryGetValue("match_at", out int last) && now - last < 40) return Error("reject too soon");
            progress["match_at"] = now;

            // 입장 확인(checkEntry)을 건너뛰고 들어온 경우 : 참가 기록은 남기되 (다른 사람 보상에 영향 없게) 보상은 주지 않는다
            var tx = Db.Transaction().From<MatchPlayer>().Insert(new MatchPlayer
            {
                PlayerKey = key, Team = self.Team, GamerId = CallerId(), Kills = 0, Deaths = 0,
                RewardClaimed = !await CanJoin(mode == "CLASSIC" && roster.Ranked), IsLeft = false
            });
            if (mission == null)
                tx = tx.From<UserMission>().OfCurrentUser().Insert(new UserMission
                {
                    Date = Today(), Progress = progress, Claimed = new Dictionary<string, int>(), AdGold = 0, AdJem = 0
                });
            else
            {
                int missionId = mission.Id;
                string today = Today();
                var query = tx.From<UserMission>().OfCurrentUser().Where(x => x.Id == missionId)
                    .Set(x => x.Date, today).Set(x => x.Progress, progress);
                if (!sameDay) query = query.Set(x => x.Claimed, new Dictionary<string, int>()).Set(x => x.AdGold, 0).Set(x => x.AdJem, 0);
                tx = query.Update();
            }
            var done = await tx.Commit();
            if (!done.Success) return Error("failed: " + done.Error);
            return Ok(new JObject());
        }

        // 이용 제한 중이 아니고, 랭크라면 레벨·보유 영웅 수가 되는가
        static async Task<bool> CanJoin(bool ranked)
        {
            var info = await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault();
            if (info == null) return false;
            if (info.BanUntil.HasValue && info.BanUntil.Value > DateTime.UtcNow) return false;
            if (!ranked) return true;
            if (info.Level < Config("rankMinLevel", 5)) return false;
            var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
            return inven != null && OwnedHeroCount(inven) >= Config("rankMinHeroes", 4);
        }

        static int OwnedHeroCount(UserInventory inven)
        {
            var heroKeys = Rows("Character").Where(r => r["itemType"].ToString() == "CHARACTER").Select(r => r["characterKey"].ToString()).ToList();
            return (inven.OwnedCharacters ?? new HashSet<string>()).Count(heroKeys.Contains);
        }

        // ── 경기 ② 결과 보고 (끝까지 남은 사람이 각자 부른다) ─────────────────
        //   winner : 0 = 무승부, 1 = 빨강, 2 = 파랑
        //   stats  : [{ n:닉네임, k:킬, d:데스, l:나갔는지, s:끝나기 몇 초 전에 나갔는지 }]
        static async Task<Stream> ReportMatch(string matchId, string winner, string hero, string statsJson)
        {
            var match = await LoadMatch(matchId, winner, statsJson);
            if (match.Error != null) return Error(match.Error);
            if (!string.IsNullOrEmpty(match.Mine.ReportHash)) return Ok(new JObject());   // 첫 보고만 인정
            if (match.Stats[match.Nickname].Left) return Error("reject left player");

            string character = ValidHero(hero) ? hero : null;
            int rowId = match.Mine.Id;
            var line = match.Stats[match.Nickname];
            string result = match.Winner == match.Mine.Team ? "WIN" : "LOSE";
            string hash = match.Hash;
            await Db.From<MatchPlayer>().Where(x => x.Id == rowId)
                .Set(x => x.ReportHash, hash).Set(x => x.Result, result)
                .Set(x => x.Kills, line.Kills).Set(x => x.Deaths, line.Deaths)
                .Set(x => x.CharacterKey, character).Update();
            return Ok(new JObject());
        }

        // ── 경기 ③ 확인 후 내 보상 받기 ───────────────────────────────
        static async Task<Stream> ClaimMatchReward(string matchId, string winner, string statsJson)
        {
            var match = await LoadMatch(matchId, winner, statsJson);
            if (match.Error != null) return Error(match.Error);
            var mine = match.Mine;
            if (mine.RewardClaimed) return Ok(new JObject { ["added"] = 0, ["already"] = true });
            // 경기 직후에만 지급한다. 시작한 지 오래된 경기의 보상 요청은 받지 않는다. (나중에 골라서 요청하는 악용 방지)
            if (match.Session.StartedAt.HasValue && (DateTime.UtcNow - match.Session.StartedAt.Value.ToUniversalTime()).TotalMinutes > Config("claimLimitMinutes", 45))
                return Error("reject expired");
            if (mine.ReportHash != match.Hash) return Error("reject report mismatch");

            // 끝까지 남은 인원의 과반이 같은 결과를 보냈고, 남은 사람이 있는 팀은 모두 그 안에 있어야 확정
            var players = match.Session.Roster.Players;
            var remaining = players.Where(p => !match.Stats[p.Name].Left).ToList();
            var agreedTeams = new HashSet<int>();
            int agreed = 0;
            foreach (var p in players)
            {
                string key = PlayerKey(matchId, p.Name);
                var row = p.Name == match.Nickname ? mine : await Db.From<MatchPlayer>().Where(x => x.PlayerKey == key).FirstOrDefault();
                // 명단의 모든 사람이 직접 참가 등록을 해야 한다. (한 사람이 가짜 명단으로 혼자 보상 받는 것 방지)
                if (row == null) return Ok(new JObject { ["waiting"] = true });
                if (!match.Stats[p.Name].Left && row.ReportHash == match.Hash) { agreed++; agreedTeams.Add(p.Team); }
            }
            var teamsLeft = remaining.Select(p => p.Team).Distinct().ToList();
            if (agreed * 2 <= remaining.Count || teamsLeft.Any(t => !agreedTeams.Contains(t)))
                return Ok(new JObject { ["waiting"] = true });

            bool classic = match.Session.Mode == "CLASSIC";
            bool ranked = classic && match.Session.Roster.Ranked;
            if (classic && teamsLeft.Count < 2)   // 팀 데스매치·폭탄 : 한 팀이 모두 나가면 무효
            {
                int voidId = mine.Id;
                await Db.From<MatchPlayer>().Where(x => x.Id == voidId).Set(x => x.RewardClaimed, true).Update();
                await MarkLeavers(match, matchId);
                return Ok(new JObject { ["added"] = 0, ["void"] = true });
            }

            // 팀 안 순위 : 킬 많은 순 → 데스 적은 순 (킬·데스가 같으면 같은 순위)
            int myTeam = mine.Team ?? 0;
            var order = remaining.Where(p => p.Team == myTeam).Select(p => match.Stats[p.Name])
                .OrderByDescending(s => s.Kills).ThenBy(s => s.Deaths).ToList();
            var me = match.Stats[match.Nickname];
            int rank = 1 + order.Where(s => s.Kills > me.Kills || (s.Kills == me.Kills && s.Deaths < me.Deaths))
                .Select(s => s.Kills + ":" + s.Deaths).Distinct().Count();
            if (rank > 4) rank = 4;

            bool win = match.Winner == myTeam;
            string result = win ? "WIN" : "LOSE";
            var reward = FindRow("MatchReward", r => r["mode"].ToString() == match.Session.Mode && r["result"].ToString() == result && r["rank"].ToString() == rank.ToString());
            if (reward == null) return Error("reject unknown reward");
            int addGold = Int(reward, "gold"), addExp = Int(reward, "exp"), addPoint = ranked ? Int(reward, "rankPoint") : 0;
            if (ranked && !win && players.Any(p => p.Team == myTeam && match.Stats[p.Name].Left))
                addPoint = Config("leaverTeamLosePoint", -10);   // 아군이 나간 팀의 패배는 덜 깎는다

            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            var info = await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault();
            var stats = await Db.From<UserStats>().OfCurrentUser().FirstOrDefault();
            var rankRow = await LoadRank();
            if (wallet == null || info == null || stats == null || rankRow == null) return Error("no user data");
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();

            // 계정 경험치 → 레벨 (최대 레벨을 넘는 경험치는 버린다)
            int level = info.Level, exp = info.Exp + addExp, maxLevel = Config("maxAccountLevel", 30);
            var need = Rows("AccountLevel").ToDictionary(r => Int(r, "level"), r => Int(r, "needExp"));
            while (level < maxLevel && need.TryGetValue(level, out int n) && n > 0 && exp >= n) { exp -= n; level++; }
            if (level >= maxLevel) exp = 0;

            // 랭크 점수와 티어 (랭크 매치의 팀 데스매치·폭탄만)
            int oldPoint = rankRow.RankPoint, newPoint = Math.Max(0, oldPoint + addPoint);
            string tier = rankRow.Tier, best = rankRow.BestTier;
            if (ranked) UpdateTier(newPoint, ref tier, ref best);

            int gold = wallet.Gold, jem = wallet.Jem, walletId = wallet.Id, newGold = checked(gold + addGold);
            int playerRow = mine.Id, infoId = info.Id, oldLevel = info.Level, oldExp = info.Exp;
            int statsId = stats.Id, plays = stats.Plays, wins = stats.Wins + (win ? 1 : 0), kills = stats.Kills + me.Kills, deaths = stats.Deaths + me.Deaths;
            int newPlays = plays + 1;
            string statsTier = tier;

            var tx = Db.Transaction()
                .From<MatchPlayer>().Where(x => x.Id == playerRow && x.RewardClaimed == false)   // 이미 받았으면 전부 취소
                    .Set(x => x.RewardClaimed, true).Update()
                .From<UserCurrency>().OfCurrentUser().Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                    .Set(x => x.Gold, newGold).Update()
                .From<UserInfo>().OfCurrentUser().Where(x => x.Id == infoId && x.Level == oldLevel && x.Exp == oldExp)
                    .Set(x => x.Level, level).Set(x => x.Exp, exp).Update()
                .From<UserStats>().OfCurrentUser().Where(x => x.Id == statsId && x.Plays == plays)
                    .Set(x => x.Plays, newPlays).Set(x => x.Wins, wins).Set(x => x.Kills, kills).Set(x => x.Deaths, deaths)
                    .Set(x => x.Level, level).Set(x => x.Tier, statsTier).Update();

            if (ranked)
            {
                int rankId = rankRow.Id;
                tx = tx.From<UserRank>().OfCurrentUser().Where(x => x.Id == rankId && x.RankPoint == oldPoint)
                    .Set(x => x.RankPoint, newPoint).Set(x => x.Tier, tier).Set(x => x.BestTier, best).Update();
            }

            // 영웅 숙련도 (승리 +50, 패배 +10, 다음 레벨까지 = 레벨 × 100)
            string hero = mine.CharacterKey;
            if (!string.IsNullOrEmpty(hero))
            {
                var mastery = await Db.From<UserHeroMastery>().OfCurrentUser().Where(x => x.CharacterKey == hero).FirstOrDefault();
                int mLevel = mastery != null ? mastery.Level : 1, xp = (mastery != null ? mastery.Xp : 0) + (win ? 50 : 10);
                var table = Rows("HeroMastery").ToDictionary(r => Int(r, "level"), r => Int(r, "needXp"));
                while (table.TryGetValue(mLevel, out int n) && n > 0 && xp >= n) { xp -= n; mLevel++; }
                if (!table.TryGetValue(mLevel, out int top) || top <= 0) xp = 0;

                if (mastery == null)
                    tx = tx.From<UserHeroMastery>().OfCurrentUser().Insert(new UserHeroMastery
                    {
                        CharacterKey = hero, Level = mLevel, Xp = xp, Plays = 1, Wins = win ? 1 : 0
                    });
                else
                {
                    int masteryId = mastery.Id, oldPlays = mastery.Plays, mPlays = mastery.Plays + 1, mWins = mastery.Wins + (win ? 1 : 0);
                    tx = tx.From<UserHeroMastery>().OfCurrentUser().Where(x => x.Id == masteryId && x.Plays == oldPlays)
                        .Set(x => x.Level, mLevel).Set(x => x.Xp, xp).Set(x => x.Plays, mPlays).Set(x => x.Wins, mWins).Update();
                }
            }

            // 일일 미션 진행도 (보상 받기는 5단계)
            bool sameDay = mission != null && mission.Date == Today();
            var progress = sameDay && mission.Progress != null ? mission.Progress : new Dictionary<string, int>();
            if (classic) Add(progress, "classic_play", 1);
            if (match.Session.Map.StartsWith("FALL")) Add(progress, "fall_kill", me.Kills);
            if (mission == null)
                tx = tx.From<UserMission>().OfCurrentUser().Insert(new UserMission
                {
                    Date = Today(), Progress = progress, Claimed = new Dictionary<string, int>(), AdGold = 0, AdJem = 0
                });
            else
            {
                int missionId = mission.Id;
                string today = Today();
                var query = tx.From<UserMission>().OfCurrentUser().Where(x => x.Id == missionId)
                    .Set(x => x.Date, today).Set(x => x.Progress, progress);
                if (!sameDay) query = query.Set(x => x.Claimed, new Dictionary<string, int>()).Set(x => x.AdGold, 0).Set(x => x.AdJem, 0);
                tx = query.Update();
            }

            var log = Log("match", addGold, 0, newGold, jem);
            log.LogType = "match";
            log.MatchId = matchId;
            log.Data["mode"] = match.Session.Mode;
            log.Data["map"] = match.Session.Map;
            log.Data["hero"] = hero ?? "";
            log.Data["result"] = result;
            log.Data["rank"] = rank;
            log.Data["kills"] = me.Kills;
            log.Data["deaths"] = me.Deaths;
            log.Data["exp"] = addExp;
            log.Data["rankPoint"] = addPoint;

            var done = await tx.From<GameLog>().Insert(log).Commit();
            if (!done.Success) return Error("failed: " + done.Error);
            if (ranked) await RefreshLeaderboard();
            await MarkLeavers(match, matchId);
            return Ok(new JObject
            {
                ["gold"] = newGold, ["jem"] = jem, ["added"] = addGold, ["level"] = level, ["exp"] = exp, ["addExp"] = addExp,
                ["rankPoint"] = newPoint, ["addRankPoint"] = newPoint - oldPoint
            });
        }

        // 나간 사람 표시 (벌칙은 그 사람이 다음에 입장 확인(checkEntry)을 할 때 적용)
        static async Task MarkLeavers(Match match, string matchId)
        {
            foreach (var pair in match.Stats.Where(p => p.Value.Left))
            {
                string key = PlayerKey(matchId, pair.Key);
                var row = await Db.From<MatchPlayer>().Where(x => x.PlayerKey == key).FirstOrDefault();
                if (row == null || row.IsLeft) continue;
                int id = row.Id;
                DateTime leftAt = DateTime.UtcNow.AddSeconds(-pair.Value.Ago);
                await Db.From<MatchPlayer>().Where(x => x.Id == id).Set(x => x.IsLeft, true).Set(x => x.LeftAt, leftAt).Update();
            }
        }

        class Line { public int Kills, Deaths, Ago; public bool Left; }

        class Match
        {
            public string Error, Nickname, Hash;
            public int Winner;
            public MatchSession Session;
            public MatchPlayer Mine;
            public Dictionary<string, Line> Stats = new Dictionary<string, Line>();
        }

        static async Task<Match> LoadMatch(string matchId, string winner, string statsJson)
        {
            var match = new Match();
            if (!ValidMatchId(matchId) || !int.TryParse(winner, out match.Winner) || match.Winner < 0 || match.Winner > 2) { match.Error = "reject bad match"; return match; }
            match.Nickname = CallerNickname();
            match.Session = await Db.From<MatchSession>().Where(x => x.MatchId == matchId).FirstOrDefault();
            string key = PlayerKey(matchId, match.Nickname);
            match.Mine = await Db.From<MatchPlayer>().Where(x => x.PlayerKey == key).FirstOrDefault();
            if (match.Session == null || match.Mine == null) { match.Error = "not registered"; return match; }
            if (match.Mine.GamerId != CallerId()) { match.Error = "reject not mine"; return match; }

            foreach (var p in JArray.Parse(statsJson))
                match.Stats[(string)p["n"]] = new Line
                {
                    Kills = Math.Min(200, Math.Max(0, (int)p["k"])), Deaths = Math.Min(200, Math.Max(0, (int)p["d"])),
                    Left = (bool)p["l"], Ago = Math.Min(3600, Math.Max(0, (int)p["s"]))
                };
            var players = match.Session.Roster.Players;
            if (match.Stats.Count != players.Count || players.Any(p => !match.Stats.ContainsKey(p.Name))) { match.Error = "reject bad stats"; return match; }

            match.Hash = Hash(match.Winner + "|" + string.Join("|", players.OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => p.Name + ":" + match.Stats[p.Name].Kills + ":" + match.Stats[p.Name].Deaths + ":" + (match.Stats[p.Name].Left ? 1 : 0))));
            return match;
        }

        static bool ValidMatchId(string id) { return id.Length == 32 && id.All(Uri.IsHexDigit); }
        static string PlayerKey(string matchId, string nickname) { return matchId + ":" + nickname; }
        static bool SameRoster(Roster a, Roster b)
        {
            Func<Roster, string> text = r => r.Ranked + "|" + string.Join("|", r.Players.Select(p => p.Name + ":" + p.Team).OrderBy(t => t, StringComparer.Ordinal));
            return a != null && a.Players != null && text(a) == text(b);
        }
        static bool IsLocked(string type, string key)
        {
            return Rows("EmergencyLock").Any(r => r["type"].ToString() == type && r["key"].ToString() == key && r["locked"].ToString() == "Y");
        }
        static bool ValidHero(string key)
        {
            return !string.IsNullOrEmpty(key) && !IsLocked("character", key)
                && Rows("Character").Any(r => r["itemType"].ToString() == "CHARACTER" && r["characterKey"].ToString() == key);
        }
        static int Config(string key, int fallback)
        {
            var row = FindRow("GameConfig", r => r["key"].ToString() == key);
            return row != null && int.TryParse(row["value"].ToString(), out int value) ? value : fallback;
        }
        static void Add(Dictionary<string, int> map, string key, int amount)
        {
            map.TryGetValue(key, out int old);
            map[key] = old + amount;
        }
        static string CallerNickname()
        {
            var user = Backend.BMember.GetUserInfoV2();
            if (!user.IsSuccess()) throw new Exception("user info failed");
            return user.GetReturnValuetoJSON()["row"]["nickname"]?.ToString() ?? string.Empty;
        }

        // ── 입장 확인 (매칭 버튼을 누를 때마다) ───────────────────────
        //   ① 아직 처리하지 않은 내 탈주 기록에 벌칙을 적용하고
        //   ② 벌칙 시간이 남았는지, 랭크라면 레벨·영웅 수를 확인한다.
        //   결과 : allowed, why = ban | level | heroes, banSeconds
        static async Task<Stream> CheckEntry(string mode)
        {
            if (mode != "CLASSIC" && mode != "ARCADE" && mode != "RANK") return Error("reject bad mode");
            string gamerId = CallerId();
            if (string.IsNullOrEmpty(gamerId)) return Error("user info failed");

            // 함수 실행 시간 제한이 있으므로 한 번에 2건까지. (남은 것은 다음 확인 때)
            for (int i = 0; i < 2; i++)
            {
                // reward_claimed = "이 참가자 줄은 처리 끝". 탈주자는 보상을 받지 않으므로 벌칙 처리 표시로 쓴다.
                var left = await Db.From<MatchPlayer>().Where(x => x.GamerId == gamerId && x.IsLeft == true && x.RewardClaimed == false).FirstOrDefault();
                if (left == null) break;
                string error = await ApplyLeave(left);
                if (error != null) return Error("failed: " + error);
            }

            var info = await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault();
            var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
            var rankRow = await LoadRank();
            if (info == null || inven == null || rankRow == null) return Error("no user data");

            string why = null;
            int banSeconds = info.BanUntil.HasValue ? (int)Math.Ceiling((info.BanUntil.Value - DateTime.UtcNow).TotalSeconds) : 0;
            if (banSeconds > 0) why = "ban";
            else if (mode == "RANK")
            {
                int owned = OwnedHeroCount(inven);
                if (info.Level < Config("rankMinLevel", 5)) why = "level";
                else if (owned < Config("rankMinHeroes", 4)) why = "heroes";
            }

            return Ok(new JObject
            {
                ["allowed"] = why == null, ["why"] = why ?? "", ["banSeconds"] = Math.Max(0, banSeconds),
                ["rankPoint"] = rankRow.RankPoint
            });
        }

        // 탈주 1건 처리. 아군이 나간 지 30초 넘게 지난 뒤에 나갔으면 벌칙은 면제 (패배는 반영)
        static async Task<string> ApplyLeave(MatchPlayer mine)
        {
            string key = mine.PlayerKey;
            string matchId = key.Substring(0, key.IndexOf(':'));
            string nickname = key.Substring(matchId.Length + 1);
            var session = await Db.From<MatchSession>().Where(x => x.MatchId == matchId).FirstOrDefault();

            bool exempt = false, voided = false, ranked = false;
            if (session != null && session.Roster != null && session.Roster.Players != null)
            {
                bool classic = session.Mode == "CLASSIC";
                ranked = classic && session.Roster.Ranked;
                int freeAfter = Config("leaveFreeAfterSec", 30);
                var stayed = new HashSet<int>();    // 끝까지 남은 사람이 있는 팀
                foreach (var p in session.Roster.Players)
                {
                    if (p.Name == nickname) continue;
                    string otherKey = PlayerKey(matchId, p.Name);
                    var other = await Db.From<MatchPlayer>().Where(x => x.PlayerKey == otherKey).FirstOrDefault();
                    if (other == null || !other.IsLeft) { stayed.Add(p.Team); continue; }
                    if (p.Team == mine.Team && other.LeftAt.HasValue && mine.LeftAt.HasValue
                        && (mine.LeftAt.Value - other.LeftAt.Value).TotalSeconds >= freeAfter) exempt = true;
                }
                // 팀 데스매치·폭탄에서 한 팀이 모두 나간 경기는 무효 (점수·전적 없음, 벌칙은 적용)
                voided = classic && stayed.Count < 2;
            }

            var info = await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault();
            var stats = await Db.From<UserStats>().OfCurrentUser().FirstOrDefault();
            var rankRow = await LoadRank();
            if (info == null || stats == null || rankRow == null) return "no user data";

            int playerRow = mine.Id;
            var tx = Db.Transaction()
                .From<MatchPlayer>().Where(x => x.Id == playerRow && x.RewardClaimed == false)   // 이미 처리했으면 전부 취소
                    .Set(x => x.RewardClaimed, true).Update();

            int count = info.LeaveCount, minutes = 0;
            if (!exempt)
            {
                // 24시간 안에 몇 번째 탈주인가 → LeavePenalty 차트의 제한 시간
                DateTime leftAt = mine.LeftAt ?? DateTime.UtcNow;
                DateTime? windowStart = info.LeaveWindowStart;
                if (!windowStart.HasValue || (leftAt - windowStart.Value).TotalHours >= Config("leaveWindowHours", 24))
                {
                    windowStart = leftAt;
                    count = 0;
                }
                count++;
                var table = Rows("LeavePenalty").OrderBy(r => Int(r, "leaveCount")).ToList();
                var row = table.LastOrDefault(r => Int(r, "leaveCount") <= count);
                if (row == null) return "no penalty chart";
                minutes = Int(row, "banMinutes");

                DateTime banUntil = DateTime.UtcNow.AddMinutes(minutes);
                if (info.BanUntil.HasValue && info.BanUntil.Value > banUntil) banUntil = info.BanUntil.Value;
                int infoId = info.Id, oldCount = info.LeaveCount;
                tx = tx.From<UserInfo>().OfCurrentUser().Where(x => x.Id == infoId && x.LeaveCount == oldCount)
                    .Set(x => x.LeaveCount, count).Set(x => x.LeaveWindowStart, windowStart).Set(x => x.BanUntil, banUntil).Update();
            }

            int addPoint = 0;
            if (!voided)
            {
                // 탈주자는 패배 : 전적에 1판을 더하고, 랭크 경기면 점수를 깎는다 (면제자는 덜 깎는다)
                int statsId = stats.Id, plays = stats.Plays, newPlays = plays + 1;
                tx = tx.From<UserStats>().OfCurrentUser().Where(x => x.Id == statsId && x.Plays == plays)
                    .Set(x => x.Plays, newPlays).Update();

                if (ranked)
                {
                    var lose = FindRow("MatchReward", r => r["mode"].ToString() == "CLASSIC" && r["result"].ToString() == "LOSE");
                    addPoint = exempt || lose == null ? Config("leaverTeamLosePoint", -10) : Int(lose, "rankPoint");
                    int rankId = rankRow.Id, oldPoint = rankRow.RankPoint, newPoint = Math.Max(0, oldPoint + addPoint);
                    string tier = rankRow.Tier, best = rankRow.BestTier;
                    UpdateTier(newPoint, ref tier, ref best);
                    tx = tx.From<UserRank>().OfCurrentUser().Where(x => x.Id == rankId && x.RankPoint == oldPoint)
                        .Set(x => x.RankPoint, newPoint).Set(x => x.Tier, tier).Set(x => x.BestTier, best).Update();
                }
            }

            var log = new GameLog
            {
                LogId = Guid.NewGuid().ToString("N"), LogType = "penalty", GamerId = mine.GamerId, MatchId = matchId, CreatedAt = DateTime.UtcNow,
                Data = new Dictionary<string, object>
                {
                    { "leaveCount", count }, { "banMinutes", minutes }, { "exempt", exempt }, { "void", voided }, { "rankPoint", addPoint }
                }
            };
            var done = await tx.From<GameLog>().Insert(log).Commit();
            if (done.Success && ranked && !voided) await RefreshLeaderboard();
            return done.Success ? null : done.Error.ToString();
        }

        static List<LitJson.JsonData> Tiers() { return Rows("Season").Where(r => Int(r, "seasonId") == 1).OrderBy(r => Int(r, "minPoint")).ToList(); }

        static void UpdateTier(int point, ref string tier, ref string best)
        {
            var tiers = Tiers();
            var now = tiers.LastOrDefault(r => Int(r, "minPoint") <= point);
            if (now == null) return;
            tier = now["tier"].ToString();
            string bestName = best;
            var bestRow = tiers.FirstOrDefault(r => r["tier"].ToString() == bestName);
            if (bestRow == null || Int(now, "minPoint") > Int(bestRow, "minPoint")) best = tier;
        }

        // ── 시즌 · 리더보드 ──────────────────────────────────────────
        //   시즌 번호 = Season 차트 1번 시즌의 startAt(정식 출시일, yyyy-MM-dd)부터 2개월마다 1씩 증가 (1일 0시, 한국 시간).
        //   startAt 이 '-' 이면 아직 출시 전이라 계속 1번 시즌. 콘솔 리더보드 SeasonRank 도 2개월마다 1일에 초기화된다.
        const string LeaderboardName = "SeasonRank";

        static int CurrentSeason(out string endDate)
        {
            endDate = "";
            var row = Rows("Season").FirstOrDefault(r => Int(r, "seasonId") == 1);
            DateTime start;
            if (row == null || !DateTime.TryParseExact(row["startAt"].ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
                return 1;
            var now = DateTime.UtcNow.AddHours(9);
            int months = (now.Year - start.Year) * 12 + now.Month - start.Month;
            int season = 1 + Math.Max(0, months) / 2;
            endDate = new DateTime(start.Year, start.Month, 1).AddMonths(season * 2).ToString("yyyy-MM-dd");
            return season;
        }

        // 내 랭크 줄 읽기. 새 시즌이 시작됐으면 점수를 1000 으로 되돌린다 (최고 티어는 남긴다)
        static async Task<UserRank> LoadRank()
        {
            var rank = await Db.From<UserRank>().OfCurrentUser().FirstOrDefault();
            if (rank == null) return null;
            int season = CurrentSeason(out _);
            if (rank.SeasonId >= season) return rank;

            int id = rank.Id, old = rank.SeasonId, point = 1000;
            string tier = rank.Tier, unused = rank.BestTier;
            UpdateTier(point, ref tier, ref unused);
            await Db.From<UserRank>().OfCurrentUser().Where(x => x.Id == id && x.SeasonId == old)
                .Set(x => x.SeasonId, season).Set(x => x.RankPoint, point).Set(x => x.Tier, tier).Update();
            return await Db.From<UserRank>().OfCurrentUser().FirstOrDefault();
        }

        static string LeaderboardUuid()
        {
            var list = Backend.Leaderboard.User.GetLeaderboards();
            if (!list.IsSuccess()) return null;
            var found = list.GetLeaderboardTableList().FirstOrDefault(x => x.title == LeaderboardName);
            return found == null ? null : found.uuid;
        }

        // 랭크 점수가 바뀐 뒤 리더보드에 반영 (실패해도 경기 보상은 이미 저장됐고, 다음 랭크 경기 때 다시 반영된다)
        static async Task RefreshLeaderboard()
        {
            try
            {
                var row = await Db.From<UserRank>().OfCurrentUser().FirstOrDefault();
                string uuid = row == null ? null : LeaderboardUuid();
                if (uuid == null) return;
                var param = new Param();
                param.Add("rank_point", row.RankPoint);
                var bro = Backend.Leaderboard.User.UpdateMyDataAndRefreshLeaderboard(uuid, "user_rank", row.Id.ToString(), param);
                if (!bro.IsSuccess()) Console.WriteLine("leaderboard update failed " + bro);
            }
            catch (Exception e) { Console.WriteLine("leaderboard update failed " + e.Message); }
        }

        static async Task<Stream> RankState()
        {
            var rank = await LoadRank();
            var stats = await Db.From<UserStats>().OfCurrentUser().FirstOrDefault();
            if (rank == null || stats == null) return Error("no user data");
            string endDate;
            int season = CurrentSeason(out endDate);

            var tiers = new JArray();
            foreach (var r in Tiers()) tiers.Add(new JObject { ["tier"] = r["tier"].ToString(), ["minPoint"] = Int(r, "minPoint") });

            var rewards = new JArray();
            foreach (var r in Rows("SeasonReward"))
                rewards.Add(new JObject { ["name"] = r["itemName"].ToString(), ["gold"] = Int(r, "gold"), ["jem"] = Int(r, "jem") });

            var top = new JArray();
            int myRank = 0;
            string board = "none";   // none = 리더보드 없음, ok = 읽음
            string uuid = LeaderboardUuid();
            if (uuid != null)
            {
                board = "ok";
                var list = Backend.Leaderboard.User.GetLeaderboard(uuid, 100);
                if (list.IsSuccess())
                    foreach (var user in list.GetUserLeaderboardList())
                        top.Add(new JObject { ["rank"] = ToInt(user.rank), ["nickname"] = user.nickname, ["point"] = ToInt(user.score) });
                var mine = Backend.Leaderboard.User.GetMyLeaderboard(uuid);   // 아직 랭크 경기를 안 했으면 실패 = 순위 없음
                if (mine.IsSuccess())
                {
                    var me = mine.GetUserLeaderboardList().FirstOrDefault();
                    if (me != null) myRank = ToInt(me.rank);
                }
            }

            return Ok(new JObject
            {
                ["season"] = season, ["endDate"] = endDate, ["rankPoint"] = rank.RankPoint,
                ["tier"] = rank.Tier ?? "", ["bestTier"] = rank.BestTier ?? "",
                ["plays"] = stats.Plays, ["wins"] = stats.Wins,
                ["winPoint"] = RankPointOf("WIN"), ["losePoint"] = RankPointOf("LOSE"),
                ["minLevel"] = Config("rankMinLevel", 5), ["minHeroes"] = Config("rankMinHeroes", 4),
                ["myRank"] = myRank, ["board"] = board, ["top"] = top, ["tiers"] = tiers, ["rewards"] = rewards
            });
        }

        static int RankPointOf(string result)
        {
            var row = FindRow("MatchReward", r => r["mode"].ToString() == "CLASSIC" && r["result"].ToString() == result);
            return row == null ? 0 : Int(row, "rankPoint");
        }

        static int ToInt(string text)
        {
            double value;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? (int)value : 0;
        }

        // ── 튜토리얼 / 프로필 ────────────────────────────────────────
        static async Task<Stream> Tutorial()
        {
            var info = await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault();
            if (info == null) return Error("no user data");
            if (!info.TutorialDone)
            {
                int id = info.Id;
                await Db.From<UserInfo>().OfCurrentUser().Where(x => x.Id == id).Set(x => x.TutorialDone, true).Update();
            }
            return Ok(new JObject { ["tutorialDone"] = true });
        }

        static async Task<Stream> Profile(string nickname)
        {
            var stats = await Db.From<UserStats>().Where(x => x.Nickname == nickname).FirstOrDefault();
            return stats == null ? Error("no profile") : Ok(new JObject { ["level"] = stats.Level });
        }

        // ── 보상 지급 (우편 · 쿠폰 공통) ─────────────────────────────
        class Reward
        {
            public int Gold, Jem;
            public readonly List<KeyValuePair<string, int>> Heroes = new List<KeyValuePair<string, int>>();   // (영웅, 중복일 때 골드)

            // 지급할 수 있는 아이템이면 담고 true
            public bool Add(LitJson.JsonData item, int count)
            {
                if (item == null || !item.IsObject) return false;
                string type = Text(item, "itemType").ToUpperInvariant();
                if (type.Length == 0)   // 쿠폰 아이템 : 이름으로 구분
                {
                    string name = (item.ContainsKey("itemName") ? Text(item, "itemName") : Text(item, "itemID")).ToLowerInvariant();
                    type = name == "골드" || name == "gold" ? "GOLD" : name == "젬" || name == "jem" || name == "gem" ? "JEM" : "";
                }
                if (type == "BUNDLE")   // 시즌 순위 보상 : 골드+젬 묶음
                {
                    int.TryParse(Text(item, "gold"), out int gold);
                    int.TryParse(Text(item, "jem"), out int jem);
                    Gold = checked(Gold + Math.Max(0, gold) * Math.Max(0, count));
                    Jem = checked(Jem + Math.Max(0, jem) * Math.Max(0, count));
                    return true;
                }
                if (type == "GOLD") { Gold = checked(Gold + Math.Max(0, count)); return true; }
                if (type == "JEM") { Jem = checked(Jem + Math.Max(0, count)); return true; }
                if (type == "CHARACTER" && Text(item, "characterKey").Length > 0)
                {
                    int.TryParse(Text(item, "dupeGold"), out int dupe);
                    for (int i = 0; i < Math.Max(1, count); i++) Heroes.Add(new KeyValuePair<string, int>(Text(item, "characterKey"), dupe));
                    return true;
                }
                return false;
            }

            public void Merge(Reward other) { Gold += other.Gold; Jem += other.Jem; Heroes.AddRange(other.Heroes); }

            static string Text(LitJson.JsonData obj, string key) { return obj.ContainsKey(key) && obj[key] != null ? obj[key].ToString().Trim() : ""; }
        }

        static async Task<JObject> Grant(Reward reward, string reason)
        {
            string error = "";
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
                var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
                if (wallet == null || inven == null) { error = "no user data"; break; }

                var owned = inven.OwnedCharacters ?? new HashSet<string>();
                var added = new JArray();
                int addGold = reward.Gold;
                foreach (var hero in reward.Heroes)
                {
                    if (owned.Contains(hero.Key)) addGold += hero.Value;
                    else { owned.Add(hero.Key); added.Add(hero.Key); }
                }

                int gold = wallet.Gold, jem = wallet.Jem, walletId = wallet.Id, invenId = inven.Id;
                int newGold = checked(gold + addGold), newJem = checked(jem + reward.Jem);

                var tx = Db.Transaction().From<GameLog>().Insert(Log(reason, addGold, reward.Jem, newGold, newJem));
                if (addGold != 0 || reward.Jem != 0)
                    tx = tx.From<UserCurrency>().OfCurrentUser()
                        .Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                        .Set(x => x.Gold, newGold).Set(x => x.Jem, newJem).Update();
                if (added.Count > 0)
                    tx = tx.From<UserInventory>().OfCurrentUser().Where(x => x.Id == invenId).Set(x => x.OwnedCharacters, owned).Update();

                var result = await tx.Commit();
                if (result.Success)
                    return new JObject
                    {
                        ["gold"] = newGold, ["jem"] = newJem, ["heroes"] = Heroes(owned),
                        ["addGold"] = addGold, ["addJem"] = reward.Jem, ["addHeroes"] = added
                    };
                error = result.Error;
            }

            // 우편·쿠폰은 이미 사용 처리됐으므로, 지급하지 못한 내용을 남겨 운영자가 보상할 수 있게 한다
            var failed = Log("GRANT FAILED " + reason + " : " + error + " heroes=" + string.Join(",", reward.Heroes.Select(h => h.Key)), reward.Gold, reward.Jem, 0, 0);
            failed.LogType = "grant_failed";
            await Db.From<GameLog>().Insert(failed);
            return null;
        }

        // ── 시즌 패스 · 일일 미션 ─────────────────────────────────────
        //   패스 레벨 = 쌓은 XP ÷ 레벨당 XP (최대 = PassReward 차트의 마지막 레벨)
        //   일일 미션은 한국 시간 0시에 초기화. 진행도는 경기 보상을 받을 때 서버가 올린다.
        static async Task<UserPass> LoadPass()
        {
            int season = CurrentSeason(out _);
            var pass = await Db.From<UserPass>().OfCurrentUser().FirstOrDefault();
            if (pass != null)
            {
                if (pass.SeasonId >= season) return pass;
                // 새 시즌 : 패스 XP·프리미엄·받은 보상을 처음부터
                int id = pass.Id, old = pass.SeasonId;
                await Db.From<UserPass>().OfCurrentUser().Where(x => x.Id == id && x.SeasonId == old)
                    .Set(x => x.SeasonId, season).Set(x => x.Xp, 0).Set(x => x.Premium, false)
                    .Set(x => x.ClaimedFree, new HashSet<int>()).Set(x => x.ClaimedPremium, new HashSet<int>()).Update();
                return await Db.From<UserPass>().OfCurrentUser().FirstOrDefault();
            }
            await Db.From<UserPass>().OfCurrentUser().Insert(new UserPass
            {
                SeasonId = season, Xp = 0, Premium = false, ClaimedFree = new HashSet<int>(), ClaimedPremium = new HashSet<int>()
            });
            return await Db.From<UserPass>().OfCurrentUser().FirstOrDefault();
        }

        static int MissionProgress(UserMission mission, bool sameDay, string missionId, string type, int goal)
        {
            if (type == "ATTEND") return goal;   // 이 함수를 부른 것 자체가 오늘 접속
            if (!sameDay || mission.Progress == null) return 0;
            mission.Progress.TryGetValue(missionId, out int value);
            return Math.Min(value, goal);
        }

        static JObject PassBody(UserPass pass, UserMission mission)
        {
            var rewards = new JArray();
            int maxLevel = 0;
            foreach (var r in Rows("PassReward").OrderBy(r => Int(r, "level")))
            {
                maxLevel = Math.Max(maxLevel, Int(r, "level"));
                var line = new JObject { ["level"] = Int(r, "level") };
                foreach (var side in new[] { "free", "premium" })
                {
                    string item = r[side + "Item"].ToString();
                    line[side + "Item"] = item;
                    line[side + "Amount"] = Int(r, side + "Amount");
                    line[side + "Type"] = ItemType(item);
                    line[side + "Name"] = ItemName(item);
                }
                rewards.Add(line);
            }

            bool sameDay = mission != null && mission.Date == Today();
            var missions = new JArray();
            foreach (var r in Rows("Mission"))
            {
                string id = r["missionId"].ToString();
                int goal = Int(r, "goal");
                missions.Add(new JObject
                {
                    ["id"] = id, ["title"] = r["description"].ToString(), ["goal"] = goal, ["passXp"] = Int(r, "passXp"),
                    ["progress"] = MissionProgress(mission, sameDay, id, r["type"].ToString(), goal),
                    ["claimed"] = sameDay && mission.Claimed != null && mission.Claimed.ContainsKey(id)
                });
            }

            int perLevel = Math.Max(1, Config("passXpPerLevel", 1000));
            return new JObject
            {
                ["season"] = pass.SeasonId, ["level"] = Math.Min(maxLevel, pass.Xp / perLevel),
                ["xp"] = pass.Xp >= maxLevel * perLevel ? perLevel : pass.Xp % perLevel,
                ["perLevel"] = perLevel, ["price"] = Config("passPremiumJem", 550), ["premium"] = pass.Premium,
                ["claimedFree"] = new JArray((pass.ClaimedFree ?? new HashSet<int>()).Cast<object>().ToArray()),
                ["claimedPremium"] = new JArray((pass.ClaimedPremium ?? new HashSet<int>()).Cast<object>().ToArray()),
                ["rewards"] = rewards, ["missions"] = missions
            };
        }

        static LitJson.JsonData ItemRow(string itemId) { return FindRow("Character", r => r["itemId"].ToString() == itemId); }
        static string ItemType(string item)
        {
            if (item == "gold") return "GOLD";
            if (item == "jem") return "JEM";
            var row = ItemRow(item);
            return row != null ? row["itemType"].ToString() : "";
        }
        static string ItemName(string item)
        {
            if (item == "gold") return "골드";
            if (item == "jem") return "젬";
            var row = ItemRow(item);
            return row != null ? row["itemName"].ToString() : item;
        }

        static async Task<Stream> PassState()
        {
            var pass = await LoadPass();
            if (pass == null) return Error("no user data");
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            return Ok(new JObject { ["pass"] = PassBody(pass, mission) });
        }

        static async Task<Stream> ClaimMission(string missionId)
        {
            var row = FindRow("Mission", r => r["missionId"].ToString() == missionId);
            if (row == null) return Error("unknown mission");
            var pass = await LoadPass();
            if (pass == null) return Error("no user data");
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();

            string today = Today();
            bool sameDay = mission != null && mission.Date == today;
            var claimed = sameDay && mission.Claimed != null ? mission.Claimed : new Dictionary<string, int>();
            if (claimed.ContainsKey(missionId)) return Error("already claimed");
            int goal = Int(row, "goal");
            if (MissionProgress(mission, sameDay, missionId, row["type"].ToString(), goal) < goal) return Error("not achieved");
            claimed[missionId] = 1;

            int passId = pass.Id, oldXp = pass.Xp, gain = Int(row, "passXp"), newXp = checked(oldXp + gain);
            var tx = Db.Transaction().From<UserPass>().OfCurrentUser().Where(x => x.Id == passId && x.Xp == oldXp)
                .Set(x => x.Xp, newXp).Update();
            if (mission == null)
                tx = tx.From<UserMission>().OfCurrentUser().Insert(new UserMission
                {
                    Date = today, Progress = new Dictionary<string, int>(), Claimed = claimed, AdGold = 0, AdJem = 0
                });
            else
            {
                int rowId = mission.Id;
                var query = tx.From<UserMission>().OfCurrentUser().Where(x => x.Id == rowId)
                    .Set(x => x.Date, today).Set(x => x.Claimed, claimed);
                if (!sameDay) query = query.Set(x => x.Progress, new Dictionary<string, int>()).Set(x => x.AdGold, 0).Set(x => x.AdJem, 0);
                tx = query.Update();
            }
            var done = await tx.Commit();
            if (!done.Success) return Error("failed: " + done.Error);

            pass.Xp = newXp;
            if (mission == null) mission = new UserMission { Date = today, Claimed = claimed };
            else
            {
                if (!sameDay) mission.Progress = null;
                mission.Date = today;
                mission.Claimed = claimed;
            }
            return Ok(new JObject { ["pass"] = PassBody(pass, mission), ["addXp"] = gain });
        }

        static async Task<Stream> BuyPass()
        {
            int price = Config("passPremiumJem", 550);
            if (price <= 0) return Error("bad chart");
            var pass = await LoadPass();
            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            if (pass == null || wallet == null) return Error("no user data");
            if (pass.Premium) return Error("already owned");
            if (wallet.Jem < price) return Error("not enough jem");

            int gold = wallet.Gold, jem = wallet.Jem, newJem = jem - price, walletId = wallet.Id, passId = pass.Id;
            var done = await Db.Transaction()
                .From<UserCurrency>().OfCurrentUser().Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                    .Set(x => x.Jem, newJem).Update()
                .From<UserPass>().OfCurrentUser().Where(x => x.Id == passId && x.Premium == false)
                    .Set(x => x.Premium, true).Update()
                .From<GameLog>().Insert(Log("buyPass", 0, -price, gold, newJem))
                .Commit();
            if (!done.Success) return Error("failed: " + done.Error);

            pass.Premium = true;
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            return Ok(new JObject { ["gold"] = gold, ["jem"] = newJem, ["pass"] = PassBody(pass, mission) });
        }

        // 받을 수 있는 보상을 한 번에 모두 받는다 (여러 번 눌러도 같은 보상이 두 번 지급되지 않는다)
        static async Task<Stream> ClaimPass()
        {
            var pass = await LoadPass();
            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
            if (pass == null || wallet == null || inven == null) return Error("no user data");

            int level = pass.Xp / Math.Max(1, Config("passXpPerLevel", 1000));
            var free = pass.ClaimedFree ?? new HashSet<int>();
            var premium = pass.ClaimedPremium ?? new HashSet<int>();
            var heroes = inven.OwnedCharacters ?? new HashSet<string>();
            var skins = inven.OwnedSkins ?? new HashSet<string>();
            int addGold = 0, addJem = 0, count = 0;
            var items = new JArray();
            bool newHero = false, newSkin = false;

            foreach (var r in Rows("PassReward").OrderBy(r => Int(r, "level")))
            {
                int rowLevel = Int(r, "level");
                if (rowLevel > level) break;
                foreach (var side in new[] { "free", "premium" })
                {
                    var list = side == "free" ? free : premium;
                    if ((side == "premium" && !pass.Premium) || list.Contains(rowLevel)) continue;
                    string item = r[side + "Item"].ToString();
                    int amount = Int(r, side + "Amount");
                    string type = ItemType(item);
                    if (type == "GOLD") addGold += amount;
                    else if (type == "JEM") addJem += amount;
                    else if (type == "CHARACTER")
                    {
                        var row = ItemRow(item);
                        string key = row["characterKey"].ToString();
                        if (heroes.Contains(key)) addGold += Int(row, "dupeGold");   // 이미 있으면 원래 가격만큼 골드
                        else { heroes.Add(key); newHero = true; items.Add(ItemName(item)); }
                    }
                    else if (type.EndsWith("SKIN"))
                    {
                        if (!skins.Contains(item)) { skins.Add(item); newSkin = true; items.Add(ItemName(item)); }
                    }
                    else continue;   // 차트에 없는 아이템은 받은 것으로 표시하지 않는다
                    list.Add(rowLevel);
                    count++;
                }
            }
            if (count == 0) return Error("nothing to claim");

            int gold = wallet.Gold, jem = wallet.Jem, walletId = wallet.Id, invenId = inven.Id, passId = pass.Id, oldXp = pass.Xp;
            int newGold = checked(gold + addGold), newJem = checked(jem + addJem);
            var tx = Db.Transaction()
                .From<UserCurrency>().OfCurrentUser().Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                    .Set(x => x.Gold, newGold).Set(x => x.Jem, newJem).Update()
                .From<UserPass>().OfCurrentUser().Where(x => x.Id == passId && x.Xp == oldXp)
                    .Set(x => x.ClaimedFree, free).Set(x => x.ClaimedPremium, premium).Update();
            if (newHero || newSkin)
                tx = tx.From<UserInventory>().OfCurrentUser().Where(x => x.Id == invenId)
                    .Set(x => x.OwnedCharacters, heroes).Set(x => x.OwnedSkins, skins).Update();
            var done = await tx.From<GameLog>().Insert(Log("claimPass", addGold, addJem, newGold, newJem)).Commit();
            if (!done.Success) return Error("failed: " + done.Error);

            pass.ClaimedFree = free;
            pass.ClaimedPremium = premium;
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            return Ok(new JObject
            {
                ["gold"] = newGold, ["jem"] = newJem, ["heroes"] = Heroes(heroes),
                ["addGold"] = addGold, ["addJem"] = addJem, ["addItems"] = items, ["pass"] = PassBody(pass, mission)
            });
        }

        // ── 7일 연속 출석 (AttendanceReward 차트) ────────────────────
        //   어제도 받았으면 다음 일차, 하루라도 빠졌거나 7일을 다 채웠으면 1일차부터
        static int AttendDayToday(UserMission mission, out bool claimed)
        {
            claimed = false;
            if (mission == null || string.IsNullOrEmpty(mission.AttendDate)) return 1;
            int last = mission.AttendDay;
            if (mission.AttendDate == Today()) { claimed = true; return last; }
            string yesterday = DateTime.UtcNow.AddHours(9).AddDays(-1).ToString("yyyy-MM-dd");
            int days = Rows("AttendanceReward").Count;
            return mission.AttendDate == yesterday && last < days ? last + 1 : 1;
        }

        static JObject AttendanceBody(int day, bool claimed)
        {
            var rewards = new JArray();
            foreach (var r in Rows("AttendanceReward").OrderBy(r => Int(r, "day")))
                rewards.Add(new JObject { ["day"] = Int(r, "day"), ["currency"] = r["currency"].ToString(), ["amount"] = Int(r, "amount") });
            return new JObject { ["day"] = day, ["claimed"] = claimed, ["rewards"] = rewards };
        }

        static async Task<Stream> AttendanceState()
        {
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            int day = AttendDayToday(mission, out bool claimed);
            return Ok(new JObject { ["attendance"] = AttendanceBody(day, claimed) });
        }

        static async Task<Stream> ClaimAttendance()
        {
            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            if (wallet == null) return Error("no user data");
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();
            int day = AttendDayToday(mission, out bool claimed);
            if (claimed) return Error("already claimed");
            var row = FindRow("AttendanceReward", r => Int(r, "day") == day);
            if (row == null) return Error("bad chart");
            bool isGold = row["currency"].ToString() == "gold";
            int amount = Int(row, "amount");
            if (amount <= 0) return Error("bad chart");

            int gold = wallet.Gold, jem = wallet.Jem, walletId = wallet.Id;
            int newGold = isGold ? checked(gold + amount) : gold;
            int newJem = isGold ? jem : checked(jem + amount);
            string today = Today();

            // 재화 값이 조건이라, 동시에 두 번 눌러도 한 번만 지급된다
            var tx = Db.Transaction().From<UserCurrency>().OfCurrentUser()
                .Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                .Set(x => x.Gold, newGold).Set(x => x.Jem, newJem).Update();
            if (mission == null)
                tx = tx.From<UserMission>().OfCurrentUser().Insert(new UserMission
                {
                    Date = today, Progress = new Dictionary<string, int>(), Claimed = new Dictionary<string, int>(),
                    AdGold = 0, AdJem = 0, AttendDay = day, AttendDate = today
                });
            else
            {
                int rowId = mission.Id, oldDay = mission.AttendDay;
                tx = tx.From<UserMission>().OfCurrentUser().Where(x => x.Id == rowId && x.AttendDay == oldDay)
                    .Set(x => x.AttendDay, day).Set(x => x.AttendDate, today).Update();
            }
            var done = await tx.From<GameLog>().Insert(Log("attendance " + day, newGold - gold, newJem - jem, newGold, newJem)).Commit();
            if (!done.Success) return Error("failed: " + done.Error);
            return Ok(new JObject { ["gold"] = newGold, ["jem"] = newJem, ["attendance"] = AttendanceBody(day, true) });
        }

        // ── 영웅 구매 ────────────────────────────────────────────────
        static async Task<Stream> BuyHero(string heroKey, string currency)
        {
            if (currency != "gold" && currency != "jem") return Error("bad currency");

            var row = FindRow("Character", r => r["itemType"].ToString() == "CHARACTER" && r["characterKey"].ToString() == heroKey);
            if (row == null || row["onSale"].ToString() != "Y" || row["lockYn"].ToString() == "Y") return Error("not on sale");

            int price = int.Parse(row[currency == "gold" ? "priceGold" : "priceJem"].ToString());
            if (price <= 0) return Error("not on sale");

            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
            if (wallet == null || inven == null) return Error("no user data");

            var owned = inven.OwnedCharacters ?? new HashSet<string>();
            if (owned.Contains(heroKey)) return Error("already owned");

            int gold = wallet.Gold, jem = wallet.Jem;
            if ((currency == "gold" ? gold : jem) < price) return Error("not enough " + currency);

            int newGold = currency == "gold" ? gold - price : gold;
            int newJem = currency == "jem" ? jem - price : jem;
            owned.Add(heroKey);

            int walletId = wallet.Id, invenId = inven.Id;
            var result = await Db.Transaction()
                .From<UserCurrency>().OfCurrentUser()
                    .Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)   // 그 사이 값이 바뀌면 전부 취소
                    .Set(x => x.Gold, newGold).Set(x => x.Jem, newJem).Update()
                .From<UserInventory>().OfCurrentUser()
                    .Where(x => x.Id == invenId)
                    .Set(x => x.OwnedCharacters, owned).Update()
                .From<GameLog>().Insert(Log("buyHero " + heroKey, newGold - gold, newJem - jem, newGold, newJem))
                .Commit();

            if (!result.Success) return Error("failed: " + result.Error);
            return Ok(new JObject { ["gold"] = newGold, ["jem"] = newJem, ["heroKey"] = heroKey, ["heroes"] = Heroes(owned) });
        }

        // ── 젬 → 골드 ────────────────────────────────────────────────
        static async Task<Stream> ExchangeGem(string itemId)
        {
            var row = FindRow("GemExchange", r => r["itemId"].ToString() == itemId);
            if (row == null) return Error("unknown item");
            int add = int.Parse(row["gold"].ToString());
            int cost = int.Parse(row["jemPrice"].ToString());
            if (add <= 0 || cost <= 0) return Error("bad chart");

            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            if (wallet == null) return Error("no user data");
            int gold = wallet.Gold, jem = wallet.Jem, id = wallet.Id;
            if (jem < cost) return Error("not enough jem");
            int newGold = checked(gold + add), newJem = jem - cost;

            var result = await Db.Transaction()
                .From<UserCurrency>().OfCurrentUser()
                    .Where(x => x.Id == id && x.Gold == gold && x.Jem == jem)
                    .Set(x => x.Gold, newGold).Set(x => x.Jem, newJem).Update()
                .From<GameLog>().Insert(Log("exchangeGem " + itemId, add, -cost, newGold, newJem))
                .Commit();

            if (!result.Success) return Error("failed: " + result.Error);
            return Ok(new JObject { ["gold"] = newGold, ["jem"] = newJem });
        }

        // ── 광고 보상 ────────────────────────────────────────────────
        static async Task<Stream> AdReward(string itemId)
        {
            var row = FindRow("AdReward", r => r["itemId"].ToString() == itemId);
            if (row == null) return Error("unknown item");
            bool isGold = row["currency"].ToString() == "gold";
            int amount = int.Parse(row["amount"].ToString());
            int limit = int.Parse(row["dailyLimit"].ToString());

            var wallet = await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault();
            if (wallet == null) return Error("no user data");
            var mission = await Db.From<UserMission>().OfCurrentUser().FirstOrDefault();

            string today = Today();
            bool sameDay = mission != null && mission.Date == today;
            int usedGold = sameDay ? mission.AdGold : 0;
            int usedJem = sameDay ? mission.AdJem : 0;
            if ((isGold ? usedGold : usedJem) >= limit) return Error("daily limit");
            if (isGold) usedGold++; else usedJem++;

            int gold = wallet.Gold, jem = wallet.Jem, walletId = wallet.Id;
            int newGold = isGold ? checked(gold + amount) : gold;
            int newJem = isGold ? jem : checked(jem + amount);

            var tx = Db.Transaction()
                .From<UserCurrency>().OfCurrentUser()
                    .Where(x => x.Id == walletId && x.Gold == gold && x.Jem == jem)
                    .Set(x => x.Gold, newGold).Set(x => x.Jem, newJem).Update();

            if (mission == null)
            {
                tx = tx.From<UserMission>().OfCurrentUser().Insert(new UserMission
                {
                    Date = today, Progress = new Dictionary<string, int>(), Claimed = new Dictionary<string, int>(),
                    AdGold = usedGold, AdJem = usedJem
                });
            }
            else
            {
                int missionId = mission.Id, oldGold = mission.AdGold, oldJem = mission.AdJem;
                var query = tx.From<UserMission>().OfCurrentUser()
                    .Where(x => x.Id == missionId && x.AdGold == oldGold && x.AdJem == oldJem)
                    .Set(x => x.Date, today).Set(x => x.AdGold, usedGold).Set(x => x.AdJem, usedJem);
                if (!sameDay)   // 날짜가 바뀌면 일일 미션 진행도도 새로 시작
                    query = query.Set(x => x.Progress, new Dictionary<string, int>()).Set(x => x.Claimed, new Dictionary<string, int>());
                tx = query.Update();
            }

            var result = await tx.From<GameLog>().Insert(Log("adReward " + itemId, newGold - gold, newJem - jem, newGold, newJem)).Commit();
            if (!result.Success) return Error("failed: " + result.Error);
            return Ok(new JObject { ["gold"] = newGold, ["jem"] = newJem, ["adGold"] = usedGold, ["adJem"] = usedJem, ["added"] = amount });
        }

        // ── 장착 ────────────────────────────────────────────────────
        static async Task<Stream> Equip(string slot, string itemId)
        {
            var inven = await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault();
            if (inven == null) return Error("no user data");

            if (slot == "frame")
            {
                if (itemId != "frame_basic" && (inven.OwnedProfileItems == null || !inven.OwnedProfileItems.Contains(itemId))) return Error("not owned");
                inven.ProfileFrameId = itemId;

                var stats = await Db.From<UserStats>().OfCurrentUser().FirstOrDefault();   // 남에게 보이는 프로필
                if (stats != null)
                {
                    int statsId = stats.Id;
                    await Db.From<UserStats>().OfCurrentUser().Where(x => x.Id == statsId).Set(x => x.Frame, itemId).Update();
                }
            }
            else if (slot == "icon")
            {
                if (inven.OwnedCharacters == null || !inven.OwnedCharacters.Contains(itemId)) return Error("not owned");
                inven.ProfileIconId = itemId;
            }
            else if (slot == "favoriteHero")
            {
                if (inven.OwnedCharacters == null || !inven.OwnedCharacters.Contains(itemId)) return Error("not owned");
                inven.FavoriteCharacterId = itemId;
            }
            else return Error("unknown slot");

            int id = inven.Id;
            await Db.From<UserInventory>().OfCurrentUser().Where(x => x.Id == id)
                .Set(x => x.ProfileIconId, inven.ProfileIconId).Set(x => x.ProfileFrameId, inven.ProfileFrameId)
                .Set(x => x.FavoriteCharacterId, inven.FavoriteCharacterId).Update();
            return Ok(new JObject { ["slot"] = slot, ["itemId"] = itemId });
        }

        // ── 도움 함수 ────────────────────────────────────────────────
        static string Arg(string key)
        {
            return Backend.HasKey(key) ? Backend.Content[key].ToString() : string.Empty;
        }

        static readonly Dictionary<string, List<LitJson.JsonData>> Charts = new Dictionary<string, List<LitJson.JsonData>>();
        static BackEnd.Content.BackendContentTableReturnObject chartList;

        // 콘솔 차트의 모든 줄
        static List<LitJson.JsonData> Rows(string chartName)
        {
            if (Charts.TryGetValue(chartName, out var saved)) return saved;
            if (chartList == null)
            {
                var list = Backend.CDN.Content.Table.Get();
                if (!list.IsSuccess()) throw new Exception("chart list: " + list);
                chartList = list;
            }
            var targets = chartList.GetContentTableItemList().FindAll(c => c.chartName == chartName);
            if (targets.Count == 0) throw new Exception("chart not found: " + chartName);
            var content = Backend.CDN.Content.Get(targets);
            if (!content.IsSuccess()) throw new Exception("chart read: " + content);
            var rows = content.GetContentList().First().contentJson;
            var result = new List<LitJson.JsonData>();
            for (int i = 0; i < rows.Count; i++) result.Add(rows[i]);
            Charts[chartName] = result;
            return result;
        }

        static LitJson.JsonData FindRow(string chartName, Func<LitJson.JsonData, bool> match)
        {
            return Rows(chartName).FirstOrDefault(match);
        }

        static int Int(LitJson.JsonData row, string key) { return int.Parse(row[key].ToString()); }
        static int Count(LitJson.JsonData entry) { return entry.ContainsKey("itemCount") ? Int(entry, "itemCount") : 1; }
        static string Today() { return DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd"); }   // 한국 날짜
        static JArray Heroes(HashSet<string> owned) { return new JArray((owned ?? new HashSet<string>()).ToArray()); }

        static string Hash(string text)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-", "");
        }

        // 함수를 부른 유저의 gamerId
        static string CallerId()
        {
            var user = Backend.BMember.GetUserInfoV2();
            return user.IsSuccess() ? user.GetReturnValuetoJSON()["row"]["gamerId"].ToString() : string.Empty;
        }

        static GameLog Log(string reason, int goldChange, int jemChange, int gold, int jem)
        {
            return new GameLog
            {
                LogId = Guid.NewGuid().ToString("N"), LogType = "currency", GamerId = CallerId(), CreatedAt = DateTime.UtcNow,
                Data = new Dictionary<string, object>
                {
                    { "reason", reason }, { "goldChange", goldChange }, { "jemChange", jemChange }, { "gold", gold }, { "jem", jem }
                }
            };
        }

        static Stream Ok(JObject body) { body["result"] = "ok"; return Backend.StringToStream(body.ToString()); }
        static Stream Error(string message) { return Backend.StringToStream(new JObject { ["error"] = message }.ToString()); }
    }

    // ── 콘솔 테이블과 같은 모델 ─────────────────────────────────────────
    [Table("user_currency", TableType.UserTable)]
    public class UserCurrency : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("gold", DatabaseType.Int32, NotNull = true)] public int Gold { get; set; } = 1000;
        [Column("jem", DatabaseType.Int32, NotNull = true)] public int Jem { get; set; } = 0;
    }

    [Table("user_inventory", TableType.UserTable)]
    public class UserInventory : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        // 주의: 뒤끝 서버 도구는 List<문자/숫자> 를 읽다가 오류가 난다. 그래서 값 목록 칸은 HashSet 을 쓴다.
        [Column("owned_characters", DatabaseType.Json)] public HashSet<string> OwnedCharacters { get; set; }
        [Column("owned_skins", DatabaseType.Json)] public HashSet<string> OwnedSkins { get; set; }
        [Column("owned_profile_items", DatabaseType.Json)] public HashSet<string> OwnedProfileItems { get; set; }
        [Column("equipped", DatabaseType.Json)] public Dictionary<string, string> Equipped { get; set; }
        [Column("profile_icon_id", DatabaseType.String)] public string ProfileIconId { get; set; }
        [Column("profile_frame_id", DatabaseType.String, NotNull = true)] public string ProfileFrameId { get; set; } = "frame_basic";
        [Column("favorite_character_id", DatabaseType.String)] public string FavoriteCharacterId { get; set; }
    }

    [Table("user_stats", TableType.UserTable)]
    public class UserStats : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("nickname", DatabaseType.String)] public string Nickname { get; set; }
        [Column("level", DatabaseType.Int32, NotNull = true)] public int Level { get; set; } = 1;
        [Column("tier", DatabaseType.String)] public string Tier { get; set; }
        [Column("icon", DatabaseType.String)] public string Icon { get; set; }
        [Column("frame", DatabaseType.String)] public string Frame { get; set; }
        [Column("plays", DatabaseType.Int32, NotNull = true)] public int Plays { get; set; } = 0;
        [Column("wins", DatabaseType.Int32, NotNull = true)] public int Wins { get; set; } = 0;
        [Column("kills", DatabaseType.Int32, NotNull = true)] public int Kills { get; set; } = 0;
        [Column("deaths", DatabaseType.Int32, NotNull = true)] public int Deaths { get; set; } = 0;
    }

    [Table("user_mission", TableType.UserTable)]
    public class UserMission : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("date", DatabaseType.String)] public string Date { get; set; }
        [Column("progress", DatabaseType.Json)] public Dictionary<string, int> Progress { get; set; }
        [Column("claimed", DatabaseType.Json)] public Dictionary<string, int> Claimed { get; set; }
        [Column("ad_gold", DatabaseType.Int32, NotNull = true)] public int AdGold { get; set; } = 0;
        [Column("ad_jem", DatabaseType.Int32, NotNull = true)] public int AdJem { get; set; } = 0;
        [Column("attend_day", DatabaseType.Int32, NotNull = true)] public int AttendDay { get; set; } = 0;
        [Column("attend_date", DatabaseType.String)] public string AttendDate { get; set; }
    }

    [Table("user_pass", TableType.UserTable)]
    public class UserPass : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("season_id", DatabaseType.Int32, NotNull = true)] public int SeasonId { get; set; } = 1;
        [Column("xp", DatabaseType.Int32, NotNull = true)] public int Xp { get; set; } = 0;
        [Column("premium", DatabaseType.Bool, NotNull = true)] public bool Premium { get; set; } = false;
        [Column("claimed_free", DatabaseType.Json)] public HashSet<int> ClaimedFree { get; set; }
        [Column("claimed_premium", DatabaseType.Json)] public HashSet<int> ClaimedPremium { get; set; }
    }

    [Table("game_log", TableType.FlexibleTable)]
    public class GameLog : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("log_id", DatabaseType.String)] public string LogId { get; set; }
        [Column("log_type", DatabaseType.String)] public string LogType { get; set; }
        [Column("gamer_id", DatabaseType.String)] public string GamerId { get; set; }
        [Column("match_id", DatabaseType.String)] public string MatchId { get; set; }
        [Column("data", DatabaseType.Json)] public Dictionary<string, object> Data { get; set; }
        [Column("created_at", DatabaseType.DateTime)] public DateTime? CreatedAt { get; set; }
    }

    [Table("user_info", TableType.UserTable)]
    public class UserInfo : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("level", DatabaseType.Int32, NotNull = true)] public int Level { get; set; } = 1;
        [Column("exp", DatabaseType.Int32, NotNull = true)] public int Exp { get; set; } = 0;
        [Column("tutorial_done", DatabaseType.Bool, NotNull = true)] public bool TutorialDone { get; set; } = false;
        [Column("leave_count", DatabaseType.Int32, NotNull = true)] public int LeaveCount { get; set; } = 0;
        [Column("leave_window_start", DatabaseType.DateTime)] public DateTime? LeaveWindowStart { get; set; }
        [Column("ban_until", DatabaseType.DateTime)] public DateTime? BanUntil { get; set; }
    }

    [Table("user_rank", TableType.UserTable)]
    public class UserRank : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("nickname", DatabaseType.String)] public string Nickname { get; set; }
        [Column("season_id", DatabaseType.Int32, NotNull = true)] public int SeasonId { get; set; } = 1;
        [Column("rank_point", DatabaseType.Int32, NotNull = true)] public int RankPoint { get; set; } = 1000;
        [Column("tier", DatabaseType.String)] public string Tier { get; set; }
        [Column("best_tier", DatabaseType.String)] public string BestTier { get; set; }
    }

    [Table("match_session", TableType.FlexibleTable)]
    public class MatchSession : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("match_id", DatabaseType.String)] public string MatchId { get; set; }
        [Column("mode", DatabaseType.String)] public string Mode { get; set; }
        [Column("map", DatabaseType.String)] public string Map { get; set; }
        [Column("roster", DatabaseType.Json)] public Roster Roster { get; set; }
        [Column("started_at", DatabaseType.DateTime)] public DateTime? StartedAt { get; set; }
        [Column("status", DatabaseType.String)] public string Status { get; set; }
    }

    // match_session.roster 칸에 JSON 으로 저장되는 참가자 명단
    public class Roster
    {
        public bool Ranked { get; set; }
        public List<RosterPlayer> Players { get; set; }
    }

    public class RosterPlayer
    {
        public string Name { get; set; }
        public int Team { get; set; }
    }

    [Table("match_player", TableType.FlexibleTable)]
    public class MatchPlayer : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("player_key", DatabaseType.String)] public string PlayerKey { get; set; }
        [Column("team", DatabaseType.Int32)] public int? Team { get; set; }
        [Column("character_key", DatabaseType.String)] public string CharacterKey { get; set; }
        [Column("gamer_id", DatabaseType.String)] public string GamerId { get; set; }
        [Column("report_hash", DatabaseType.String)] public string ReportHash { get; set; }
        [Column("result", DatabaseType.String)] public string Result { get; set; }
        [Column("kills", DatabaseType.Int32, NotNull = true)] public int Kills { get; set; } = 0;
        [Column("deaths", DatabaseType.Int32, NotNull = true)] public int Deaths { get; set; } = 0;
        [Column("reward_claimed", DatabaseType.Bool, NotNull = true)] public bool RewardClaimed { get; set; } = false;
        [Column("is_left", DatabaseType.Bool, NotNull = true)] public bool IsLeft { get; set; } = false;
        [Column("left_at", DatabaseType.DateTime)] public DateTime? LeftAt { get; set; }
    }

    [Table("user_hero_mastery", TableType.UserTable)]
    public class UserHeroMastery : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("character_key", DatabaseType.String)] public string CharacterKey { get; set; }
        [Column("level", DatabaseType.Int32, NotNull = true)] public int Level { get; set; } = 1;
        [Column("xp", DatabaseType.Int32, NotNull = true)] public int Xp { get; set; } = 0;
        [Column("plays", DatabaseType.Int32, NotNull = true)] public int Plays { get; set; } = 0;
        [Column("wins", DatabaseType.Int32, NotNull = true)] public int Wins { get; set; } = 0;
    }

    [Table("user_purchase", TableType.UserTable)]
    public class UserPurchase : BaseModel
    {
        [PrimaryKey(AutoIncrement = true)]
        [Column("id", DatabaseType.Int32, NotNull = true)] public int Id { get; set; }
        [Column("order_id", DatabaseType.String)] public string OrderId { get; set; }
        [Column("token_hash", DatabaseType.String)] public string TokenHash { get; set; }
        [Column("product_id", DatabaseType.String)] public string ProductId { get; set; }
        [Column("jem", DatabaseType.Int32, NotNull = true)] public int Jem { get; set; } = 0;
        [Column("status", DatabaseType.String)] public string Status { get; set; }
        [Column("processed_at", DatabaseType.DateTime)] public DateTime? ProcessedAt { get; set; }
    }
}
