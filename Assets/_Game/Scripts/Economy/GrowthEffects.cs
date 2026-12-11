using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // What the spent points change, read by the systems they touch whenever they need it: one value per node, named
    // after the node. Points move only on the settlement's tree window, so a change shows from the next day. Rank 0
    // always returns the system's own value (or nothing). The skill, pay and new-move values are read by those systems.
    public sealed class GrowthEffects
    {
        private readonly GrowthSettings settings;
        private RunProgress run;

        public GrowthEffects(GrowthSettings settings) => this.settings = settings;
        public void Bind(RunProgress progress) => run = progress;
        public int Rank(GrowthNode node) => run != null ? run.GrowthRank(node) : 0;
        public GrowthSettings Settings => settings;

        // 1줄
        // 폰 지킴 lowers the phone drop; 폰 끈 stops it.
        public float PhoneDropChance(float ownChance) => Rank(GrowthNode.PhoneStrap) > 0 ? 0f : Pick(settings.PhoneDropChance, GrowthNode.PhoneGuard, ownChance);
        public float FoodDropChance(float ownChance) => Rank(GrowthNode.SealedBox) > 0 ? 0f : Pick(settings.FoodDropChance, GrowthNode.FoodGuard, ownChance);
        public float GetUpTimeScale => 1f - Pick(settings.GetUpTimeCut, GrowthNode.QuickGetUp, 0f);
        public float RunSpeedScale => Pick(settings.RunSpeedScale, GrowthNode.FastFeet, 1f);
        // Jump height multiplier (the take-off speed grows by its square root).
        public float JumpScale => Pick(settings.JumpHeightScale, GrowthNode.JumpPower, 1f);
        public float PunchRadius(float ownRadius) => Pick(settings.PunchRadius, GrowthNode.LongArm, ownRadius);
        public float PunchPower => Pick(settings.PunchPower, GrowthNode.PowerPunch, 1f);
        public float AirSteeringScale => Pick(settings.AirSteeringScale, GrowthNode.AirControl, 1f);

        // 2줄
        public int SafeLandingRank => Rank(GrowthNode.SafeLanding);
        public float SafeLandingStaggerSeconds => Pick(settings.SafeLandingStaggerSeconds, GrowthNode.SafeLanding, 0f);
        // Manhole, hydrant and animal throws turn toward the held keys by up to this angle.
        public float RedirectDegrees => Pick(settings.RedirectDegrees, GrowthNode.Redirect, 0f);
        // Extra seconds each mash press takes off a monkey's carry (A/D) and off clinging chickens (Space); 0 without the node.
        public float MonkeyMashBonusSeconds => Pick(settings.MonkeyMashBonusSeconds, GrowthNode.QuickEscape, 0f);
        public float ChickenMashBonusSeconds => Pick(settings.ChickenMashBonusSeconds, GrowthNode.QuickEscape, 0f);
        // Rank 1 knocks back a charging dog, a leaping monkey, chasing chickens and swooping pigeons with the fist.
        public int AnimalKnockRank => Rank(GrowthNode.AnimalKnock);
        public float AnimalKnockWindowScale => Pick(settings.AnimalKnockWindowScale, GrowthNode.AnimalKnock, 1f);
        public float CallTimeBonusSeconds => Pick(settings.CallTimeBonusSeconds, GrowthNode.TimeExtension, 0f);
        public bool DoubleJump => Rank(GrowthNode.DoubleJump) > 0;

        // 3줄
        public int SkillRank(GrowthNode node) => GrowthTree.Info(node).Theme == GrowthTheme.Skill ? Rank(node) : 0;
        public int CarKnockRank => Rank(GrowthNode.CarKnock);
        // 차 쳐내기 2 widens the fist against cars only.
        public float CarKnockRadiusScale => Pick(settings.CarKnockRadiusScale, GrowthNode.CarKnock, 1f);
        public float ToughnessSeconds => Pick(settings.ToughnessSeconds, GrowthNode.Toughness, 0f);
        public float LandingBoostScale => Pick(settings.LandingBoostScale, GrowthNode.LandingBoost, 1f);
        public float LandingBoostSeconds => settings.LandingBoostSeconds;
        public int ThiefCatchRank => Rank(GrowthNode.ThiefCatch);

        // 4줄
        // Links a punched walker may pass on: 1 sets off what it hits, 2 lets that pass it on once more.
        public int HumanBowlingRank => Rank(GrowthNode.HumanBowling);
        public float GlideSeconds => Pick(settings.GlideSeconds, GrowthNode.Glide, 0f);
        public float AirDeliveryRadius => Pick(settings.AirDeliveryRadius, GrowthNode.AirDelivery, 0f);
        public int AirDeliveryBonusStars => settings.AirDeliveryBonusStars;
        public float AngerBoostScale => Pick(settings.AngerBoostScale, GrowthNode.AngerBoost, 1f);
        public int KnockPayPerHit => PickInt(settings.KnockPayPerHit, GrowthNode.KnockPay, 0);
        public float BulldozerBodyScale => Pick(settings.GiantBodyScale, GrowthNode.Giant, settings.BulldozerBodyScale);
        public bool Rampage => Rank(GrowthNode.Rampage) > 0;
        public bool Domino => Rank(GrowthNode.Domino) > 0;

        // 5줄
        public float JetSecondsPerCharge => Pick(settings.JetFuelSeconds, GrowthNode.JetFuel, settings.JetSeconds);
        public float LaunchScale => Pick(settings.LaunchScale, GrowthNode.HumanCannon, 1f);
        public int AirPayPerSecond => PickInt(settings.AirPayPerSecond, GrowthNode.AirPay, 0);
        public int RiskPayPerAccident => PickInt(settings.RiskPayPerAccident, GrowthNode.RiskPay, 0);
        public bool SpinPunch => Rank(GrowthNode.SpinPunch) > 0;

        // The three keyed skills: seconds of one use (the jetpack's thrust per charge) and the charges they can hold
        // (0 without the skill).
        public float SkillSeconds(GrowthNode skill)
        {
            switch (skill)
            {
                case GrowthNode.Unstoppable: return Pick(settings.UnstoppableLongerSeconds, GrowthNode.UnstoppableLonger, settings.UnstoppableSeconds);
                case GrowthNode.Bulldozer: return Pick(settings.BulldozerLongerSeconds, GrowthNode.BulldozerLonger, settings.BulldozerSeconds);
                case GrowthNode.Jetpack: return JetSecondsPerCharge;
                default: return 0f;
            }
        }

        public int SkillMaxCharges(GrowthNode skill)
        {
            if (GrowthTree.SkillKey(skill) == 0 || Rank(skill) <= 0) return 0;
            var upgrade = skill == GrowthNode.Unstoppable ? GrowthNode.UnstoppableDouble : skill == GrowthNode.Jetpack ? GrowthNode.JetDouble : skill;
            return upgrade != skill && Rank(upgrade) > 0 ? settings.DoubleCharges : 1;
        }

        private float Pick(IReadOnlyList<float> byRank, GrowthNode node, float rankZero)
        {
            int rank = Rank(node);
            return rank <= 0 || byRank == null || byRank.Count == 0 ? rankZero : byRank[Mathf.Min(rank, byRank.Count) - 1];
        }

        private int PickInt(IReadOnlyList<int> byRank, GrowthNode node, int rankZero)
        {
            int rank = Rank(node);
            return rank <= 0 || byRank == null || byRank.Count == 0 ? rankZero : byRank[Mathf.Min(rank, byRank.Count) - 1];
        }
    }
}
