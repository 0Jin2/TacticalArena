using System;
using System.Collections.Generic;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// PartyInvitePopupUI : 파티 초대 창 (파티 칸의 [+ 초대하기]를 누르면 열림)
//
//   - 닉네임을 직접 입력하고 [초대]
//   - 아래 친구 목록에서 [초대]
//   - 초대 결과(보냄 / 접속 중 아님 / 이미 파티 중 등)는 위쪽 안내 문구(Guide)에 보여 준다.
//   - 초대를 받으려면 상대가 로비에 있어야 한다. (게임 중이거나 앱을 끈 상태면 "접속해 있지 않아요")
//
//  배치: PartyInvite_BG 에 붙인다. 안쪽 UI 는 이름으로 자동으로 찾는다.
//        (Guide, NicknameInput, NicknameInput/Invite_BT, FriendHeader, FriendScroll/.../Content/FriendItemTemplate, EmptyText)
// ─────────────────────────────────────────────────────────────────────────────

public class PartyInvitePopupUI : MonoBehaviour
{
    [Header("UI (비워 두면 이름으로 자동 연결)")]
    [SerializeField] private TMP_Text guideText;              // 안내 문구
    [SerializeField] private TMP_InputField nicknameInput;    // 닉네임 입력
    [SerializeField] private Button nicknameInviteButton;     // 입력한 닉네임 초대
    [SerializeField] private TMP_Text friendHeaderText;       // "친구 목록"
    [SerializeField] private GameObject friendTemplate;       // 친구 한 줄 견본 (꺼져 있음) : 자식 NickText, StateText, Invite_BT
    [SerializeField] private GameObject emptyText;            // 친구가 없을 때 문구

    [Header("문구")]
    [SerializeField] private string guideMessage = "닉네임으로 초대하거나, 친구 목록에서 초대하세요.";
    [SerializeField] private string sendingMessage = "초대를 보내는 중...";
    [SerializeField] private string friendHeader = "친구 목록";
    [SerializeField] private string loadingFriendsText = "친구 목록을 불러오는 중...";
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color successColor = new Color(0.45f, 0.9f, 0.5f, 1f);
    [SerializeField] private Color errorColor = new Color(1f, 0.45f, 0.45f, 1f);

    private class FriendRow
    {
        public string Nickname;
        public string LastLogin;
    }

    private readonly List<FriendRow> friends = new List<FriendRow>();
    private bool bound;
    private int loadVersion;

    private void Awake()
    {
        Bind();
    }

    private void OnEnable()
    {
        Bind();
        BACKEND_MATCH.PartyInviteResult += OnInviteResult;
        BACKEND_MATCH.PartyChanged += RefreshFriendButtons;
        SetGuide(guideMessage, normalColor);
        if (nicknameInput != null) nicknameInput.text = string.Empty;
        if (friendHeaderText != null) friendHeaderText.text = friendHeader;
        LoadFriends();
    }

    private void OnDisable()
    {
        BACKEND_MATCH.PartyInviteResult -= OnInviteResult;
        BACKEND_MATCH.PartyChanged -= RefreshFriendButtons;
        if (nicknameInput != null) nicknameInput.DeactivateInputField();
    }

    private void Bind()
    {
        if (bound) return;
        bound = true;

        if (guideText == null) guideText = LobbyUIUtil.Find<TMP_Text>(transform, "Guide");
        if (nicknameInput == null) nicknameInput = LobbyUIUtil.Find<TMP_InputField>(transform, "NicknameInput");
        if (nicknameInviteButton == null && nicknameInput != null) nicknameInviteButton = LobbyUIUtil.Find<Button>(nicknameInput.transform, "Invite_BT");
        if (friendHeaderText == null) friendHeaderText = LobbyUIUtil.Find<TMP_Text>(transform, "FriendHeader");
        if (friendTemplate == null)
        {
            Transform template = LobbyUIUtil.FindDeep(transform, "FriendItemTemplate");
            if (template != null) friendTemplate = template.gameObject;
        }
        if (emptyText == null)
        {
            Transform empty = LobbyUIUtil.FindDeep(transform, "EmptyText");
            if (empty != null) emptyText = empty.gameObject;
        }

        if (friendTemplate != null) friendTemplate.SetActive(false);
        if (nicknameInviteButton != null) nicknameInviteButton.onClick.AddListener(OnClickInviteNickname);
        if (nicknameInput != null)
        {
            nicknameInput.lineType = TMP_InputField.LineType.SingleLine;
            nicknameInput.characterLimit = 20;
            nicknameInput.onSubmit.AddListener(_ => OnClickInviteNickname());
        }
    }

    private void SetGuide(string text, Color color)
    {
        if (guideText == null) return;
        guideText.text = text;
        guideText.color = color;
    }

    private void OnClickInviteNickname()
    {
        Invite(nicknameInput != null ? nicknameInput.text : string.Empty);
    }

    private void Invite(string nickname)
    {
        var match = BACKEND_MATCH.Instance;
        if (match == null)
        {
            SetGuide("로비에서만 초대할 수 있어요.", errorColor);
            return;
        }
        SetGuide(sendingMessage, normalColor);
        match.InviteToParty(nickname);
    }

    private void OnInviteResult(string nickname, bool success, string message)
    {
        SetGuide(message, success ? successColor : errorColor);
        if (success && nicknameInput != null && string.Equals(nicknameInput.text.Trim(), nickname, StringComparison.Ordinal))
            nicknameInput.text = string.Empty;
    }

    // ── 친구 목록 ──────────────────────────────────────────────────────────

    private void LoadFriends()
    {
        if (friendTemplate == null) return;
        int version = ++loadVersion;
        friends.Clear();
        BuildFriendList();
        if (emptyText != null)
        {
            emptyText.SetActive(true);
            SetEmptyText(loadingFriendsText);
        }

        GameSettingsRuntime.Ensure();
        Backend.Friend.GetFriendList(callback => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null || version != loadVersion) return;   // 창이 닫혔거나 다시 열림
            friends.Clear();
            try
            {
                if (callback != null && callback.IsSuccess())
                {
                    JsonData rows = callback.FlattenRows();
                    for (int i = 0; rows != null && i < rows.Count; i++)
                    {
                        string nickname = rows[i].ContainsKey("nickname") ? rows[i]["nickname"].ToString() : null;
                        if (string.IsNullOrEmpty(nickname)) continue;
                        string lastLogin = rows[i].ContainsKey("lastLogin") ? rows[i]["lastLogin"].ToString() : null;
                        friends.Add(new FriendRow { Nickname = nickname, LastLogin = lastLogin });
                    }
                }
                else if (callback != null)
                {
                    Debug.LogWarning("[PartyInvitePopupUI] 친구 목록을 불러오지 못했어요: " + callback);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[PartyInvitePopupUI] 친구 목록을 읽지 못했어요: " + exception.Message);
            }
            BuildFriendList();
        }));
    }

    private void SetEmptyText(string text)
    {
        if (emptyText == null) return;
        var label = emptyText.GetComponent<TMP_Text>();
        if (label != null) label.text = text;
    }

    private void BuildFriendList()
    {
        if (friendTemplate == null) return;
        Transform content = friendTemplate.transform.parent;
        LobbyUIUtil.ClearSpawned(content, friendTemplate);

        foreach (var friend in friends)
        {
            GameObject row = LobbyUIUtil.Spawn(friendTemplate, content);
            if (row == null) continue;
            row.name = "Friend_" + friend.Nickname;
            LobbyUIUtil.SetText(row.transform, "NickText", friend.Nickname);
            LobbyUIUtil.SetText(row.transform, "StateText", FormatLastLogin(friend.LastLogin));

            var button = LobbyUIUtil.Find<Button>(row.transform, "Invite_BT");
            if (button != null)
            {
                string nickname = friend.Nickname;   // 람다 안에서 쓸 닉네임을 따로 저장
                button.onClick.AddListener(() => Invite(nickname));
            }
        }

        if (emptyText != null)
        {
            emptyText.SetActive(friends.Count == 0);
            if (friends.Count == 0) SetEmptyText("초대할 수 있는 친구가 없어요.");
        }
        RefreshFriendButtons();
    }

    // 이미 파티에 있는 친구는 [초대] 대신 "파티 중"
    private void RefreshFriendButtons()
    {
        if (friendTemplate == null) return;
        var match = BACKEND_MATCH.Instance;
        Transform content = friendTemplate.transform.parent;
        for (int i = 0; i < content.childCount; i++)
        {
            Transform row = content.GetChild(i);
            if (row.gameObject == friendTemplate || !row.name.StartsWith("Friend_", StringComparison.Ordinal)) continue;
            string nickname = row.name.Substring("Friend_".Length);

            bool inMyParty = false;
            if (match != null)
                foreach (var member in match.PartyMembers)
                    if (member.Nickname == nickname) { inMyParty = true; break; }

            var button = LobbyUIUtil.Find<Button>(row, "Invite_BT");
            if (button != null) button.interactable = !inMyParty;
            LobbyUIUtil.SetText(button != null ? button.transform : row, "Text (TMP)", inMyParty ? "파티 중" : "초대");
        }
    }

    // "2026-12-13T09:30:00.000Z" → "최근 접속 3분 전"
    private static string FormatLastLogin(string lastLogin)
    {
        DateTime time;
        if (string.IsNullOrEmpty(lastLogin) || !DateTime.TryParse(lastLogin, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out time))
            return string.Empty;

        TimeSpan ago = DateTime.UtcNow - time;
        if (ago.TotalMinutes < 1) return "최근 접속 방금 전";
        if (ago.TotalHours < 1) return "최근 접속 " + (int)ago.TotalMinutes + "분 전";
        if (ago.TotalDays < 1) return "최근 접속 " + (int)ago.TotalHours + "시간 전";
        return "최근 접속 " + (int)ago.TotalDays + "일 전";
    }
}
