using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Fall: shared plumbing for the falling and vision-blocking events. Set up in Place/Start (the
    // smoke test instantiates an active prefab before Place), strikes only while the slot allows it, re-arms after
    // rearmSeconds. Subclasses own their motion and what a hit does.
    public abstract class FallHazard : MonoBehaviour, IPlacedHazard
    {
        [Header("Encounter (test values)")]
        [Tooltip("Flat distance from this event at which it starts.")]
        [SerializeField, Min(0.5f)] protected float triggerRadius = 9f;
        [Tooltip("Seconds after an encounter before it can start again.")]
        [SerializeField, Min(0f)] protected float rearmSeconds = 12f;
        [Tooltip("Turn so local +X points away from the road centre (for candidates baked along the road with a side).")]
        [SerializeField] private bool alignOutward;
        protected DeliverySession session;
        protected RoadNetwork ground;
        protected RiderMotor rider;
        protected CapsuleCollider riderShape;
        protected HazardSlot slot;
        protected HazardCandidate spot;
        protected Vector3 home;
        protected Quaternion homeRotation;
        private float armedAt;

        public virtual void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate place)
        {
            session = owner;
            ground = roads;
            spot = place;
            if (alignOutward && place.side < 0) transform.rotation = place.rotation * Quaternion.Euler(0f, 180f, 0f);
            rider = owner != null && owner.Player != null ? owner.Player.GetComponent<RiderMotor>() : null;
            riderShape = rider != null ? rider.GetComponent<CapsuleCollider>() : null;
        }

        protected virtual void Start()
        {
            slot = GetComponent<HazardSlot>();
            home = transform.position;
            homeRotation = transform.rotation;
            if (rider == null || riderShape == null) { enabled = false; return; }
            Begin();
        }

        // Called once after Start found the rider.
        protected virtual void Begin() { }

        // The world is running (not paused or settled); motion may continue while the map is open.
        protected bool Live => rider != null && session != null && !session.IsPaused && !session.IsSettled;
        protected bool CanStrike => Live && !session.IsMapOpen && (slot == null || slot.StrikeAllowed) && Time.time >= armedAt;
        protected void Rearm() => armedAt = Time.time + rearmSeconds;

        protected Vector3 RiderCenter => riderShape.bounds.center;
        protected Vector3 RiderHead => riderShape.bounds.center + Vector3.up * riderShape.bounds.extents.y;
        protected Vector3 RiderFeet => riderShape.bounds.center - Vector3.up * riderShape.bounds.extents.y;
        protected Vector3 RiderFlatVelocity => Flat(rider.Velocity);
        protected static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        protected bool RiderWithin(Vector3 point, float radius)
        {
            var offset = rider.transform.position - point;
            return Mathf.Abs(offset.y) < 4f && offset.x * offset.x + offset.z * offset.z < radius * radius;
        }

        // Distance from a point to the rider's capsule surface (negative inside).
        protected float RiderDistance(Vector3 point)
        {
            var b = riderShape.bounds;
            float radius = Mathf.Min(b.extents.x, b.extents.z);
            float half = Mathf.Max(0f, b.extents.y - radius);
            var a = b.center - Vector3.up * half;
            var c = b.center + Vector3.up * half;
            var axis = c - a;
            float t = axis.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - a, axis) / axis.sqrMagnitude) : 0f;
            return Vector3.Distance(point, a + axis * t) - radius;
        }

        protected bool Touches(Vector3 point, float radius) => RiderDistance(point) < radius;

        protected Vector3 Ground(Vector3 p) => ground != null ? ground.OnGround(p, 0f) : new Vector3(p.x, home.y, p.z);

        // Where the rider's feet will be in `seconds` if they keep their current flat velocity.
        protected Vector3 PredictFeet(float seconds, float maximumLead = 8f)
            => Ground(RiderFeet + Vector3.ClampMagnitude(RiderFlatVelocity * seconds, maximumLead));

        protected static void Sound(string id, Vector3 at)
        {
            if (!string.IsNullOrEmpty(id)) AudioManager.Instance?.PlaySFX3D(id, at);
        }

        // A flat dark disc under something falling; grows as it gets closer.
        protected static void PlaceShadow(Transform shadow, Vector3 groundPoint, float size, float progress)
        {
            if (shadow == null) return;
            shadow.gameObject.SetActive(true);
            shadow.position = groundPoint + Vector3.up * 0.04f;
            shadow.rotation = Quaternion.identity;
            float s = size * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(progress));
            shadow.localScale = new Vector3(s, 0.01f, s);
        }
    }
}
