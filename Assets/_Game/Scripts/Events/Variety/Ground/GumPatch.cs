using UnityEngine;

namespace DeliveryRider
{
    // List 78 "바닥 껌" (mash): a sidewalk spattered with chewed gum. A rider on foot who steps in it stops dead with a
    // pink strand stuck to the shoe; every jump or punch press tears it a bit (a jump just stretches the strand), and
    // it lets go by itself after a few seconds.
    public sealed class GumPatch : GroundEvent
    {
        [SerializeField] private Transform strand;
        [Header("Test values")]
        [SerializeField] private Vector3 patchCenter = new Vector3(0f, 0.25f, 0f);
        [SerializeField] private Vector3 patchSize = new Vector3(2.0f, 0.5f, 1.8f);
        [SerializeField, Min(0.1f)] private float holdSeconds = 2.6f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.4f;
        [SerializeField, Min(0f)] private float strandWidth = 0.07f;

        private bool armed = true, held;
        private float releaseAt;
        private Vector3 anchor;

        protected override void Begin()
        {
            if (strand != null) strand.gameObject.SetActive(false);
            rider.Jumped += OnPress;
            rider.Punched += OnPunch;
        }

        private void OnDestroy()
        {
            if (rider == null) return;
            rider.Jumped -= OnPress;
            rider.Punched -= OnPunch;
            if (held) rider.ClearVarietySpeed(this);
        }

        private void OnPunch() => OnPress(0f);
        private void OnPress(float lift)
        {
            if (!held) return;
            releaseAt -= secondsPerPress;
            rider.SetVarietySpeed(this, 0f, Mathf.Max(0.05f, releaseAt - Time.time));
            Sound("monkey_jump", anchor);
        }

        private void LateUpdate()
        {
            if (!Ready || strand == null) return;
            if (strand.gameObject.activeSelf != held) strand.gameObject.SetActive(held);
            if (!held) return;
            var foot = RiderFeet + Vector3.up * 0.05f;
            var span = foot - anchor;
            strand.position = (anchor + foot) * 0.5f;
            if (span.sqrMagnitude > 0.0001f) strand.rotation = Quaternion.LookRotation(span.normalized, Vector3.right);
            float length = Mathf.Max(0.05f, span.magnitude);
            // A longer strand is a thinner strand.
            float width = strandWidth / Mathf.Sqrt(Mathf.Max(1f, length * 2f));
            strand.localScale = new Vector3(width, width, length);
        }

        private void FixedUpdate()
        {
            if (!Running) { if (held && session != null && session.IsSettled) Let(); return; }
            if (held)
            {
                // A crash (another hazard) tears the rider loose at once.
                if (Time.time >= releaseAt || rider.IsRecovering) Let();
                return;
            }
            if (!RiderIn(patchCenter, patchSize)) { armed = true; return; }
            if (!armed || !CanStrike || !RiderOnFeet) return;
            if (!rider.TryVarietyHit(this)) return;
            armed = false;
            held = true;
            releaseAt = Time.time + holdSeconds;
            anchor = RiderFeet;
            rider.GroundHalt();
            rider.SetVarietySpeed(this, 0f, holdSeconds);
            Sound("chicken_attach", anchor);
            Note("stuck in gum");
        }

        private void Let()
        {
            held = false;
            rider.ClearVarietySpeed(this);
            Sound("chicken_bounce", anchor);
        }
    }
}
