using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// KillAnnouncer : 내가 킬을 했을 때 화면 가운데 문구 + 효과음  (오른쪽 위 킬로그와 별개)
//
//  첫 킬   : 이번 경기(BOMB 는 이번 라운드)에서 누구보다 먼저 낸 킬
//  연속 킬 : 죽지 않고 comboWindow 초 안에 이어서 낸 킬
//            2 = 더블 킬, 3 = 트리플 킬, 4 이상 = 멀티 킬
//  그냥 킬 : 문구 없이 킬 사운드만
//
//  연속 킬 수는 내가 죽거나, comboWindow 가 지나거나, 경기/라운드가 새로 시작되면 초기화된다.
//  MatchState 가 자동으로 붙여 주므로 씬에 직접 배치하지 않아도 된다.
//  문구 UI 는 실행 중에 코드로 만든다. (글꼴은 비워 두면 GameHud 점수 글자의 글꼴을 빌려 쓴다)
// ─────────────────────────────────────────────────────────────────────────────

public class KillAnnouncer : MonoBehaviour
{
    [Header("판정")]
    [Tooltip("이 시간(초) 안에 다음 킬을 내야 연속 킬로 인정")]
    public float comboWindow = 10f;

    [Header("문구")]
    public string firstKillText = "첫 킬!";
    public string doubleKillText = "더블 킬!";
    public string tripleKillText = "트리플 킬!";
    public string multiKillText = "멀티 킬!";
    public Color firstKillColor = new Color(1f, 0.85f, 0.3f);
    public Color doubleKillColor = new Color(0.55f, 0.9f, 1f);
    public Color tripleKillColor = new Color(1f, 0.55f, 0.25f);
    public Color multiKillColor = new Color(1f, 0.3f, 0.35f);
    public float textSize = 72f;
    [Tooltip("화면 위쪽에서 얼마나 내려올지 (0 = 맨 위, 1 = 맨 아래)")]
    [Range(0f, 1f)] public float verticalPosition = 0.3f;
    public float showSeconds = 1.4f;
    [Tooltip("비워 두면 GameHud 점수 글자의 글꼴을 쓴다 (한글 표시용)")]
    public TMP_FontAsset font;

    [Header("사운드 (비워 두면 코드로 만든 임시 소리)")]
    public AudioClip killClip;
    public AudioClip firstKillClip;
    public AudioClip doubleKillClip;
    public AudioClip tripleKillClip;
    public AudioClip multiKillClip;
    [Tooltip("비워 두면 오디오 믹서의 Kill 그룹(설정 > 킬 사운드 볼륨)을 쓴다.")]
    public AudioMixerGroup mixer;
    [Range(0f, 1f)] public float volume = 0.9f;

    private enum KillKind { Normal, First, Double, Triple, Multi }

    private MatchState state;
    private MatchFlow flow;
    private BombMode bomb;
    private AudioSource source;

    private bool anyKillThisRound;
    private int streak;
    private float lastKillTime = -999f;

    private TMP_Text label;
    private Coroutine showRoutine;

    // ═════════════════════════════════════════════════════════════════════════
    #region 수명

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;

        if (killClip == null) killClip = CreateTone(new[] { 880f }, 0.12f);
        if (firstKillClip == null) firstKillClip = CreateTone(new[] { 660f, 990f }, 0.14f);
        if (doubleKillClip == null) doubleKillClip = CreateTone(new[] { 784f, 1046f }, 0.12f);
        if (tripleKillClip == null) tripleKillClip = CreateTone(new[] { 784f, 988f, 1175f }, 0.11f);
        if (multiKillClip == null) multiKillClip = CreateTone(new[] { 784f, 988f, 1175f, 1568f }, 0.1f);
    }

    private void OnEnable()
    {
        state = GetComponent<MatchState>();
        if (state == null) state = MatchState.Instance;
        if (state != null) state.OnPlayerDied += HandlePlayerDied;
    }

    private void Start()
    {
        flow = MatchFlow.Instance;
        if (flow != null) flow.OnPhaseChanged += HandlePhaseChanged;

        bomb = BombMode.Instance;
        if (bomb != null) bomb.OnRoundStarted += HandleRoundStarted;
    }

    private void OnDisable()
    {
        if (state != null) state.OnPlayerDied -= HandlePlayerDied;
        if (flow != null) flow.OnPhaseChanged -= HandlePhaseChanged;
        if (bomb != null) bomb.OnRoundStarted -= HandleRoundStarted;
        state = null; flow = null; bomb = null;
    }

    private void HandlePhaseChanged(MatchPhase phase, bool restored)
    {
        // 재접속 복구로 Playing 이 된 경우엔 이미 킬이 있었을 수 있으므로 첫 킬을 다시 띄우지 않는다.
        if (phase == MatchPhase.Playing) ResetRound(!restored);
    }

    private void HandleRoundStarted(int round)
    {
        ResetRound(true);
    }

    private void ResetRound(bool allowFirstKill)
    {
        anyKillThisRound = !allowFirstKill;
        streak = 0;
        lastKillTime = -999f;
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 판정

    // MatchState 가 사망을 집계한 직후 모든 기기에서 같은 순서로 호출된다.
    private void HandlePlayerDied(uint victim, uint killer)
    {
        var net = InGameNet.Instance;
        if (net == null) return;
        uint me = net.LocalSessionId;

        bool isKill = killer != 0 && killer != victim;
        bool wasFirst = isKill && !anyKillThisRound;
        if (isKill) anyKillThisRound = true;

        if (victim == me)
        {
            streak = 0;                                 // 죽으면 연속 킬 끊김
            return;
        }
        if (!isKill || killer != me) return;
        if (flow != null && !flow.IsPlaying) return;

        float now = Time.time;
        streak = now - lastKillTime <= comboWindow ? streak + 1 : 1;
        lastKillTime = now;

        KillKind kind;
        if (streak >= 4) kind = KillKind.Multi;
        else if (streak == 3) kind = KillKind.Triple;
        else if (streak == 2) kind = KillKind.Double;
        else if (wasFirst) kind = KillKind.First;
        else kind = KillKind.Normal;

        Announce(kind);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 연출

    private void Announce(KillKind kind)
    {
        AudioClip clip;
        string text;
        Color color;
        switch (kind)
        {
            case KillKind.First: clip = firstKillClip; text = firstKillText; color = firstKillColor; break;
            case KillKind.Double: clip = doubleKillClip; text = doubleKillText; color = doubleKillColor; break;
            case KillKind.Triple: clip = tripleKillClip; text = tripleKillText; color = tripleKillColor; break;
            case KillKind.Multi: clip = multiKillClip; text = multiKillText; color = multiKillColor; break;
            default: clip = killClip; text = null; color = Color.white; break;
        }

        if (clip != null)
        {
            // 믹서의 Kill 그룹(설정 > 킬 사운드 볼륨)으로 보낸다. Kill 그룹이 없으면 예전처럼 코드에서 볼륨을 곱한다.
            var group = mixer != null ? mixer : GameAudio.Kill;
            if (group == null && PlayerEntity.Local != null && PlayerEntity.Local.Health != null)
                group = PlayerEntity.Local.Health.hitMixer;
            if (group == null) group = GameAudio.Sfx;
            source.outputAudioMixerGroup = group;
            bool volumeByMixer = group != null && group == GameAudio.Kill;
            float v = volume * (volumeByMixer ? 1f : GameSettings.Data.killSoundVolume);
            if (v > 0f) source.PlayOneShot(clip, v);
        }

        if (string.IsNullOrEmpty(text)) return;
        EnsureLabel();
        if (label == null) return;

        label.text = text;
        label.color = color;
        if (showRoutine != null) StopCoroutine(showRoutine);
        showRoutine = StartCoroutine(Co_Show());
    }

    private IEnumerator Co_Show()
    {
        var rt = label.rectTransform;
        label.gameObject.SetActive(true);

        const float popIn = 0.15f;
        const float fadeOut = 0.35f;
        float hold = Mathf.Max(0f, showSeconds - popIn - fadeOut);
        Color baseColor = label.color;

        // 커지면서 등장
        for (float t = 0f; t < popIn; t += Time.unscaledDeltaTime)
        {
            float k = t / popIn;
            rt.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, k);
            label.color = new Color(baseColor.r, baseColor.g, baseColor.b, k);
            yield return null;
        }
        rt.localScale = Vector3.one;
        label.color = baseColor;

        yield return new WaitForSecondsRealtime(hold);

        // 사라짐
        for (float t = 0f; t < fadeOut; t += Time.unscaledDeltaTime)
        {
            label.color = new Color(baseColor.r, baseColor.g, baseColor.b, 1f - t / fadeOut);
            yield return null;
        }

        label.gameObject.SetActive(false);
        showRoutine = null;
    }

    private void EnsureLabel()
    {
        if (label != null) return;

        var canvasGo = new GameObject("KillAnnouncerCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        // HUD 와 같이 메인 카메라 영역 안에만 그린다.
        // (Overlay 로 그리면 화면 비율이 16:9 가 아닐 때 카메라 밖 빈 영역에 글자가 지워지지 않고 남는다)
        var cam = Camera.main;
        if (cam != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 100f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // 캐릭터 스프라이트(Default 레이어, 정렬 순서 최대 200)에 가려지지 않게 UI 레이어에 그린다.
        canvas.sortingLayerName = "UI";
        canvas.sortingOrder = 50;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        var textGo = new GameObject("KillText", typeof(RectTransform));
        textGo.transform.SetParent(canvasGo.transform, false);
        var rt = (RectTransform)textGo.transform;
        float y = 1f - verticalPosition;
        rt.anchorMin = new Vector2(0f, y);
        rt.anchorMax = new Vector2(1f, y);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(0f, textSize * 1.6f);
        rt.anchoredPosition = Vector2.zero;

        label = textGo.AddComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = textSize;
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;

        var f = font;
        if (f == null && GameHud.Instance != null && GameHud.Instance.blueTeamScoreText != null)
            f = GameHud.Instance.blueTeamScoreText.font;
        if (f != null) label.font = f;

        label.outlineWidth = 0.2f;
        label.outlineColor = new Color32(0, 0, 0, 200);

        textGo.SetActive(false);
    }

    /// <summary>에셋이 없을 때 쓰는 임시 효과음 (음을 차례로 짧게 울림)</summary>
    private static AudioClip CreateTone(float[] notes, float noteSeconds)
    {
        const int rate = 44100;
        int perNote = Mathf.CeilToInt(rate * noteSeconds);
        var data = new float[perNote * notes.Length];
        for (int n = 0; n < notes.Length; n++)
        {
            for (int i = 0; i < perNote; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 12f);
                float s = Mathf.Sin(2f * Mathf.PI * notes[n] * t) * 0.75f + Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * t) * 0.25f;
                data[n * perNote + i] = s * env * 0.5f;
            }
        }
        var clip = AudioClip.Create("KillTone", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    #endregion
}
