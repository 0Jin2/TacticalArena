using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

// ─────────────────────────────────────────────────────────────────────────────
// GameAudio : 오디오 믹서(Assets/TacticalArena.mixer)를 다루는 곳
//
//   믹서 구조 (그룹 = 소리가 지나가는 통로)
//     Master ─┬─ BGM          : 배경음 (로비/로그인 BGM, 게임 BGM)
//             └─ SFX ─┬─ Hit  : 명중음 (내 공격이 적에게 맞았을 때 "딱")
//                     └─ Kill : 킬 사운드 (내가 적을 처치했을 때)
//     SFX 에는 버튼 클릭, 발사·점프·재장전·피격·스킬 소리가 들어간다.
//     Hit / Kill 은 SFX 안에 있으므로 효과음 볼륨을 내리면 같이 작아진다.
//
//   설정 창 슬라이더 → 믹서 값 (Exposed Parameter 이름)
//     전체 음량 → MasterVolume / 배경음 → BGMVolume / 효과음 → SFXVolume
//     명중음 볼륨 → HitVolume / 킬 사운드 볼륨 → KillVolume
//
//   믹서 그룹이 비어 있는 AudioSource 는 씬이 열릴 때 자동으로 SFX(배경음 스크립트가 있으면 BGM)로 연결한다.
//   (믹서에 연결되지 않은 소리는 설정 창 볼륨이 적용되지 않기 때문)
// ─────────────────────────────────────────────────────────────────────────────

public static class GameAudio
{
    public const string MasterParam = "MasterVolume";
    public const string BgmParam = "BGMVolume";
    public const string SfxParam = "SFXVolume";
    public const string HitParam = "HitVolume";
    public const string KillParam = "KillVolume";

    private const string ConfigPath = "GameAudioConfig";   // Resources/GameAudioConfig.asset
    private const string MixerName = "TacticalArena";

    private static AudioMixer mixer;
    private static bool configLoaded;
    private static float nextSearchTime;
    private static readonly Dictionary<string, AudioMixerGroup> groupCache = new Dictionary<string, AudioMixerGroup>();

    /// <summary>게임 오디오 믹서 (Resources/GameAudioConfig → 없으면 이미 불러온 TacticalArena 믹서)</summary>
    public static AudioMixer Mixer
    {
        get
        {
            if (mixer != null) return mixer;

            if (!configLoaded)
            {
                configLoaded = true;
                var config = Resources.Load<GameAudioConfig>(ConfigPath);
                if (config != null && config.mixer != null) SetMixer(config.mixer);
            }

            if (mixer == null && Time.realtimeSinceStartup >= nextSearchTime)
            {
                nextSearchTime = Time.realtimeSinceStartup + 2f;   // 못 찾았을 때 매번 찾지 않도록 2초에 한 번만
                foreach (var m in Resources.FindObjectsOfTypeAll<AudioMixer>())
                {
                    if (m != null && m.name == MixerName) { SetMixer(m); break; }
                }
            }
            return mixer;
        }
    }

    /// <summary>쓸 믹서를 직접 정한다. (SettingsManager 의 Audio Mixer 칸)</summary>
    public static void SetMixer(AudioMixer value)
    {
        if (value == null || value == mixer) return;
        mixer = value;
        groupCache.Clear();
    }

    public static AudioMixerGroup Bgm { get { return Group("Master/BGM"); } }
    public static AudioMixerGroup Sfx { get { return Group("Master/SFX"); } }
    public static AudioMixerGroup Hit { get { return Group("Master/SFX/Hit"); } }
    public static AudioMixerGroup Kill { get { return Group("Master/SFX/Kill"); } }

    /// <summary>"Master/SFX/Hit" 처럼 경로로 그룹을 찾는다. 없으면 null</summary>
    public static AudioMixerGroup Group(string groupPath)
    {
        AudioMixerGroup group;
        if (groupCache.TryGetValue(groupPath, out group) && group != null) return group;

        var m = Mixer;
        if (m == null) return null;

        string last = groupPath;
        int slash = groupPath.LastIndexOf('/');
        if (slash >= 0) last = groupPath.Substring(slash + 1);

        group = null;
        var found = m.FindMatchingGroups(groupPath);
        if (found != null)
        {
            foreach (var g in found)
            {
                if (g != null && g.name == last) { group = g; break; }
            }
        }
        groupCache[groupPath] = group;
        return group;
    }

    /// <summary>설정 값(0~1)을 믹서 볼륨(dB)에 적용</summary>
    public static void ApplyVolumes(GameSettingsData d)
    {
        if (d == null || Mixer == null) return;
        SetVolume(MasterParam, d.masterVolume);
        SetVolume(BgmParam, d.bgmVolume);
        SetVolume(SfxParam, d.sfxVolume);
        SetVolume(HitParam, d.hitSoundVolume);
        SetVolume(KillParam, d.killSoundVolume);
    }

    /// <summary>0~1 → dB (-80 ~ 0). 0 이면 완전히 끈다.</summary>
    public static float ToDecibel(float volume01)
    {
        if (volume01 <= 0.0001f) return -80f;
        return Mathf.Clamp(Mathf.Log10(Mathf.Clamp01(volume01)) * 20f, -80f, 0f);
    }

    private static void SetVolume(string parameter, float volume01)
    {
        if (!mixer.SetFloat(parameter, ToDecibel(volume01)))
            Debug.LogWarning("GameAudio: 믹서에 '" + parameter + "' 값이 없습니다. (Exposed Parameter 이름 확인)");
    }

    /// <summary>AudioSource 의 믹서 그룹이 비어 있으면 원하는 그룹(없으면 SFX)으로 연결</summary>
    public static void Route(AudioSource source, AudioMixerGroup preferred = null)
    {
        if (source == null || source.outputAudioMixerGroup != null) return;
        var group = preferred != null ? preferred : Sfx;
        if (group != null) source.outputAudioMixerGroup = group;
    }

    /// <summary>열린 씬들에서 믹서에 연결되지 않은 AudioSource 를 찾아 연결 (배경음 스크립트가 있으면 BGM, 나머지는 SFX)</summary>
    public static void RouteUnassignedSources()
    {
        if (Mixer == null) return;
        var bgm = Bgm;
        var sfx = Sfx;
        foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (source == null || source.outputAudioMixerGroup != null) continue;
            bool isBgm = source.GetComponent<BattleBGM>() != null || source.GetComponent<LobbyBGM>() != null;
            var group = isBgm ? bgm : sfx;
            if (group != null) source.outputAudioMixerGroup = group;
        }
    }
}
