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

        // One line of what every rank does, the current one marked; ◆/★ nodes say what they will do.
        public static string Describe(GrowthNode node, GrowthSettings s, GrowthBases bases, int rank)
        {
            switch (node)
            {
                case GrowthNode.PhoneGrip: return "사고 때 폰 떨굼 " + Steps(bases.PhoneDrop, s.PhoneDropChance, rank, Percent);
                case GrowthNode.LidGrip: return "사고 때 음식 떨굼 " + Steps(bases.FoodDrop, s.FoodDropChance, rank, Percent);
                case GrowthNode.Breakfall: return "넘어진 뒤 일어나는 시간 " + Steps(0f, s.GetUpTimeCut, rank, v => v <= 0f ? "그대로" : "-" + Percent(v));
                case GrowthNode.SteelBag: return "비둘기·음식 도둑 탈취를 막을 확률 " + Steps(0f, s.TheftBlockChance, rank, Percent);
                case GrowthNode.CatLanding: return Mark("날려졌다 떨어질 때 튕기거나 구르지 않고 발로 착지해 바로 달림 (튕김 연쇄는 줄어듦)", rank > 0);
                case GrowthNode.ThickSkin: return "날린 행인·수취인이 화나서 쫓아올 확률 " + Steps(1f, s.AngerChanceScale, rank, Times);
                case GrowthNode.PunchPower: return "주먹 맞은 것이 날아가는 힘 " + Steps(1f, s.PunchPower, rank, Times);
                case GrowthNode.LongArm: return "주먹 닿는 거리 " + Steps(bases.PunchRadius, s.PunchRadius, rank, v => v.ToString("0.##", CultureInfo.InvariantCulture) + "m");
                case GrowthNode.FirstStrike: return "날아드는 비둘기를 주먹으로 막을 수 있는 틈 " + Steps(1f, s.PigeonBlockWindowScale, rank, Times);
                case GrowthNode.BoxerHunter:
                    return Mark("1: 고양이 복서에게 한 대 맞아도 버팀", rank == 1) + " / " + Mark($"2: {s.BoxerHitsToWin}타 만에 이김(기본 3타)", rank >= 2);
                case GrowthNode.ManholeAim: return "맨홀·소화전에 날려질 때 방향키 쪽으로 최대 " + Steps(0f, s.ManholeAimDegrees, rank, v => v.ToString("0", CultureInfo.InvariantCulture) + "°") + " 틀어 날아감";
                case GrowthNode.AirControl: return "날아가는 중 방향키 힘 " + Steps(1f, s.AirSteeringScale, rank, Times);
                case GrowthNode.LandingBoost:
                    return $"날려졌다 다시 달리기 시작하면 {s.LandingBoostSeconds.ToString("0.#", CultureInfo.InvariantCulture)}초 동안 속도 " + Steps(1f, s.LandingBoostScale, rank, Times);
                case GrowthNode.Unstoppable: return "Q로 5초 동안 함정·사건·차·행인에 닿아도 날아가지 않음 (다음 단계에서 만듦)";
                case GrowthNode.BreakFree: return "원숭이·개·공룡에게 잡혔을 때 F 5번 연타로 빠져나옴 (다음 단계에서 만듦)";
                case GrowthNode.ChainPunch: return "주먹으로 날린 행인이 부딪힌 차·함정도 날아가거나 작동함 (다음 단계에서 만듦)";
                case GrowthNode.Bulldozer: return "Q로 5초 동안 속도 ×1.3, 닿는 사람·차·사건 물체를 다 날림 (다음 단계에서 만듦)";
                case GrowthNode.MuscleStep: return "근육맨·러닝크루가 밀치는 순간 점프하면 2배 높이로 뛰어오름 (다음 단계에서 만듦)";
                case GrowthNode.AirDelivery: return "날아가는 중 배달 집 가까이 떨어지면 바로 배달 + 별 1개 (다음 단계에서 만듦)";
                case GrowthNode.Reversal: return "원숭이·개·공룡이 던질 때 방향키 쪽으로 던져짐 (다음 단계에서 만듦)";
                case GrowthNode.Jetpack: return "Q를 누르는 동안 위·앞으로 날아감, 연료 3칸 (다음 단계에서 만듦)";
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
    }
}
