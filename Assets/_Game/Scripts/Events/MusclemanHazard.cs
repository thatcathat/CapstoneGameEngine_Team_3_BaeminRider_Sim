using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // An invisible sidewalk trigger releases a runner behind the rider on a fixed sidewalk route.
    [RequireComponent(typeof(BoxCollider))]
    public sealed partial class MusclemanHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => phase == Phase.Running || phase == Phase.Turning;
        private enum Phase { Ready, Running, Turning, Spent }
        [SerializeField] private Transform runner;
        [SerializeField] private CharacterModelVisual modelVisual;
        [SerializeField] private PedestrianNetwork sidewalks;
        [Header("Rush (test values)")]
        [SerializeField, Min(0.1f)] private float spawnBehindDistance = 10f;
        [Tooltip("If less straight sidewalk remains behind, the approach must come around a previous corner.")]
        [SerializeField, Min(0f)] private float minimumStraightBehind = 10f;
        [SerializeField, Min(0.1f)] private float speedMultiplier = 2.5f;
        [SerializeField, Min(0.1f)] private float disappearAfterTurn = 1f;
        [SerializeField, Min(0.1f)] private float runnerHeight = 3f;
        [SerializeField, Min(0.1f)] private float runnerRadius = 0.75f;
        [Header("Sideways shove (test values)")]
        [SerializeField, Min(0f)] private float shoveSpeed = 8f;
        [SerializeField, Min(0f)] private float pedestrianLift = 1f;
        [Tooltip("The rider is also thrown forward with the runner, keeps this share of their own speed, and is lifted (html-tuning flight C).")]
        [SerializeField, Min(0f)] private float shoveForward = 4f;
        [SerializeField, Min(0f)] private float shoveRiderShare = 0.3f;
        [SerializeField, Min(0f)] private float shoveLift = 6.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [Tooltip("A rider touching the trigger where no sidewalk route exists is tried again after this long, not every physics step.")]
        [SerializeField, Min(0.02f)] private float routeRetrySeconds = 0.25f;
        private float nextRouteTryAt;
        private DeliverySession session;
        private RiderMotor rider;
        private CapsuleCollider playerShape;
        private BoxCollider volume;
        private HazardSlot slot;
        private Phase phase;
        private int path, firstPath, turnConnector;
        private float distance, rushSpeed, turningTime;
        // The speed of the current or last rush.
        public float RushSpeed => rushSpeed;
        public bool IsRushing => phase == Phase.Running || phase == Phase.Turning;
        public Vector3 RunnerPosition => runner != null ? runner.position : transform.position;
        private readonly RaycastHit[] sweepHits = new RaycastHit[32];
        private readonly Collider[] overlaps = new Collider[32];
        private readonly HashSet<Rigidbody> struck = new HashSet<Rigidbody>();
        private readonly List<int> approach = new List<int>();
        private int approachIndex;

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot) => session = owner;

        private void Awake()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (sidewalks == null) sidewalks = FindFirstObjectByType<PedestrianNetwork>();
            volume = GetComponent<BoxCollider>();
            volume.isTrigger = true;
            slot = GetComponent<HazardSlot>();
            if (rider == null || sidewalks == null || runner == null) { enabled = false; return; }
            playerShape = rider.GetComponent<CapsuleCollider>();
            runner.gameObject.SetActive(false);
            PrepareVisual();
        }

        private void OnDisable() => Finish();

        private void Update()
        {
            if (modelVisual != null && session != null) modelVisual.SetPaused(session.IsPaused || session.IsSettled);
            if (session != null && session.IsSettled) Finish();
        }

        private bool Touching() => playerShape != null && Physics.ComputePenetration(volume, transform.position, transform.rotation,
            playerShape, playerShape.transform.position, playerShape.transform.rotation, out _, out _);

        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            if (session.IsMapOpen) { if (phase == Phase.Running || phase == Phase.Turning) Finish(); return; }
            if (!((ISimulationPriority)this).RequiresFullSimulation && !simulation.IsNear(session, transform.position)) return;
            switch (phase)
            {
                case Phase.Ready:
                    if (Time.time >= nextRouteTryAt && (slot == null || slot.StrikeAllowed) && Touching() && !BeginRush())
                        nextRouteTryAt = Time.time + routeRetrySeconds;
                    break;
                case Phase.Running:
                case Phase.Turning:
                    Advance();
                    break;
                case Phase.Spent:
                    if (!Touching()) phase = Phase.Ready;
                    break;
            }
        }

        // Use only sidewalk lanes with room behind and an actual left/right corner ahead.
        public static bool TryRoute(PedestrianNetwork network, Vector3 point, Vector3 preferredForward, float behind, float radius,
            out int pathIndex, out float along, float minimumStraight = 10f)
        {
            pathIndex = -1; along = 0f;
            float best = float.PositiveInfinity;
            preferredForward = Vector3.ProjectOnPlane(preferredForward, Vector3.up).normalized;
            var scratch = new List<int>();
            for (int p = 0; p < network.PathCount; p++)
            {
                var lane = network.Path(p);
                if (lane.connector || lane.halfWidth < radius + 0.05f || ChooseTurn(network, p) < 0) continue;
                for (int i = 1; i < lane.points.Length; i++)
                {
                    var a = lane.points[i - 1];
                    var ab = Vector3.ProjectOnPlane(lane.points[i] - a, Vector3.up);
                    float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
                    float d = Mathf.Lerp(lane.cumulative[i - 1], lane.cumulative[i], t);
                    if (lane.length - d < 2f) continue;
                    var onLane = Vector3.Lerp(a, lane.points[i], t);
                    float lateral = Vector3.ProjectOnPlane(point - onLane, Vector3.up).magnitude;
                    if (lateral > lane.halfWidth || Mathf.Abs(point.y - onLane.y) > 3f) continue;
                    float score = lateral * 10f + (1f - Vector3.Dot(ab.normalized, preferredForward)) * 2f;
                    if (score >= best) continue;
                    if (!TryApproach(network, p, d, behind, radius, minimumStraight, scratch, out _)) continue;
                    best = score; pathIndex = p; along = d;
                }
            }
            return pathIndex >= 0;
        }

        // Trace only the baked sidewalk graph backwards, then reverse it into a fixed arrival route.
        public static bool TryApproach(PedestrianNetwork network, int targetPath, float targetDistance, float behind, float radius,
            float minimumStraight, List<int> route, out float spawnDistance)
        {
            route.Clear();
            spawnDistance = 0f;
            int current = targetPath;
            float available = targetDistance, remaining = behind;
            bool cornerRequired = targetDistance < minimumStraight;
            route.Add(current);
            for (int guard = 0; guard < network.PathCount; guard++)
            {
                if (remaining <= available)
                {
                    spawnDistance = available - remaining;
                    route.Reverse();
                    return true;
                }
                remaining -= available;
                int previous = -1;
                float best = float.PositiveInfinity;
                var lane = network.Path(current);
                if (lane.connector)
                {
                    var source = network.Path(lane.reverse);
                    if (source.halfWidth >= radius + 0.05f && System.Array.IndexOf(source.next, current) >= 0) previous = lane.reverse;
                }
                else
                {
                    var outgoing = Vector3.ProjectOnPlane(lane.points[1] - lane.points[0], Vector3.up);
                    for (int p = 0; p < network.PathCount; p++)
                    {
                        var corner = network.Path(p);
                        if (!corner.connector || corner.halfWidth < radius + 0.05f || System.Array.IndexOf(corner.next, current) < 0) continue;
                        var source = network.Path(corner.reverse);
                        if (source.halfWidth < radius + 0.05f) continue;
                        var incoming = Vector3.ProjectOnPlane(source.points[source.points.Length - 1] - source.points[source.points.Length - 2], Vector3.up);
                        float angle = Vector3.Angle(incoming, outgoing);
                        if (angle > 150f || cornerRequired && angle < 30f) continue;
                        float score = Mathf.Abs(90f - angle);
                        if (score < best && !route.Contains(p)) { best = score; previous = p; }
                    }
                    cornerRequired = false;
                }
                if (previous < 0 || route.Contains(previous)) return false;
                current = previous;
                route.Add(current);
                available = network.Path(current).length;
            }
            return false;
        }

        public static int ChooseTurn(PedestrianNetwork network, int laneIndex)
        {
            var lane = network.Path(laneIndex);
            var incoming = Vector3.ProjectOnPlane(lane.points[lane.points.Length - 1] - lane.points[lane.points.Length - 2], Vector3.up);
            int choice = -1;
            float best = float.PositiveInfinity;
            foreach (int next in lane.next)
            {
                var corner = network.Path(next);
                if (!corner.connector || corner.next.Length == 0) continue;
                var exit = network.Path(corner.next[0]);
                float angle = Vector3.Angle(incoming, Vector3.ProjectOnPlane(exit.points[1] - exit.points[0], Vector3.up));
                if (angle < 30f || angle > 150f) continue;
                float score = Mathf.Abs(90f - angle);
                if (score < best) { best = score; choice = next; }
            }
            return choice;
        }

        private bool BeginRush()
        {
            var heading = rider.HorizontalSpeed > 0.5f ? rider.Velocity : rider.transform.forward;
            if (!TryRoute(sidewalks, rider.transform.position, heading, spawnBehindDistance, runnerRadius, out path, out distance, minimumStraightBehind)) return false;
            firstPath = path;
            turnConnector = ChooseTurn(sidewalks, path);
            if (!TryApproach(sidewalks, path, distance, spawnBehindDistance, runnerRadius, minimumStraightBehind, approach, out var spawnDistance)) return false;
            approachIndex = 0;
            path = approach[0];
            distance = spawnDistance;
            // Lock speed and route now: subsequent player movement does not steer the runner. The speed follows the
            // rider's own walking speed (12 × 2.5), not today's vehicle or a boost, like the running crew (growth plan v1,
            // section 9: a motorbike would have made it 55 m/s).
            rushSpeed = rider.BaseSpeed * speedMultiplier;
            turningTime = 0f;
            struck.Clear();
            rushImpact.Begin();
            sidewalks.Sample(path, distance, out var feet, out var forward);
            runner.SetPositionAndRotation(feet, Quaternion.LookRotation(forward));
            runner.gameObject.SetActive(true);
            ShowCloud(1.5f);
            if (modelVisual != null) modelVisual.SetMotion(CharacterModelVisual.Motion.Run);
            phase = Phase.Running;
            AudioManager.Instance?.PlaySFX3D("muscleman_notice", runner.position);
            return true;
        }

        [SerializeField, Min(0.1f)] private float footstepSeconds = 0.35f;
        private float nextFootstepAt;

        private WetMudHazard.GroundMotion mudMotion;
        private void Advance()
        {
            float dt = Time.fixedDeltaTime;
            if (phase == Phase.Turning) turningTime += dt;
            if (phase == Phase.Turning && turningTime >= disappearAfterTurn) { ShowCloud(1.6f); Finish(); return; }
            var before = runner.position;
            if (DisasterDanger.IsUrgent(before)) { ShowCloud(1.6f); Finish(); return; }
            float travel = rushSpeed * mudMotion.AtFeet(before, dt) * dt;
            for (int guard = 0; travel > 0f && guard < 12; guard++)
            {
                var lane = sidewalks.Path(path);
                float step = Mathf.Min(travel, Mathf.Max(0f, lane.length - distance));
                distance += step;
                travel -= step;
                if (distance < lane.length - 0.001f) break;
                if (path == firstPath && phase == Phase.Running)
                {
                    path = turnConnector;
                    phase = Phase.Turning;
                    turningTime = 0f;
                }
                else if (phase == Phase.Running && approachIndex + 1 < approach.Count) path = approach[++approachIndex];
                else if (lane.next.Length > 0) path = lane.next[0];
                else break; // Stop at the sidewalk end instead of crossing the carriageway.
                distance = 0f;
            }
            sidewalks.Sample(path, distance, out var feet, out var forward);
            runner.SetPositionAndRotation(feet, Quaternion.LookRotation(forward));
            ShoveAlong(before, feet, forward);
            if (Time.time >= nextFootstepAt && (feet - before).sqrMagnitude > 0.0001f && Vector3.Distance(feet, rider.transform.position) < 20f)
            {
                nextFootstepAt = Time.time + footstepSeconds;
                AudioManager.Instance?.PlaySFX3D("muscleman_step", feet);
            }
        }

        private void ShoveAlong(Vector3 from, Vector3 to, Vector3 forward)
        {
            var bottom = from + Vector3.up * runnerRadius;
            var top = from + Vector3.up * (runnerHeight - runnerRadius);
            var delta = to - from;
            if (delta.sqrMagnitude > 0.00001f)
            {
                int count = Physics.CapsuleCastNonAlloc(bottom, top, runnerRadius, delta.normalized, sweepHits, delta.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++) Shove(sweepHits[i].collider, forward);
            }
            int overlapCount = Physics.OverlapCapsuleNonAlloc(to + Vector3.up * runnerRadius, to + Vector3.up * (runnerHeight - runnerRadius), runnerRadius, overlaps, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlapCount; i++) Shove(overlaps[i], forward);
        }

        private readonly ImpactAttack rushImpact = new ImpactAttack();
        private void Shove(Collider target, Vector3 forward)
        {
            var body = target.attachedRigidbody;
            if (body == null || struck.Contains(body)) return;
            if (!body.TryGetComponent<RiderMotor>(out var player) && !ImpactAttack.CanReceive(body)) return;
            struck.Add(body);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            float side = Vector3.Dot(body.position - runner.position, right) >= 0f ? 1f : -1f;
            var sideways = right * (side * shoveSpeed);
            if (player != null)
            {
                var carried = Vector3.ProjectOnPlane(player.Velocity, Vector3.up) * shoveRiderShare;
                if (player.TryHazardCrash(this, sideways + forward * shoveForward + carried + Vector3.up * shoveLift, recoverySeconds))
                {
                    ShowShove();
                    AudioManager.Instance?.PlaySFX("muscleman_hit");
                }
            }
            else rushImpact.TryHit(this, ImpactAttack.Owner(body), ImpactKind.Trap, target.bounds.ClosestPoint(runner.position),
                sideways + Vector3.up * pedestrianLift);
        }

        private void Finish()
        {
            GetComponent<HazardSlot>()?.CompleteEncounter();
            if (runner != null) runner.gameObject.SetActive(false);
            phase = Phase.Spent;
        }
    }
}
