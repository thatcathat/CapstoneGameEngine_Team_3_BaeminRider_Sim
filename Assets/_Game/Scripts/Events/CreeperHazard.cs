using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Baked sidewalk patrol, direct visible approach, then an irreversible one-second fuse on contact.
    public sealed class CreeperHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        public const string Type = "creeper";
        private enum Phase { Patrol, Approach, Fuse, Exploding, Spent }
        [SerializeField] private CreeperModelVisual model;
        [SerializeField, Min(0.1f)] private float patrolSpeed = 1.5f;
        [SerializeField, Min(0.1f)] private float approachSpeed = 5.5f;
        [SerializeField, Min(1f)] private float detectionRadius = 30f;
        [SerializeField, Min(0.1f)] private float lostSightSeconds = 2f;
        [SerializeField, Min(0.1f)] private float turnSpeed = 8f;
        [SerializeField, Min(0f)] private float stepHeight = 0.3f;
        [SerializeField, Min(0.1f)] private float fuseSeconds = 1f;
        [SerializeField, Min(0.5f)] private float blastRadius = 4.5f;
        [SerializeField, Min(0f)] private float blastSpeed = 16f, blastLift = 10f;
        private DeliverySession session;
        private RoadNetwork ground;
        private PedestrianNetwork sidewalks;
        private RiderMotor rider;
        private CapsuleCollider capsule, playerShape;
        private HazardSlot slot;
        private HazardZoneFilter zones;
        private Rigidbody body;
        private Phase phase;
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => phase != Phase.Patrol && phase != Phase.Spent;
        private int path = -1;
        private float along, timer, sightLost, nextPathTry, lastSpeed, blockedSeconds;
        private readonly RaycastHit[] hits = new RaycastHit[48];
        private readonly Collider[] overlaps = new Collider[128];
        private readonly HashSet<Component> struck = new HashSet<Component>();
        private const float SweepRadius = 0.34f, SweepSkin = 0.02f;
        private static readonly Vector3 LowerCentre = Vector3.up * 0.35f, UpperCentre = Vector3.up * 1.35f;
        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate spot) { session = owner; ground = roads; }
        public static bool CanPlace(RoadNetwork ground, Vector3 point)
        {
            point = ground.OnGround(point, 0.03f);
            return !Physics.CheckCapsule(point + LowerCentre, point + UpperCentre, SweepRadius, ~0, QueryTriggerInteraction.Ignore);
        }
        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            sidewalks = FindFirstObjectByType<PedestrianNetwork>();
            evacuationHome = transform.position;
            if (rider == null || sidewalks == null || model == null || ground == null) { enabled = false; return; }
            capsule = GetComponent<CapsuleCollider>(); body = GetComponent<Rigidbody>();
            playerShape = rider.GetComponent<CapsuleCollider>(); slot = GetComponent<HazardSlot>();
            zones = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
        }
        private void Update()
        {
            if (model == null || session == null) return;
            if (session.IsSettled) { gameObject.SetActive(false); return; }
            if (!simulation.VisualStep(session, transform.position, ((ISimulationPriority)this).RequiresFullSimulation, out _)) return;
            model.Motion(phase == Phase.Fuse || phase == Phase.Exploding ? 0f : lastSpeed, session.IsPaused);
        }
        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private Vector3 Ground(Vector3 point) => ground.OnGround(point, 0.03f);
        private bool StaticObstacle(Collider other) => other != null && other.attachedRigidbody == null && !other.transform.IsChildOf(transform);
        private bool Sight(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            if (delta.sqrMagnitude < 0.0001f) return true;
            int count = Physics.RaycastNonAlloc(from, delta.normalized, hits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++) if (StaticObstacle(hits[i].collider)) return false;
            return true;
        }
        private bool SeesRider()
        {
            if (!session.CanMove || rider.IsCarried || rider.IsRecovering || !session.HasDayStarted) return false;
            return Flat(rider.transform.position - body.position).sqrMagnitude <= detectionRadius*detectionRadius
                && Mathf.Abs(rider.transform.position.y - body.position.y) < 2.5f
                && Sight(body.position + Vector3.up * 1.3f, playerShape.bounds.center);
        }
        private bool Touching() => !rider.IsCarried && !rider.IsRecovering && session.CanMove && (slot == null || slot.StrikeAllowed)
            && Physics.ComputePenetration(capsule, body.position, body.rotation, playerShape, playerShape.transform.position, playerShape.transform.rotation, out _, out _);
        private bool OpenPath(int index)
        {
            if (index < 0 || index >= sidewalks.PathCount) return false;
            foreach (var point in sidewalks.Path(index).points) if (!zones.PointOpen(point)) return false;
            return sidewalks.Path(index).points.Length >= 2;
        }
        private bool JoinPath()
        {
            float best = 144f; int nearest = -1; float distance = 0f;
            for (int p = 0; p < sidewalks.PathCount; p++)
            {
                var lane = sidewalks.Path(p);
                if (lane.connector || lane.points.Length < 2) continue;
                for (int i = 1; i < lane.points.Length; i++)
                {
                    var edge = lane.points[i] - lane.points[i-1];
                    float t = Mathf.Clamp01(Vector3.Dot(body.position - lane.points[i-1], edge) / Mathf.Max(0.0001f, edge.sqrMagnitude));
                    var point = Ground(lane.points[i-1] + edge * t);
                    float squared = Flat(point - body.position).sqrMagnitude;
                    if (squared >= best || !Sight(body.position + Vector3.up * 0.8f, point + Vector3.up * 0.8f) || !OpenPath(p)) continue;
                    best = squared; nearest = p; distance = Mathf.Lerp(lane.cumulative[i-1], lane.cumulative[i], t);
                }
            }
            path = nearest; along = distance; return nearest >= 0;
        }
        private WetMudHazard.GroundMotion mudMotion;
        private readonly GroundEvacuation evacuation = new GroundEvacuation();
        private Vector3 evacuationHome;
        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled || phase == Phase.Spent) return;
            bool critical = ((ISimulationPriority)this).RequiresFullSimulation;
            simulation.PhysicsDetail(body, simulation.IsNear(session, body.position) || critical);
            if (!simulation.FixedStep(session, body.position, critical, out float dt)) return;
            lastSpeed = 0f;
            if (phase == Phase.Exploding)
            {
                timer += dt; model.Explosion(timer, blastRadius);
                if (timer >= 0.8f) { phase = Phase.Spent; slot?.CompleteEncounter(); }
                return;
            }
            if (phase == Phase.Fuse)
            {
                timer += dt; model.Fuse(Mathf.Clamp01(timer / Mathf.Max(0.1f, fuseSeconds)), blastRadius);
                if (timer >= fuseSeconds) Explode();
                return;
            }
            if (evacuation.TryMove(this, session, body.position, evacuationHome, 18f, out var refuge, out bool fleeing))
            {
                if (fleeing) { phase = Phase.Patrol; path = -1; }
                Walk(refuge, patrolSpeed * 1.4f * mudMotion.AtFeet(body.position, dt), dt);
                return;
            }
            if (Touching()) { Arm(); return; }
            bool seen = SeesRider();
            if (seen) { phase = Phase.Approach; sightLost = 0f; }
            else if (phase == Phase.Approach)
            {
                sightLost += dt;
                if (sightLost >= lostSightSeconds) { phase = Phase.Patrol; path = -1; }
            }
            if (phase == Phase.Approach) Walk(rider.transform.position, approachSpeed * mudMotion.AtFeet(body.position, dt), dt);
            else Patrol(dt);
            if (Touching()) Arm();
        }
        private void Patrol(float dt)
        {
            if (path < 0)
            {
                if (Time.time < nextPathTry) return;
                nextPathTry = Time.time + 1f;
                if (!JoinPath()) return;
            }
            if (!OpenPath(path)) { path = -1; return; }
            var lane = sidewalks.Path(path);
            float moveSpeed = patrolSpeed * mudMotion.AtFeet(body.position, dt);
            float next = Mathf.Min(lane.length, along + moveSpeed * dt);
            sidewalks.Sample(path, next, out var point, out _);
            Walk(point, moveSpeed, dt);
            bool blocked = lastSpeed < 0.05f && Flat(point-body.position).sqrMagnitude > 0.0001f;
            blockedSeconds = blocked ? blockedSeconds + dt : 0f;
            if (blockedSeconds >= 1.5f)
            {
                int reverse = lane.reverse;
                along = Mathf.Max(0f, lane.length-along); path = OpenPath(reverse) ? reverse : -1;
                blockedSeconds = 0f; return;
            }
            if (blocked) return;
            if (Flat(point - body.position).sqrMagnitude > 0.025f) return;
            along = next;
            if (along < lane.length - 0.01f) return;
            int chosen = -1, count = 0;
            foreach (int candidate in lane.next)
                if (OpenPath(candidate) && Random.Range(0, ++count) == 0) chosen = candidate;
            if (chosen < 0 && OpenPath(lane.reverse)) chosen = lane.reverse;
            path = chosen; along = 0f;
        }
        private void Walk(Vector3 destination, float speed, float dt)
        {
            var delta = Flat(destination - body.position);
            if (delta.sqrMagnitude < 0.00001f) return;
            var direction = delta.normalized;
            float distance = Mathf.Min(delta.magnitude, Mathf.Max(0f, speed) * dt);
            // Sweep up, across and down. The downward capsule catches a kerb before the feet's centre crosses it.
            // Limit the lift by overhead clearance so a low ceiling still permits ordinary level movement.
            if (!Sweep(body.position, Vector3.up, Mathf.Max(0f, stepHeight), out float lift)) return;
            var raised = body.position + Vector3.up * lift;
            if (!Sweep(raised, direction, distance, out distance) || distance < 0.00001f) return;
            var point = raised + direction * distance;
            if (!FindSupport(ref point, lift + Mathf.Max(0.3f, stepHeight)) || !zones.PointOpen(point)) return;
            int count = Physics.OverlapCapsuleNonAlloc(point + LowerCentre, point + UpperCentre, SweepRadius,
                overlaps, ~0, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return;
            for (int i = 0; i < count; i++) if (StaticObstacle(overlaps[i])) return;
            lastSpeed = Flat(point - body.position).magnitude / dt;
            body.MovePosition(point);
            body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), 1f-Mathf.Exp(-turnSpeed*dt)));
        }
        private bool Sweep(Vector3 from, Vector3 direction, float distance, out float allowed)
        {
            allowed = distance;
            if (distance <= 0f) return true;
            int count = Physics.CapsuleCastNonAlloc(from + LowerCentre, from + UpperCentre, SweepRadius,
                direction, hits, distance + SweepSkin, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (StaticObstacle(hits[i].collider)) allowed = Mathf.Min(allowed, Mathf.Max(0f, hits[i].distance - SweepSkin));
            return true;
        }
        private bool FindSupport(ref Vector3 point, float reach)
        {
            int count = Physics.CapsuleCastNonAlloc(point + LowerCentre, point + UpperCentre, SweepRadius,
                Vector3.down, hits, reach + SweepSkin, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                // Include rounded contact at a kerb edge; the raised horizontal sweep already rejects high walls.
                if (StaticObstacle(hit.collider) && hit.normal.y > 0.001f) nearest = Mathf.Min(nearest, hit.distance);
            }
            if (float.IsPositiveInfinity(nearest) || nearest <= 0f) return false;
            point.y -= Mathf.Max(0f, nearest - SweepSkin);
            return true;
        }
        private void Arm()
        {
            phase = Phase.Fuse; timer = 0f; lastSpeed = 0f;
            AudioManager.Instance?.PlaySFX3D("creeper_fuse", body.position);
        }
        private readonly ImpactAttack worldImpact = new ImpactAttack();
        private void Explode()
        {
            phase = Phase.Exploding; timer = 0f; capsule.enabled = false;
            var centre = body.position + Vector3.up * 0.85f;
            struck.Clear();
            worldImpact.Begin();
            DinosaurEvent.TryBlastContact(this, gameObject, centre, blastRadius, Sight);
            RollingTireHazard.ReactToBlast(this, worldImpact, centre, blastRadius, blastSpeed, Sight);
            // Always check the rider even when the nearby actor buffer is full.
            if (Vector3.Distance(playerShape.ClosestPoint(centre), centre) <= blastRadius && Sight(centre, playerShape.bounds.center))
                BlastActor(rider, playerShape.bounds.center - centre, playerShape.ClosestPoint(centre));
            int count = Physics.OverlapSphereNonAlloc(centre, blastRadius, overlaps, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var hit = overlaps[i];
                var owner = ImpactAttack.Owner(hit);
                if (owner == null || owner == body || owner == this) continue;
                if (hit.isTrigger && owner is not GroundContactHazard) continue;
                var point = hit.bounds.ClosestPoint(centre);
                if (!Sight(centre, point)) continue;
                BlastActor(owner, owner.transform.position - centre, point);
            }
            model.Explosion(0f, blastRadius);
            AudioManager.Instance?.PlaySFX3D("creeper_explode", body.position);
        }
        private void BlastActor(Component owner, Vector3 offset, Vector3 point)
        {
            var car = owner.GetComponent<TrafficCar>();
            var player = owner.GetComponent<RiderMotor>();
            var key = car != null ? (Component)car : player;
            if (key != null && !struck.Add(key)) return;
            var push = Flat(offset).normalized;
            if (push.sqrMagnitude < 0.01f) push = transform.forward;
            var impulse = push * blastSpeed + Vector3.up * blastLift;
            if (car != null) car.TryThrow(impulse, Random.onUnitSphere * 5f);
            else if (player != null) player.TryHazardCrash(this, impulse, 0.8f);
            else worldImpact.TryHit(this, owner, ImpactKind.CreeperBlast, point, impulse);
        }
    }
}
