using UnityEngine;

namespace DeliveryRider
{
    // List 76 "세차장 거품" (avoid): car-wash foam spilled on the road. Unlike oil (a straight, fast slide) the foam
    // spins the rider round and round and zig-zags them left and right at a slower speed until they skid out of it.
    public sealed class FoamPatch : GroundEvent
    {
        [Tooltip("Each child is one foam bubble.")]
        [SerializeField] private Transform bubbles;
        [Header("Test values")]
        [SerializeField] private Vector3 foamCenter = new Vector3(0f, 0.3f, 0f);
        [SerializeField] private Vector3 foamSize = new Vector3(2.8f, 0.6f, 2.8f);
        [SerializeField, Min(0.1f)] private float slideSeconds = 2.2f;
        [SerializeField, Min(0f)] private float slideSpeed = 5.5f;
        [SerializeField, Min(0.05f)] private float swerveInterval = 0.35f;
        [SerializeField, Range(0f, 90f)] private float swerveDegrees = 50f;
        [SerializeField, Min(0f)] private float spinDegreesPerSecond = 600f;

        private bool armed = true;
        private float nextSwerveAt;
        private int swerve;
        private Vector3 baseHeading;

        private void Update()
        {
            if (!Ready || bubbles == null) return;
            for (int i = 0; i < bubbles.childCount; i++)
            {
                var b = bubbles.GetChild(i);
                float wobble = 1f + Mathf.Sin(Time.time * 3f + i * 1.9f) * 0.08f;
                b.localScale = new Vector3(b.localScale.x, b.localScale.x * 0.75f * wobble, b.localScale.z);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (rider.IsGroundSlideOf(this))
            {
                rider.GroundTurn(spinDegreesPerSecond * Time.fixedDeltaTime);
                if (Time.time >= nextSwerveAt)
                {
                    swerve++;
                    nextSwerveAt = Time.time + swerveInterval;
                    float angle = (swerve % 2 == 0 ? 1f : -1f) * swerveDegrees;
                    rider.GroundSteerSlide(this, Quaternion.Euler(0f, angle, 0f) * baseHeading * slideSpeed);
                }
                return;
            }
            if (!RiderIn(foamCenter, foamSize)) { armed = true; return; }
            if (!armed || !CanStrike || !RiderOnFeet) return;
            baseHeading = RiderHeading;
            if (!rider.TryHazardSlip(this, baseHeading, slideSeconds)) return;
            armed = false;
            swerve = 0;
            nextSwerveAt = Time.time + swerveInterval * 0.5f;
            rider.GroundSteerSlide(this, baseHeading * slideSpeed);
            Sound("chicken_bounce", transform.position);
            Note("foam spin");
        }
    }
}
