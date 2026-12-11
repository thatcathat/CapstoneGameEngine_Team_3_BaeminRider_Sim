using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Growth tree v2 (기록/작업물/2026-12-10_성장동선/칸목록_시안_v2.md): stars are experience that is never spent, one star
    // is one point, and the vehicle ladder follows the stars on its own. Every value is a trial value from the spec's
    // tables. Per-rank arrays start at rank 1; rank 0 leaves each system's own value (phone 10%, punch 0.9 m …).
    [CreateAssetMenu(menuName = "Delivery Rider/Growth Settings", fileName = "GrowthSettings")]
    public sealed class GrowthSettings : ScriptableObject
    {
        [Serializable]
        public struct Vehicle
        {
            public string name;
            [Tooltip("Accumulated stars needed; it is ridden from the next day.")]
            [Min(0)] public int stars;
            [Tooltip("Top speed in m/s. 0 keeps the rider's own run speed (walking). The first entry (뚜벅이) is also the walk with the vehicle off (E).")]
            [Min(0f)] public float speed;
            [Tooltip("Acceleration share; lower than 1 gives some inertia (the old inline skates used 0.64).")]
            [Range(0.1f, 1f)] public float accelerationScale;
        }

        [Header("Points")]
        [SerializeField, Min(1)] private int starsPerPoint = 1;
        [SerializeField, Min(0)] private int maximumPoints = 87;
        [Tooltip("Points the whole tree needs in the rows above before each row opens (rows 1–5).")]
        [SerializeField] private int[] rowUnlockPoints = { 0, 5, 14, 26, 40 };
        [Header("Vehicles (outside the tree; equipped in the vehicle window; [0] 뚜벅이 = on foot, also E off)")]
        [SerializeField] private Vehicle[] vehicles =
        {
            new Vehicle { name = "뚜벅이", stars = 0, speed = 9f, accelerationScale = 1f }, // 12/11 사용자: 걷기 9
            new Vehicle { name = "인라인", stars = 12, speed = 15f, accelerationScale = 0.64f },
            new Vehicle { name = "자전거", stars = 35, speed = 18f, accelerationScale = 0.64f },
            new Vehicle { name = "오토바이", stars = 55, speed = 22f, accelerationScale = 0.64f },
        };

        [Header("1줄 (values from rank 1)")]
        [SerializeField, Range(0f, 1f)] private float[] phoneDropChance = { 0.07f, 0.04f, 0.02f };
        [SerializeField, Range(0f, 1f)] private float[] foodDropChance = { 0.07f, 0.04f, 0.02f };
        [Tooltip("빠른 기상: share cut from the time lying still and getting up after a tumble.")]
        [SerializeField, Range(0f, 0.9f)] private float[] getUpTimeCut = { 0.15f, 0.3f, 0.45f };
        [Tooltip("빠른 발: running speed multiplier (vehicles included).")]
        [SerializeField, Min(1f)] private float[] runSpeedScale = { 1.03f, 1.06f, 1.09f };
        [Tooltip("점프력: jump height multiplier.")]
        [SerializeField, Min(1f)] private float[] jumpHeightScale = { 1.1f, 1.2f, 1.3f };
        [Tooltip("긴 팔: punch radius in metres.")]
        [SerializeField, Min(0.1f)] private float[] punchRadius = { 1.1f, 1.3f, 1.5f };
        [Tooltip("강펀치: how much farther a punched thing flies.")]
        [SerializeField, Min(0.1f)] private float[] punchPower = { 1.3f, 1.6f, 2f };
        [SerializeField, Min(1f)] private float[] airSteeringScale = { 1.5f, 2f, 2.5f };

        [Header("2줄 (values from rank 1)")]
        [Tooltip("안전 착지: shortest flight before a floor contact lands on the feet.")]
        [SerializeField, Min(0f)] private float safeLandingMinimumAir = 0.15f;
        [Tooltip("안전 착지: the stagger after landing on the feet (rank 2 runs on at once).")]
        [SerializeField, Min(0f)] private float[] safeLandingStaggerSeconds = { 1f, 0f };
        [SerializeField, Range(0.1f, 1f)] private float safeLandingStaggerScale = 0.5f;
        [Tooltip("방향 꺾기: how far a manhole, hydrant or animal throw turns toward the held keys (degrees).")]
        [SerializeField, Range(0f, 180f)] private float[] redirectDegrees = { 20f, 40f, 60f };
        [Tooltip("빠른 탈출: seconds each A/D press takes off a monkey's carry, on top of the team's 0.1 s (RiderMotor).")]
        [SerializeField, Min(0f)] private float[] monkeyMashBonusSeconds = { 0.1f, 0.2f, 0.3f };
        [Tooltip("빠른 탈출: seconds each Space press takes off clinging chickens, on top of the team's 0.25 s (RiderMotor).")]
        [SerializeField, Min(0f)] private float[] chickenMashBonusSeconds = { 0.25f, 0.5f, 0.75f };
        [Tooltip("동물 쳐내기: how much longer a swooping pigeon stays punchable (its swoop slows by this share).")]
        [SerializeField, Min(1f)] private float[] animalKnockWindowScale = { 1f, 2f };
        [Tooltip("동물 쳐내기: a monkey or chicken flock knocked back by the fist cannot grab or cling for this long (seconds).")]
        [SerializeField, Min(0f)] private float fistKnockSeconds = 3f;
        [Tooltip("시간 연장: seconds added to each call's time limit.")]
        [SerializeField, Min(0f)] private float[] callTimeBonusSeconds = { 5f, 10f, 15f };
        [Tooltip("2단 점프: the air jump's height as a multiple of the ordinary jump.")]
        [SerializeField, Min(0.1f)] private float doubleJumpHeightScale = 1f;

        [Header("3줄 (values from rank 1)")]
        [Tooltip("무적 질주 (key 1): seconds of one use; 무적 연장 ranks replace it.")]
        [SerializeField, Min(0.1f)] private float unstoppableSeconds = 3f;
        [SerializeField, Min(0.1f)] private float[] unstoppableLongerSeconds = { 4f, 5f };
        [Tooltip("무적 2회 · 제트팩 2회: charges a skill can hold (one without the node).")]
        [SerializeField, Min(1)] private int doubleCharges = 2;
        [Tooltip("차 쳐내기: a punched running car flies along the punch this fast and up, times the punch power (m/s).")]
        [SerializeField, Min(0f)] private float carKnockSpeed = 12f;
        [SerializeField, Min(0f)] private float carKnockLift = 7f;
        [Tooltip("차 쳐내기: after throwing a car, no car accident takes the rider for this long (seconds).")]
        [SerializeField, Min(0f)] private float carKnockGuardSeconds = 0.5f;
        [Tooltip("차 쳐내기: the fist's radius against cars, as a multiple of the punch radius.")]
        [SerializeField, Min(1f)] private float[] carKnockRadiusScale = { 1f, 1.6f };
        [Tooltip("맷집: after an accident the rider cannot be thrown again for this long (seconds).")]
        [SerializeField, Min(0f)] private float[] toughnessSeconds = { 1f, 2f, 3f };
        [SerializeField, Min(1f)] private float[] landingBoostScale = { 1.15f, 1.3f, 1.45f };
        [SerializeField, Min(0f)] private float landingBoostSeconds = 2f;

        [Header("4줄 (values from rank 1)")]
        [Tooltip("불도저 (key 2): seconds of one use; 불도저 연장 ranks replace it.")]
        [SerializeField, Min(0.1f)] private float bulldozerSeconds = 4f;
        [SerializeField, Min(0.1f)] private float[] bulldozerLongerSeconds = { 5f, 6f };
        [Tooltip("불도저: the stomp at the moment it starts throws everything within this radius (m).")]
        [SerializeField, Min(0f)] private float bulldozerStompRadius = 5f;
        [Tooltip("불도저: body size multiplier while it runs; 거대화 ranks replace it.")]
        [SerializeField, Min(1f)] private float bulldozerBodyScale = 2.5f;
        [SerializeField, Min(1f)] private float[] giantBodyScale = { 3f, 3.5f };
        [Tooltip("불도저: seconds the body takes to grow to its size (and back when the run ends on its own).")]
        [SerializeField, Min(0.01f)] private float giantGrowSeconds = 0.25f;
        [Tooltip("불도저: the camera pulls back this share of its distance for each body size above 1 (2.5× → ×1.45).")]
        [SerializeField, Min(0f)] private float giantCameraPullBack = 0.3f;
        [SerializeField, Min(1f)] private float bulldozerSpeedScale = 1.5f;
        [Tooltip("Bulldozer: launch of the people, cars and loose hazard objects it touches (away from the rider, and up).")]
        [SerializeField, Min(0f)] private float bulldozerPersonSpeed = 14f;
        [SerializeField, Min(0f)] private float bulldozerPersonLift = 6f;
        [SerializeField, Min(0f)] private float bulldozerCarSpeed = 12f;
        [SerializeField, Min(0f)] private float bulldozerCarLift = 8f;
        [Tooltip("Bulldozer: how far past the rider's body it still reaches.")]
        [SerializeField, Min(0f)] private float bulldozerReach = 0.5f;
        [Tooltip("폭주: seconds each thing the bulldozer throws adds, up to the maximum.")]
        [SerializeField, Min(0f)] private float rampageSecondsPerKnock = 0.3f;
        [SerializeField, Min(0f)] private float rampageMaxSeconds = 3f;
        [Tooltip("인간 볼링: a punched flier this fast or faster sets off what it touches.")]
        [SerializeField, Min(0f)] private float chainMinimumSpeed = 2f;
        [Tooltip("Launch of a car set off by a chain: along the flier's flight, and up.")]
        [SerializeField, Min(0f)] private float chainCarSpeed = 10f;
        [SerializeField, Min(0f)] private float chainCarLift = 7f;
        [Tooltip("A manhole or hydrant set off by a chain throws the flier on: along its flight, and up.")]
        [SerializeField, Min(0f)] private float chainRelaunchForward = 3f;
        [SerializeField, Min(0f)] private float chainRelaunchLift = 8f;
        [Tooltip("활공: seconds of slow fall while Space is held in the air.")]
        [SerializeField, Min(0f)] private float[] glideSeconds = { 2f, 4f };
        [Tooltip("활공: the fall speed it holds (m/s).")]
        [SerializeField, Min(0.1f)] private float glideFallSpeed = 2f;
        [SerializeField, Min(0f)] private float[] airDeliveryRadius = { 8f, 15f };
        [SerializeField, Min(0)] private int airDeliveryBonusStars = 1;
        [Tooltip("분노 가속: speed multiplier for a few seconds after each accident.")]
        [SerializeField, Min(1f)] private float[] angerBoostScale = { 1.1f, 1.15f, 1.2f };
        [SerializeField, Min(0f)] private float angerBoostSeconds = 5f;
        [Tooltip("퇴치 수당: won for each car, animal or hazard object knocked away while carrying food (not walkers or recipients).")]
        [SerializeField, Min(0)] private int[] knockPayPerHit = { 30, 60, 100 };
        [SerializeField, Min(0)] private int knockPayMaxPerCall = 1000;

        [Header("5줄 (values from rank 1)")]
        [Tooltip("제트팩 (key 3): seconds of thrust in one charge; 제트팩 연료 ranks replace it.")]
        [SerializeField, Min(0.1f)] private float jetSeconds = 2f;
        [SerializeField, Min(0.1f)] private float[] jetFuelSeconds = { 3f, 4f, 5f };
        [Tooltip("Jetpack: climb speed held while thrusting (m/s).")]
        [SerializeField, Min(0f)] private float jetClimbSpeed = 5f;
        [Tooltip("Jetpack: forward speed it pushes toward (m/s); a faster flight is not slowed.")]
        [SerializeField, Min(0f)] private float jetForwardSpeed = 14f;
        [SerializeField, Min(0.1f)] private float jetAcceleration = 25f;
        [Tooltip("인간 대포: launch multiplier when a manhole, hydrant or car throws the rider.")]
        [SerializeField, Min(1f)] private float[] launchScale = { 1.2f, 1.4f };
        [Tooltip("체공 수당: won for each second in the air while carrying food.")]
        [SerializeField, Min(0)] private int[] airPayPerSecond = { 10, 20, 30 };
        [SerializeField, Min(0)] private int airPayMaxPerCall = 600;
        [Tooltip("위험 수당: won for each accident on a call delivered in time.")]
        [SerializeField, Min(0)] private int[] riskPayPerAccident = { 100, 150, 200 };
        [SerializeField, Min(0)] private int riskPayMaxAccidents = 3;
        [Tooltip("회전 주먹: radius thrown by one held-and-released F (m).")]
        [SerializeField, Min(0f)] private float spinPunchRadius = 3f;
        [Tooltip("회전 주먹: how long F must be held before letting go spins (seconds).")]
        [SerializeField, Min(0.05f)] private float spinPunchHoldSeconds = 0.4f;

        public int StarsPerPoint => Mathf.Max(1, starsPerPoint);
        public int MaximumPoints => Mathf.Max(0, maximumPoints);
        public int RowUnlockPoints(int row) => rowUnlockPoints == null || rowUnlockPoints.Length == 0 ? 0
            : rowUnlockPoints[Mathf.Clamp(row, 0, rowUnlockPoints.Length - 1)];
        public IReadOnlyList<Vehicle> Vehicles => vehicles;
        public IReadOnlyList<float> PhoneDropChance => phoneDropChance;
        public IReadOnlyList<float> FoodDropChance => foodDropChance;
        public IReadOnlyList<float> GetUpTimeCut => getUpTimeCut;
        public IReadOnlyList<float> RunSpeedScale => runSpeedScale;
        public IReadOnlyList<float> JumpHeightScale => jumpHeightScale;
        public IReadOnlyList<float> PunchRadius => punchRadius;
        public IReadOnlyList<float> PunchPower => punchPower;
        public IReadOnlyList<float> AirSteeringScale => airSteeringScale;
        public float SafeLandingMinimumAir => safeLandingMinimumAir;
        public IReadOnlyList<float> SafeLandingStaggerSeconds => safeLandingStaggerSeconds;
        public float SafeLandingStaggerScale => safeLandingStaggerScale;
        public IReadOnlyList<float> RedirectDegrees => redirectDegrees;
        public IReadOnlyList<float> MonkeyMashBonusSeconds => monkeyMashBonusSeconds;
        public IReadOnlyList<float> ChickenMashBonusSeconds => chickenMashBonusSeconds;
        public IReadOnlyList<float> AnimalKnockWindowScale => animalKnockWindowScale;
        public float FistKnockSeconds => fistKnockSeconds;
        public IReadOnlyList<float> CallTimeBonusSeconds => callTimeBonusSeconds;
        public float DoubleJumpHeightScale => doubleJumpHeightScale;
        public float UnstoppableSeconds => unstoppableSeconds;
        public IReadOnlyList<float> UnstoppableLongerSeconds => unstoppableLongerSeconds;
        public int DoubleCharges => Mathf.Max(1, doubleCharges);
        public float CarKnockSpeed => carKnockSpeed;
        public float CarKnockLift => carKnockLift;
        public float CarKnockGuardSeconds => carKnockGuardSeconds;
        public IReadOnlyList<float> CarKnockRadiusScale => carKnockRadiusScale;
        public IReadOnlyList<float> ToughnessSeconds => toughnessSeconds;
        public IReadOnlyList<float> LandingBoostScale => landingBoostScale;
        public float LandingBoostSeconds => landingBoostSeconds;
        public float BulldozerSeconds => bulldozerSeconds;
        public IReadOnlyList<float> BulldozerLongerSeconds => bulldozerLongerSeconds;
        public float BulldozerStompRadius => bulldozerStompRadius;
        public float BulldozerBodyScale => bulldozerBodyScale;
        public IReadOnlyList<float> GiantBodyScale => giantBodyScale;
        public float GiantGrowSeconds => Mathf.Max(0.01f, giantGrowSeconds);
        public float GiantCameraPullBack => giantCameraPullBack;
        public float BulldozerSpeedScale => bulldozerSpeedScale;
        public float BulldozerPersonSpeed => bulldozerPersonSpeed;
        public float BulldozerPersonLift => bulldozerPersonLift;
        public float BulldozerCarSpeed => bulldozerCarSpeed;
        public float BulldozerCarLift => bulldozerCarLift;
        public float BulldozerReach => bulldozerReach;
        public float RampageSecondsPerKnock => rampageSecondsPerKnock;
        public float RampageMaxSeconds => rampageMaxSeconds;
        public float ChainMinimumSpeed => chainMinimumSpeed;
        public float ChainCarSpeed => chainCarSpeed;
        public float ChainCarLift => chainCarLift;
        public float ChainRelaunchForward => chainRelaunchForward;
        public float ChainRelaunchLift => chainRelaunchLift;
        public IReadOnlyList<float> GlideSeconds => glideSeconds;
        public float GlideFallSpeed => glideFallSpeed;
        public IReadOnlyList<float> AirDeliveryRadius => airDeliveryRadius;
        public int AirDeliveryBonusStars => airDeliveryBonusStars;
        public IReadOnlyList<float> AngerBoostScale => angerBoostScale;
        public float AngerBoostSeconds => angerBoostSeconds;
        public IReadOnlyList<int> KnockPayPerHit => knockPayPerHit;
        public int KnockPayMaxPerCall => knockPayMaxPerCall;
        public float JetSeconds => jetSeconds;
        public IReadOnlyList<float> JetFuelSeconds => jetFuelSeconds;
        public float JetClimbSpeed => jetClimbSpeed;
        public float JetForwardSpeed => jetForwardSpeed;
        public float JetAcceleration => jetAcceleration;
        public IReadOnlyList<float> LaunchScale => launchScale;
        public IReadOnlyList<int> AirPayPerSecond => airPayPerSecond;
        public int AirPayMaxPerCall => airPayMaxPerCall;
        public IReadOnlyList<int> RiskPayPerAccident => riskPayPerAccident;
        public int RiskPayMaxAccidents => riskPayMaxAccidents;
        public float SpinPunchRadius => spinPunchRadius;
        public float SpinPunchHoldSeconds => spinPunchHoldSeconds;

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
