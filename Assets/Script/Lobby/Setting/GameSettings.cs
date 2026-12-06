using System;
using System.Collections.Generic;
using BackEnd;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// GameSettings : 설정 화면에서 바꾸는 값들을 한곳에서 관리
//   로비   : 디자인된 설정 팝업(SettingPopup)을 SettingsPopupBinder 가 연결
//   게임 중 : 같은 디자인의 설정 팝업을 각 모드 씬에 두고 SettingsPopupBinder 가 연결 (GameHud)
//
//   저장 (값을 바꾸는 순간)
//     1) 기기 : PlayerPrefs "SETTINGS_OPTIONS" 에 JSON 한 줄로 바로 저장
//     2) 서버 : 뒤끝 Settings 테이블에 저장. 슬라이더를 끄는 동안 요청이 수십 번 가지 않도록
//               마지막으로 바꾼 뒤 ServerSaveDelay(1초) 가 지나면 한 번 보낸다.
//               설정 창을 닫을 때 / 앱이 내려갈 때 / 씬을 옮길 때는 기다리지 않고 바로 보낸다.
//     서버 저장에 실패하면 "아직 못 보냄" 표시를 기기에 남겨 두고, 다음 로그인 때 기기 값을 서버에 다시 올린다.
//
//   뒤끝 Settings 테이블 칸 (테이블 1줄 = 유저 1명)
//     fps (int) / masterVolume, bgmVolume, sfxVolume (float) / options (string : 모든 설정을 담은 JSON)
//
//   적용   : 값이 바뀌면 Apply() 로 각 기능(프레임, 오디오 믹서, 화면 흔들림 등)에 바로 반영하고
//            Changed 이벤트로 체력 숫자·핑 표시 같은 화면 요소에 알린다.
//   시작   : 게임이 켜질 때 자동으로 불러와 적용하므로 씬에 따로 배치할 것이 없다.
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
    // 프레임
    public int fps = 60;                    // 30 / 60 / 120

    // 일반
    public bool autoReload = true;          // 탄이 떨어지면 자동 재장전
    public bool vibration = true;           // 큰 피해·사망 시 진동

    // 화면
    public int graphicsQuality = 1;         // 0 낮음 / 1 보통 / 2 높음
    public bool shakeEnabled = true;        // 화면 흔들림
    public float shakeStrength = 0.5f;      // 흔들림 강도 슬라이더 (0~1, 0.5 = 기본 세기)
    public bool showDamageNumbers = true;   // 데미지 숫자
    public bool showHpNumbers = false;      // 체력바 위 체력 숫자
    public bool showPingFps = false;        // 핑(게임 중)·FPS 표시

    // 사운드 (0~1, 오디오 믹서에 적용)
    public float masterVolume = 1f;         // 전체 음량
    public float bgmVolume = 1f;            // 배경음
    public float sfxVolume = 1f;            // 효과음 (버튼·발사·피격·스킬 등)
    public float hitSoundVolume = 1f;       // 명중음 볼륨
    public float killSoundVolume = 1f;      // 킬 사운드 볼륨
    public bool muteInBackground = true;    // 다른 창으로 나가면 소리 끄기

    // 접근성
    public bool leftHanded = false;         // 왼손 모드: 조이스틱과 버튼 좌우 바꾸기
    public int colorBlindMode = 0;          // 색약 모드: 0 끔 / 1 적록 / 2 청황 (색은 TeamColorSettings)
    public float uiScale = 0.5f;            // 조작 UI 크기 슬라이더 (0~1, 0.5 = 100%)

    // 조작
    public int joystickType = 0;            // 0 고정 / 1 유동 (누른 자리에 조이스틱이 나타남)
    public float joystickSize = 0.5f;       // 조이스틱 크기 슬라이더 (0~1, 0.5 = 100%)
    public float joystickSensitivity = 0.5f;// 조이스틱 감도 슬라이더 (0~1, 0.5 = 보통)
    public List<HudSlot> hudLayout = new List<HudSlot>();   // 버튼 배치 편집 결과 (없으면 기본 배치)

    // 알림 · 소셜 (계정 탭)
    public bool chatEnabled = true;         // 로비 채팅 사용
    public bool partyInvite = true;         // 파티 초대 받기 (파티 기능이 생기면 이 값을 확인)
    public bool pushAlarm = true;           // 푸시 알림 받기
}

public static class GameSettings
{
    private const string PREF_KEY = "SETTINGS_OPTIONS";
    private const string PREF_SERVER_PENDING = "SETTINGS_SERVER_PENDING";   // 1 = 서버에 아직 못 올린 변경이 있음
    // 예전 버전(SettingsManager)이 따로 저장하던 키 : 처음 한 번만 읽어서 옮긴다.
    private const string OLD_PREF_FPS = "SETTINGS_FPS";
    private const string OLD_PREF_BGM = "SETTINGS_BGM";
    private const string OLD_PREF_SFX = "SETTINGS_SFX";
    private const string OLD_PREF_MASTER = "SETTINGS_MASTER";

    // ── 뒤끝 Settings 테이블 ──────────────────────────────────────────────
    public const string SERVER_TABLE = "Settings";
    public const string SERVER_COLUMN = "options";
    public const string COLUMN_FPS = "fps";
    public const string COLUMN_MASTER = "masterVolume";
    public const string COLUMN_BGM = "bgmVolume";
    public const string COLUMN_SFX = "sfxVolume";

    /// <summary>값을 마지막으로 바꾼 뒤 서버에 보내기까지 기다리는 시간(초)</summary>
    public const float ServerSaveDelay = 1f;

    public static readonly int[] FpsOptions = { 30, 60, 120 };
    public static readonly string[] GraphicsQualityNames = { "낮음", "중간", "높음" };
    public static readonly string[] JoystickTypeNames = { "고정", "유동" };
    public static readonly string[] ColorBlindNames = { "끔", "적록", "청황" };

    // 슬라이더(0~1) → 실제 배율. 0.5 가 기본값이 되도록 가운데를 1배로 둔다.
    private const float ShakeMin = 0.3f, ShakeMax = 1.7f;
    private const float UiScaleMin = 0.8f, UiScaleMax = 1.2f;
    private const float JoystickSizeMin = 0.7f, JoystickSizeMax = 1.3f;
    // QualitySettings 에서 찾을 품질 단계 이름 (없으면 순서대로 비슷한 단계를 고른다)
    private static readonly string[] QualityLevelKeys = { "Low", "Medium", "High" };

    private static GameSettingsData data;

    // 서버 저장 상태
    private static bool serverDirty;            // 서버에 보낼 변경이 있음
    private static float lastChangeTime;        // 마지막으로 값을 바꾼 시각 (Time.unscaledTime)
    private static bool serverBusy;             // 지금 서버와 통신 중
    private static string serverRowInDate = ""; // Settings 테이블 내 줄의 inDate (알면 바로 수정)
    private static string serverRowOwner = "";  // 위 inDate 가 누구 것인지 (계정이 바뀌면 다시 찾는다)

    /// <summary>설정 값이 바뀐 직후 (적용까지 끝난 뒤) 호출</summary>
    public static event Action Changed;

    /// <summary>
    /// 푸시 알림용 기기 토큰. Firebase 등 푸시 서비스를 붙이면 받은 토큰을 여기에 넣어 주세요.
    /// 푸시 알림이 켜져 있으면 뒤끝에 등록하고, 끄면 등록을 지웁니다.
    /// </summary>
    public static string PushDeviceToken
    {
        get { return pushDeviceToken; }
        set
        {
            pushDeviceToken = value;
            if (Data.pushAlarm) ApplyPushAlarm(true);
        }
    }
    private static string pushDeviceToken;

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

        // 예전 버전에서 따로 저장하던 프레임·볼륨을 옮겨 온다. (JSON 에 아직 없을 때만)
        if (json.IndexOf("\"" + COLUMN_FPS + "\"", StringComparison.Ordinal) < 0)
        {
            data.fps = PlayerPrefs.GetInt(OLD_PREF_FPS, data.fps);
            data.masterVolume = PlayerPrefs.GetFloat(OLD_PREF_MASTER, data.masterVolume);
            data.bgmVolume = PlayerPrefs.GetFloat(OLD_PREF_BGM, data.bgmVolume);
            data.sfxVolume = PlayerPrefs.GetFloat(OLD_PREF_SFX, data.sfxVolume);
        }

        Clamp(data);
        serverDirty = PlayerPrefs.GetInt(PREF_SERVER_PENDING, 0) == 1;
    }

    /// <summary>값을 바꾸고 저장(기기 즉시 + 서버 잠시 뒤) + 적용 + 알림까지 한 번에. 예) GameSettings.Modify(d => d.vibration = false);</summary>
    public static void Modify(Action<GameSettingsData> change)
    {
        if (change == null) return;
        bool oldPush = Data.pushAlarm;
        change(data);
        Clamp(data);
        SaveLocal();
        MarkServerDirty();
        Apply();
        if (oldPush != data.pushAlarm) ApplyPushAlarm(data.pushAlarm);
        if (Changed != null) Changed();
    }

    /// <summary>모든 값을 기본값으로 되돌린다.</summary>
    public static void ResetToDefault()
    {
        bool oldPush = Data.pushAlarm;
        data = new GameSettingsData();
        SaveLocal();
        MarkServerDirty();
        Apply();
        if (oldPush != data.pushAlarm) ApplyPushAlarm(data.pushAlarm);
        if (Changed != null) Changed();
    }

    // ═════════════════════════════════════════════════════════════════════════
    #region 저장 / 서버

    public static string ToJson() { return JsonUtility.ToJson(Data); }

    /// <summary>JSON 으로 덮어쓴다. (빠진 항목은 지금 값 유지)</summary>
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

    private static void MarkServerDirty()
    {
        serverDirty = true;
        lastChangeTime = Time.unscaledTime;
        PlayerPrefs.SetInt(PREF_SERVER_PENDING, 1);
        PlayerPrefs.Save();
    }

    private static bool LoggedIn
    {
        get
        {
            try { return Backend.IsInitialized && !string.IsNullOrEmpty(Backend.UserInDate); }
            catch (Exception) { return false; }
        }
    }

    /// <summary>GameSettingsRuntime 이 매 프레임 호출 : 마지막 변경 후 ServerSaveDelay 가 지나면 서버에 보낸다.</summary>
    public static void Tick()
    {
        if (!serverDirty || serverBusy) return;
        if (Time.unscaledTime - lastChangeTime < ServerSaveDelay) return;
        SaveToServer();
    }

    /// <summary>기다리지 않고 지금 서버에 보낸다. (설정 창을 닫을 때, 앱이 내려갈 때)</summary>
    public static void FlushToServer()
    {
        if (!serverDirty || serverBusy) return;
        SaveToServer();
    }

    /// <summary>예전 이름 (FlushToServer 와 같음)</summary>
    public static void PushToServer() { FlushToServer(); }

    private static void SaveToServer()
    {
        if (!LoggedIn)
        {
            // 로그인 전에는 기기에만 저장해 두고, 몇 초 뒤 다시 확인한다. (로그인하면 그때 올라간다)
            lastChangeTime = Time.unscaledTime + 4f;
            return;
        }

        serverBusy = true;
        serverDirty = false;     // 보내는 도중에 또 바뀌면 다시 true 가 되어 한 번 더 보낸다.
        var d = Data;
        var param = new Param();
        param.Add(COLUMN_FPS, d.fps);
        param.Add(COLUMN_MASTER, d.masterVolume);
        param.Add(COLUMN_BGM, d.bgmVolume);
        param.Add(COLUMN_SFX, d.sfxVolume);
        param.Add(SERVER_COLUMN, JsonUtility.ToJson(d));

        string owner = Backend.UserInDate;
        if (!string.IsNullOrEmpty(serverRowInDate) && serverRowOwner == owner)
        {
            Backend.GameData.UpdateV2(SERVER_TABLE, serverRowInDate, owner, param,
                r => GameSettingsRuntime.RunOnMainThread(() => OnServerSaved(r)));
            return;
        }

        // 내 줄의 inDate 를 아직 모르면 먼저 찾아본다. (없으면 새로 만든다)
        Backend.GameData.GetMyData(SERVER_TABLE, new Where(), 1, result => GameSettingsRuntime.RunOnMainThread(() =>
        {
            if (!result.IsSuccess())
            {
                OnServerSaved(result);
                return;
            }

            var rows = result.FlattenRows();
            if (rows.Count > 0)
            {
                serverRowInDate = rows[0]["inDate"].ToString();
                serverRowOwner = owner;
                Backend.GameData.UpdateV2(SERVER_TABLE, serverRowInDate, owner, param,
                    r => GameSettingsRuntime.RunOnMainThread(() => OnServerSaved(r)));
            }
            else
            {
                Backend.GameData.Insert(SERVER_TABLE, param, r => GameSettingsRuntime.RunOnMainThread(() =>
                {
                    if (r.IsSuccess())
                    {
                        serverRowInDate = r.GetInDate();
                        serverRowOwner = owner;
                    }
                    OnServerSaved(r);
                }));
            }
        }));
    }

    private static void OnServerSaved(BackendReturnObject result)
    {
        serverBusy = false;
        if (result != null && result.IsSuccess())
        {
            if (!serverDirty)
            {
                PlayerPrefs.SetInt(PREF_SERVER_PENDING, 0);
                PlayerPrefs.Save();
            }
            return;
        }

        Debug.LogWarning("GameSettings: 서버 설정 저장 실패 (기기에는 저장됨, 다음 변경/로그인 때 다시 시도) " + result);
        serverDirty = true;
        lastChangeTime = Time.unscaledTime + 4f;   // 실패하면 5초쯤 뒤에 다시 시도
    }

    /// <summary>
    /// 로그인 후 로비에서 한 번 호출 : 서버에 저장된 설정을 불러와 적용한다.
    /// 기기에 아직 서버로 못 보낸 변경이 있으면 반대로 기기 값을 서버에 올린다.
    /// 서버에 아직 줄이 없으면 지금 설정으로 새 줄을 만든다.
    /// </summary>
    public static void LoadFromServer()
    {
        if (!LoggedIn || serverBusy) return;

        if (serverDirty)
        {
            SaveToServer();
            return;
        }

        serverBusy = true;
        string owner = Backend.UserInDate;
        Backend.GameData.GetMyData(SERVER_TABLE, new Where(), 1, result => GameSettingsRuntime.RunOnMainThread(() =>
        {
            serverBusy = false;
            if (!result.IsSuccess())
            {
                Debug.LogWarning("GameSettings: 서버 설정 불러오기 실패 (기기 값 사용) " + result);
                return;
            }

            var rows = result.FlattenRows();
            if (rows.Count == 0)
            {
                // 처음 들어온 유저 : 지금 설정으로 서버에 줄을 만든다.
                MarkServerDirty();
                SaveToServer();
                return;
            }

            if (serverDirty) return;   // 불러오는 사이에 유저가 값을 바꿨으면 그 값을 우선한다.

            var row = rows[0];
            serverRowInDate = row["inDate"].ToString();
            serverRowOwner = owner;

            var d = Data;
            bool oldPush = d.pushAlarm;
            int intValue; float floatValue;
            if (row.ContainsKey(COLUMN_FPS) && int.TryParse(row[COLUMN_FPS].ToString(), out intValue)) d.fps = intValue;
            if (row.ContainsKey(COLUMN_MASTER) && TryParseFloat(row[COLUMN_MASTER].ToString(), out floatValue)) d.masterVolume = floatValue;
            if (row.ContainsKey(COLUMN_BGM) && TryParseFloat(row[COLUMN_BGM].ToString(), out floatValue)) d.bgmVolume = floatValue;
            if (row.ContainsKey(COLUMN_SFX) && TryParseFloat(row[COLUMN_SFX].ToString(), out floatValue)) d.sfxVolume = floatValue;

            if (row.ContainsKey(SERVER_COLUMN))
            {
                string json = row[SERVER_COLUMN].ToString();
                if (!string.IsNullOrEmpty(json))
                {
                    try { JsonUtility.FromJsonOverwrite(json, d); }
                    catch (Exception e) { Debug.LogWarning("GameSettings: 서버 options 칸을 읽지 못했습니다. " + e.Message); }
                }
            }

            Clamp(d);
            SaveLocal();
            Apply();
            if (oldPush != d.pushAlarm) ApplyPushAlarm(d.pushAlarm);
            if (Changed != null) Changed();
        }));
    }

    private static bool TryParseFloat(string text, out float value)
    {
        return float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)
            || float.TryParse(text, out value);
    }

    #endregion

    // ═════════════════════════════════════════════════════════════════════════
    #region 적용

    /// <summary>지금 값을 각 기능에 반영</summary>
    public static void Apply()
    {
        var d = Data;
        HitFeedback.ShakeScale = d.shakeEnabled ? Mathf.Lerp(ShakeMin, ShakeMax, d.shakeStrength) : 0f;
        DamageNumbers.Enabled = d.showDamageNumbers;
        ApplyGraphicsQuality(d.graphicsQuality);

        // 프레임 : 품질 단계에 VSync 가 켜져 있으면 targetFrameRate 가 무시되므로 끈다.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = d.fps;

        // 볼륨 : 오디오 믹서
        GameAudio.ApplyVolumes(d);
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
    }

    /// <summary>
    /// 푸시 알림 켜기/끄기를 뒤끝에 반영 (안드로이드)
    ///   끄기 : 뒤끝에 등록된 이 기기의 푸시 토큰을 지운다 → 푸시가 오지 않는다.
    ///   켜기 : 푸시 토큰(PushDeviceToken)이 있으면 뒤끝에 등록한다.
    ///          토큰은 Firebase 같은 푸시 서비스가 만들어 주므로, 푸시 서비스를 붙이기 전에는 켜도 등록할 토큰이 없다.
    /// </summary>
    private static void ApplyPushAlarm(bool on)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!LoggedIn) return;
        try
        {
            if (!on)
            {
                Backend.Android.DeleteDeviceToken(r =>
                {
                    if (!r.IsSuccess()) Debug.LogWarning("GameSettings: 푸시 토큰 삭제 실패 " + r);
                });
            }
            else if (!string.IsNullOrEmpty(pushDeviceToken))
            {
                Backend.Android.PutDeviceToken(pushDeviceToken, r =>
                {
                    if (!r.IsSuccess()) Debug.LogWarning("GameSettings: 푸시 토큰 등록 실패 " + r);
                });
            }
        }
        catch (Exception e) { Debug.LogWarning("GameSettings: 푸시 설정 반영 중 오류 " + e.Message); }
#endif
    }

    /// <summary>조작 UI 크기 배율 (1 = 100%)</summary>
    public static float UiScale { get { return Mathf.Lerp(UiScaleMin, UiScaleMax, Data.uiScale); } }

    /// <summary>조이스틱 크기 배율 (1 = 100%)</summary>
    public static float JoystickSize { get { return Mathf.Lerp(JoystickSizeMin, JoystickSizeMax, Data.joystickSize); } }

    /// <summary>
    /// 조이스틱 입력(-1~1)을 감도에 맞게 바꾼다.
    /// 낮게(0~0.5): 가운데 근처를 더 섬세하게 (끝까지 밀면 최고 속도는 같음)
    /// 높게(0.5~1): 조금만 밀어도 최고 속도에 가깝게
    /// </summary>
    public static Vector2 ApplyJoystickSensitivity(Vector2 move)
    {
        float s = Data.joystickSensitivity;
        float power = s < 0.5f ? Mathf.Lerp(1.8f, 1f, s * 2f) : 1f;
        float gain = s > 0.5f ? Mathf.Lerp(1f, 2f, (s - 0.5f) * 2f) : 1f;
        if (Mathf.Approximately(power, 1f) && Mathf.Approximately(gain, 1f)) return move;
        return new Vector2(Curve(move.x, power, gain), Curve(move.y, power, gain));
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
        if (Array.IndexOf(FpsOptions, d.fps) < 0) d.fps = 60;
        d.graphicsQuality = Mathf.Clamp(d.graphicsQuality, 0, GraphicsQualityNames.Length - 1);
        d.shakeStrength = Mathf.Clamp01(d.shakeStrength);
        d.colorBlindMode = Mathf.Clamp(d.colorBlindMode, 0, ColorBlindNames.Length - 1);
        d.uiScale = Mathf.Clamp01(d.uiScale);
        d.joystickType = Mathf.Clamp(d.joystickType, 0, JoystickTypeNames.Length - 1);
        d.joystickSize = Mathf.Clamp01(d.joystickSize);
        d.joystickSensitivity = Mathf.Clamp01(d.joystickSensitivity);
        if (d.hudLayout == null) d.hudLayout = new List<HudSlot>();
        d.masterVolume = Mathf.Clamp01(d.masterVolume);
        d.bgmVolume = Mathf.Clamp01(d.bgmVolume);
        d.sfxVolume = Mathf.Clamp01(d.sfxVolume);
        d.hitSoundVolume = Mathf.Clamp01(d.hitSoundVolume);
        d.killSoundVolume = Mathf.Clamp01(d.killSoundVolume);
    }

    #endregion
}
