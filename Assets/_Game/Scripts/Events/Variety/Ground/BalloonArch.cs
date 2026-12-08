using UnityEngine;

namespace DeliveryRider
{
    // List 8 "개업 풍선 아치" (use): a shop-opening balloon arch with an elastic balloon band across it. Running into
    // the band stretches it with the rider, then it snaps them back out like a rubber band, mirrored off the band and
    // faster than they came in (a bank shot or a quick U-turn). Jumping clears the band.
    public sealed class BalloonArch : GroundEvent
    {
        [SerializeField] private Transform leftAnchor;
        [SerializeField] private Transform rightAnchor;
        [SerializeField] private Transform bandLeft;
        [SerializeField] private Transform bandRight;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float bandThickness = 0.35f;
        [SerializeField, Min(0f)] private float clearanceAboveBand = 0.15f;
        [SerializeField, Min(0f)] private float stretchSeconds = 0.3f;
        [SerializeField, Range(0f, 1f)] private float stretchSpeedScale = 0.25f;
        [SerializeField, Min(0.1f)] private float maximumStretch = 1.6f;
        [SerializeField, Min(0f)] private float snapSpeedShare = 1.4f;
        [SerializeField, Min(0f)] private float minimumSnapSpeed = 10f;
        [SerializeField, Min(0f)] private float upwardSpeed = 7f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.5f;
        [SerializeField, Min(0.1f)] private float wobbleSeconds = 0.8f;

        private enum Phase { Ready, Stretching, Spent }
        private Phase phase;
        private float phaseAt, snappedAt = float.NegativeInfinity;
        private Vector3 incoming, middle;

        private float HalfSpan => leftAnchor == null || rightAnchor == null ? 1.5f
            : Mathf.Abs(transform.InverseTransformPoint(rightAnchor.position).x - transform.InverseTransformPoint(leftAnchor.position).x) * 0.5f;
        private float BandHeight => leftAnchor == null ? 1.1f : transform.InverseTransformPoint(leftAnchor.position).y;
        private Vector3 RestMiddle => leftAnchor == null || rightAnchor == null ? transform.position : (leftAnchor.position + rightAnchor.position) * 0.5f;

        protected override void Begin() => middle = RestMiddle;

        private void LateUpdate()
        {
            if (!Ready || leftAnchor == null || rightAnchor == null) return;
            var target = RestMiddle;
            if (phase == Phase.Stretching)
            {
                var pulled = new Vector3(RiderCenter.x, target.y, RiderCenter.z);
                target += Vector3.ClampMagnitude(Vector3.Project(pulled - target, transform.forward), maximumStretch);
            }
            else
            {
                float t = (Time.time - snappedAt) / wobbleSeconds;
                if (t < 1f) target += transform.forward * (Mathf.Sin(t * Mathf.PI * 4f) * (1f - t) * 0.5f);
            }
            middle = target;
            Stretch(bandLeft, leftAnchor.position, middle);
            Stretch(bandRight, middle, rightAnchor.position);
        }

        private static void Stretch(Transform band, Vector3 from, Vector3 to)
        {
            if (band == null) return;
            var span = to - from;
            band.position = (from + to) * 0.5f;
            if (span.sqrMagnitude > 0.0001f) band.rotation = Quaternion.LookRotation(span.normalized, Vector3.up);
            band.localScale = new Vector3(band.localScale.x, band.localScale.y, span.magnitude);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            var local = transform.InverseTransformPoint(RiderCenter);
            float feet = transform.InverseTransformPoint(RiderFeet).y;
            bool onBand = Mathf.Abs(local.x) <= HalfSpan && Mathf.Abs(local.z) <= bandThickness + RiderRadius && feet <= BandHeight + clearanceAboveBand;
            switch (phase)
            {
                case Phase.Ready:
                    if (!onBand || !CanStrike) break;
                    incoming = Vector3.ProjectOnPlane(rider.Velocity, Vector3.up);
                    if (Mathf.Abs(Vector3.Dot(incoming, transform.forward)) < 1f) incoming = RiderHeading * Mathf.Max(1f, incoming.magnitude);
                    if (rider.ReactionState == RiderReactionState.Normal && stretchSeconds > 0f)
                    {
                        phase = Phase.Stretching;
                        phaseAt = Time.time;
                        rider.SetVarietySpeed(this, stretchSpeedScale, stretchSeconds + 0.1f);
                        Sound("chicken_bounce", transform.position);
                    }
                    else Snap();
                    break;
                case Phase.Stretching:
                    if (Time.time - phaseAt >= stretchSeconds) Snap();
                    break;
                case Phase.Spent:
                    if (Mathf.Abs(local.z) > bandThickness + 1.2f || Mathf.Abs(local.x) > HalfSpan + 1f) phase = Phase.Ready;
                    break;
            }
        }

        private void Snap()
        {
            phase = Phase.Spent;
            snappedAt = Time.time;
            rider.ClearVarietySpeed(this);
            var normal = transform.forward;
            var mirrored = incoming - 2f * Vector3.Dot(incoming, normal) * normal;
            float speed = Mathf.Max(minimumSnapSpeed, incoming.magnitude * snapSpeedShare);
            var velocity = mirrored.normalized * speed + Vector3.up * upwardSpeed;
            if (rider.TryGroundBoost(this, velocity, recoverySeconds))
            {
                Sound("duck_hit", transform.position);
                Note($"snapped back at {speed:0.#} m/s");
            }
        }

        private void OnDisable() { if (rider != null) rider.ClearVarietySpeed(this); }
    }
}
