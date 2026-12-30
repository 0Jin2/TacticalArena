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

    private float countStart = -1f;   // 숫자가 올라가기 시작한 시각
    private float nextTick;
    private bool chimed;

    private void OnEnable() { countStart = -1f; nextTick = 0f; chimed = false; Refresh(); }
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
            // 골드 → 경험치 → 랭크 점수 순서로 띠리리링 올라간다
            if (countStart < 0f) countStart = Time.unscaledTime;
            float t = Time.unscaledTime - countStart;
            string rank = reporter.AddedRankPoint == 0 && reporter.RankPoint == 0 ? "-"
                : Signed(Step(reporter.AddedRankPoint, t - 1.0f)) + "\n<size=55%>현재 " + reporter.RankPoint + "점</size>";
            string exp = "+" + Step(reporter.AddedExp, t - 0.5f)
                + (reporter.Level > 0 ? "\n<size=55%>Lv." + reporter.Level + "</size>" : "");
            Set("+" + Step(reporter.LocalReward, t), exp, rank, "");

            if (t < 1.7f && t >= nextTick) { UIFx.Tick(); nextTick = t + 0.07f; }
            else if (t >= 1.7f && !chimed) { chimed = true; UIFx.Chime(); }
        }
    }

    private static int Step(int target, float time) { return Mathf.RoundToInt(target * Mathf.Clamp01(time / 0.7f)); }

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
