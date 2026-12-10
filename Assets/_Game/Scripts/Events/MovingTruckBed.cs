using UnityEngine;

namespace DeliveryRider
{
    // The moving truck's last load: the landlord asleep on his bed. The bed rolls after the rider, overshoots and turns
    // back, and throws the rider when it runs into them. A punch anywhere on the bed wakes the landlord, who sits up;
    // MovingTruckEvent then ends with its bonus.
    [RequireComponent(typeof(Rigidbody))]
    public sealed class MovingTruckBed : MonoBehaviour, IPunchable
    {
        [SerializeField] private Transform landlord;
        [SerializeField] private Transform[] wheels = System.Array.Empty<Transform>();
        [Header("Rolling (test values)")]
        [SerializeField, Min(0.1f)] private float speed = 6f;
        [SerializeField, Min(0.1f)] private float acceleration = 6f;
        [Tooltip("Degrees per second; a slow turn makes the bed overshoot and come back.")]
        [SerializeField, Min(1f)] private float turnRate = 60f;
        [SerializeField, Min(0.05f)] private float wheelRadius = 0.12f;
        [Header("Hit (test values)")]
        [SerializeField, Min(0f)] private float hitSpeed = 2f;
        [SerializeField, Min(0f)] private float knock = 11f;
        [SerializeField, Min(0f)] private float lift = 8f;
        [SerializeField, Min(0.1f)] private float recovery = 1.4f;
        [Header("Waking (test values)")]
        [SerializeField, Min(0.05f)] private float sitUpSeconds = 0.4f;
        [SerializeField] private float sitUpAngle = 75f;

        public event System.Action Woken;
        public bool IsAwake { get; private set; }

        private Rigidbody body;
        private Collider[] own;
        private DeliverySession session;
        private RiderMotor rider;
        private Vector3 heading = Vector3.forward;
        private Quaternion lying;
        private float current, wokeAt;
        private float sinkFrom = -1f, sinkSeconds = 1f, sinkStartY;
        private IncidentFx fx;
        private Vector3 restPlace, restSize;
        private bool gone;
        private readonly RaycastHit[] hits = new RaycastHit[16];

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            own = GetComponentsInChildren<Collider>();
            if (landlord != null) lying = landlord.localRotation;
            fx = IncidentFx.For(this);
        }

        public void Begin(DeliverySession owner, RiderMotor target, Vector3 direction, float startSpeed)
        {
            session = owner;
            rider = target;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);
            heading = direction.sqrMagnitude > 1e-4f ? direction.normalized : transform.forward;
            current = startSpeed;
            var position = transform.position;
            position.y = Ground(position);
            var rotation = Quaternion.LookRotation(heading, Vector3.up);
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
        }

        public bool ReceivePunch(Vector3 direction)
        {
            if (IsAwake || sinkFrom >= 0f || session == null || session.IsPaused || session.IsSettled) return false;
            IsAwake = true;
            wokeAt = Time.time;
            Woken?.Invoke();
            return true;
        }

        public void Sink(float seconds)
        {
            if (sinkFrom >= 0f) return;
            sinkFrom = Time.time;
            sinkSeconds = Mathf.Max(0.1f, seconds);
            sinkStartY = transform.position.y;
            foreach (var c in own) c.enabled = false;
            restPlace = transform.position;
            restSize = transform.localScale;
        }

        private void FixedUpdate()
        {
            if (rider == null || sinkFrom >= 0f) return;
            float dt = Time.fixedDeltaTime;
            if (IsAwake) current = Mathf.MoveTowards(current, 0f, acceleration * 2f * dt);
            else
            {
                var toRider = Vector3.ProjectOnPlane(rider.transform.position - body.position, Vector3.up);
                if (toRider.sqrMagnitude > 0.04f)
                    heading = Vector3.RotateTowards(heading, toRider.normalized, turnRate * Mathf.Deg2Rad * dt, 0f);
                if (Blocked(heading, Mathf.Max(1.2f, current * 0.6f)))
                {
                    // Turn along a wall toward the clearer side instead of pressing into it.
                    float side = Blocked(Quaternion.Euler(0f, 45f, 0f) * heading, 2f) ? -1f : 1f;
                    heading = Quaternion.Euler(0f, side * turnRate * 2f * dt, 0f) * heading;
                    current = Mathf.MoveTowards(current, speed * 0.3f, acceleration * 2f * dt);
                }
                else current = Mathf.MoveTowards(current, speed, acceleration * dt);
                // Repeated turns let the length drift, and the wall check needs a unit direction.
                heading = Vector3.ProjectOnPlane(heading, Vector3.up);
                heading = heading.sqrMagnitude > 1e-4f ? heading.normalized : transform.forward;
            }
            var position = body.position + heading * current * dt;
            position.y = Ground(position);
            body.MovePosition(position);
            body.MoveRotation(Quaternion.LookRotation(heading, Vector3.up));
            float spin = current * dt / wheelRadius * Mathf.Rad2Deg;
            foreach (var wheel in wheels) if (wheel != null) wheel.Rotate(0f, spin, 0f, Space.Self);
        }

        private void Update()
        {
            if (landlord != null && IsAwake)
                landlord.localRotation = Quaternion.Slerp(lying, lying * Quaternion.Euler(-sitUpAngle, 0f, 0f), Mathf.Clamp01((Time.time - wokeAt) / sitUpSeconds));
            if (sinkFrom < 0f) return;
            float t = (Time.time - sinkFrom) / sinkSeconds;
            if (fx != null) ShowVanish();
            else
            {
                var position = transform.position;
                position.y = sinkStartY - Mathf.Clamp01(t) * 2.5f;
                transform.position = position;
            }
            if (t >= 1f) Destroy(gameObject);
        }

        // Goes the way of the rest of the load: tremble, swell, gone in a cloud. The object is still removed on time.
        private void ShowVanish()
        {
            if (gone || IncidentFx.ShrinkAway(transform, restPlace, restSize, Time.time - sinkFrom)) return;
            gone = true;
            fx.Poof(restPlace, 1f, 1.6f);
            foreach (var part in GetComponentsInChildren<Renderer>()) part.enabled = false;
        }

        // Walls and other fixed things at bed height; curbs, the rider, cargo and walkers do not count.
        private bool Blocked(Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(body.position + Vector3.up * 1f, 0.45f, direction.normalized, hits, distance, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.attachedRigidbody != null || System.Array.IndexOf(own, c) >= 0) continue;
                return true;
            }
            return false;
        }

        private float Ground(Vector3 position)
        {
            int count = Physics.RaycastNonAlloc(position + Vector3.up * 2f, Vector3.down, hits, 6f, 1, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (c.attachedRigidbody != null || System.Array.IndexOf(own, c) >= 0) continue;
                // The highest fixed surface under the bed that it could stand on (not a roof above it).
                if (hits[i].point.y <= position.y + 0.6f) best = Mathf.Max(best, hits[i].point.y);
            }
            return float.IsNegativeInfinity(best) ? position.y : best;
        }

        private void OnCollisionEnter(Collision collision) => Hit(collision);
        private void OnCollisionStay(Collision collision) => Hit(collision);

        private void Hit(Collision collision)
        {
            if (IsAwake || current < hitSpeed || sinkFrom >= 0f) return;
            var target = collision.collider.GetComponentInParent<RiderMotor>();
            if (target == null) return;
            var away = Vector3.ProjectOnPlane(target.transform.position - body.position, Vector3.up).normalized;
            if (target.TryHazardCrash(this, (heading + away).normalized * knock + Vector3.up * lift, recovery))
            {
                if (fx != null) fx.Impact(Vector3.Lerp(body.position + Vector3.up, target.transform.position, .6f), 2.8f, body.position);
                AudioManager.Instance?.PlaySFX("bed_hit");
            }
        }
    }
}
