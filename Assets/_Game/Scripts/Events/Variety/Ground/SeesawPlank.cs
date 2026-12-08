using UnityEngine;

namespace DeliveryRider
{
    // List 10 "공사장 시소 판자" (use): a builder's plank on a block. Stepping on either end flips it and catapults the
    // rider high toward the other end, always along the plank: from the road's direction it is a long jump forward;
    // cutting across the road it throws them sideways along the road instead.
    public sealed class SeesawPlank : GroundEvent
    {
        [Tooltip("Pivot at the block; the plank lies along its local Z and tips about its local X.")]
        [SerializeField] private Transform plank;
        [Header("Test values")]
        [SerializeField] private Vector3 plankCenter = new Vector3(0f, 0.45f, 1f);
        [SerializeField] private Vector3 plankSize = new Vector3(0.9f, 0.9f, 4.2f);
        [Tooltip("Share of the plank over the block that does nothing (only the ends tip it).")]
        [SerializeField, Range(0f, 0.9f)] private float deadMiddleShare = 0.2f;
        [SerializeField, Min(0f)] private float tiltDegrees = 14f;
        [SerializeField, Min(0f)] private float upwardSpeed = 20f;
        [SerializeField, Min(0f)] private float alongSpeed = 11f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [SerializeField, Min(0.01f)] private float flipSeconds = 0.12f;

        private bool armed = true;
        private float raisedEnd = 1f, shownTilt, flipFrom, flippedAt = float.NegativeInfinity;

        protected override void Begin() => shownTilt = flipFrom = -tiltDegrees * raisedEnd;

        private void Update()
        {
            if (!Ready || plank == null) return;
            float t = Mathf.Clamp01((Time.time - flippedAt) / flipSeconds);
            float target = -tiltDegrees * raisedEnd;
            shownTilt = Mathf.Lerp(flipFrom, target, t);
            if (t >= 1f && Time.time - flippedAt < flipSeconds + 0.5f)
                shownTilt += Mathf.Sin((Time.time - flippedAt - flipSeconds) * 40f) * 3f * (1f - (Time.time - flippedAt - flipSeconds) / 0.5f);
            plank.localRotation = Quaternion.Euler(shownTilt, 0f, 0f);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (!RiderIn(plankCenter, plankSize)) { armed = true; return; }
            if (!armed || !CanStrike) return;
            float z = transform.InverseTransformPoint(RiderCenter).z - plankCenter.z;
            if (Mathf.Abs(z) < plankSize.z * 0.5f * deadMiddleShare) return;
            float stepped = Mathf.Sign(z);
            // The stepped end goes down, the far end flies up and the rider goes toward the far end.
            var toward = transform.forward * -stepped;
            if (!rider.TryGroundBoost(this, Vector3.up * upwardSpeed + toward * alongSpeed, recoverySeconds)) return;
            armed = false;
            flipFrom = shownTilt;
            raisedEnd = -stepped;
            flippedAt = Time.time;
            Sound("duck_hit", transform.position);
            Note($"catapult toward {(stepped > 0 ? "-Z" : "+Z")} end");
        }
    }
}
