using System.Globalization;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Growth tree phase 2, edit mode: the ◆/★ preset keys, the per-rank values of the ◆ nodes, the ★ settings from the
    // plan, the throw aim of 역이용, the tree window's text for every new node. The Play part is GrowthCheck.Phase2Play.cs.
    public static partial class GrowthCheck
    {
        private const string FallStar = "fall:phone=3,lid=2,roll=2,bag=2,cat=1,star=1";
        private const string FightAll = "fight:power=3,reach=2,first=2,counter=2,breakfree=1,chain=2,star=1";
        private const string UseAll = "use:manhole=2,air=3,step=1,boost=2,airdrop=2,reverse=2,star=1";

        private static void PhaseTwoLogic(GrowthSettings s)
        {
            Log("2단계 논리 확인");
            var run = new RunProgress(5, 0);
            run.SetStarsForDevelopment(39);
            foreach (var (preset, star) in new[] { (FallStar, GrowthNode.Unstoppable), (FightAll, GrowthNode.Bulldozer), (UseAll, GrowthNode.Jetpack) })
            {
                bool ok = GrowthTree.DevApply(run, s, preset, out string report);
                Check(ok && GrowthTree.Summary(run) == preset && GrowthTree.ChosenStar(run) == star,
                    $"◆·★ 프리셋 \"{preset}\" → ★ {GrowthTree.Info(star).Name}, 포인트 {GrowthTree.SpentPoints(run)} (규칙 위반 없음)");
            }
            run.SetStarsForDevelopment(78);
            bool alias = GrowthTree.DevApply(run, s, "fight:power=3,reach=2,first=2,boxer=2,escape=1;use:manhole=2,air=3,boost=1,redirect=2", out string aliasReport);
            Check(alias && run.GrowthRank(GrowthNode.BreakFree) == 1 && run.GrowthRank(GrowthNode.Reversal) == 2 && run.GrowthRank(GrowthNode.CarCounter) == 2
                && GrowthTree.Summary(run).Contains("breakfree=1") && GrowthTree.Summary(run).Contains("reverse=2") && GrowthTree.Summary(run).Contains("counter=2"),
                "의뢰서 예시 이름 escape·redirect, 옛 이름 boxer도 받음 → 기록은 breakfree·reverse·counter: " + GrowthTree.Summary(run));

            var spend = new RunProgress(5, 0);
            spend.SetStarsForDevelopment(39);
            spend.CloseDay(0, 0, 0);
            Force(spend, (GrowthNode.PunchPower, 3), (GrowthNode.LongArm, 2), (GrowthNode.FirstStrike, 1));
            Check(GrowthTree.TrySpend(spend, s, GrowthNode.BreakFree) && GrowthTree.TrySpend(spend, s, GrowthNode.ChainPunch)
                && GrowthTree.TrySpend(spend, s, GrowthNode.ChainPunch) && !GrowthTree.TrySpend(spend, s, GrowthNode.ChainPunch),
                "싸우기 6포인트 → 3줄 열림: 뿌리치기 1/1, 연쇄 펀치 2/2까지 찍힘 (특성 창 클릭과 같은 길)");

            var effects = new RunProgress(1, 0);
            var fx = new GrowthEffects(s);
            fx.Bind(effects);
            Check(!fx.BreakFree && fx.ChainLinks == 0 && !fx.MuscleStep && Near(fx.AirDeliveryRadius, 0f) && Near(fx.ReversalDegrees, 0f) && fx.Star == null,
                "◆·★ 0단계는 아무 일도 안 함");
            Ladder(effects, fx, GrowthNode.BreakFree, () => fx.BreakFree ? 1f : 0f, 0f, 1f);
            Ladder(effects, fx, GrowthNode.ChainPunch, () => fx.ChainLinks, 0f, 1f, 2f);
            Ladder(effects, fx, GrowthNode.MuscleStep, () => fx.MuscleStep ? 1f : 0f, 0f, 1f);
            Ladder(effects, fx, GrowthNode.AirDelivery, () => fx.AirDeliveryRadius, 0f, 8f, 15f);
            Ladder(effects, fx, GrowthNode.Reversal, () => fx.ReversalDegrees, 0f, 45f, 90f);
            effects.SetGrowthRank(GrowthNode.Jetpack, 1);
            bool jet = fx.Star == GrowthNode.Jetpack;
            effects.SetGrowthRank(GrowthNode.Jetpack, 0);
            Check(jet && fx.Star == null, "고른 ★가 효과에 그대로 보임 (제트팩 → 없음)");
            Check(Near(s.StarSeconds, 3f) && Near(s.BulldozerSpeedScale, 1.3f) && s.JetFuelCells == 3 && Near(s.JetCellSeconds, 1.5f)
                && s.JetStartCells == 1 && s.BreakFreePresses == 5 && Near(s.StepHeightScale, 2f) && s.AirDeliveryBonusStars == 1,
                $"기획 값: ★ {s.StarSeconds}초, 불도저 ×{s.BulldozerSpeedScale}, 연료 {s.JetFuelCells}칸×{s.JetCellSeconds}초·시작 {s.JetStartCells}칸, A/D {s.BreakFreePresses}번·닭 ×{s.BreakFreeChickenScale}, 발판 {s.StepHeightScale}배, 공중 배달 별 +{s.AirDeliveryBonusStars}");

            var forward = new Vector3(0f, 0f, 12f);
            var backRight = Quaternion.AngleAxis(135f, Vector3.up) * Vector3.forward;
            var slightly = Quaternion.AngleAxis(-30f, Vector3.up) * Vector3.forward;
            Check(Near(Vector3.Angle(forward, GroundContactHazard.Aim(forward, backRight, 45f)), 45f, 0.01f)
                && Near(Vector3.Angle(forward, GroundContactHazard.Aim(forward, backRight, 90f)), 90f, 0.01f)
                && Near(Vector3.Angle(slightly, GroundContactHazard.Aim(forward, slightly, 45f)), 0f, 0.01f),
                "역이용: 방향키가 135° 뒤쪽이면 45°/90°까지만 틂, 30°면 그대로 방향키 쪽");

            var bases = new GrowthBases(0.18f, 0.18f, 0.9f);
            string Text(GrowthNode node, int rank) => System.Text.RegularExpressions.Regex.Replace(GrowthTree.Describe(node, s, bases, rank), "<[^>]+>", "");
            string seconds = s.StarSeconds.ToString("0.##", CultureInfo.InvariantCulture);
            Check(Text(GrowthNode.Unstoppable, 0).Contains($"{seconds}초") && Text(GrowthNode.Bulldozer, 0).Contains("×1.3")
                && Text(GrowthNode.Jetpack, 0).Contains("3칸") && Text(GrowthNode.BreakFree, 0).Contains("A/D 5번") && Text(GrowthNode.BreakFree, 0).Contains("×2")
                && Text(GrowthNode.MuscleStep, 0).Contains("2배") && Text(GrowthNode.AirDelivery, 1).Contains("8m → 15m")
                && Text(GrowthNode.Reversal, 2).Contains("45° → 90°") && !Text(GrowthNode.ChainPunch, 1).Contains("다음 단계"),
                "특성 창 설명(마우스 올림): " + Text(GrowthNode.AirDelivery, 1) + " / " + Text(GrowthNode.Jetpack, 1));
            Check(GrowthTree.Info(GrowthNode.CarCounter).Name == "차 받아치기" && GrowthTree.Info(GrowthNode.CarCounter).Key == "counter"
                && GrowthTree.Info(GrowthNode.CarCounter).MaxRank == 2 && GrowthTree.Info(GrowthNode.CarCounter).Row == 1
                && GrowthTree.Info(GrowthNode.CarCounter).Branch == GrowthBranch.Fight
                && Text(GrowthNode.CarCounter, 1).Contains("차를 날려 보냄") && Text(GrowthNode.CarCounter, 2).Contains("×1.6")
                && Text(GrowthNode.FirstStrike, 1).Contains("×1.5 → ×2") && Text(GrowthNode.FirstStrike, 1).Contains("개·원숭이·닭을 주먹으로 쳐냄"),
                "차 받아치기(옛 복서 사냥꾼 자리, 싸우기 2줄 최대 2) 설명: " + Text(GrowthNode.CarCounter, 1) + " / 먼저 치기: " + Text(GrowthNode.FirstStrike, 1));
            Check(Near(s.CarCounterSpeed, 12f) && Near(s.CarCounterLift, 7f) && Near(s.CarCounterGuardSeconds, 0.5f) && Near(s.FistKnockSeconds, 3f),
                $"시험값: 받아친 차 앞 {s.CarCounterSpeed} m/s·위 {s.CarCounterLift} m/s(× 주먹 세기), 받아친 뒤 차 사고 무시 {s.CarCounterGuardSeconds}초, 쳐낸 원숭이·닭 {s.FistKnockSeconds}초");
        }
    }
}
