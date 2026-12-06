using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Audio;

// ─────────────────────────────────────────────────────────────────────────────
// HitFeedback : 내 기기에서만 재생하는 전투 피드백
//
//  1) 명중 사운드 : 내 총알/스킬이 적 캐릭터를 맞히면 "딱" 소리 (NetProjectile 이 NotifyLocalHit 호출)
//                   패킷 왕복을 기다리지 않고 판정 순간 바로 재생한다.
//  2) 화면 흔들림 : 내 캐릭터가 shakeWindow(0.3초) 안에 shakeDamageThreshold(100) 이상 피해를 받으면
//                   Cinemachine Impulse 로 카메라를 흔든다.
//  3) 진동       : 위 큰 피해와 내 캐릭터 사망 때 진동 (설정에서 끔)
//
//  PlayerSpawner 가 자동으로 붙여 주므로 씬에 직접 배치하지 않아도 된다.
//  인스펙터 값을 바꾸고 싶으면 씬의 PlayerSpawner 오브젝트에 미리 붙여 두면 된다.
// ─────────────────────────────────────────────────────────────────────────────

public class HitFeedback : MonoBehaviour
{
    public static HitFeedback Instance { get; private set; }

    /// <summary>화면 흔들림 배율 (0 = 끔, 1 = 기본). 설정 화면에서 바꾼다.</summary>
    public static float ShakeScale = 1f;

    [Header("명중 사운드")]
    [Tooltip("비워 두면 짧은 '틱' 소리를 코드로 만들어 쓴다.")]
    public AudioClip hitConfirmClip;
    [Tooltip("비워 두면 오디오 믹서의 Hit 그룹(설정 > 명중음 볼륨)을 쓴다.")]
    public AudioMixerGroup hitConfirmMixer;
    [Range(0f, 1f)] public float hitConfirmVolume = 0.8f;
    [Tooltip("이 시간(초) 안에 여러 발이 맞으면 한 번만 재생 (산탄 등)")]
    public float hitConfirmMinInterval = 0.05f;

    [Header("화면 흔들림")]
    public float shakeWindow = 0.3f;
    [Tooltip("shakeWindow 초 안에 이만큼 이상 피해를 받아야 흔들림")]
    public int shakeDamageThreshold = 100;
    [Tooltip("흔들림 세기 (월드 단위). 게임 중 카메라 Orthographic Size 가 1 이라 0.1 이면 화면 높이의 약 5%")]
    public float shakeForce = 0.12f;
    public float shakeDuration = 0.3f;

    private AudioSource source;
    private float lastHitConfirmTime = -999f;
    private CinemachineImpulseSource impulse;
    private PlayerHealth watchedHealth;
    private readonly Queue<KeyValuePair<float, int>> recentDamage = new Queue<KeyValuePair<float, int>>();
    private int recentDamageSum;

    // ═════════════════════════════════════════════════════════════════════════
    #region 수명

    private void Awake()
    {
        Instance = this;

        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        if (hitConfirmClip == null) hitConfirmClip = CreateDefaultTick();

        // 코드로 AddComponent 하면 인스펙터에서 붙일 때의 기본값(Reset)이 적용되지 않는다.
        // 그대로 두면 ImpulseType 이 신호 없는 Legacy 라서 아무 흔들림도 생기지 않으므로 직접 채운다.
        impulse = gameObject.AddComponent<CinemachineImpulseSource>();
        impulse.ImpulseDefinition = new CinemachineImpulseDefinition
        {
            ImpulseChannel = 1,
            ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform,   // 거리와 상관없이 같은 세기
            ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Rumble,
            CustomImpulseShape = new AnimationCurve(),
            ImpulseDuration = shakeDuration,
            DissipationDistance = 100f,
            DissipationRate = 0.25f,
            PropagationSpeed = 343f,
        };
        impulse.DefaultVelocity = Vector3.one;
    }

    private void OnEnable()
    {
        PlayerEntity.OnSpawned += HandleSpawned;
        PlayerEntity.OnDespawned += HandleDespawned;
        if (PlayerEntity.Local != null) Watch(PlayerEntity.Local);
    }

    private void OnDisable()
    {
        PlayerEntity.OnSpawned -= HandleSpawned;
        PlayerEntity.OnDespawned -= HandleDespawned;
        Unwatch();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        EnsureImpulseListener();
    }

    private void HandleSpawned(PlayerEntity e)
    {
        if (e != null && e.IsMine) Watch(e);
    }

    private void HandleDespawned(PlayerEntity e)
    {
        if (e != null && watchedHealth != null && e.Health == watchedHealth) Unwatch();
    }

    private void Watch(PlayerEntity e)
    {
        if (e.Health == null || e.Health == watchedHealth) return;
        Unwatch();
        watchedHealth = e.Health;
        watchedHealth.OnDamaged += HandleLocalDamaged;
        watchedHealth.OnDeath += HandleLocalDeath;
        EnsureImpulseListener();
    }

    private void Unwatch()
    {
        if (watchedHealth != null)
        {
            watchedHealth.OnDamaged -= HandleLocalDamaged;
            watchedHealth.OnDeath -= HandleLocalDeath;
        }
        watchedHealth = null;
        recentDamage.Clear();
        recentDamageSum = 0;
    }

    /// <summary>임펄스는 카메라에 Listener 가 있어야 보인다. 빠져 있으면 붙여 준다.</summary>
    private void EnsureImpulseListener()
    {
        var cam = FindAnyObjectByType<CinemachineCamera>();
        if (cam == null) return;
        var listener = cam.GetComponent<CinemachineImpulseListener>();
        if (listener == null)
        {
            // 이것도 Reset 기본값이 적용되지 않으므로 인스펙터 기본값과 같게 채운다.
            listener = cam.gameObject.AddComponent<CinemachineImpulseListener>();
            listener.ApplyAfter = CinemachineCore.Stage.Noise;
            listener.ChannelMask = 1;
            listener.Gain = 1f;
            listener.Use2DDistance = true;
            listener.UseCameraSpace = true;
            listener.SignalCombinationMode = CinemachineImpulseListener.SignalCombinationModes.Additive;
            listener.ReactionSettings = new CinemachineImpulseListener.ImpulseReaction
            {
                AmplitudeGain = 1f,
                FrequencyGain = 1f,
                Duration = 1f,
            };
        }
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 명중 사운드

    /// <summary>[사격자 기기] 내 공격이 대상을 맞혔다고 판정한 순간 호출</summary>
    public static void NotifyLocalHit(IDamageTarget target, uint attacker)
    {
        if (Instance == null || target == null) return;
        if (target.Kind != DamageTargetKind.Player || !target.IsAlive) return;

        var local = PlayerEntity.Local;
        if (local == null || local.SessionId != attacker) return;

        var health = target as PlayerHealth;
        if (health != null && health.IsInvulnerable) return;

        Instance.PlayHitConfirm();
    }

    private void PlayHitConfirm()
    {
        if (hitConfirmClip == null) return;
        if (Time.unscaledTime - lastHitConfirmTime < hitConfirmMinInterval) return;
        lastHitConfirmTime = Time.unscaledTime;

        // 믹서의 Hit 그룹(설정 > 명중음 볼륨)으로 보낸다. Hit 그룹이 없으면 예전처럼 코드에서 볼륨을 곱한다.
        var mixer = hitConfirmMixer != null ? hitConfirmMixer : GameAudio.Hit;
        if (mixer == null && PlayerEntity.Local != null && PlayerEntity.Local.Health != null)
            mixer = PlayerEntity.Local.Health.hitMixer;
        if (mixer == null) mixer = GameAudio.Sfx;
        source.outputAudioMixerGroup = mixer;
        bool volumeByMixer = mixer != null && mixer == GameAudio.Hit;
        float volume = hitConfirmVolume * (volumeByMixer ? 1f : GameSettings.Data.hitSoundVolume);
        if (volume <= 0f) return;
        source.PlayOneShot(hitConfirmClip, volume);
    }

    /// <summary>에셋이 없을 때 쓰는 기본 명중음 (짧고 높은 '틱')</summary>
    private static AudioClip CreateDefaultTick()
    {
        const int rate = 44100;
        const float seconds = 0.07f;
        int count = Mathf.CeilToInt(rate * seconds);
        var data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate;
            float env = Mathf.Exp(-t * 60f);
            float tone = Mathf.Sin(2f * Mathf.PI * 1900f * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * 3100f * t) * 0.3f;
            data[i] = tone * env * 0.6f;
        }
        var clip = AudioClip.Create("HitConfirmTick", count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 화면 흔들림

    private void HandleLocalDamaged(int dmg, uint attacker)
    {
        if (dmg <= 0) return;

        float now = Time.time;
        recentDamage.Enqueue(new KeyValuePair<float, int>(now, dmg));
        recentDamageSum += dmg;

        while (recentDamage.Count > 0 && now - recentDamage.Peek().Key > shakeWindow)
            recentDamageSum -= recentDamage.Dequeue().Value;

        if (recentDamageSum < shakeDamageThreshold) return;

        // 한 번 흔들면 누적을 비워서, 이어지는 작은 피해마다 계속 흔들리지 않게 한다.
        recentDamage.Clear();
        recentDamageSum = 0;
        Shake();
        GameSettings.Vibrate();
    }

    private void HandleLocalDeath(uint killer)
    {
        GameSettings.Vibrate();
    }

    private void Shake()
    {
        float scale = Mathf.Max(0f, ShakeScale);
        if (scale <= 0f || impulse == null) return;

        impulse.ImpulseDefinition.ImpulseDuration = shakeDuration;
        Vector2 dir = Random.insideUnitCircle.normalized;
        if (dir == Vector2.zero) dir = Vector2.right;
        impulse.GenerateImpulse(new Vector3(dir.x, dir.y, 0f) * shakeForce * scale);
    }

    #endregion
}
