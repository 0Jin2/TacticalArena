using TMPro;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// ResultRewardUI : 결과 화면 아래의 보상 3칸 (골드 / 경험치 / 랭크 점수)
//   값은 ResultReporter 가 서버에서 받아 온 것을 그대로 보여 준다. (앱에서 계산하지 않음)
//   ResultPanel 에 붙인다. (Tools > TAA > 게임 화면 재배치)
// ─────────────────────────────────────────────────────────────────────────────
public class ResultRewardUI : MonoBehaviour
{
    [SerializeField] private TMP_Text goldText;
    [SerializeField] private TMP_Text expText;
    [SerializeField] private TMP_Text rankText;
    [SerializeField] private TMP_Text statusText;

    private void OnEnable() { Refresh(); }
    private void Update() { Refresh(); }

    private void Refresh()
    {
        var reporter = ResultReporter.Instance;
        if (reporter == null || !reporter.RewardRequested)
        {
            Set("-", "-", "-", "보상이 없는 경기예요");
        }
        else if (!reporter.RewardConfirmed)
        {
            Set("...", "...", "...", "서버에서 보상을 확인하고 있어요");
        }
        else if (reporter.RewardVoid)
        {
            Set("+0", "+0", "+0", "기록이 맞지 않아 무효 처리된 경기예요");
        }
        else
        {
            string rank = reporter.AddedRankPoint == 0 && reporter.RankPoint == 0 ? "-"
                : Signed(reporter.AddedRankPoint) + "\n<size=55%>현재 " + reporter.RankPoint + "점</size>";
            string exp = "+" + reporter.AddedExp
                + (reporter.Level > 0 ? "\n<size=55%>Lv." + reporter.Level + "</size>" : "");
            Set("+" + reporter.LocalReward, exp, rank, "");
        }
    }

    private static string Signed(int value) { return value > 0 ? "+" + value : value.ToString(); }

    private void Set(string gold, string exp, string rank, string status)
    {
        Write(goldText, gold);
        Write(expText, exp);
        Write(rankText, rank);
        Write(statusText, status);
    }

    private static void Write(TMP_Text text, string value)
    {
        if (text != null && text.text != value) text.text = value;
    }
}
