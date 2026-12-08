using UnityEngine;

namespace DeliveryRider
{
    // #61 festival fireworks: a roadside launcher fires as the rider comes by. Two rockets burst over the road and
    // white out the screen; the third is a dud that skitters along the ground after the rider and blows them up.
    public sealed class FireworksHazard : FallHazard
    {
        [SerializeField] private Transform launcher;
        [SerializeField] private Transform[] rockets = System.Array.Empty<Transform>();
        [SerializeField] private FallDebris[] sparks = System.Array.Empty<FallDebris>();
        [SerializeField] private Color[] colors = { new Color(1f, 0.3f, 0.4f), new Color(0.3f, 0.8f, 1f), new Color(1f, 0.85f, 0.2f) };
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float rocketGap = 0.7f;
        [SerializeField, Min(0.1f)] private float riseSeconds = 0.6f;
        [SerializeField, Min(1f)] private float burstHeight = 8f;
        [SerializeField, Min(1f)] private float dudSpeed = 9f;
        [SerializeField, Min(0.1f)] private float dudSeconds = 1.6f;
        [SerializeField, Min(0.1f)] private float blastRadius = 1.6f;
        [SerializeField, Min(0f)] private float blastLift = 9f;
        [SerializeField, Min(0f)] private float blastPush = 5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField] private string launchSound = "cargo_throw", burstSound = "manhole_burst";
        private FlashCover cover;
        private Vector3[] homes, from, to;
        private float[] firedAt;
        private float sequenceAt = float.NegativeInfinity;
        private int next = -1, burstIndex;

        public override void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate place)
        {
            base.Place(owner, roads, place);
            // The launcher stands on the pavement beside this road.
            var p = launcher.localPosition; p.x = Mathf.Max(2f, place.halfWidth + 0.8f); launcher.localPosition = p;
        }

        protected override void Begin()
        {
            homes = new Vector3[rockets.Length];
            from = new Vector3[rockets.Length];
            to = new Vector3[rockets.Length];
            firedAt = new float[rockets.Length];
            for (int i = 0; i < rockets.Length; i++) { homes[i] = rockets[i].localPosition; firedAt[i] = -1f; }
            cover = CoverOverlay.Create<FlashCover>(transform, session);
        }

        private void Update()
        {
            if (!Live) return;
            if (next < 0 && CanStrike && RiderWithin(launcher.position, triggerRadius)) { Rearm(); next = 0; sequenceAt = Time.time; }
            if (next >= 0 && next < rockets.Length && Time.time >= sequenceAt + next * rocketGap) Fire(next++);
            for (int i = 0; i < rockets.Length; i++) if (firedAt[i] >= 0f) Move(i);
            if (next >= rockets.Length && Time.time >= sequenceAt + rearmSeconds) Reload();
        }

        private bool IsDud(int i) => i == rockets.Length - 1;

        private void Fire(int i)
        {
            firedAt[i] = Time.time;
            from[i] = rockets[i].position;
            var between = Vector3.Lerp(launcher.position, RiderCenter, 0.6f);
            to[i] = IsDud(i) ? from[i] : Ground(between) + Vector3.up * burstHeight;
            Sound(launchSound, from[i]);
        }

        private void Move(int i)
        {
            float age = Time.time - firedAt[i];
            var rocket = rockets[i];
            if (!IsDud(i))
            {
                float t = Mathf.Clamp01(age / riseSeconds);
                rocket.position = Vector3.Lerp(from[i], to[i], 1f - (1f - t) * (1f - t));
                rocket.rotation = Quaternion.LookRotation(to[i] - from[i]) * Quaternion.Euler(90f, 0f, 0f);
                if (t >= 1f) Burst(i, 1f, false);
                return;
            }
            // The dud zigzags along the ground towards the rider.
            var chase = Flat(RiderFeet - rocket.position);
            var side = Vector3.Cross(Vector3.up, chase.normalized) * Mathf.Sin(age * 14f) * 0.6f;
            var step = (chase.normalized + side).normalized * (dudSpeed * Time.deltaTime);
            rocket.position = Ground(rocket.position + step) + Vector3.up * 0.2f;
            if (step.sqrMagnitude > 1e-6f) rocket.rotation = Quaternion.LookRotation(step) * Quaternion.Euler(90f, 0f, 0f);
            bool near = Touches(rocket.position, blastRadius);
            if (near || age >= dudSeconds) Burst(i, 0.6f, near);
        }

        private void Burst(int i, float flash, bool blast)
        {
            firedAt[i] = -1f;
            var at = rockets[i].position;
            rockets[i].gameObject.SetActive(false);
            if (sparks.Length > 0) sparks[burstIndex++ % sparks.Length].Burst(at, Vector3.zero, Ground(at).y + 0.05f);
            Sound(burstSound, at);
            var color = colors.Length > 0 ? colors[i % colors.Length] : Color.white;
            if (blast || RiderWithin(at, 30f)) cover.Flash(flash, color);
            if (!blast) return;
            var away = Flat(RiderCenter - at);
            away = away.sqrMagnitude > 0.01f ? away.normalized : Flat(rider.transform.forward).normalized;
            rider.TryHazardCrash(this, away * blastPush + Vector3.up * blastLift, recoverySeconds);
        }

        private void Reload()
        {
            next = -1;
            for (int i = 0; i < rockets.Length; i++)
            {
                firedAt[i] = -1f;
                rockets[i].localPosition = homes[i];
                rockets[i].localRotation = Quaternion.identity;
                rockets[i].gameObject.SetActive(true);
            }
        }
    }
}
