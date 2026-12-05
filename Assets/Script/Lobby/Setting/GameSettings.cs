using System;
using System.Collections.Generic;
using BackEnd;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// GameSettings : 설정 화면(GameSettingsPanel)에서 바꾸는 값들을 한곳에서 관리
//
//   저장   : 기기(PlayerPrefs "SETTINGS_OPTIONS")에 JSON 한 줄로 저장하고,
//            로그인 상태면 뒤끝 Settings 테이블의 "options" 칸에도 올린다. (SettingsManager 가 불러옴)
//   적용   : 값이 바뀌면 Apply() 로 각 기능의 스위치(HitFeedback.ShakeScale 등)에 바로 반영하고
//            Changed 이벤트로 체력 숫자·핑 표시 같은 화면 요소에 알린다.
//   시작   : 게임이 켜질 때 자동으로 불러와 적용하므로 씬에 따로 배치할 것이 없다.
//
//   FPS / 배경음·효과음 볼륨은 기존 SettingsManager 가 그대로 담당한다.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>버튼 배치 편집으로 옮긴 조작 UI 한 개의 위치 (기본 배치 기준, 오른손·UI 크기 100% 기준 좌표)</summary>
[Serializable]
public class HudSlot
{
    public string key;
    public float x;
    public float y;
}

[Serializable]
public class GameSettingsData
{
    // 일반
    public bool autoReload = true;          // 탄이 떨어지면 자동 재장전
    public bool vibration = true;           // 큰 피해·사망 시 진동

    // 화면
    public int graphicsQuality = 1;         // 0 낮음 / 1 보통 / 2 높음
    public bool shakeEnabled = true;        // 화면 흔들림
    public int shakeLevel = 1;              // 0 약하게 / 1 보통 / 2 강하게
    public bool showDamageNumbers = true;   // 데미지 숫자
    public bool showHpNumbers = false;      // 체력바 위 체력 숫자
    public bool showPing = false;           // 핑 표시 (게임 중)
    public bool showFps = false;            // FPS 표시

    // 사운드
    public float hitSoundVolume = 1f;       // 명중음 볼륨 (0~1)
    public float killSoundVolume = 1f;      // 킬 사운드 볼륨 (0~1)
    public bool muteInBackground = true;    // 다른 창으로 나가면 소리 끄기

    // 접근성
    public bool leftHanded = false;         // 왼손 모드: 조이스틱과 버튼 좌우 바꾸기
    public bool colorBlind = false;         // 색약 모드: 팀 색을 색약용 색으로 (TeamColorSettings)
    public int uiScaleLevel = 2;            // 조작 UI 크기 (UiScaleNames 순서, 2 = 100%)

    // 조작
    public int joystickType = 0;            // 0 고정 / 1 유동 (누른 자리에 조이스틱이 나타남)
    public int joystickSizeLevel = 2;       // 조이스틱 크기 (JoystickSizeNames 순서, 2 = 100%)
    public int joystickSensitivity = 1;     // 0 낮음 / 1 보통 / 2 높음 / 3 매우 높음
    public List<HudSlot> hudLayout = new List<HudSlot>();   // 버튼 배치 편집 결과 (없으면 기본 배치)
}

public static class GameSettings
{
    private const string PREF_KEY = "SETTINGS_OPTIONS";
    private const string SERVER_TABLE = "Settings";   // SettingsManager 와 같은 테이블
    public const string SERVER_COLUMN = "options";

    public static readonly string[] GraphicsQualityNames = { "낮음", "보통", "높음" };
    public static readonly string[] ShakeLevelNames = { "약하게", "보통", "강하게" };
    public static readonly string[] UiScaleNames = { "80%", "90%", "100%", "110%", "120%" };
    private static readonly float[] UiScaleValues = { 0.8f, 0.9f, 1f, 1.1f, 1.2f };
    public static readonly string[] JoystickTypeNames = { "고정", "유동" };
    public static readonly string[] JoystickSizeNames = { "80%", "90%", "100%", "115%", "130%" };
    private static readonly float[] JoystickSizeValues = { 0.8f, 0.9f, 1f, 1.15f, 1.3f };
    public static readonly string[] JoystickSensitivityNames = { "낮음", "보통", "높음", "매우 높음" };
    private static readonly float[] ShakeLevelScale = { 0.5f, 1f, 1.6f };
    // QualitySettings 에서 찾을 품질 단계 이름 (없으면 순서대로 비슷한 단계를 고른다)
    private static readonly string[] QualityLevelKeys = { "Low", "Medium", "High" };

    private static GameSettingsData data;

    /// <summary>설정 값이 바뀐 직후 (적용까지 끝난 뒤) 호출</summary>
    public static event Action Changed;

    public static GameSettingsData Data
    {
        get { EnsureLoaded(); return data; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        EnsureLoaded();
        Apply();
        GameSettingsRuntime.Ensure();
    }

    private static void EnsureLoaded()
    {
        if (data != null) return;
        data = new GameSettingsData();
        string json = PlayerPrefs.GetString(PREF_KEY, string.Empty);
        if (!string.IsNullOrEmpty(json))
        {
            try { JsonUtility.FromJsonOverwrite(json, data); }
            catch (Exception e) { Debug.LogWarning("GameSettings: 저장된 설정을 읽지 못해 기본값을 씁니다. " + e.Message); }
        }
        Clamp(data);
    }

    /// <summary>값을 바꾸고 저장 + 적용 + 알림까지 한 번에. 예) GameSettings.Modify(d => d.vibration = false);</summary>
    public static void Modify(Action<GameSettingsData> change)
    {
        if (change == null) return;
        change(Data);
        Clamp(data);
        SaveLocal();
        Apply();
        if (Changed != null) Changed();
    }

    /// <summary>모든 값을 기본값으로 되돌린다.</summary>
    public static void ResetToDefault()
    {
        data = new GameSettingsData();
        SaveLocal();
        Apply();
        if (Changed != null) Changed();
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 저장 / 서버

    public static string ToJson() { return JsonUtility.ToJson(Data); }

    /// <summary>서버에서 받은 JSON 으로 덮어쓴다. (빠진 항목은 지금 값 유지)</summary>
    public static void LoadFromJson(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try { JsonUtility.FromJsonOverwrite(json, Data); }
        catch (Exception e) { Debug.LogWarning("GameSettings: 서버 설정을 읽지 못했습니다. " + e.Message); return; }
        Clamp(data);
        SaveLocal();
        Apply();
        if (Changed != null) Changed();
    }

    private static void SaveLocal()
    {
        PlayerPrefs.SetString(PREF_KEY, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    /// <summary>
    /// 뒤끝 Settings 테이블의 options 칸에 현재 설정을 올린다. (설정 창을 닫을 때 호출)
    /// 기존 FPS/볼륨 저장과 따로 보내므로, 이 칸이 실패해도 기존 저장에는 영향이 없다.
    /// </summary>
    public static void PushToServer()
    {
        if (!Backend.IsInitialized || string.IsNullOrEmpty(Backend.UserInDate)) return;

        string json = ToJson();
        Backend.GameData.GetMyData(SERVER_TABLE, new Where(), 1, result =>
        {
            if (!result.IsSuccess()) { Debug.LogWarning("GameSettings: 서버 설정 조회 실패 " + result); return; }

            var param = new Param();
            param.Add(SERVER_COLUMN, json);

            var rows = result.FlattenRows();
            if (rows.Count > 0)
            {
                string inDate = rows[0]["inDate"].ToString();
                Backend.GameData.UpdateV2(SERVER_TABLE, inDate, Backend.UserInDate, param, r =>
                {
                    if (!r.IsSuccess()) Debug.LogWarning("GameSettings: 서버 설정 저장 실패 " + r);
                });
            }
            else
            {
                Backend.GameData.Insert(SERVER_TABLE, param, r =>
                {
                    if (!r.IsSuccess()) Debug.LogWarning("GameSettings: 서버 설정 저장 실패 " + r);
                });
            }
        });
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 적용

    /// <summary>지금 값을 각 기능에 반영</summary>
    public static void Apply()
    {
        var d = Data;
        HitFeedback.ShakeScale = d.shakeEnabled ? ShakeLevelScale[d.shakeLevel] : 0f;
        DamageNumbers.Enabled = d.showDamageNumbers;
        ApplyGraphicsQuality(d.graphicsQuality);
    }

    private static int appliedQuality = -1;

    private static void ApplyGraphicsQuality(int level)
    {
        if (level == appliedQuality) return;
        appliedQuality = level;

        string[] names = QualitySettings.names;
        if (names == null || names.Length == 0) return;

        int index = Array.FindIndex(names, n => string.Equals(n, QualityLevelKeys[level], StringComparison.OrdinalIgnoreCase));
        if (index < 0) index = Mathf.RoundToInt(level / 2f * (names.Length - 1));   // 이름이 다르면 비율로 고른다

        if (QualitySettings.GetQualityLevel() != index) QualitySettings.SetQualityLevel(index, true);
        // 품질 단계마다 VSync 가 켜져 있으면 FPS 설정(targetFrameRate)이 무시되므로 끈다.
        QualitySettings.vSyncCount = 0;
    }

    /// <summary>조작 UI 크기 배율 (1 = 100%)</summary>
    public static float UiScale { get { return UiScaleValues[Data.uiScaleLevel]; } }

    /// <summary>조이스틱 크기 배율 (1 = 100%)</summary>
    public static float JoystickSize { get { return JoystickSizeValues[Data.joystickSizeLevel]; } }

    /// <summary>
    /// 조이스틱 입력(-1~1)을 감도에 맞게 바꾼다.
    /// 낮음: 가운데 근처를 더 섬세하게 (끝까지 밀면 최고 속도는 같음) / 높음: 조금만 밀어도 최고 속도에 가깝게
    /// </summary>
    public static Vector2 ApplyJoystickSensitivity(Vector2 move)
    {
        switch (Data.joystickSensitivity)
        {
            case 0: return new Vector2(Curve(move.x, 1.6f, 1f), Curve(move.y, 1.6f, 1f));
            case 2: return new Vector2(Curve(move.x, 1f, 1.4f), Curve(move.y, 1f, 1.4f));
            case 3: return new Vector2(Curve(move.x, 1f, 1.8f), Curve(move.y, 1f, 1.8f));
            default: return move;
        }
    }

    private static float Curve(float v, float power, float gain)
    {
        float a = Mathf.Min(1f, Mathf.Pow(Mathf.Abs(v), power) * gain);
        return Mathf.Sign(v) * a;
    }

    /// <summary>진동 설정이 켜져 있을 때만 진동 (모바일)</summary>
    public static void Vibrate()
    {
        if (!Data.vibration) return;
#if UNITY_ANDROID || UNITY_IOS
        Handheld.Vibrate();
#endif
    }

    private static void Clamp(GameSettingsData d)
    {
        d.graphicsQuality = Mathf.Clamp(d.graphicsQuality, 0, GraphicsQualityNames.Length - 1);
        d.shakeLevel = Mathf.Clamp(d.shakeLevel, 0, ShakeLevelNames.Length - 1);
        d.uiScaleLevel = Mathf.Clamp(d.uiScaleLevel, 0, UiScaleNames.Length - 1);
        d.joystickType = Mathf.Clamp(d.joystickType, 0, JoystickTypeNames.Length - 1);
        d.joystickSizeLevel = Mathf.Clamp(d.joystickSizeLevel, 0, JoystickSizeNames.Length - 1);
        d.joystickSensitivity = Mathf.Clamp(d.joystickSensitivity, 0, JoystickSensitivityNames.Length - 1);
        if (d.hudLayout == null) d.hudLayout = new List<HudSlot>();
        d.hitSoundVolume = Mathf.Clamp01(d.hitSoundVolume);
        d.killSoundVolume = Mathf.Clamp01(d.killSoundVolume);
    }

    #endregion
}
