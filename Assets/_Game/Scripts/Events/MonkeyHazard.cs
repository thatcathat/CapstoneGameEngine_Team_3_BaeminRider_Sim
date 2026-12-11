using UnityEngine;

namespace DeliveryRider
{
    // The player remains a dynamic physics body throughout the carry, so traffic keeps its normal hit response.
    public sealed partial class MonkeyHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority, IWorldImpactReceiver
    {
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => phase != Phase.Sitting && phase != Phase.Spent;
        private enum Phase { Sitting, Jumping, Returning, Carrying, Spent }
        private const float ThrowScale = 0.6f;
        [SerializeField] private Transform model, leftArm, rightArm;
        [SerializeField] private MonkeyModelVisual modelVisual;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float detectionRadius = 10f;
        [SerializeField, Min(0.1f)] private float jumpSeconds = 0.7f;
        [SerializeField, Min(0.1f)] private float maximumJumpDistance = 10f;
        [SerializeField, Min(0f)] private float jumpHeight = 0.8f;
        [Tooltip("Lead the player's horizontal velocity by this fraction of the jump duration. Target stays fixed after takeoff.")]
        [SerializeField, Range(0f, 1f)] private float jumpPredictionShare = 0.85f;
        [SerializeField, Min(0f)] private float maximumPredictionDistance = 6f;
        [SerializeField, Min(0.1f)] private float returnSpeed = 3f;
        [SerializeField, Min(0.1f)] private float contactRadius = 0.4f;
        [SerializeField, Min(0.1f)] private float carrySeconds = 4f;
        [SerializeField, Min(0f)] private float throwSpeed = 18.8f;
        [SerializeField, Min(0f)] private float throwLift = 15.6f;
        [SerializeField, Min(0.1f)] private float respawnDistance = 40f;
        [SerializeField] private Vector2 turnInterval = new Vector2(0.35f, 0.8f);
        private DeliverySession session;
        private RoadNetwork ground;
        private RiderMotor rider;
        private CapsuleCollider riderShape;
        private HazardSlot slot;
        private Vector3 home, jumpStart, jumpTarget, heading;
        private Quaternion homeRotation;
        private Phase phase;
        private float elapsed, turnAt, carryEndsAt, carryDuration;
        // 먼저 치기 (growth tree): after a punch knocked it out of a leap, the monkey does not leap again before this.
        private float restUntil;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        public float ThrowSpeed => throwSpeed;
        public float ThrowLift => throwLift;
        internal float EscapeRemaining => phase == Phase.Carrying ? Mathf.Clamp01((carryEndsAt - Time.time) / carryDuration) : 0f;

        internal void ShortenCarry(float seconds)
        {
            if (phase != Phase.Carrying) return;
            carryEndsAt -= seconds;
            if (Time.time >= carryEndsAt) CompleteCarry();
        }

        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot) { session = owner; ground = roads; }
        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || model == null) { enabled = false; return; }
            riderShape = rider.GetComponent<CapsuleCollider>();
            slot = GetComponent<HazardSlot>();
            home = transform.position;
            homeRotation = transform.rotation;
            Pose(false);
            fx = modelVisual != null ? IncidentFx.For(this) : null;
            if (fx != null) footfalls = new Footfalls(modelVisual.transform, "LeftFoot", "RightFoot");
        }
        private void OnEnable()
        {
            if (rider == null) return;
            rider.ReactionChanged += OnReaction;
            rider.SafePositionRestored += OnSafeReturn;
        }
        private void OnDisable()
        {
            if (rider == null) return;
            rider.ReactionChanged -= OnReaction;
            rider.SafePositionRestored -= OnSafeReturn;
            rider.EndMonkeyCarry(this);
        }
        private void OnReaction(RiderReactionState state)
        {
            if (phase != Phase.Carrying || state == RiderReactionState.Normal) return;
            ShowVanish(transform.position);
            Finish();
        }
        private void OnSafeReturn() { if (phase == Phase.Carrying) Finish(); }
        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private Vector3 Ground(Vector3 point) => ground != null ? ground.OnGround(point, 0f) : new Vector3(point.x, home.y, point.z);

        private void Update()
        {
            if (modelVisual == null || session == null || phase == Phase.Spent) return;
            modelVisual.SetPaused(session.IsPaused || session.IsMapOpen || session.IsSettled);
            if (!simulation.VisualStep(session, transform.position, ((ISimulationPriority)this).RequiresFullSimulation, out _)) return;
            switch (phase)
            {
                case Phase.Sitting: modelVisual.SetMotion(MonkeyModelVisual.Motion.Idle); break;
                case Phase.Jumping: modelVisual.SetMotion(MonkeyModelVisual.Motion.Jump, elapsed / Mathf.Max(.01f, jumpSeconds)); break;
                case Phase.Returning: modelVisual.SetMotion(MonkeyModelVisual.Motion.Walk, 0f, Mathf.Clamp(returnSpeed / 3f, .5f, 1.8f)); break;
                case Phase.Carrying: modelVisual.SetMotion(MonkeyModelVisual.Motion.Carry); break;
            }
        }
        private WetMudHazard.GroundMotion mudMotion;
        private readonly GroundEvacuation evacuation = new GroundEvacuation();
        private float hitStaggerUntil;
        bool IWorldImpactReceiver.TryImpact(in WorldImpact impact)
        {
            if (session == null || session.IsPaused || session.IsSettled || phase == Phase.Spent
                || phase == Phase.Jumping || Time.time < hitStaggerUntil) return false;
            if (phase == Phase.Carrying) rider.EndMonkeyCarry(this);
            phase = Phase.Returning;
            hitStaggerUntil = Time.time + 0.35f;
            return true;
        }

        private void FixedUpdate()
        {
            if (rider == null) return;
            if (session.IsSettled || session.IsMapOpen)
            {
                if (phase == Phase.Carrying) Finish();
                return;
            }
            if (session.IsPaused) return;
            if (!((ISimulationPriority)this).RequiresFullSimulation && !simulation.IsNear(session, transform.position)) return;
            float dt = Time.fixedDeltaTime;
            if (Time.time < hitStaggerUntil) return;
            if (phase == Phase.Carrying && DisasterDanger.IsUrgent(rider.transform.position))
            { rider.EndMonkeyCarry(this); CompleteCarry(); return; }
            if ((phase == Phase.Sitting || phase == Phase.Returning)
                && evacuation.TryMove(this, session, transform.position, home, 12f, out var refuge, out _))
            {
                phase = Phase.Returning;
                var retreat = Vector3.ClampMagnitude(Flat(refuge - transform.position), returnSpeed * mudMotion.AtFeet(transform.position, dt) * dt);
                if (!Blocked(transform.position + Vector3.up * 0.65f, retreat)) transform.position = Ground(transform.position + retreat);
                if (retreat.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(retreat);
                return;
            }
            switch (phase)
            {
                case Phase.Sitting:
                    if ((slot == null || slot.StrikeAllowed) && !rider.IsRecovering && !rider.IsMonkeyCarried && Time.time >= restUntil
                        && Flat(rider.transform.position - home).sqrMagnitude <= detectionRadius * detectionRadius
                        && Mathf.Abs(rider.transform.position.y - home.y) < 3f)
                    {
                        jumpStart = transform.position;
                        var lead = Vector3.ClampMagnitude(Flat(rider.Velocity) * (jumpSeconds * jumpPredictionShare), maximumPredictionDistance);
                        var aim = Ground(rider.transform.position + lead);
                        heading = Flat(aim - jumpStart).normalized;
                        if (heading.sqrMagnitude < 0.0001f) heading = Flat(transform.forward).normalized;
                        jumpTarget = ClipJumpTarget(Ground(jumpStart + heading * maximumJumpDistance));
                        if (heading.sqrMagnitude > 0f) transform.rotation = Quaternion.LookRotation(heading);
                        elapsed = 0f; phase = Phase.Jumping; Pose(true); AudioManager.Instance?.PlaySFX3D("monkey_jump", transform.position);
                    }
                    break;
                case Phase.Jumping:
                    elapsed += dt;
                    float t = Mathf.Clamp01(elapsed / jumpSeconds);
                    var before = transform.position;
                    var next = Vector3.Lerp(jumpStart, jumpTarget, t) + Vector3.up * (4f * jumpHeight * t * (1f - t));
                    if (Blocked(before + Vector3.up * 0.65f, next - before))
                    { phase = Phase.Returning; transform.position = Ground(before); break; }
                    // Substeps compare against the actual player capsule, including its height when jumping.
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(before, next) / (contactRadius * 0.5f)));
                    for (int i = 1; i <= steps; i++)
                    {
                        var center = Vector3.Lerp(before, next, (float)i / steps) + Vector3.up * 0.65f;
                        if (riderShape != null && (riderShape.ClosestPoint(center) - center).sqrMagnitude <= contactRadius * contactRadius
                            && rider.TryBeginMonkeyCarry(this, heading, carrySeconds))
                        {
                            phase = Phase.Carrying;
                            carryDuration = Mathf.Max(0.1f, carrySeconds);
                            carryEndsAt = Time.time + carryDuration;
                            elapsed = turnAt = 0f;
                            Pose(true);
                            AudioManager.Instance?.PlaySFX("monkey_grab");
                            return;
                        }
                    }
                    transform.position = next;
                    if (t >= 1f) phase = Phase.Returning;
                    break;
                case Phase.Returning:
                    var delta = Flat(home - transform.position);
                    var step = delta.normalized * Mathf.Min(delta.magnitude, returnSpeed * mudMotion.AtFeet(transform.position, dt) * dt);
                    if (!Blocked(transform.position + Vector3.up * 0.65f, step)) transform.position = Ground(transform.position + step);
                    if (delta.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(delta);
                    if (delta.sqrMagnitude <= 0.01f) ResetHome();
                    break;
                case Phase.Carrying:
                    if (Time.time >= carryEndsAt) { CompleteCarry(); break; }
                    elapsed += dt;
                    if (elapsed >= turnAt)
                    {
                        heading = Quaternion.Euler(0f, Random.Range(-120f, 120f), 0f) * heading;
                        if (heading.sqrMagnitude < 0.01f) heading = rider.transform.forward;
                        turnAt = elapsed + Random.Range(Mathf.Max(0.1f, turnInterval.x), Mathf.Max(turnInterval.x, turnInterval.y));
                    }
                    if (Blocked(rider.transform.position, heading * 1.5f)) heading = Quaternion.Euler(0f, 110f, 0f) * heading;
                    if (!rider.SteerMonkeyCarry(this, heading)) CompleteCarry();
                    break;
                case Phase.Spent:
                    if ((rider.transform.position - home).sqrMagnitude >= respawnDistance * respawnDistance) ResetHome();
                    break;
            }
        }
        // 먼저 치기 (growth tree): the rider's punch stops a leap before the grab; the monkey drops, walks home and rests.
        public bool TryFistKnock(float restSeconds)
        {
            if (phase != Phase.Jumping) return false;
            phase = Phase.Returning;
            transform.position = Ground(transform.position);
            restUntil = Time.time + restSeconds;
            return true;
        }
        private bool Blocked(Vector3 origin, Vector3 step)
        {
            if (step.sqrMagnitude < 0.000001f) return false;
            int count = Physics.SphereCastNonAlloc(origin, 0.25f, step.normalized, hits, step.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                // Dynamic actors must still be able to collide with the carried player.
                if (hit.collider.attachedRigidbody != null || hit.normal.y > 0.6f) continue;
                return true;
            }
            return count == hits.Length;
        }
        private Vector3 ClipJumpTarget(Vector3 target)
        {
            // Keep a ground-level route home, rather than jumping over a wall the monkey cannot walk back across.
            var delta = target - home;
            float distance = delta.magnitude;
            if (distance < 0.001f) return target;
            int count = Physics.SphereCastNonAlloc(home + Vector3.up * 0.65f, 0.25f, delta / distance,
                hits, distance, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float reach = distance;
            for (int i = 0; i < count; i++)
                if (hits[i].collider.attachedRigidbody == null && hits[i].normal.y <= 0.6f)
                    reach = Mathf.Min(reach, Mathf.Max(0f, hits[i].distance - 0.1f));
            if (count == hits.Length) reach = 0f;
            return Ground(home + delta / distance * reach);
        }
        private void FollowRider()
        {
            if (phase != Phase.Carrying || rider == null) return;
            if (Time.time >= carryEndsAt || !rider.IsMonkeyCarried) { CompleteCarry(); return; }
            var feet = rider.transform.position;
            if (riderShape != null) feet.y = riderShape.bounds.min.y;
            transform.SetPositionAndRotation(feet - rider.transform.forward * 0.55f, rider.transform.rotation);
        }
        private void Pose(bool standing)
        {
            if (modelVisual != null) { model.localPosition = Vector3.zero; return; }
            model.localPosition = standing ? Vector3.up * 0.25f : Vector3.zero;
            if (leftArm != null) leftArm.localRotation = Quaternion.Euler(standing ? -65f : 15f, 0f, -15f);
            if (rightArm != null) rightArm.localRotation = Quaternion.Euler(standing ? -65f : 15f, 0f, 15f);
        }
        private void CompleteCarry()
        {
            bool reachedDeadline = Time.time >= carryEndsAt && !session.IsMapOpen && !session.IsSettled
                && rider.ReactionState == RiderReactionState.Normal;
            var droppedAt = transform.position;
            Finish();
            if (!reachedDeadline) return;
            ShowVanish(droppedAt);
            slot?.CompleteEncounter();
            var direction = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            // 역이용 (growth tree) turns the throw toward the held keys.
            if (rider.TryHazardCrash(this, rider.AimThrow((direction * throwSpeed + Vector3.up * throwLift) * ThrowScale), 0.8f))
                AudioManager.Instance?.PlaySFX("rider_throw");
        }

        private void Finish()
        {
            rider.EndMonkeyCarry(this);
            model.gameObject.SetActive(false);
            transform.SetPositionAndRotation(home, homeRotation);
            phase = Phase.Spent;
        }
        private void ResetHome()
        {
            transform.SetPositionAndRotation(home, homeRotation);
            model.gameObject.SetActive(true);
            Pose(false); phase = Phase.Sitting;
        }
    }
}
