using UnityEngine;

namespace DeliveryRider
{
    // A box or piece of furniture dropped by the moving truck. While it flies or tumbles fast it knocks the rider over;
    // once it lies still it is only something to go around. A box opens its flaps on the first landing. When the event
    // ends it vanishes in a cloud (or sinks into the ground where the event effects are unavailable).
    [RequireComponent(typeof(Rigidbody))]
    public sealed partial class MovingTruckCargo : MonoBehaviour
    {
        [Tooltip("Parts hidden until the first landing (a box's open flaps).")]
        [SerializeField] private GameObject[] openParts = System.Array.Empty<GameObject>();
        [Header("Hit (test values)")]
        [Tooltip("The cargo's own speed needed to knock someone over; running into it standing still only blocks.")]
        [SerializeField, Min(0f)] private float hitSpeed = 3.5f;
        [SerializeField, Min(0f)] private float knock = 7f;
        [SerializeField, Min(0f)] private float lift = 5f;
        [SerializeField, Min(0.1f)] private float recovery = 1.1f;

        private Rigidbody body;
        private Collider[] colliders;
        private Vector3 lastVelocity;
        private bool landed;
        private float sinkFrom = -1f, sinkSeconds = 1f, sinkStartY, sinkDepth = 2f;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            PrepareVisual();
        }

        public void Launch(Vector3 velocity, Vector3 spin)
        {
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
            lastVelocity = velocity;
        }

        public void Sink(float seconds)
        {
            if (sinkFrom >= 0f) return;
            sinkFrom = Time.time;
            sinkSeconds = Mathf.Max(0.1f, seconds);
            sinkStartY = transform.position.y;
            float height = 0f;
            foreach (var c in colliders) height = Mathf.Max(height, c.bounds.size.y);
            sinkDepth = height + 0.5f;
            body.isKinematic = true;
            foreach (var c in colliders) c.enabled = false;
            PrepareVanish();
        }

        // The velocity before this step's contacts, so a hit is judged by how fast the cargo came in.
        private void FixedUpdate() { if (sinkFrom < 0f) lastVelocity = body.linearVelocity; }

        private void Update()
        {
            if (sinkFrom < 0f) return;
            float t = (Time.time - sinkFrom) / sinkSeconds;
            if (fx != null) ShowVanish();
            else
            {
                var position = transform.position;
                position.y = sinkStartY - Mathf.Clamp01(t) * sinkDepth;
                transform.position = position;
            }
            if (t >= 1f) Destroy(gameObject);
        }

        private readonly ImpactAttack cargoImpact = new ImpactAttack();
        private void OnCollisionEnter(Collision collision)
        {
            if (!landed && collision.rigidbody == null)
            {
                landed = true;
                foreach (var part in openParts) if (part != null) part.SetActive(true);
            }
            ShowLanding(collision);
            if (lastVelocity.magnitude < hitSpeed) return;
            var other = collision.collider;
            var away = Vector3.ProjectOnPlane(other.transform.position - transform.position, Vector3.up).normalized;
            var push = (Vector3.ProjectOnPlane(lastVelocity, Vector3.up).normalized + away).normalized;
            var rider = other.GetComponentInParent<RiderMotor>();
            if (rider != null)
            {
                if (rider.TryHazardCrash(this, push * knock + Vector3.up * lift, recovery))
                {
                    ShowHit(collision);
                    AudioManager.Instance?.PlaySFX("cargo_hit");
                }
                return;
            }
            cargoImpact.TryHit(this, ImpactAttack.Owner(other), ImpactKind.Trap,
                collision.contactCount > 0 ? collision.GetContact(0).point : other.bounds.center, push * knock + Vector3.up * lift);
        }
    }
}
