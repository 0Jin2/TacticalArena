using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// PassSeasonData : 시즌 패스 한 시즌 분량의 데이터 (보상 / 일일 미션)
//   시즌마다 보상과 미션이 바뀌므로, 화면(PassPopupUI)과 데이터를 따로 나눠 두었습니다.
//   새 시즌이 오면 Project 창 > 우클릭 > Create > TacticalArena > Pass Season Data 로 파일을 하나 만들고
//   PassPopupUI 의 Season Data 칸에 넣기만 하면 화면이 새 시즌 내용으로 바뀝니다.
//   (나중에 뒤끝 차트로 옮길 때도 이 구조 그대로 차트 칸을 만들면 됩니다.)
// ─────────────────────────────────────────────────────────────────────────────
[CreateAssetMenu(fileName = "PassSeasonData", menuName = "TacticalArena/Pass Season Data")]
public class PassSeasonData : ScriptableObject
{
    [Header("시즌 정보")]
    public string seasonId = "S1";
    public string seasonName = "시즌 1";
    [Tooltip("시즌 종료 시각 (한국 시간, yyyy-MM-dd HH:mm 형식)")]
    public string seasonEndKst = "2027-01-31 23:59";
    public int expPerLevel = 1000;        // 패스 1레벨 올리는 데 필요한 경험치
    public int premiumGemPrice = 980;     // 프리미엄 패스 가격 (젬)

    [Header("레벨별 보상 (무료 / 프리미엄)")]
    public List<PassRewardTier> tiers = new List<PassRewardTier>();

    [Header("일일 미션 (매일 오전 0시 초기화)")]
    public List<PassMissionData> dailyMissions = new List<PassMissionData>();
}

[System.Serializable]
public class PassReward
{
    public string rewardName;   // 예: 골드, 젬, 스킨 이름
    public Sprite icon;
    public int amount;
}

[System.Serializable]
public class PassRewardTier
{
    public int level;
    public PassReward freeReward = new PassReward();
    public PassReward premiumReward = new PassReward();
}

[System.Serializable]
public class PassMissionData
{
    public string missionId;
    public string title;        // 예: 게임 3판 플레이
    public int goal = 1;        // 목표 횟수
    public int rewardExp = 100; // 완료 시 패스 경험치
}
