using System.Globalization;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Edit mode for the skills and moves: the three skill builds the Play checks use (each follows every tree rule),
    // the skill and move values from the spec, the throw aim of 방향 꺾기, and the tree window's hover text.
    public static partial class GrowthCheck
    {
        // 무적 질주 hangs from 안전 착지 and 빠른 탈출, which open with 14 points above row 3.
        private const string UnstoppableBuild = "phone=3,food=3,getup=3,reach=3,landing=1,escape=1,unstoppable=1";
        // 불도저 needs 26 points above row 4; no 빠른 발, so the top speed is the vehicle's.
        private const string BulldozerBuild = "phone=3,food=3,getup=3,reach=3,power=3,air=3,landing=1,escape=1,unstoppable=1,unstoppable-long=2,"
            + "unstoppable-2=1,tough=2,bulldozer=1";
        // 제트팩 needs 40 points above row 5; 공중 배달 2 is in it for the tree window capture.
        private const string JetBuild = "phone=3,food=3,getup=3,jump=3,reach=3,power=3,air=3,landing=1,redirect=3,escape=1,animal=2,double=1,"
            + "unstoppable=1,unstoppable-long=2,unstoppable-2=1,tough=2,boost=3,bulldozer=1,airdrop=2,jetpack=1";

        private static void PhaseTwoLogic(GrowthSettings s)
        {
            Log("스킬·동작 논리 확인");
            var run = new RunProgress(6, 0);
            run.SetStarsForDevelopment(55);
            foreach (var (preset, skill) in new[] { (UnstoppableBuild, GrowthNode.Unstoppable), (BulldozerBuild, GrowthNode.Bulldozer), (JetBuild, GrowthNode.Jetpack) })
            {
                bool ok = GrowthTree.DevApply(run, s, preset, out string report);
                Check(ok && GrowthTree.Summary(run) == preset && run.GrowthRank(skill) == 1,
                    $"스킬 빌드 → {GrowthTree.Info(skill).Name}, 포인트 {GrowthTree.SpentPoints(run)} (규칙 위반 없음){(ok ? "" : ": " + report)}");
            }

            Check(Near(s.UnstoppableSeconds, 3f) && Near(s.BulldozerSeconds, 4f) && Near(s.BulldozerSpeedScale, 1.5f) && Near(s.BulldozerStompRadius, 5f)
                && Near(s.BulldozerBodyScale, 2.5f) && Near(s.RampageSecondsPerKnock, 0.3f) && Near(s.RampageMaxSeconds, 3f) && Near(s.JetSeconds, 2f)
                && s.DoubleCharges == 2 && s.KnockPayMaxPerCall == 1000 && s.AirPayMaxPerCall == 600 && s.RiskPayMaxAccidents == 3
                && Near(s.AngerBoostSeconds, 5f) && Near(s.SpinPunchRadius, 3f) && s.AirDeliveryBonusStars == 1,
                $"원본 값: 무적 {s.UnstoppableSeconds}초, 불도저 {s.BulldozerSeconds}초·×{s.BulldozerSpeedScale}·쿵 {s.BulldozerStompRadius}m·{s.BulldozerBodyScale}배, "
                + $"폭주 {s.RampageSecondsPerKnock}초/최대 {s.RampageMaxSeconds}초, 제트팩 1번 {s.JetSeconds}초, 2회 {s.DoubleCharges}번, "
                + $"수당 최대 {s.KnockPayMaxPerCall}·{s.AirPayMaxPerCall}원·사고 {s.RiskPayMaxAccidents}번, 분노 {s.AngerBoostSeconds}초, 회전 {s.SpinPunchRadius}m");
            Check(s.JetFuelCells == 3 && Near(s.JetCellSeconds, 1.5f) && s.JetStartCells == 1 && Near(s.CarKnockSpeed, 12f) && Near(s.CarKnockLift, 7f)
                && Near(s.CarKnockGuardSeconds, 0.5f) && Near(s.FistKnockSeconds, 3f),
                $"지금 Q 제트팩 연료 {s.JetFuelCells}칸×{s.JetCellSeconds}초·시작 {s.JetStartCells}칸, 쳐낸 차 앞 {s.CarKnockSpeed}·위 {s.CarKnockLift} m/s(× 강펀치), "
                + $"쳐낸 뒤 차 사고 무시 {s.CarKnockGuardSeconds}초, 쳐낸 원숭이·닭 {s.FistKnockSeconds}초");

            var forward = new Vector3(0f, 0f, 12f);
            var backRight = Quaternion.AngleAxis(135f, Vector3.up) * Vector3.forward;
            var slightly = Quaternion.AngleAxis(-15f, Vector3.up) * Vector3.forward;
            Check(Near(Vector3.Angle(forward, GroundContactHazard.Aim(forward, backRight, 20f)), 20f, 0.01f)
                && Near(Vector3.Angle(forward, GroundContactHazard.Aim(forward, backRight, 60f)), 60f, 0.01f)
                && Near(Vector3.Angle(slightly, GroundContactHazard.Aim(forward, slightly, 20f)), 0f, 0.01f),
                "방향 꺾기(동물 던지기): 방향키가 135° 뒤쪽이면 20°/60°까지만 틂, 15°면 그대로 방향키 쪽");

            var bases = new GrowthBases(0.1f, 0.1f, 0.9f);
            string Text(GrowthNode node, int rank) => System.Text.RegularExpressions.Regex.Replace(GrowthTree.Describe(node, s, bases, rank), "<[^>]+>", "");
            Check(Text(GrowthNode.PhoneGuard, 0).Contains("10% → 7% → 4% → 2%") && Text(GrowthNode.FastFeet, 1).Contains("그대로 → +3% → +6% → +9%")
                && Text(GrowthNode.JumpPower, 1).Contains("+30%") && Text(GrowthNode.LongArm, 0).Contains("0.9m → 1.1m → 1.3m → 1.5m")
                && Text(GrowthNode.Redirect, 2).Contains("20° → 40° → 60°") && Text(GrowthNode.QuickEscape, 1).Contains("5번 → 4번 → 3번")
                && Text(GrowthNode.SafeLanding, 1).Contains("1초 비틀") && Text(GrowthNode.TimeExtension, 0).Contains("+5초 → +10초 → +15초"),
                "칸 설명(마우스 올림) 1·2줄: " + Text(GrowthNode.PhoneGuard, 0) + " / " + Text(GrowthNode.QuickEscape, 1));
            Check(Text(GrowthNode.Unstoppable, 0).Contains("1번 키") && Text(GrowthNode.Unstoppable, 0).Contains("3초")
                && Text(GrowthNode.Bulldozer, 0).Contains("2번 키") && Text(GrowthNode.Bulldozer, 0).Contains("5m") && Text(GrowthNode.Bulldozer, 0).Contains("4초")
                && Text(GrowthNode.Bulldozer, 0).Contains("2.5배") && Text(GrowthNode.Bulldozer, 0).Contains("×1.5")
                && Text(GrowthNode.Jetpack, 0).Contains("3번 키") && Text(GrowthNode.JetFuel, 0).Contains("2초 → 3초 → 4초 → 5초")
                && Text(GrowthNode.Giant, 0).Contains("2.5배 → 3배 → 3.5배") && Text(GrowthNode.Rampage, 0).Contains("0.3초"),
                "스킬 설명: " + Text(GrowthNode.Bulldozer, 1));
            Check(Text(GrowthNode.KnockPay, 0).Contains("+30원 → +60원 → +100원") && Text(GrowthNode.KnockPay, 0).Contains("1,000원")
                && Text(GrowthNode.AirPay, 0).Contains("+30원") && Text(GrowthNode.RiskPay, 0).Contains("최대 3번")
                && Text(GrowthNode.AirDelivery, 1).Contains("8m → 15m") && Text(GrowthNode.HumanCannon, 0).Contains("×1.2 → ×1.4")
                && Text(GrowthNode.CarKnock, 1).Contains("차를 날려 보냄") && Text(GrowthNode.CarKnock, 2).Contains("×1.6")
                && Text(GrowthNode.AnimalKnock, 1).Contains("개·원숭이·닭") && Text(GrowthNode.AnimalKnock, 2).Contains("×2")
                && !Text(GrowthNode.HumanBowling, 1).Contains("다음 단계"),
                "수당·4·5줄 설명: " + Text(GrowthNode.KnockPay, 1) + " / " + Text(GrowthNode.AirDelivery, 1));
            string seconds = s.UnstoppableSeconds.ToString("0.##", CultureInfo.InvariantCulture);
            Check(Text(GrowthNode.UnstoppableLonger, 1).StartsWith($"무적 질주 {seconds}초 → 4초 → 5초"), "무적 연장 설명: " + Text(GrowthNode.UnstoppableLonger, 1));
        }
    }
}
