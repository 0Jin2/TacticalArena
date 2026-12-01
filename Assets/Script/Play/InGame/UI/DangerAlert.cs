using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// DangerAlert : 내 캐릭터 위험 알림 (내 기기에서만)
//
//  1) 저체력 테두리 경고 : 체력이 lowHpRatio(30%) 이하이면 화면 가장자리가 빨갛게 깜빡인다.
//                          체력이 낮을수록 더 진하고 빠르게 깜빡인다.
//  2) 피격 방향 표시     : 다른 유저에게 맞으면 화면 가운데를 둘러싼 원 위에
//                          때린 사람 쪽을 가리키는 빨간 호가 잠깐 뜬다. (때린 사람이 움직이면 따라 돈다)
//
//  GameHud 가 자동으로 붙여 주므로 씬에 직접 배치하지 않아도 된다.
//  UI 와 이미지는 실행 중에 코드로 만든다. (스프라이트를 넣으면 그걸 쓴다)
// ─────────────────────────────────────────────────────────────────────────────

public class DangerAlert : MonoBehaviour
{
    [Header("저체력 테두리 경고")]
    [Range(0f, 1f)] public float lowHpRatio = 0.3f;
    public Color vignetteColor = new Color(0.9f, 0.05f, 0.05f, 1f);
    [Range(0f, 1f)] public float minAlpha = 0.25f;
    [Range(0f, 1f)] public float maxAlpha = 0.65f;
    public float minPulseSpeed = 2f;       // 체력이 기준선 근처일 때 (초당 깜빡임 속도)
    public float maxPulseSpeed = 5f;       // 체력이 거의 0일 때
    [Tooltip("비워 두면 가장자리가 빨간 이미지를 코드로 만든다.")]
    public Sprite vignetteSprite;

    [Header("피격 방향 표시")]
    public Color indicatorColor = new Color(1f, 0.15f, 0.15f, 0.9f);
    [Tooltip("화면 가운데에서 호까지의 거리 (기준 해상도 1920x1080 기준 픽셀)")]
    public float indicatorRadius = 260f;
    public Vector2 indicatorSize = new Vector2(220f, 80f);
    public float indicatorSeconds = 1.2f;
    public int maxIndicators = 4;
    [Tooltip("비워 두면 호 모양 이미지를 코드로 만든다.")]
    public Sprite indicatorSprite;

    private class Indicator
    {
        public RectTransform Rect;
        public Image Image;
        public uint Attacker;
        public Vector3 LastAttackerPos;
        public float ShownAt = -999f;
        public bool Active;
    }

    private PlayerHealth watched;
    private Canvas canvas;
    private Image vignette;
    private RectTransform indicatorRoot;
    private readonly List<Indicator> indicators = new List<Indicator>();

    // ═════════════════════════════════════════════════════════════════════════
    #region 수명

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
        HideAll();
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    private void HandleSpawned(PlayerEntity e)
    {
        if (e != null && e.IsMine) Watch(e);
    }

    private void HandleDespawned(PlayerEntity e)
    {
        if (e != null && watched != null && e.Health == watched) { Unwatch(); HideAll(); }
    }

    private void Watch(PlayerEntity e)
    {
        if (e.Health == null || e.Health == watched) return;
        Unwatch();
        watched = e.Health;
        watched.OnDamaged += HandleDamaged;
        watched.OnDeath += HandleDeath;
        EnsureUi();
    }

    private void Unwatch()
    {
        if (watched == null) return;
        watched.OnDamaged -= HandleDamaged;
        watched.OnDeath -= HandleDeath;
        watched = null;
    }

    private void HandleDeath(uint killer)
    {
        HideAll();
    }

    private void HideAll()
    {
        if (vignette != null) vignette.enabled = false;
        foreach (var ind in indicators) Deactivate(ind);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 매 프레임

    private void Update()
    {
        if (watched == null || canvas == null) return;
        UpdateVignette();
        UpdateIndicators();
    }

    private void UpdateVignette()
    {
        if (vignette == null) return;

        int max = Mathf.Max(1, watched.MaxHP);
        float ratio = (float)watched.CurrentHP / max;
        bool show = !watched.IsDead && watched.CurrentHP > 0 && ratio <= lowHpRatio;
        vignette.enabled = show;
        if (!show) return;

        // 0 = 기준선, 1 = 체력 거의 없음
        float danger = lowHpRatio > 0f ? 1f - Mathf.Clamp01(ratio / lowHpRatio) : 1f;
        float speed = Mathf.Lerp(minPulseSpeed, maxPulseSpeed, danger);
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed * Mathf.PI);
        float top = Mathf.Lerp(Mathf.Lerp(minAlpha, maxAlpha, 0.5f), maxAlpha, danger);
        float alpha = Mathf.Lerp(minAlpha, top, pulse);

        var c = vignetteColor;
        c.a = alpha;
        vignette.color = c;
    }

    private void UpdateIndicators()
    {
        Vector3 myPos = watched.transform.position;
        float now = Time.unscaledTime;

        foreach (var ind in indicators)
        {
            if (!ind.Active) continue;

            float age = now - ind.ShownAt;
            if (age >= indicatorSeconds || watched.IsDead) { Deactivate(ind); continue; }

            var attacker = PlayerEntity.Get(ind.Attacker);
            if (attacker != null) ind.LastAttackerPos = attacker.transform.position;
            PlaceIndicator(ind, ind.LastAttackerPos - myPos);

            // 처음 절반은 진하게, 나머지 절반 동안 흐려진다.
            float fade = Mathf.Clamp01((indicatorSeconds - age) / (indicatorSeconds * 0.5f));
            var c = indicatorColor;
            c.a *= fade;
            ind.Image.color = c;
        }
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 피격 방향

    // [내 기기] 내 캐릭터가 실제로 피해를 받았을 때
    private void HandleDamaged(int dmg, uint attacker)
    {
        if (dmg <= 0 || attacker == 0 || watched == null) return;
        if (attacker == watched.OwnerSession) return;

        var attackerEntity = PlayerEntity.Get(attacker);
        if (attackerEntity == null) return;

        EnsureUi();
        var ind = GetIndicator(attacker);
        ind.Attacker = attacker;
        ind.LastAttackerPos = attackerEntity.transform.position;
        ind.ShownAt = Time.unscaledTime;
        ind.Active = true;
        ind.Rect.gameObject.SetActive(true);
        PlaceIndicator(ind, ind.LastAttackerPos - watched.transform.position);
        ind.Image.color = indicatorColor;
    }

    // 같은 사람에게 또 맞으면 그 표시를 다시 쓰고, 아니면 빈 것 → 가장 오래된 것 순서로 쓴다.
    private Indicator GetIndicator(uint attacker)
    {
        Indicator oldest = null;
        Indicator free = null;
        foreach (var ind in indicators)
        {
            if (ind.Active && ind.Attacker == attacker) return ind;
            if (!ind.Active && free == null) free = ind;
            if (oldest == null || ind.ShownAt < oldest.ShownAt) oldest = ind;
        }
        if (free != null) return free;
        if (indicators.Count < Mathf.Max(1, maxIndicators)) return CreateIndicator();
        return oldest;
    }

    private void PlaceIndicator(Indicator ind, Vector3 worldDelta)
    {
        Vector2 dir = new Vector2(worldDelta.x, worldDelta.y);
        if (dir.sqrMagnitude < 0.0001f) dir = Vector2.up;
        dir.Normalize();

        ind.Rect.anchoredPosition = dir * indicatorRadius;
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        ind.Rect.localRotation = Quaternion.Euler(0f, 0f, angle - 90f);   // 이미지의 위쪽이 때린 사람 쪽
    }

    private void Deactivate(Indicator ind)
    {
        ind.Active = false;
        if (ind.Rect != null) ind.Rect.gameObject.SetActive(false);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region UI 만들기

    private void EnsureUi()
    {
        if (canvas != null) return;

        // GameHud 는 다른 Canvas 안에 있으므로, 그 아래에 두지 않고 씬 최상위에 따로 만든다.
        var canvasGo = new GameObject("DangerAlertCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvas = canvasGo.GetComponent<Canvas>();
        // HUD 와 같이 메인 카메라 영역 안에만 그린다.
        // (Overlay 로 그리면 화면 비율이 16:9 가 아닐 때 카메라 밖 빈 영역에 빨간색이 지워지지 않고 쌓인다)
        var cam = Camera.main;
        if (cam != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 100f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9;        // HUD(10) 아래: 테두리가 조작 버튼을 가리지 않게
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        // 화면 전체를 덮는 테두리 이미지
        var vigGo = new GameObject("LowHpVignette", typeof(RectTransform));
        vigGo.transform.SetParent(canvasGo.transform, false);
        var vrt = (RectTransform)vigGo.transform;
        vrt.anchorMin = Vector2.zero;
        vrt.anchorMax = Vector2.one;
        vrt.offsetMin = Vector2.zero;
        vrt.offsetMax = Vector2.zero;
        vignette = vigGo.AddComponent<Image>();
        vignette.sprite = vignetteSprite != null ? vignetteSprite : CreateVignetteSprite();
        vignette.raycastTarget = false;
        vignette.enabled = false;

        // 피격 방향 표시의 기준점 (화면 가운데)
        var rootGo = new GameObject("HitIndicators", typeof(RectTransform));
        rootGo.transform.SetParent(canvasGo.transform, false);
        indicatorRoot = (RectTransform)rootGo.transform;
        indicatorRoot.anchorMin = indicatorRoot.anchorMax = new Vector2(0.5f, 0.5f);
        indicatorRoot.sizeDelta = Vector2.zero;
        indicatorRoot.anchoredPosition = Vector2.zero;

        if (indicatorSprite == null) indicatorSprite = CreateArcSprite();
    }

    private Indicator CreateIndicator()
    {
        var go = new GameObject("HitIndicator", typeof(RectTransform));
        go.transform.SetParent(indicatorRoot, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = indicatorSize;
        rt.pivot = new Vector2(0.5f, 0.5f);
        var img = go.AddComponent<Image>();
        img.sprite = indicatorSprite;
        img.raycastTarget = false;
        go.SetActive(false);

        var ind = new Indicator { Rect = rt, Image = img };
        indicators.Add(ind);
        return ind;
    }

    /// <summary>가운데는 투명하고 가장자리로 갈수록 진해지는 흰색 이미지 (색은 Image.color 로 입힌다)</summary>
    private static Sprite CreateVignetteSprite()
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size * 2f - 1f;
                float ny = (y + 0.5f) / size * 2f - 1f;
                // 사각 화면 가장자리를 따라가도록 원과 사각형 거리를 섞는다
                float d = Mathf.Lerp(Mathf.Sqrt(nx * nx + ny * ny) / 1.4142f, Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny)), 0.6f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, d));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>위쪽으로 볼록한 호 모양 흰색 이미지</summary>
    private static Sprite CreateArcSprite()
    {
        const int w = 256, h = 96;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[w * h];

        Vector2 center = new Vector2(w * 0.5f, -150f);
        const float inner = 190f, outer = 225f, halfAngle = 32f;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                float r = p.magnitude;
                float ang = Mathf.Abs(Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg);   // 위쪽 = 0도

                float radial = Mathf.Min(Mathf.InverseLerp(inner, inner + 6f, r), Mathf.InverseLerp(outer, outer - 6f, r));
                float side = Mathf.InverseLerp(halfAngle, halfAngle - 12f, ang);
                float a = Mathf.Clamp01(radial) * Mathf.Clamp01(side);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    #endregion
}
