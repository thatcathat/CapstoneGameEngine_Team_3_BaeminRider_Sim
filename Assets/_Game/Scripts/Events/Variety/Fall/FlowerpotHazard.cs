using UnityEngine;

namespace DeliveryRider
{
    // #51 flowerpots: a balcony at the road edge tips its pots one after another, each thrown at where the rider is
    // heading (shadows show the spots). A hit plants a pot on the rider's head: slowed and wobbly for a moment.
    // While wearing one, the next pot just shatters on it (the helmet protects).
    public sealed class FlowerpotHazard : FallHazard
    {
        [SerializeField] private Transform[] pots = System.Array.Empty<Transform>();
        [SerializeField] private Transform[] shadows = System.Array.Empty<Transform>();
        [SerializeField] private Transform helmet;
        [SerializeField] private FallDebris shards;
        [Header("Test values")]
        [SerializeField, Min(0.05f)] private float throwGap = 0.45f;
        [SerializeField, Min(0.2f)] private float flightSeconds = 0.9f;
        [SerializeField, Min(1f)] private float gravity = 16f;
        [SerializeField, Min(0f)] private float aimScatter = 0.8f;
        [SerializeField, Min(0.05f)] private float potRadius = 0.3f;
        [SerializeField, Range(0f, 1f)] private float wornSpeedScale = 0.5f;
        [SerializeField, Min(0.1f)] private float wornSeconds = 2f;
        [SerializeField] private string tipSound = "cargo_throw", smashSound = "melon_hit";
        private Vector3[] homes, velocities;
        private bool[] flying;
        private float sequenceAt, wornUntil;
        private int nextPot = -1;

        protected override void Begin()
        {
            homes = new Vector3[pots.Length];
            velocities = new Vector3[pots.Length];
            flying = new bool[pots.Length];
            for (int i = 0; i < pots.Length; i++) homes[i] = pots[i].localPosition;
            foreach (var s in shadows) s.gameObject.SetActive(false);
            helmet.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!Live) return;
            if (nextPot < 0 && CanStrike && RiderWithin(home, triggerRadius))
            {
                Rearm();
                nextPot = 0;
                sequenceAt = Time.time;
            }
            if (nextPot >= 0 && nextPot < pots.Length && Time.time >= sequenceAt + nextPot * throwGap) Throw(nextPot++);
            for (int i = 0; i < pots.Length; i++) if (flying[i]) Fly(i, Time.deltaTime);
            if (nextPot >= pots.Length && !AnyFlying() && Time.time >= sequenceAt + rearmSeconds) Restock();
        }

        private void LateUpdate()
        {
            if (!helmet.gameObject.activeSelf) return;
            if (Time.time >= wornUntil)
            {
                helmet.gameObject.SetActive(false);
                if (shards != null) shards.Burst(helmet.position, Vector3.zero, RiderFeet.y);
                return;
            }
            helmet.position = RiderHead + Vector3.up * 0.05f;
            helmet.rotation = rider.transform.rotation * Quaternion.Euler(Mathf.Sin(Time.time * 9f) * 12f, 0f, Mathf.Sin(Time.time * 7f) * 10f);
        }

        private void Throw(int i)
        {
            var start = pots[i].position;
            var aim = PredictFeet(flightSeconds) + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * aimScatter;
            aim += Vector3.up * 0.9f;
            velocities[i] = (aim - start) / flightSeconds + Vector3.up * (0.5f * gravity * flightSeconds);
            flying[i] = true;
            Sound(tipSound, start);
        }

        private void Fly(int i, float dt)
        {
            var pot = pots[i];
            velocities[i] += Vector3.down * (gravity * dt);
            pot.position += velocities[i] * dt;
            pot.Rotate(Vector3.forward, 400f * dt, Space.Self);
            var floor = Ground(pot.position);
            float progress = velocities[i].y < 0f ? 1f - Mathf.Clamp01((pot.position.y - floor.y) / 6f) : 0.2f;
            if (i < shadows.Length) PlaceShadow(shadows[i], floor, 0.8f, progress);
            if (velocities[i].y < 0f && Touches(pot.position, potRadius)) { Smash(i, true); return; }
            if (pot.position.y <= floor.y + 0.2f) Smash(i, false);
        }

        private void Smash(int i, bool onRider)
        {
            flying[i] = false;
            pots[i].gameObject.SetActive(false);
            if (i < shadows.Length) shadows[i].gameObject.SetActive(false);
            if (shards != null) shards.Burst(pots[i].position, Vector3.zero, Ground(pots[i].position).y + 0.05f);
            Sound(smashSound, pots[i].position);
            if (!onRider || !rider.TryVarietyHit(this)) return;
            if (helmet.gameObject.activeSelf) return;
            wornUntil = Time.time + wornSeconds;
            helmet.gameObject.SetActive(true);
            rider.SetVarietySpeed(this, wornSpeedScale, wornSeconds);
        }

        private bool AnyFlying()
        {
            foreach (bool f in flying) if (f) return true;
            return false;
        }

        private void Restock()
        {
            nextPot = -1;
            for (int i = 0; i < pots.Length; i++)
            {
                pots[i].localPosition = homes[i];
                pots[i].localRotation = Quaternion.identity;
                pots[i].gameObject.SetActive(true);
            }
        }
    }
}
