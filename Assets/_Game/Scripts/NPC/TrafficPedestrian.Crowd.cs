using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class TrafficPedestrian
    {
        [SerializeField, Min(0.1f)] private float crowdPushDeceleration = 4f;
        [SerializeField, Min(0f)] private float crowdStepHeight = 0.3f;
        private bool crowdMember, crowdFan, walkingHome;
        private CelebrityCrowdHazard crowd;
        private Transform crowdCenter;
        private Vector3 crowdHome;
        private float crowdPhase, crowdBaseMass, crowdMassMultiplier = 1f;
        public float BodyResistance { get; private set; } = 1f;

        // Only collision, tumble and get-up reactions are shared with sidewalk pedestrians.
        public bool IsCelebrity => crowdMember && !crowdFan;

        public void InitializeCrowd(PedestrianNetwork owner, int route, float along, int seed, Material material,
            Transform center, Vector3 spawnPosition, bool fan, float speedMultiplier, float resistance, float massMultiplier = 1f,
            CelebrityCrowdHazard gathering = null)
        {
            InitializeState(owner, route, along, seed, material);
            CreateModel(seed, !fan, fan);
            SetupAnger(fan ? NpcAnger.Kind.Fan : NpcAnger.Kind.Celebrity);
            crowd = gathering;
            crowdMember = true;
            crowdFan = fan;
            crowdCenter = center;
            crowdHome = spawnPosition;
            crowdPhase = (seed % 1000) * 0.01f;
            crowdBaseMass = body.mass;
            crowdMassMultiplier = Mathf.Max(0.1f, massMultiplier);
            speed *= speedMultiplier;
            BodyResistance = Mathf.Max(1f, resistance);
            TeleportCrowd(spawnPosition);
            SetCrowdWalking();
            lastModelPosition = transform.position;
        }

        public void SetCrowdCenter(Transform center) => crowdCenter = center;

        private void SetCrowdWalking()
        {
            if (!crowdFan) return;
            body.isKinematic = false;
            body.useGravity = true;
            body.mass = crowdBaseMass * crowdMassMultiplier;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.WakeUp();
        }

        private bool UpdateCrowdGoal()
        {
            if (!crowdFan || crowdCenter == null) return true;
            // Fans stay where they spawn or are pushed; they do not seek the celebrity.
            var current = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            var braking = Vector3.ClampMagnitude(-current / Time.fixedDeltaTime, crowdPushDeceleration);
            body.AddForce(braking, ForceMode.Acceleration);
            FaceCrowdCenter();
            return true;
        }

        private void TryCrowdStep(Vector3 step)
        {
            if (step.sqrMagnitude < 0.000001f || body.linearVelocity.y > 1f) return;
            var from = body.position;
            var next = from + step;
            float height = GroundHeight(next, from.y);
            float rise = height - from.y;
            if (rise <= 0.02f || rise > crowdStepHeight) return;
            // Step over a low kerb only. A person never cancels the forward force above.
            int count = Physics.CapsuleCastNonAlloc(from + Vector3.up * 0.65f, from + Vector3.up * 1.45f,
                0.28f, step.normalized, hits, step.magnitude + 0.02f, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].rigidbody == null && hits[i].normal.y < 0.7f) return;
            if (count < hits.Length) body.position = new Vector3(from.x, height + 0.01f, from.z);
        }

        private void TeleportCrowd(Vector3 position)
        {
            var facing = transform.rotation;
            if (crowdFan && crowdCenter != null)
            {
                var toward = Vector3.ProjectOnPlane(crowdCenter.position - position, Vector3.up);
                if (toward.sqrMagnitude > 0.001f) facing = Quaternion.LookRotation(toward);
            }
            // Set matching Transform/Rigidbody poses so transform synchronization cannot restore
            // the ordinary pedestrian's route position after a rotation update.
            body.interpolation = RigidbodyInterpolation.None;
            transform.SetPositionAndRotation(position, facing);
            body.position = position;
            body.rotation = facing;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        private void FaceCrowdCenter()
        {
            if (crowdCenter == null) return;
            var look = Vector3.ProjectOnPlane(crowdCenter.position - body.position, Vector3.up);
            if (look.sqrMagnitude < 0.001f) return;
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(look), turnSpeed * Time.fixedDeltaTime));
        }

        // A calmed celebrity walks back to the centre; a lasting block ends in a snap there (WalkBack).
        private void WalkHomeToCentre()
        {
            walkingHome = true;
            returnFeet = crowdHome;
            BeginWalk();
        }

        private void StandAtCentre()
        {
            returning = false;
            walkingHome = false;
            lying = false;
            ApplyPose(Quaternion.identity, BodyCenter);
        }

        // Get up where a fan lands, then resume crowd movement without returning to a sidewalk route.
        private void BeginCrowdReturn(bool snap)
        {
            if (snap && modelVisual != null) modelVisual.EndRagdoll(true);
            if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            SetWalking();
            if (snap) TeleportCrowd(crowdHome);
            else body.position = new Vector3(body.position.x, GroundHeight(body.position, body.position.y), body.position.z);
            returning = true;
            getUpStartedAt = Time.time;
            getUpFrom = pose;
            blocked = false;
        }
    }
}
