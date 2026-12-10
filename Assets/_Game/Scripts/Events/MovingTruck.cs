using UnityEngine;

namespace DeliveryRider
{
    // The truck of MovingTruckEvent. A kinematic body that drives the traffic lanes without stopping for signals, cars or
    // the rider, and at each junction takes the turn that keeps it near the rider. It throws the rider and walkers aside
    // like a car that never brakes, and sends every traffic car it touches flying, faster the faster it drives (both
    // bodies are kinematic, so the truck looks for cars itself instead of waiting for a collision). Cargo drops from
    // the Rear point.
    [RequireComponent(typeof(Rigidbody))]
    public sealed partial class MovingTruck : MonoBehaviour
    {
        [SerializeField] private Transform rear;
        [Header("Driving (test values)")]
        [SerializeField, Min(0.1f)] private float acceleration = 5f;
        [SerializeField, Min(1f)] private float turnRate = 120f;
        [Tooltip("Share of junction choices made at random instead of toward the rider.")]
        [SerializeField, Range(0f, 1f)] private float wander = 0.25f;
        [Header("Hit (test values)")]
        [SerializeField, Min(0f)] private float hitSpeed = 12f;
        [SerializeField, Min(0f)] private float hitLift = 6f;
        [SerializeField, Min(0.1f)] private float hitRecovery = 1.2f;
        [Header("Throwing cars (test values)")]
        [Tooltip("A thrown car's speed forward and away from the truck, per m/s of truck speed.")]
        [SerializeField, Min(0f)] private float carThrowPerSpeed = 1.6f;
        [Tooltip("A thrown car's upward speed, per m/s of truck speed.")]
        [SerializeField, Min(0f)] private float carLiftPerSpeed = 0.9f;
        [Tooltip("A thrown car's spin in turns per second, picked at random between these.")]
        [SerializeField] private Vector2 carSpinTurns = new Vector2(1f, 3f);
        private const float CarReach = 0.4f, ThrowMinimumSpeed = 2f;
        private readonly Collider[] carHits = new Collider[16];
        private BoxCollider box;

        private Rigidbody body;
        private TrafficNetwork network;
        private Transform target;
        private System.Random random;
        private int path = -1;
        private float distance, speed;
        private WetMudHazard.GroundMotion mudMotion;

        public Transform Rear => rear;
        public float TargetSpeed { get; set; }
        public Vector3 Velocity { get; private set; }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            box = GetComponent<BoxCollider>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            PrepareVisual();
        }

        public void Begin(TrafficNetwork owner, int startPath, float startDistance, Transform follow, int seed, float startSpeed)
        {
            network = owner;
            target = follow;
            random = new System.Random(seed);
            path = startPath;
            distance = startDistance;
            speed = TargetSpeed = startSpeed;
            network.Sample(path, distance, out var position, out var forward);
            var rotation = Quaternion.LookRotation(forward, Vector3.up);
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
        }

        private void FixedUpdate()
        {
            if (network == null || path < 0) return;
            truckImpact.Begin();
            float dt = Time.fixedDeltaTime;
            float axle = box.size.z * 0.38f;
            network.Sample(path, distance + axle, out var frontFeet, out _);
            network.Sample(path, distance - axle, out var rearFeet, out _);
            speed = Mathf.MoveTowards(speed, TargetSpeed * mudMotion.AtAxles(frontFeet, rearFeet, dt), acceleration * dt);
            distance += speed * dt;
            for (int guard = 0; guard < 8 && distance > network.Path(path).length; guard++)
            {
                int next = Next();
                if (next < 0)
                {
                    // A dead end: wait at the end of the lane.
                    distance = network.Path(path).length;
                    speed = 0f;
                    break;
                }
                distance -= network.Path(path).length;
                path = next;
            }
            network.Sample(path, distance, out var position, out var forward);
            Velocity = (position - body.position) / dt;
            body.MovePosition(position);
            // Ease the long body through junction connectors instead of snapping to each segment.
            var rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(forward, Vector3.up), turnRate * dt);
            body.MoveRotation(rotation);
            ThrowCars(position, rotation);
        }

        // Every car inside the truck's box (a little enlarged) flies off forward and away from the truck, spinning.
        private void ThrowCars(Vector3 position, Quaternion rotation)
        {
            if (box == null || random == null || speed < ThrowMinimumSpeed) return;
            var scale = transform.lossyScale;
            var center = position + rotation * Vector3.Scale(box.center, scale);
            var half = Vector3.Scale(box.size, scale) * 0.5f + Vector3.one * CarReach;
            int count = Physics.OverlapBoxNonAlloc(center, half, carHits, rotation, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            var ahead = rotation * Vector3.forward;
            for (int i = 0; i < count; i++)
            {
                var other = carHits[i].attachedRigidbody;
                if (other == null || !other.TryGetComponent<TrafficCar>(out var car) || car.IsWrecked) continue;
                var away = Vector3.ProjectOnPlane(car.transform.position - position, Vector3.up);
                if (away.sqrMagnitude < 0.0001f) away = rotation * Vector3.right;
                var push = (ahead * 0.7f + away.normalized * 0.6f).normalized;
                var axis = new Vector3((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f);
                if (axis.sqrMagnitude < 0.01f) axis = Vector3.right;
                float turns = Mathf.Lerp(carSpinTurns.x, carSpinTurns.y, (float)random.NextDouble());
                car.TryThrow(push * (speed * carThrowPerSpeed) + Vector3.up * (speed * carLiftPerSpeed), axis.normalized * (turns * 2f * Mathf.PI));
            }
        }

        // The turn whose lane ends closest to the rider; connectors are short, so the lane after them is what counts.
        private int Next()
        {
            var current = network.Path(path);
            if (current.next.Length == 0) return -1;
            if (target == null || random.NextDouble() < wander) return network.ChooseNext(path, random);
            int best = -1;
            float bestDistance = float.MaxValue;
            foreach (int option in current.next)
            {
                // Closed zones are off limits to the truck as to every car.
                if (!network.IsPathOpen(option)) continue;
                float score = EndDistance(option);
                foreach (int after in network.Path(option).next) score = Mathf.Min(score, EndDistance(after));
                if (score < bestDistance) { bestDistance = score; best = option; }
            }
            return best;
        }

        private float EndDistance(int lane)
        {
            var points = network.Path(lane).points;
            return points.Length == 0 ? float.MaxValue : (points[points.Length - 1] - target.position).sqrMagnitude;
        }

        private readonly ImpactAttack truckImpact = new ImpactAttack();
        private void OnCollisionEnter(Collision collision) => Hit(collision);
        private void OnCollisionStay(Collision collision) => Hit(collision);

        private void Hit(Collision collision)
        {
            if (speed < 2f) return;
            var other = collision.collider;
            var away = Vector3.ProjectOnPlane(other.transform.position - body.position, Vector3.up);
            var push = (transform.forward * 0.7f + away.normalized * 0.6f).normalized;
            var rider = other.GetComponentInParent<RiderMotor>();
            if (rider != null)
            {
                if (rider.TryTrafficCrash(push * hitSpeed + Vector3.up * hitLift, hitRecovery, this))
                    RiderIncidentVfx.PlayVehicleHit(rider, collision, push);
                return;
            }
            truckImpact.TryHit(this, ImpactAttack.Owner(other), ImpactKind.Traffic,
                collision.contactCount > 0 ? collision.GetContact(0).point : other.bounds.center,
                push * hitSpeed * 0.7f + Vector3.up * hitLift * 0.7f);
        }
    }
}
