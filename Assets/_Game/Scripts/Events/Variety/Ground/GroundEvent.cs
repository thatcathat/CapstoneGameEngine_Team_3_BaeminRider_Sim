using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Ground: what every floor event shares. The planner places a prefab before it wakes, the play
    // check wakes it first and places it after, so nothing here needs the session before Start. Contact is tested
    // against the rider's capsule in code (the props have no colliders), so cars, walkers and ground checks never
    // see them. A child event (gas cans beside an oil slick) borrows its host's session.
    public abstract class GroundEvent : MonoBehaviour, IPlacedHazard
    {
        [SerializeField] protected DeliverySession session;
        protected HazardCandidate spot;
        protected bool placed;
        protected RiderMotor rider;
        protected CapsuleCollider riderShape;
        private HazardSlot slot;

        protected bool Ready { get; private set; }
        protected bool CanStrike => slot == null || slot.StrikeAllowed;
        protected bool Running => Ready && !session.IsPaused && !session.IsSettled && !session.IsMapOpen;

        public virtual void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate at)
        {
            session = owner;
            spot = at;
            placed = true;
        }

        protected void Start()
        {
            slot = GetComponentInParent<HazardSlot>();
            if (session == null && transform.parent != null)
            {
                var host = transform.parent.GetComponentInParent<GroundEvent>();
                if (host != null) session = host.session;
            }
            if (session == null || session.Player == null) { enabled = false; return; }
            rider = session.Player.GetComponent<RiderMotor>();
            riderShape = session.Player.GetComponent<CapsuleCollider>();
            if (rider == null || riderShape == null) { enabled = false; return; }
            Ready = true;
            Begin();
        }

        protected virtual void Begin() { }

        protected Vector3 RiderCenter => riderShape.bounds.center;
        protected Vector3 RiderFeet { get { var b = riderShape.bounds; return new Vector3(b.center.x, b.min.y, b.center.z); } }
        protected float RiderRadius { get { var e = riderShape.bounds.extents; return Mathf.Min(e.x, e.z); } }
        protected float RiderSpeed => Vector3.ProjectOnPlane(rider.Velocity, Vector3.up).magnitude;
        protected bool RiderOnFeet => rider.ReactionState == RiderReactionState.Normal && rider.IsGroundedForHazards;

        // Where the rider is going (or facing, when standing).
        protected Vector3 RiderHeading
        {
            get
            {
                var v = Vector3.ProjectOnPlane(rider.Velocity, Vector3.up);
                if (v.sqrMagnitude > 0.25f) return v.normalized;
                var f = Vector3.ProjectOnPlane(rider.transform.forward, Vector3.up);
                return f.sqrMagnitude > 0.001f ? f.normalized : transform.forward;
            }
        }

        // The rider's capsule (taken as its bounding box) overlaps a box given in space's local coordinates.
        protected bool RiderIn(Transform space, Vector3 center, Vector3 size)
        {
            var b = riderShape.bounds;
            var p = space.InverseTransformPoint(b.center) - center;
            float r = Mathf.Min(b.extents.x, b.extents.z);
            return Mathf.Abs(p.x) <= size.x * 0.5f + r && Mathf.Abs(p.z) <= size.z * 0.5f + r && Mathf.Abs(p.y) <= size.y * 0.5f + b.extents.y;
        }

        protected bool RiderIn(Vector3 center, Vector3 size) => RiderIn(transform, center, size);

        protected bool RiderNear(Vector3 point, float radius, float height)
        {
            var feet = RiderFeet;
            float dx = feet.x - point.x, dz = feet.z - point.z;
            return dx * dx + dz * dz <= radius * radius && feet.y >= point.y - 0.5f && feet.y <= point.y + height;
        }

        protected static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        // Highest static floor under a point (props have no colliders, the rider and loose bodies are skipped).
        protected static float FloorY(Vector3 point, float fallback)
        {
            var hits = Physics.RaycastAll(point + Vector3.up * 2f, Vector3.down, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var hit in hits)
                if (hit.rigidbody == null && hit.normal.y >= 0.5f && hit.point.y > best) best = hit.point.y;
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        protected void Sound(string id, Vector3 at)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySFX3D(id, at);
        }

        // Batch play checks only: shows in the check output (ucheck.sh prints [EventPlay] lines) which events fired.
        protected void Note(string what)
        {
            if (Application.isBatchMode) Debug.Log($"[EventPlay] Ground fired {name}: {what}");
        }
    }
}
