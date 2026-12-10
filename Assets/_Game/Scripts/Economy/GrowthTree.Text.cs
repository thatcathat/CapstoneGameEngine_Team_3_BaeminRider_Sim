using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DeliveryRider
{
    // Rank 0 values that live on the systems themselves, for the per-rank lines of the tree window.
    public readonly struct GrowthBases
    {
        public readonly float PhoneDrop, FoodDrop, PunchRadius;
        public GrowthBases(float phoneDrop, float foodDrop, float punchRadius) { PhoneDrop = phoneDrop; FoodDrop = foodDrop; PunchRadius = punchRadius; }
    }

    public static partial class GrowthTree
    {
        private const string Current = "<b><color=#1E7F6B>", CurrentEnd = "</color></b>";

        // One line of what every rank does, the current one marked.
        public static string Describe(GrowthNode node, GrowthSettings s, GrowthBases bases, int rank)
        {
            switch (node)
            {
                case GrowthNode.PhoneGrip: return "사고 때 폰 떨굼 " + Steps(bases.PhoneDrop, s.PhoneDropChance, rank, Percent);
                case GrowthNode.LidGrip: return "사고 때 음식 떨굼 " + Steps(bases.FoodDrop, s.FoodDropChance, rank, Percent);
                case GrowthNode.Breakfall: return "넘어진 뒤 일어나는 시간 " + Steps(0f, s.GetUpTimeCut, rank, v => v <= 0f ? "그대로" : "-" + Percent(v));
                case GrowthNode.SteelBag: return "비둘기·음식 도둑 탈취를 막을 확률 " + Steps(0f, s.TheftBlockChance, rank, Percent);
                case GrowthNode.CatLanding:
                    return Mark($"날려졌다 떨어질 때 튕기거나 구르지 않고 발로 착지, {Seconds(s.CatLandingStaggerSeconds)} 비틀(속도 {Times(s.CatLandingStaggerScale)}) 뒤 달림 (튕김 연쇄는 줄어듦)", rank > 0);
                case GrowthNode.ThickSkin: return "날린 행인·수취인이 화나서 쫓아올 확률 " + Steps(1f, s.AngerChanceScale, rank, Times);
                case GrowthNode.PunchPower: return "주먹 맞은 것이 날아가는 힘 " + Steps(1f, s.PunchPower, rank, Times);
                case GrowthNode.LongArm: return "주먹 닿는 거리 " + Steps(bases.PunchRadius, s.PunchRadius, rank, v => v.ToString("0.##", CultureInfo.InvariantCulture) + "m");
                case GrowthNode.FirstStrike:
                    return "날아드는 비둘기를 주먹으로 막을 수 있는 틈 " + Steps(1f, s.PigeonBlockWindowScale, rank, Times) + ", "
                        + Mark($"달려드는 개·원숭이·닭을 주먹으로 쳐냄(원숭이·닭은 {Seconds(s.FistKnockSeconds)} 동안 다시 못 덤빔)", rank > 0);
                case GrowthNode.CarCounter:
                    return Mark("1: 주먹이 닿은 차를 날려 보냄(받아치는 동안 안 치임)", rank == 1) + " / "
                        + Mark("2: 차에 닿는 주먹 범위 " + Times(s.CarCounterRadiusScale[s.CarCounterRadiusScale.Count - 1]), rank >= 2);
                case GrowthNode.ManholeAim: return "맨홀·소화전에 날려질 때 방향키 쪽으로 최대 " + Steps(0f, s.ManholeAimDegrees, rank, v => v.ToString("0", CultureInfo.InvariantCulture) + "°") + " 틀어 날아감";
                case GrowthNode.AirControl: return "날아가는 중 방향키 힘 " + Steps(1f, s.AirSteeringScale, rank, Times);
                case GrowthNode.LandingBoost:
                    return $"날려졌다 다시 달리기 시작하면 {s.LandingBoostSeconds.ToString("0.#", CultureInfo.InvariantCulture)}초 동안 속도 " + Steps(1f, s.LandingBoostScale, rank, Times);
                case GrowthNode.Unstoppable:
                    return Mark($"Q로 {Seconds(s.StarSeconds)} 동안 함정·사건·차·행인에 닿아도 날아가거나 넘어지지 않음, 속도 그대로", rank > 0)
                        + " · 음식을 받을 때 1번 충전(쌓이지 않음)";
                case GrowthNode.BreakFree:
                    return Mark($"원숭이·개·공룡·UFO에게 잡혔을 때 A/D {s.BreakFreePresses}번 연타로 빠져나옴, 닭 떼어내는 Space 연타 {Times(s.BreakFreeChickenScale)}", rank > 0);
                case GrowthNode.ChainPunch:
                    return Mark("1: 주먹으로 날린 행인이 부딪힌 차는 날아가고 맨홀·소화전은 터짐", rank == 1) + " / " + Mark("2: 그렇게 이어진 것이 한 번 더 이어짐", rank >= 2);
                case GrowthNode.Bulldozer:
                    return Mark($"Q로 {Seconds(s.StarSeconds)} 동안 최고 속도 {Times(s.BulldozerSpeedScale)}, 닿는 사람·차·사건 물체를 날리고 넘어지지 않음", rank > 0)
                        + " · 음식을 받을 때 1번 충전(쌓이지 않음)";
                case GrowthNode.MuscleStep:
                    return Mark($"근육맨·러닝크루가 밀치는 순간(직전 {Seconds(s.StepWindowBefore)}·직후 {Seconds(s.StepWindowAfter)}) 점프하면 밟고 일반 점프의 {s.StepHeightScale.ToString("0.#", CultureInfo.InvariantCulture)}배 높이로 뛰어오름", rank > 0);
                case GrowthNode.AirDelivery:
                    return "날아가는 중 배달 집 반경 " + Steps(0f, s.AirDeliveryRadius, rank, v => v <= 0f ? "없음" : v.ToString("0.#", CultureInfo.InvariantCulture) + "m")
                        + $" 안에 떨어지면 바로 배달 + 별 {s.AirDeliveryBonusStars}개";
                case GrowthNode.Reversal:
                    return "원숭이·개·공룡이 던질 때 방향키 쪽으로 최대 " + Steps(0f, s.ReversalDegrees, rank, v => v.ToString("0", CultureInfo.InvariantCulture) + "°") + " 틀어 던져짐";
                case GrowthNode.Jetpack:
                    return Mark($"Q를 누르는 동안 위·앞으로 날아감 · 연료 {s.JetFuelCells}칸(칸당 {Seconds(s.JetCellSeconds)}), 날려질 때마다 1칸, 하루 시작 때 {s.JetStartCells}칸", rank > 0);
                default: throw new ArgumentOutOfRangeException(nameof(node));
            }
        }

        private static string Steps(float rankZero, IReadOnlyList<float> byRank, int rank, Func<float, string> format)
        {
            var text = new StringBuilder(Mark(format(rankZero), rank == 0));
            for (int i = 0; i < byRank.Count; i++) text.Append(" → ").Append(Mark(format(byRank[i]), rank == i + 1));
            return text.ToString();
        }

        private static string Mark(string text, bool current) => current ? Current + text + CurrentEnd : text;
        private static string Percent(float value) => Math.Round(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        private static string Times(float value) => "×" + value.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Seconds(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "초";
    }
}
