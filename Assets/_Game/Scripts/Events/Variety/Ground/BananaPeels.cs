using UnityEngine;

namespace DeliveryRider
{
    // List 74 "바나나 껍질" (avoid): a spilled crate of peels. A rider on foot who steps in them has their feet shot out
    // from under them: a cartoon pratfall straight up and back down almost on the spot, while the peel skids away.
    // Jumping over is safe.
    public sealed class BananaPeels : GroundEvent
    {
        [Tooltip("Each child is one peel.")]
        [SerializeField] private Transform peels;
        [Header("Test values")]
        [SerializeField] private Vector3 patchCenter = new Vector3(0f, 0.3f, 0f);
        [SerializeField] private Vector3 patchSize = new Vector3(2.4f, 0.6f, 2.4f);
        [SerializeField, Min(0f)] private float upwardSpeed = 11f;
        [Tooltip("Share of the rider's speed kept: small, so they land near where they slipped.")]
        [SerializeField, Range(0f, 1f)] private float keepSpeedShare = 0.3f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField, Min(0f)] private float peelSkidSpeed = 9f;
        [SerializeField, Min(0.1f)] private float peelSkidSeconds = 0.7f;
        [SerializeField, Min(0.1f)] private float peelBackSeconds = 6f;

        private bool armed = true;
        private Transform skidding;
        private Vector3 skidFrom, skidDirection, skidRest;
        private float skidAt = float.NegativeInfinity;

        private void Update()
        {
            if (!Ready || skidding == null) return;
            float t = Time.time - skidAt;
            if (t < peelSkidSeconds)
            {
                skidding.position = skidFrom + skidDirection * (peelSkidSpeed * t * (1f - 0.5f * t / peelSkidSeconds));
                skidding.Rotate(0f, 1080f * Time.deltaTime, 0f, Space.World);
            }
            else if (t < peelBackSeconds) skidding.gameObject.SetActive(false);
            else
            {
                skidding.localPosition = skidRest;
                skidding.gameObject.SetActive(true);
                skidding = null;
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (!RiderIn(patchCenter, patchSize)) { armed = true; return; }
            // On foot, or already tumbling through from another hazard (the chain); a jump clears it.
            if (!armed || !CanStrike || !(RiderOnFeet || rider.IsRecovering && rider.IsGroundedForHazards)) return;
            var heading = RiderHeading;
            var velocity = Vector3.up * upwardSpeed + heading * (RiderSpeed * keepSpeedShare);
            if (!rider.TryHazardCrash(this, velocity, recoverySeconds)) return;
            armed = false;
            SkidNearestPeel(heading);
            Sound("melon_hit", transform.position);
            Note("pratfall");
        }

        private void SkidNearestPeel(Vector3 heading)
        {
            if (peels == null || skidding != null) return;
            Transform best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < peels.childCount; i++)
            {
                var peel = peels.GetChild(i);
                float d = Flat(peel.position - RiderFeet).sqrMagnitude;
                if (peel.gameObject.activeSelf && d < bestDistance) { best = peel; bestDistance = d; }
            }
            if (best == null) return;
            skidding = best;
            skidRest = best.localPosition;
            skidFrom = best.position;
            skidDirection = -heading;
            skidAt = Time.time;
        }
    }
}
