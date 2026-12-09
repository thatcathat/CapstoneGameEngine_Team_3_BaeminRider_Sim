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
        public float AngerChanceScale => Pick(settings.AngerChanceScale, GrowthNode.ThickSkin, 1f);
        // 싸우기
        public float PunchPower => Pick(settings.PunchPower, GrowthNode.PunchPower, 1f);
        public float PunchRadius(float ownRadius) => Pick(settings.PunchRadius, GrowthNode.LongArm, ownRadius);
        public float PigeonBlockWindowScale => Pick(settings.PigeonBlockWindowScale, GrowthNode.FirstStrike, 1f);
        public int BoxerGuardHits => Rank(GrowthNode.BoxerHunter) >= 1 ? 1 : 0;
        public int BoxerHitsToWin(int ownHits) => Rank(GrowthNode.BoxerHunter) >= 2 ? Mathf.Min(ownHits, settings.BoxerHitsToWin) : ownHits;
        // 이용하기
        public float ManholeAimDegrees => Pick(settings.ManholeAimDegrees, GrowthNode.ManholeAim, 0f);
        public float AirSteeringScale => Pick(settings.AirSteeringScale, GrowthNode.AirControl, 1f);
        public float LandingBoostScale => Pick(settings.LandingBoostScale, GrowthNode.LandingBoost, 1f);
        public float LandingBoostSeconds => settings.LandingBoostSeconds;

        private float Pick(IReadOnlyList<float> byRank, GrowthNode node, float rankZero)
        {
            int rank = Rank(node);
            return rank <= 0 || byRank == null || byRank.Count == 0 ? rankZero : byRank[Mathf.Min(rank, byRank.Count) - 1];
        }
    }
}
