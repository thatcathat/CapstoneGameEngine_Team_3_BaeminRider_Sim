using UnityEngine;

namespace DeliveryRider
{
    // #53 crane load: a pallet of bricks hangs from a roadside crane and swings across the road like a pendulum. Low
    // in the middle of its swing (jump it or time the gap), high at the ends. A hit is a home run across the road.
    public sealed class CraneLoadHazard : FallHazard
    {
        [SerializeField] private Transform mast, jib, pivot, load;
        [Tooltip("Load centre below the hook, metres.")]
        [SerializeField, Min(0f)] private float loadDrop = 0.42f;
        [Header("Test values")]
        [SerializeField, Range(5f, 80f)] private float amplitude = 50f;
        [SerializeField, Min(0.5f)] private float period = 3.6f;
        [SerializeField, Min(0.1f)] private float hitRadius = 0.75f;
        [SerializeField, Min(0f)] private float launchSpeed = 13f;
        [SerializeField, Min(0f)] private float launchLift = 7f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.9f;
        [Tooltip("Mast distance beyond the road edge.")]
        [SerializeField, Min(0f)] private float mastMargin = 1.2f;
        [SerializeField] private string hitSound = "cargo_hit";
        private float clock;
        private Vector3 lastCenter;

        public override void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate place)
        {
            base.Place(owner, roads, place);
            // Stand the mast just past this road's edge and reach the jib back over the middle.
            float reach = Mathf.Max(2f, place.halfWidth + mastMargin);
            var m = mast.localPosition; m.x = reach; mast.localPosition = m;
            var j = jib.localPosition; j.x = reach; jib.localPosition = j;
            var s = jib.localScale; s.x = reach + 1f; jib.localScale = s;
        }

        protected override void Begin()
        {
            clock = Random.Range(0f, period);
            lastCenter = LoadCenter;
        }

        private Vector3 LoadCenter => load.position - Vector3.up * loadDrop;

        private void Update()
        {
            if (!Live) return;
            float dt = Time.deltaTime;
            clock += dt;
            pivot.localRotation = Quaternion.Euler(0f, 0f, amplitude * Mathf.Sin(clock * Mathf.PI * 2f / period));
            load.rotation = Quaternion.Euler(0f, pivot.eulerAngles.y, 0f) * Quaternion.Euler(0f, 0f, Mathf.Sin(clock * 3f) * 4f);
            var center = LoadCenter;
            var swing = dt > 0f ? (center - lastCenter) / dt : Vector3.zero;
            lastCenter = center;
            if (!CanStrike || !Touches(center, hitRadius)) return;
            var away = Flat(swing).sqrMagnitude > 0.25f ? Flat(swing).normalized : Flat(RiderCenter - center).normalized;
            if (!rider.TryHazardCrash(this, away * launchSpeed + Vector3.up * launchLift, recoverySeconds)) return;
            Rearm();
            Sound(hitSound, center);
        }
    }
}
