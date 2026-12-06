using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ─────────────────────────────────────────────────────────────────────────────
// SettingsPopupBinder : 로비의 디자인된 설정 팝업(SettingPopup)을 GameSettings 와 연결
//
//   SettingsManager 가 Awake 에서 팝업에 붙인다. (씬에 직접 배치할 필요 없음)
//   팝업 안의 줄을 "이름"으로 찾는다. 이름을 바꾸면 연결이 끊기니 아래 이름을 유지해야 한다.
//
//     켜기/끄기 줄 : <줄 이름>/Options/Option_0(켜기), Option_1(끄기)
//     여러 선택 줄 : <줄 이름>/Options/Option_0, Option_1, Option_2 ... (순서 = 값)
//     슬라이더 줄  : <줄 이름>/Slider  (0~1)
//
//   값은 바꾸는 즉시 저장·적용되고, 팝업을 닫을 때 서버에도 올린다.
// ─────────────────────────────────────────────────────────────────────────────

public class SettingsPopupBinder : MonoBehaviour
{
    private readonly List<Action> refreshers = new List<Action>();
    private bool refreshing;
    private bool dirty;

    /// <summary>팝업에 연결한다. 이미 연결돼 있으면 그대로 둔다.</summary>
    public static SettingsPopupBinder Attach(GameObject popup)
    {
        if (popup == null) return null;
        var binder = popup.GetComponent<SettingsPopupBinder>();
        if (binder != null) return binder;
        binder = popup.AddComponent<SettingsPopupBinder>();
        binder.Bind();
        return binder;
    }

    private void Bind()
    {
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
        BindButton("ButtonLayout", HudLayoutEditor.Open);

        // 접근성
        BindChoice("ColorBlindMode", d => d.colorBlindMode, (d, v) => d.colorBlindMode = v);
        BindSlider("UIScale", d => d.uiScale, (d, v) => d.uiScale = v);

        // 사운드
        BindSlider("HIT_SOUND", d => d.hitSoundVolume, (d, v) => d.hitSoundVolume = v);
        BindSlider("KILL_SOUND", d => d.killSoundVolume, (d, v) => d.killSoundVolume = v);
        BindOnOff("BackgroundMute", d => d.muteInBackground, (d, v) => d.muteInBackground = v);

        GameSettings.Changed += Refresh;
        Refresh();
    }

    private void OnEnable()
    {
        Refresh();
    }

    private void OnDisable()
    {
        // 팝업을 닫을 때 한 번만 서버에 올린다.
        if (!dirty) return;
        dirty = false;
        GameSettings.PushToServer();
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
        dirty = true;
        GameSettings.Modify(change);
    }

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
