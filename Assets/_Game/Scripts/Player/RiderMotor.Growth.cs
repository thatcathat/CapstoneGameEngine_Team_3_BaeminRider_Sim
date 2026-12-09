using UnityEngine;

namespace DeliveryRider
{
    // What the vehicle ladder and the growth tree change on the rider. Tree values are read when they are used.
    public sealed partial class RiderMotor
    {
        private float vehicleSpeed, vehicleAccelerationScale = 1f;
        private float landingBoostFrom, landingBoostUntil, landingBoostScale = 1f, catStaggerUntil;
        public int VehicleTier { get; private set; }
        // The team's rider model has one vehicle look (inline skates); every tier uses it until the others get models.
        public bool HasInline => VehicleTier > 0;
        public string VehicleName { get; private set; } = "";
        public float BasePunchRadius => punchRadius;
        public float PunchRadius => session != null ? session.Growth.PunchRadius(punchRadius) : punchRadius;
        public float AirSteering => airSteering * (session != null ? session.Growth.AirSteeringScale : 1f);
        public float LandingBoost => Time.time >= landingBoostFrom && Time.time < landingBoostUntil ? landingBoostScale : 1f;
        // Cat landing's stagger: a short slow walk after landing on the feet.
        public float CatStagger => Time.time < catStaggerUntil && session != null ? session.Growth.CatLandingStaggerScale : 1f;
        private float GetUpScale => session != null ? session.Growth.GetUpTimeScale : 1f;
        private bool LandsOnFeet => session != null && session.Growth.CatLanding
            && Time.time - reactionStartedAt >= session.Growth.CatLandingMinimumAir;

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

        // Cat landing: a thrown rider who reaches the floor lands on the feet, with no bounce chain and no roll, then
        // staggers for a moment (slower) before running on.
        private void LandOnFeet(Vector3 velocity)
        {
            body.linearVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
            collisionVelocity = body.linearVelocity;
            nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, Time.time + 1f);
            if (SpawnAllowedHere) spawn = body.position;
            SetReactionState(RiderReactionState.Normal);
            float stagger = session != null ? session.Growth.CatLandingStaggerSeconds : 0f;
            catStaggerUntil = Time.time + stagger;
            BeginLandingBoost(stagger);
        }
    }
}
