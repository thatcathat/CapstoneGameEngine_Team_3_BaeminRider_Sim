using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class BoxerCatHazard : MonoBehaviour, IPlacedHazard, IPunchable, IWorldImpactReceiver, ISimulationPriority
    {
        private const float WanderRadius = 3f;
        private const float WanderArrivalDistance = 0.08f;
        private const float WanderRetryDelay = 0.5f;
        private const int WanderTargetAttempts = 8;
        private const float ObstacleClearance = 0.05f;
        private SimulationUpdateGate simulation;
        private float simulationStep;
        bool ISimulationPriority.RequiresFullSimulation => phase != Phase.Wander && phase != Phase.Rest;
        private enum Phase { Wander, Rise, Approach, Circle, KeepDistance, AttackApproach, Windup, Strike, Recover, Interrupted, Rest }
        [SerializeField] private Transform torso, head, leftHand, rightHand;
        [SerializeField] private CharacterModelVisual modelVisual;
        [SerializeField] private AnimalModelVisual restModel;
        private Vector3 boxerScale = Vector3.one;
        [SerializeField] private GameObject[] gloves;
        [SerializeField] private float detectionRadius = 5f, leash = 20f, attackRange = 1.3f;
        [SerializeField, Min(0.1f)] private float attackStartDistance = 1f;
        [SerializeField, Min(0f)] private float chaseSpeed = 4.5f, circleSpeed = 3f, attackApproachSpeed = 15.3f, retreatSpeed = 3.6f;
        [SerializeField] private Vector2 attackDelay = new Vector2(0.6f, 1.8f);
        [SerializeField] private float windup = 0.45f, strikeDuration = 0.15f, recovery = 0.8f;
        [Tooltip("The punch throws the rider this fast forward and up (the HTML cat boxer's jab, flight C).")]
        [SerializeField, Min(0f)] private float strikeForward = 11f, strikeUp = 5.5f;
        [SerializeField] private float spacingDistance = 1.7f, spacingTolerance = 0.35f;
        [SerializeField, Min(0.1f)] private float acceleration = 18f, deceleration = 24f;
        [SerializeField] private Vector2 directionChangeSeconds = new Vector2(2f, 4f);
        [SerializeField, Min(0.1f)] private float obstacleTurnCooldown = 0.8f;
        private Vector3 moveVelocity;
        private float directionTimer, obstacleTurnTimer;
        [SerializeField] private float hopHeight = 0.12f, hopFrequency = 2.2f;
        private Transform visuals;
        private float hopTime;
        private DeliverySession session;
        private RoadNetwork ground;
        private RiderMotor rider;
        private Vector3 home, strikeDirection;
        private Vector3? wanderTarget;
        private Phase phase;
        private float timer, wait = -1f, wanderTime, orbitSign, recoveryGrace;
        private int hits, hand;
        private bool struck;
        private readonly RaycastHit[] obstacles = new RaycastHit[32];
        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot) { session = owner; ground = roads; }
        private void Awake()
        {
            home = transform.position;
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null) { enabled = false; return; }
            orbitSign = Random.value < 0.5f ? -1f : 1f;
            ScheduleDirectionChange();
            // Lift the whole visible cat together without moving its ground navigation or hit collider.
            visuals = new GameObject("BoxerFootwork").transform;
            visuals.SetParent(transform, false);
            while (transform.childCount > 1)
            {
                var child = transform.GetChild(0);
                if (child == visuals) child = transform.GetChild(1);
                child.SetParent(visuals, false);
            }
            Pose(0f);
            if (modelVisual != null) boxerScale = modelVisual.Root.transform.localScale;
            PrepareVisual();
            RefreshModel();
        }
        private void OnEnable() { if (rider != null) rider.SafePositionRestored += ResetCat; }
        private void OnDisable()
        {
            if (rider != null) rider.SafePositionRestored -= ResetCat;
            trafficContactAt.Clear();
        }
        private void Update()
        {
            if (session != null && !simulation.VisualStep(session, transform.position, ((ISimulationPriority)this).RequiresFullSimulation, out _)) return;
            RefreshModel();
            if (modelVisual == null || session == null || !modelVisual.Root.activeInHierarchy) return;
            modelVisual.SetPaused(session.IsPaused || session.IsSettled);
            if (session.IsPaused || session.IsSettled) return;
            if (phase == Phase.Windup)
                modelVisual.SetAttackProgress(0.42f * (1f - Mathf.Clamp01(timer / Mathf.Max(0.01f, windup))));
            else if (phase == Phase.Strike)
                modelVisual.SetAttackProgress(Mathf.Lerp(0.42f, 0.67f, 1f - Mathf.Clamp01(timer / Mathf.Max(0.01f, strikeDuration))));
            else if (phase == Phase.Recover)
                modelVisual.SetAttackProgress(Mathf.Lerp(0.67f, 1f, 1f - Mathf.Clamp01(timer / Mathf.Max(0.01f, recovery))));
            else modelVisual.SetLocomotion(phase == Phase.Rest || phase == Phase.Rise ? 0f : moveVelocity.magnitude);
        }
        private void RefreshModel()
        {
            restModel?.SetMovementSpeed(phase == Phase.Wander ? moveVelocity.magnitude : 0f);
            if (restModel == null || modelVisual == null) return;
            float rise = phase == Phase.Rise ? 1f - Mathf.Clamp01(timer / 0.8f) : 1f;
            bool ordinary = phase == Phase.Wander || phase == Phase.Rest || phase == Phase.Rise && rise < 0.5f;
            var boxer = modelVisual.Root;
            if (restModel.gameObject.activeSelf != ordinary) restModel.gameObject.SetActive(ordinary);
            if (boxer.activeSelf == ordinary) boxer.SetActive(!ordinary);
            boxer.transform.localScale = boxerScale * (phase == Phase.Rise ? BoxerScale(rise) : 1f);
        }
        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private void ResetCat()
        {
            ShowReturn();
            if (phase != Phase.Wander && phase != Phase.Rest) GetComponent<HazardSlot>()?.CompleteEncounter();
            phase = Phase.Rest; timer = 10f; wait = -1f; hits = 0;
            hopTime = 0f;
            trafficContactAt.Clear();
            moveVelocity = Vector3.zero;
            wanderTarget = null;
            wanderTime = 0f;
            ScheduleDirectionChange();
            obstacleTurnTimer = 0f;
            if (visuals != null) visuals.localPosition = Vector3.zero;
            transform.position = home; Pose(0f);
        }
        public bool ReceivePunch(Vector3 direction)
        {
            if (session == null || session.IsPaused || session.IsSettled || phase == Phase.Wander || phase == Phase.Rest) return false;
            int punchRank = session.Growth.Rank(GrowthNode.PowerPunch);
            int requiredHits = punchRank >= GrowthTree.Info(GrowthNode.PowerPunch).MaxRank ? 1 : 2;
            hits++;
            bool knockedOut = hits >= requiredHits;
            AudioManager.Instance?.PlaySFX3D(knockedOut ? "cat_ko" : "cat_hit", transform.position);
            if (knockedOut)
            {
                knockedOutAt = Time.time;
                ResetCat();
            }
            else if (phase is Phase.AttackApproach or Phase.Windup or Phase.Strike)
            {
                phase = Phase.Interrupted;
                timer = recovery;
                wait = -1f;
                moveVelocity = Vector3.zero;
            }
            return true;
        }
        private bool Clear(Vector3 direction, float distance, bool includeZoneBarriers = false)
        {
            int mask = includeZoneBarriers ? Physics.AllLayers : HazardPhysics.Everything;
            int count = Physics.SphereCastNonAlloc(transform.position + Vector3.up * 0.65f, 0.25f, direction, obstacles, distance, mask, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var t = obstacles[i].transform;
                if (t.IsChildOf(transform) || t.IsChildOf(rider.transform)) continue;
                return false;
            }
            return true;
        }
        private Vector3? PickWanderTarget()
        {
            for (int i = 0; i < WanderTargetAttempts; i++)
            {
                var offset = Random.insideUnitCircle * WanderRadius;
                var candidate = home + new Vector3(offset.x, 0f, offset.y);
                var delta = Flat(candidate - transform.position);
                float distance = delta.magnitude;
                if (distance > WanderArrivalDistance && Clear(delta / distance, distance + ObstacleClearance, includeZoneBarriers: true))
                    return candidate;
            }
            return null;
        }
        private void TickWander(float dt)
        {
            wanderTime -= dt;
            if (wanderTime <= 0f)
            {
                moveVelocity = Vector3.zero;
                wanderTarget = PickWanderTarget();
                wanderTime = wanderTarget.HasValue ? Random.Range(2f, 4f) : WanderRetryDelay;
            }
            if (wanderTarget is not Vector3 target || Flat(target - transform.position).sqrMagnitude <= WanderArrivalDistance * WanderArrivalDistance)
            {
                moveVelocity = Vector3.zero;
                return;
            }
            if (Move(target, 1f, false, wandering: true)) return;
            wanderTarget = null;
            wanderTime = WanderRetryDelay;
        }
        private bool Move(Vector3 target, float speed, bool orbit, bool wandering = false, float maxStep = float.PositiveInfinity)
        {
            var delta = Flat(target - transform.position);
            var direction = delta.normalized;
            // Slow near the destination; velocity interpolation also brakes before reversing direction.
            float desiredSpeed = Mathf.Min(speed, Mathf.Sqrt(2f * deceleration * delta.magnitude));
            var desiredVelocity = direction * (desiredSpeed * mudMotion.AtFeet(transform.position, simulationStep));
            bool braking = desiredVelocity.sqrMagnitude < moveVelocity.sqrMagnitude || Vector3.Dot(desiredVelocity, moveVelocity) < 0f;
            moveVelocity = Vector3.MoveTowards(moveVelocity, desiredVelocity, (braking ? deceleration : acceleration) * simulationStep);
            float step = Mathf.Min(moveVelocity.magnitude * simulationStep, maxStep);
            if (wandering) step = Mathf.Min(step, delta.magnitude);
            if (step < 0.00001f) return true;
            var travelDirection = moveVelocity.normalized;
            if (!Clear(travelDirection, step + ObstacleClearance, includeZoneBarriers: wandering))
            {
                // A collision stops travel immediately, but only one direction reversal is allowed per cooldown.
                moveVelocity = Vector3.zero;
                if (orbit && obstacleTurnTimer <= 0f)
                {
                    ReverseDirection();
                    obstacleTurnTimer = obstacleTurnCooldown;
                }
                return false;
            }
            var next = transform.position + travelDirection * step;
            transform.position = ground != null ? ground.OnGround(next, 0f) : next;
            if (!orbit) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(travelDirection), 1f - Mathf.Exp(-10f * simulationStep));
            return true;
        }
        private void ScheduleDirectionChange() => directionTimer = Random.Range(Mathf.Max(0.1f, directionChangeSeconds.x), Mathf.Max(directionChangeSeconds.x, directionChangeSeconds.y));
        private void ReverseDirection()
        {
            orbitSign = -orbitSign;
            ScheduleDirectionChange();
        }
        private WetMudHazard.GroundMotion mudMotion;
        private readonly GroundEvacuation evacuation = new GroundEvacuation();
        private float hitStaggerUntil;
        private Vector3 hitPush;
        private readonly Dictionary<TrafficCar, float> trafficContactAt = new Dictionary<TrafficCar, float>();
        private readonly List<TrafficCar> expiredTrafficContacts = new List<TrafficCar>();
        private float nextTrafficContactCleanup;

        private bool BeginTrafficContact(TrafficCar car)
        {
            float now = Time.time;
            // The car's front sweep reports every simulation step. Account for the
            // slower steps far from the player before treating a gap as separation.
            float gap = Mathf.Max(0.12f, session.DistanceSimulation.Interval + Time.fixedDeltaTime * 2f);
            bool continuing = trafficContactAt.TryGetValue(car, out var previous) && now - previous <= gap;
            trafficContactAt[car] = now; // even rejected contacts keep the same contact alive
            if (now >= nextTrafficContactCleanup)
            {
                nextTrafficContactCleanup = now + 2f;
                expiredTrafficContacts.Clear();
                foreach (var contact in trafficContactAt)
                    if (contact.Key == null || now - contact.Value > gap) expiredTrafficContacts.Add(contact.Key);
                foreach (var expired in expiredTrafficContacts) trafficContactAt.Remove(expired);
                expiredTrafficContacts.Clear();
            }
            return !continuing;
        }

        bool IWorldImpactReceiver.TryImpact(in WorldImpact impact)
        {
            if (session == null || session.IsPaused || session.IsSettled || phase == Phase.Rest) return false;
            if (impact.Kind == ImpactKind.Traffic && impact.Source is TrafficCar car && !BeginTrafficContact(car)) return false;
            hitStaggerUntil = Time.time + 0.4f;
            hitPush = Flat(impact.Velocity).normalized * 2.4f;
            if (phase != Phase.Wander) { phase = Phase.Recover; timer = 0.4f; }
            return true;
        }

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused) return;
            if (session.IsSettled) { if (phase != Phase.Rest) ResetCat(); return; }
            if (!simulation.FixedStep(session, transform.position, ((ISimulationPriority)this).RequiresFullSimulation, out float dt)) return;
            simulationStep = dt;
            if (Time.time < hitStaggerUntil)
            {
                wanderTarget = null;
                wanderTime = 0f;
                Move(transform.position + hitPush, hitPush.magnitude, false);
                return;
            }
            if (phase != Phase.Rest && evacuation.TryMove(this, session, transform.position, home, leash, out var refuge, out bool fleeing))
            {
                if (fleeing) { phase = Phase.Wander; wait = -1f; Pose(0f); }
                wanderTarget = null;
                wanderTime = 0f;
                Move(refuge, 3f, false);
                return;
            }
            var toward = Flat(rider.transform.position - transform.position);
            float distance = toward.magnitude;
            timer -= dt;
            obstacleTurnTimer = Mathf.Max(0f, obstacleTurnTimer - dt);
            if (phase == Phase.Rest)
            {
                if (timer <= 0f && Flat(rider.transform.position - home).magnitude > 8f) phase = Phase.Wander;
                return;
            }
            if (phase == Phase.Wander)
            {
                TickWander(dt);
                if (distance <= detectionRadius && Clear(toward.normalized, distance)) { phase = Phase.Rise; timer = 0.8f; AudioManager.Instance?.PlaySFX3D("cat_ready", transform.position); }
                return;
            }
            if (Flat(transform.position - home).magnitude >= leash) { ResetCat(); return; }
            if (toward.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(toward);
            if (phase == Phase.Rise) { Move(transform.position, 0f, true); Pose(1f - Mathf.Clamp01(timer / 0.8f)); if (timer <= 0f) phase = SelectFootwork(distance); return; }
            Pose(1f);
            hopTime += dt;
            bool footwork = phase == Phase.Circle || phase == Phase.KeepDistance || phase == Phase.Approach || phase == Phase.AttackApproach || phase == Phase.Recover;
            directionTimer -= dt;
            if (directionTimer <= 0f && obstacleTurnTimer <= 0f) ReverseDirection();
            if (!footwork) Move(transform.position, 0f, true);
            visuals.localPosition = footwork ? Vector3.up * (Mathf.Abs(Mathf.Sin(hopTime * Mathf.PI * hopFrequency)) * hopHeight) : Vector3.zero;
            if (rider.IsRecovering) recoveryGrace = 1f; else recoveryGrace = Mathf.Max(0f, recoveryGrace - dt);
            if (phase == Phase.Approach || phase == Phase.Circle || phase == Phase.KeepDistance)
            {
                phase = SelectFootwork(distance);
                TickFootwork(distance, toward);
                // Keep one random deadline across spacing corrections; draw again after each attack.
                if (recoveryGrace > 0f) { wait = -1f; return; }
                if (wait < 0f) wait = Random.Range(attackDelay.x, attackDelay.y);
                if (phase != Phase.Approach) wait -= dt;
                if (wait <= 0f) { phase = Phase.AttackApproach; wait = -1f; }
            }
            else if (phase == Phase.AttackApproach)
            {
                if (recoveryGrace > 0f) { phase = SelectFootwork(distance); return; }
                float startDistance = Mathf.Min(attackStartDistance, attackRange);
                if (distance > startDistance)
                {
                    var direction = toward.normalized;
                    moveVelocity = direction * Mathf.Max(0f, Vector3.Dot(moveVelocity, direction));
                    if (!Move(rider.transform.position, attackApproachSpeed, false, maxStep: distance))
                    {
                        phase = SelectFootwork(distance);
                        return;
                    }
                    if (Flat(rider.transform.position - transform.position).magnitude > startDistance) return;
                }
                moveVelocity = Vector3.zero;
                phase = Phase.Windup;
                timer = windup;
                AudioManager.Instance?.PlaySFX3D("cat_warning", transform.position);
            }
            else if (phase == Phase.Windup && timer <= 0f)
            { phase = Phase.Strike; timer = strikeDuration; struck = false; strikeDirection = toward.normalized; }
            else if (phase == Phase.Strike)
            {
                var fist = hand == 0 ? leftHand : rightHand;
                if (modelVisual == null) fist.localPosition += Vector3.forward * 0.6f;
                if (!struck && distance <= attackRange && Mathf.Abs(rider.transform.position.y - transform.position.y) < 2f && recoveryGrace <= 0f && Vector3.Dot(strikeDirection, toward.normalized) > 0.6f && Clear(toward.normalized, distance))
                { struck = true; if (rider.TryHazardCrash(this, strikeDirection * strikeForward + Vector3.up * strikeUp, 0.6f)) { ShowHit(strikeDirection); AudioManager.Instance?.PlaySFX("cat_punch"); } }
                if (timer <= 0f) { phase = Phase.Recover; timer = recovery; hand = 1 - hand; }
            }
            else if (phase == Phase.Recover)
            {
                TickFootwork(distance, toward);
                if (timer <= 0f) phase = SelectFootwork(distance);
            }
            else if (phase == Phase.Interrupted && timer <= 0f) phase = SelectFootwork(distance);
        }
        private Phase SelectFootwork(float distance)
        {
            // Hysteresis lets a correction finish at the desired radius before orbiting again.
            // Movement stops within 1 mm; use a wider arrival band so float rounding cannot
            // strand Approach at e.g. 1.700001 m and freeze the attack countdown forever.
            float arrivalTolerance = Mathf.Max(0.01f, spacingTolerance * 0.25f);
            if (phase == Phase.KeepDistance && distance < spacingDistance - arrivalTolerance) return Phase.KeepDistance;
            if (phase == Phase.Approach && distance > spacingDistance + arrivalTolerance) return Phase.Approach;
            if (distance < spacingDistance - spacingTolerance) return Phase.KeepDistance;
            if (distance > spacingDistance + spacingTolerance) return Phase.Approach;
            return Phase.Circle;
        }
        private void TickFootwork(float distance, Vector3 toward)
        {
            var radial = distance > 0.001f ? -toward.normalized : -transform.forward;
            var movement = phase == Phase.Recover ? SelectFootwork(distance) : phase;
            switch (movement)
            {
                case Phase.Approach:
                    Move(rider.transform.position + radial * spacingDistance, chaseSpeed, true);
                    break;
                case Phase.KeepDistance:
                    Move(rider.transform.position + radial * spacingDistance, retreatSpeed, true);
                    break;
                case Phase.Circle:
                    // Preserve the current radius inside the band rather than pulling toward an exact orbit.
                    float radius = Mathf.Clamp(distance, spacingDistance - spacingTolerance, spacingDistance + spacingTolerance);
                    float angle = 25f * orbitSign;
                    var target = rider.transform.position + Quaternion.AngleAxis(angle, Vector3.up) * radial * radius;
                    Move(target, circleSpeed, true);
                    break;
            }
        }
        private void Pose(float upright)
        {
            if (modelVisual != null) return;
            torso.localPosition = Vector3.Lerp(new Vector3(0, 0.45f, 0), new Vector3(0, 0.75f, 0), upright);
            torso.localRotation = Quaternion.Euler(Mathf.Lerp(90f, 0f, upright), 0, 0);
            head.localPosition = Vector3.Lerp(new Vector3(0, 0.6f, 0.45f), new Vector3(0, 1.3f, 0.08f), upright);
            leftHand.localPosition = Vector3.Lerp(new Vector3(-0.25f, 0.2f, 0.35f), new Vector3(-0.36f, 0.95f, 0.3f), upright);
            rightHand.localPosition = Vector3.Lerp(new Vector3(0.25f, 0.2f, 0.35f), new Vector3(0.36f, 0.95f, 0.3f), upright);
            foreach (var glove in gloves) glove.SetActive(upright > 0.5f);
        }
    }
}
