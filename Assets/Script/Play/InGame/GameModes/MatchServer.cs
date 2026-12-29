using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using BackEnd;
using LitJson;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// MatchServer : 경기 결과를 서버 펑션 "Shop" 에 보내고 보상을 받는 곳.
//   ① Register : 캐릭터 선택이 시작되면 "나 이 경기에 참가했어요" 등록
//   ② Submit   : 결과 화면이 뜨면 내 결과를 보고하고 보상을 요청
//   끝까지 남은 사람의 과반이 같은 결과를 보내야 서버가 지급한다.
//   보상 요청은 경기 직후에만 한다. (휴대폰에 저장해 두었다가 나중에 다시 요청하지 않는다. 조작 악용 방지)
//   오브젝트에 직접 붙이지 않는다. (필요할 때 스스로 만들어진다)
// ─────────────────────────────────────────────────────────────────────────────
public class MatchServer : MonoBehaviour
{
    [Serializable]
    public class Info      // 경기 등록에 필요한 값
    {
        public string matchId, mode, queue, map, roster;
    }

    [Serializable]
    public class Pending   // 지금 보상을 요청 중인 경기
    {
        public string user;
        public Info info;
        public string winner, hero, stats;
    }

    // 서버로 보내는 JSON 모양 (이름이 서버 코드와 같아야 한다)
    public class RosterEntry { public string n; public int t; }
    public class StatEntry { public string n; public int k; public int d; public bool l; public int s; }

    private const int Tries = 12;   // 다른 참가자의 보고를 기다리며 약 30초 동안 다시 시도
    private const float RetryDelay = 3f;

    private static MatchServer instance;
    private static readonly HashSet<string> running = new HashSet<string>();

    /// <summary>보상 요청을 처리하는 중인가 (로비로 돌아갈 때 기다리는 데 쓴다)</summary>
    public static bool Busy { get { return running.Count > 0; } }

    private static MatchServer Runner
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("MatchServer");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<MatchServer>();
            }
            return instance;
        }
    }

    /// <summary>같은 방의 모든 기기가 같은 값을 만든다 (방 토큰에서 계산)</summary>
    public static string MatchId(string roomToken)
    {
        if (string.IsNullOrEmpty(roomToken)) return null;
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(roomToken))).Replace("-", "").Substring(0, 32);
    }

    public static void Register(Info info)
    {
        Runner.StartCoroutine(Runner.RegisterRoutine(info));
    }

    /// <summary>결과 보고 + 보상 요청. rewarded 는 서버 응답(받은 골드·경험치·랭크 점수)을 알려 준다.</summary>
    public static void Submit(Info info, string winner, string hero, string stats, Action<JsonData> rewarded)
    {
        var pending = new Pending
        {
            user = CurrentUser(), info = info, winner = winner, hero = hero, stats = stats
        };
        if (string.IsNullOrEmpty(pending.user)) return;
        Runner.StartCoroutine(Runner.SubmitRoutine(pending, rewarded));
    }

    // ── 서버 호출 ─────────────────────────────────────────────────

    private class Reply { public bool done; public string error; public JsonData json; }

    private static IEnumerator Call(string action, Param param, Reply reply)
    {
        reply.done = false; reply.error = null; reply.json = null;
        ShopServer.Call(action, param,
            json => { reply.json = json; reply.done = true; },
            error => { reply.error = error; reply.done = true; });
        float limit = Time.realtimeSinceStartup + 20f;
        while (!reply.done && Time.realtimeSinceStartup < limit) yield return null;
        if (!reply.done) reply.error = "timeout";
    }

    private static Param StartParam(Info info)
    {
        var param = new Param();
        param.Add("matchId", info.matchId);
        param.Add("mode", info.mode);
        param.Add("queue", info.queue);
        param.Add("map", info.map);
        param.Add("roster", info.roster);
        return param;
    }

    // "reject ..." = 서버가 영영 받아 주지 않는 요청
    private static bool Rejected(string error) { return error != null && error.StartsWith("reject"); }

    private IEnumerator RegisterRoutine(Info info)
    {
        var reply = new Reply();
        for (int i = 0; i < Tries; i++)
        {
            yield return Call("startMatch", StartParam(info), reply);
            if (reply.error == null || Rejected(reply.error)) yield break;
            yield return new WaitForSecondsRealtime(RetryDelay);
        }
    }

    private IEnumerator SubmitRoutine(Pending pending, Action<JsonData> rewarded)
    {
        string matchId = pending.info.matchId;
        if (!running.Add(matchId)) yield break;   // 같은 경기를 두 번 처리하지 않는다

        var reply = new Reply();
        bool reported = false;
        for (int i = 0; i < Tries; i++)
        {
            if (pending.user != CurrentUser()) break;

            if (!reported)
            {
                var report = new Param();
                report.Add("matchId", matchId);
                report.Add("winner", pending.winner);
                report.Add("hero", pending.hero);
                report.Add("stats", pending.stats);
                yield return Call("reportMatch", report, reply);
                if (reply.error == null) reported = true;
                else if (reply.error == "not registered")
                {
                    yield return Call("startMatch", StartParam(pending.info), reply);
                    if (Rejected(reply.error)) break;
                    continue;
                }
                else if (Rejected(reply.error)) break;
            }

            if (reported)
            {
                var claim = new Param();
                claim.Add("matchId", matchId);
                claim.Add("winner", pending.winner);
                claim.Add("stats", pending.stats);
                yield return Call("claimMatch", claim, reply);
                if (reply.error == null && !reply.json.ContainsKey("waiting"))
                {
                    if (rewarded != null) rewarded(reply.json);
                    break;
                }
                if (Rejected(reply.error)) break;
            }

            yield return new WaitForSecondsRealtime(RetryDelay);
        }
        running.Remove(matchId);
    }

    private static string CurrentUser()
    {
        try { return Backend.IsInitialized ? Backend.UserInDate : null; }
        catch (Exception) { return null; }
    }
}
