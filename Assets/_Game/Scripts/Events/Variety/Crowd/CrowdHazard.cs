using UnityEngine;

namespace DeliveryRider
{
    // events-trial Crowd pack: what every crowd, snatch and duel event shares. The planner calls Place before the
    // object wakes (the play check calls it after Awake), so everything that needs the scene is set up in Start.
    public abstract class CrowdHazard : MonoBehaviour, IPlacedHazard
    {
        [Header("Re-arm (test values)")]
        [Tooltip("After it has happened the event waits until the rider is this far away ...")]
        [SerializeField, Min(0f)] protected float rearmDistance = 35f;
        [Tooltip("... and at least this many seconds have passed.")]
        [SerializeField, Min(0f)] protected float rearmSeconds = 12f;
        protected DeliverySession session;
        protected RoadNetwork ground;
        protected HazardCandidate spot;
        protected RiderMotor rider;
        protected CapsuleCollider riderShape;
        protected HazardSlot slot;
        private float spentAt = float.NegativeInfinity;

        protected bool IsSpent { get; private set; }

        public void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate place)
        {
            session = owner;
            ground = roads;
            spot = place;
        }

        protected virtual void Start()
        {
            rider = session != null && session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            if (rider == null) { enabled = false; return; }
            riderShape = rider.GetComponent<CapsuleCollider>();
            slot = GetComponent<HazardSlot>();
            foreach (var figure in GetComponentsInChildren<CrowdFigure>(true)) figure.IgnoreRider(riderShape, false);
            foreach (var runner in GetComponentsInChildren<CrowdThief>(true)) runner.IgnoreRider(riderShape);
            bool fits = Setup();
            Note(fits ? "set up" : "does not fit this spot, hidden");
            if (!fits) { enabled = false; gameObject.SetActive(false); }
        }

        // Play check report: EventPackPlayCheck runs with EVENT_ONLY set; only then do the events log what they did
        // (set up or not, started, hit the rider). Silent in normal play.
        private static readonly bool Probing = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("EVENT_ONLY"));
        protected void Note(string what) { if (Probing) Debug.Log($"[EventPlay] probe {(slot != null ? slot.Type : name)}: {what}"); }

        // Lays the event out for its spot; false = this spot does not fit, the event hides.
        protected abstract bool Setup();

        protected bool Live => CrowdKit.Live(session);
        protected bool MayStart => Live && (slot == null || slot.StrikeAllowed) && !rider.IsRecovering
            && rider.ReactionState == RiderReactionState.Normal && !rider.IsMonkeyCarried;
        protected Vector3 RiderPosition => rider.transform.position;
        protected float RiderDistance(Vector3 point) => CrowdKit.FlatDistance(rider.transform.position, point);
        protected bool RiderLevel(Vector3 point, float tolerance = 3f) => Mathf.Abs(rider.transform.position.y - point.y) <= tolerance;

        protected void Spend()
        {
            IsSpent = true;
            spentAt = Time.time;
        }

        // While spent: true once the rider has been far enough away for long enough.
        protected bool TryRearm(Vector3 center)
        {
            if (!IsSpent) return true;
            if (Time.time - spentAt < rearmSeconds || RiderDistance(center) < rearmDistance) return false;
            IsSpent = false;
            return true;
        }

        protected void Sound(string id, Vector3 at)
        {
            if (!string.IsNullOrEmpty(id) && AudioManager.Instance != null) AudioManager.Instance.PlaySFX3D(id, at);
        }

        // Pushes the rider away from a point (a bump, a shove, a launch); true when the hit landed.
        protected bool HitRider(Vector3 from, Vector3 fallback, float speed, float lift, float recovery, string sound = null)
        {
            var push = CrowdKit.Flat(RiderPosition - from);
            if (push.sqrMagnitude < 0.01f) push = CrowdKit.Flat(fallback);
            if (push.sqrMagnitude < 0.01f) push = -transform.forward;
            if (!rider.TryHazardCrash(this, push.normalized * speed + Vector3.up * lift, recovery, true)) return false;
            Note("hit the rider");
            Sound(sound, from);
            return true;
        }
    }
}
