using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // List 6 "가스통 묶음" (use or avoid): touching the strapped gas cans sets them off one after another. Every blast
    // that reaches the rider throws them again (each can is its own source, so the juggling counts as a chain), and a
    // blast also sets off other bundles nearby. The cans come back a while after the last one went.
    public sealed class GasBundle : GroundEvent
    {
        private static readonly List<GasBundle> Live = new List<GasBundle>();

        [Tooltip("Each child is one can.")]
        [SerializeField] private Transform cans;
        [Tooltip("Each child is the blast ball of the can with the same index.")]
        [SerializeField] private Transform blasts;
        [Header("Test values")]
        [SerializeField, Min(0.1f)] private float touchRadius = 1.3f;
        [SerializeField, Min(0.1f)] private float blastRadius = 3.6f;
        [SerializeField, Min(0.36f)] private float blastInterval = 0.4f;
        [SerializeField, Min(0f)] private float upwardSpeed = 17f;
        [SerializeField, Min(0f)] private float outwardSpeed = 12f;
        [Tooltip("How much the throw leans toward the rider's own heading rather than straight away from the can.")]
        [SerializeField, Min(0f)] private float forwardBias = 1f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.7f;
        [SerializeField, Min(0.05f)] private float blastSeconds = 0.45f;
        [SerializeField, Min(0.1f)] private float blastSize = 3.2f;
        [SerializeField, Min(0f)] private float neighbourFuseSeconds = 0.3f;
        [SerializeField, Min(1f)] private float respawnSeconds = 30f;

        private float fuseAt = float.PositiveInfinity, spentAt;
        private int next;
        private bool lit;
        private readonly List<float> blastStarted = new List<float>();

        private void OnEnable() => Live.Add(this);
        private void OnDisable() => Live.Remove(this);

        protected override void Begin()
        {
            for (int i = 0; i < Count; i++) blastStarted.Add(float.NegativeInfinity);
            Restock();
        }

        private int Count => cans == null ? 0 : cans.childCount;

        // Lights the fuse (touch, another bundle's blast, or a slide into it).
        public void Ignite(float delay)
        {
            if (!Ready || lit || Count == 0) return;
            lit = true;
            next = 0;
            fuseAt = Time.time + delay;
        }

        private void Update()
        {
            if (!Ready || blasts == null) return;
            for (int i = 0; i < blasts.childCount && i < blastStarted.Count; i++)
            {
                var ball = blasts.GetChild(i);
                float t = (Time.time - blastStarted[i]) / blastSeconds;
                bool show = t >= 0f && t < 1f;
                if (ball.gameObject.activeSelf != show) ball.gameObject.SetActive(show);
                if (show) ball.localScale = Vector3.one * Mathf.Lerp(0.4f, blastSize, Mathf.Sqrt(t));
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (!lit)
            {
                if (spentAt > 0f && Time.time - spentAt >= respawnSeconds && !RiderNear(transform.position, blastRadius * 2f, 4f)) Restock();
                else if (spentAt <= 0f && CanStrike && RiderNear(transform.position, touchRadius, 2f)) Ignite(0f);
                return;
            }
            while (lit && Time.time >= fuseAt)
            {
                Blast(next);
                next++;
                fuseAt += blastInterval;
                if (next >= Count) { lit = false; spentAt = Time.time; fuseAt = float.PositiveInfinity; }
            }
        }

        private void Blast(int index)
        {
            var can = cans.GetChild(index);
            if (!can.gameObject.activeSelf) return;
            can.gameObject.SetActive(false);
            if (index < blastStarted.Count) blastStarted[index] = Time.time;
            var at = can.position;
            Sound("manhole_burst", at);
            var away = Flat(RiderCenter - at);
            if (away.magnitude <= blastRadius && RiderCenter.y - at.y < blastRadius)
            {
                // Away from the can and on the way the rider was going: using the blast is a fast way forward.
                var push = ((away.sqrMagnitude > 0.04f ? away.normalized : Vector3.zero) + RiderHeading * forwardBias).normalized;
                if (rider.TryGroundBoost(can, Vector3.up * upwardSpeed + push * outwardSpeed, recoverySeconds)) Note($"blast {index} threw the rider");
            }
            foreach (var other in Live)
                if (other != this && other.Ready && Flat(other.transform.position - at).magnitude <= blastRadius) other.Ignite(neighbourFuseSeconds);
        }

        private void Restock()
        {
            spentAt = 0f;
            lit = false;
            for (int i = 0; i < Count; i++) cans.GetChild(i).gameObject.SetActive(true);
        }
    }
}
