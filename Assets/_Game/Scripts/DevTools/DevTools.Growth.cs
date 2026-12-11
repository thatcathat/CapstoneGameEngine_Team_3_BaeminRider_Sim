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
            if (GUILayout.Button("별 +1 (포인트 1)")) AddStars(run, 1);
            if (GUILayout.Button("별 +10")) AddStars(run, 10);
            if (GUILayout.Button("특성 초기화")) { run.ClearGrowth(); status = "특성을 초기화했습니다."; }
            var rider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider != null && GUILayout.Button("스킬 충전 채우기"))
            {
                rider.DevFillSkills();
                status = "가진 스킬을 최대로 충전했습니다: 1 무적 질주 · 2 불도저 · 3 제트팩";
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
            GUILayout.Label("예: phone=3,food=3,getup=3,reach=3,landing=1,escape=1,unstoppable=1 (규칙을 어겨도 넣고 문제를 알려 줍니다)", note);
            GUILayout.Label("칸 키는 특성 창 칸 순서: 1줄 phone food getup feet jump reach power air · 스킬 unstoppable bulldozer jetpack", note);
        }

        private void DrawSettlementShortcut()
        {
            bool previous = GUI.enabled;
            var run = session != null ? session.Progress : null;
            GUI.enabled = previous && run != null && !run.IsEnded && !session.IsSettled && !session.IsOpening;
            bool clicked = GUILayout.Button("즉시 정산 열기 (시험)");
            GUI.enabled = previous;
            if (!clicked) return;
            if (!session.DevOpenSettlementNow())
            {
                status = "지금은 정산을 열 수 없습니다.";
                return;
            }
            status = session.IsEnding ? "마감 시각으로 이동해 하루 종료 연출을 시작했습니다." : "마감 시각으로 이동해 정산을 열었습니다.";
            SetOpen(false);
            GUIUtility.ExitGUI();
        }

        private void DrawPayoffShortcut()
        {
            bool previous = GUI.enabled;
            var run = session != null ? session.Progress : null;
            GUI.enabled = previous && run != null && !run.IsEnded && run.Debt > 0 && session.IsSettled && !session.IsEnding;
            bool clicked = GUILayout.Button("빚 갚고 엔딩 보기 (시험 · 정산 화면에서)");
            GUI.enabled = previous;
            if (!clicked) return;
            status = session.DevPayOff() ? "돈이 모자라도 빚을 갚고 엔딩을 시작했습니다. 저장파일은 그대로입니다." : "지금은 엔딩을 볼 수 없습니다.";
            SetOpen(false);
            GUIUtility.ExitGUI();
        }

        // Star row under the title on every tab, so testers get points without scrolling the results tab.
        private void DrawStarBar()
        {
            var run = session != null ? session.Progress : null;
            var settings = session != null ? session.GrowthSettings : null;
            if (run == null || settings == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"별 {run.Stars}개 · 남은 포인트 {GrowthTree.RemainingPoints(run, settings)}", note, GUILayout.Width(230f));
            if (GUILayout.Button("별 +1")) AddStars(run, 1);
            if (GUILayout.Button("별 +10")) AddStars(run, 10);
            if (GUILayout.Button($"별 전부 ({settings.MaximumPoints})"))
            {
                long all = (long)settings.MaximumPoints * settings.StarsPerPoint;
                run.SetStarsForDevelopment(System.Math.Max(run.Stars, all));
                status = $"별 {run.Stars}개 · 포인트 {GrowthTree.TotalPoints(run.Stars, settings)} (탈것은 다음 날부터)";
            }
            GUILayout.EndHorizontal();
        }

        private void AddStars(RunProgress run, int amount)
        {
            run.SetStarsForDevelopment(run.Stars + amount);
            status = $"별 {run.Stars}개 (탈것은 다음 날부터)";
        }
    }
}
