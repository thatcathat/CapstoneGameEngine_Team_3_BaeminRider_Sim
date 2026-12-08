using UnityEngine;

namespace DeliveryRider
{
    // 41 kindergarten outing: a teacher leads a line of small children out of a building and across the road. The line
    // cannot be pushed through (running into it bounces the rider back) and punching a child gets the rider scolded
    // (held still); the answers are waiting, going round, or jumping over the low line.
    public sealed class CrowdCrossingLine : CrowdHazard
    {
        private enum Phase { Ready, Crossing, Spent }
        [Tooltip("Index 0 leads (the teacher).")]
        [SerializeField] private CrowdFigure[] walkers = System.Array.Empty<CrowdFigure>();
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.4f;
        [SerializeField, Min(0.1f)] private float spacing = 0.85f;
        [Tooltip("The line sets off when the rider is this close along the road (either way).")]
        [SerializeField, Min(1f)] private float triggerReach = 22f;
        [SerializeField, Min(0f)] private float bounceBack = 5f;
        [SerializeField, Min(0f)] private float bounceLift = 3.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [Tooltip("Punching anyone in the line: the teacher holds the rider still this long and the line waits.")]
        [SerializeField, Min(0f)] private float scoldSeconds = 1.5f;
        [SerializeField] private string startSound = "duck_cross", bumpSound = "duck_hit", scoldSound = "cat_warning";
        private CrowdPolyline path;
        private Phase phase;
        private bool hidePending;
        private float head, scoldUntil;

        protected override bool Setup()
        {
            if (walkers.Length == 0) return false;
            CrowdKit.Kerbs(ground, spot, 2f, out var near, out var far);
            if (!CrowdKit.FindWall(near, near - far, 5f, 0.45f, out var door))
            {
                if (CrowdKit.FindWall(far, far - near, 5f, 0.45f, out door)) (near, far) = (far, near);
                else door = near + CrowdKit.Flat(near - far).normalized * 1.5f;
            }
            var beyond = far + CrowdKit.Flat(far - near).normalized * 1.5f;
            path = new CrowdPolyline(new[] { CrowdKit.Ground(ground, door), near, far, CrowdKit.Ground(ground, beyond) });
            foreach (var walker in walkers)
            {
                walker.KnockOnPunch = false;
                walker.Punched += OnPunched;
                walker.Hide();
            }
            return true;
        }

        private void OnDestroy() { foreach (var walker in walkers) if (walker != null) walker.Punched -= OnPunched; }
        // Switching child objects while this one is being switched off is not allowed: end now, hide them on the next step.
        private void OnDisable() { if (phase == Phase.Crossing) { phase = Phase.Spent; Spend(); hidePending = true; } }

        private void FixedUpdate()
        {
            if (hidePending) { hidePending = false; Finish(); }
            if (!Live) { if (phase == Phase.Crossing && session.IsSettled) Finish(); return; }
            switch (phase)
            {
                case Phase.Ready:
                    if (MayStart && InReach()) { head = 0f; phase = Phase.Crossing; Note("line sets off"); Sound(startSound, transform.position); }
                    break;
                case Phase.Crossing:
                    Advance();
                    break;
                case Phase.Spent:
                    if (TryRearm(transform.position)) phase = Phase.Ready;
                    break;
            }
        }

        private bool InReach()
        {
            var local = transform.InverseTransformPoint(RiderPosition);
            return Mathf.Abs(local.z) <= triggerReach && Mathf.Abs(local.x) <= spot.halfWidth + 4f && Mathf.Abs(local.y) < 3f;
        }

        private void Advance()
        {
            float now = Time.time;
            bool scolding = now < scoldUntil;
            if (!scolding) head += walkSpeed * Time.fixedDeltaTime;
            for (int i = 0; i < walkers.Length; i++)
            {
                var walker = walkers[i];
                float along = head - i * spacing;
                if (along < 0f) continue;
                if (along > path.Length) { walker.Hide(); continue; }
                var feet = path.Sample(along, out var forward);
                var facing = Quaternion.LookRotation(forward);
                if (!walker.Shown) walker.Show(feet, facing);
                // While scolding the teacher turns to the rider and wags; the children stand still.
                if (scolding && i == 0) facing = CrowdKit.Facing(RiderPosition - walker.Feet, facing);
                walker.MoveTo(feet, facing);
                if (scolding) walker.Pose(0f, i == 0 ? Mathf.Sin(now * 22f) * 12f : 0f);
                else walker.Pose(Mathf.Abs(Mathf.Sin(now * 9f + i)) * 0.07f, 0f);
                if (CrowdKit.Touches(riderShape, walker.Center, walker.ContactRadius))
                    HitRider(walker.Feet, -forward, bounceBack, bounceLift, recoverySeconds, bumpSound);
            }
            if (head - (walkers.Length - 1) * spacing > path.Length) Finish();
        }

        private void OnPunched(CrowdFigure who, Vector3 direction)
        {
            if (phase != Phase.Crossing || Time.time < scoldUntil) return;
            scoldUntil = Time.time + scoldSeconds;
            rider.SetVarietySpeed(this, 0f, scoldSeconds);
            rider.TryVarietyHit(this);
            Sound(scoldSound, who.Feet);
        }

        private void Finish()
        {
            foreach (var walker in walkers) if (walker != null) walker.Hide();
            phase = Phase.Spent;
            Spend();
        }
    }
}
