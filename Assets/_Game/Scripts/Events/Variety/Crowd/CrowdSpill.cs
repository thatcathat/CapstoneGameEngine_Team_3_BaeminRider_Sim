using UnityEngine;

namespace DeliveryRider
{
    // A vehicle parked at the kerb empties onto the road when the rider comes near.
    // Mill (42 escaped sheep): the flock hops out of the truck and mills about the road. Sheep are soft: the rider plows
    // through (slowed, sheep bounce aside) and a punch sends one flying into the others.
    // Rush (47 bus passengers): the bus doors open on the road side and the passengers run across the road; a rider in the
    // way is trampled. Waiting a moment, going round the wave or punching a path all work.
    public sealed class CrowdSpill : CrowdHazard
    {
        public enum Mode { Mill, Rush }
        private enum Phase { Ready, Tell, Active, Spent }
        [SerializeField] private Mode mode;
        [SerializeField] private Transform vehicle;
        [Tooltip("Child of the vehicle: where the figures come out.")]
        [SerializeField] private Transform exit;
        [Tooltip("Optional: slides open during the tell (bus door).")]
        [SerializeField] private Transform door;
        [SerializeField] private CrowdFigure[] figures = System.Array.Empty<CrowdFigure>();
        [Header("Test values")]
        [Tooltip("Half the vehicle width plus a gap: how far in from the carriageway edge its centre stands.")]
        [SerializeField, Min(0f)] private float vehicleInset = 1.4f;
        [SerializeField, Min(1f)] private float triggerReach = 18f;
        [SerializeField, Min(0f)] private float tellSeconds = 0.6f;
        [SerializeField, Min(0.01f)] private float releaseInterval = 0.08f;
        [SerializeField, Min(0.1f)] private float moveSpeed = 1.3f;
        [SerializeField, Min(0.05f)] private float hopSeconds = 0.45f;
        [SerializeField, Min(0f)] private float hopHeight = 0.8f;
        [SerializeField, Min(0f)] private float exitLift = 1f;
        [SerializeField, Min(1f)] private float activeSeconds = 14f;
        [Tooltip("Mill: the flock spreads this far along the road either side of the truck.")]
        [SerializeField, Min(1f)] private float spreadAlong = 7f;
        [Header("Mill: plowing through")]
        [SerializeField, Range(0f, 1f)] private float plowSpeedScale = 0.6f;
        [SerializeField, Min(0.05f)] private float plowSeconds = 0.5f;
        [SerializeField, Min(0f)] private float plowShove = 4f, plowLift = 3f;
        [SerializeField, Min(0f)] private float plowMinimumSpeed = 1.5f;
        [Header("Rush: trampling")]
        [SerializeField, Min(0f)] private float trampleSpeed = 7f, trampleLift = 4f;
        [SerializeField, Min(0.1f)] private float trampleRecovery = 0.7f;
        [SerializeField] private string tellSound = "truck_warning", hitSound = "duck_hit", plowSound = "chicken_bounce";
        private Phase phase;
        private bool hidePending;
        private float phaseAt;
        private int released;
        private float[] releasedAt;
        private Vector3[] landing, target;
        private float[] retargetAt;
        private Vector3 along, across, doorRest;
        private Quaternion vehicleRest;

        protected override bool Setup()
        {
            if (figures.Length == 0 || vehicle == null || exit == null) return false;
            float side = spot.side < 0 ? -1f : 1f;
            along = spot.rotation * Vector3.forward;
            across = spot.rotation * Vector3.right * side;
            vehicle.position = CrowdKit.Ground(ground, spot.position + across * Mathf.Max(0f, spot.halfWidth - vehicleInset));
            // The vehicle's local -X (its door side) faces the middle of the road.
            vehicle.rotation = Quaternion.LookRotation(Vector3.Cross(across, Vector3.up));
            vehicleRest = vehicle.localRotation;
            if (door != null) doorRest = door.localPosition;
            releasedAt = new float[figures.Length];
            landing = new Vector3[figures.Length];
            target = new Vector3[figures.Length];
            retargetAt = new float[figures.Length];
            foreach (var figure in figures) figure.Hide();
            if (mode == Mode.Mill) foreach (var figure in figures) figure.IgnoreRider(riderShape, true);
            return true;
        }

        // Switching child objects while this one is being switched off is not allowed: end now, hide them on the next step.
        private void OnDisable() { if (phase == Phase.Tell || phase == Phase.Active) { phase = Phase.Spent; Spend(); hidePending = true; } }

        private void FixedUpdate()
        {
            if (hidePending) { hidePending = false; Finish(); }
            if (!Live) { if (phase != Phase.Ready && phase != Phase.Spent && session.IsSettled) Finish(); return; }
            float now = Time.time, age = now - phaseAt;
            switch (phase)
            {
                case Phase.Ready:
                    if (MayStart && RiderDistance(vehicle.position) <= triggerReach && RiderLevel(vehicle.position)) Enter(Phase.Tell, now);
                    break;
                case Phase.Tell:
                    vehicle.localRotation = vehicleRest * Quaternion.Euler(0f, 0f, Mathf.Sin(age * 40f) * 2.5f);
                    if (door != null) door.localPosition = doorRest + Vector3.forward * Mathf.Clamp01(age / tellSeconds) * 1.1f;
                    if (age >= tellSeconds) { vehicle.localRotation = vehicleRest; released = 0; Enter(Phase.Active, now); Note("spilling out"); Sound(tellSound, vehicle.position); }
                    break;
                case Phase.Active:
                    Release(now, age);
                    bool anyShown = false;
                    for (int i = 0; i < released; i++)
                    {
                        var figure = figures[i];
                        if (!figure.Shown) continue;
                        anyShown = true;
                        if (figure.Standing) Steer(i, figure, now);
                        if (figure.Standing) Contact(figure);
                    }
                    bool timeUp = age >= activeSeconds && (mode == Mode.Rush || RiderDistance(vehicle.position) > 12f);
                    if (timeUp || age >= activeSeconds * 2f || (released == figures.Length && !anyShown)) Finish();
                    break;
                case Phase.Spent:
                    if (TryRearm(vehicle.position)) phase = Phase.Ready;
                    break;
            }
        }

        private void Release(float now, float age)
        {
            while (released < figures.Length && age >= released * releaseInterval)
            {
                int i = released++;
                var exitPoint = CrowdKit.Ground(ground, exit.position);
                var outward = mode == Mode.Rush ? -across : CrowdKit.Flat(exit.position - vehicle.position).normalized;
                var spread = along * Random.Range(-0.8f, 0.8f);
                landing[i] = CrowdKit.Ground(ground, exitPoint + outward * Random.Range(1.6f, 2.6f) + spread);
                target[i] = mode == Mode.Rush ? RushTarget(landing[i]) : MillTarget();
                retargetAt[i] = mode == Mode.Rush ? float.PositiveInfinity : now + Random.Range(1.2f, 2.6f);
                releasedAt[i] = now;
                figures[i].Show(exitPoint + Vector3.up * exitLift, CrowdKit.Facing(outward, vehicle.rotation));
            }
        }

        private void Steer(int i, CrowdFigure figure, float now)
        {
            float age = now - releasedAt[i];
            if (age < hopSeconds)
            {
                float k = age / hopSeconds;
                var start = CrowdKit.Ground(ground, exit.position) + Vector3.up * exitLift;
                var point = Vector3.Lerp(start, landing[i], k) + Vector3.up * (4f * hopHeight * k * (1f - k));
                figure.MoveTo(point, CrowdKit.Facing(landing[i] - start, figure.transform.rotation));
                return;
            }
            if (figure.StepToward(target[i], moveSpeed, ground) || now >= retargetAt[i])
            {
                if (mode == Mode.Rush) { figure.Hide(); return; }
                target[i] = MillTarget();
                retargetAt[i] = now + Random.Range(1.2f, 2.6f);
            }
            float rate = mode == Mode.Rush ? 14f : 7f;
            figure.Pose(Mathf.Abs(Mathf.Sin(now * rate + i * 1.7f)) * (mode == Mode.Rush ? 0.1f : 0.06f), mode == Mode.Rush ? 12f : 0f);
        }

        private void Contact(CrowdFigure figure)
        {
            if (!CrowdKit.Touches(riderShape, figure.Center, figure.ContactRadius + (mode == Mode.Mill ? 0.15f : 0f))) return;
            if (mode == Mode.Rush)
            {
                HitRider(figure.Feet, -across, trampleSpeed, trampleLift, trampleRecovery, hitSound);
                return;
            }
            if (rider.HorizontalSpeed < plowMinimumSpeed) return;
            var shove = CrowdKit.Flat(figure.Feet - RiderPosition).normalized * plowShove + CrowdKit.Flat(rider.Velocity) * 0.4f;
            if (figure.Knock(shove + Vector3.up * plowLift)) { Note("plowed a figure aside"); Sound(plowSound, figure.Feet); }
            rider.SetVarietySpeed(this, plowSpeedScale, plowSeconds);
        }

        private Vector3 MillTarget()
        {
            float half = Mathf.Max(0.5f, spot.halfWidth - 0.6f);
            return CrowdKit.Ground(ground, spot.position + along * Random.Range(-spreadAlong, spreadAlong) + across * Random.Range(-half, half));
        }

        private Vector3 RushTarget(Vector3 from)
        {
            var offset = Vector3.Dot(from - spot.position, along);
            return CrowdKit.Ground(ground, spot.position + along * (offset + Random.Range(-1.5f, 1.5f)) - across * (spot.halfWidth + 2f));
        }

        private void Enter(Phase value, float now) { phase = value; phaseAt = now; }

        private void Finish()
        {
            foreach (var figure in figures) if (figure != null) figure.Hide();
            if (vehicle != null) vehicle.localRotation = vehicleRest;
            if (door != null) door.localPosition = doorRest;
            phase = Phase.Spent;
            Spend();
        }
    }
}
