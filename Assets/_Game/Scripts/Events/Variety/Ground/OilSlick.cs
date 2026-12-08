using UnityEngine;

namespace DeliveryRider
{
    // List 75 "기름 유출" (avoid): a long oil slick. A rider on foot who touches it slides on and cannot stop for a few
    // seconds (only a little steering), drawn toward the gas cans standing past the slick, which set off a gas blast
    // (list 6) if they reach them. Steering away from the cans or going around the slick avoids it.
    public sealed class OilSlick : GroundEvent
    {
        [SerializeField] private Transform sheen;
        [Header("Test values")]
        [SerializeField] private Vector3 slickCenter = new Vector3(0f, 0.3f, 0f);
        [SerializeField] private Vector3 slickSize = new Vector3(2.6f, 0.6f, 3.4f);
        [SerializeField, Min(0.1f)] private float slideSeconds = 2.8f;
        [SerializeField, Min(0f)] private float slideSpeed = 8f;
        [Tooltip("How strongly the slide is bent toward cans ahead (0 = straight on).")]
        [SerializeField, Range(0f, 1f)] private float drawTowardCans = 0.4f;
        [SerializeField, Min(0f)] private float canReach = 12f;
        [Tooltip("Gas can groups are moved this far in from the road edge when placed.")]
        [SerializeField, Min(0f)] private float canKerbInset = 0.8f;
        [SerializeField, Min(0f)] private float canDistanceAlong = 6f;
        [SerializeField, Min(0f)] private float sheenDegrees = 12f;

        private GasBundle[] cans = new GasBundle[0];
        private bool armed = true;

        // Two small can groups: one past each end of the slick, near opposite road edges.
        public override void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate at)
        {
            base.Place(owner, ground, at);
            var groups = GetComponentsInChildren<GasBundle>(true);
            float across = Mathf.Max(0.5f, at.halfWidth - canKerbInset);
            for (int i = 0; i < groups.Length; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                groups[i].transform.localPosition = new Vector3(side * across, 0f, side * canDistanceAlong);
            }
        }

        protected override void Begin() => cans = GetComponentsInChildren<GasBundle>(true);

        private void Update()
        {
            if (Ready && sheen != null) sheen.Rotate(0f, sheenDegrees * Time.deltaTime, 0f, Space.Self);
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (!RiderIn(slickCenter, slickSize)) { if (!rider.IsGroundSlideOf(this)) armed = true; return; }
            if (!armed || !CanStrike || !RiderOnFeet) return;
            var heading = RiderHeading;
            if (!rider.TryHazardSlip(this, heading, slideSeconds)) return;
            armed = false;
            var aim = heading;
            var target = CanAhead(heading);
            if (target != null) aim = Vector3.Lerp(heading, Flat(target.position - RiderFeet).normalized, drawTowardCans).normalized;
            rider.GroundSteerSlide(this, aim * slideSpeed);
            Sound("melon_roll", transform.position);
            Note(target != null ? "slide toward the gas cans" : "slide");
        }

        private Transform CanAhead(Vector3 heading)
        {
            Transform best = null;
            float bestScore = 0.4f;
            foreach (var group in cans)
            {
                if (group == null) continue;
                var to = Flat(group.transform.position - RiderFeet);
                float d = to.magnitude;
                if (d < 0.5f || d > canReach) continue;
                float score = Vector3.Dot(to / d, heading);
                if (score > bestScore) { best = group.transform; bestScore = score; }
            }
            return best;
        }
    }
}
