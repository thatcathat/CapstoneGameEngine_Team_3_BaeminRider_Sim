using UnityEngine;
namespace DeliveryRider
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(BoxCollider))]
    public sealed partial class RunningCrewHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => IsRunning;
        public const int Columns = 7;
        public const int Rows = 3;
        public const int RunnerCount = Columns * Rows;
        public const float RunSpeed = 9.9f; // 1.1 times the 9 m/s default on-foot speed.
        private const float RunnerRadius = 0.35f;
        private const float PrefabSidewalkWidth = 3f;
        private const float PrefabHalfSpan = 4f + PrefabSidewalkWidth - RunnerRadius;
        private const float StartSidePadding = 1f;
        private const float RunnerUpperSphere = 1.5f;
        private const float ContactSkin = 0.02f;
        private const int RiderContactPasses = 3;

        private struct RunnerMotion
        {
            public bool Active;
            public int Path;
            public float Along;
            public float LateralRatio;
            public WetMudHazard.GroundMotion Mud;
        }

        [SerializeField] private Transform[] runners = System.Array.Empty<Transform>();
        [SerializeField] private float disappearDistance = 20f;
        [UnityEngine.Serialization.FormerlySerializedAs("spawnBehind")]
        [SerializeField, Min(0.1f)] private float spawnAhead = 15f;
        [SerializeField, HideInInspector] private float rowSpacing = 2.4f; // Legacy formation before prefab migration.
        [SerializeField, HideInInspector] private bool usePrefabFormation;
        [SerializeField, Min(0f)] private float pushAcceleration = 45f;
        [SerializeField] private float carThrowMultiplier = 1.6f, carLiftMultiplier = 0.8f;
        private DeliverySession session;
        private RiderMotor rider;
        private Rigidbody playerBody;
        private CapsuleCollider playerShape;
        private BoxCollider trigger;
        private TrafficNetwork traffic;
        private RoadNetwork ground;
        private RoadSurface[] roads;
        private RoadSurface[] roadByPath;
        private HazardZoneFilter zones;
        private CharacterModelVisual[] models;
        private readonly Collider[] overlaps = new Collider[64];
        private readonly RaycastHit[] sweeps = new RaycastHit[64];
        private readonly Vector3[] runnerStarts = new Vector3[RunnerCount];
        private readonly Vector3[] formationOffsets = new Vector3[RunnerCount];
        private readonly RunnerMotion[] motions = new RunnerMotion[RunnerCount];
        private int activeRunners;
        private float retryAt;
        private bool spent;
        public bool IsRunning => activeRunners > 0;
        public Vector3 Center { get; private set; }
        public void Place(DeliverySession owner, RoadNetwork roadGround, HazardCandidate spot)
        {
            session = owner; ground = roadGround;
            trigger = GetComponent<BoxCollider>(); trigger.isTrigger = true;
            trigger.center = Vector3.up * 2.5f;
            trigger.size = new Vector3((spot.halfWidth + 2f) * 2f, 5f, 2f);
            var preview = transform.Find("TriggerPreview");
            if (preview != null)
            {
                preview.localPosition = trigger.center;
                preview.localScale = trigger.size;
            }
        }
        private void Awake()
        {
            rider = session != null ? session.Player.GetComponent<RiderMotor>() : null;
            traffic = FindFirstObjectByType<TrafficNetwork>();
            if (rider == null || traffic == null || ground == null || runners.Length != RunnerCount) { enabled = false; return; }
            playerBody = rider.GetComponent<Rigidbody>(); playerShape = rider.GetComponent<CapsuleCollider>();
            roads = new RoadSurface[ground.Roads.Count]; for (int i=0;i<roads.Length;i++) roads[i]=ground.Roads[i];
            roadByPath = new RoadSurface[traffic.PathCount];
            zones = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            models = GetComponentsInChildren<CharacterModelVisual>(true);
            for (int i = 0; i < runners.Length; i++)
            {
                var runner = runners[i];
                formationOffsets[i] = runner.localPosition;
                runner.gameObject.SetActive(false);
            }
            PrepareVisual();
        }
        private bool Touching() => Physics.ComputePenetration(trigger, transform.position, transform.rotation, playerShape, playerShape.transform.position, playerShape.transform.rotation, out _, out _);
        private void Update()
        {
            if (session == null) return;
            foreach(var model in models ?? System.Array.Empty<CharacterModelVisual>()) model.SetPaused(session.IsPaused || session.IsSettled);
            if (session.IsSettled && IsRunning) Finish();
        }
        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            if (!IsRunning)
            {
                if (!simulation.IsNear(session, transform.position)) return;
                if (spent) { if (!Touching()) spent = false; return; }
                if (Time.time >= retryAt && Touching()) { retryAt=Time.time+0.5f; Begin(); }
                return;
            }

            bool pushRider = !playerBody.isKinematic && playerShape.enabled && !rider.IsCarried && !rider.IsRecovering
                && !rider.IsStarActive;
            Bounds riderBounds = pushRider ? playerShape.bounds : default;
            Vector3 playerPosition = rider.transform.position;
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < runners.Length; i++)
                if (motions[i].Active) runnerStarts[i] = runners[i].position;

            var total = Vector3.zero;
            for (int i = 0; i < runners.Length; i++)
            {
                if (!motions[i].Active) continue;
                AdvanceRunner(i, dt, playerPosition, pushRider, riderBounds);
                if (motions[i].Active) total += runners[i].position;
            }
            if (!IsRunning) { Finish(); return; }
            Center = total / activeRunners;
            if (pushRider) PushRider(riderBounds);
        }
        private void Begin()
        {
            float best=float.PositiveInfinity; int choice=-1; float distance=0;
            var heading=Vector3.ProjectOnPlane(rider.transform.forward,Vector3.up).normalized;
            for(int p=0;p<traffic.PathCount;p++)
            {
                var lane=traffic.Path(p); if(lane.IsConnector || !traffic.IsPathOpen(p)) continue;
                for(int i=1;i<lane.points.Length;i++)
                {
                    var ab=Vector3.ProjectOnPlane(lane.points[i]-lane.points[i-1],Vector3.up);
                    float t=Mathf.Clamp01(Vector3.Dot(rider.transform.position-lane.points[i-1],ab)/Mathf.Max(.0001f,ab.sqrMagnitude));
                    float d=Mathf.Lerp(lane.cumulative[i-1],lane.cumulative[i],t);
                    // An oncoming lane's earlier distance lies in front of the player.
                    if(d<spawnAhead || Vector3.Dot(ab.normalized,heading)>-0.3f) continue;
                    var nearest=Vector3.Lerp(lane.points[i-1],lane.points[i],t);
                    float score=Vector3.ProjectOnPlane(nearest-rider.transform.position,Vector3.up).sqrMagnitude;
                    if(score<best && score<100f) { best=score;choice=p;distance=d-spawnAhead; }
                }
            }
            if(choice<0) return;
            if (!TryRoadFrame(choice, distance, out var origin, out var forward, out var road)) return;
            if (Vector3.Dot(origin - rider.transform.position, heading) <= 0f || !zones.PointOpen(origin)) return;
            if (Vector3.Distance(origin, rider.transform.position) >= disappearDistance) return;

            Center = origin;
            float halfSpan = RoadHalfSpan(road);
            float startHalfSpan = halfSpan + StartSidePadding;
            var right = Vector3.Cross(Vector3.up, forward);
            var rotation = Quaternion.LookRotation(forward);
            for (int i = 0; i < runners.Length; i++)
            {
                var offset = usePrefabFormation ? formationOffsets[i] : LegacyFormationOffset(i, halfSpan, road.SidewalkWidth);
                float lateral = offset.x / (usePrefabFormation ? PrefabHalfSpan : halfSpan) * startHalfSpan;
                var start = origin + right * lateral + forward * offset.z;
                runners[i].SetPositionAndRotation(ground.OnGround(start, 0.1f), rotation);
                motions[i] = new RunnerMotion
                {
                    Active = true,
                    Path = choice,
                    Along = distance + offset.z,
                    LateralRatio = lateral / halfSpan
                };
                runners[i].gameObject.SetActive(true);
            }
            activeRunners = runners.Length;
            foreach(var model in models) model.SetMotion(CharacterModelVisual.Motion.Run);
            ShowStart();
        }
        private int NextPath(int current)
        {
            var lane=traffic.Path(current); traffic.Sample(current,lane.length,out _,out var forward);
            int best=-1;float score=-2f;
            foreach(int next in lane.next)
            {
                if(!traffic.IsPathOpen(next)) continue;
                traffic.Sample(next,traffic.Path(next).length,out _,out var direction);
                float dot=Vector3.Dot(forward,direction);if(dot>score){score=dot;best=next;}
            }
            return best;
        }
        public Vector3 DefaultPrefabPosition(int index) => LegacyFormationOffset(index, PrefabHalfSpan, PrefabSidewalkWidth);

        private Vector3 LegacyFormationOffset(int index, float halfSpan, float sidewalkWidth)
        {
            int column = index % Columns;
            int row = index / Columns;
            float rowOffset = row - (Rows - 1) * 0.5f;
            float rowStagger = sidewalkWidth * 0.2f;
            float columnSpacing = (halfSpan - rowStagger) * 2f / (Columns - 1);
            float lateral = (column - (Columns - 1) * 0.5f) * columnSpacing + rowOffset * rowStagger;
            float zigzag = ((column + row) % 2 == 0 ? -0.12f : 0.12f) * rowSpacing;
            return new Vector3(lateral, 0f, -(rowOffset * rowSpacing + zigzag));
        }

        private void AdvanceRunner(int index, float dt, Vector3 playerPosition, bool pushRider, Bounds riderBounds)
        {
            ref var motion = ref motions[index];
            Vector3 start = runnerStarts[index];
            Vector3 playerOffset = start - playerPosition;
            float horizontalDistanceSquared = playerOffset.x * playerOffset.x + playerOffset.z * playerOffset.z;
            if (horizontalDistanceSquared >= disappearDistance * disappearDistance || DisasterDanger.IsUrgent(start))
            {
                VanishRunner(index);
                return;
            }

            float travel = RunSpeed * motion.Mud.AtFeet(start, dt) * dt;
            int nextPath = motion.Path;
            float nextAlong = motion.Along;
            if (!AdvancePath(ref nextPath, ref nextAlong, travel)
                || !TryRoadFrame(nextPath, nextAlong, out var origin, out var forward, out var road))
            {
                VanishRunner(index);
                return;
            }

            var right = Vector3.Cross(Vector3.up, forward);
            var goal = origin + right * (motion.LateralRatio * RoadHalfSpan(road));
            goal.y = start.y;
            var target = Vector3.MoveTowards(start, goal, travel);
            target = KeepRunnerSpacing(index, start, target);
            if (pushRider) target = YieldToBlockedRider(start, target, forward, riderBounds);
            var position = ground.OnGround(target, 0.1f);
            if (!zones.PointOpen(position) || DisasterDanger.IsUrgent(position))
            {
                VanishRunner(index);
                return;
            }

            // Commit only the progress this runner could cover. A blocked runner can fall behind.
            var routeStep = goal - start;
            float fraction = routeStep.sqrMagnitude > 0.000001f
                ? Mathf.Clamp01(Vector3.Dot(target - start, routeStep) / routeStep.sqrMagnitude) : 1f;
            if (fraction >= 0.999f)
            {
                motion.Path = nextPath;
                motion.Along = nextAlong;
            }
            else AdvancePath(ref motion.Path, ref motion.Along, travel * fraction);

            runners[index].SetPositionAndRotation(position, Quaternion.LookRotation(forward));
            ThrowCars(start, position, forward);
        }

        private bool AdvancePath(ref int path, ref float along, float travel)
        {
            along += travel;
            for (int i = 0; i < 12 && traffic.IsPathOpen(path); i++)
            {
                float length = traffic.Path(path).length;
                if (along < length) return true;
                along -= length;
                path = NextPath(path);
            }
            return false;
        }

        private static float RoadHalfSpan(RoadSurface road)
            => road.HalfWidth + road.SidewalkWidth - Mathf.Min(RunnerRadius, road.SidewalkWidth * 0.5f);

        private bool TryRoadFrame(int path, float along, out Vector3 origin, out Vector3 forward, out RoadSurface road)
        {
            var lane = traffic.Path(path);
            road = roadByPath[path];
            if (road == null)
            {
                // Use the middle of a lane to resolve its road away from junction edges, then reuse that association.
                traffic.Sample(path, lane.length * 0.5f, out var midpoint, out _);
                float closest = float.PositiveInfinity;
                foreach (var candidate in roads)
                {
                    if (candidate.Kind != RoadKind.Main) continue;
                    float distance = candidate.DistanceToCentre(midpoint);
                    if (distance >= closest) continue;
                    closest = distance;
                    road = candidate;
                }
                roadByPath[path] = road;
            }

            traffic.Sample(path, along, out origin, out forward);
            if (road == null) return false;
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (forward == Vector3.zero) forward = Vector3.forward;
            // TrafficNetworkInstaller bakes its lanes a quarter of the carriageway width to the right.
            origin -= Vector3.Cross(Vector3.up, forward) * (road.HalfWidth * 0.5f);
            if (along < 0f) origin += forward * along;
            return true;
        }

        private Vector3 KeepRunnerSpacing(int index, Vector3 start, Vector3 target)
        {
            var step = target - start;
            float distance = step.magnitude;
            if (distance <= 0f) return target;

            var direction = step / distance;
            const float clearance = RunnerRadius * 2f + ContactSkin;
            for (int i = 0; i < runners.Length; i++)
            {
                if (i == index || !motions[i].Active) continue;
                var offset = runnerStarts[i] - start;
                if (Mathf.Abs(offset.y) >= RunnerUpperSphere) continue;
                offset.y = 0f;
                float ahead = Vector3.Dot(offset, direction);
                if (ahead <= 0f || ahead >= distance + clearance) continue;
                float lateralSquared = offset.sqrMagnitude - ahead * ahead;
                if (lateralSquared >= clearance * clearance) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, ahead - Mathf.Sqrt(clearance * clearance - lateralSquared)));
            }
            return start + direction * distance;
        }

        // If another wall stopped the rider's previous step, keep the runner from advancing further into them.
        private Vector3 YieldToBlockedRider(Vector3 start, Vector3 target, Vector3 forward, Bounds riderBounds)
        {
            float radius = Mathf.Min(riderBounds.extents.x, riderBounds.extents.z);
            float axisHalfHeight = Mathf.Max(0f, riderBounds.extents.y - radius);
            float radiusSquared = ContactRadiusSquared(radius + RunnerRadius, riderBounds.center.y - axisHalfHeight,
                riderBounds.center.y + axisHalfHeight, start.y, start.y);
            Vector3 offset = Vector3.ProjectOnPlane(start - riderBounds.center, Vector3.up);
            if (offset.sqrMagnitude >= radiusSquared) return target;

            float distance = offset.magnitude;
            float overlap = Mathf.Sqrt(radiusSquared) - distance;
            if (overlap <= ContactSkin * 2f) return target;
            Vector3 normal = distance > 0.001f ? offset / distance : -forward;
            float outwardStep = Mathf.Min(overlap, RunSpeed * Time.fixedDeltaTime);
            float nextStep = Vector3.Dot(target - start, normal);
            return target + normal * Mathf.Max(0f, outwardStep - nextStep);
        }

        // Resolve motion relative to each runner before the physics step. Only remove the velocity into
        // the contact surface, so the rider can slide along it and steer through the next opening.
        private void PushRider(Bounds bounds)
        {
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z);
            float axisHalfHeight = Mathf.Max(0f, bounds.extents.y - radius);
            float dt = Time.fixedDeltaTime;
            Vector3 velocity = playerBody.linearVelocity;
            float verticalStep = velocity.y * dt;
            float riderBottom = bounds.center.y - axisHalfHeight + Mathf.Min(0f, verticalStep);
            float riderTop = bounds.center.y + axisHalfHeight + Mathf.Max(0f, verticalStep);
            float combinedRadius = radius + RunnerRadius + ContactSkin;
            Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
            Vector3 resolved = horizontal;
            for (int pass = 0; pass < RiderContactPasses; pass++)
            {
                Vector3 beforePass = resolved;
                for (int i = 0; i < runners.Length; i++)
                {
                    if (!motions[i].Active) continue;
                    Vector3 start = runnerStarts[i];
                    Vector3 end = runners[i].position;
                    float radiusSquared = ContactRadiusSquared(combinedRadius, riderBottom, riderTop, start.y, end.y);
                    if (radiusSquared <= 0f) continue;
                    Vector3 offset = Vector3.ProjectOnPlane(bounds.center - start, Vector3.up);
                    Vector3 runnerStep = Vector3.ProjectOnPlane(end - start, Vector3.up);
                    resolved = ResolveRiderContact(resolved, offset, runnerStep, radiusSquared, dt);
                }
                if ((resolved - beforePass).sqrMagnitude < 0.000001f) break;
            }
            if ((resolved - horizontal).sqrMagnitude > 0.000001f)
            {
                playerBody.linearVelocity = resolved + Vector3.up * velocity.y;
                pushedAt = Time.time;
            }
        }

        private static float ContactRadiusSquared(float combinedRadius, float riderBottom, float riderTop, float startY, float endY)
        {
            float runnerBottom = Mathf.Min(startY, endY) + RunnerRadius;
            float runnerTop = Mathf.Max(startY, endY) + RunnerUpperSphere;
            float verticalGap = Mathf.Max(0f, Mathf.Max(riderBottom - runnerTop, runnerBottom - riderTop));
            return combinedRadius * combinedRadius - verticalGap * verticalGap;
        }

        private Vector3 ResolveRiderContact(Vector3 velocity, Vector3 offset, Vector3 runnerStep, float radiusSquared, float dt)
        {
            Vector3 relativeStep = velocity * dt - runnerStep;
            float distanceFromSurface = offset.sqrMagnitude - radiusSquared;
            Vector3 normal = offset.normalized;
            if (distanceFromSurface > 0f)
            {
                float approach = Vector3.Dot(offset, relativeStep);
                if (approach >= 0f) return velocity;
                float discriminant = approach * approach - relativeStep.sqrMagnitude * distanceFromSurface;
                if (discriminant <= 0f) return velocity;
                float impact = distanceFromSurface / (-approach + Mathf.Sqrt(discriminant));
                if (impact > 1f) return velocity;
                normal = (offset + relativeStep * impact).normalized;
            }
            if (normal == Vector3.zero) normal = runnerStep.sqrMagnitude > 0f ? runnerStep.normalized : -relativeStep.normalized;

            float separation = Mathf.Sqrt(radiusSquared) - Vector3.Dot(offset, normal);
            float separationSpeed = separation > 0f
                ? Mathf.Min(separation / dt, Mathf.Sqrt(2f * pushAcceleration * separation))
                : separation / dt;
            float relativeSpeed = Vector3.Dot(relativeStep, normal) / dt;
            return velocity + normal * Mathf.Max(0f, separationSpeed - relativeSpeed);
        }

        private void ThrowCars(Vector3 before, Vector3 position, Vector3 forward)
        {
            var delta = position - before;
            if (delta.sqrMagnitude > 0.0001f)
            {
                int hits = Physics.CapsuleCastNonAlloc(before + Vector3.up * RunnerRadius, before + Vector3.up * RunnerUpperSphere,
                    RunnerRadius, delta.normalized, sweeps, delta.magnitude, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++) ThrowCar(sweeps[i].collider, position, forward);
            }
            int count = Physics.OverlapCapsuleNonAlloc(position + Vector3.up * RunnerRadius, position + Vector3.up * RunnerUpperSphere,
                RunnerRadius, overlaps, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) ThrowCar(overlaps[i], position, forward);
        }

        private void ThrowCar(Collider target, Vector3 position, Vector3 forward)
        {
            var body = target.attachedRigidbody;
            if (body == null || !body.TryGetComponent<TrafficCar>(out var car) || car.IsWrecked) return;
            var away = Vector3.ProjectOnPlane(body.position - position, Vector3.up).normalized;
            car.TryThrow((forward * 0.7f + away * 0.6f).normalized * RunSpeed * carThrowMultiplier + Vector3.up * RunSpeed * carLiftMultiplier,
                UnityEngine.Random.onUnitSphere * Mathf.PI * 2f);
        }

        private void VanishRunner(int index)
        {
            var runner = runners[index];
            if (fx != null) fx.SmallPoof(runner.position);
            motions[index].Active = false;
            activeRunners--;
            runner.gameObject.SetActive(false);
        }

        private void Finish()
        {
            for (int i = 0; i < runners.Length; i++)
            {
                if (!motions[i].Active) continue;
                motions[i].Active = false;
                runners[i].gameObject.SetActive(false);
            }
            activeRunners = 0;
            spent = true;
            GetComponent<HazardSlot>()?.CompleteEncounter();
        }

        private void OnDisable()
        {
            if (IsRunning) Finish();
        }
    }
}
