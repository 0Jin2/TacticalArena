using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// DamageNumbers : 내가 준 피해량을 맞은 대상 머리 위에 숫자로 띄운다 (내 기기에서만)
//
//  - CombatRouter 가 Damage 패킷을 받을 때 NotifyDamage 를 부른다.
//    가해자가 나이고, 회복/무음 피해가 아니고, 대상이 무적이 아닐 때만 띄운다.
//  - 같은 대상에게 mergeWindow(0.1초) 안에 들어온 피해는 숫자 하나로 합친다. (산탄총 펠릿 등)
//  - 숫자는 대상을 따라가며 위로 떠오르다 사라진다.
//  - 한 번에 많이 생기므로 오브젝트 풀링: 다 쓴 숫자는 지우지 않고 꺼 두었다가 다시 쓴다.
//  - 화면 UI(Overlay Canvas)에 그리므로 카메라 줌과 상관없이 같은 크기로 보인다.
//
//  처음 필요할 때 스스로 만들어지므로 씬에 배치하지 않아도 된다.
// ─────────────────────────────────────────────────────────────────────────────

public class DamageNumbers : MonoBehaviour
{
    /// <summary>숫자 표시 여부. 설정 화면에서 바꾼다.</summary>
    public static bool Enabled = true;

    public static DamageNumbers Instance { get; private set; }

    [Header("모양")]
    public float fontSize = 40f;
    public Color normalColor = Color.white;
    public Color bigHitColor = new Color(1f, 0.8f, 0.2f);
    [Tooltip("이 값 이상이면 큰 피해 색과 크기로 표시")]
    public int bigHitThreshold = 50;
    public float bigHitScale = 1.3f;
    [Tooltip("대상 위치(발밑)에서 위로 띄울 높이 (월드 단위). 이름표가 약 0.48 높이에 있다.")]
    public float worldYOffset = 0.6f;
    [Tooltip("숫자끼리 겹치지 않게 좌우로 흩뿌릴 폭 (화면 픽셀)")]
    public float randomX = 30f;

    [Header("합산 (산탄총)")]
    [Tooltip("같은 대상에게 이 시간(초) 안에 들어온 피해는 숫자 하나로 합쳐서 보여 준다. 0 이면 합치지 않음")]
    public float mergeWindow = 0.1f;

    [Header("움직임")]
    public float lifetime = 0.8f;
    [Tooltip("살아 있는 동안 위로 떠오르는 거리 (화면 픽셀)")]
    public float risePixels = 70f;

    [Header("풀링")]
    public int prewarm = 12;
    [Tooltip("동시에 보이는 최대 개수. 넘으면 가장 오래된 숫자를 다시 쓴다.")]
    public int maxActive = 40;

    private class Item
    {
        public TextMeshProUGUI Text;
        public RectTransform Rect;
        public IDamageTarget Target;
        public Vector3 WorldPos;
        public float XJitter;
        public float StartTime;
        public float MergeUntil;   // 이 시각 전에 같은 대상이 또 맞으면 이 숫자에 더한다
        public int Amount;
        public float Scale;
        public Color Color;
    }

    private Canvas canvas;
    private RectTransform canvasRect;
    private Camera cam;
    private readonly Stack<Item> pool = new Stack<Item>();
    private readonly List<Item> active = new List<Item>();

    // ═════════════════════════════════════════════════════════════════════════
    #region 외부에서 부르는 곳

    /// <summary>Damage 패킷 수신 시 (대상이 피해를 적용하기 전에) 호출</summary>
    public static void NotifyDamage(IDamageTarget target, DamageInfo info)
    {
        if (!Enabled || target == null) return;
        if (info.IsHeal || info.IsSilent || info.Amount <= 0) return;

        var net = InGameNet.Instance;
        if (net == null || info.Attacker == 0 || info.Attacker != net.LocalSessionId) return;
        if (target.OwnerSession == info.Attacker) return;          // 자기 자신에게 준 피해

        if (!target.IsAlive) return;
        var health = target as PlayerHealth;
        if (health != null && health.IsInvulnerable) return;

        if (Instance == null)
        {
            var go = new GameObject("DamageNumbers");
            go.AddComponent<DamageNumbers>();
        }
        Instance.Spawn(target, info.Amount);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 수명

    private void Awake()
    {
        Instance = this;
        BuildCanvas();
        for (int i = 0; i < prewarm; i++) pool.Push(CreateItem());
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void BuildCanvas()
    {
        var canvasGo = new GameObject("DamageNumbersCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        canvas = canvasGo.GetComponent<Canvas>();
        // HUD 와 같이 메인 카메라 영역 안에만 그린다.
        // (Overlay 로 그리면 화면 비율이 16:9 가 아닐 때 카메라 밖 빈 영역에 숫자가 지워지지 않고 남는다)
        var mainCam = Camera.main;
        if (mainCam != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = mainCam;
            canvas.planeDistance = 100f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // 캐릭터 스프라이트가 Default 레이어에서 정렬 순서 200 까지 쓰므로, 그보다 위인 UI 레이어에 그린다.
        canvas.sortingLayerName = "UI";
        canvas.sortingOrder = 11;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        canvasRect = (RectTransform)canvasGo.transform;
    }

    private Item CreateItem()
    {
        var go = new GameObject("DamageNumber", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;            // 캔버스 왼쪽 아래 기준 좌표
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(200f, 60f);

        var text = go.AddComponent<TextMeshProUGUI>();
        text.alignment = TextAlignmentOptions.Center;
        text.fontStyle = FontStyles.Bold;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        if (GameHud.Instance != null && GameHud.Instance.blueTeamScoreText != null)
            text.font = GameHud.Instance.blueTeamScoreText.font;
        text.outlineWidth = 0.25f;
        text.outlineColor = new Color32(0, 0, 0, 220);

        go.SetActive(false);
        return new Item { Text = text, Rect = rt };
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 생성 / 반납

    private void Spawn(IDamageTarget target, int amount)
    {
        float now = Time.unscaledTime;

        // 산탄총처럼 여러 발이 거의 동시에 맞으면 숫자를 따로 띄우지 않고 합친다.
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var same = active[i];
            if (same.Target != target || now > same.MergeUntil) continue;
            same.Amount += amount;
            same.StartTime = now;                              // 합칠 때마다 다시 튀어 오르게
            ApplyLook(same);
            Place(same, 0f);
            return;
        }

        Item item;
        if (pool.Count > 0) item = pool.Pop();
        else if (active.Count < Mathf.Max(1, maxActive)) item = CreateItem();
        else { item = active[0]; active.RemoveAt(0); }        // 너무 많으면 가장 오래된 것을 재사용

        item.Target = target;
        item.WorldPos = target.Position;
        item.XJitter = Random.Range(-randomX, randomX);
        item.StartTime = now;
        item.MergeUntil = now + Mathf.Max(0f, mergeWindow);
        item.Amount = amount;
        item.Text.fontSize = fontSize;
        ApplyLook(item);
        item.Text.transform.SetAsLastSibling();                // 최신 숫자가 위에 그려지게
        item.Text.gameObject.SetActive(true);

        active.Add(item);
        Place(item, 0f);
    }

    private void ApplyLook(Item item)
    {
        bool big = item.Amount >= bigHitThreshold;
        item.Scale = big ? bigHitScale : 1f;
        item.Color = big ? bigHitColor : normalColor;
        item.Text.text = item.Amount.ToString();
        item.Text.color = item.Color;
    }

    private void Release(Item item)
    {
        item.Target = null;
        item.Text.gameObject.SetActive(false);
        pool.Push(item);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 매 프레임

    private void LateUpdate()
    {
        if (active.Count == 0) return;
        float now = Time.unscaledTime;

        for (int i = active.Count - 1; i >= 0; i--)
        {
            var item = active[i];
            float t = (now - item.StartTime) / Mathf.Max(0.01f, lifetime);
            if (t >= 1f)
            {
                active.RemoveAt(i);
                Release(item);
                continue;
            }

            // 대상이 살아 있는 동안은 따라가고, 사라지면 마지막 위치에 남는다.
            var target = item.Target;
            if (target != null && !(target is Object unityObj && unityObj == null) && target.IsAlive)
                item.WorldPos = target.Position;

            Place(item, t);
        }
    }

    private void Place(Item item, float t)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        Vector3 screen = cam.WorldToScreenPoint(item.WorldPos + Vector3.up * worldYOffset);
        if (screen.z < 0f) { item.Text.alpha = 0f; return; }

        Vector2 local;
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, uiCam, out local);
        // 캔버스 가운데 기준 → 왼쪽 아래 기준으로 바꾼다
        local += canvasRect.rect.size * 0.5f;

        float ease = 1f - (1f - t) * (1f - t);                 // 처음엔 빠르게, 나중엔 천천히 떠오름
        item.Rect.anchoredPosition = local + new Vector2(item.XJitter, ease * risePixels);

        // 처음에 살짝 커졌다가 원래 크기로, 마지막 40% 동안 흐려짐
        float pop = t < 0.15f ? Mathf.Lerp(1.4f, 1f, t / 0.15f) : 1f;
        item.Rect.localScale = Vector3.one * item.Scale * pop;
        float alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        var c = item.Color;
        c.a = alpha;
        item.Text.color = c;
    }

    #endregion
}
