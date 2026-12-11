using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    [DefaultExecutionOrder(-10)]
    public sealed partial class DogHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority, IWorldImpactReceiver
    {
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => phase != Phase.Wander;
        private enum Phase { Wander, Bark, Charge, Carry, Dizzy, Return, Retreat, FadeOut, Spent }
        private const int MaximumCharges = 3;
        private const float RetreatSeconds = 5f;
        private const float FadeSeconds = 2f;
        [SerializeField] private AnimalModelVisual model;
        [SerializeField] private Transform head;
        [SerializeField] private MonkeyHazard monkeyReference;
        [SerializeField, Min(0.1f)] private float detectionRadius = 20f, warningSeconds = 1f;
        [SerializeField, Min(0.1f)] private float chargeSpeed = 15f, maximumDistance = 20f, dizzySeconds = 2f;
        [Tooltip("Distance travelled after catching the rider, independent of the unladen run.")]
        [SerializeField, Min(0.1f)] private float carryDistance = 15f;
        [SerializeField, Min(0.1f)] private float wanderRadius = 3f, wanderSpeed = 1f, returnSpeed = 3f;
        [SerializeField, Range(0.1f, 1f)] private float jumpHeightRatio = 0.75f;
        private DeliverySession session;
        private RoadNetwork ground;
        private RiderMotor rider;
        private CapsuleCollider riderShape;
        private AnimalModelFade fade;
        private Phase phase;
        private Vector3 home, target, heading, previousRider;
        private Quaternion headPose;
        private float timer, wanderTimer, distance, height;
        private int charges;
        private bool passed, retiring;
        private bool headOffsetApplied;
        // Keep a route back between attacks. The final retreat heads directly toward home.
        private readonly List<Vector3> route = new List<Vector3>();
        private RaycastHit[] hits = new RaycastHit[64];
        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot) { session = owner; ground = roads; }
        private static Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);
        private Vector3 Ground(Vector3 p) => ground != null ? ground.OnGround(p, 0f) : new Vector3(p.x, home.y, p.z);
        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null || model == null) { enabled = false; return; }
            riderShape = rider.GetComponent<CapsuleCollider>();
            home = transform.position;
            Resize();
            fx = IncidentFx.For(this);
        }
        private void OnEnable() { if (rider != null) rider.SafePositionRestored += OnSafeReturn; }
        private void OnDisable()
        {
            RestoreHead();
            if (rider == null) return;
            rider.SafePositionRestored -= OnSafeReturn;
            rider.EndMonkeyCarry(this);
        }
        private void OnDestroy() => fade?.Dispose();
        private void Resize()
        {
            height = Mathf.Max(0.05f, rider.JumpHeight * jumpHeightRatio);
            // The visual prefab is fitted to one metre tall, with its feet at local zero.
            model.transform.localScale = Vector3.one * height;
        }
        private bool Terrain(Collider c)
        {
            if (c == null || c.transform.IsChildOf(transform) || c.transform.IsChildOf(rider.transform)) return false;
            return HazardPhysics.IsBuildingOrBarrier(c);
        }
        private float ClearDistance(Vector3 origin, Vector3 direction, float length, float radius, bool wallsOnly = true)
        {
            if (length <= 0f) return 0f;
            // Unlike other animal hazards, dogs explicitly respect the transparent zone walls.
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, length, ~0, QueryTriggerInteraction.Ignore);
            // A full buffer of ignored road/decor hits must not become an imaginary wall or hide a real building.
            while (count == hits.Length)
            {
                System.Array.Resize(ref hits, hits.Length * 2);
                count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, length, ~0, QueryTriggerInteraction.Ignore);
            }
            float clear = length;
            for (int i = 0; i < count; i++)
                if ((!wallsOnly || hits[i].normal.y < 0.6f) && Terrain(hits[i].collider)) clear = Mathf.Min(clear, Mathf.Max(0f, hits[i].distance - 0.02f));
            return clear;
        }
        private bool SeesRider()
        {
            if (rider.IsRecovering || rider.IsCarried || !session.CanMove) return false;
            var from = transform.position + Vector3.up * height * 0.65f;
            var delta = riderShape.bounds.center - from;
            return delta.sqrMagnitude <= detectionRadius * detectionRadius
                && ClearDistance(from, delta.normalized, delta.magnitude, 0.01f, false) >= delta.magnitude;
        }
        private void Face(Vector3 direction)
        {
            if (direction.sqrMagnitude > 0.00001f) transform.rotation = Quaternion.LookRotation(direction);
        }
        private void Remember(Vector3 position)
        {
            if (route.Count > 1)
            {
                var a = Flat(route[route.Count - 1] - route[route.Count - 2]);
                var b = Flat(position - route[route.Count - 1]);
                if (a.sqrMagnitude > 0f && b.sqrMagnitude > 0f && Vector3.Dot(a.normalized, b.normalized) > 0.999f)
                    route.RemoveAt(route.Count - 1);
            }
            if (route.Count == 0 || (route[route.Count - 1] - position).sqrMagnitude > 0.04f) route.Add(position);
        }
        private WetMudHazard.GroundMotion mudMotion;
        private readonly GroundEvacuation evacuation = new GroundEvacuation();
        bool IWorldImpactReceiver.TryImpact(in WorldImpact impact)
        {
            if (session == null || session.IsPaused || session.IsSettled || phase == Phase.Dizzy
                || phase == Phase.Retreat || phase == Phase.FadeOut || phase == Phase.Spent) return false;
            if (phase == Phase.Carry)
            {
                rider.EndMonkeyCarry(this);
                RestoreHead();
            }
            BeginDizzy();
            timer = 0.45f;
            model.SetMoving(false);
            return true;
        }

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            if (!simulation.FixedStep(session, transform.position, ((ISimulationPriority)this).RequiresFullSimulation, out float dt)) return;
            if (phase == Phase.Carry && DisasterDanger.IsUrgent(transform.position))
            { Release(false, Vector3.zero); return; }
            if ((phase == Phase.Wander || phase == Phase.Bark || phase == Phase.Charge || phase == Phase.Return)
                && evacuation.TryMove(this, session, transform.position, home, 12f, out var refuge, out bool fleeing))
            {
                if (fleeing) { phase = Phase.Return; RestoreHead(); }
                Walk(refuge, returnSpeed, dt, true);
                model.SetMoving((refuge - transform.position).sqrMagnitude > 0.04f);
                return;
            }
            if (phase == Phase.Retreat)
            {
                float stepTime = Mathf.Min(timer, dt);
                Walk(home, returnSpeed, stepTime, false);
                model.SetMoving(Flat(home - transform.position).sqrMagnitude >= 0.0001f);
                timer -= stepTime;
                if (timer <= 0.0001f)
                {
                    model.SetMoving(false);
                    phase = Phase.FadeOut;
                    timer = FadeSeconds;
                }
                return;
            }
            if (phase == Phase.Wander || phase == Phase.Return)
            {
                Resize();
                if (SeesRider())
                {
                    Remember(transform.position);
                    phase = Phase.Bark; timer = warningSeconds;
                    Face(Flat(rider.transform.position - transform.position));
                    AudioManager.Instance?.PlaySFX3D("dog_bark", transform.position);
                    return;
                }
                if (phase == Phase.Wander)
                {
                    wanderTimer -= dt;
                    if (wanderTimer <= 0f)
                    {
                        var p = Random.insideUnitCircle * wanderRadius;
                        target = home + new Vector3(p.x, 0f, p.y); wanderTimer = Random.Range(2f, 4f);
                    }
                    Walk(target, wanderSpeed, dt, true);
                    if (route.Count >= 512) phase = Phase.Return;
                }
                else
                {
                    var destination = route.Count > 0 ? route[route.Count - 1] : home;
                    Walk(destination, returnSpeed, dt, false);
                    float remaining = Flat(destination - transform.position).sqrMagnitude;
                    if (remaining < 0.0001f)
                    {
                        if (route.Count > 0) route.RemoveAt(route.Count - 1);
                        else { phase = Phase.Wander; wanderTimer = 0f; }
                    }
                }
                return;
            }
            if (phase == Phase.Bark)
            {
                Face(Flat(rider.transform.position - transform.position));
                timer -= dt;
                if (timer <= 0f)
                {
                    charges++;
                    retiring = charges >= MaximumCharges;
                    heading = transform.forward;
                    passed = false;
                    distance = 0f;
                    phase = Phase.Charge;
                }
                return;
            }
            if (phase == Phase.Dizzy)
            {
                timer -= dt;
                if (timer <= 0f) { model.transform.localRotation = Quaternion.identity; BeginReturn(); }
                return;
            }
            if (phase == Phase.Carry)
            {
                if (!rider.IsMonkeyCarried || session.IsMapOpen)
                { rider.EndMonkeyCarry(this); BeginDizzy(); return; }
                distance += Flat(rider.transform.position - previousRider).magnitude;
                previousRider = rider.transform.position;
                transform.position = Ground(rider.transform.position - heading * (height * 0.4f));
                if (distance >= carryDistance - 0.001f) { Release(false, -heading); return; }
                rider.SteerMonkeyCarry(this, heading);
                rider.SetMonkeyCarrySpeed(this, Mathf.Min(chargeSpeed, (carryDistance - distance) / dt));
                return;
            }
            if (phase != Phase.Charge) return;
            var toward = Flat(rider.transform.position - transform.position);
            if (!passed)
            {
                if (Vector3.Dot(toward, heading) <= 0f) { passed = true; distance = 0f; }
                else if (toward.sqrMagnitude > 0.00001f) heading = toward.normalized;
            }
            Face(heading);
            float travelBudget = chargeSpeed * mudMotion.AtFeet(transform.position, dt) * dt;
            float step = passed ? Mathf.Min(travelBudget, Mathf.Max(0f, maximumDistance - distance)) : travelBudget;
            float untilPassing = Mathf.Max(0f, Vector3.Dot(toward, heading));
            float radius = height * 0.5f;
            float clear = ClearDistance(transform.position + Vector3.up * radius, heading, step, radius * 0.95f);
            Vector3 start = transform.position;
            int samples = Mathf.Max(1, Mathf.CeilToInt(clear / Mathf.Max(0.02f, radius * 0.5f)));
            for (int i = 0; i <= samples; i++)
            {
                float travel = clear * i / samples;
                var p = Ground(start + heading * travel);
                var centre = p + Vector3.up * radius;
                if ((riderShape.ClosestPoint(centre) - centre).sqrMagnitude <= radius * radius
                    && rider.TryBeginMonkeyCarry(this, heading, carryDistance / chargeSpeed + 2f, chargeSpeed))
                {
                    retiring = true;
                    distance = 0f; transform.position = p; previousRider = rider.transform.position;
                    rider.SetMonkeyCarrySpeed(this, Mathf.Min(chargeSpeed, carryDistance / dt));
                    phase = Phase.Carry; passed = true;
                    AudioManager.Instance?.PlaySFX("monkey_grab");
                    return;
                }
            }
            transform.position = Ground(start + heading * clear);
            if (!retiring) Remember(start);
            if (passed) distance += clear;
            else if (Vector3.Dot(Flat(rider.transform.position - transform.position), heading) <= 0f)
            {
                passed = true;
                distance = Mathf.Max(0f, clear - untilPassing);
            }
            if (clear < step)
            {
                AudioManager.Instance?.PlaySFX3D("rider_impact_wall", transform.position);
                BeginDizzy();
            }
            else if (passed && distance >= maximumDistance - 0.001f) BeginReturn();
        }
        private void BeginReturn()
        {
            phase = retiring ? Phase.Retreat : Phase.Return;
            if (!retiring) return;
            route.Clear();
            timer = RetreatSeconds;
        }
        private void Walk(Vector3 destination, float speed, float dt, bool remember)
        {
            var delta = Flat(destination - transform.position);
            if (delta.sqrMagnitude < 0.00001f) return;
            var direction = delta.normalized;
            float step = Mathf.Min(delta.magnitude, speed * mudMotion.AtFeet(transform.position, dt) * dt);
            float clear = ClearDistance(transform.position + Vector3.up * height * 0.5f, direction, step, height * 0.45f);
            if (remember) Remember(transform.position);
            transform.position = Ground(transform.position + direction * clear);
            Face(direction);
            if (clear < step) wanderTimer = 0f;
        }
        public void CarriedCollision(Collision collision)
        {
            if (phase != Phase.Carry || !Terrain(collision.collider)) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var normal = collision.GetContact(i).normal;
                if (normal.y < 0.6f && Vector3.Dot(heading, normal) < -0.1f) { Release(true, normal); return; }
            }
        }
        private void Release(bool collision, Vector3 normal)
        {
            if (collision) BeginDizzy(); else BeginReturn();
            float forward = monkeyReference != null ? monkeyReference.ThrowSpeed * 0.5f : 9.4f;
            float vertical = monkeyReference != null ? monkeyReference.ThrowLift * 0.5f : 7.8f;
            var impulse = collision ? Vector3.Reflect(heading, Flat(normal).normalized) * chargeSpeed + Vector3.up * vertical
                : heading * forward - Vector3.up * vertical;
            ShowRelease();
            // 역이용 (growth tree) turns the throw toward the held keys.
            bool released = rider.CrashFromMonkeyCarry(this, rider.AimThrow(impulse), 0.8f);
            if (released) AudioManager.Instance?.PlaySFX(collision ? "vehicle_hit" : "rider_throw");
        }
        private void BeginDizzy() { phase = Phase.Dizzy; timer = dizzySeconds; }
        // 먼저 치기 (growth tree): the rider's punch knocks a barking or charging dog dizzy; it then goes back as after a wall.
        public bool TryFistKnock()
        {
            if (phase != Phase.Bark && phase != Phase.Charge) return false;
            BeginDizzy();
            return true;
        }
        private void RestoreHead()
        {
            if (headOffsetApplied && head != null) head.localRotation = headPose;
            headOffsetApplied = false;
        }
        private void Update()
        {
            RestoreHead();
            if (phase != Phase.FadeOut || session.IsPaused || session.IsSettled) return;
            timer = Mathf.Max(0f, timer - Time.deltaTime);
            fade ??= new AnimalModelFade(model.transform);
            fade.SetOpacity(timer / FadeSeconds);
            if (timer > 0f) return;
            phase = Phase.Spent;
            gameObject.SetActive(false);
            fade.Dispose();
            fade = null;
        }
        private void LateUpdate()
        {
            if (model == null || rider == null) return;
            if (head != null)
            {
                if (phase == Phase.Dizzy)
                {
                    headPose = head.localRotation;
                    head.localRotation = headPose * Quaternion.Euler(0f, Mathf.Sin((dizzySeconds - timer) * 18f) * 40f, 0f);
                    headOffsetApplied = true;
                }
            }
            model.transform.localRotation = phase == Phase.Dizzy
                ? Quaternion.Euler(0f, 0f, Mathf.Sin((dizzySeconds - timer) * 12f) * 12f * Mathf.Clamp01(timer * 3f)) : Quaternion.identity;
            ShowPhase();
        }
        private void OnSafeReturn()
        {
            rider.EndMonkeyCarry(this);
            if (retiring)
            {
                if (phase == Phase.Charge || phase == Phase.Carry) BeginReturn();
                return;
            }
            phase = Phase.Wander;
            route.Clear();
            wanderTimer = 0f;
            transform.position = home; model.transform.localRotation = Quaternion.identity;
        }
    }
}
