using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // What the spent points change, read by the systems they touch whenever they need it. Points move only on the
    // settlement's tree window, so a change shows from the next day. Rank 0 always returns the system's own value.
    public sealed class GrowthEffects
    {
        private readonly GrowthSettings settings;
        private RunProgress run;

        public GrowthEffects(GrowthSettings settings) => this.settings = settings;
        public void Bind(RunProgress progress) => run = progress;
        public int Rank(GrowthNode node) => run != null ? run.GrowthRank(node) : 0;

        // 맞기
        public float PhoneDropChance(float ownChance) => Pick(settings.PhoneDropChance, GrowthNode.PhoneGrip, ownChance);
        public float FoodDropChance(float ownChance) => Pick(settings.FoodDropChance, GrowthNode.LidGrip, ownChance);
        public float GetUpTimeScale => 1f - Pick(settings.GetUpTimeCut, GrowthNode.Breakfall, 0f);
        public float TheftBlockChance => Pick(settings.TheftBlockChance, GrowthNode.SteelBag, 0f);
        public bool CatLanding => Rank(GrowthNode.CatLanding) > 0;
        public float CatLandingMinimumAir => settings.CatLandingMinimumAir;
        public float CatLandingStaggerSeconds => settings.CatLandingStaggerSeconds;
        public float CatLandingStaggerScale => settings.CatLandingStaggerScale;
        public float AngerChanceScale => Pick(settings.AngerChanceScale, GrowthNode.ThickSkin, 1f);
        // 싸우기
        public float PunchPower => Pick(settings.PunchPower, GrowthNode.PunchPower, 1f);
        public float PunchRadius(float ownRadius) => Pick(settings.PunchRadius, GrowthNode.LongArm, ownRadius);
        public float PigeonBlockWindowScale => Pick(settings.PigeonBlockWindowScale, GrowthNode.FirstStrike, 1f);
        // 먼저 치기 from rank 1 also knocks back a charging dog, a leaping monkey and chasing chickens (12/10).
        public bool FistKnock => Rank(GrowthNode.FirstStrike) > 0;
        // 차 받아치기: rank 1 throws the running cars the fist reaches; the fist reaches cars this much farther.
        public bool CarCounter => Rank(GrowthNode.CarCounter) > 0;
        public float CarCounterRadiusScale => Pick(settings.CarCounterRadiusScale, GrowthNode.CarCounter, 1f);
        // 이용하기
        public float ManholeAimDegrees => Pick(settings.ManholeAimDegrees, GrowthNode.ManholeAim, 0f);
        public float AirSteeringScale => Pick(settings.AirSteeringScale, GrowthNode.AirControl, 1f);
        public float LandingBoostScale => Pick(settings.LandingBoostScale, GrowthNode.LandingBoost, 1f);
        public float LandingBoostSeconds => settings.LandingBoostSeconds;
        // ◆ action nodes (phase 2)
        public bool BreakFree => Rank(GrowthNode.BreakFree) > 0;
        // Links a punched walker may pass on: 1 sets off what it hits, 2 lets that pass it on once more.
        public int ChainLinks => Rank(GrowthNode.ChainPunch);
        public bool MuscleStep => Rank(GrowthNode.MuscleStep) > 0;
        public float AirDeliveryRadius => Pick(settings.AirDeliveryRadius, GrowthNode.AirDelivery, 0f);
        public int AirDeliveryBonusStars => settings.AirDeliveryBonusStars;
        public float ReversalDegrees => Pick(settings.ReversalDegrees, GrowthNode.Reversal, 0f);
        // ★ The run's one Q skill, or null; the Q timings and amounts live on the settings.
        public GrowthNode? Star => run != null ? GrowthTree.ChosenStar(run) : null;
        public GrowthSettings Settings => settings;

        private float Pick(IReadOnlyList<float> byRank, GrowthNode node, float rankZero)
        {
            int rank = Rank(node);
            return rank <= 0 || byRank == null || byRank.Count == 0 ? rankZero : byRank[Mathf.Min(rank, byRank.Count) - 1];
        }
    }
}
