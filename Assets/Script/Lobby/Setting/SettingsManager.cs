using UnityEngine;
using UnityEngine.Audio;

// ─────────────────────────────────────────────────────────────────────────────
// SettingsManager : 로비의 설정 담당 (씬의 SettingManager 오브젝트)
//
//   Awake : 디자인된 설정 팝업(SettingPopup)에 SettingsPopupBinder 를 붙여 모든 항목을 연결한다.
//           (프레임 30/60/120, 전체·배경음·효과음 볼륨도 이제 팝업에서 바로 저장된다 → 저장 버튼 필요 없음)
//   Start : 로그인한 계정의 설정을 뒤끝 Settings 테이블에서 불러와 적용한다.
//           (처음 들어온 계정이면 지금 설정으로 테이블에 줄을 새로 만든다)
//
//   실제 저장·적용은 GameSettings 가, 볼륨은 GameAudio(오디오 믹서)가 담당한다.
// ─────────────────────────────────────────────────────────────────────────────

public class SettingsManager : MonoBehaviour
{
    [Header("오디오 믹서 (Assets/TacticalArena.mixer)")]
    [Tooltip("비워 두면 Resources/GameAudioConfig 에 들어 있는 믹서를 사용")]
    public AudioMixer audioMixer;

    [Header("설정 팝업")]
    [Tooltip("디자인된 설정 팝업. 비워 두면 씬에서 이름이 SettingPopup 인 오브젝트를 찾는다.")]
    public GameObject settingsPopup;

    void Awake()
    {
        if (audioMixer != null) GameAudio.SetMixer(audioMixer);
        SetupSettingsPopup();
        GameSettings.Apply();
    }

    void Start()
    {
        // 서버에 저장된 설정 불러오기 (기기에 아직 못 올린 변경이 있으면 그것을 먼저 올린다)
        GameSettings.LoadFromServer();
    }

    /// <summary>디자인된 설정 팝업의 항목들을 GameSettings 에 연결</summary>
    void SetupSettingsPopup()
    {
        if (settingsPopup == null)
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name == "SettingPopup" && t.gameObject.scene == gameObject.scene) { settingsPopup = t.gameObject; break; }
            }
        }
        if (settingsPopup != null) SettingsPopupBinder.Attach(settingsPopup);
        else Debug.LogWarning("SettingsManager: 설정 팝업(SettingPopup)을 찾지 못했습니다.");
    }
}
