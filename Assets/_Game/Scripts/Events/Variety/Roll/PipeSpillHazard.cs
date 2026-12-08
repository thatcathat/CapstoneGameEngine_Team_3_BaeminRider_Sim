using UnityEngine;

namespace DeliveryRider
{
    // 17 Construction pipes: a stack of pipes at the kerb spills and long pipes roll down the rider's lane one after
    // another, each at its own speed. Jump them in rhythm. Every pipe trips on its own, so a rider tripped by one can
    // be tripped again by the next while still falling (chain).
    public sealed class PipeSpillHazard : RollActorHazard
    {
        [Header("Pipes (test values)")]
        [Tooltip("The kerb-side pile the pipes spill from (visual only).")]
        [SerializeField] private Transform stack;
        [SerializeField, Min(1f)] private float minimumLead = 12f;
        [SerializeField, Min(1f)] private float maximumLead = 18f;
        [SerializeField, Min(0f)] private float laneMargin = 1.2f;
        [SerializeField, Min(0f)] private float laneScatter = 0.6f;
        [SerializeField, Min(0f)] private float interval = 0.45f;
        [SerializeField] private Vector2 speedRange = new Vector2(5.5f, 8f);
        [SerializeField, Min(1f)] private float travel = 36f;
        [SerializeField, Min(0.05f)] private float radius = 0.2f;
        [SerializeField, Min(0.1f)] private float length = 3.2f;
        [Tooltip("A trip throws the rider on along their own heading: their speed times this share, plus tripForward.")]
        [SerializeField, Min(0f)] private float tripRiderShare = 0.8f;
        [SerializeField, Min(0f)] private float tripForward = 3f;
        [SerializeField, Min(0f)] private float tripUp = 4f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.9f;
        private float[] speeds = System.Array.Empty<float>(), travelled = System.Array.Empty<float>(), lanes = System.Array.Empty<float>(), spins = System.Array.Empty<float>();
        private bool[] hit = System.Array.Empty<bool>();
        private float startAlong, sign;

        public override void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate at)
        {
            base.Place(owner, roads, at);
            if (stack == null) return;
            float side = at.side == 0 ? 1f : at.side;
            stack.SetPositionAndRotation(RoadPoint(0f, side * Mathf.Max(0f, at.halfWidth - 0.9f), 0.05f), Quaternion.LookRotation(RoadAxis));
        }

        protected override bool ShouldStart()
            => RiderNear(transform.position, triggerRadius) && Mathf.Abs(RoadCoords(rider.transform.position).y) < spot.halfWidth + 2f
               && Approaching(transform.position);

        protected override void Warn()
        {
            HeadOn(minimumLead, maximumLead, laneMargin, out startAlong, out float lane, out sign);
            int n = actors.Length;
            if (speeds.Length != n) { speeds = new float[n]; travelled = new float[n]; lanes = new float[n]; spins = new float[n]; hit = new bool[n]; }
            float half = Mathf.Max(0f, spot.halfWidth - laneMargin);
            for (int i = 0; i < n; i++)
            {
                speeds[i] = Random.Range(speedRange.x, Mathf.Max(speedRange.x, speedRange.y));
                lanes[i] = Mathf.Clamp(lane + Random.Range(-laneScatter, laneScatter), -half, half);
                travelled[i] = spins[i] = 0f;
                hit[i] = false;
            }
            if (stack != null) Sound("cargo_throw", stack.position);
        }

        // The pile shudders before it gives way.
        protected override void WarnStep(float dt)
        {
            if (stack != null) stack.localRotation = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(RoadAxis) * Quaternion.Euler(0f, 0f, Mathf.Sin(elapsed * 40f) * 3f);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            var direction = RoadAxis * sign;
            bool anyLeft = false;
            for (int i = 0; i < actors.Length; i++)
            {
                if (elapsed < i * interval) { anyLeft = true; continue; }
                if (travelled[i] >= travel) { if (actors[i].gameObject.activeSelf) Show(i, false); continue; }
                if (!actors[i].gameObject.activeSelf) Show(i, true);
                anyLeft = true;
                float move = speeds[i] * dt;
                travelled[i] += move;
                spins[i] += move / radius * Mathf.Rad2Deg;
                var center = RoadPoint(startAlong + sign * travelled[i], lanes[i], radius + 0.1f);
                actors[i].SetPositionAndRotation(center, Quaternion.LookRotation(direction) * Quaternion.Euler(spins[i], 0f, 0f));
                var half = Across * (length * 0.5f);
                var low = center - Vector3.up * radius;
                if (!hit[i] && Touches(low - half, low + half, radius, radius * 2f))
                {
                    hit[i] = true;
                    var trip = Heading * (rider.HorizontalSpeed * tripRiderShare + tripForward) + Vector3.up * tripUp;
                    if (Crash(actors[i], trip, recoverySeconds)) AudioManager.Instance?.PlaySFX("tire_hit");
                }
            }
            return anyLeft;
        }
    }
}
