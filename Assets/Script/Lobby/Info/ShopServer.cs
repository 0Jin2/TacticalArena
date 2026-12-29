using System;
using System.Collections.Generic;
using BackEnd;
using LitJson;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// ShopServer : 서버 펑션 "Shop" 을 부르는 곳. 골드·젬·영웅·레벨은 모두 서버(새 데이터베이스)가 원본이다.
//   앱은 "무엇을 할지"만 보내고, 서버가 알려 준 결과를 화면에 반영한다.
//   오브젝트에 붙이지 않는다.
// ─────────────────────────────────────────────────────────────────────────────
public static class ShopServer
{
    public static bool Loaded { get; private set; }
    public static int Gold { get; private set; }
    public static int Jem { get; private set; }
    public static int Level { get; private set; } = 1;
    public static int RankPoint { get; private set; } = 1000;
    public static bool TutorialDone { get; private set; }
    public static int AdGold { get; private set; }
    public static int AdJem { get; private set; }

    public static string ProfileIcon { get; private set; } = "";             // 장착한 아이콘 (영웅 ID, 없으면 빈 글자)
    public static string ProfileFrame { get; private set; } = "frame_basic";  // 장착한 프레임
    private static readonly HashSet<string> profileItems = new HashSet<string>();
    public static bool HasProfileItem(string id) { return profileItems.Contains(id); }
    public static IEnumerable<string> ProfileItems { get { return profileItems; } }

    /// <summary>서버에서 새 값을 받을 때마다</summary>
    public static event Action Changed;

    private static readonly HashSet<string> heroes = new HashSet<string>();
    private static JsonData prices, iap, ads, exchange;
    private static string owner;
    private static readonly List<Action<bool>> refreshWaiters = new List<Action<bool>>();
    private static bool refreshing;

    // ── 창에 미리 적어 둘 값 (출석 / 패스 / 랭크) ──
    //   로비에 들어갈 때 한 번 받아 두고, 창은 이 값을 바로 보여 준다. 값이 바뀌는 일이 생기면 그때만 다시 받는다.
    private static readonly string[] ScreenKeys = { "attendance", "pass", "rank" };
    private static readonly Dictionary<string, JsonData> screens = new Dictionary<string, JsonData>();
    private static readonly Dictionary<string, string> screenDay = new Dictionary<string, string>();
    private static readonly Dictionary<string, List<Action<bool>>> fetching = new Dictionary<string, List<Action<bool>>>();
    private static readonly HashSet<string> outdated = new HashSet<string>();   // 받는 중에 값이 바뀌어 한 번 더 받아야 하는 것
    private static string loadedDay;
    private static float preloadedAt = -100f;

    private static string Today { get { return DateTime.UtcNow.AddHours(9).ToString("yyyyMMdd"); } }   // 한국 날짜

    /// <summary>받아 둔 값. 없거나 날짜가 바뀌었으면(출석·일일 미션 초기화) null</summary>
    public static JsonData Cached(string key)
    {
        if (owner != CurrentUser()) return null;
        JsonData value;
        return screens.TryGetValue(key, out value) && screenDay[key] == Today ? value : null;
    }

    /// <summary>방금(15초 안) 미리 받기를 했는지</summary>
    public static bool JustPreloaded { get { return owner == CurrentUser() && Loaded && Time.realtimeSinceStartup - preloadedAt < 15f; } }

    /// <summary>내 정보와 창에 쓸 값을 한꺼번에 받아 둔다. (로그인 로딩 화면 / 로비에 다시 들어올 때)</summary>
    public static void Preload(Action<bool> done = null)   // done(true) = 전부 받음
    {
        Refresh(ok =>
        {
            if (!ok) { if (done != null) done(false); return; }
            int left = ScreenKeys.Length;
            bool all = true;
            foreach (var key in ScreenKeys)
                Fetch(key, fetched =>
                {
                    all &= fetched;
                    if (--left > 0) return;
                    if (all) preloadedAt = Time.realtimeSinceStartup;
                    if (done != null) done(all);
                });
        });
    }

    /// <summary>창에 쓸 값 하나를 서버에서 받는다. 이미 받는 중이면 그 결과를 같이 받는다.</summary>
    public static void Fetch(string key, Action<bool> done = null)
    {
        List<Action<bool>> waiters;
        if (fetching.TryGetValue(key, out waiters))
        {
            if (done != null) waiters.Add(done);
            return;
        }
        fetching[key] = waiters = new List<Action<bool>>();
        if (done != null) waiters.Add(done);
        Call(key, new Param(), json => FinishFetch(key, true), error => FinishFetch(key, false));
    }

    private static void FinishFetch(string key, bool ok)
    {
        List<Action<bool>> waiters;
        if (!fetching.TryGetValue(key, out waiters)) return;
        fetching.Remove(key);
        if (outdated.Remove(key)) Fetch(key);
        foreach (var waiter in waiters) Safe(() => waiter(ok));
    }

    // 값이 바뀌었을 때만 다시 받는다. 받는 동안에는 예전 값을 계속 보여 준다.
    private static void Reload(string key)
    {
        if (fetching.ContainsKey(key)) outdated.Add(key);
        else Fetch(key);
    }

    private static void Store(string key, JsonData value)
    {
        screens[key] = value;
        screenDay[key] = Today;
    }

    /// <summary>처음이거나 날짜가 바뀌었을 때만 내 정보를 다시 읽는다</summary>
    public static void RefreshIfStale()
    {
        if (!Loaded || loadedDay != Today || owner != CurrentUser()) Refresh();
    }

    public static bool HasHero(string key) { return !string.IsNullOrEmpty(key) && heroes.Contains(key); }

    /// <summary>콘솔 Character 차트의 가격. 아직 못 읽었으면 fallback</summary>
    public static int Price(string heroKey, bool gold, int fallback)
    {
        return Number(Child(prices, heroKey), gold ? "gold" : "jem", fallback);
    }

    /// <summary>콘솔 IAPProduct 차트의 지급 젬. 차트에 없는 상품이면 0 (팔지 않음)</summary>
    public static int IapJem(string productId) { return Number(iap, productId, 0); }

    public static int AdAmount(string itemId, int fallback) { return Number(Child(ads, itemId), "amount", fallback); }
    public static int AdLimit(string itemId, int fallback) { return Number(Child(ads, itemId), "limit", fallback); }

    /// <summary>콘솔 GemExchange 차트의 값. part = "gold"(받는 골드) 또는 "jem"(쓰는 젬)</summary>
    public static int ExchangeAmount(string itemId, string part, int fallback) { return Number(Child(exchange, itemId), part, fallback); }

    /// <summary>내 정보를 서버에서 다시 읽는다. 이미 읽는 중이면 그 결과를 같이 받는다.</summary>
    public static void Refresh(Action<bool> done = null)
    {
        if (done != null) refreshWaiters.Add(done);
        if (refreshing) return;
        refreshing = true;
        Call("get", new Param(), json => FinishRefresh(true), error =>
        {
            Debug.LogWarning("[ShopServer] 내 정보 읽기 실패: " + error);
            FinishRefresh(false);
        });
    }

    private static void FinishRefresh(bool ok)
    {
        refreshing = false;
        var waiters = new List<Action<bool>>(refreshWaiters);
        refreshWaiters.Clear();
        foreach (var waiter in waiters) Safe(() => waiter(ok));
    }

    /// <summary>서버에 일을 시킨다. ok / fail 은 메인 스레드에서 불린다. (Call 도 메인 스레드에서 부를 것)</summary>
    public static void Call(string action, Param param, Action<JsonData> ok, Action<string> fail = null)
    {
        GameSettingsRuntime.Ensure();
        Invoke(action, param, ok, fail, true);
    }

    private static void Invoke(string action, Param param, Action<JsonData> ok, Action<string> fail, bool retry)
    {
        string user = CurrentUser();
        if (string.IsNullOrEmpty(user))
        {
            if (fail != null) fail("not logged in");
            return;
        }
        if (owner != user) Reset(user);   // 계정이 바뀌면 이전 값은 버린다

        var send = new Param();
        send.Add("action", action);
        foreach (var key in param.GetValue().Keys) send.Add(key.ToString(), param.GetValue()[key]);

        Backend.BFunc.InvokeFunction("Shop", send, bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            JsonData json = null;
            string error = null;
            if (bro == null || !bro.IsSuccess()) error = "call failed " + bro;
            else
            {
                try
                {
                    json = Parse(bro.GetReturnValue());
                    if (json == null) error = "empty result";
                    else if (json.ContainsKey("error")) error = json["error"].ToString();
                }
                catch (Exception e) { error = "bad result " + e.Message; }
            }

            // 방금 만든 계정이라 기본 데이터가 아직 없으면 만들고 한 번 더
            if (error == "no user data" && retry)
            {
                LoginSync.Run(() => Invoke(action, param, ok, fail, false));
                return;
            }
            if (error != null)
            {
                Debug.LogWarning("[ShopServer] " + action + " 실패: " + error);
                if (fail != null) Safe(() => fail(error));
                return;
            }

            // profile 은 "다른 사람"의 레벨이라 내 정보에 넣지 않는다
            if (action != "profile") Apply(action, json);
            // 경기 결과가 반영되면 패스(일일 미션)와 랭크가 바뀐다
            if (action == "claimMatch" && !json.ContainsKey("waiting")) { Reload("pass"); Reload("rank"); }
            if (ok != null) Safe(() => ok(json));
        }));
    }

    // 뒤끝펑션 응답은 {"result":"{...}"} 처럼 한 번 감싸져 올 수 있다
    private static JsonData Parse(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        JsonData json = JsonMapper.ToObject(text);
        if (json.IsObject && json.ContainsKey("result") && json["result"].IsString)
        {
            string inner = json["result"].ToString().Trim();
            if (inner.StartsWith("{")) json = JsonMapper.ToObject(inner);
        }
        return json;
    }

    private static void Apply(string action, JsonData json)
    {
        if (json.ContainsKey("pass")) Store("pass", json);
        if (json.ContainsKey("attendance")) Store("attendance", json);
        if (action == "rank") Store("rank", json);
        if (json.ContainsKey("gold")) Gold = Number(json, "gold", Gold);
        if (json.ContainsKey("jem")) Jem = Number(json, "jem", Jem);
        if (json.ContainsKey("level")) Level = Number(json, "level", Level);
        if (json.ContainsKey("rankPoint")) RankPoint = Number(json, "rankPoint", RankPoint);
        if (json.ContainsKey("tutorialDone")) TutorialDone = string.Equals(json["tutorialDone"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
        if (json.ContainsKey("adGold")) AdGold = Number(json, "adGold", AdGold);
        if (json.ContainsKey("adJem")) AdJem = Number(json, "adJem", AdJem);
        if (json.ContainsKey("prices")) prices = json["prices"];
        if (json.ContainsKey("iap")) iap = json["iap"];
        if (json.ContainsKey("ads")) ads = json["ads"];
        if (json.ContainsKey("exchange")) exchange = json["exchange"];
        if (json.ContainsKey("heroes") && json["heroes"].IsArray)
        {
            heroes.Clear();
            for (int i = 0; i < json["heroes"].Count; i++) heroes.Add(json["heroes"][i].ToString());
        }
        if (json.ContainsKey("profileIcon")) ProfileIcon = json["profileIcon"].ToString();
        if (json.ContainsKey("profileFrame")) ProfileFrame = json["profileFrame"].ToString();
        if (json.ContainsKey("profileItems") && json["profileItems"].IsArray)
        {
            profileItems.Clear();
            for (int i = 0; i < json["profileItems"].Count; i++) profileItems.Add(json["profileItems"][i].ToString());
        }
        if (action == "equip" && json.ContainsKey("slot"))
        {
            string slot = json["slot"].ToString();
            if (slot == "icon") ProfileIcon = json["itemId"].ToString();
            if (slot == "frame") ProfileFrame = json["itemId"].ToString();
        }
        if (json.ContainsKey("prices")) { Loaded = true; loadedDay = Today; }   // "get" 결과를 받음
        // 받아 둔 랭크 화면의 점수와 달라졌으면(탈주 벌칙 등) 다시 받는다
        if (action != "rank" && screens.ContainsKey("rank") && screens["rank"]["rankPoint"].ToString() != RankPoint.ToString()) Reload("rank");
        if (Changed != null) Safe(Changed);
    }

    private static void Reset(string user)
    {
        owner = user;
        Loaded = false;
        Gold = Jem = AdGold = AdJem = 0;
        Level = 1;
        RankPoint = 1000;
        TutorialDone = false;
        heroes.Clear();
        profileItems.Clear();
        ProfileIcon = "";
        ProfileFrame = "frame_basic";
        prices = iap = ads = exchange = null;
        screens.Clear();
        screenDay.Clear();
        outdated.Clear();
        preloadedAt = -100f;
    }

    private static string CurrentUser()
    {
        try { return Backend.IsInitialized ? Backend.UserInDate : null; }
        catch (Exception) { return null; }
    }

    private static JsonData Child(JsonData obj, string key)
    {
        return obj != null && obj.IsObject && !string.IsNullOrEmpty(key) && obj.ContainsKey(key) ? obj[key] : null;
    }

    private static int Number(JsonData obj, string key, int fallback)
    {
        JsonData value = Child(obj, key);
        int number;
        return value != null && int.TryParse(value.ToString(), out number) ? number : fallback;
    }

    private static void Safe(Action action)
    {
        try { action(); }
        catch (Exception e) { Debug.LogException(e); }
    }
}
