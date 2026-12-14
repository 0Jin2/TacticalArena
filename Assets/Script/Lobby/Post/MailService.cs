using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BackEnd;
using LitJson;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// MailService : 우편 데이터 담당 (서버 통신 + 목록 보관 + 새 우편 표시 + 보상 지급)
//
//   UI 가 아니라서 오브젝트에 붙이지 않습니다. MailboxUI(우편 팝업), MailBadge(새 우편 표시)가 불러 씁니다.
//
//   우편 종류 : 관리자 우편(Admin) / 쿠폰 우편(Coupon) / 랭킹 보상 우편(Rank)  ※ 유저끼리 보내는 우편은 사용 안 함
//
//   서버 호출을 아끼는 방법 (뒤끝은 호출 횟수만큼 비용이 듭니다)
//     1) 우편 목록은 "우편 팝업을 열 때"만 불러온다. (종류별 1번씩 = 3번)
//        → 로비 화면에서 주기적으로 묻지 않는다.
//        → 이미 불러오는 중에 또 부르면 새로 부르지 않고 같은 결과를 나눠 받는다.
//     2) 우편 버튼의 ! 표시는 앱을 켜고 로비에 처음 들어올 때 1번만 목록을 확인한다.
//        (보상을 받지 않은 우편이 우편함에 하나라도 남아 있으면 항상 켜짐. 읽었는지는 상관없음)
//        그 뒤에는 뒤끝 실시간 알림(새 우편 생성 알림)이 오면 서버에 묻지 않고 표시만 켠다.
//     3) 우편을 받으면 뒤끝이 그 우편을 자동으로 지우므로, 목록을 다시 불러오지 않고 화면에서만 뺀다.
//     4) [모두 받기]는 종류별 "한 번에 받기"(1번 호출)를 쓴다.
//     5) 골드와 젬은 합쳐서 한 번에 저장한다. (읽기 1 + 저장 1)
//
//   같은 우편이 두 번 보이지 않게 : 우편마다 "종류:inDate" 를 이름표로 써서 사전(Dictionary)에 한 번만 담는다.
//
//   지금 우편으로 지급할 수 있는 아이템 : GOLD(골드), JEM(젬), CHARACTER(캐릭터, 이미 있으면 dupeGold 만큼 골드)
//     그 밖의 종류(스킨, 프로필, 이모트, 경험치 등)가 들어 있는 우편은 [받기]를 잠가 둔다.
//     (받았는데 지급할 곳이 없어 아이템이 사라지는 일을 막기 위해)
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>우편에 붙은 보상 1개 (뒤끝 차트의 한 줄 + 개수)</summary>
public class MailReward
{
    public string itemId;        // 차트 itemId
    public string itemType;      // 차트 itemType (대문자) : GOLD, JEM, CHARACTER ...
    public string itemName;      // 화면에 보일 이름
    public string iconKey;       // ItemIconDatabase 에서 그림을 찾을 이름표
    public string grade;         // Standard / Rare / Epic / Legend
    public string characterKey;  // CHARACTER 일 때 게임의 캐릭터 키 (ChulWoo 등)
    public int dupeGold;         // 이미 가진 캐릭터일 때 대신 줄 골드
    public int count;            // 개수

    /// <summary>지금 버전에서 지급할 수 있는 아이템인가</summary>
    public bool CanGrant { get { return MailService.CanGrant(this); } }
}

/// <summary>우편 1통</summary>
public class MailData
{
    public PostType type;
    public string inDate;               // 뒤끝이 붙여 준 우편 고유값
    public string title;
    public string content;
    public string sender;               // 보낸 사람 (운영팀 / 쿠폰 / 랭킹 보상)
    public DateTime sentDate;           // 보낸 시각 (UTC)
    public DateTime expirationDate;     // 사라지는 시각 (UTC, 없으면 DateTime.MaxValue)
    public readonly List<MailReward> rewards = new List<MailReward>();

    public string Key { get { return MailService.MakeKey(type, inDate); } }

    /// <summary>모든 보상을 지금 지급할 수 있는가 (하나라도 못 주면 받기를 잠근다)</summary>
    public bool CanClaim
    {
        get
        {
            foreach (MailReward reward in rewards)
                if (!reward.CanGrant) return false;
            return true;
        }
    }
}

public static class MailService
{
    /// <summary>불러올 우편 종류 (유저 우편은 사용하지 않음)</summary>
    public static readonly PostType[] MailTypes = { PostType.Admin, PostType.Coupon, PostType.Rank };

    /// <summary>종류별로 한 번에 불러올 최대 개수</summary>
    public const int FetchLimit = 100;

    public const string LockedMessage = "업데이트 후 받을 수 있어요.";

    // ── 목록 (같은 우편은 한 번만) ──
    private static readonly Dictionary<string, MailData> mailMap = new Dictionary<string, MailData>();
    private static readonly List<MailData> sortedMails = new List<MailData>();
    private static string cacheOwner;   // 목록 주인 (계정이 바뀌면 비운다)
    private static readonly HashSet<string> claimedKeys = new HashSet<string>();   // 이번 실행에서 받은 우편 (늦게 도착한 목록에 다시 끼지 않게)

    /// <summary>현재 우편 목록 (최근에 온 것부터)</summary>
    public static IReadOnlyList<MailData> Mails { get { return sortedMails; } }

    public static bool IsRefreshing { get; private set; }
    public static bool IsClaiming { get; private set; }
    public static bool HasLoaded { get; private set; }
    public static float LastRefreshTime { get; private set; } = -9999f;

    /// <summary>우편 목록이 바뀌었을 때 (불러오기 / 받기 후)</summary>
    public static event Action MailsChanged;
    /// <summary>우편 버튼 ! 표시를 켜야 하는지 바뀌었을 수 있을 때 (목록이 바뀌거나 새 우편 알림이 왔을 때)</summary>
    public static event Action<bool> BadgeChanged;
    /// <summary>실시간 알림으로 새 우편이 왔을 때</summary>
    public static event Action NewMailArrived;

    // ── 새 우편 표시 ──
    private static bool pendingNew;                     // 실시간 알림으로 새 우편이 왔다는 표시
    private static string seenOwner;
    private static HashSet<string> seenKeys;            // 이미 본 우편 (기기에 저장)
    private static string lobbyCheckedUser;             // 이번 실행에서 로비 첫 확인을 한 계정

    private static readonly List<Action<bool>> refreshWaiters = new List<Action<bool>>();

    // ─────────────────────────────────────────────────────────────────────
    // 우편 버튼 ! 표시 / 줄의 NEW 표시
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 우편 버튼의 ! 표시를 켜야 하는가 : 보상을 받지 않은 우편이 우편함에 남아 있거나, 실시간 알림으로 새 우편이 왔을 때.
    /// (받은 우편은 뒤끝이 지우므로 "우편함에 우편이 남아 있다" = "아직 안 받은 우편이 있다")
    /// </summary>
    public static bool HasUnclaimed
    {
        get
        {
            if (!CheckOwner()) return false;
            return pendingNew || mailMap.Count > 0;
        }
    }

    /// <summary>실시간 알림 대기 중 (팝업을 열면 서버에서 새로 불러와야 함)</summary>
    public static bool HasPendingNew { get { return pendingNew; } }

    /// <summary>아직 안 본 우편인가 (목록 줄의 NEW 표시용. ! 표시와는 관계없음)</summary>
    public static bool IsNew(MailData mail)
    {
        if (mail == null) return false;
        EnsureSeenLoaded();
        return !seenKeys.Contains(mail.Key);
    }

    /// <summary>우편 하나를 "읽음"으로 기록한다 (우편함에서 그 우편을 눌러 내용을 봤을 때 → 그 줄의 NEW 꺼짐)</summary>
    public static void MarkSeen(MailData mail)
    {
        if (mail == null) return;
        EnsureSeenLoaded();
        if (!seenKeys.Add(mail.Key)) return;
        SaveSeen();
    }

    /// <summary>우편함에서 서버 목록을 새로 받아 왔으면 실시간 알림 대기 표시는 끈다 (새 우편은 이제 목록에 들어 있음)</summary>
    public static void ClearPending()
    {
        if (!pendingNew) return;
        pendingNew = false;
        RaiseBadge();
    }

    /// <summary>
    /// 로비에 들어올 때 부른다. 앱을 켠 뒤 계정마다 처음 한 번만 서버에 목록을 묻는다.
    /// (그 뒤로는 실시간 알림으로만 새 우편을 알아챈다)
    /// </summary>
    public static void CheckOnLobbyEnter()
    {
        string user = CurrentUser();
        if (string.IsNullOrEmpty(user)) return;
        CheckOwner();
        RetryPendingGrant();

        if (lobbyCheckedUser == user)
        {
            RaiseBadge();
            return;
        }
        lobbyCheckedUser = user;
        Refresh(ok => RaiseBadge());
    }

    /// <summary>
    /// 뒤끝 실시간 알림에서 "새 우편이 생겼다"고 알려 줄 때 부른다. 어느 스레드에서 불러도 된다.
    /// 서버에 묻지 않고 표시만 켠다. (목록은 우편 팝업을 열 때 불러온다)
    /// </summary>
    public static void NotifyNewPost()
    {
        GameSettingsRuntime.RunOnMainThread(() =>
        {
            pendingNew = true;
            RaiseBadge();
            if (NewMailArrived != null) NewMailArrived();
        });
    }

    private static void RaiseBadge()
    {
        if (BadgeChanged != null) BadgeChanged(HasUnclaimed);
    }

    // ─────────────────────────────────────────────────────────────────────
    // 목록 불러오기
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 서버에서 우편 목록을 새로 불러온다. (관리자 / 쿠폰 / 랭킹 3종류를 동시에 요청)
    /// 이미 불러오는 중이면 새로 요청하지 않고, 진행 중인 결과를 같이 받는다.
    /// done(true) = 한 종류라도 불러오기 성공
    /// </summary>
    public static void Refresh(Action<bool> done = null)
    {
        if (done != null) refreshWaiters.Add(done);
        if (IsRefreshing) return;

        if (!CheckOwner())
        {
            FinishRefresh(false);
            return;
        }

        GameSettingsRuntime.Ensure();
        IsRefreshing = true;

        int remaining = MailTypes.Length;
        var results = new Dictionary<PostType, JsonData>();

        foreach (PostType type in MailTypes)
        {
            PostType postType = type;
            Backend.UPost.GetPostList(postType, FetchLimit, bro => GameSettingsRuntime.RunOnMainThread(() =>
            {
                if (bro != null && bro.IsSuccess())
                {
                    JsonData json = SafeJson(bro);
                    if (json != null) results[postType] = json;
                }
                else
                {
                    Debug.LogWarning("[MailService] " + postType + " 우편 불러오기 실패: " + bro);
                }

                remaining--;
                if (remaining > 0) return;

                bool ok = results.Count > 0;
                if (ok) Merge(results);
                IsRefreshing = false;
                if (ok)
                {
                    HasLoaded = true;
                    LastRefreshTime = Time.unscaledTime;
                }
                FinishRefresh(ok);
            }));
        }
    }

    private static void FinishRefresh(bool ok)
    {
        var waiters = new List<Action<bool>>(refreshWaiters);
        refreshWaiters.Clear();
        if (MailsChanged != null) MailsChanged();
        foreach (Action<bool> waiter in waiters)
        {
            try { waiter(ok); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }

    /// <summary>불러온 결과를 목록에 합친다. 불러오기에 성공한 종류만 바꾸고, 실패한 종류는 예전 목록을 그대로 둔다.</summary>
    private static void Merge(Dictionary<PostType, JsonData> results)
    {
        DateTime now = DateTime.UtcNow;
        foreach (KeyValuePair<PostType, JsonData> pair in results)
        {
            PostType type = pair.Key;
            var fresh = new Dictionary<string, MailData>();

            JsonData list = Child(pair.Value, "postList");
            if (list != null && list.IsArray)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    MailData mail = ParsePost(list[i], type);
                    if (mail == null || mail.expirationDate <= now) continue;   // 기간이 지난 우편은 빼기
                    if (claimedKeys.Contains(mail.Key)) continue;               // 방금 받은 우편은 빼기
                    fresh[mail.Key] = mail;                                     // 같은 우편이 두 번 와도 하나만
                }
            }

            // 이 종류의 예전 우편 중 서버에 없는 것은 지우고, 새 목록으로 바꾼다
            var remove = new List<string>();
            foreach (KeyValuePair<string, MailData> old in mailMap)
                if (old.Value.type == type && !fresh.ContainsKey(old.Key)) remove.Add(old.Key);
            foreach (string key in remove) mailMap.Remove(key);
            foreach (KeyValuePair<string, MailData> item in fresh) mailMap[item.Key] = item.Value;
        }

        RebuildSorted();
        if (results.Count == MailTypes.Length) PruneSeen();   // 전부 성공했을 때만 오래된 "봤음" 기록 정리
    }

    private static void RebuildSorted()
    {
        sortedMails.Clear();
        sortedMails.AddRange(mailMap.Values);
        sortedMails.Sort((a, b) =>
        {
            int c = b.sentDate.CompareTo(a.sentDate);                   // 최근에 온 우편이 위
            return c != 0 ? c : string.CompareOrdinal(b.inDate, a.inDate);
        });
        RaiseBadge();   // 우편이 늘거나 줄면(받기 포함) ! 표시 다시 확인
    }

    private static void RemoveMail(string key)
    {
        claimedKeys.Add(key);
        if (mailMap.Remove(key)) RebuildSorted();
    }

    // ─────────────────────────────────────────────────────────────────────
    // 받기
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>우편 1통 받기. done(성공, 안내 문구)</summary>
    public static void Claim(MailData mail, Action<bool, string> done)
    {
        if (mail == null || IsClaiming)
        {
            if (done != null) done(false, null);
            return;
        }
        if (!mail.CanClaim)
        {
            if (done != null) done(false, LockedMessage);
            return;
        }

        IsClaiming = true;
        ReceiveOne(mail, (ok, rewards, failMessage) =>
        {
            if (!ok)
            {
                IsClaiming = false;
                if (MailsChanged != null) MailsChanged();
                if (done != null) done(false, failMessage);
                return;
            }

            if (MailsChanged != null) MailsChanged();
            Grant(rewards, (granted, summary) =>
            {
                IsClaiming = false;
                if (done != null)
                {
                    if (!granted) done(false, "보상 지급 중 문제가 생겼어요. 로비에 다시 들어오면 다시 지급을 시도해요.");
                    else done(true, string.IsNullOrEmpty(summary) ? "우편을 확인했어요." : "받았어요!  " + summary);
                }
            });
        });
    }

    /// <summary>
    /// 받을 수 있는 우편 모두 받기. done(성공, 안내 문구)
    /// 한 종류의 우편이 전부 받을 수 있는 것이면 "한 번에 받기"(서버 호출 1번)를 쓰고,
    /// 잠긴 우편이 섞여 있으면 받을 수 있는 것만 하나씩 받는다.
    /// </summary>
    public static void ClaimAll(Action<bool, string> done)
    {
        if (IsClaiming)
        {
            if (done != null) done(false, null);
            return;
        }

        int lockedCount = 0;
        var steps = new List<Action<Action>>();
        var allRewards = new List<MailReward>();
        int claimedCount = 0;
        bool anyFail = false;

        foreach (PostType type in MailTypes)
        {
            var ofType = new List<MailData>();
            var claimable = new List<MailData>();
            foreach (MailData mail in sortedMails)
            {
                if (mail.type != type) continue;
                ofType.Add(mail);
                if (mail.CanClaim) claimable.Add(mail);
                else lockedCount++;
            }
            if (claimable.Count == 0) continue;

            // 새 우편 알림이 와 있으면 목록에 없는 우편까지 받아질 수 있으므로 "한 번에 받기"를 쓰지 않는다
            bool useAll = claimable.Count > 1 && claimable.Count == ofType.Count && !pendingNew;
            if (useAll)
            {
                PostType postType = type;
                List<MailData> group = claimable;
                steps.Add(next => ReceiveAllOfType(postType, group, (ok, rewards) =>
                {
                    if (ok) { allRewards.AddRange(rewards); claimedCount += group.Count; }
                    else anyFail = true;
                    next();
                }));
            }
            else
            {
                foreach (MailData mail in claimable)
                {
                    MailData target = mail;
                    steps.Add(next => ReceiveOne(target, (ok, rewards, failMessage) =>
                    {
                        if (ok) { allRewards.AddRange(rewards); claimedCount++; }
                        else anyFail = true;
                        next();
                    }));
                }
            }
        }

        if (steps.Count == 0)
        {
            if (done != null) done(false, lockedCount > 0 ? "지금 받을 수 있는 우편이 없어요. (" + LockedMessage + ")" : "받을 우편이 없어요.");
            return;
        }

        IsClaiming = true;
        RunSteps(steps, 0, () =>
        {
            if (MailsChanged != null) MailsChanged();
            Grant(allRewards, (granted, summary) =>
            {
                IsClaiming = false;
                if (done == null) return;
                if (!granted)
                {
                    done(false, "보상 지급 중 문제가 생겼어요. 로비에 다시 들어오면 다시 지급을 시도해요.");
                    return;
                }
                var sb = new StringBuilder();
                if (claimedCount > 0)
                {
                    sb.Append("우편 ").Append(claimedCount).Append("개를 받았어요!");
                    if (!string.IsNullOrEmpty(summary)) sb.Append("  ").Append(summary);
                }
                else sb.Append("우편을 받지 못했어요. 잠시 후 다시 시도해 주세요.");
                if (anyFail && claimedCount > 0) sb.Append("\n(일부 우편은 받지 못했어요)");
                if (lockedCount > 0) sb.Append("\n(업데이트 후 받을 수 있는 우편 ").Append(lockedCount).Append("개는 남겨 두었어요)");
                done(claimedCount > 0, sb.ToString());
            });
        });
    }

    private static void RunSteps(List<Action<Action>> steps, int index, Action finished)
    {
        if (index >= steps.Count)
        {
            finished();
            return;
        }
        steps[index](() => RunSteps(steps, index + 1, finished));
    }

    /// <summary>우편 1통을 서버에서 받는다 (뒤끝이 받은 우편을 자동 삭제). 성공하면 목록에서도 뺀다.</summary>
    private static void ReceiveOne(MailData mail, Action<bool, List<MailReward>, string> done)
    {
        Backend.UPost.ReceivePostItem(mail.type, mail.inDate, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (bro == null || !bro.IsSuccess())
            {
                bool gone = bro != null && bro.GetStatusCode() == "404";
                if (gone) RemoveMail(mail.Key);   // 이미 받았거나 기간이 지나 서버에 없는 우편
                Debug.LogWarning("[MailService] 우편 받기 실패: " + bro);
                done(false, null, gone ? "이미 받았거나 기간이 지난 우편이에요." : "우편을 받지 못했어요. 잠시 후 다시 시도해 주세요.");
                return;
            }

            List<MailReward> rewards = ParseReceivedRewards(SafeJson(bro));
            if (rewards.Count == 0) rewards = new List<MailReward>(mail.rewards);   // 응답에서 못 읽으면 목록에 있던 보상으로
            RemoveMail(mail.Key);
            done(true, rewards, null);
        }));
    }

    /// <summary>한 종류의 우편을 한 번에 받는다 (서버 호출 1번)</summary>
    private static void ReceiveAllOfType(PostType type, List<MailData> group, Action<bool, List<MailReward>> done)
    {
        Backend.UPost.ReceivePostItemAll(type, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (bro == null || !bro.IsSuccess())
            {
                Debug.LogWarning("[MailService] " + type + " 우편 모두 받기 실패: " + bro);
                done(false, null);
                return;
            }

            List<MailReward> rewards = ParseReceivedRewards(SafeJson(bro));
            if (rewards.Count == 0)
            {
                foreach (MailData mail in group) rewards.AddRange(mail.rewards);
            }

            // 이 종류의 우편은 서버에서 전부 지워졌으므로 목록에서도 뺀다
            var remove = new List<string>();
            foreach (KeyValuePair<string, MailData> pair in mailMap)
                if (pair.Value.type == type) remove.Add(pair.Key);
            foreach (string key in remove)
            {
                claimedKeys.Add(key);
                mailMap.Remove(key);
            }
            RebuildSorted();
            done(true, rewards);
        }));
    }

    // ─────────────────────────────────────────────────────────────────────
    // 보상 지급
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>지금 버전에서 지급할 수 있는 보상인가</summary>
    public static bool CanGrant(MailReward reward)
    {
        if (reward == null) return false;
        switch (reward.itemType)
        {
            case "GOLD":
            case "JEM":
                return UserInfoManager.Instance != null;
            case "CHARACTER":
                return !string.IsNullOrEmpty(reward.characterKey) && UserCharacterDataManager.Instance != null && UserInfoManager.Instance != null;
            default:
                return false;
        }
    }

    /// <summary>받은 보상을 실제로 지급한다. done(성공, "골드 1,000 · 젬 50" 같은 안내 글)</summary>
    private static void Grant(List<MailReward> rewards, Action<bool, string> done)
    {
        int gold = 0;
        int jem = 0;
        var unlocked = new List<string>();
        var names = new List<string>();
        UserCharacterDataManager characters = UserCharacterDataManager.Instance;

        foreach (MailReward reward in rewards)
        {
            int count = Mathf.Max(0, reward.count);
            switch (reward.itemType)
            {
                case "GOLD":
                    gold += count;
                    break;
                case "JEM":
                    jem += count;
                    break;
                case "CHARACTER":
                    for (int i = 0; i < Mathf.Max(1, count); i++)
                    {
                        bool locked = characters != null && characters.IsCharacterLocked(reward.characterKey);
                        if (locked && !unlocked.Contains(reward.characterKey))
                        {
                            unlocked.Add(reward.characterKey);
                            names.Add("캐릭터 " + reward.itemName);
                        }
                        else
                        {
                            gold += Mathf.Max(0, reward.dupeGold);   // 이미 가진 캐릭터 → 골드로 바꿔서 지급
                        }
                    }
                    break;
                default:
                    Debug.LogWarning("[MailService] 지급 방법이 없는 아이템: " + reward.itemId + " (" + reward.itemType + ")");
                    break;
            }
        }

        // 캐릭터 잠금 해제 (캐릭터마다 저장 1번)
        if (characters != null)
            foreach (string key in unlocked) characters.UnlockCharacter(key);

        var parts = new List<string>();
        if (gold > 0) parts.Add("골드 " + gold.ToString("N0"));
        if (jem > 0) parts.Add("젬 " + jem.ToString("N0"));
        parts.AddRange(names);
        string summary = string.Join(" · ", parts.ToArray());

        if (gold <= 0 && jem <= 0)
        {
            done(true, summary);
            return;
        }

        // 골드·젬은 합쳐서 한 번에 저장. 실패하면 기기에 적어 두고 다음에 로비에 들어올 때 다시 시도한다.
        SavePendingGrant(gold, jem);
        AddCurrencyWithRetry(gold, jem, 1, ok =>
        {
            if (ok) ClearPendingGrant();
            done(ok, summary);
        });
    }

    private static void AddCurrencyWithRetry(int gold, int jem, int retries, Action<bool> done)
    {
        UserInfoManager info = UserInfoManager.Instance;
        if (info == null)
        {
            done(false);
            return;
        }
        info.AddCurrency(gold, jem,
            () => GameSettingsRuntime.RunOnMainThread(() => done(true)),
            () => GameSettingsRuntime.RunOnMainThread(() =>
            {
                if (retries > 0) AddCurrencyWithRetry(gold, jem, retries - 1, done);
                else done(false);
            }));
    }

    private static string PendingKey()
    {
        return "TAA_MailPendingGrant_" + CurrentUser();
    }

    private static void SavePendingGrant(int gold, int jem)
    {
        PlayerPrefs.SetString(PendingKey(), gold + "," + jem);
        PlayerPrefs.Save();
    }

    private static void ClearPendingGrant()
    {
        PlayerPrefs.DeleteKey(PendingKey());
        PlayerPrefs.Save();
    }

    /// <summary>지난번에 저장하지 못한 골드·젬이 있으면 다시 지급한다</summary>
    private static void RetryPendingGrant()
    {
        string raw = PlayerPrefs.GetString(PendingKey(), "");
        if (string.IsNullOrEmpty(raw) || UserInfoManager.Instance == null) return;
        string[] parts = raw.Split(',');
        int gold, jem;
        if (parts.Length != 2 || !int.TryParse(parts[0], out gold) || !int.TryParse(parts[1], out jem))
        {
            ClearPendingGrant();
            return;
        }
        AddCurrencyWithRetry(gold, jem, 0, ok =>
        {
            if (ok)
            {
                ClearPendingGrant();
                Debug.Log("[MailService] 지난번에 지급하지 못한 우편 보상을 지급했어요. 골드 " + gold + " / 젬 " + jem);
            }
        });
    }

    // ─────────────────────────────────────────────────────────────────────
    // JSON 읽기
    // ─────────────────────────────────────────────────────────────────────

    public static string MakeKey(PostType type, string inDate)
    {
        return type + ":" + inDate;
    }

    private static MailData ParsePost(JsonData post, PostType type)
    {
        if (post == null || !post.IsObject) return null;
        string inDate = Str(post, "inDate");
        if (string.IsNullOrEmpty(inDate)) return null;

        var mail = new MailData();
        mail.type = type;
        mail.inDate = inDate;
        mail.title = FirstNonEmpty(Str(post, "title"), "(제목 없음)");
        mail.content = Str(post, "content") ?? "";
        mail.sentDate = ParseDate(FirstNonEmpty(Str(post, "sentDate"), inDate), DateTime.MinValue);
        mail.expirationDate = ParseDate(Str(post, "expirationDate"), DateTime.MaxValue);

        switch (type)
        {
            case PostType.Coupon: mail.sender = "쿠폰"; break;
            case PostType.Rank: mail.sender = "랭킹 보상"; break;
            default: mail.sender = FirstNonEmpty(Str(post, "author"), "운영팀"); break;
        }

        JsonData items = Child(post, "items");
        if (items != null && items.IsArray)
        {
            for (int i = 0; i < items.Count; i++)
            {
                MailReward reward = ParseRewardEntry(items[i]);
                if (reward != null) mail.rewards.Add(reward);
            }
        }
        else if (Child(post, "item") != null)
        {
            MailReward reward = ParseRewardEntry(post);   // 예전 형식 : 아이템 1개
            if (reward != null) mail.rewards.Add(reward);
        }
        return mail;
    }

    /// <summary>{ "item": {차트 한 줄}, "itemCount": 개수 } 형태를 보상으로 바꾼다</summary>
    private static MailReward ParseRewardEntry(JsonData entry)
    {
        JsonData item = Child(entry, "item");
        if (item == null || !item.IsObject) return null;

        var reward = new MailReward();
        reward.itemId = FirstNonEmpty(Str(item, "itemId"), Str(item, "itemID"), Str(item, "itemName"));
        reward.itemName = FirstNonEmpty(Str(item, "itemName"), reward.itemId, "아이템");
        reward.itemType = (Str(item, "itemType") ?? "").Trim().ToUpperInvariant();
        reward.iconKey = FirstNonEmpty(Str(item, "iconKey"), reward.itemId);
        reward.grade = Str(item, "grade") ?? "";
        reward.characterKey = Str(item, "characterKey");
        int.TryParse(Str(item, "dupeGold") ?? "0", out reward.dupeGold);

        int count;
        if (!int.TryParse(Str(entry, "itemCount") ?? "1", out count)) count = 1;
        reward.count = Mathf.Max(0, count);

        // itemType 칸이 없는 예전 차트 : 이름으로 골드/젬 구분 (쿠폰 창과 같은 규칙)
        if (string.IsNullOrEmpty(reward.itemType))
        {
            string key = FirstNonEmpty(reward.itemId, reward.itemName, "").Trim().ToLowerInvariant();
            if (key == "gold" || key == "골드") reward.itemType = "GOLD";
            else if (key == "jem" || key == "gem" || key == "젬") reward.itemType = "JEM";
        }
        if (string.IsNullOrEmpty(reward.iconKey)) reward.iconKey = reward.itemType.ToLowerInvariant();
        return reward;
    }

    /// <summary>받기 응답에서 보상을 모두 찾는다. ("item" 칸을 가진 칸을 전부 찾음 → 1통 받기 / 모두 받기 응답 모두 처리)</summary>
    private static List<MailReward> ParseReceivedRewards(JsonData root)
    {
        var list = new List<MailReward>();
        CollectRewards(root, list, 0);
        return list;
    }

    private static void CollectRewards(JsonData node, List<MailReward> list, int depth)
    {
        if (node == null || depth > 6) return;
        if (node.IsArray)
        {
            for (int i = 0; i < node.Count; i++) CollectRewards(node[i], list, depth + 1);
            return;
        }
        if (!node.IsObject) return;

        JsonData item = Child(node, "item");
        if (item != null && item.IsObject)
        {
            MailReward reward = ParseRewardEntry(node);
            if (reward != null) list.Add(reward);
            return;
        }
        foreach (string key in node.Keys) CollectRewards(node[key], list, depth + 1);
    }

    private static JsonData SafeJson(BackendReturnObject bro)
    {
        try { return bro.GetReturnValuetoJSON(); }
        catch (Exception e)
        {
            Debug.LogWarning("[MailService] 응답을 읽지 못했어요: " + e.Message);
            return null;
        }
    }

    private static JsonData Child(JsonData obj, string key)
    {
        if (obj == null || !obj.IsObject || !obj.ContainsKey(key)) return null;
        return obj[key];
    }

    private static string Str(JsonData obj, string key)
    {
        JsonData value = Child(obj, key);
        if (value == null) return null;
        string text = value.ToString();
        return text == null ? null : text.Trim();
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
            if (!string.IsNullOrEmpty(value)) return value;
        return null;
    }

    private static DateTime ParseDate(string text, DateTime fallback)
    {
        DateTime date;
        if (!string.IsNullOrEmpty(text) &&
            DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out date))
            return date;
        return fallback;
    }

    // ─────────────────────────────────────────────────────────────────────
    // 계정 / "봤음" 기록
    // ─────────────────────────────────────────────────────────────────────

    private static string CurrentUser()
    {
        try { return Backend.IsInitialized ? Backend.UserInDate : null; }
        catch (Exception) { return null; }
    }

    /// <summary>로그인 확인 + 계정이 바뀌었으면 예전 계정의 목록을 비운다</summary>
    private static bool CheckOwner()
    {
        string user = CurrentUser();
        if (string.IsNullOrEmpty(user)) return false;
        if (cacheOwner != user)
        {
            cacheOwner = user;
            mailMap.Clear();
            sortedMails.Clear();
            claimedKeys.Clear();
            HasLoaded = false;
            pendingNew = false;
            LastRefreshTime = -9999f;
        }
        return true;
    }

    private static void EnsureSeenLoaded()
    {
        string user = CurrentUser() ?? "";
        if (seenKeys != null && seenOwner == user) return;
        seenOwner = user;
        seenKeys = new HashSet<string>();
        string raw = PlayerPrefs.GetString("TAA_MailSeen_" + user, "");
        foreach (string key in raw.Split('\n'))
            if (!string.IsNullOrEmpty(key)) seenKeys.Add(key);
    }

    private static void SaveSeen()
    {
        EnsureSeenLoaded();
        PlayerPrefs.SetString("TAA_MailSeen_" + seenOwner, string.Join("\n", new List<string>(seenKeys).ToArray()));
        PlayerPrefs.Save();
    }

    /// <summary>이제 목록에 없는 우편의 "봤음" 기록은 지운다 (기록이 계속 쌓이지 않게)</summary>
    private static void PruneSeen()
    {
        EnsureSeenLoaded();
        int before = seenKeys.Count;
        seenKeys.RemoveWhere(key => !mailMap.ContainsKey(key));
        if (seenKeys.Count != before) SaveSeen();
    }
}
