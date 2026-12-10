using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // What the vehicle ladder and the growth tree change on the rider. Tree values are read when they are used.
    public sealed partial class RiderMotor
    {
        private float vehicleSpeed, vehicleAccelerationScale = 1f;
        private float landingBoostFrom, landingBoostUntil, landingBoostScale = 1f, staggerUntil;
        private float carCounterUntil = float.NegativeInfinity;
        private static readonly List<Renderer> fistParts = new List<Renderer>(32);
        // Counts for checks and measurements: cars thrown by 차 쳐내기, animals knocked back by 동물 쳐내기.
        public int CarsCountered { get; private set; }
        public int AnimalsKnocked { get; private set; }
        public int VehicleTier { get; private set; }
        // Tier 1 rides the rider model's inline skates; tier 2 and 3 sit on the bicycle and scooter models (RiderVehicleVisual).
        public bool HasInline => VehicleTier == 1;
        public string VehicleName { get; private set; } = "";
        public float BasePunchRadius => punchRadius;
        public float PunchRadius => session != null ? session.Growth.PunchRadius(punchRadius) : punchRadius;
        public float AirSteering => airSteering * (session != null ? session.Growth.AirSteeringScale : 1f);
        public float LandingBoost => Time.time >= landingBoostFrom && Time.time < landingBoostUntil ? landingBoostScale : 1f;
        // 안전 착지's stagger: a short slow walk after landing on the feet (none at rank 2).
        public float LandingStagger => Time.time < staggerUntil && session != null ? Tuning.SafeLandingStaggerScale : 1f;
        private float GetUpScale => session != null ? session.Growth.GetUpTimeScale : 1f;
        private bool LandsOnFeet => session != null && session.Growth.SafeLandingRank > 0
            && Time.time - reactionStartedAt >= Tuning.SafeLandingMinimumAir;
        // 빠른 발 on the top speed, 점프력 on the take-off speed (height grows with its square), 인간 대포 on what throws
        // the rider: manholes and hydrants ask for it themselves, cars and the truck through the traffic crashes.
        private float RunSpeedScale => session != null ? session.Growth.RunSpeedScale : 1f;
        public float JumpLift => jumpSpeed * Mathf.Sqrt(session != null ? session.Growth.JumpScale : 1f);
        private float LaunchScale => session != null ? session.Growth.LaunchScale : 1f;

        // The held movement keys in world space (camera-relative), zero without input; launch hazards may aim by it.
        public Vector3 SteerDirection
        {
            get
            {
                if (view == null) return Vector3.zero;
                var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
                var right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
                return forward * airMovement.y + right * airMovement.x;
            }
        }

        // Where TryPunch puts the fist for a punch along forward (flat).
        public Vector3 FistCenter(Vector3 forward) => body.position + forward * punchReach + Vector3.up * punchHeight;
        // 차 쳐내기 2 widens the fist against cars only.
        public float CarFistRadius => PunchRadius * (session != null ? session.Growth.CarKnockRadiusScale : 1f);
        // The animals stand lower than the fist sphere's bottom (a dog is about 0.7 m tall, the sphere starts about 1 m up),
        // so against them the sphere reaches down to the feet: a column of the same radius from the fist to this floor.
        public float FistFloor => capsule.bounds.min.y;

        // Today's vehicle (growth plan v1, section 8) only changes speed and inertia; time limits keep the economy's run
        // speed. Walking (tier 0) keeps the tuned speed and acceleration.
        public void EquipVehicle(int tier, string vehicleName, float topSpeed, float accelerationScale)
        {
            VehicleTier = Mathf.Max(0, tier);
            VehicleName = vehicleName ?? "";
            vehicleSpeed = VehicleTier > 0 ? Mathf.Max(0f, topSpeed) : 0f;
            vehicleAccelerationScale = VehicleTier > 0 ? Mathf.Clamp(accelerationScale, 0.1f, 1f) : 1f;
        }

        // Back on the feet after being thrown: the landing boost node speeds up the next seconds (after any stagger).
        private void BeginLandingBoost(float delay = 0f)
        {
            if (session == null) return;
            landingBoostScale = session.Growth.LandingBoostScale;
            landingBoostFrom = Time.time + Mathf.Max(0f, delay);
            landingBoostUntil = landingBoostScale > 1f ? landingBoostFrom + session.Growth.LandingBoostSeconds : 0f;
        }

        // 안전 착지: a thrown rider who reaches the floor lands on the feet, with no bounce chain and no roll, then
        // staggers for a moment (slower) before running on; rank 2 runs on at once.
        private void LandOnFeet(Vector3 velocity)
        {
            body.linearVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
            collisionVelocity = body.linearVelocity;
            nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, Time.time + 1f);
            if (SpawnAllowedHere) spawn = body.position;
            SetReactionState(RiderReactionState.Normal);
            float stagger = session != null ? session.Growth.SafeLandingStaggerSeconds : 0f;
            staggerUntil = Time.time + stagger;
            BeginLandingBoost(stagger);
        }

        // 차 쳐내기 · 동물 쳐내기 (user decision 12/10 "차 받아치기 + 동물 쳐내기"), after the punch's own targets: running
        // cars the fist reaches are thrown, a charging dog, a leaping monkey or chasing chickens are knocked back.
        // Rank 0 adds nothing.
        private bool PunchGrowth(Vector3 center, Vector3 forward)
        {
            if (session == null) return false;
            int before = CarsCountered + AnimalsKnocked;
            if (session.Growth.CarKnockRank > 0) CounterCars(center, forward);
            if (session.Growth.AnimalKnockRank > 0) KnockAnimals(center);
            return CarsCountered + AnimalsKnocked > before;
        }

        // Along the punch and up (the bulldozer's car values), times the punch power. For a moment after, no car accident
        // takes the rider, so the thrown car (or one it shoves) cannot hit back. With 인간 볼링 the car carries the
        // links like a punched walker.
        private void CounterCars(Vector3 center, Vector3 forward)
        {
            var s = Tuning;
            var launch = (forward * s.CarKnockSpeed + Vector3.up * s.CarKnockLift) * session.Growth.PunchPower;
            int count = Physics.OverlapSphereNonAlloc(center, CarFistRadius, punchHits, punchMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var car = punchHits[i].GetComponentInParent<TrafficCar>();
                // TryThrow refuses a wreck, already thrown or flying, so a car with several colliders goes once.
                if (car == null || !car.TryThrow(launch, Random.onUnitSphere * 4f)) continue;
                carCounterUntil = Time.time + s.CarKnockGuardSeconds;
                car.ReportRiderStrike();
                if (session.Growth.HumanBowlingRank > 0) car.ContinueChain(launch, session.Growth.HumanBowlingRank, null);
                CarsCountered++;
                session.TryPayKnock(car);
                AudioManager.Instance?.PlaySFX3D("vehicle_hit", car.transform.position);
            }
        }

        private bool CarCountered(Object source) => source is TrafficCar && Time.time < carCounterUntil;

        // The animals have no colliders (they move by script), so they are looked up and tested by what is drawn.
        private void KnockAnimals(Vector3 center)
        {
            float radius = PunchRadius, floor = FistFloor, seconds = Tuning.FistKnockSeconds;
            foreach (var dog in FindObjectsByType<DogHazard>(FindObjectsSortMode.None))
                if (dog.isActiveAndEnabled && FistTouches(dog, center, radius, floor) && dog.TryFistKnock()) { AnimalsKnocked++; session.TryPayKnock(dog); }
            foreach (var monkey in FindObjectsByType<MonkeyHazard>(FindObjectsSortMode.None))
                if (monkey.isActiveAndEnabled && FistTouches(monkey, center, radius, floor) && monkey.TryFistKnock(seconds)) { AnimalsKnocked++; session.TryPayKnock(monkey); }
            foreach (var flock in FindObjectsByType<ChaseFlockHazard>(FindObjectsSortMode.None))
                if (flock.isActiveAndEnabled && FistTouches(flock, center, radius, floor) && flock.TryFistKnock(seconds)) { AnimalsKnocked++; session.TryPayKnock(flock); }
        }

        // Whether a drawn part of the animal comes within radius of the column from the fist centre down to floor.
        public static bool FistTouches(Component animal, Vector3 center, float radius, float floor)
        {
            animal.GetComponentsInChildren(false, fistParts);
            foreach (var part in fistParts)
            {
                if (!part.enabled) continue;
                var box = part.bounds;
                float dx = Mathf.Max(0f, Mathf.Max(box.min.x - center.x, center.x - box.max.x));
                float dz = Mathf.Max(0f, Mathf.Max(box.min.z - center.z, center.z - box.max.z));
                float dy = Mathf.Max(0f, Mathf.Max(box.min.y - center.y, floor - box.max.y));
                if (dx * dx + dy * dy + dz * dz <= radius * radius) return true;
            }
            return false;
        }
    }
}
