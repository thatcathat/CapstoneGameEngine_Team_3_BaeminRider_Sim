using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class TrafficPedestrian
    {
        [SerializeField, Min(0.1f)] private float crowdPushDeceleration = 4f;
        [SerializeField, Min(0f)] private float crowdStepHeight = 0.3f;
        private bool crowdMember, crowdFan, walkingHome, arriving, passedEntrance;
        private Vector3 arrivalExit, arrivalGoal;
        private float arriveUntil;
        private CelebrityCrowdHazard crowd;
        private Transform crowdCenter;
        private Vector3 crowdHome;
        private float crowdPhase, crowdBaseMass, crowdMassMultiplier = 1f;
        private Vector3 entranceOrigin, entranceLead, entranceRest;
        private Quaternion entranceRotation;
        private float entranceFirstLeg, entranceLength, entranceDistance;
        public float BodyResistance { get; private set; } = 1f;

        // Only collision, tumble and get-up reactions are shared with sidewalk pedestrians.
        public bool IsCelebrity => crowdMember && !crowdFan;
        internal bool IsCrowdArriving => arriving;
        internal bool IsCelebrityEntering => entranceLength > .01f;
        internal bool IsCelebrityHere => crowd != null && crowd.HasCelebrity;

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

        internal void BeginCelebrityEntrance(Vector3 origin, Vector3 lead)
        {
            if (modelVisual == null || activeModel == null) return;
            var model = activeModel.transform;
            entranceOrigin = origin;
            entranceLead = lead;
            entranceRest = model.localPosition;
            entranceRotation = model.localRotation;
            entranceFirstLeg = Vector3.Distance(origin, lead);
            entranceLength = entranceFirstLeg + Vector3.Distance(lead, transform.position);
            entranceDistance = 0f;
            UpdateCelebrityEntrance(0f, false);
        }

        private float UpdateCelebrityEntrance(float delta, bool interrupted)
        {
            if (entranceLength <= .01f) return 0f;
            var model = activeModel.transform;
            float pace = Mathf.Clamp(entranceLength / 2.2f, 1.9f, 6f);
            entranceDistance += pace * delta;
            if (interrupted || entranceDistance >= entranceLength)
            {
                model.SetLocalPositionAndRotation(entranceRest, entranceRotation);
                entranceLength = 0f;
                return 0f;
            }

            bool firstLeg = entranceDistance < entranceFirstLeg;
            var from = firstLeg ? entranceOrigin : entranceLead;
            var to = firstLeg ? entranceLead : transform.position;
            float leg = firstLeg ? entranceFirstLeg : entranceLength - entranceFirstLeg;
            float along = firstLeg ? entranceDistance : entranceDistance - entranceFirstLeg;
            var feet = Vector3.Lerp(from, to, along / Mathf.Max(.01f, leg));
            var facing = Vector3.ProjectOnPlane(to - from, Vector3.up).normalized;
            model.position = feet + transform.rotation * entranceRest;
            if (facing.sqrMagnitude > .01f)
            {
                var rotation = Quaternion.LookRotation(facing) * entranceRotation;
                rotation = Quaternion.Slerp(rotation, model.parent.rotation * entranceRotation,
                    Mathf.Clamp01(1f - (entranceLength - entranceDistance)));
                if (entranceDistance <= .001f) model.rotation = rotation;
                else model.rotation = Quaternion.RotateTowards(model.rotation, rotation, 650f * delta);
            }
            return pace;
        }

        internal Transform DetachDispersingVisual(Transform parent, out CharacterModelVisual model)
        {
            model = null;
            if (visual == null || modelVisual == null || flying || modelVisual.IsRagdollActive) return null;
            visualSimulation?.WakeForInteraction();
            UpdateCelebrityEntrance(0f, true);
            model = modelVisual;
            model.EndRagdoll(true);
            model.SetReaction(false);
            model.SetFightPose(false, 0f);
            model.SetAnger(false, Color.clear, Color.clear, 0f);
            model.SetPaused(false);
            var departing = visual;
            departing.SetParent(parent, true);
            foreach (var collider in departing.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            visual = null;
            modelVisual = null;
            if (emotion != null) emotion.SetModel(null);
            return departing;
        }

        public void BeginCrowdArrival(Vector3 exit, Vector3 goal)
        {
            if (!crowdFan) return;
            arrivalExit = exit;
            arrivalGoal = crowdHome = goal;
            passedEntrance = false;
            arriving = true;
            arriveUntil = Time.time + 10f;
            crowd?.RefreshArrivalCollisions(this);
            var direction = Vector3.ProjectOnPlane(exit - body.position, Vector3.up);
            if (direction.sqrMagnitude > .01f)
            {
                // Start with the approach orientation and velocity, never a stationary pose facing the celebrity.
                var rotation = Quaternion.LookRotation(direction);
                transform.rotation = body.rotation = rotation;
                body.linearVelocity = direction.normalized * Mathf.Min(2.5f, speed);
            }
        }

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
            if (arriving && AdvanceCrowdArrival()) return true;
            // Once they arrive, fans keep their place even when pushed; they do not seek the celebrity.
            var current = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            var braking = Vector3.ClampMagnitude(-current / Time.fixedDeltaTime, crowdPushDeceleration);
            body.AddForce(braking, ForceMode.Acceleration);
            FaceCrowdCenter();
            return true;
        }

        private bool AdvanceCrowdArrival()
        {
            if (Time.time >= arriveUntil)
            {
                EndCrowdArrival();
                return false;
            }
            var delta = Vector3.ProjectOnPlane((passedEntrance ? arrivalGoal : arrivalExit) - body.position, Vector3.up);
            if (!passedEntrance && delta.sqrMagnitude < .42f * .42f)
            {
                passedEntrance = true;
                delta = Vector3.ProjectOnPlane(arrivalGoal - body.position, Vector3.up);
            }
            if (passedEntrance && delta.sqrMagnitude <= .19f * .19f)
            {
                EndCrowdArrival();
                return false;
            }

            var direction = delta.normalized;
            // Brake before each waypoint. A minimum run speed would overshoot the tight
            // exit repeatedly and make fans time out shoulder to shoulder at the building.
            float magnitude = Mathf.Min(speed, Mathf.Sqrt(18f * delta.magnitude), delta.magnitude * 5f);
            var horizontal = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            var desired = direction * magnitude;
            if (passedEntrance && crowd != null && delta.sqrMagnitude > .16f)
                desired += crowd.ArrivalSeparation(this, body.position);
            body.AddForce(Vector3.ClampMagnitude((desired - horizontal) / Time.fixedDeltaTime, 22f), ForceMode.Acceleration);
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), turnSpeed * Time.fixedDeltaTime));
            TryCrowdStep(desired * Time.fixedDeltaTime);
            return true;
        }

        private void EndCrowdArrival()
        {
            if (!arriving) return;
            arriving = false;
            crowd?.RefreshArrivalCollisions(this);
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
            EndCrowdArrival();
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
