using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// QuickChatManager : 퀵 메시지 보내기 / 받기 (플레이 씬마다 1개)
//
//  ▶ 보내기
//    - 경기 중(Playing)이고 내 캐릭터가 살아 있을 때만 보낼 수 있다. (죽으면 못 보냄)
//    - 한 번 보내면 Send Cooldown 초 동안 다시 못 보낸다. (도배 방지)
//    - 네트워크로는 [목록 종류 1바이트][메시지 번호 1바이트] 만 보낸다. (글자는 각 기기의 QuickChatSet 에서 찾음)
//
//  ▶ 받기 (같은 팀에게만 보이게 하는 방법)
//    - 뒤끝 인게임 방은 "방 전체에 보내기"만 있어서, 받은 쪽에서 걸러낸다.
//    - 보낸 사람의 팀은 패킷 내용이 아니라 각 기기의 참가자 명단(InGameNet)으로 확인 → 조작 불가
//    - 같은 팀(나 포함)이면 : 팀 메시지 기록(킬로그처럼) 1줄 + 보낸 캐릭터 머리 위 말풍선
//    - 상대 팀이면 : 아무것도 하지 않고 버린다. (상대 화면에는 보이지 않음)
//
//  ▶ 색 : TeamColorSettings (나 = 노랑 / 같은 팀 = 파랑) 을 그대로 따른다.
//
//  배치: 각 플레이 씬 Canvas > QuickChat 오브젝트 (QuickChatUI 와 같은 오브젝트)
// ─────────────────────────────────────────────────────────────────────────────

public class QuickChatManager : MonoBehaviour
{
    public static QuickChatManager Instance { get; private set; }

    [Header("이 모드의 퀵 메시지 목록")]
    public QuickChatSet chatSet;                     // QuickChat_TDM / BOMB / CTF / FALL

    [Header("팀 메시지 기록 (킬로그처럼)")]
    public Transform feedParent;                     // 기록 줄이 쌓일 곳 (Vertical Layout Group)
    public QuickChatFeedItem feedItemPrefab;         // 기록 한 줄 프리팹 (캐릭터 아이콘 / 닉네임 / 메시지)
    public int maxFeedItems = 3;                     // 동시에 보이는 최대 줄 수 (넘치면 가장 오래된 줄 삭제)
    public float feedSeconds = 5f;                   // 이 시간이 지나면 줄이 흐려지며 사라짐
    [Range(0f, 1f)] public float feedBackgroundAlpha = 0.55f;   // 기록 줄 배경 투명도 (색은 TeamColorSettings)

    [Header("말풍선")]
    public QuickChatBubble bubblePrefab;             // 캐릭터 머리 위 말풍선 프리팹
    public float bubbleSeconds = 2.5f;               // 말풍선이 보이는 시간
    [Range(0f, 1f)] public float bubbleAlpha = 0.95f;           // 말풍선 투명도 (색은 TeamColorSettings)

    [Header("보내기 제한")]
    public float sendCooldown = 2f;                  // 보낸 뒤 다시 보낼 수 있을 때까지 (초)
    public float receiveMinInterval = 0.5f;          // 같은 사람이 이보다 빨리 보낸 메시지는 무시 (조작 대비)

    private InGameNet net;
    private float lastSendTime = -999f;
    private readonly Dictionary<uint, float> lastReceiveTime = new Dictionary<uint, float>();
    private readonly Dictionary<uint, QuickChatBubble> bubbles = new Dictionary<uint, QuickChatBubble>();
    private readonly List<QuickChatFeedItem> feed = new List<QuickChatFeedItem>();   // 0번 = 가장 최근 줄

    // ═════════════════════════════════════════════════════════════════════════
    #region 수명

    private void Awake()
    {
        Instance = this;
    }

    private void OnEnable()
    {
        net = InGameNet.Ensure();
        net.Subscribe(NetPacketType.QuickChat, HandleQuickChat);
    }

    private void OnDisable()
    {
        if (net != null) net.Unsubscribe(NetPacketType.QuickChat, HandleQuickChat);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 상태 (UI 가 읽는다)

    /// <summary>경기 중인가 (로비 없이 씬만 실행한 경우에도 true)</summary>
    public bool IsPlayingPhase
    {
        get
        {
            var flow = MatchFlow.Instance;
            return flow == null || flow.Phase == MatchPhase.Playing;
        }
    }

    /// <summary>내 캐릭터가 살아 있는가 (죽었거나 아직 생성 전이면 false)</summary>
    public bool IsLocalAlive
    {
        get
        {
            var me = PlayerEntity.Local;
            return me != null && me.IsPresent && me.Health != null && !me.Health.IsDead;
        }
    }

    /// <summary>지금 퀵 메시지를 쓸 수 있는가 (쿨타임 제외)</summary>
    public bool CanUse { get { return chatSet != null && IsPlayingPhase && IsLocalAlive; } }

    public float CooldownRemaining { get { return Mathf.Max(0f, lastSendTime + sendCooldown - Time.unscaledTime); } }
    public float CooldownRatio { get { return sendCooldown > 0f ? CooldownRemaining / sendCooldown : 0f; } }

    /// <summary>
    /// 지금 내가 쓸 목록. BOMB 처럼 공격/수비를 나눈 모드는 내 팀의 역할로 고른다.
    /// (공격/수비가 있는 모드가 새로 생기면 여기에 그 모드의 판정만 추가하면 된다)
    /// </summary>
    public QuickChatList CurrentList
    {
        get
        {
            if (chatSet == null || !chatSet.splitAttackDefense) return QuickChatList.Common;

            NetTeam myTeam = TeamView.LocalTeam;
            var bomb = BombMode.Instance;
            if (bomb != null && myTeam != NetTeam.None)
                return myTeam == bomb.InstallerTeam ? QuickChatList.Attack : QuickChatList.Defense;

            // 역할을 아직 모르면: 공통 목록이 있으면 공통, 없으면 공격 목록
            return chatSet.CountOf(QuickChatList.Common) > 0 ? QuickChatList.Common : QuickChatList.Attack;
        }
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 보내기

    /// <summary>목록 창에서 메시지를 눌렀을 때. 보냈으면 true</summary>
    public bool TrySend(QuickChatList list, int index)
    {
        if (!CanUse || CooldownRemaining > 0f) return false;
        if (chatSet.GetText(list, index) == null) return false;
        if (net == null) net = InGameNet.Ensure();

        lastSendTime = Time.unscaledTime;
        net.Send(NetPacketType.QuickChat, w =>
        {
            w.WriteByte((byte)list);
            w.WriteByte((byte)index);
        }, true);
        return true;
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 받기

    private void HandleQuickChat(NetPacket packet)
    {
        if (net == null || chatSet == null) return;

        // 1) 보낸 사람이 같은 팀(나 포함)인지 확인. 상대 팀이면 버린다.
        NetPlayer sender = net.GetPlayer(packet.Sender);
        if (sender == null || !TeamView.IsMyTeam(sender.Team)) return;

        // 2) 내용 읽기 (잘못된 패킷은 무시)
        QuickChatList list;
        int index;
        try
        {
            var reader = packet.OpenReader();
            list = (QuickChatList)reader.ReadByte();
            index = reader.ReadByte();
        }
        catch (System.Exception) { return; }

        string text = chatSet.GetText(list, index);
        if (text == null) return;

        // 3) 너무 빠른 연속 메시지는 무시
        float now = Time.unscaledTime;
        float last;
        if (!packet.FromLocal && lastReceiveTime.TryGetValue(sender.SessionId, out last) && now - last < receiveMinInterval) return;
        lastReceiveTime[sender.SessionId] = now;

        // 4) 표시
        Color color = TeamView.ColorOf(sender);   // 나 = 노랑 / 같은 팀 = 파랑 (TeamColorSettings)
        ShowFeed(sender, text, color);
        ShowBubble(sender, text, color);
    }

    // 팀 메시지 기록 한 줄 (킬로그와 같은 방식: 최근 줄이 맨 위)
    private void ShowFeed(NetPlayer sender, string text, Color color)
    {
        if (feedParent == null || feedItemPrefab == null) return;

        QuickChatFeedItem item = Instantiate(feedItemPrefab, feedParent);
        Color background = color;
        background.a = feedBackgroundAlpha;
        item.Set(IconOf(sender.CharacterId), sender.Nickname, text, background);

        item.transform.SetAsFirstSibling();
        feed.Insert(0, item);

        int max = Mathf.Max(1, maxFeedItems);
        while (feed.Count > max)
        {
            var oldest = feed[feed.Count - 1];
            feed.RemoveAt(feed.Count - 1);
            if (oldest != null) Destroy(oldest.gameObject);
        }

        if (feedSeconds > 0f) StartCoroutine(Co_RemoveFeedAfter(item, feedSeconds));
    }

    private IEnumerator Co_RemoveFeedAfter(QuickChatFeedItem item, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (item == null || !feed.Contains(item)) yield break;   // 이미 넘쳐서 삭제된 줄

        // 0.3초 동안 흐려지며 사라짐
        const float fade = 0.3f;
        float t = 0f;
        while (t < fade && item != null)
        {
            t += Time.deltaTime;
            item.SetAlpha(1f - t / fade);
            yield return null;
        }
        feed.Remove(item);
        if (item != null) Destroy(item.gameObject);
    }

    // 보낸 캐릭터 머리 위 말풍선 (한 사람당 1개, 새 메시지가 오면 내용만 바꿈)
    private void ShowBubble(NetPlayer sender, string text, Color color)
    {
        if (bubblePrefab == null) return;
        PlayerEntity entity = PlayerEntity.Get(sender.SessionId);
        if (entity == null || !entity.IsPresent) return;   // 캐릭터가 없으면 기록 줄만 표시

        // 같은 사람의 이모트와 겹치지 않게 숨긴다 (나중 것이 보임)
        if (EmoteManager.Instance != null) EmoteManager.Instance.HideEmote(sender.SessionId);

        QuickChatBubble bubble;
        if (!bubbles.TryGetValue(sender.SessionId, out bubble) || bubble == null)
        {
            bubble = Instantiate(bubblePrefab);
            bubbles[sender.SessionId] = bubble;
        }

        Color bubbleColor = color;
        bubbleColor.a = bubbleAlpha;
        bubble.Show(entity, text, bubbleColor, bubbleSeconds);
    }

    /// <summary>이 사람의 퀵 메시지 말풍선을 바로 숨긴다 (이모트가 새로 뜰 때)</summary>
    public void HideBubble(uint sessionId)
    {
        QuickChatBubble bubble;
        if (bubbles.TryGetValue(sessionId, out bubble) && bubble != null) bubble.gameObject.SetActive(false);
    }

    private static Sprite IconOf(string characterId)
    {
        var spawner = PlayerSpawner.Instance;
        var catalog = spawner != null ? spawner.catalog : null;
        return catalog != null ? catalog.GetIcon(characterId) : null;
    }

    #endregion
}
