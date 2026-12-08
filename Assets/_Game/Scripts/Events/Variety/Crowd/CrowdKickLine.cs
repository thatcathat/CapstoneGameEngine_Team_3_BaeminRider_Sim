using UnityEngine;

namespace DeliveryRider
{
    // 71 taekwondo kids: a row of children in uniforms marches down the road toward the rider, kicking out to both sides
    // together on every beat (a wave runs along the row). A kick launches a rider standing in reach; slipping between
    // two children means jumping the kick on the beat (or going round the end of the row). Punching a child earns an
    // instant counter-kick.
    public sealed class CrowdKickLine : CrowdHazard
    {
        private enum Phase { Ready, Marching, Bowing, Spent }
        [SerializeField] private CrowdFigure[] kids = System.Array.Empty<CrowdFigure>();
        [Tooltip("Per kid, the kicking leg pivot (swings out sideways).")]
        [SerializeField] private Transform[] legs = System.Array.Empty<Transform>();
        [Header("Test values")]
        [SerializeField, Min(0.3f)] private float spacing = 1.3f;
        [SerializeField, Min(0.1f)] private float marchSpeed = 1f;
        [SerializeField, Min(2f)] private float startAhead = 12f;
        [SerializeField, Min(1f)] private float marchSeconds = 9f;
        [SerializeField, Min(0.2f)] private float beat = 1.1f;
        [Tooltip("Each kid kicks this much later than the one before it (the wave).")]
        [SerializeField, Min(0f)] private float waveStep = 0.1f;
        [SerializeField, Min(0.05f)] private float kickSeconds = 0.25f;
        [SerializeField, Min(0f)] private float kickReach = 1.15f;
        [Tooltip("Feet higher than this above the kid's feet clear the kick.")]
        [SerializeField, Min(0f)] private float kickHeight = 0.7f;
        [SerializeField, Min(0f)] private float launchSpeed = 8f, launchLift = 8f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.7f;
        [SerializeField, Min(0f)] private float counterReach = 2f;
        [SerializeField, Min(0.1f)] private float bowSeconds = 0.8f;
        [SerializeField] private string beatSound = "cat_ready", kickSound = "cat_punch";
        private CrowdPolyline route;
        private Phase phase;
        private bool hidePending;
        private float phaseAt, head, direction;
        private int lastBeat;
        private Quaternion[] legRest;

        protected override bool Setup()
        {
            if (kids.Length == 0) return false;
            route = new CrowdPolyline(CrowdKit.RoadRoute(session, ground, spot, 16));
            if (route.Length < startAhead) return false;
            legRest = new Quaternion[legs.Length];
            for (int i = 0; i < legs.Length; i++) if (legs[i] != null) legRest[i] = legs[i].localRotation;
            foreach (var kid in kids)
            {
                kid.KnockOnPunch = false;
                kid.Punched += OnPunched;
                kid.Hide();
            }
            return true;
        }

        private void OnDestroy() { foreach (var kid in kids) if (kid != null) kid.Punched -= OnPunched; }
        // Switching child objects while this one is being switched off is not allowed: end now, hide them on the next step.
        private void OnDisable() { if (phase == Phase.Marching || phase == Phase.Bowing) { phase = Phase.Spent; Spend(); hidePending = true; } }

        private void FixedUpdate()
        {
            if (hidePending) { hidePending = false; Finish(); }
            if (!Live) { if ((phase == Phase.Marching || phase == Phase.Bowing) && session.IsSettled) Finish(); return; }
            float now = Time.time, age = now - phaseAt;
            switch (phase)
            {
                case Phase.Ready:
                    if (MayStart) TryStart(now);
                    break;
                case Phase.Marching:
                    head = Mathf.Clamp(head + direction * marchSpeed * Time.fixedDeltaTime, 0f, route.Length);
                    March(now, age);
                    if (age >= marchSeconds) { phase = Phase.Bowing; phaseAt = now; }
                    break;
                case Phase.Bowing:
                    foreach (var kid in kids) if (kid.Standing) kid.Pose(0f, Mathf.Clamp01(age / (bowSeconds * 0.5f)) * 35f);
                    if (age >= bowSeconds) Finish();
                    break;
                case Phase.Spent:
                    if (TryRearm(transform.position)) phase = Phase.Ready;
                    break;
            }
        }

        private void TryStart(float now)
        {
            float off = route.Closest(RiderPosition, out float riderAlong);
            if (off > spot.halfWidth + 2f || !RiderLevel(transform.position, 4f)) return;
            route.Sample(riderAlong, out var forward);
            float heading = Vector3.Dot(rider.Velocity, forward);
            float toward = Mathf.Abs(heading) > 1f ? Mathf.Sign(heading) : (riderAlong < route.Length * 0.5f ? 1f : -1f);
            float start = Mathf.Clamp(riderAlong + toward * startAhead, 0f, route.Length);
            if (Mathf.Abs(start - riderAlong) < startAhead * 0.6f) return;
            head = start;
            direction = -toward;
            phase = Phase.Marching;
            phaseAt = now;
            lastBeat = -1;
            Note($"kids march from {head:0} m toward the rider at {riderAlong:0} m");
            for (int i = 0; i < kids.Length; i++) kids[i].Show(KidPoint(i, out var facing), facing);
        }

        private Vector3 KidPoint(int i, out Quaternion facing)
        {
            var point = route.Sample(head, out var forward);
            var travel = forward * direction;
            facing = Quaternion.LookRotation(travel);
            var right = Vector3.Cross(Vector3.up, travel);
            return CrowdKit.Ground(ground, point + right * ((i - (kids.Length - 1) * 0.5f) * spacing));
        }

        private void March(float now, float age)
        {
            int beatIndex = Mathf.FloorToInt(age / beat);
            if (beatIndex != lastBeat) { lastBeat = beatIndex; Sound(beatSound, route.Sample(head, out _)); }
            float inBeat = age - beatIndex * beat;
            float sideSign = beatIndex % 2 == 0 ? 1f : -1f;
            for (int i = 0; i < kids.Length; i++)
            {
                var kid = kids[i];
                if (!kid.Standing) continue;
                var target = KidPoint(i, out var facing);
                kid.MoveTo(target, facing);
                float kickAge = inBeat - i * waveStep;
                bool kicking = kickAge >= 0f && kickAge < kickSeconds;
                kid.Pose(kicking ? 0.12f : Mathf.Abs(Mathf.Sin(now * 6f + i)) * 0.04f, 0f);
                if (i < legs.Length && legs[i] != null)
                    legs[i].localRotation = legRest[i] * Quaternion.Euler(0f, 0f, kicking ? sideSign * 80f * Mathf.Sin(kickAge / kickSeconds * Mathf.PI) : 0f);
                if (kicking && InKick(kid)) Launch(kid);
            }
        }

        private bool InKick(CrowdFigure kid)
            => RiderDistance(kid.Feet) <= kickReach && CrowdKit.FeetAbove(riderShape, kid.Feet) < kickHeight;

        private void Launch(CrowdFigure kid)
        {
            var away = CrowdKit.Flat(RiderPosition - kid.Feet);
            HitRider(kid.Feet - away * 0.5f + kid.transform.forward * -0.5f, kid.transform.forward, launchSpeed, launchLift, recoverySeconds, kickSound);
        }

        private void OnPunched(CrowdFigure kid, Vector3 direction)
        {
            if (phase != Phase.Marching || RiderDistance(kid.Feet) > counterReach) return;
            kid.Pose(0.15f, -20f);
            Launch(kid);
        }

        private void Finish()
        {
            foreach (var kid in kids) if (kid != null) kid.Hide();
            for (int i = 0; i < legs.Length; i++) if (legs[i] != null && legRest != null) legs[i].localRotation = legRest[i];
            phase = Phase.Spent;
            Spend();
        }
    }
}
