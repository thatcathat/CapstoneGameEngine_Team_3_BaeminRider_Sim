using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Growth plan v1 (기획/성장동선_특성트리_v1.md, sections 3–8): stars are experience that is never spent; every few
    // stars give a point for the three trees, and the vehicle ladder follows the stars on its own. Every value is a
    // trial value. Per-rank arrays start at rank 1; rank 0 leaves each system's own value (phone 18%, punch 0.9 m …).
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
            new Vehicle { name = "인라인", stars = 10, speed = 15f, accelerationScale = 0.64f },
            new Vehicle { name = "자전거", stars = 28, speed = 18f, accelerationScale = 0.64f },
            new Vehicle { name = "오토바이", stars = 44, speed = 22f, accelerationScale = 0.64f },
        };
        [Header("맞기 (values from rank 1)")]
        [SerializeField, Range(0f, 1f)] private float[] phoneDropChance = { 0.13f, 0.08f, 0.03f };
        [SerializeField, Range(0f, 1f)] private float[] foodDropChance = { 0.13f, 0.09f };
        [Tooltip("Share cut from the time lying still and getting up after a tumble.")]
        [SerializeField, Range(0f, 0.9f)] private float[] getUpTimeCut = { 0.25f, 0.5f };
        [SerializeField, Range(0f, 1f)] private float[] theftBlockChance = { 0.25f, 0.5f };
        [Tooltip("Cat landing: shortest flight before a floor contact lands on the feet.")]
        [SerializeField, Min(0f)] private float catLandingMinimumAir = 0.15f;
        [SerializeField, Range(0f, 1f)] private float[] angerChanceScale = { 0.6f, 0.3f };
        [Header("싸우기 (values from rank 1)")]
        [SerializeField, Min(0.1f)] private float[] punchPower = { 1.3f, 1.6f, 2f };
        [SerializeField, Min(0.1f)] private float[] punchRadius = { 1.15f, 1.4f };
        [Tooltip("How much longer a swooping pigeon stays punchable (its swoop slows by this share).")]
        [SerializeField, Min(1f)] private float[] pigeonBlockWindowScale = { 1.5f, 2f };
        [Tooltip("Boxer hunter rank 2: hits that knock the cat boxer out (it takes 3 without).")]
        [SerializeField, Min(1)] private int boxerHitsToWin = 2;
        [Header("이용하기 (values from rank 1)")]
        [SerializeField, Range(0f, 180f)] private float[] manholeAimDegrees = { 30f, 60f };
        [SerializeField, Min(1f)] private float[] airSteeringScale = { 1.5f, 2f, 2.5f };
        [SerializeField, Min(1f)] private float[] landingBoostScale = { 1.2f, 1.4f };
        [SerializeField, Min(0f)] private float landingBoostSeconds = 2f;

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
        public IReadOnlyList<float> AngerChanceScale => angerChanceScale;
        public IReadOnlyList<float> PunchPower => punchPower;
        public IReadOnlyList<float> PunchRadius => punchRadius;
        public IReadOnlyList<float> PigeonBlockWindowScale => pigeonBlockWindowScale;
        public int BoxerHitsToWin => Mathf.Max(1, boxerHitsToWin);
        public IReadOnlyList<float> ManholeAimDegrees => manholeAimDegrees;
        public IReadOnlyList<float> AirSteeringScale => airSteeringScale;
        public IReadOnlyList<float> LandingBoostScale => landingBoostScale;
        public float LandingBoostSeconds => landingBoostSeconds;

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
