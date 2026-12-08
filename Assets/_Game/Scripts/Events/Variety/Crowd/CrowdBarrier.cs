using UnityEngine;

namespace DeliveryRider
{
    // 45 construction barrier: striped barrier sections pop out of the road across its full width as the rider comes
    // near. Running into one bounces the rider back; the answers are going round, jumping the low bar, or punching a
    // section so it flies off and opens a gap. The sections sink again after a few seconds.
    public sealed class CrowdBarrier : CrowdHazard
    {
        private enum Phase { Ready, Rising, Up, Sinking, Spent }
        [SerializeField] private CrowdFigure[] sections = System.Array.Empty<CrowdFigure>();
        [Tooltip("Flag-waving worker at the kerb (decoration, can be punched).")]
        [SerializeField] private CrowdFigure worker;
        [Tooltip("Width each section was built at; sections are stretched to fill the road.")]
        [SerializeField, Min(0.5f)] private float builtWidth = 3f;
        [Header("Test values")]
        [SerializeField, Min(1f)] private float triggerReach = 16f;
        [Tooltip("Only a rider heading for the line at least this fast sets it off.")]
        [SerializeField, Min(0f)] private float minimumClosing = 2f;
        [SerializeField, Min(0.05f)] private float riseSeconds = 0.3f;
        [SerializeField, Min(0.5f)] private float standSeconds = 7f;
        [SerializeField, Min(0f)] private float sinkDepth = 1.3f;
        [SerializeField, Min(0f)] private float bounceBack = 6f, bounceLift = 4f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.6f;
        [SerializeField] private string popSound = "truck_warning", bumpSound = "tire_hit";
        private Vector3[] slots;
        private Phase phase;
        private bool hidePending;
        private float phaseAt;
        private Vector3 workerSpot;
        private Quaternion workerFacing;

        protected override bool Setup()
        {
            if (sections.Length == 0) return false;
            float total = spot.halfWidth * 2f + 0.4f, width = total / sections.Length;
            var right = transform.right;
            slots = new Vector3[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                slots[i] = CrowdKit.Ground(ground, spot.position + right * (-total * 0.5f + width * (i + 0.5f)));
                var scale = sections[i].transform.localScale;
                sections[i].transform.localScale = new Vector3(width / builtWidth, scale.y, scale.z);
                sections[i].Hide();
            }
            if (worker != null)
            {
                float side = spot.side < 0 ? -1f : 1f;
                workerSpot = CrowdKit.Ground(ground, spot.position + right * side * (spot.halfWidth + 1.2f));
                workerFacing = Quaternion.LookRotation(-right * side);
                worker.Show(workerSpot, workerFacing);
            }
            return true;
        }

        // Switching child objects while this one is being switched off is not allowed: end now, hide them on the next step.
        private void OnDisable() { if (phase != Phase.Ready && phase != Phase.Spent) { phase = Phase.Spent; Spend(); hidePending = true; } }

        private void FixedUpdate()
        {
            if (hidePending) { hidePending = false; Finish(); }
            if (!Live) return;
            float now = Time.time, age = now - phaseAt;
            Wave(now);
            switch (phase)
            {
                case Phase.Ready:
                    if (MayStart && Approaching()) { Pop(); Sound(popSound, transform.position); }
                    break;
                case Phase.Rising:
                    SetDepth(Mathf.Clamp01(age / riseSeconds) - 1f);
                    Contacts();
                    if (age >= riseSeconds) Enter(Phase.Up);
                    break;
                case Phase.Up:
                    Contacts();
                    if (age >= standSeconds) Enter(Phase.Sinking);
                    break;
                case Phase.Sinking:
                    SetDepth(-Mathf.Clamp01(age / riseSeconds));
                    if (age >= riseSeconds) Finish();
                    break;
                case Phase.Spent:
                    if (TryRearm(transform.position)) phase = Phase.Ready;
                    break;
            }
        }

        private bool Approaching()
        {
            var local = transform.InverseTransformPoint(RiderPosition);
            if (Mathf.Abs(local.z) > triggerReach || Mathf.Abs(local.z) < 2f || Mathf.Abs(local.x) > spot.halfWidth + 3f || Mathf.Abs(local.y) > 3f) return false;
            float closing = -Mathf.Sign(local.z) * Vector3.Dot(rider.Velocity, transform.forward);
            return closing >= minimumClosing;
        }

        private void Pop()
        {
            for (int i = 0; i < sections.Length; i++) sections[i].Show(slots[i] - Vector3.up * sinkDepth, transform.rotation);
            Enter(Phase.Rising);
            Note("pops up");
        }

        // depth: -1 fully sunk, 0 standing.
        private void SetDepth(float depth)
        {
            for (int i = 0; i < sections.Length; i++)
                if (sections[i].Standing) sections[i].MoveTo(slots[i] + Vector3.up * depth * sinkDepth, transform.rotation);
        }

        private void Contacts()
        {
            foreach (var section in sections)
            {
                if (!section.Standing) continue;
                var shape = section.GetComponent<Collider>();
                if (!CrowdKit.Touches(riderShape, shape, 0.05f)) continue;
                var local = transform.InverseTransformPoint(RiderPosition);
                HitRider(section.Feet, transform.forward * Mathf.Sign(local.z), bounceBack, bounceLift, recoverySeconds, bumpSound);
            }
        }

        private void Wave(float now)
        {
            if (worker == null || !worker.Standing) return;
            if (CrowdKit.FlatDistance(worker.Feet, workerSpot) > 0.2f) { worker.StepToward(workerSpot, 2f, ground); return; }
            bool busy = phase == Phase.Rising || phase == Phase.Up;
            worker.MoveTo(workerSpot, workerFacing);
            worker.Pose(0f, busy ? Mathf.Sin(now * 12f) * 15f : 0f);
        }

        private void Enter(Phase value) { phase = value; phaseAt = Time.time; }

        private void Finish()
        {
            foreach (var section in sections) if (section != null) section.Hide();
            phase = Phase.Spent;
            Spend();
        }
    }
}
