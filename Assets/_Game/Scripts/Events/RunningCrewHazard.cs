using UnityEngine;
using UnityEngine.Splines;
using Unity.Mathematics;
namespace DeliveryRider
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(BoxCollider))]
    public sealed partial class RunningCrewHazard : MonoBehaviour, IPlacedHazard, ISimulationPriority
    {
        private SimulationUpdateGate simulation;
        bool ISimulationPriority.RequiresFullSimulation => running;
        public const int Columns = 7;
        public const int Rows = 3;
        public const int RunnerCount = Columns * Rows;
        private const float RunnerRadius = 0.35f;
        private const float RunnerUpperSphere = 1.5f;
        private const float ContactSkin = 0.02f;
        private const int RiderContactPasses = 3;

        [SerializeField] private Transform[] runners = System.Array.Empty<Transform>();
        [SerializeField] private float speedMultiplier = 1.2f, disappearDistance = 20f;
        [UnityEngine.Serialization.FormerlySerializedAs("spawnBehind")]
        [SerializeField, Min(0.1f)] private float spawnAhead = 15f;
        [SerializeField, Min(0.1f)] private float rowSpacing = 2.4f;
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
        private HazardZoneFilter zones;
        private CharacterModelVisual[] models;
        private readonly Collider[] overlaps = new Collider[64];
        private readonly RaycastHit[] sweeps = new RaycastHit[64];
        private readonly Vector3[] runnerStarts = new Vector3[RunnerCount];
        private int path = -1;
        private float along, speed, retryAt;
        private bool running, spent;
        public bool IsRunning => running;
        public Vector3 Center => center;
        private Vector3 center;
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
            zones = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            models = GetComponentsInChildren<CharacterModelVisual>(true);
            foreach(var runner in runners) runner.gameObject.SetActive(false);
            PrepareVisual();
        }
        private bool Touching() => Physics.ComputePenetration(trigger, transform.position, transform.rotation, playerShape, playerShape.transform.position, playerShape.transform.rotation, out _, out _);
        private void Update()
        {
            if (session == null) return;
            foreach(var model in models ?? System.Array.Empty<CharacterModelVisual>()) model.SetPaused(session.IsPaused || session.IsSettled);
            if (session.IsSettled) Finish();
        }
        private WetMudHazard.GroundMotion mudMotion;
        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            if (!running && !simulation.IsNear(session, transform.position)) return;
            if (!running)
            {
                if (spent) { if (!Touching()) spent = false; return; }
                if (Time.time >= retryAt && Touching()) { retryAt=Time.time+0.5f; Begin(); }
                return;
            }
            if (DisasterDanger.IsUrgent(center) || Vector3.Distance(center, rider.transform.position) >= disappearDistance) { Vanish(); return; }
            float travel = speed * mudMotion.AtFeet(center, Time.fixedDeltaTime) * Time.fixedDeltaTime;
            for(int guard=0;travel>0f && guard<12;guard++)
            {
                var lane=traffic.Path(path);
                float step=Mathf.Min(travel,Mathf.Max(0f,lane.length-along)); along+=step; travel-=step;
                if(along<lane.length-0.001f) break;
                int next=NextPath(path); if(next<0) { Vanish(); return; } path=next; along=0f;
            }
            traffic.Sample(path,along,out var point,out var forward);
            if(!traffic.IsPathOpen(path) || !zones.PointOpen(point)) { Vanish(); return; }
            if (DisasterDanger.IsUrgent(point)) { Vanish(); return; }
            Layout(point,forward,true);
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
            traffic.Sample(choice,distance,out var point,out var forward);
            if(Vector3.Dot(point-rider.transform.position,heading)<=0f || !zones.PointOpen(point)) return;
            path=choice;along=distance;speed=rider.BaseSpeed*speedMultiplier;
            Layout(point,forward,false);
            if(Vector3.Distance(center,rider.transform.position)>=disappearDistance) return;
            running=true;
            foreach(var runner in runners) runner.gameObject.SetActive(true);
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
        private void Layout(Vector3 point,Vector3 forward,bool contact)
        {
            // Project the traffic lane onto the carriageway centre, then span its two sidewalks.
            RoadSurface road=null;float best=float.PositiveInfinity;
            foreach(var candidate in roads)
            {
                if(candidate.Kind!=RoadKind.Main)continue;
                float d=candidate.DistanceToCentre(point);if(d<best){best=d;road=candidate;}
            }
            if(road==null) { if(contact)Finish();return; }
            SplineUtility.GetNearestPoint(road.Container.Spline,(float3)road.Container.transform.InverseTransformPoint(point),out float3 nearest,out _,4,2);
            center=ground.OnGround(road.Container.transform.TransformPoint(nearest),0.1f);
            // Leave room for rows to stagger while keeping the outside columns on the sidewalks.
            float rowStagger = road.SidewalkWidth * 0.2f;
            float sidewalkInset = Mathf.Min(RunnerRadius, road.SidewalkWidth * 0.5f);
            float halfSpan = road.HalfWidth + road.SidewalkWidth - sidewalkInset - rowStagger;
            float columnSpacing = halfSpan * 2f / (Columns - 1);
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var rotation = Quaternion.LookRotation(forward);
            // The ★ skill (growth tree) runs straight through the crew.
            bool pushRider = contact && !playerBody.isKinematic && playerShape.enabled && !rider.IsCarried && !rider.IsRecovering
                && !rider.IsStarActive;
            Bounds riderBounds = pushRider ? playerShape.bounds : default;
            for(int i=0;i<runners.Length;i++)
            {
                int column = i % Columns;
                int row = i / Columns;
                float rowOffset = row - (Rows - 1) * 0.5f;
                float lateral = (column - (Columns - 1) * 0.5f) * columnSpacing + rowOffset * rowStagger;
                float zigzag = ((column + row) % 2 == 0 ? -0.12f : 0.12f) * rowSpacing;
                float longitudinal = rowOffset * rowSpacing + zigzag;
                var pos = center + right * lateral - forward * longitudinal;
                runnerStarts[i] = runners[i].position;
                if (pushRider) pos = YieldToBlockedRider(runnerStarts[i], pos, forward, riderBounds);
                pos = ground.OnGround(pos, 0.1f);
                runners[i].SetPositionAndRotation(pos, rotation);
                if (contact) ThrowCars(runnerStarts[i], pos, forward);
            }
            if (pushRider) PushRider(riderBounds);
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
            float outwardStep = Mathf.Min(overlap, speed * Time.fixedDeltaTime);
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
                for (int i = 0; i < hits; i++) ThrowCar(sweeps[i].collider, forward);
            }
            int count = Physics.OverlapCapsuleNonAlloc(position + Vector3.up * RunnerRadius, position + Vector3.up * RunnerUpperSphere,
                RunnerRadius, overlaps, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) ThrowCar(overlaps[i], forward);
        }

        private void ThrowCar(Collider target, Vector3 forward)
        {
            var body = target.attachedRigidbody;
            if (body == null || !body.TryGetComponent<TrafficCar>(out var car) || car.IsWrecked) return;
            var away = Vector3.ProjectOnPlane(body.position - center, Vector3.up).normalized;
            car.TryThrow((forward * 0.7f + away * 0.6f).normalized * speed * carThrowMultiplier + Vector3.up * speed * carLiftMultiplier,
                UnityEngine.Random.onUnitSphere * Mathf.PI * 2f);
        }
        private void Finish(){
            GetComponent<HazardSlot>()?.CompleteEncounter();running=false;spent=true;foreach(var runner in runners)if(runner!=null)runner.gameObject.SetActive(false);}
        private void OnDisable()=>Finish();
    }
}
