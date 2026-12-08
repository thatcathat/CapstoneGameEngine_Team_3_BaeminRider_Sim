using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#86 급정거 버스): a green city bus driving the traffic lanes. Ride in its wake (the streaks
    // behind it) and the rider goes faster. But with the rider close behind it now and then flashes its brake lights and
    // slams to a stop: a rider still tailgating smacks into its back, sticks there, slides down and drops off. Cars that
    // run into it get knocked aside. Order 60: after RiderMotor, so the stuck rider's placement wins each physics step.
    // Every number here is a test value.
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    [DefaultExecutionOrder(60)]
    public sealed class SuddenBrakeBusHazard : MonoBehaviour, IPlacedHazard
    {
        private enum Phase { Driving, Warning, Braking, Stopped }

        [SerializeField] private TrafficLaneLink lanes;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Color paint = new Color(0.2f, 0.62f, 0.33f);
        [SerializeField] private Renderer brakeLights;
        [Tooltip("Streaks behind the bus that show where its wake is.")]
        [SerializeField] private ParticleSystem wake;
        [Header("Driving")]
        [SerializeField, Min(0.1f)] private float cruiseSpeed = 10f;
        [SerializeField, Min(0.1f)] private float acceleration = 3f;
        [SerializeField, Min(0.1f)] private float carBraking = 7f;
        [SerializeField, Min(0f)] private float followGap = 4f;
        [SerializeField, Min(1f)] private float laneReach = 40f;
        [SerializeField, Min(1f)] private float turnRate = 90f;
        [Header("Wake (use it)")]
        [SerializeField, Min(0f)] private float wakeLength = 10f;
        [SerializeField, Min(0f)] private float wakeHalfWidth = 1.5f;
        [SerializeField, Min(1f)] private float wakeBoost = 1.45f;
        [SerializeField, Min(0f)] private float wakeRate = 40f;
        [Header("Sudden stop")]
        [SerializeField] private Vector2 brakeInterval = new Vector2(5f, 9f);
        [Tooltip("The bus only slams on with the rider within this distance behind it.")]
        [SerializeField, Min(1f)] private float brakeRange = 16f;
        [SerializeField, Min(0f)] private float warnSeconds = 0.4f;
        [SerializeField, Min(1f)] private float brakeDeceleration = 30f;
        [SerializeField, Min(0f)] private float stopSeconds = 1.6f;
        [Header("Smack")]
        [Tooltip("Closing speed into the bus's back that sticks the rider to it.")]
        [SerializeField, Min(0f)] private float smackSpeed = 3f;
        [SerializeField, Min(0.1f)] private float smackSeconds = 0.9f;
        [SerializeField] private Vector2 slideHeight = new Vector2(1.8f, 1.05f);
        [SerializeField, Min(0f)] private float fallBack = 3f;
        [SerializeField, Min(0f)] private float fallUp = 2f;
        [SerializeField, Min(0.1f)] private float fallRecovery = 0.6f;
        [Header("Knocking")]
        [SerializeField, Min(0f)] private float carKnock = 5f;
        [SerializeField, Min(0f)] private float carLift = 4f;
        [SerializeField, Min(0f)] private float riderKnockLift = 3f;
        [SerializeField] private string smackSound = "vehicle_hit";

        private readonly Collider[] carHits = new Collider[16];
        private DeliverySession session;
        private TrafficNetwork network;
        private RiderMotor rider;
        private Rigidbody riderBody;
        private Rigidbody body;
        private BoxCollider box;
        private HazardSlot slot;
        private System.Random random;
        private Phase phase;
        private int path = -1, nextPath = -1, scanFrame;
        private float distance, speed, phaseAt, nextBrakeAt, smackAt = -1f;
        private float halfLength, halfWidth;
        private Vector3 smackLocal;

        private bool CanStrike => slot == null || slot.StrikeAllowed;

        public void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate spot) => session = owner;

        private void Start()
        {
            body = GetComponent<Rigidbody>();
            box = GetComponent<BoxCollider>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            slot = GetComponent<HazardSlot>();
            network = lanes != null ? lanes.Network : null;
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            riderBody = rider != null ? rider.GetComponent<Rigidbody>() : null;
            halfLength = box.size.z * 0.5f;
            halfWidth = box.size.x * 0.5f;
            random = new System.Random(System.Environment.TickCount ^ GetInstanceID());
            if (bodyRenderer != null)
            {
                var block = new MaterialPropertyBlock();
                bodyRenderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", paint);
                bodyRenderer.SetPropertyBlock(block);
            }
            if (rider == null || network == null || !FindLane()) { gameObject.SetActive(false); return; }
            network.Sample(path, distance, out var position, out var forward);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            body.position = position;
            body.rotation = transform.rotation;
            ScheduleBrake();
        }

        // The nearest point on an open, ordinary lane.
        private bool FindLane()
        {
            float best = laneReach * laneReach;
            for (int i = 0; i < network.PathCount; i++)
            {
                var lane = network.Path(i);
                if (lane.IsConnector || !network.IsPathOpen(i)) continue;
                for (int p = 0; p < lane.points.Length; p++)
                {
                    float d = (lane.points[p] - transform.position).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    path = i;
                    distance = lane.cumulative.Length > p ? lane.cumulative[p] : 0f;
                }
            }
            if (path >= 0) nextPath = network.ChooseNext(path, random);
            return path >= 0;
        }

        private void ScheduleBrake() => nextBrakeAt = Time.time + Mathf.Lerp(brakeInterval.x, brakeInterval.y, (float)random.NextDouble());

        private void Enter(Phase next) { phase = next; phaseAt = Time.time; }

        private void FixedUpdate()
        {
            if (network == null || path < 0) return;
            if (session.IsPaused || session.IsSettled) { speed = 0f; return; }
            float dt = Time.fixedDeltaTime;
            var local = transform.InverseTransformPoint(riderBody.position);
            bool behind = local.z < -halfLength && Mathf.Abs(local.x) < halfWidth + 2f && Mathf.Abs(local.y) < 3f;
            switch (phase)
            {
                case Phase.Driving:
                    float room = RoomAhead();
                    speed = Mathf.MoveTowards(speed, Mathf.Min(cruiseSpeed, room), (speed > room ? carBraking : acceleration) * dt);
                    if (Time.time >= nextBrakeAt && CanStrike && behind && local.z > -halfLength - brakeRange && speed > 4f) Enter(Phase.Warning);
                    break;
                case Phase.Warning:
                    if (Time.time - phaseAt >= warnSeconds) Enter(Phase.Braking);
                    break;
                case Phase.Braking:
                    speed = Mathf.MoveTowards(speed, 0f, brakeDeceleration * dt);
                    if (speed <= 0f) Enter(Phase.Stopped);
                    break;
                case Phase.Stopped:
                    if (smackAt < 0f && Time.time - phaseAt >= stopSeconds) { Enter(Phase.Driving); ScheduleBrake(); }
                    break;
            }
            if ((phase == Phase.Braking || phase == Phase.Stopped) && smackAt < 0f) TrySmack(local);
            Advance(speed * dt, dt);
            Wake(local, behind);
            Smack();
            if (++scanFrame >= 3) { scanFrame = 0; KnockCars(); }
        }

        // Keeps behind the car ahead on this lane or the next one, like the traffic does.
        private float RoomAhead()
        {
            float gap = float.PositiveInfinity;
            float ownLength = network.Path(path).length;
            foreach (var car in network.Cars)
            {
                if (car == null || car.IsWrecked) continue;
                float ahead;
                if (car.PathIndex == path && car.Distance > distance) ahead = car.Distance - distance;
                else if (car.PathIndex == nextPath && nextPath >= 0) ahead = ownLength - distance + car.Distance;
                else continue;
                gap = Mathf.Min(gap, ahead - halfLength - car.Length * 0.5f);
            }
            return float.IsPositiveInfinity(gap) ? cruiseSpeed : Mathf.Sqrt(2f * carBraking * Mathf.Max(0f, gap - followGap));
        }

        private void Advance(float travel, float dt)
        {
            distance += travel;
            for (int guard = 0; guard < 8 && distance > network.Path(path).length; guard++)
            {
                if (nextPath < 0) { distance = network.Path(path).length; speed = 0f; break; }
                distance -= network.Path(path).length;
                path = nextPath;
                nextPath = network.ChooseNext(path, random);
            }
            network.Sample(path, distance, out var position, out var forward);
            body.MovePosition(position);
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(forward, Vector3.up), turnRate * dt));
        }

        // Tailgating pays: a speed boost while the rider rides in the wake.
        private void Wake(Vector3 local, bool behind)
        {
            bool inWake = behind && local.z > -halfLength - wakeLength && Mathf.Abs(local.x) < wakeHalfWidth && speed > 3f && phase == Phase.Driving;
            if (inWake && rider.ReactionState == RiderReactionState.Normal) rider.SetVarietySpeed(this, wakeBoost, 0.25f);
            if (wake == null) return;
            var emission = wake.emission;
            emission.rateOverTimeMultiplier = speed > 3f ? wakeRate : 0f;
        }

        // Riding into the back of the stopping bus: the rider sticks to it.
        private void TrySmack(Vector3 local)
        {
            if (!CanStrike || rider.IsDayHeld) return;
            if (local.z < -halfLength - 0.9f || local.z > -halfLength + 0.2f || Mathf.Abs(local.x) > halfWidth + 0.3f || local.y > 3f) return;
            float closing = Vector3.Dot(rider.ContactVelocity, transform.forward) - speed;
            if (closing < smackSpeed) return;
            if (!rider.TryVarietyHit(this) || !rider.TryBeginDayHold(this)) return;
            smackAt = Time.time;
            smackLocal = new Vector3(Mathf.Clamp(local.x, -halfWidth + 0.3f, halfWidth - 0.3f), 0f, -halfLength - 0.42f);
            AudioManager.Instance?.PlaySFX3D(smackSound, riderBody.position);
        }

        private void Smack()
        {
            if (smackAt < 0f) return;
            float t = (Time.time - smackAt) / smackSeconds;
            if (t >= 1f || !rider.IsDayHeldBy(this))
            {
                rider.EndDayHold(this, -transform.forward * fallBack + Vector3.up * fallUp, fallRecovery);
                smackAt = -1f;
                return;
            }
            // Flat against the back for a beat, then a slow slide down.
            float height = Mathf.Lerp(slideHeight.x, slideHeight.y, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, t)));
            var point = transform.TransformPoint(new Vector3(smackLocal.x, 0f, smackLocal.z)) + Vector3.up * height;
            if (!rider.MoveDayHold(this, point)) smackAt = -1f;
        }

        // Cars that end up inside the bus (running into its back, crossing its path) are knocked aside.
        private void KnockCars()
        {
            var center = body.position + body.rotation * box.center;
            int count = Physics.OverlapBoxNonAlloc(center, box.size * 0.5f + Vector3.one * 0.2f, carHits, body.rotation, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = carHits[i].attachedRigidbody;
                if (other == null || other == body || !other.TryGetComponent<TrafficCar>(out var car) || car.IsWrecked) continue;
                var away = Vector3.ProjectOnPlane(car.transform.position - body.position, Vector3.up);
                if (away.sqrMagnitude < 0.01f) away = transform.right;
                var spin = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 6f;
                car.TryThrow(away.normalized * carKnock + Vector3.up * carLift, spin);
            }
        }

        private void Update()
        {
            if (brakeLights == null) return;
            bool on = phase == Phase.Warning ? Mathf.Repeat(Time.time * 8f, 1f) < 0.5f
                : phase == Phase.Braking || phase == Phase.Stopped || speed < cruiseSpeed * 0.6f;
            if (brakeLights.enabled != on) brakeLights.enabled = on;
        }

        // Driving into the rider from the front or side knocks them down like a car does.
        private void OnCollisionEnter(Collision collision)
        {
            var velocity = transform.forward * speed;
            DayVehicleMotion.Bowl(collision, velocity);
            if (speed < 2f || collision.rigidbody != riderBody || rider.IsDayHeldBy(this)) return;
            var away = Vector3.ProjectOnPlane(riderBody.position - body.position, Vector3.up).normalized;
            if (Vector3.Dot(away, transform.forward) < -0.3f) return;
            rider.TryTrafficCrash((transform.forward * 0.7f + away * 0.6f).normalized * speed + Vector3.up * riderKnockLift, 1.1f, this);
        }

        private void OnDisable()
        {
            if (rider != null) rider.EndDayHold(this);
            smackAt = -1f;
        }
    }
}
