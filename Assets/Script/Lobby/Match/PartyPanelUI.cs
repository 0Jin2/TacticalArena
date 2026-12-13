using System.Collections.Generic;
using BackEnd;
using LitJson;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// PartyPanelUI : 로비 오른쪽 파티 서랍 안의 파티 정보 창
//
//   - 파티원을 칸(MemberSlot_0 ~ 3)에 보여 준다. 파티장이 맨 앞 칸, 파티장 칸에는 "방장" 표시.
//   - 빈 칸에는 [+ 초대하기] 버튼 (파티장이거나 아직 파티가 없을 때만 보임 → 누르면 초대 창)
//   - 파티에 들어가 있으면 [나가기] 버튼이 보인다.
//   - 파티 정보는 BACKEND_MATCH 가 관리하고, 바뀔 때마다 이 창이 다시 그린다.
//
//  배치: PartyTab_BT > PartyPanel 에 붙인다. 칸/글자는 이름으로 자동으로 찾는다.
//        (칸 이름: MemberSlot_0..3, 칸 안: Filled/NickText, Filled/LevelText, Filled/LeaderMark, Empty/Invite_BT)
// ─────────────────────────────────────────────────────────────────────────────

public class PartyPanelUI : MonoBehaviour
{
    [Header("UI (비워 두면 이름으로 자동 연결)")]
    [SerializeField] private TMP_Text headerText;          // "파티 (1/4)"
    [SerializeField] private Button leaveButton;           // [나가기]
    [SerializeField] private List<RectTransform> memberSlots = new List<RectTransform>();   // MemberSlot_0 ~ 3

    [Header("문구")]
    [SerializeField] private string headerFormat = "파티 ({0}/{1})";
    [SerializeField] private string levelFormat = "Lv.{0}";

    // 닉네임별 레벨 (한 번 받아 오면 계속 사용)
    private static readonly Dictionary<string, int> levelCache = new Dictionary<string, int>();
    private static readonly HashSet<string> levelLoading = new HashSet<string>();

    private bool bound;
    private bool subscribed;

    private void Awake()
    {
        Bind();
    }

    private void OnEnable()
    {
        Bind();
        BACKEND_MATCH.PartyChanged += Refresh;
        subscribed = true;
        Refresh();
    }

    private void OnDisable()
    {
        if (subscribed) BACKEND_MATCH.PartyChanged -= Refresh;
        subscribed = false;
    }

    private void Bind()
    {
        if (bound) return;
        bound = true;

        if (headerText == null) headerText = LobbyUIUtil.Find<TMP_Text>(transform, "Header");
        if (leaveButton == null) leaveButton = LobbyUIUtil.Find<Button>(transform, "Leave_BT");
        if (memberSlots.Count == 0)
        {
            for (int i = 0; i < 8; i++)
            {
                Transform slot = LobbyUIUtil.FindDeep(transform, "MemberSlot_" + i);
                if (slot == null) break;
                memberSlots.Add(slot as RectTransform);
            }
        }

        if (leaveButton != null) leaveButton.onClick.AddListener(OnClickLeave);
    }

    private void OnClickLeave()
    {
        if (BACKEND_MATCH.Instance != null) BACKEND_MATCH.Instance.LeaveParty();
    }

    /// <summary>파티 정보를 다시 그린다</summary>
    public void Refresh()
    {
        var match = BACKEND_MATCH.Instance;
        int max = match != null ? match.PartyMaxSize : Mathf.Max(1, memberSlots.Count);

        // 보여 줄 명단: 파티(대기방)가 있으면 그 명단, 없으면 나 혼자 (파티장)
        var names = new List<string>();
        var hosts = new List<bool>();
        if (match != null && match.PartyMembers.Count > 0)
        {
            foreach (var member in match.PartyMembers)
            {
                names.Add(member.Nickname);
                hosts.Add(member.IsHost);
            }
        }
        else
        {
            names.Add(BACKEND_MATCH.MyNickname);
            hosts.Add(true);
        }

        bool canInvite = match == null || !match.IsPartyMember;   // 파티원은 초대할 수 없음
        bool inParty = match != null && (match.IsInParty || match.IsPartyMember);

        if (headerText != null) headerText.text = string.Format(headerFormat, names.Count, max);
        if (leaveButton != null) leaveButton.gameObject.SetActive(inParty);

        for (int i = 0; i < memberSlots.Count; i++)
        {
            RectTransform slot = memberSlots[i];
            if (slot == null) continue;

            bool usable = i < max;
            slot.gameObject.SetActive(usable);
            if (!usable) continue;

            bool filled = i < names.Count;
            LobbyUIUtil.SetActive(slot, "Filled", filled);
            LobbyUIUtil.SetActive(slot, "Empty", !filled);

            if (filled)
            {
                string nickname = names[i];
                LobbyUIUtil.SetText(slot, "NickText", nickname);
                LobbyUIUtil.SetActive(slot, "LeaderMark", hosts[i]);

                int level;
                if (levelCache.TryGetValue(nickname, out level)) LobbyUIUtil.SetText(slot, "LevelText", string.Format(levelFormat, level));
                else
                {
                    LobbyUIUtil.SetText(slot, "LevelText", string.Empty);
                    RequestLevel(nickname);
                }
            }
            else
            {
                LobbyUIUtil.SetActive(slot, "Invite_BT", canInvite);
            }
        }
    }

    // 닉네임 → 유저 inDate → UserInfo 테이블의 level (친구 목록과 같은 방법)
    private void RequestLevel(string nickname)
    {
        if (string.IsNullOrEmpty(nickname) || levelLoading.Contains(nickname)) return;
        levelLoading.Add(nickname);
        GameSettingsRuntime.Ensure();

        Backend.Social.GetUserInfoByNickName(nickname, userCallback => GameSettingsRuntime.RunOnMainThread(() =>
        {
            string inDate = null;
            try
            {
                if (userCallback != null && userCallback.IsSuccess())
                {
                    JsonData row = userCallback.GetReturnValuetoJSON()["row"];
                    if (row != null && row.ContainsKey("inDate")) inDate = row["inDate"].ToString();
                }
            }
            catch (System.Exception) { inDate = null; }

            if (string.IsNullOrEmpty(inDate))
            {
                levelLoading.Remove(nickname);
                return;
            }

            Where where = new Where();
            where.Equal("owner_inDate", inDate);
            Backend.GameData.Get("UserInfo", where, 1, dataCallback => GameSettingsRuntime.RunOnMainThread(() =>
            {
                levelLoading.Remove(nickname);
                try
                {
                    if (dataCallback == null || !dataCallback.IsSuccess()) return;
                    JsonData rows = dataCallback.FlattenRows();
                    if (rows == null || rows.Count == 0 || !rows[0].ContainsKey("level")) return;
                    int level;
                    if (int.TryParse(rows[0]["level"].ToString(), out level))
                    {
                        levelCache[nickname] = level;
                        if (this != null && isActiveAndEnabled) Refresh();
                    }
                }
                catch (System.Exception exception)
                {
                    Debug.LogWarning("[PartyPanelUI] 레벨을 읽지 못했어요: " + exception.Message);
                }
            }));
        }));
    }
}
