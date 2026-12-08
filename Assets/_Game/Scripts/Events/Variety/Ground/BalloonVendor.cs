using UnityEngine;

namespace DeliveryRider
{
    // List 81 "풍선 다발 상인" (use): running into a balloon seller tangles the rider in the strings of the whole bunch,
    // which lifts them off the ground and floats them along for a few seconds (steerable in the air: an aerial
    // shortcut) before the balloons pop one by one and drop them. The seller gets a new bunch after a while.
    public sealed class BalloonVendor : GroundEvent
    {
        [Tooltip("The balloons with their strings; follows the rider while floating.")]
        [SerializeField] private Transform bunch;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float grabRadius = 1.3f;
        [SerializeField, Min(0.1f)] private float grabHeight = 2.4f;
        [SerializeField, Min(0f)] private float entryUpwardSpeed = 9f;
        [SerializeField, Min(0f)] private float driftSpeed = 6f;
        [SerializeField, Min(0f)] private float liftAcceleration = 25f;
        [SerializeField, Min(0f)] private float maximumRise = 3f;
        [SerializeField, Min(0.1f)] private float floatSeconds = 2.6f;
        [SerializeField, Min(0.1f)] private float popSeconds = 0.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.5f;
        [SerializeField, Min(1f)] private float restockSeconds = 12f;
        [SerializeField] private Vector3 bunchAboveRider = new Vector3(0f, 1.2f, 0f);

        private enum Phase { Ready, Floating, Popping, Restocking }
        private Phase phase;
        private float phaseAt;
        private Vector3 restPosition;
        private Quaternion restRotation;

        protected override void Begin()
        {
            if (bunch == null) return;
            restPosition = bunch.localPosition;
            restRotation = bunch.localRotation;
        }

        private void LateUpdate()
        {
            if (!Ready || bunch == null) return;
            float t = Time.time - phaseAt;
            switch (phase)
            {
                case Phase.Ready:
                    bunch.localPosition = restPosition + Vector3.up * (Mathf.Sin(Time.time * 1.7f) * 0.06f);
                    bunch.localRotation = restRotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.9f) * 8f, 0f);
                    break;
                case Phase.Floating:
                case Phase.Popping:
                    bunch.position = RiderCenter + bunchAboveRider;
                    bunch.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 3f) * 6f, Time.time * 40f, 0f);
                    if (phase == Phase.Popping) ShowBalloons(1f - t / popSeconds);
                    break;
            }
        }

        // Shows the first share of the balloons (popping hides them one by one).
        private void ShowBalloons(float share)
        {
            int keep = Mathf.CeilToInt(Mathf.Clamp01(share) * bunch.childCount);
            for (int i = 0; i < bunch.childCount; i++)
            {
                bool on = i < keep;
                var child = bunch.GetChild(i).gameObject;
                if (child.activeSelf != on) child.SetActive(on);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            float t = Time.time - phaseAt;
            switch (phase)
            {
                case Phase.Ready:
                    if (!CanStrike || !RiderNear(transform.position, grabRadius, grabHeight)) break;
                    if (!rider.TryGroundBoost(this, Vector3.up * entryUpwardSpeed + RiderHeading * driftSpeed, recoverySeconds)) break;
                    Enter(Phase.Floating);
                    Sound("chicken_bounce", transform.position);
                    Note("carried off by balloons");
                    break;
                case Phase.Floating:
                    if (!rider.IsAccidentAirborne || t >= floatSeconds) { Enter(Phase.Popping); Sound("manhole_burst", RiderCenter); break; }
                    rider.GroundAccelerate(Vector3.up * liftAcceleration, maximumRise);
                    break;
                case Phase.Popping:
                    if (t >= popSeconds) { ShowBalloons(0f); Enter(Phase.Restocking); }
                    break;
                case Phase.Restocking:
                    if (t >= restockSeconds && !RiderNear(transform.position, grabRadius + 2f, grabHeight + 2f))
                    {
                        bunch.localPosition = restPosition;
                        bunch.localRotation = restRotation;
                        ShowBalloons(1f);
                        Enter(Phase.Ready);
                    }
                    break;
            }
        }

        private void Enter(Phase value) { phase = value; phaseAt = Time.time; }
    }
}
