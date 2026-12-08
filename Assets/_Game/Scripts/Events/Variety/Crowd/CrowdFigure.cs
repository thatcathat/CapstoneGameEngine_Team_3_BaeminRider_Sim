using System;
using UnityEngine;

namespace DeliveryRider
{
    // events-trial Crowd pack: one person, animal or prop in a crowd event. The event moves it while it stands; a punch
    // (or a flying neighbour) knocks it into a short physical flight, after which it lies, gets up and is the event's again.
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CrowdFigure : MonoBehaviour, IPunchable
    {
        public enum State { Standing, Flying, Down, Rising }
        [SerializeField] private Transform model;
        [Tooltip("Rider contact sphere, this high above the feet.")]
        [SerializeField, Min(0f)] private float centerHeight = 0.9f;
        [SerializeField, Min(0.05f)] private float contactRadius = 0.45f;
        [Header("Punch and flight (test values)")]
        [SerializeField] private bool knockOnPunch = true;
        [SerializeField, Min(0f)] private float punchSpeed = 9f;
        [SerializeField, Min(0f)] private float punchLift = 5f;
        [SerializeField, Min(0f)] private float spin = 9f;
        [Tooltip("Flights fall this many times faster than normal gravity (snappier arcs).")]
        [SerializeField, Min(1f)] private float flightGravityScale = 1.6f;
        [SerializeField, Min(0f)] private float downSeconds = 1.2f;
        [SerializeField, Min(0.05f)] private float riseSeconds = 0.35f;
        [Tooltip("A flying figure hitting a standing one at least this fast knocks it over too.")]
        [SerializeField, Min(0f)] private float bowlSpeed = 3f;
        [Tooltip("Props (barrier pieces, bikes) disappear after landing instead of getting up.")]
        [SerializeField] private bool vanishAfterKnock;
        [Tooltip("Optional tall box for low figures: the rider's punch only reaches 1-2.8 m above the ground. The rider's "
            + "body passes through it; it is off during a flight.")]
        [SerializeField] private Collider punchReach;
        private readonly RaycastHit[] hits = new RaycastHit[8];
        private Collider ignoredRider;
        private bool passThrough;
        private Collider[] shapes;
        private Rigidbody body;
        private State state;
        private float stateAt;
        private Quaternion riseFrom, riseTo;
        private Vector3 modelRest;
        private bool restKnown;

        // Raised before the punch knocks it (the event may turn the knock off or react).
        public event Action<CrowdFigure, Vector3> Punched;
        public State Current => state;
        public bool Standing => state == State.Standing && gameObject.activeInHierarchy;
        public bool Shown => gameObject.activeSelf;
        public Vector3 Feet => Body.position;
        public Vector3 Center => Body.position + Vector3.up * centerHeight;
        public float ContactRadius => contactRadius;
        public float CenterHeight => centerHeight;
        public bool KnockOnPunch { get => knockOnPunch; set => knockOnPunch = value; }
        private Rigidbody Body => body != null ? body : body = GetComponent<Rigidbody>();

        private void Awake()
        {
            RememberRest();
            Hold();
        }

        private void OnEnable() => ApplyIgnore();

        // The rider's body ignores the punch box (or, wholeBody, every collider: sheep the rider plows through).
        // Unity forgets ignored pairs when a collider is switched off, so this is applied again on every show.
        public void IgnoreRider(Collider rider, bool wholeBody)
        {
            ignoredRider = rider;
            passThrough |= wholeBody;
            ApplyIgnore();
        }

        private void ApplyIgnore()
        {
            if (ignoredRider == null || !gameObject.activeInHierarchy) return;
            shapes ??= GetComponentsInChildren<Collider>(true);
            foreach (var shape in shapes)
                if (shape != null && shape.enabled && (passThrough || shape == punchReach)) Physics.IgnoreCollision(ignoredRider, shape, true);
        }

        private void RememberRest()
        {
            if (restKnown || model == null) return;
            modelRest = model.localPosition;
            restKnown = true;
        }

        public void Show(Vector3 feet, Quaternion facing)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            Hold();
            transform.SetPositionAndRotation(feet, facing);
            Body.position = feet;
            Body.rotation = facing;
            Pose(0f, 0f);
        }

        public void Hide() { if (gameObject.activeSelf) gameObject.SetActive(false); }

        public void MoveTo(Vector3 feet, Quaternion facing)
        {
            if (state != State.Standing || !gameObject.activeInHierarchy) return;
            Body.MovePosition(feet);
            Body.MoveRotation(facing);
        }

        // Walks toward a point at most `speed` metres per second this physics step; true once there.
        public bool StepToward(Vector3 target, float speed, RoadNetwork ground)
        {
            var feet = Feet;
            var delta = CrowdKit.Flat(target - feet);
            float step = speed * Time.fixedDeltaTime;
            bool arrived = delta.magnitude <= step;
            var next = arrived ? target : feet + delta.normalized * step;
            MoveTo(CrowdKit.Ground(ground, next), CrowdKit.Facing(delta, transform.rotation));
            return arrived;
        }

        public void Pose(float bob, float lean)
        {
            if (model == null) return;
            RememberRest();
            model.localPosition = modelRest + Vector3.up * bob;
            model.localRotation = Quaternion.Euler(lean, 0f, 0f);
        }

        public bool Knock(Vector3 velocity)
        {
            if (!gameObject.activeInHierarchy || state == State.Flying) return false;
            var b = Body;
            b.isKinematic = false;
            b.useGravity = true;
            b.constraints = RigidbodyConstraints.None;
            b.linearVelocity = velocity;
            b.angularVelocity = UnityEngine.Random.onUnitSphere * spin;
            if (punchReach != null) punchReach.enabled = false;
            Pose(0f, 0f);
            state = State.Flying;
            stateAt = Time.time;
            return true;
        }

        public bool KnockToward(Vector3 direction, float scale = 1f)
        {
            var flat = CrowdKit.Flat(direction);
            if (flat.sqrMagnitude < 0.0001f) flat = -transform.forward;
            return Knock(flat.normalized * punchSpeed * scale + Vector3.up * punchLift * scale);
        }

        public bool ReceivePunch(Vector3 direction)
        {
            if (!Standing) return false;
            Punched?.Invoke(this, direction);
            if (knockOnPunch) KnockToward(direction);
            return true;
        }

        private void FixedUpdate()
        {
            float age = Time.time - stateAt;
            switch (state)
            {
                case State.Flying:
                    body.AddForce(Physics.gravity * (flightGravityScale - 1f), ForceMode.Acceleration);
                    if ((age > 0.35f && body.linearVelocity.sqrMagnitude < 0.6f) || age > 3.5f || body.position.y < -30f) Lie();
                    break;
                case State.Down:
                    if (age < downSeconds) break;
                    if (vanishAfterKnock) { Hold(); Hide(); break; }
                    Rise();
                    break;
                case State.Rising:
                    float t = Mathf.Clamp01(age / riseSeconds);
                    body.MoveRotation(Quaternion.Slerp(riseFrom, riseTo, t));
                    if (t >= 1f) state = State.Standing;
                    break;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (state != State.Flying || collision.relativeVelocity.magnitude < bowlSpeed) return;
            var other = collision.collider.GetComponentInParent<CrowdFigure>();
            if (other == null || other == this || !other.Standing) return;
            other.Knock(body.linearVelocity * 0.7f + Vector3.up * 2.5f);
        }

        private void Lie()
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            body.useGravity = false;
            state = State.Down;
            stateAt = Time.time;
        }

        private void Rise()
        {
            var forward = CrowdKit.Flat(transform.forward);
            if (forward.sqrMagnitude < 0.01f) forward = CrowdKit.Flat(transform.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            riseFrom = body.rotation;
            riseTo = Quaternion.LookRotation(forward.normalized);
            body.position = GroundBelow(body.position);
            state = State.Rising;
            stateAt = Time.time;
        }

        private Vector3 GroundBelow(Vector3 p)
        {
            int count = Physics.RaycastNonAlloc(p + Vector3.up * 1.5f, Vector3.down, hits, 6f, HazardPhysics.Everything, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            var result = p;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].rigidbody != null || hits[i].normal.y < 0.5f || hits[i].distance >= best) continue;
                best = hits[i].distance;
                result = hits[i].point;
            }
            return result;
        }

        private void Hold()
        {
            var b = Body;
            if (!b.isKinematic)
            {
                b.linearVelocity = Vector3.zero;
                b.angularVelocity = Vector3.zero;
                b.isKinematic = true;
            }
            b.useGravity = false;
            b.constraints = RigidbodyConstraints.FreezeRotation;
            state = State.Standing;
            if (punchReach != null && !punchReach.enabled) punchReach.enabled = true;
            ApplyIgnore();
        }

        private void OnDisable() { if (state != State.Standing) Hold(); }
    }
}
