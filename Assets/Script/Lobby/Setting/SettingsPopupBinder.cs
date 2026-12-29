using System;
using System.Collections.Generic;
using BackEnd;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// SettingsPopupBinder : 디자인된 설정 팝업(SettingPopup)을 GameSettings 와 연결
//
//   로비   : SettingsManager 가 Awake 에서 팝업에 붙인다.
//   게임 중 : GameHud 가 각 모드 씬의 설정 팝업에 붙인다. (inGame = true)
//   (씬에 직접 배치할 필요 없음)
//
//   팝업 안의 줄을 "이름"으로 찾는다. 이름을 바꾸면 연결이 끊기니 아래 이름을 유지해야 한다.
//     켜기/끄기 줄 : <줄 이름>/Options/Option_0(켜기), Option_1(끄기)
//     여러 선택 줄 : <줄 이름>/Options/Option_0, Option_1, Option_2 ... (순서 = 값)
//     슬라이더 줄  : <줄 이름>/Slider  (0~1)
//     버튼 줄      : <줄 이름>/Button
//     프레임       : FRAME_Toggle/30, 60, 120
//
//   값은 바꾸는 즉시 기기에 저장·적용되고, 1초 뒤 서버(뒤끝 Settings 테이블)에도 저장된다.
//   팝업을 닫을 때는 기다리지 않고 바로 서버에 저장한다.
// ─────────────────────────────────────────────────────────────────────────────

public class SettingsPopupBinder : MonoBehaviour
{
    private readonly List<Action> refreshers = new List<Action>();
    private bool refreshing;
    private bool inGame;
    private GameObject popupRoot;          // 팝업 전체 (어두운 배경 포함, SettingPopup_BG)
    private CouponPopupUI couponPopup;     // 쿠폰 입력 창
    private SettingsDialogUI dialog;       // 확인/안내 창

    /// <summary>팝업에 연결한다. 이미 연결돼 있으면 그대로 둔다.</summary>
    /// <param name="popup">설정 팝업 (SettingPopup)</param>
    /// <param name="inGameScene">게임 씬이면 true (버튼 배치 편집 전에 팝업을 닫는다)</param>
    public static SettingsPopupBinder Attach(GameObject popup, bool inGameScene = false)
    {
        if (popup == null) return null;
        var binder = popup.GetComponent<SettingsPopupBinder>();
        if (binder != null) return binder;
        binder = popup.AddComponent<SettingsPopupBinder>();
        binder.inGame = inGameScene;
        binder.Bind();
        return binder;
    }

    private void Bind()
    {
        popupRoot = transform.parent != null ? transform.parent.gameObject : gameObject;
        couponPopup = popupRoot.GetComponentInChildren<CouponPopupUI>(true);
        dialog = popupRoot.GetComponentInChildren<SettingsDialogUI>(true);
        if (couponPopup != null) couponPopup.gameObject.SetActive(false);
        if (dialog != null) dialog.gameObject.SetActive(false);

        // 프레임
        BindFps("FRAME_Toggle");

        // 게임 플레이
        BindOnOff("AutoReload", d => d.autoReload, (d, v) => d.autoReload = v);
        BindOnOff("Vibration", d => d.vibration, (d, v) => d.vibration = v);
        BindOnOff("CameraShake", d => d.shakeEnabled, (d, v) => d.shakeEnabled = v);
        BindSlider("CameraShakeStrength", d => d.shakeStrength, (d, v) => d.shakeStrength = v, d => d.shakeEnabled);
        BindOnOff("DamageNumber", d => d.showDamageNumbers, (d, v) => d.showDamageNumbers = v);
        BindOnOff("HPNumber", d => d.showHpNumbers, (d, v) => d.showHpNumbers = v);
        BindOnOff("PingFPS", d => d.showPingFps, (d, v) => d.showPingFps = v);

        // 그래픽
        BindChoice("GraphicQuality", d => d.graphicsQuality, (d, v) => d.graphicsQuality = v);

        // 조작
        BindOnOff("LeftHandMode", d => d.leftHanded, (d, v) => d.leftHanded = v);
        BindChoice("JoystickType", d => d.joystickType, (d, v) => d.joystickType = v);
        BindSlider("JoystickSize", d => d.joystickSize, (d, v) => d.joystickSize = v);
        BindSlider("JoystickSensitivity", d => d.joystickSensitivity, (d, v) => d.joystickSensitivity = v);
        BindButton("ButtonLayout", OpenButtonLayout);

        // 접근성
        BindChoice("ColorBlindMode", d => d.colorBlindMode, (d, v) => d.colorBlindMode = v);
        BindSlider("UIScale", d => d.uiScale, (d, v) => d.uiScale = v);

        // 사운드 (오디오 믹서)
        BindSlider("MASTER_SOUND", d => d.masterVolume, (d, v) => d.masterVolume = v);
        BindSlider("BGM_SOUND", d => d.bgmVolume, (d, v) => d.bgmVolume = v);
        BindSlider("SFX_SOUND", d => d.sfxVolume, (d, v) => d.sfxVolume = v);
        BindSlider("HIT_SOUND", d => d.hitSoundVolume, (d, v) => d.hitSoundVolume = v);
        BindSlider("KILL_SOUND", d => d.killSoundVolume, (d, v) => d.killSoundVolume = v);
        BindOnOff("BackgroundMute", d => d.muteInBackground, (d, v) => d.muteInBackground = v);

        // 알림 · 소셜
        BindOnOff("PartyInvite", d => d.partyInvite, (d, v) => d.partyInvite = v);
        BindOnOff("PushAlarm", d => d.pushAlarm, (d, v) => d.pushAlarm = v);

        // 계정
        BindButton("Coupon", OpenCoupon);
        if (!inGame) BindButton("CustomerCenter", OpenCustomerCenter);   // 고객센터는 로비에만 있음
        BindButton("Terms", OpenTerms);
        BindButton("Privacy", OpenPrivacy);

        GameSettings.Changed += Refresh;
        Refresh();
    }

    private void OnEnable()
    {
        Refresh();
    }

    private void OnDisable()
    {
        // 팝업을 닫을 때 : 1초를 기다리지 않고 바로 서버에 저장
        GameSettings.FlushToServer();
    }

    private void OnDestroy()
    {
        GameSettings.Changed -= Refresh;
    }

    private void Refresh()
    {
        refreshing = true;
        for (int i = 0; i < refreshers.Count; i++) refreshers[i]();
        refreshing = false;
    }

    private void Change(Action<GameSettingsData> change)
    {
        if (refreshing) return;
        GameSettings.Modify(change);
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 버튼 동작

    private void OpenButtonLayout()
    {
        // 게임 중에는 실제 조작 버튼을 보면서 옮겨야 하므로 설정 팝업을 닫고 편집 화면을 연다.
        if (inGame && popupRoot != null) popupRoot.SetActive(false);
        HudLayoutEditor.Open();
    }

    private static bool LoggedIn
    {
        get
        {
            try { return Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate); }
            catch (Exception) { return false; }
        }
    }

    private void Notice(string message)
    {
        if (dialog != null) dialog.ShowNotice(message);
        else Debug.LogWarning("[설정] " + message);
    }

    /// <summary>쿠폰 입력 창 열기</summary>
    private void OpenCoupon()
    {
        if (couponPopup != null) couponPopup.Open();
        else Notice("쿠폰 입력 창을 찾지 못했어요.");
    }

    /// <summary>고객센터 : 로비의 고객센터 창 (보낸 문의는 뒤끝 콘솔 > 1:1 문의에 올라감)</summary>
    private void OpenCustomerCenter()
    {
        if (!LoggedIn)
        {
            Notice("로그인 후 문의할 수 있어요.");
            return;
        }
        if (!CustomerCenterPopup.Open()) Notice("고객센터는 로비에서 이용할 수 있어요.");
    }

    /// <summary>이용약관 : 뒤끝 콘솔 > 정책 관리에 등록한 이용약관 주소를 연다.</summary>
    private void OpenTerms() { OpenPolicy("termsURL", "이용약관"); }
    private void OpenPrivacy() { OpenPolicy("privacyURL", "개인정보 처리방침"); }

    // 뒤끝 콘솔에 등록한 정책 주소를 읽어 브라우저로 연다
    private void OpenPolicy(string urlKey, string title)
    {
        if (!LoggedIn)
        {
            Notice("로그인 후 확인할 수 있어요.");
            return;
        }

        Backend.Policy.GetPolicyV2(bro => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (this == null) return;
            string url = null;
            try
            {
                if (bro != null && bro.IsSuccess())
                {
                    var json = bro.GetReturnValuetoJSON();
                    if (json != null && json.ContainsKey("policy"))
                    {
                        var policy = json["policy"];
                        if (policy != null && policy.ContainsKey(urlKey) && policy[urlKey] != null)
                            url = policy[urlKey].ToString();
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[설정] " + title + " 정보를 읽지 못했어요: " + e.Message); }

            if (!string.IsNullOrEmpty(url))
            {
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
                Application.OpenURL(url);
            }
            else
            {
                Notice(title + " 주소가 아직 등록되지 않았어요.");
                if (bro != null && !bro.IsSuccess()) Debug.LogWarning("[설정] " + title + " 불러오기 실패: " + bro);
            }
        }));
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 연결

    private Transform FindRow(string rowName)
    {
        var row = FindDeep(transform, rowName);
        if (row == null) Debug.LogWarning("SettingsPopupBinder: 설정 팝업에서 '" + rowName + "' 줄을 찾지 못했습니다.");
        return row;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child.name == name) return child;
            var found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private Toggle[] FindOptions(string rowName)
    {
        var row = FindRow(rowName);
        var options = row != null ? row.Find("Options") : null;
        if (options == null) return new Toggle[0];

        var list = new List<Toggle>();
        for (int i = 0; ; i++)
        {
            var t = options.Find("Option_" + i);
            if (t == null) break;
            var toggle = t.GetComponent<Toggle>();
            if (toggle != null) list.Add(toggle);
        }
        return list.ToArray();
    }

    /// <summary>프레임 : FRAME_Toggle 아래 30 / 60 / 120 토글</summary>
    private void BindFps(string rowName)
    {
        var row = FindRow(rowName);
        if (row == null) return;

        var toggles = new List<KeyValuePair<int, Toggle>>();
        foreach (int fps in GameSettings.FpsOptions)
        {
            var t = row.Find(fps.ToString());
            var toggle = t != null ? t.GetComponent<Toggle>() : null;
            if (toggle == null) continue;
            int value = fps;
            toggle.onValueChanged.AddListener(on => { if (on) Change(d => d.fps = value); });
            toggles.Add(new KeyValuePair<int, Toggle>(value, toggle));
        }

        refreshers.Add(() =>
        {
            int selected = GameSettings.Data.fps;
            foreach (var pair in toggles) pair.Value.SetIsOnWithoutNotify(pair.Key == selected);
        });
    }

    /// <summary>켜기(Option_0) / 끄기(Option_1)</summary>
    private void BindOnOff(string rowName, Func<GameSettingsData, bool> get, Action<GameSettingsData, bool> set)
    {
        BindChoice(rowName, d => get(d) ? 0 : 1, (d, v) => set(d, v == 0));
    }

    /// <summary>Option_0, Option_1 ... 중 하나 (순서 = 값)</summary>
    private void BindChoice(string rowName, Func<GameSettingsData, int> get, Action<GameSettingsData, int> set)
    {
        var toggles = FindOptions(rowName);
        if (toggles.Length == 0) return;

        for (int i = 0; i < toggles.Length; i++)
        {
            int value = i;
            toggles[i].onValueChanged.AddListener(on => { if (on) Change(d => set(d, value)); });
        }

        refreshers.Add(() =>
        {
            int selected = get(GameSettings.Data);
            for (int i = 0; i < toggles.Length; i++) toggles[i].SetIsOnWithoutNotify(i == selected);
        });
    }

    /// <summary>0~1 슬라이더. enabledWhen 이 false 면 슬라이더를 막는다.</summary>
    private void BindSlider(string rowName, Func<GameSettingsData, float> get, Action<GameSettingsData, float> set,
        Func<GameSettingsData, bool> enabledWhen = null)
    {
        var row = FindRow(rowName);
        var slider = row != null ? row.GetComponentInChildren<Slider>(true) : null;
        if (slider == null) return;

        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        slider.onValueChanged.AddListener(v => Change(d => set(d, v)));

        refreshers.Add(() =>
        {
            var d = GameSettings.Data;
            slider.SetValueWithoutNotify(get(d));
            if (enabledWhen != null) slider.interactable = enabledWhen(d);
        });
    }

    private void BindButton(string rowName, Action onClick)
    {
        var row = FindRow(rowName);
        var button = row != null ? row.GetComponentInChildren<Button>(true) : null;
        if (button != null) button.onClick.AddListener(() => onClick());
    }

    #endregion
}
