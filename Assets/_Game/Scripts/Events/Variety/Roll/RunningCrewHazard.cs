using UnityEngine;

namespace DeliveryRider
{
    // 22 Running crew: a block of runners fills the rider's lane head-on. Whoever they meet is caught and tossed up
    // (헹가래). Each runner is its own hazard, so a rider coming down onto the crew is tossed again by the next runner,
    // up to maxTosses. Dodge sideways out of their width. Walkers in the way are bowled over.
    public sealed class RunningCrewHazard : RollActorHazard
    {
        [Header("Running crew (test values)")]
        [SerializeField, Min(1f)] private float minimumLead = 16f;
        [SerializeField, Min(1f)] private float maximumLead = 24f;
        [SerializeField, Min(0f)] private float laneMargin = 1.2f;
        [SerializeField, Min(1)] private int columns = 3;
        [SerializeField, Min(0.1f)] private float spacingAcross = 1.1f;
        [SerializeField, Min(0.1f)] private float spacingAlong = 1.3f;
        [SerializeField, Min(0.1f)] private float speed = 7.5f;
        [SerializeField, Min(1f)] private float travel = 45f;
        [SerializeField, Min(0.1f)] private float runnerRadius = 0.33f;
        [SerializeField, Min(0.1f)] private float runnerHeight = 1.75f;
        [SerializeField, Min(0f)] private float tossUp = 9f;
        [Tooltip("The tossed rider keeps this share of the crew's speed, so they come down on the crew again.")]
        [SerializeField, Min(0f)] private float carryShare = 1f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField, Min(1)] private int maxTosses = 3;
        [SerializeField, Min(0f)] private float bobHeight = 0.12f;
        [SerializeField, Min(0f)] private float strideHz = 2.6f;
        private Vector3[] last = System.Array.Empty<Vector3>();
        private float startAlong, lane, sign, travelled;
        private int tosses;

        protected override bool ShouldStart()
            => RiderNear(transform.position, triggerRadius) && Mathf.Abs(RoadCoords(rider.transform.position).y) < spot.halfWidth + 2f
               && Approaching(transform.position);

        protected override void Warn()
        {
            HeadOn(minimumLead, maximumLead, laneMargin, out startAlong, out lane, out sign);
            travelled = 0f;
            tosses = 0;
            if (last.Length != actors.Length) last = new Vector3[actors.Length];
            ShowActors(true);
            Pose(false);
            Sound("muscleman_notice", actors[0].position);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            travelled += speed * dt;
            Pose(true);
            int rows = (actors.Length + columns - 1) / columns;
            return travelled < travel + rows * spacingAlong;
        }

        private void Pose(bool moving)
        {
            var direction = RoadAxis * sign;
            var facing = Quaternion.LookRotation(direction);
            for (int i = 0; i < actors.Length; i++)
            {
                int column = i % columns, row = i / columns;
                float side = lane + (column - (columns - 1) * 0.5f) * spacingAcross + (row % 2 == 0 ? 0f : spacingAcross * 0.3f);
                var feet = RoadPoint(startAlong + sign * (travelled - row * spacingAlong), side, 0.1f);
                float stride = (Time.time * strideHz + i * 0.37f) * Mathf.PI;
                actors[i].SetPositionAndRotation(feet + Vector3.up * (Mathf.Abs(Mathf.Sin(stride)) * bobHeight), facing * Quaternion.Euler(8f, Mathf.Sin(stride) * 6f, 0f));
                if (moving)
                {
                    KnockWalkers(feet + Vector3.up, runnerRadius + 0.2f, direction * speed + Vector3.up * 3f);
                    if (tosses < maxTosses && Touches(last[i], feet, runnerRadius, runnerHeight)
                        && Crash(actors[i], direction * (speed * carryShare) + Vector3.up * tossUp, recoverySeconds))
                    {
                        tosses++;
                        Sound("crowd_cheer", feet);
                    }
                }
                last[i] = feet;
            }
        }
    }
}
