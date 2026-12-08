using UnityEngine;

namespace DeliveryRider
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class FoodThief : MonoBehaviour, IPunchable
    {
        [Tooltip("Flight speed relative to the rider's base running speed, before inline/chicken modifiers.")]
        [SerializeField, Min(0.1f)] private float speedMultiplier = 1.1f;
        [Tooltip("Pigeon body height above the terrain, kept within the rider's standing punch range.")]
        [SerializeField, Min(0.5f)] private float flightHeight = 1.6f;
        [Tooltip("How quickly the pigeon corrects its height after a slope or contact, in inverse seconds.")]
        [SerializeField, Min(1f)] private float heightFollowSpeed = 10f;
        private Rigidbody body;
        private DeliverySession session;
        private RiderMotor rider;
        private RoadNetwork ground;
        private Vector3[] route;
        private Vector3 flightStart;
        private int waypoint;
        private float speed;
        private double expiresAt;
        private bool carryingFood;
        private System.Action attackBlocked;
        public float FlightHeight => Mathf.Max(0.5f, flightHeight);
        public float SpeedMultiplier => Mathf.Max(0.1f, speedMultiplier);
        public bool Finished { get; private set; }
        private void Awake() => body = GetComponent<Rigidbody>();
        public void Rest()
        {
            attackBlocked = null;
            if (body == null) body = GetComponent<Rigidbody>();
            session = null;
            route = null;
            carryingFood = false;
            Finished = true;
            if (body != null && !body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
            // Stay on the perch instead of drifting upward after touching its pole.
            if (body != null) body.isKinematic = true;
            var bag = transform.Find("StolenFood");
            if (bag != null) bag.gameObject.SetActive(false);
        }

        // The perched/swooping pigeon can be punched before it has stolen anything.
        public void PrepareAttack(System.Action onBlocked)
        {
            Rest();
            attackBlocked = onBlocked;
        }
        public void Initialize(DeliverySession owner, Transform[] points, float moveSpeed, float lifetime,
            bool hasStolenFood = true, RoadNetwork groundNetwork = null)
        {
            attackBlocked = null;
            session = owner;
            rider = owner != null && owner.Player != null ? owner.Player.GetComponent<RiderMotor>() : null;
            ground = groundNetwork != null ? groundNetwork : FindFirstObjectByType<RoadNetwork>();
            // The swoop places the transform directly. Start physics there and discard any upward collision impulse.
            body.position = transform.position;
            body.isKinematic = false;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            flightStart = body.position;
            carryingFood = hasStolenFood;
            // A thief may be reused by a hazard slot, so every run starts from the first waypoint.
            Finished = false;
            waypoint = 0;
            var bag = transform.Find("StolenFood");
            if (bag != null) bag.gameObject.SetActive(carryingFood);
            speed = Mathf.Max(0.1f, moveSpeed);
            expiresAt = Time.timeAsDouble + Mathf.Max(1f, lifetime);
            route = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++) route[i] = points[i].position;
        }
        private void Update()
        {
            if (Finished || session == null) return;
            if (session.IsSettled || (carryingFood && (!session.IsChasingFood || session.Target != transform)) ||
                Time.timeAsDouble >= expiresAt || transform.position.y < -3f ||
                (transform.position - session.Player.position).sqrMagnitude > 3600f) Escape();
        }
        private void FixedUpdate()
        {
            if (Finished || session == null || route == null || session.IsPaused || session.IsSettled) return;
            // Consume reached points without skipping height control for a physics step.
            while (waypoint < route.Length && Vector3.ProjectOnPlane(route[waypoint] - body.position, Vector3.up).sqrMagnitude < 0.36f)
                waypoint++;
            if (waypoint >= route.Length) { Escape(); return; }
            var direction = Vector3.ProjectOnPlane(route[waypoint] - body.position, Vector3.up);
            var from = waypoint > 0 ? route[waypoint - 1] : flightStart;
            var segment = Vector3.ProjectOnPlane(route[waypoint] - from, Vector3.up);
            float progress = Mathf.Clamp01(Vector3.Dot(body.position - from, segment) / Mathf.Max(0.0001f, segment.sqrMagnitude));
            float height = Mathf.Lerp(from.y, route[waypoint].y, progress);
            if (ground != null)
            {
                // OnGround samples only terrain chunks, so a car, roof or the rider cannot lift the flight plane.
                // Use route height as the missing-terrain fallback, never current height + lift every frame.
                var sample = new Vector3(body.position.x, height - FlightHeight, body.position.z);
                height = ground.OnGround(sample, FlightHeight).y;
            }
            direction.Normalize();
            float moveSpeed = rider != null ? Mathf.Max(0.1f, rider.BaseSpeed) * SpeedMultiplier : speed;
            float rise = Mathf.Clamp((height - body.position.y) * heightFollowSpeed, -moveSpeed, moveSpeed);
            body.linearVelocity = new Vector3(direction.x * moveSpeed, rise, direction.z * moveSpeed);
            body.MoveRotation(Quaternion.LookRotation(direction));
        }
        // The thief is caught by a punch, not by running into it.
        public bool ReceivePunch(Vector3 direction)
        {
            if (attackBlocked != null)
            {
                var blocked = attackBlocked;
                attackBlocked = null;
                blocked();
                return true;
            }
            if (Finished || session == null) return false;
            if (carryingFood && !session.TryRecoverFood(transform)) return false;
            Finished = true;
            gameObject.SetActive(false);
            return true;
        }
        private void Escape()
        {
            if (Finished) return;
            Finished = true;
            if (session != null && (!carryingFood || !session.TryDropStolenFood(transform)))
                session.RequireReplacement(transform);
            gameObject.SetActive(false);
        }
        private void OnDisable()
        {
            attackBlocked = null;
            Finished = true;
            if (session != null) session.RequireReplacement(transform);
        }
    }
}
