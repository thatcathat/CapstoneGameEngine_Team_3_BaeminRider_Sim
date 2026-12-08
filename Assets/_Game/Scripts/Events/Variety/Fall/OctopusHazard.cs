using UnityEngine;

namespace DeliveryRider
{
    // #62 octopus: an octopus in a fish shop's tank leaps at a passing rider's face. Caught, the rider sees only
    // octopus; each mash press peels an arm off, and it lets go with a squirt of ink. A miss lands it on the road and
    // it crawls back to its tank.
    public sealed class OctopusHazard : FallHazard
    {
        private enum Phase { InTank, Leaping, OnFace, Crawling, Flung }
        [SerializeField] private Transform octopus;
        [SerializeField] private Transform[] arms = System.Array.Empty<Transform>();
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float leapSeconds = 0.65f;
        [SerializeField, Min(0f)] private float leapArc = 1.8f;
        [SerializeField, Min(0.1f)] private float catchRadius = 0.6f;
        [SerializeField, Min(0.1f)] private float holdSeconds = 3.5f;
        [SerializeField, Min(0f)] private float secondsPerPress = 0.45f;
        [SerializeField, Range(0f, 1f)] private float grabbedSpeedScale = 0.9f;
        [SerializeField, Min(0.1f)] private float crawlSpeed = 2.5f;
        [SerializeField] private string leapSound = "monkey_jump", grabSound = "chicken_attach", letGoSound = "hydrant_spray";
        private MashEscape mash;
        private OctopusCover cover;
        private Phase phase;
        private float phaseTime;
        private Vector3 tankLocal, from;
        private Quaternion[] armRest;
        private int peeled;

        protected override void Begin()
        {
            tankLocal = octopus.localPosition;
            armRest = new Quaternion[arms.Length];
            for (int i = 0; i < arms.Length; i++) armRest[i] = arms[i].localRotation;
            mash = MashEscape.On(rider);
            mash.Pressed += OnPressed;
            mash.Released += OnReleased;
            cover = CoverOverlay.Create<OctopusCover>(transform, session);
        }

        private void OnDestroy()
        {
            if (mash == null) return;
            mash.Pressed -= OnPressed;
            mash.Released -= OnReleased;
        }

        private void Update()
        {
            if (!Live) return;
            float dt = Time.deltaTime;
            phaseTime += dt;
            Wriggle();
            switch (phase)
            {
                case Phase.InTank:
                    octopus.localPosition = tankLocal + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.06f);
                    if (CanStrike && RiderWithin(home, triggerRadius)) { Rearm(); from = octopus.position; Enter(Phase.Leaping); Sound(leapSound, from); }
                    break;
                case Phase.Leaping:
                    float t = Mathf.Clamp01(phaseTime / leapSeconds);
                    var target = RiderHead + rider.transform.forward * 0.3f;
                    octopus.position = Vector3.Lerp(from, target, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * leapArc);
                    octopus.Rotate(Vector3.right, 500f * dt, Space.Self);
                    if (t >= 0.85f && Touches(octopus.position, catchRadius) && Grab()) break;
                    if (t >= 1f) { octopus.position = Ground(octopus.position); octopus.rotation = transform.rotation; Enter(Phase.Crawling); }
                    break;
                case Phase.Crawling:
                    var tank = transform.TransformPoint(tankLocal);
                    var flat = Ground(Vector3.MoveTowards(octopus.position, tank, crawlSpeed * dt));
                    if (Flat(tank - octopus.position).sqrMagnitude > 0.01f) octopus.rotation = Quaternion.LookRotation(Flat(tank - octopus.position));
                    octopus.position = flat;
                    if (Flat(tank - octopus.position).magnitude < 0.6f || phaseTime > 8f) Home();
                    break;
                case Phase.Flung:
                    octopus.position = Vector3.Lerp(from, transform.TransformPoint(tankLocal), phaseTime / 0.8f) + Vector3.up * (Mathf.Sin(Mathf.Clamp01(phaseTime / 0.8f) * Mathf.PI) * 3f);
                    octopus.Rotate(new Vector3(700f, 300f, 0f) * dt, Space.Self);
                    if (phaseTime >= 0.8f) Home();
                    break;
            }
        }

        private void LateUpdate()
        {
            if (phase != Phase.OnFace) return;
            octopus.position = RiderHead - Vector3.up * 0.3f + rider.transform.forward * 0.45f;
            octopus.rotation = rider.transform.rotation * Quaternion.Euler(-70f, 180f, Mathf.Sin(Time.time * 6f) * 10f);
        }

        private void Wriggle()
        {
            for (int i = 0; i < arms.Length; i++)
            {
                bool off = phase == Phase.OnFace && i < peeled;
                float swing = Mathf.Sin(Time.time * (phase == Phase.InTank ? 3f : 9f) + i) * (off ? 50f : 15f);
                arms[i].localRotation = armRest[i] * Quaternion.Euler(swing + (off ? -60f : 0f), 0f, 0f);
            }
        }

        private bool Grab()
        {
            if (!rider.TryVarietyHit(this) || !mash.Hold(this, holdSeconds, secondsPerPress, grabbedSpeedScale)) return false;
            peeled = 0;
            Enter(Phase.OnFace);
            cover.Show(holdSeconds + 0.3f);
            Sound(grabSound, RiderHead);
            return true;
        }

        private void OnPressed(Object source)
        {
            if (source != this || phase != Phase.OnFace) return;
            peeled = Mathf.Min(arms.Length, peeled + 1);
            cover.Press();
        }

        private void OnReleased(Object source)
        {
            if (source != this || phase != Phase.OnFace || cover == null) return;
            cover.Hide();
            from = octopus.position;
            Enter(Phase.Flung);
            Sound(letGoSound, from);
        }

        private void Home()
        {
            octopus.localPosition = tankLocal;
            octopus.localRotation = Quaternion.identity;
            Enter(Phase.InTank);
        }

        private void Enter(Phase value) { phase = value; phaseTime = 0f; }
    }
}
