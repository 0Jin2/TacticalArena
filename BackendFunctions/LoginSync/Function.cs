using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Amazon.Lambda.Core;
using BackEnd;
using BACKND.Database;
using BACKND.Database.Exceptions;
using Newtonsoft.Json.Linq;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.Json.JsonSerializer))]

namespace BackendFunction
{
    // LoginSync : 로그인한 유저의 기본 데이터가 없으면 만든다. 이미 있으면 아무것도 바꾸지 않는다.
    public class BFunc
    {
        static readonly Client Db = new Client("01a2bb9b-f231-7c33-b675-e99bfdb8bf18");

        public async Task<Stream> Function(Stream stream, ILambdaContext context)
        {
            try { Backend.Initialize(ref stream); }
            catch (Exception e) { return Result("error", "initialize " + e.Message); }

            try
            {
                var created = new JArray();

                if (await Db.From<UserInfo>().OfCurrentUser().FirstOrDefault() == null)
                {
                    await Db.From<UserInfo>().OfCurrentUser().Insert(new UserInfo());
                    created.Add("user_info");
                }

                if (await Db.From<UserCurrency>().OfCurrentUser().FirstOrDefault() == null)
                {
                    await Db.From<UserCurrency>().OfCurrentUser().Insert(new UserCurrency());   // 골드 1000, 젬 0
                    created.Add("user_currency");
                }

                if (await Db.From<UserInventory>().OfCurrentUser().FirstOrDefault() == null)
                {
                    await Db.From<UserInventory>().OfCurrentUser().Insert(new UserInventory
                    {
                        OwnedCharacters = new HashSet<string> { "ChulWoo", "JinHyuk", "SeoHee" },
                        OwnedSkins = new HashSet<string>(),
                        OwnedProfileItems = new HashSet<string> { "frame_basic" },
                        Equipped = new Dictionary<string, string>()
                    });
                    created.Add("user_inventory");
                }

                string nickname = null;
                var user = Backend.BMember.GetUserInfoV2();
                if (user.IsSuccess())
                    nickname = user.GetReturnValuetoJSON()["row"]["nickname"]?.ToString();

                if (await Db.From<UserStats>().OfCurrentUser().FirstOrDefault() == null)
                {
                    await Db.From<UserStats>().OfCurrentUser().Insert(new UserStats { Nickname = nickname, Frame = "frame_basic" });
                    created.Add("user_stats");
                }

                if (await Db.From<UserRank>().OfCurrentUser().FirstOrDefault() == null)
                {
                    await Db.From<UserRank>().OfCurrentUser().Insert(new UserRank { Nickname = nickname });   // 점수 1000
                    created.Add("user_rank");
                }

                var ok = new JObject { ["result"] = "ok", ["created"] = created };
                return Backend.StringToStream(ok.ToString());
            }
            catch (DatabaseException e)
            {
                return Result("error", "database " + e.FailureKind + ": " + e.Message);
            }
            catch (Exception e)
            {
                return Result("error", e.Message);
            }
        }

        static Stream Result(string key, string message)
        {
            return Backend.StringToStream(new JObject { [key] = message }.ToString());
        }
    }

    // ── 아래 모델은 뒤끝 콘솔 테이블의 칸 이름/형식과 똑같아야 한다 ──────────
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
}
