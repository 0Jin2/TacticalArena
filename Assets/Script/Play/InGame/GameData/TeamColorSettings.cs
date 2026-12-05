using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// TeamColorSettings : 팀 표시 색/이름을 한곳에서 정하는 설정 파일
//
//   색 규칙 (보는 사람 기준)
//     나       = 노랑   (내 닉네임, 내 체력바 등)
//     같은 팀  = 파랑
//     상대 팀  = 빨강
//   팀 이름: 1팀 / 2팀 (내부적으로는 Red = 1팀, Blue = 2팀)
//
//   사용법
//     - 이 파일은 Assets/Resources/TeamColorSettings 에셋으로 이미 만들어 두었습니다.
//       색을 바꾸고 싶으면 그 에셋을 클릭해 인스펙터에서 바꾸면 모든 UI 에 한 번에 반영됩니다.
//     - 에셋이 없거나 이름이 다르면 아래 기본값을 사용합니다. (에셋 이름과 위치를 바꾸지 마세요)
// ─────────────────────────────────────────────────────────────────────────────

[CreateAssetMenu(fileName = "TeamColorSettings", menuName = "TAA/Team Color Settings")]
public class TeamColorSettings : ScriptableObject
{
    [Header("글자 / 체력바 색 (보는 사람 기준)")]
    public Color selfColor = new Color(1f, 0.85f, 0.2f, 1f);     // 나 (노랑)
    public Color allyColor = new Color(0.35f, 0.6f, 1f, 1f);     // 같은 팀 (파랑)
    public Color enemyColor = new Color(1f, 0.35f, 0.35f, 1f);   // 상대 팀 (빨강)
    public Color unknownColor = Color.white;                     // 팀을 아직 모를 때 (예외 상황)

    [Header("색약 모드: 적록 (빨강·초록 구분이 어려울 때)")]
    public Color redGreenSelfColor = new Color(0.94f, 0.89f, 0.26f, 1f);    // 나 (밝은 노랑)
    public Color redGreenAllyColor = new Color(0.34f, 0.71f, 0.91f, 1f);    // 같은 팀 (하늘색)
    public Color redGreenEnemyColor = new Color(0.84f, 0.37f, 0f, 1f);      // 상대 팀 (주황)

    [Header("색약 모드: 청황 (파랑·노랑 구분이 어려울 때)")]
    public Color blueYellowSelfColor = new Color(1f, 1f, 1f, 1f);           // 나 (흰색)
    public Color blueYellowAllyColor = new Color(0.2f, 0.85f, 0.85f, 1f);   // 같은 팀 (청록)
    public Color blueYellowEnemyColor = new Color(0.95f, 0.25f, 0.45f, 1f); // 상대 팀 (진분홍)

    [Header("팀 이름")]
    public string team1Name = "1팀";  // 1팀 이름 (내부 이름 Red)
    public string team2Name = "2팀";  // 2팀 이름 (내부 이름 Blue)
}
