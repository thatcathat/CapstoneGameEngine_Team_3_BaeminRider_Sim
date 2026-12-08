using UnityEngine;

namespace DeliveryRider
{
    // List 4 "트램펄린(매트리스)" (use): stepping on a dumped mattress bounces the rider up; landing on it from a jump
    // bounces much higher, and falling back onto it bounces again a little lower each time.
    public sealed class BounceMattress : GroundEvent
    {
        [SerializeField] private Transform mattress;
        [Header("Test values")]
        [SerializeField] private Vector3 padCenter = new Vector3(0f, 0.4f, 0f);
        [SerializeField] private Vector3 padSize = new Vector3(1.4f, 0.8f, 2.0f);
        [SerializeField, Min(0f)] private float upwardSpeed = 14f;
        [SerializeField, Min(0f)] private float jumpedUpwardSpeed = 24f;
        [Tooltip("Seconds after a jump press that still count as jumping onto the mattress.")]
        [SerializeField, Min(0f)] private float jumpMemorySeconds = 1.2f;
        [SerializeField, Range(0f, 1f)] private float reboundShare = 0.7f;
        [SerializeField, Min(0)] private int maximumRebounds = 3;
        [SerializeField, Range(0f, 1.5f)] private float keepSpeedShare = 0.8f;
        [SerializeField, Min(0f)] private float minimumForwardSpeed = 3f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.4f;
        [SerializeField, Min(0.05f)] private float squashSeconds = 0.5f;

        private bool armed = true;
        private int rebounds;
        private float lastJumpAt = float.NegativeInfinity, lastBounceAt = float.NegativeInfinity, lastUpward;
        private Vector3 restScale = Vector3.one;

        protected override void Begin()
        {
            if (mattress != null) restScale = mattress.localScale;
            rider.Jumped += OnJumped;
        }

        private void OnDestroy() { if (rider != null) rider.Jumped -= OnJumped; }
        private void OnJumped(float lift) => lastJumpAt = Time.time;

        private void Update()
        {
            if (!Ready || mattress == null) return;
            float t = (Time.time - lastBounceAt) / squashSeconds;
            float squash = t >= 1f ? 0f : Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * 0.45f;
            mattress.localScale = new Vector3(restScale.x * (1f + squash * 0.3f), restScale.y * (1f - squash), restScale.z * (1f + squash * 0.3f));
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            bool inside = RiderIn(padCenter, padSize);
            if (!inside) { armed = true; return; }
            if (!armed || !CanStrike) return;
            bool downFromThisPad = rider.IsRecovering && Time.time - lastBounceAt < 8f;
            float up;
            if (downFromThisPad)
            {
                // Falling back on the mattress: a smaller bounce, a few times at most.
                if (rider.Velocity.y > 0.5f || rebounds >= maximumRebounds) return;
                up = Mathf.Max(6f, lastUpward * reboundShare);
                rebounds++;
            }
            else
            {
                bool jumped = Time.time - lastJumpAt <= jumpMemorySeconds && rider.Velocity.y <= 0.5f;
                up = jumped ? jumpedUpwardSpeed : upwardSpeed;
                rebounds = 0;
            }
            var heading = RiderHeading;
            float along = Mathf.Max(minimumForwardSpeed, RiderSpeed * keepSpeedShare);
            if (!rider.TryGroundBoost(this, Vector3.up * up + heading * along, recoverySeconds, downFromThisPad)) return;
            armed = false;
            lastUpward = up;
            lastBounceAt = Time.time;
            Sound("chicken_bounce", transform.position);
            Note($"bounce up {up:0}" + (downFromThisPad ? $" (rebound {rebounds})" : ""));
        }
    }
}
