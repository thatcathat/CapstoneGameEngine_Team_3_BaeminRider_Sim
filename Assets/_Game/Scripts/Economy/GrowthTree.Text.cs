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

        // The spec's 「하는 일」 line for the hover text, with every rank's number and the current one marked.
        public static string Describe(GrowthNode node, GrowthSettings s, GrowthBases bases, int rank, bool verticalRanks = false)
        {
            bool on = rank > 0;
            string Steps(float zero, IReadOnlyList<float> values, int current, Func<float, string> format)
                => RankSteps(zero, values, current, format, verticalRanks);
            switch (node)
            {
                case GrowthNode.PhoneGuard: return "사고 때 폰 떨굼 " + Steps(bases.PhoneDrop, s.PhoneDropChance, rank, Percent);
                case GrowthNode.FoodGuard: return "사고 때 음식 떨굼 " + Steps(bases.FoodDrop, s.FoodDropChance, rank, Percent);
                case GrowthNode.QuickGetUp: return "넘어진 뒤 일어나는 시간 " + Steps(0f, s.GetUpTimeCut, rank, v => v <= 0f ? "그대로" : "−" + Percent(v));
                case GrowthNode.FastFeet: return "달리는 속도 " + Steps(1f, s.RunSpeedScale, rank, Plus);
                case GrowthNode.JumpPower: return "점프 높이 " + Steps(1f, s.JumpHeightScale, rank, Plus);
                case GrowthNode.LongArm: return "주먹 닿는 거리 " + Steps(bases.PunchRadius, s.PunchRadius, rank, Meters);
                case GrowthNode.PowerPunch: return "주먹 맞은 것이 " + Steps(1f, s.PunchPower, rank, Times) + " 멀리 날아감";
                case GrowthNode.AirControl: return "날아가는 중 방향키 힘 " + Steps(1f, s.AirSteeringScale, rank, Times);

                case GrowthNode.PhoneStrap: return Mark("폰을 절대 안 떨굼(0%)", on);
                case GrowthNode.SealedBox: return Mark("음식을 절대 안 쏟음(0%)", on);
                case GrowthNode.SafeLanding:
                    return Mark($"1: 날아갔다 떨어질 때 구르지 않고 발로 착지({Seconds(s.SafeLandingStaggerSeconds[0])} 비틀)", rank == 1)
                        + " / " + Mark("2: 비틀 없이 바로 달림", rank >= 2);
                case GrowthNode.Redirect:
                    return "맨홀·소화전에 날릴 때, 동물이 던질 때 방향키 쪽으로 " + Steps(0f, s.RedirectDegrees, rank, Degrees) + " 꺾여 날아감";
                case GrowthNode.QuickEscape:
                {
                    // Each step reads "원숭이 0.2초 · 닭 0.5초": the team's mash (RiderMotor) plus this node's bonus.
                    var ranks = new float[s.MonkeyMashBonusSeconds.Count];
                    for (int i = 0; i < ranks.Length; i++) ranks[i] = i + 1;
                    return "원숭이에게 잡히거나 닭이 붙었을 때 연타 한 번에 줄어드는 시간(원숭이 A/D · 닭 Space) " + Steps(0f, ranks, rank, r =>
                    {
                        int at = (int)r;
                        float monkey = RiderMotor.MonkeyEscapeSecondsPerPress + (at > 0 ? s.MonkeyMashBonusSeconds[at - 1] : 0f);
                        float chicken = RiderMotor.ChickenEscapeSecondsPerPress + (at > 0 ? s.ChickenMashBonusSeconds[at - 1] : 0f);
                        return $"원숭이 {Seconds(monkey)} · 닭 {Seconds(chicken)}";
                    });
                }
                case GrowthNode.AnimalKnock:
                    return Mark("1: 달려드는 개·원숭이·닭, 날아드는 비둘기를 주먹으로 쳐냄", rank == 1) + " / "
                        + Mark("2: 쳐내는 틈 " + Times(s.AnimalKnockWindowScale[s.AnimalKnockWindowScale.Count - 1]), rank >= 2);
                case GrowthNode.TimeExtension: return "콜마다 제한 시간 " + Steps(0f, s.CallTimeBonusSeconds, rank, v => "+" + Seconds(v));
                case GrowthNode.DoubleJump: return Mark("공중에서 Space를 한 번 더 누르면 한 번 더 뜀", on);

                case GrowthNode.Unstoppable:
                    return Mark($"{SkillKey(node)}번 키. {Seconds(s.UnstoppableSeconds)} 동안 무엇에 닿아도 날아가거나 넘어지지 않고 속도 그대로. 음식 받을 때 1번 충전", on);
                case GrowthNode.UnstoppableLonger: return "무적 질주 " + Steps(s.UnstoppableSeconds, s.UnstoppableLongerSeconds, rank, Seconds);
                case GrowthNode.UnstoppableDouble: return Mark($"무적 질주 충전이 {s.DoubleCharges}번까지 쌓임", on);
                case GrowthNode.CarKnock:
                    return Mark("1: 주먹이 닿은 달리는 차를 날려 보냄", rank == 1) + " / "
                        + Mark("2: 차에 닿는 주먹 범위 " + Times(s.CarKnockRadiusScale[s.CarKnockRadiusScale.Count - 1]), rank >= 2);
                case GrowthNode.Toughness:
                    return "사고 뒤 " + Steps(0f, s.ToughnessSeconds, rank, v => v <= 0f ? "없음" : Seconds(v)) + " 동안 다시 날아가지 않음(몸이 깜빡임). 맨홀·소화전은 그대로 밟혀 날아오름";
                case GrowthNode.LandingBoost:
                    return $"날아갔다 다시 달리면 {Seconds(s.LandingBoostSeconds)} 동안 속도 " + Steps(1f, s.LandingBoostScale, rank, Times);
                case GrowthNode.ThiefCatch:
                    return Mark("1: 비둘기·도둑이 음식을 뺏어 가면 위치가 보이고 주먹 한 방에 되찾음", rank == 1) + " / " + Mark("2: 아예 못 뺏음", rank >= 2);

                case GrowthNode.Bulldozer:
                    return Mark($"{SkillKey(node)}번 키. 켜는 순간 쿵 하고 둘레 {Meters(s.BulldozerStompRadius)}를 다 날림. {Seconds(s.BulldozerSeconds)} 동안 "
                        + $"캐릭터가 {Size(s.BulldozerBodyScale)}로 커지고 속도 {Times(s.BulldozerSpeedScale)}, 진흙·미끄럼 무시. 닿는 사람·차·사건 물체를 다 날림. "
                        + "날린 사람은 화내지 않음. 음식 받을 때 1번 충전", on);
                case GrowthNode.BulldozerLonger: return "불도저 " + Steps(s.BulldozerSeconds, s.BulldozerLongerSeconds, rank, Seconds);
                case GrowthNode.Giant: return "불도저 크기 " + Steps(s.BulldozerBodyScale, s.GiantBodyScale, rank, Size) + "(밀어내는 범위도 같이)";
                case GrowthNode.Rampage:
                    return Mark($"불도저로 하나 날릴 때마다 {Seconds(s.RampageSecondsPerKnock)} 늘어남(최대 +{Seconds(s.RampageMaxSeconds)})", on);
                case GrowthNode.Domino: return Mark("불도저가 날린 것이 날아가다 닿는 것도 날림", on);
                case GrowthNode.HumanBowling:
                    return Mark("1: 주먹으로 날린 사람이 차·맨홀·소화전에 부딪히면 그것도 날아가거나 터짐", rank == 1) + " / " + Mark("2: 한 번 더 이어짐", rank >= 2);
                case GrowthNode.Glide:
                    return "공중에서 Space를 꾹 누르면 천천히 떨어짐 " + Steps(0f, s.GlideSeconds, rank, v => v <= 0f ? "없음" : Seconds(v));
                case GrowthNode.AirDelivery:
                    return "날아가는 중 배달 집 " + Steps(0f, s.AirDeliveryRadius, rank, v => v <= 0f ? "없음" : Meters(v))
                        + $" 안에 떨어지면 바로 배달 + 별 {s.AirDeliveryBonusStars}개";
                case GrowthNode.AngerBoost:
                    return $"사고 날 때마다 {Seconds(s.AngerBoostSeconds)} 동안 속도 " + Steps(1f, s.AngerBoostScale, rank, Plus);
                case GrowthNode.KnockPay:
                    return "배달 중 억까(차·동물·사건 물체, 행인·손님은 빼고)를 쳐낼 때마다 " + Steps(0f, AsFloats(s.KnockPayPerHit), rank, Won)
                        + ". 콜마다 최대 " + Won(s.KnockPayMaxPerCall).TrimStart('+');

                case GrowthNode.Jetpack:
                    return Mark($"{SkillKey(node)}번 키. 누르는 동안 위·앞으로 날아감. 음식 받을 때 1번 충전, 1번에 {Seconds(s.JetSeconds)}", on);
                case GrowthNode.JetFuel: return "1번에 " + Steps(s.JetSeconds, s.JetFuelSeconds, rank, Seconds);
                case GrowthNode.JetDouble: return Mark($"제트팩 충전이 {s.DoubleCharges}번까지 쌓임", on);
                case GrowthNode.HumanCannon: return "맨홀·소화전·차에 날려질 때 " + Steps(1f, s.LaunchScale, rank, Times) + " 세게 날아감";
                case GrowthNode.AirPay:
                    return "배달 중 공중에 1초 있을 때마다 " + Steps(0f, AsFloats(s.AirPayPerSecond), rank, Won) + ". 콜마다 최대 " + Won(s.AirPayMaxPerCall).TrimStart('+');
                case GrowthNode.RiskPay:
                    return "배달 중 사고를 당하고도 제시간에 배달하면 사고 1번마다 " + Steps(0f, AsFloats(s.RiskPayPerAccident), rank, Won)
                        + $". 콜마다 최대 {s.RiskPayMaxAccidents}번";
                case GrowthNode.SpinPunch: return Mark($"F를 꾹 눌렀다 떼면 둘레 {Meters(s.SpinPunchRadius)}를 한꺼번에 날림", on);
                default: throw new ArgumentOutOfRangeException(nameof(node));
            }
        }

        private static string RankSteps(float rankZero, IReadOnlyList<float> byRank, int rank, Func<float, string> format, bool vertical)
        {
            var text = new StringBuilder();
            if (vertical) text.Append("\n기본<pos=42%>");
            text.Append(Mark(format(rankZero), rank == 0));
            for (int i = 0; i < byRank.Count; i++)
                text.Append(vertical ? $"\n{i + 1}단계<pos=42%>" : " → ").Append(Mark(format(byRank[i]), rank == i + 1));
            if (vertical) text.Append('\n');
            return text.ToString();
        }

        private static float[] AsFloats(IReadOnlyList<int> values)
        {
            var floats = new float[values.Count];
            for (int i = 0; i < floats.Length; i++) floats[i] = values[i];
            return floats;
        }

        private static string Mark(string text, bool current) => current ? Current + text + CurrentEnd : text;
        private static string Percent(float value) => Math.Round(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        // A multiplier as a change: ×1.03 reads +3%, ×1 reads 그대로.
        private static string Plus(float scale) => scale <= 1f ? "그대로" : "+" + Percent(scale - 1f);
        private static string Times(float value) => "×" + value.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Size(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "배";
        private static string Seconds(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "초";
        private static string Meters(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "m";
        private static string Degrees(float value) => value.ToString("0", CultureInfo.InvariantCulture) + "°";
        private static string Won(float value) => value <= 0f ? "0원" : "+" + value.ToString("N0", CultureInfo.InvariantCulture) + "원";
    }
}
