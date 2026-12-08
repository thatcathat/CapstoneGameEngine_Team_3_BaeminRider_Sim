using UnityEngine;

namespace DeliveryRider
{
    // List 7 "하수구 증기" (use): a weak manhole that puffs on a beat. Crossing it during a puff pops the rider up in a
    // short hop with a burst of speed, without falling over; between puffs it does nothing, so timing is the skill.
    public sealed class SteamVent : GroundEvent
    {
        [Tooltip("Each child is one puff ball.")]
        [SerializeField] private Transform puffs;
        [Header("Test values")]
        [SerializeField] private Vector3 grateCenter = new Vector3(0f, 0.5f, 0f);
        [SerializeField] private Vector3 grateSize = new Vector3(1.2f, 1f, 1.0f);
        [SerializeField, Min(0.1f)] private float puffSeconds = 1.0f;
        [SerializeField, Min(0.1f)] private float quietSeconds = 1.4f;
        [SerializeField, Min(0f)] private float hopSpeed = 7.5f;
        [SerializeField, Min(1f)] private float speedBoost = 1.35f;
        [SerializeField, Min(0.1f)] private float boostSeconds = 1.6f;

        private float offset;
        private int lastPuffUsed = -1;

        protected override void Begin() => offset = Random.Range(0f, puffSeconds + quietSeconds);

        private float Cycle => puffSeconds + quietSeconds;
        private int PuffIndex => Mathf.FloorToInt((Time.time + offset) / Cycle);
        private float PuffTime => (Time.time + offset) % Cycle;
        private bool Puffing => PuffTime < puffSeconds;

        private void Update()
        {
            if (!Ready || puffs == null) return;
            float t = PuffTime / puffSeconds;
            for (int i = 0; i < puffs.childCount; i++)
            {
                var ball = puffs.GetChild(i);
                float local = t - i * 0.12f;
                bool show = Puffing && local > 0f && local < 1f;
                if (ball.gameObject.activeSelf != show) ball.gameObject.SetActive(show);
                if (!show) continue;
                ball.localPosition = new Vector3(Mathf.Sin(i * 2.1f) * 0.2f, 0.3f + local * 2.6f, Mathf.Cos(i * 1.3f) * 0.15f);
                ball.localScale = Vector3.one * Mathf.Lerp(0.35f, 1.3f, local);
            }
        }

        private void FixedUpdate()
        {
            if (!Running || !Puffing || PuffIndex == lastPuffUsed || !CanStrike) return;
            if (!RiderIn(grateCenter, grateSize) || !RiderOnFeet) return;
            if (!rider.TryGroundHop(hopSpeed)) return;
            lastPuffUsed = PuffIndex;
            rider.SetVarietySpeed(this, speedBoost, boostSeconds);
            Sound("hydrant_spray", transform.position);
            Note("steam hop");
        }

        private void OnDisable() { if (rider != null) rider.ClearVarietySpeed(this); }
    }
}
