using UnityEngine;
using UnityEngine.Audio;

// ─────────────────────────────────────────────────────────────────────────────
// GameAudioConfig : 게임 전체가 함께 쓰는 오디오 믹서를 알려 주는 설정 파일
//
//   파일 위치 : Assets/Resources/GameAudioConfig.asset  (이름과 위치를 바꾸면 코드가 못 찾습니다!)
//   Mixer 칸 : Assets/TacticalArena.mixer
//
//   설정 창의 볼륨 슬라이더(전체/배경음/효과음/명중음/킬 사운드)는 이 믹서의 값을 바꿉니다.
//   로비·게임 씬 어디서든 같은 믹서를 쓰도록 Resources 폴더에 두었습니다.
// ─────────────────────────────────────────────────────────────────────────────

[CreateAssetMenu(menuName = "TAA/Game Audio Config", fileName = "GameAudioConfig")]
public class GameAudioConfig : ScriptableObject
{
    [Tooltip("게임 전체가 쓰는 오디오 믹서 (Assets/TacticalArena.mixer)")]
    public AudioMixer mixer;  // 게임 오디오 믹서
}
