using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Growth plan v1 (기획/성장동선_특성트리_v1.md, sections 3–8): stars are experience that is never spent; every few
    // stars give a point for the three trees, and the vehicle ladder follows the stars on its own. Every value is a
    // trial value. Per-rank arrays start at rank 1; rank 0 leaves each system's own value (phone 18%, punch 0.9 m …).
    // Phase 2 adds the ◆ action nodes and the ★ Q skills (sections 4–7); values the plan does not give are trial values.
    [CreateAssetMenu(menuName = "Delivery Rider/Growth Settings", fileName = "GrowthSettings")]
    public sealed class GrowthSettings : ScriptableObject
    {
        [Serializable]
        public struct Vehicle
        {
            public string name;
            [Tooltip("Accumulated stars needed; it is ridden from the next day.")]
            [Min(0)] public int stars;
            [Tooltip("Top speed in m/s. 0 keeps the rider's own run speed (walking).")]
            [Min(0f)] public float speed;
            [Tooltip("Acceleration share; lower than 1 gives some inertia (the old inline skates used 0.64).")]
            [Range(0.1f, 1f)] public float accelerationScale;
        }

        [Header("Points")]
        [SerializeField, Min(1)] private int starsPerPoint = 3;
        [SerializeField, Min(0)] private int maximumPoints = 26;
        [Tooltip("Points a tree needs in the rows above before rows 2, 3 and the star row open.")]
        [SerializeField] private int[] rowUnlockPoints = { 0, 3, 6, 10 };
        [Header("Vehicles (outside the trees, from the next day)")]
        [SerializeField] private Vehicle[] vehicles =
        {
            new Vehicle { name = "뚜벅이", stars = 0, speed = 0f, accelerationScale = 1f },
            new Vehicle { name = "인라인", stars = 12, speed = 15f, accelerationScale = 0.64f },
            new Vehicle { name = "자전거", stars = 35, speed = 18f, accelerationScale = 0.64f },
            new Vehicle { name = "오토바이", stars = 55, speed = 22f, accelerationScale = 0.64f },
        };
        [Header("맞기 (values from rank 1)")]
        [SerializeField, Range(0f, 1f)] private float[] phoneDropChance = { 0.15f, 0.12f, 0.09f };
        [SerializeField, Range(0f, 1f)] private float[] foodDropChance = { 0.15f, 0.12f };
        [Tooltip("Share cut from the time lying still and getting up after a tumble.")]
        [SerializeField, Range(0f, 0.9f)] private float[] getUpTimeCut = { 0.2f, 0.35f };
        [SerializeField, Range(0f, 1f)] private float[] theftBlockChance = { 0.25f, 0.5f };
        [Tooltip("Cat landing: shortest flight before a floor contact lands on the feet.")]
        [SerializeField, Min(0f)] private float catLandingMinimumAir = 0.15f;
        [Tooltip("Cat landing: the rider staggers this long after landing on the feet (12/10 tone-down).")]
        [SerializeField, Min(0f)] private float catLandingStaggerSeconds = 1f;
        [SerializeField, Range(0.1f, 1f)] private float catLandingStaggerScale = 0.5f;
        [SerializeField, Range(0f, 1f)] private float[] angerChanceScale = { 0.6f, 0.3f };
        [Header("싸우기 (values from rank 1)")]
        [SerializeField, Min(0.1f)] private float[] punchPower = { 1.3f, 1.6f, 2f };
        [SerializeField, Min(0.1f)] private float[] punchRadius = { 1.15f, 1.4f };
        [Tooltip("How much longer a swooping pigeon stays punchable (its swoop slows by this share).")]
        [SerializeField, Min(1f)] private float[] pigeonBlockWindowScale = { 1.5f, 2f };
        [Tooltip("먼저 치기: a monkey or chicken flock knocked back by the fist cannot grab or cling for this long (seconds).")]
        [SerializeField, Min(0f)] private float fistKnockSeconds = 3f;
        [Tooltip("차 받아치기: a punched running car flies along the punch this fast and up, times the punch power (m/s).")]
        [SerializeField, Min(0f)] private float carCounterSpeed = 12f;
        [SerializeField, Min(0f)] private float carCounterLift = 7f;
        [Tooltip("차 받아치기: after throwing a car, no car accident takes the rider for this long (seconds).")]
        [SerializeField, Min(0f)] private float carCounterGuardSeconds = 0.5f;
        [Tooltip("차 받아치기: the fist's radius against cars, as a multiple of the punch radius.")]
        [SerializeField, Min(1f)] private float[] carCounterRadiusScale = { 1f, 1.6f };
        [Header("이용하기 (values from rank 1)")]
        [SerializeField, Range(0f, 180f)] private float[] manholeAimDegrees = { 30f, 60f };
        [SerializeField, Min(1f)] private float[] airSteeringScale = { 1.5f, 2f, 2.5f };
        [SerializeField, Min(1f)] private float[] landingBoostScale = { 1.2f, 1.4f };
        [SerializeField, Min(0f)] private float landingBoostSeconds = 2f;
        [Header("◆ 뿌리치기 · 연쇄 펀치 (phase 2)")]
        [Tooltip("A/D presses that break free from a monkey, dog, dinosaur or UFO.")]
        [SerializeField, Min(1)] private int breakFreePresses = 5;
        [SerializeField, Min(1f)] private float breakFreeChickenScale = 2f;
        [Tooltip("A chain-punched flier this fast or faster sets off what it touches.")]
        [SerializeField, Min(0f)] private float chainMinimumSpeed = 2f;
        [Tooltip("Launch of a car set off by a chain: along the flier's flight, and up.")]
        [SerializeField, Min(0f)] private float chainCarSpeed = 10f;
        [SerializeField, Min(0f)] private float chainCarLift = 7f;
        [Tooltip("A manhole or hydrant set off by a chain throws the flier on: along its flight, and up.")]
        [SerializeField, Min(0f)] private float chainRelaunchForward = 3f;
        [SerializeField, Min(0f)] private float chainRelaunchLift = 8f;
        [Header("◆ 근육맨 발판 · 공중 배달 · 역이용 (phase 2)")]
        [Tooltip("Muscle step: jump height as a multiple of the ordinary jump.")]
        [SerializeField, Min(1f)] private float stepHeightScale = 2f;
        [Tooltip("Muscle step: a jump pressed this long before the shove counts.")]
        [SerializeField, Min(0f)] private float stepWindowBefore = 0.3f;
        [Tooltip("Muscle step: a jump pressed this long after the shove counts (the muscleman's shove waits for it).")]
        [SerializeField, Min(0f)] private float stepWindowAfter = 0.25f;
        [SerializeField, Min(0f)] private float[] airDeliveryRadius = { 8f, 15f };
        [SerializeField, Min(0)] private int airDeliveryBonusStars = 1;
        [SerializeField, Range(0f, 180f)] private float[] reversalDegrees = { 45f, 90f };
        [Header("★ Q (phase 2)")]
        [Tooltip("무적 질주 and 불도저 last this long.")]
        [SerializeField, Min(0.1f)] private float starSeconds = 3f;
        [SerializeField, Min(1f)] private float bulldozerSpeedScale = 1.3f;
        [Tooltip("Bulldozer: launch of the people, cars and loose hazard objects it touches (away from the rider, and up).")]
        [SerializeField, Min(0f)] private float bulldozerPersonSpeed = 14f;
        [SerializeField, Min(0f)] private float bulldozerPersonLift = 6f;
        [SerializeField, Min(0f)] private float bulldozerCarSpeed = 12f;
        [SerializeField, Min(0f)] private float bulldozerCarLift = 8f;
        [Tooltip("Bulldozer: how far past the rider's body it still reaches.")]
        [SerializeField, Min(0f)] private float bulldozerReach = 0.5f;
        [SerializeField, Min(1)] private int jetFuelCells = 3;
        [SerializeField, Min(0.1f)] private float jetCellSeconds = 1.5f;
        [SerializeField, Min(0)] private int jetStartCells = 1;
        [Tooltip("Jetpack: climb speed held while thrusting (m/s).")]
        [SerializeField, Min(0f)] private float jetClimbSpeed = 5f;
        [Tooltip("Jetpack: forward speed it pushes toward (m/s); a faster flight is not slowed.")]
        [SerializeField, Min(0f)] private float jetForwardSpeed = 14f;
        [SerializeField, Min(0.1f)] private float jetAcceleration = 25f;

        public int StarsPerPoint => Mathf.Max(1, starsPerPoint);
        public int MaximumPoints => Mathf.Max(0, maximumPoints);
        public int RowUnlockPoints(int row) => rowUnlockPoints == null || rowUnlockPoints.Length == 0 ? 0
            : rowUnlockPoints[Mathf.Clamp(row, 0, rowUnlockPoints.Length - 1)];
        public IReadOnlyList<Vehicle> Vehicles => vehicles;
        public IReadOnlyList<float> PhoneDropChance => phoneDropChance;
        public IReadOnlyList<float> FoodDropChance => foodDropChance;
        public IReadOnlyList<float> GetUpTimeCut => getUpTimeCut;
        public IReadOnlyList<float> TheftBlockChance => theftBlockChance;
        public float CatLandingMinimumAir => catLandingMinimumAir;
        public float CatLandingStaggerSeconds => catLandingStaggerSeconds;
        public float CatLandingStaggerScale => catLandingStaggerScale;
        public IReadOnlyList<float> AngerChanceScale => angerChanceScale;
        public IReadOnlyList<float> PunchPower => punchPower;
        public IReadOnlyList<float> PunchRadius => punchRadius;
        public IReadOnlyList<float> PigeonBlockWindowScale => pigeonBlockWindowScale;
        public float FistKnockSeconds => fistKnockSeconds;
        public float CarCounterSpeed => carCounterSpeed;
        public float CarCounterLift => carCounterLift;
        public float CarCounterGuardSeconds => carCounterGuardSeconds;
        public IReadOnlyList<float> CarCounterRadiusScale => carCounterRadiusScale;
        public IReadOnlyList<float> ManholeAimDegrees => manholeAimDegrees;
        public IReadOnlyList<float> AirSteeringScale => airSteeringScale;
        public IReadOnlyList<float> LandingBoostScale => landingBoostScale;
        public float LandingBoostSeconds => landingBoostSeconds;
        public int BreakFreePresses => Mathf.Max(1, breakFreePresses);
        public float BreakFreeChickenScale => Mathf.Max(1f, breakFreeChickenScale);
        public float ChainMinimumSpeed => chainMinimumSpeed;
        public float ChainCarSpeed => chainCarSpeed;
        public float ChainCarLift => chainCarLift;
        public float ChainRelaunchForward => chainRelaunchForward;
        public float ChainRelaunchLift => chainRelaunchLift;
        public float StepHeightScale => Mathf.Max(1f, stepHeightScale);
        public float StepWindowBefore => stepWindowBefore;
        public float StepWindowAfter => stepWindowAfter;
        public IReadOnlyList<float> AirDeliveryRadius => airDeliveryRadius;
        public int AirDeliveryBonusStars => airDeliveryBonusStars;
        public IReadOnlyList<float> ReversalDegrees => reversalDegrees;
        public float StarSeconds => starSeconds;
        public float BulldozerSpeedScale => bulldozerSpeedScale;
        public float BulldozerPersonSpeed => bulldozerPersonSpeed;
        public float BulldozerPersonLift => bulldozerPersonLift;
        public float BulldozerCarSpeed => bulldozerCarSpeed;
        public float BulldozerCarLift => bulldozerCarLift;
        public float BulldozerReach => bulldozerReach;
        public int JetFuelCells => Mathf.Max(1, jetFuelCells);
        public float JetCellSeconds => Mathf.Max(0.1f, jetCellSeconds);
        public int JetStartCells => Mathf.Clamp(jetStartCells, 0, JetFuelCells);
        public float JetClimbSpeed => jetClimbSpeed;
        public float JetForwardSpeed => jetForwardSpeed;
        public float JetAcceleration => jetAcceleration;

        // The vehicle earned by this many accumulated stars (the list is in rising star order).
        public int VehicleTier(long stars)
        {
            int tier = 0;
            for (int i = 1; i < vehicles.Length; i++)
                if (stars >= vehicles[i].stars) tier = i;
            return tier;
        }

        public Vehicle VehicleAt(int tier) => vehicles.Length == 0 ? default : vehicles[Mathf.Clamp(tier, 0, vehicles.Length - 1)];
    }
}
