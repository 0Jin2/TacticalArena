using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// UIFx : UI 연출 모음 (씬에 직접 붙이지 않아도 게임이 켜질 때 자동으로 만들어진다)
//   - 팝업 : 열릴 때 톡 튀어나오고, 닫힐 때 살짝 작아지며 사라짐 (UIPopupFx)
//   - 버튼 : 누르면 눌리는 모션 + 클릭음 (다른 클릭음이 이미 나면 겹치지 않음)
//   - 숫자 : CountTo 로 쓰면 띠리리링 올라감
//   플레이 중 화면(HUD)은 건드리지 않는다. 플레이 씬에서는 팝업(결과창·설정창)에만 적용.
//   블러 처리된 배경을 가진 팝업은 배경을 눌러도 닫힌다. (PopupBackdropClose)
//   팝업을 새로 만들면 아래 PopupNames 에 이름을 추가하면 된다.
// ─────────────────────────────────────────────────────────────────────────────
public class UIFx : MonoBehaviour
{
    private static readonly HashSet<string> PopupNames = new HashSet<string>
    {
        // 로비
        "Shop_BG", "CharacterSkin_BG", "WeaponSkin_BG", "Currency_BG", "ProfileDetail_BG", "UserProfile_BG", "Customize_BG",
        "MailPopup", "SocialPopup", "Notice_BG", "Attendance_BG", "Rank_BG", "PassPopup_BG", "ModeSelectPage_BG",
        "PartyInvite_BG", "CharacterDetail_BG", "ShopConfirm_BG", "SettingPopup_BG", "CouponPopup_BG", "BlockList_BG",
        "SettingsDialog_BG", "LogoutConfirm_BG", "DeleteAccountConfirm_BG", "PartyInviteReceived_BG", "PlayerAction_BG",
        "LeavePenalty_BG", "TrainingConfirm_BG", "CustomerCenterPopup", "ChatReportPopup_BG",
        // 로그인
        "ServerNotice_BG", "NicknamePanel",
        // 플레이 (결과창만)
        "ResultPanel"
    };

    private static UIFx instance;
    private AudioSource audioSource;
    private AudioClip clickClip, tickClip, chimeClip;
    private readonly List<UIPopupFx> closed = new List<UIPopupFx>();
    private readonly Dictionary<TMP_Text, Coroutine> counting = new Dictionary<TMP_Text, Coroutine>();
    private Button pressed;
    private Vector3 pressedScale;
    private Vector2 pressedPos;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("UIFx");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<UIFx>();
        SceneManager.sceneLoaded += instance.OnSceneLoaded;
        instance.Attach(SceneManager.GetActiveScene());
    }

    private void Awake()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        clickClip = Tone("click", 0.05f, 0.35f, 900f, 600f);
        tickClip = Tone("tick", 0.035f, 0.22f, 1500f, 1500f);
        chimeClip = Tone("chime", 0.45f, 0.3f, 1046f, 1568f);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) { closed.Clear(); counting.Clear(); Attach(scene); }

    private void Attach(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<RectTransform>(true))
            {
                if (!PopupNames.Contains(t.name)) continue;
                if (t.GetComponent<UIPopupFx>() == null) t.gameObject.AddComponent<UIPopupFx>();
                PopupBackdropClose.TryAttach(t.gameObject);   // 블러 배경을 누르면 팝업 닫기
            }
    }

    // ── 효과음 (파일 없이 코드로 만든 짧은 소리, 설정의 효과음 볼륨을 따른다) ──
    private static AudioClip Tone(string name, float seconds, float volume, float from, float to)
    {
        const int rate = 44100;
        var data = new float[(int)(rate * seconds)];
        float phase = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float p = (float)i / data.Length;
            float hz = name == "chime" ? (p < 0.3f ? from : to) : Mathf.Lerp(from, to, p);
            phase += 2f * Mathf.PI * hz / rate;
            data[i] = Mathf.Sin(phase) * volume * (1f - p) * Mathf.Clamp01(i / 80f);
        }
        var clip = AudioClip.Create("UIFx_" + name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Play(AudioClip clip)
    {
        GameAudio.Route(audioSource);
        audioSource.PlayOneShot(clip);
    }

    public static void Tick() { if (instance != null) instance.Play(instance.tickClip); }
    public static void Chime() { if (instance != null) instance.Play(instance.chimeClip); }

    // ── 버튼 ──
    private void Update()
    {
        if (Input.GetMouseButtonDown(0)) Press();
        if (pressed != null && Input.GetMouseButtonUp(0)) Release();
    }

    private static Button ButtonUnderPointer()
    {
        if (EventSystem.current == null) return null;
        var data = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(data, hits);
        return hits.Count > 0 ? hits[0].gameObject.GetComponentInParent<Button>() : null;
    }

    private void Press()
    {
        var button = ButtonUnderPointer();
        if (button == null || !button.IsInteractable()) return;
        string scene = SceneManager.GetActiveScene().name;
        bool menu = scene == "LobbyPage" || scene == "LoginPage";
        if (!menu && button.GetComponentInParent<UIPopupFx>() == null) return;   // 플레이 중 HUD 는 그대로
        if (CoversScreen((RectTransform)button.transform)) return;               // 배경 닫기 버튼은 제외
        pressed = button;
        var rt = (RectTransform)button.transform;
        pressedScale = rt.localScale;
        pressedPos = rt.anchoredPosition;
        ApplyScale(rt, pressedPos, pressedScale, 0.92f);
    }

    private void Release()
    {
        var button = pressed;
        pressed = null;
        bool clicked = ButtonUnderPointer() == button;
        var rt = (RectTransform)button.transform;
        ApplyScale(rt, pressedPos, pressedScale, 1f);
        if (!clicked) return;
        if (button.gameObject.activeInHierarchy) StartCoroutine(Scale(rt, pressedPos, pressedScale, 0.92f, 0.14f));
        StartCoroutine(ClickSound());
    }

    // 버튼에 원래 연결된 클릭음이 있으면 그것만 들리게 한 박자 기다려 확인한다
    private IEnumerator ClickSound()
    {
        yield return null;
        foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (source != audioSource && source.isPlaying && !source.loop && source.clip != null && source.clip.length < 3f) yield break;
        Play(clickClip);
    }

    private static bool CoversScreen(RectTransform rt)
    {
        var canvas = rt.GetComponentInParent<Canvas>();
        if (canvas == null) return false;
        canvas = canvas.rootCanvas;
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, c[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(cam, c[2]);
        return (max.x - min.x) * (max.y - min.y) > Screen.width * Screen.height * 0.5f;
    }

    /// <summary>버튼의 pivot 이 어디에 있든 "버튼 가운데"를 기준으로 factor 배 크기로 만든다 (basePos·baseScale = 눌리기 전 값)</summary>
    private static void ApplyScale(RectTransform rt, Vector2 basePos, Vector3 baseScale, float factor)
    {
        rt.localScale = baseScale * factor;
        // pivot 을 기준으로 줄어들기 때문에 생기는 위치 어긋남을 되돌려 가운데가 제자리에 있게 한다
        Vector2 size = rt.rect.size;
        var shift = new Vector3(
            (0.5f - rt.pivot.x) * size.x * baseScale.x * (1f - factor),
            (0.5f - rt.pivot.y) * size.y * baseScale.y * (1f - factor), 0f);
        shift = rt.localRotation * shift;
        rt.anchoredPosition = basePos + new Vector2(shift.x, shift.y);
    }

    /// <summary>from 배 크기에서 원래 크기로 톡 돌아온다 (버튼 가운데 기준)</summary>
    private static IEnumerator Scale(RectTransform t, Vector2 basePos, Vector3 normal, float from, float seconds)
    {
        for (float time = 0f; time < seconds && t != null; time += Time.unscaledDeltaTime)
        {
            ApplyScale(t, basePos, normal, Mathf.LerpUnclamped(from, 1f, EaseOutBack(time / seconds)));
            yield return null;
        }
        if (t != null) ApplyScale(t, basePos, normal, 1f);
    }

    public static float EaseOutBack(float p)
    {
        p = Mathf.Clamp01(p) - 1f;
        return 1f + p * p * (2.7f * p + 1.7f);
    }

    // ── 숫자 올라가기 ──
    public static void CountTo(TMP_Text text, int value)
    {
        if (text == null) return;
        int from;
        if (instance == null || !text.gameObject.activeInHierarchy || !int.TryParse(text.text, out from) || from == value)
        {
            if (instance != null) instance.Stop(text);
            text.text = value.ToString();
            return;
        }
        instance.Stop(text);
        instance.counting[text] = instance.StartCoroutine(instance.Count(text, from, value));
    }

    private void Stop(TMP_Text text)
    {
        Coroutine running;
        if (counting.TryGetValue(text, out running) && running != null) StopCoroutine(running);
        counting.Remove(text);
    }

    private IEnumerator Count(TMP_Text text, int from, int to)
    {
        float nextTick = 0f;
        for (float time = 0f; time < 0.7f && text != null; time += Time.unscaledDeltaTime)
        {
            text.text = Mathf.RoundToInt(Mathf.Lerp(from, to, time / 0.7f)).ToString();
            if (to > from && time >= nextTick) { Play(tickClip); nextTick += 0.07f; }
            yield return null;
        }
        if (text != null) text.text = to.ToString();
    }

    // ── 팝업 닫힘: 그림만 복사한 "잔상"이 사라진다 (원래 팝업은 바로 꺼지므로 게임 동작은 그대로) ──
    public static void Closed(UIPopupFx popup) { if (instance != null) instance.closed.Add(popup); }

    private void LateUpdate()
    {
        if (closed.Count == 0) return;
        foreach (var popup in closed)
        {
            if (popup == null || popup.gameObject.activeSelf) continue;
            var parent = popup.transform.parent;
            if (parent == null || !parent.gameObject.activeInHierarchy) continue;
            if (popup.GetComponentsInChildren<Transform>(true).Length > 800) continue;   // 너무 큰 창은 복사하지 않음
            Ghost(popup);
        }
        closed.Clear();
    }

    private void Ghost(UIPopupFx popup)
    {
        // 꺼진 상태로 복사되므로 복사본의 스크립트는 실행되지 않는다
        var ghost = Instantiate(popup.gameObject, popup.transform.parent, false);
        ghost.name = "UIFxGhost";
        ghost.transform.SetSiblingIndex(popup.transform.GetSiblingIndex() + 1);
        for (int pass = 0; pass < 3; pass++)
        {
            var all = ghost.GetComponentsInChildren<Behaviour>(true);
            for (int i = all.Length - 1; i >= 0; i--)
            {
                var b = all[i];
                if (b == null || b is Graphic || b is Canvas || b is Mask || b is RectMask2D || b is BaseMeshEffect || b is CanvasGroup) continue;
                if (IsRequired(b)) continue;
                DestroyImmediate(b);
            }
        }
        foreach (var g in ghost.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        var group = ghost.GetComponent<CanvasGroup>();
        if (group == null) group = ghost.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        ghost.SetActive(true);
        StartCoroutine(FadeGhost(ghost, group));
    }

    // 같은 오브젝트의 다른 부품이 이것을 필요로 하면 나중에 지운다
    private static bool IsRequired(Behaviour target)
    {
        foreach (var other in target.GetComponents<Component>())
        {
            if (other == null || other == target) continue;
            foreach (RequireComponent need in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
            {
                if (Needs(need.m_Type0, target) || Needs(need.m_Type1, target) || Needs(need.m_Type2, target)) return true;
            }
        }
        return false;
    }

    private static bool Needs(Type type, Behaviour target) { return type != null && type.IsInstanceOfType(target); }

    private IEnumerator FadeGhost(GameObject ghost, CanvasGroup group)
    {
        var targets = UIPopupFx.ScaleTargets((RectTransform)ghost.transform);
        var scales = targets.ConvertAll(t => t.localScale);
        for (float time = 0f; time < 0.14f && ghost != null; time += Time.unscaledDeltaTime)
        {
            float p = time / 0.14f;
            group.alpha = 1f - p;
            for (int i = 0; i < targets.Count; i++) targets[i].localScale = scales[i] * Mathf.Lerp(1f, 0.93f, p);
            yield return null;
        }
        if (ghost != null) Destroy(ghost);
    }
}
