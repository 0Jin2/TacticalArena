using System;
using BackEnd;
using LitJson;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// FriendAlarm : "받은 친구 요청이 있다" 상태를 기억해 두는 곳 (AlarmBadge 가 이 값을 보고 ! 표시를 켠다)
//
//   - 앱을 켜고 로비에 처음 들어왔을 때 한 번만 서버에 받은 친구 요청 수를 묻는다. (서버 호출 1번)
//   - 그 뒤로는 뒤끝 실시간 알림(친구 요청 도착)이 오면 서버에 묻지 않고 표시만 켠다.
//   - 친구 요청 탭을 열거나 요청을 수락/거절하면 실제 남은 요청 수로 다시 맞춘다.
//
//  UI 가 아니라서 오브젝트에 붙이지 않습니다.
// ─────────────────────────────────────────────────────────────────────────────

public static class FriendAlarm
{
    /// <summary>표시를 다시 그려야 할 때</summary>
    public static event Action Changed;

    private static int count;               // 받은 친구 요청 수 (마지막으로 확인한 값)
    private static bool pendingNew;         // 실시간 알림으로 새 요청이 왔다는 표시
    private static string owner;            // 값의 주인 계정 (계정이 바뀌면 초기화)
    private static string checkedUser;      // 이번 실행에서 로비 첫 확인을 한 계정

    /// <summary>받은 친구 요청이 있는가</summary>
    public static bool HasRequests
    {
        get
        {
            CheckOwner();
            return count > 0 || pendingNew;
        }
    }

    /// <summary>로비에 들어올 때 부른다. 앱 실행 후 계정마다 처음 한 번만 서버에 묻는다.</summary>
    public static void CheckOnLobbyEnter()
    {
        string user = CurrentUser();
        if (string.IsNullOrEmpty(user)) return;
        CheckOwner();
        if (checkedUser == user)
        {
            Raise();
            return;
        }
        checkedUser = user;

        Backend.Friend.GetReceivedRequestList(bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (bro == null || !bro.IsSuccess())
            {
                Debug.LogWarning("[FriendAlarm] 받은 친구 요청 확인 실패: " + bro);
                return;
            }
            SetCount(CountRows(bro));
        }));
    }

    /// <summary>뒤끝 실시간 알림 "친구 요청 도착" 때 부른다. 어느 스레드에서 불러도 된다.</summary>
    public static void NotifyNewRequest()
    {
        GameSettingsRuntime.RunOnMainThread(() =>
        {
            pendingNew = true;
            Raise();
        });
    }

    /// <summary>서버에서 확인한 실제 요청 수로 맞춘다 (메인 스레드에서)</summary>
    public static void SetCount(int value)
    {
        CheckOwner();
        count = Mathf.Max(0, value);
        pendingNew = false;
        Raise();
    }

    /// <summary>요청 하나를 수락했을 때 (메인 스레드에서)</summary>
    public static void RequestHandled()
    {
        SetCount(count - 1);
    }

    /// <summary>받은 친구 요청 응답에서 요청 수 세기</summary>
    public static int CountRows(BackendReturnObject bro)
    {
        try
        {
            JsonData json = bro.GetReturnValuetoJSON();
            if (json != null && json.IsObject && json.ContainsKey("rows") && json["rows"] != null && json["rows"].IsArray)
                return json["rows"].Count;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[FriendAlarm] 응답을 읽지 못했어요: " + e.Message);
        }
        return 0;
    }

    private static void Raise()
    {
        if (Changed != null) Changed();
    }

    private static string CurrentUser()
    {
        try { return Backend.IsInitialized ? Backend.UserInDate : null; }
        catch (Exception) { return null; }
    }

    private static void CheckOwner()
    {
        string user = CurrentUser();
        if (string.IsNullOrEmpty(user) || owner == user) return;
        owner = user;
        count = 0;
        pendingNew = false;
    }
}
