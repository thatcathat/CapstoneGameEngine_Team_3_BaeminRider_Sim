using UnityEngine;

namespace DeliveryRider
{
    // Food snatchers (64 dog, 66 gull, 67 raccoon, 68 pickpocket, 69 rival drone). Only a rider who has carried the food
    // for a while is targeted, and two snatches from this pack never come close together. Each kind gives a short tell,
    // then lunges; a punch during the tell or lunge knocks the snatcher away empty-handed. Once it has the food it runs
    // (see CrowdThief) and a punch gets the food back.
    public sealed class CrowdSnatch : CrowdHazard
    {
        public enum Approach { Dash, Dive, Leap, Sneak, Track }
        public enum Getaway { Road, Loop }
        private enum Phase { Idle, Tell, Lunge, Run, Tumble, Spent }
        [SerializeField] private CrowdThief thief;
        [SerializeField] private Approach approach;
        [SerializeField] private Getaway getaway;
        [Tooltip("Resting point (local to the event).")]
        [SerializeField] private Vector3 restOffset;
        [SerializeField] private bool hiddenAtRest;
        [Tooltip("Raccoon: the trash can lid that lifts during the tell.")]
        [SerializeField] private Transform lid;
        [Tooltip("Gull wings (flap) or drone rotor (spin).")]
        [SerializeField] private Transform[] flappers = System.Array.Empty<Transform>();
        [SerializeField] private Transform rotor;
        [Tooltip("Pickpocket: the group that steps into the rider's way after the snatch.")]
        [SerializeField] private CrowdFigure[] bystanders = System.Array.Empty<CrowdFigure>();
        [Header("Test values")]
        [SerializeField, Min(0.5f)] private float triggerRadius = 6f;
        [SerializeField, Min(0f)] private float tellSeconds = 0.4f;
        [SerializeField, Min(0.05f)] private float lungeSeconds = 0.45f;
        [SerializeField, Min(0f)] private float lungeArc = 0.3f;
        [SerializeField, Min(0f)] private float circleRadius = 2.5f;
        [Tooltip("Drone: height above the rider while it lines up.")]
        [SerializeField, Min(0f)] private float trackHeight = 3.2f;
        [SerializeField, Min(0.5f)] private float grabReach = 1.4f;
        [Tooltip("Seconds of carrying the food before snatchers may strike (no snatch right after pickup).")]
        [SerializeField, Min(0f)] private float pickupGrace = 8f;
        [Tooltip("No two snatches from this pack closer together than this (seconds).")]
        [SerializeField, Min(0f)] private float packGap = 25f;
        [SerializeField, Min(0.5f)] private float loopAlong = 3.2f, loopAcross = 1.4f;
        [SerializeField, Min(1)] private int loopLaps = 2;
        [SerializeField, Min(0f)] private float blockSeconds = 1.6f, blockSpeed = 3f;
        [SerializeField, Min(0.1f)] private float tumbleSeconds = 0.7f;
        [SerializeField] private string tellSound = "cat_ready", grabSound = "monkey_grab", knockSound = "cat_hit";
        private static float lastSnatchAt = float.NegativeInfinity;
        private Phase phase;
        private float phaseAt, carryingSince;
        private Vector3 lungeFrom, tumbleFrom, lidRest;
        private Vector3[] roadRoute, bystanderSpots;
        private Quaternion[] bystanderFacing;

        private Vector3 Home => transform.TransformPoint(restOffset);

        protected override bool Setup()
        {
            if (thief == null) return false;
            if (getaway == Getaway.Road) roadRoute = CrowdKit.RoadRoute(session, ground, spot, 16);
            if (lid != null) lidRest = lid.localPosition;
            thief.Punched += OnThiefPunched;
            thief.Ended += OnThiefEnded;
            bystanderSpots = new Vector3[bystanders.Length];
            bystanderFacing = new Quaternion[bystanders.Length];
            for (int i = 0; i < bystanders.Length; i++)
            {
                bystanderSpots[i] = CrowdKit.Ground(ground, bystanders[i].transform.position);
                bystanderFacing[i] = bystanders[i].transform.rotation;
                bystanders[i].Show(bystanderSpots[i], bystanderFacing[i]);
            }
            if (lastSnatchAt > Time.time) lastSnatchAt = float.NegativeInfinity;
            Rest(true);
            return true;
        }

        private void OnDestroy()
        {
            if (thief == null) return;
            thief.Punched -= OnThiefPunched;
            thief.Ended -= OnThiefEnded;
        }

        private void FixedUpdate()
        {
            float now = Time.time, age = now - phaseAt;
            if (session.Stage != DeliveryStage.Carrying) carryingSince = now;
            Animate(now);
            Bystanders(now, age);
            if (!Live) { if (session.IsSettled && phase != Phase.Run && phase != Phase.Spent) { Rest(true); Enter(Phase.Spent); } return; }
            switch (phase)
            {
                case Phase.Idle:
                    IdleMotion(now);
                    if (Ready(now)) { Enter(Phase.Tell); Sound(tellSound, thief.transform.position); }
                    break;
                case Phase.Tell:
                    if (session.Stage != DeliveryStage.Carrying || RiderDistance(Home) > triggerRadius * 1.8f) { Rest(true); Enter(Phase.Idle); break; }
                    TellMotion(now, age);
                    if (age >= tellSeconds) { lungeFrom = thief.transform.position; Enter(Phase.Lunge); }
                    break;
                case Phase.Lunge:
                    float k = Mathf.Clamp01(age / lungeSeconds);
                    var target = GrabPoint();
                    var point = Vector3.Lerp(lungeFrom, target, k) + Vector3.up * (4f * lungeArc * k * (1f - k));
                    thief.MoveTo(point, CrowdKit.Facing(target - lungeFrom, thief.transform.rotation));
                    if (k >= 1f) Grab(now);
                    break;
                case Phase.Run:
                    break;
                case Phase.Tumble:
                    float t = Mathf.Clamp01(age / tumbleSeconds);
                    var home = RestPoint(now);
                    thief.MoveTo(Vector3.Lerp(tumbleFrom, home, t) + Vector3.up * (4f * 1.2f * t * (1f - t)), thief.transform.rotation);
                    thief.Pose(0f, 0f, t * 720f);
                    if (t >= 1f) { Rest(false); Enter(Phase.Spent); }
                    break;
                case Phase.Spent:
                    IdleMotion(now);
                    if (TryRearm(Home)) { Rest(true); Enter(Phase.Idle); }
                    break;
            }
        }

        private bool Ready(float now)
            => MayStart && session.Stage == DeliveryStage.Carrying && now - carryingSince >= pickupGrace
            && now - lastSnatchAt >= packGap && RiderDistance(Home) <= triggerRadius && RiderLevel(transform.position, 4f);

        private Vector3 GrabPoint()
        {
            if (approach == Approach.Dash || approach == Approach.Sneak)
                return CrowdKit.Ground(ground, RiderPosition);
            return riderShape != null ? riderShape.bounds.center + Vector3.up * 0.3f : RiderPosition + Vector3.up;
        }

        private void Grab(float now)
        {
            bool reached = CrowdKit.FlatDistance(thief.transform.position, RiderPosition) <= grabReach;
            if (!reached || !session.TryLoseFood(thief.transform)) { Knock(); return; }
            lastSnatchAt = now;
            Sound(grabSound, thief.transform.position);
            thief.Pose(0f, 0f);
            thief.Run(session, GetawayRoute());
            Note("snatched the food");
            Enter(Phase.Run);
        }

        private Vector3[] GetawayRoute()
        {
            var from = thief.transform.position;
            if (getaway == Getaway.Loop)
            {
                var center = Home + transform.forward * (loopAcross * 0.6f);
                const int perLap = 8;
                float start = Mathf.Atan2(Vector3.Dot(from - center, transform.forward), Vector3.Dot(from - center, transform.right));
                var points = new Vector3[perLap * loopLaps + 1];
                for (int i = 0; i < perLap * loopLaps; i++)
                {
                    float a = start + (i + 1) * Mathf.PI * 2f / perLap;
                    points[i] = CrowdKit.Ground(ground, center + transform.right * (Mathf.Cos(a) * loopAlong) + transform.forward * (Mathf.Sin(a) * loopAcross));
                }
                points[points.Length - 1] = CrowdKit.Ground(ground, Home);
                return points;
            }
            // Join the road route at the point nearest the snatch and run on from there.
            int nearest = 0;
            float best = float.PositiveInfinity;
            for (int i = 0; i < roadRoute.Length; i++)
            {
                float d = CrowdKit.FlatDistance(roadRoute[i], from);
                if (d < best) { best = d; nearest = i; }
            }
            int first = Mathf.Min(nearest + 1, roadRoute.Length - 1);
            var rest = new Vector3[roadRoute.Length - first];
            System.Array.Copy(roadRoute, first, rest, 0, rest.Length);
            return rest;
        }

        private void OnThiefPunched(CrowdThief who)
        {
            if (phase == Phase.Tell || phase == Phase.Lunge) Knock();
        }

        private void OnThiefEnded(CrowdThief who, bool recovered)
        {
            if (recovered) { Knock(); return; }
            // Got away: gone until the event re-arms.
            thief.SetVisible(false);
            Enter(Phase.Spent);
        }

        private void Knock()
        {
            Sound(knockSound, thief.transform.position);
            tumbleFrom = thief.transform.position;
            Enter(Phase.Tumble);
        }

        // Puts the snatcher back at rest (hidden for the raccoon), lid closed.
        private void Rest(bool resetPosition)
        {
            thief.SetVisible(!hiddenAtRest);
            thief.Pose(0f, 0f);
            if (lid != null) lid.localPosition = lidRest;
            if (resetPosition || hiddenAtRest) thief.Teleport(RestPoint(Time.time), transform.rotation);
        }

        private Vector3 RestPoint(float now)
        {
            if (approach == Approach.Dive)
            {
                float a = now * 0.9f;
                return Home + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * circleRadius;
            }
            return Home;
        }

        private void IdleMotion(float now)
        {
            if (approach == Approach.Dive)
            {
                var p = RestPoint(now);
                var tangent = new Vector3(-Mathf.Sin(now * 0.9f), 0f, Mathf.Cos(now * 0.9f));
                thief.MoveTo(p, Quaternion.LookRotation(tangent));
                thief.Pose(0f, 0f, -20f);
            }
            else if (approach == Approach.Track) thief.Pose(Mathf.Sin(now * 2f) * 0.15f, 0f);
            else if (!hiddenAtRest) thief.Pose(Mathf.Abs(Mathf.Sin(now * 2.5f)) * 0.03f, 0f);
        }

        private void TellMotion(float now, float age)
        {
            var toRider = CrowdKit.Facing(RiderPosition - thief.transform.position, thief.transform.rotation);
            switch (approach)
            {
                case Approach.Dash:
                    thief.MoveTo(Home, toRider);
                    thief.Pose(Mathf.Abs(Mathf.Sin(age * 25f)) * 0.12f, -10f);
                    break;
                case Approach.Dive:
                    thief.MoveTo(Home + Vector3.up * Mathf.Sin(age * 12f) * 0.2f, toRider);
                    thief.Pose(0f, -15f);
                    break;
                case Approach.Leap:
                    thief.SetVisible(true);
                    if (lid != null) lid.localPosition = lidRest + Vector3.up * (0.25f + Mathf.Abs(Mathf.Sin(age * 30f)) * 0.08f);
                    thief.MoveTo(Home + Vector3.up * 0.35f, toRider);
                    break;
                case Approach.Sneak:
                    thief.MoveTo(Home, toRider);
                    thief.Pose(0f, 20f);
                    break;
                case Approach.Track:
                    var above = (riderShape != null ? riderShape.bounds.center : RiderPosition) + Vector3.up * trackHeight + CrowdKit.Flat(rider.Velocity) * 0.25f;
                    var current = thief.transform.position;
                    thief.MoveTo(Vector3.Lerp(current, above, 1f - Mathf.Exp(-6f * Time.fixedDeltaTime)), toRider);
                    thief.Pose(0f, 0f, Mathf.Sin(age * 18f) * 8f);
                    break;
            }
        }

        private void Animate(float now)
        {
            bool fast = phase == Phase.Tell || phase == Phase.Lunge || phase == Phase.Run;
            for (int i = 0; i < flappers.Length; i++)
                if (flappers[i] != null) flappers[i].localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * Mathf.Sin(now * (fast ? 22f : 9f)) * 35f);
            if (rotor != null) rotor.localRotation = Quaternion.Euler(0f, now * (fast ? 1440f : 900f) % 360f, 0f);
        }

        // Pickpocket's friends step into the rider's way right after the snatch, then go back.
        private void Bystanders(float now, float age)
        {
            for (int i = 0; i < bystanders.Length; i++)
            {
                var b = bystanders[i];
                if (!b.Standing) continue;
                bool blocking = phase == Phase.Run && age < blockSeconds;
                if (blocking) b.StepToward(RiderPosition, blockSpeed, ground);
                else if (CrowdKit.FlatDistance(b.Feet, bystanderSpots[i]) > 0.2f) b.StepToward(bystanderSpots[i], 1.5f, ground);
                else { b.MoveTo(bystanderSpots[i], bystanderFacing[i]); b.Pose(Mathf.Abs(Mathf.Sin(now * 2f + i)) * 0.03f, 0f); }
            }
        }

        private void Enter(Phase value)
        {
            if (value == Phase.Spent && phase != Phase.Spent) Spend();
            phase = value;
            phaseAt = Time.time;
        }
    }
}
