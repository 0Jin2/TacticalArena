using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// EmoteManager : 이모트 보내기 / 받기 (플레이 씬마다 1개)
//
//  ▶ 보내기
//    - 경기 중(Playing)이고 내 캐릭터가 살아 있을 때만 보낼 수 있다.
//    - 한 번 보내면 Send Cooldown 초 동안 다시 못 보낸다. (도배 방지)
//    - 네트워크로는 [이모트 번호 1바이트] 만 보낸다. (그림은 각 기기의 Emotes 목록에서 찾음)
//
//  ▶ 받기
//    - 보낸 캐릭터 머리 위에 이모트 그림이 잠깐 떠오른다. (EmoteBubble)
//    - Team Only 를 끄면 모든 플레이어에게, 켜면 같은 팀에게만 보인다.
//    - 같은 사람의 퀵 메시지 말풍선이 떠 있으면 그 말풍선은 숨긴다. (겹치지 않게, 나중 것이 보임)
//
//  배치: 각 플레이 씬 Canvas > Emote 오브젝트 (EmoteUI 와 같은 오브젝트)
// ─────────────────────────────────────────────────────────────────────────────

public class EmoteManager : MonoBehaviour
{
    public static EmoteManager Instance { get; private set; }

    [Header("이모트 그림 (번호 순서. 모든 씬/기기에서 같은 순서여야 함, 최대 255개)")]
    public List<Sprite> emotes = new List<Sprite>();

    [Header("머리 위 이모트")]
    public EmoteBubble bubblePrefab;
    public float showSeconds = 2.5f;                 // 머리 위에 보이는 시간

    [Header("보이는 대상")]
    [Tooltip("켜면 같은 팀에게만 보이고, 끄면 상대 팀을 포함한 모든 플레이어에게 보입니다.")]
    public bool teamOnly = false;

    [Header("보내기 제한")]
    public float sendCooldown = 3f;                  // 보낸 뒤 다시 보낼 수 있을 때까지 (초)
    public float receiveMinInterval = 0.5f;          // 같은 사람이 이보다 빨리 보낸 이모트는 무시 (조작 대비)

    private InGameNet net;
    private float lastSendTime = -999f;
    private readonly Dictionary<uint, float> lastReceiveTime = new Dictionary<uint, float>();
    private readonly Dictionary<uint, EmoteBubble> bubbles = new Dictionary<uint, EmoteBubble>();

    private void Awake()
    {
        Instance = this;
    }

    private void OnEnable()
    {
        net = InGameNet.Ensure();
        net.Subscribe(NetPacketType.Emote, HandleEmote);
    }

    private void OnDisable()
    {
        if (net != null) net.Unsubscribe(NetPacketType.Emote, HandleEmote);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ── 상태 (EmoteUI 가 읽는다) ─────────────────────────────────────────────

    /// <summary>경기 중인가 (로비 없이 씬만 실행한 경우에도 true)</summary>
    public bool IsPlayingPhase
    {
        get
        {
            var flow = MatchFlow.Instance;
            return flow == null || flow.Phase == MatchPhase.Playing;
        }
    }

    /// <summary>내 캐릭터가 살아 있는가</summary>
    public bool IsLocalAlive
    {
        get
        {
            var me = PlayerEntity.Local;
            return me != null && me.IsPresent && me.Health != null && !me.Health.IsDead;
        }
    }

    public int Count { get { return emotes != null ? Mathf.Min(emotes.Count, 255) : 0; } }

    /// <summary>지금 이모트를 쓸 수 있는가 (쿨타임 제외)</summary>
    public bool CanUse { get { return Count > 0 && IsPlayingPhase && IsLocalAlive; } }

    public float CooldownRemaining { get { return Mathf.Max(0f, lastSendTime + sendCooldown - Time.unscaledTime); } }
    public float CooldownRatio { get { return sendCooldown > 0f ? CooldownRemaining / sendCooldown : 0f; } }

    public Sprite GetSprite(int index)
    {
        if (emotes == null || index < 0 || index >= Count) return null;
        return emotes[index];
    }

    // ── 보내기 ──────────────────────────────────────────────────────────────

    /// <summary>이모트 창에서 그림을 눌렀을 때. 보냈으면 true</summary>
    public bool TrySend(int index)
    {
        if (!CanUse || CooldownRemaining > 0f) return false;
        if (GetSprite(index) == null) return false;
        if (net == null) net = InGameNet.Ensure();

        lastSendTime = Time.unscaledTime;
        net.Send(NetPacketType.Emote, w => w.WriteByte((byte)index), true);
        return true;
    }

    // ── 받기 ────────────────────────────────────────────────────────────────

    private void HandleEmote(NetPacket packet)
    {
        if (net == null) return;

        NetPlayer sender = net.GetPlayer(packet.Sender);
        if (sender == null) return;
        if (teamOnly && !TeamView.IsMyTeam(sender.Team)) return;

        int index;
        try
        {
            var reader = packet.OpenReader();
            index = reader.ReadByte();
        }
        catch (System.Exception) { return; }

        Sprite sprite = GetSprite(index);
        if (sprite == null) return;

        float now = Time.unscaledTime;
        float last;
        if (!packet.FromLocal && lastReceiveTime.TryGetValue(sender.SessionId, out last) && now - last < receiveMinInterval) return;
        lastReceiveTime[sender.SessionId] = now;

        ShowEmote(sender.SessionId, sprite);
    }

    private void ShowEmote(uint sessionId, Sprite sprite)
    {
        if (bubblePrefab == null) return;
        PlayerEntity entity = PlayerEntity.Get(sessionId);
        if (entity == null || !entity.IsPresent) return;

        // 같은 사람의 퀵 메시지 말풍선과 겹치지 않게 숨긴다
        if (QuickChatManager.Instance != null) QuickChatManager.Instance.HideBubble(sessionId);

        EmoteBubble bubble;
        if (!bubbles.TryGetValue(sessionId, out bubble) || bubble == null)
        {
            bubble = Instantiate(bubblePrefab);
            bubbles[sessionId] = bubble;
        }
        bubble.Show(entity, sprite, showSeconds);
    }

    /// <summary>이 사람의 이모트를 바로 숨긴다 (퀵 메시지 말풍선이 새로 뜰 때)</summary>
    public void HideEmote(uint sessionId)
    {
        EmoteBubble bubble;
        if (bubbles.TryGetValue(sessionId, out bubble) && bubble != null) bubble.gameObject.SetActive(false);
    }
}
