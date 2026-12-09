using UnityEngine;

namespace DeliveryRider
{
    // Results tab: stars, the tree and the vehicle for testers. Stars and nodes change at once; the vehicle follows the
    // stars from the next day, as in play.
    public sealed partial class DevTools
    {
        private string growthPreset = "";

        private void DrawGrowth()
        {
            GUILayout.Space(10);
            GUILayout.Label("성장 (별·특성·탈것)", title);
            var run = session != null ? session.Progress : null;
            if (run == null) { GUILayout.Label("진행 정보 없음", note); return; }
            var settings = session.GrowthSettings;
            GUILayout.Label($"별 {run.Stars}개 · 포인트 {GrowthTree.SpentPoints(run)}/{GrowthTree.TotalPoints(run.Stars, settings)}"
                + $" · 탈것 오늘 {session.VehicleName(session.TodayVehicleTier)} / 내일 {session.VehicleName(session.TomorrowVehicleTier)}"
                + $"\n특성: {GrowthTree.Summary(run)}", note);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("별 +3 (포인트 1)")) AddStars(run, 3);
            if (GUILayout.Button("별 +10")) AddStars(run, 10);
            if (GUILayout.Button("특성 초기화")) { run.ClearGrowth(); status = "특성을 초기화했습니다."; }
            var rider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider != null && rider.Star != null && GUILayout.Button("★ 충전·연료 채우기"))
            {
                rider.DevFillStar();
                status = $"{GrowthTree.Info(rider.Star.Value).Name}: Q를 누르세요.";
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            growthPreset = GUILayout.TextField(growthPreset);
            if (GUILayout.Button("특성 넣기", GUILayout.Width(90f)))
            {
                GrowthTree.DevApply(run, settings, growthPreset, out string report);
                status = report;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("예: fall:phone=3,lid=2,roll=2;fight:power=3;use:air=3 (규칙을 어겨도 넣고 문제를 알려 줍니다)", note);
            GUILayout.Label("◆·★ 키: fall star · fight breakfree, chain, star · use step, airdrop, reverse, star", note);
            GUI.enabled = !session.IsSettled && !run.IsEnded;
            if (GUILayout.Button("지금 하루 끝내기 (정산·특성 창)"))
            {
                status = session.DevCloseDayNow() ? "하루를 끝냈습니다." : "지금은 끝낼 수 없습니다.";
                SetOpen(false);
                GUI.enabled = true;
                GUIUtility.ExitGUI();
            }
            GUI.enabled = true;
        }

        private void AddStars(RunProgress run, int amount)
        {
            run.SetStarsForDevelopment(run.Stars + amount);
            status = $"별 {run.Stars}개 (탈것은 다음 날부터)";
        }
    }
}
