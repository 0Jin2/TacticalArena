using System;
using System.Collections.Generic;
using BackEnd;
using LitJson;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// FriendCache : 친구 목록 / 받은 친구 요청을 저장해 두는 곳
//   - 로비에 들어갈 때 미리 받아 두어, 친구 창을 열면 바로 보인다.
//   - 오브젝트에 붙이지 않는다.
// ─────────────────────────────────────────────────────────────────────────────
public static class FriendCache
{
    public static readonly List<FriendData> Friends = new List<FriendData>();
    public static readonly List<FriendData> Requests = new List<FriendData>();
    public static event Action FriendsChanged;
    public static event Action RequestsChanged;

    private static string owner;
    private static int friendTurn, requestTurn;   // 가장 마지막에 부탁한 결과만 쓴다

    public static void Preload()
    {
        LoadFriends();
        LoadRequests();
    }

    public static void LoadFriends()
    {
        if (!Ready()) return;
        int mine = ++friendTurn;
        Backend.Friend.GetFriendList(bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (mine != friendTurn) return;
            if (!bro.IsSuccess()) { Debug.LogWarning("[FriendCache] 친구 목록 불러오기 실패: " + bro); return; }
            Resolve(bro, list =>
            {
                if (mine != friendTurn) return;
                Friends.Clear();
                Friends.AddRange(list);
                if (FriendsChanged != null) FriendsChanged();
            });
        }));
    }

    public static void LoadRequests()
    {
        if (!Ready()) return;
        int mine = ++requestTurn;
        Backend.Friend.GetReceivedRequestList(bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (mine != requestTurn) return;
            if (!bro.IsSuccess()) { Debug.LogWarning("[FriendCache] 친구 요청 불러오기 실패: " + bro); return; }
            FriendAlarm.SetCount(FriendAlarm.CountRows(bro));   // ! 표시용 요청 수
            Resolve(bro, list =>
            {
                if (mine != requestTurn) return;
                Requests.Clear();
                Requests.AddRange(list);
                if (RequestsChanged != null) RequestsChanged();
            });
        }));
    }

    public static void RemoveFriend(string inDate)
    {
        friendTurn++;   // 지우기 전에 부탁한 목록은 버린다
        Friends.RemoveAll(f => f.InDate == inDate);
        if (FriendsChanged != null) FriendsChanged();
    }

    public static void RemoveRequest(string inDate)
    {
        requestTurn++;
        Requests.RemoveAll(f => f.InDate == inDate);
        if (RequestsChanged != null) RequestsChanged();
    }

    private static bool Ready()
    {
        string user = null;
        try { if (Backend.IsInitialized) user = Backend.UserInDate; }
        catch (Exception) { }
        if (string.IsNullOrEmpty(user)) return false;
        if (owner != user)   // 계정이 바뀌면 이전 목록은 버린다
        {
            owner = user;
            Friends.Clear();
            Requests.Clear();
        }
        GameSettingsRuntime.Ensure();
        return true;
    }

    // inDate 목록 → 닉네임·레벨까지 채운 목록. 모두 도착하면 done 을 한 번 부른다.
    private static void Resolve(BackendReturnObject bro, Action<List<FriendData>> done)
    {
        var ids = new List<string>();
        JsonData rows = bro.GetReturnValuetoJSON()["rows"];
        foreach (JsonData row in rows)
        {
            if (!row.ContainsKey("inDate")) continue;
            string inDate = row["inDate"]["S"].ToString();
            if (!string.IsNullOrEmpty(inDate)) ids.Add(inDate);
        }

        var slots = new FriendData[ids.Count];
        int left = ids.Count;
        Action finishOne = () =>
        {
            if (--left > 0) return;
            var list = new List<FriendData>();
            foreach (var friend in slots)
                if (friend != null) list.Add(friend);
            done(list);
        };
        if (left == 0) { done(new List<FriendData>()); return; }

        for (int i = 0; i < ids.Count; i++)
        {
            int index = i;
            string inDate = ids[i];
            Backend.Social.GetUserInfoByInDate(inDate, info => GameSettingsRuntime.RunOnMainThread(() =>
            {
                if (!info.IsSuccess()) { finishOne(); return; }
                string nickname = info.GetReturnValuetoJSON()["row"]["nickname"].ToString();
                var param = new Param();
                param.Add("nickname", nickname);
                ShopServer.Call("profile", param, json =>
                {
                    slots[index] = new FriendData(nickname, int.Parse(json["level"].ToString()), inDate);
                    finishOne();
                }, error =>
                {
                    slots[index] = new FriendData(nickname, 1, inDate);   // 레벨을 못 읽어도 목록에는 보이게
                    finishOne();
                });
            }));
        }
    }
}
