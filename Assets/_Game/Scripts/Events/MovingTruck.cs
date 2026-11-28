using UnityEngine;

namespace DeliveryRider
{
    // The truck of MovingTruckEvent. A kinematic body that drives the traffic lanes without stopping for signals, cars or
    // the rider, and at each junction takes the turn that keeps it near the rider. It throws the rider and walkers aside
    // like a car that never brakes. Cargo drops from the Rear point.
    [RequireComponent(typeof(Rigidbody))]
    public sealed class MovingTruck : MonoBehaviour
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

        private Rigidbody body;
        private TrafficNetwork network;
        private Transform target;
        private System.Random random;
        private int path = -1;
        private float distance, speed;

        public Transform Rear => rear;
        public float TargetSpeed { get; set; }
        public Vector3 Velocity { get; private set; }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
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
            float dt = Time.fixedDeltaTime;
            speed = Mathf.MoveTowards(speed, TargetSpeed, acceleration * dt);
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
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(forward, Vector3.up), turnRate * dt));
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
                rider.TryTrafficCrash(push * hitSpeed + Vector3.up * hitLift, hitRecovery);
                return;
            }
            var person = other.GetComponentInParent<TrafficPedestrian>();
            if (person != null) person.TryHazardKnock(push * hitSpeed * 0.7f + Vector3.up * hitLift * 0.7f);
        }
    }
}
