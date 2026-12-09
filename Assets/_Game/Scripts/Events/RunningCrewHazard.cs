using UnityEngine;
using UnityEngine.Splines;
using Unity.Mathematics;
namespace DeliveryRider
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RunningCrewHazard : MonoBehaviour, IPlacedHazard
    {
        [SerializeField] private Transform[] runners = System.Array.Empty<Transform>();
        [SerializeField] private float speedMultiplier = 1.2f, disappearDistance = 20f;
        [UnityEngine.Serialization.FormerlySerializedAs("spawnBehind")]
        [SerializeField, Min(0.1f)] private float spawnAhead = 15f;
        [SerializeField] private float rowSpacing = 1.1f, pushAcceleration = 45f;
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
        private int path = -1;
        private float along, speed, retryAt;
        private bool running, spent, pushed;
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
            if (rider == null || traffic == null || ground == null || runners.Length != 18) { enabled = false; return; }
            playerBody = rider.GetComponent<Rigidbody>(); playerShape = rider.GetComponent<CapsuleCollider>();
            roads = new RoadSurface[ground.Roads.Count]; for (int i=0;i<roads.Length;i++) roads[i]=ground.Roads[i];
            zones = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            models = GetComponentsInChildren<CharacterModelVisual>(true);
            foreach(var runner in runners) runner.gameObject.SetActive(false);
        }
        private bool Touching() => Physics.ComputePenetration(trigger, transform.position, transform.rotation, playerShape, playerShape.transform.position, playerShape.transform.rotation, out _, out _);
        private void Update()
        {
            if (session == null) return;
            foreach(var model in models ?? System.Array.Empty<CharacterModelVisual>()) model.SetPaused(session.IsPaused || session.IsSettled);
            if (session.IsSettled) Finish();
        }
        private void FixedUpdate()
        {
            if (rider == null || session.IsPaused || session.IsSettled) return;
            if (!running)
            {
                if (spent) { if (!Touching()) spent = false; return; }
                if (Time.time >= retryAt && Touching()) { retryAt=Time.time+0.5f; Begin(); }
                return;
            }
            if (Vector3.Distance(center, rider.transform.position) >= disappearDistance) { Finish(); return; }
            float travel = speed * Time.fixedDeltaTime;
            for(int guard=0;travel>0f && guard<12;guard++)
            {
                var lane=traffic.Path(path);
                float step=Mathf.Min(travel,Mathf.Max(0f,lane.length-along)); along+=step; travel-=step;
                if(along<lane.length-0.001f) break;
                int next=NextPath(path); if(next<0) { Finish(); return; } path=next; along=0f;
            }
            traffic.Sample(path,along,out var point,out var forward);
            if(!traffic.IsPathOpen(path) || !zones.PointOpen(point)) { Finish(); return; }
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
            float width=(road.HalfWidth+road.SidewalkWidth)*2f-0.8f;
            var right=Vector3.Cross(Vector3.up,forward).normalized;
            pushed=false;
            for(int i=0;i<runners.Length;i++)
            {
                var before=runners[i].position;
                var pos=center+right*((i%6-2.5f)*width/5f)-forward*((i/6-1f)*rowSpacing);
                pos=ground.OnGround(pos,0.1f);
                runners[i].SetPositionAndRotation(pos,Quaternion.LookRotation(forward));
                if(!contact)continue;
                var delta=pos-before;
                if(delta.sqrMagnitude>0.0001f)
                {
                    int n=Physics.CapsuleCastNonAlloc(before+Vector3.up*.35f,before+Vector3.up*1.5f,.35f,delta.normalized,sweeps,delta.magnitude,HazardPhysics.Everything,QueryTriggerInteraction.Ignore);
                    for(int j=0;j<n;j++)Push(sweeps[j].collider,forward);
                }
                int count=Physics.OverlapCapsuleNonAlloc(pos+Vector3.up*.35f,pos+Vector3.up*1.5f,.35f,overlaps,HazardPhysics.Everything,QueryTriggerInteraction.Ignore);
                for(int j=0;j<count;j++)Push(overlaps[j],forward);
            }
        }
        private void Push(Collider target,Vector3 forward)
        {
            var body=target.attachedRigidbody;if(body==null)return;
            if(body==playerBody && !pushed)
            {
                pushed=true;
                // The ★ skill keeps the rider's speed; 근육맨 발판 turns a jump at this moment into a high step.
                if(rider.IsStarActive || rider.TryMuscleStep(this)) return;
                float missing=Mathf.Max(0f,speed-Vector3.Dot(body.linearVelocity,forward));
                body.AddForce(forward*Mathf.Min(missing,pushAcceleration*Time.fixedDeltaTime),ForceMode.VelocityChange);
            }
            else if(body.TryGetComponent<TrafficCar>(out var car) && !car.IsWrecked)
            {
                var away=Vector3.ProjectOnPlane(body.position-center,Vector3.up).normalized;
                car.TryThrow((forward*.7f+away*.6f).normalized*speed*carThrowMultiplier+Vector3.up*speed*carLiftMultiplier,UnityEngine.Random.onUnitSphere*Mathf.PI*2f);
            }
        }
        private void Finish(){
            GetComponent<HazardSlot>()?.CompleteEncounter();running=false;spent=true;foreach(var runner in runners)if(runner!=null)runner.gameObject.SetActive(false);}
        private void OnDisable()=>Finish();
    }
}
