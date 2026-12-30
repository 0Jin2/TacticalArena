using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// MapObject : 맵의 파괴벽 · 폭발물 · 함정 (레벨 디자인 v2 문서의 오브젝트 규격)
//
//  - 총알 피해는 모든 기기가 같은 Damage 패킷을 받아 각자 계산한다. (결과가 같아진다)
//  - 폭발/함정 피해는 "내 캐릭터"에게만 내 기기가 적용한다. (체력은 주인이 책임지는 기존 규칙)
// ─────────────────────────────────────────────────────────────────────────────
public enum MapObjectType { Wall, Barrel, Hive, FallingSign, Mine, Spike, Periodic }

public class MapObject : MonoBehaviour, IDamageTarget
{
    public const uint MapOwner = 0xFFFFFFF0;

    public MapObjectType type;
    public byte slot;                 // 맵 안에서 겹치지 않는 번호 (1~)
    public int maxHp = 1;             // 벽 = 체력, 폭발물 = 버티는 피격 횟수
    public int damage;                // 폭발/함정 피해, 지속 피해는 초당 값
    public float radius;              // 폭발 반경 (유닛)
    public float respawnSeconds;      // 0 = 다시 생기지 않음 (라운드 시작 때만)
    public float onSeconds = 1f;      // 주기 함정: 켜짐
    public float offSeconds;          // 주기 함정: 꺼짐 (0 = 항상 켜짐)
    public Vector2 size;              // 크기 (유닛)

    public int Hp { get; private set; }
    public float RespawnLeft { get; private set; }
    public float CloudLeft { get; private set; }

    private SpriteRenderer[] renderers;
    private Color[] colors;
    private Collider2D[] colliders;
    private float fallLeft, tick;
    private Vector3 home;

    public uint OwnerSession { get { return MapOwner; } }
    public byte Slot { get { return slot; } }
    public NetTeam Team { get { return NetTeam.None; } }
    public DamageTargetKind Kind { get { return DamageTargetKind.Deployable; } }
    public bool IsAlive { get { return Hp > 0 && fallLeft <= 0f && CloudLeft <= 0f; } }
    public bool IsOwnerLocal { get { return InGameNet.Instance != null && InGameNet.Instance.IsHost; } }
    public Vector3 Position { get { return transform.position; } }

    private bool Shootable { get { return type == MapObjectType.Wall || type == MapObjectType.Barrel || type == MapObjectType.Hive || type == MapObjectType.FallingSign; } }

    private void Awake()
    {
        renderers = GetComponentsInChildren<SpriteRenderer>(true);
        colors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++) colors[i] = renderers[i].color;
        colliders = GetComponentsInChildren<Collider2D>(true);
        home = transform.position;
        Hp = maxHp;
    }

    private void OnEnable() { if (Shootable || type == MapObjectType.Mine) DamageRegistry.Register(this); }
    private void OnDisable() { DamageRegistry.Unregister(this); }

    private static bool Playing
    {
        get { return MatchFlow.Instance == null || MatchFlow.Instance.Phase == MatchPhase.Playing; }
    }

    public void ReceiveDamage(DamageInfo info)
    {
        if (!IsAlive || info.IsHeal || info.Amount <= 0 || !Playing) return;

        // 벽은 피해량만큼, 폭발물은 맞은 횟수만큼 줄어든다.
        Hp = Mathf.Max(0, Hp - (type == MapObjectType.Wall ? info.Amount : 1));
        if (Hp > 0) { Tint(); return; }

        switch (type)
        {
            case MapObjectType.Barrel:
            case MapObjectType.Mine: Blast(info.Attacker); Remove(); break;
            case MapObjectType.Hive: CloudLeft = 5f; tick = 0f; Show(false); break;
            case MapObjectType.FallingSign: fallLeft = 0.4f; break;
            default: Remove(); break;
        }
    }

    private void Update()
    {
        if (RespawnLeft > 0f)
        {
            RespawnLeft -= Time.deltaTime;
            if (RespawnLeft <= 0f) ResetObject();
            return;
        }

        if (fallLeft > 0f)
        {
            fallLeft -= Time.deltaTime;
            transform.position += Vector3.down * (6f * Time.deltaTime);
            if (fallLeft <= 0f) { Blast(0); Remove(); }
            return;
        }

        if (CloudLeft > 0f)
        {
            CloudLeft -= Time.deltaTime;
            DamageOverTime(InRadius());
            if (CloudLeft <= 0f) Remove();
            return;
        }

        if (type == MapObjectType.Periodic)
        {
            bool on = offSeconds <= 0f || NetClock.Now % (onSeconds + offSeconds) < onSeconds;
            for (int i = 0; i < renderers.Length; i++)
            {
                var c = colors[i];
                c.a = on ? colors[i].a : colors[i].a * 0.2f;
                renderers[i].color = c;
            }
            DamageOverTime(on && Touching());
        }
        else if (type == MapObjectType.Spike && Touching())
        {
            var me = LocalPlayer();
            if (me.Health.IsInvulnerable) return;
            Hurt(me, damage, 0, DeathCause.Hazard);
            var body = me.GetComponent<Rigidbody2D>();
            if (body != null) body.linearVelocity = new Vector2(body.linearVelocity.x, 6f);
            me.Health.StartInvulnerable(1f);
        }
        else if (type == MapObjectType.Mine && Hp > 0 && Playing && Touching())
        {
            tick -= Time.deltaTime;                     // 패킷이 돌아오는 동안 다시 보내지 않는다
            if (tick > 0f) return;
            tick = 1f;
            DamageRegistry.Send(this, 0, 1, DamageFlags.Silent, DeathCause.Explosion);
        }
    }

    private void DamageOverTime(bool inside)
    {
        if (!inside || !Playing) { tick = 0f; return; }
        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 0.5f;
        Hurt(LocalPlayer(), Mathf.CeilToInt(damage * 0.5f), 0, DeathCause.Hazard);
    }

    private void Blast(uint attacker)
    {
        if (InRadius()) Hurt(LocalPlayer(), damage, attacker, DeathCause.Explosion);
    }

    private static PlayerEntity LocalPlayer()
    {
        var net = InGameNet.Instance;
        var me = net != null ? PlayerEntity.Get(net.LocalSessionId) : null;
        return me != null && me.Health != null && !me.Health.IsDead ? me : null;
    }

    private static Bounds BodyOf(PlayerEntity me)
    {
        var col = me.GetComponent<Collider2D>();
        return col != null ? col.bounds : new Bounds(me.transform.position, Vector3.one * 0.3f);
    }

    private bool Touching()
    {
        var me = LocalPlayer();
        if (me == null || !Playing) return false;
        var b = BodyOf(me);
        var p = transform.position;
        return Mathf.Abs(b.center.x - p.x) <= size.x * 0.5f + b.extents.x * 0.5f
            && Mathf.Abs(b.center.y - p.y) <= size.y * 0.5f + b.extents.y + 0.02f;
    }

    private bool InRadius()
    {
        var me = LocalPlayer();
        return me != null && Vector2.Distance(BodyOf(me).center, transform.position) <= radius;
    }

    private static void Hurt(PlayerEntity me, int amount, uint attacker, DeathCause cause)
    {
        if (me == null) return;
        me.Health.ReceiveDamage(new DamageInfo { Attacker = attacker, Amount = amount, Cause = cause });
    }

    private void Tint()
    {
        float k = Mathf.Lerp(0.45f, 1f, (float)Hp / maxHp);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].color = new Color(colors[i].r * k, colors[i].g * k, colors[i].b * k, colors[i].a);
    }

    private void Show(bool on)
    {
        foreach (var r in renderers) r.enabled = on;
        foreach (var c in colliders) c.enabled = on;
    }

    private void Remove()
    {
        Hp = 0;
        CloudLeft = 0f;
        fallLeft = 0f;
        Show(false);
        RespawnLeft = respawnSeconds;
    }

    /// <summary>처음 상태로 되돌린다. (다시 생성 / 폭탄 모드 라운드 시작)</summary>
    public void ResetObject()
    {
        Hp = maxHp;
        RespawnLeft = CloudLeft = fallLeft = 0f;
        transform.position = home;
        Show(true);
        for (int i = 0; i < renderers.Length; i++) renderers[i].color = colors[i];
    }

    /// <summary>재접속 복구</summary>
    public void Restore(int hp, float respawnLeft)
    {
        ResetObject();
        Hp = Mathf.Clamp(hp, 0, maxHp);
        if (Hp == 0) { Show(false); RespawnLeft = respawnLeft; }
        else Tint();
    }
}
