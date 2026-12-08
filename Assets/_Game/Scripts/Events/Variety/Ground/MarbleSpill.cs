using UnityEngine;

namespace DeliveryRider
{
    // List 77 "구슬 쏟아짐" (jump): marbles spilled from a toy shop's jar keep rolling about. A rider on foot who runs onto
    // them loses their footing and goes into a long low tumble forward (unlike the banana's flip on the spot), and the
    // marbles scatter. Jumping over them is safe.
    public sealed class MarbleSpill : GroundEvent
    {
        [Tooltip("Each child is one marble.")]
        [SerializeField] private Transform marbles;
        [Header("Test values")]
        [SerializeField] private Vector3 spillCenter = new Vector3(0f, 0.3f, 0f);
        [SerializeField] private Vector3 spillSize = new Vector3(2.6f, 0.6f, 2.4f);
        [SerializeField, Min(0f)] private float tumbleSpeedShare = 1.25f;
        [SerializeField, Min(0f)] private float minimumTumbleSpeed = 8f;
        [SerializeField, Min(0f)] private float upwardSpeed = 3.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1.2f;
        [SerializeField, Min(0f)] private float jiggle = 0.12f;
        [SerializeField, Min(0.1f)] private float scatterSeconds = 0.6f;
        [SerializeField, Min(0f)] private float scatterDistance = 1.4f;

        private bool armed = true;
        private Vector3[] rest = new Vector3[0];
        private Vector3 scatterFrom;
        private float scatterAt = float.NegativeInfinity;

        protected override void Begin()
        {
            if (marbles == null) return;
            rest = new Vector3[marbles.childCount];
            for (int i = 0; i < rest.Length; i++) rest[i] = marbles.GetChild(i).localPosition;
        }

        private void Update()
        {
            if (!Ready || marbles == null) return;
            float s = Mathf.Clamp01((Time.time - scatterAt) / scatterSeconds);
            // Out quickly after a fall, then slowly back to the spill.
            float push = s < 1f ? Mathf.Sin(s * Mathf.PI * 0.5f) : Mathf.Max(0f, 1f - (Time.time - scatterAt - scatterSeconds) / 4f);
            var from = transform.InverseTransformPoint(scatterFrom);
            for (int i = 0; i < rest.Length && i < marbles.childCount; i++)
            {
                float a = Time.time * (1.5f + i % 5 * 0.4f) + i * 2.4f;
                var p = rest[i] + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * jiggle;
                var away = new Vector3(rest[i].x - from.x, 0f, rest[i].z - from.z);
                if (away.sqrMagnitude > 0.0001f) p += away.normalized * (scatterDistance * push);
                var m = marbles.GetChild(i);
                m.localPosition = p;
                m.Rotate(90f * Time.deltaTime, 0f, 140f * Time.deltaTime, Space.Self);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            if (!RiderIn(spillCenter, spillSize)) { armed = true; return; }
            // On foot, or already tumbling through from another hazard (the chain); a jump clears it.
            if (!armed || !CanStrike || !(RiderOnFeet || rider.IsRecovering && rider.IsGroundedForHazards)) return;
            float speed = Mathf.Max(minimumTumbleSpeed, RiderSpeed * tumbleSpeedShare);
            if (!rider.TryHazardCrash(this, RiderHeading * speed + Vector3.up * upwardSpeed, recoverySeconds)) return;
            armed = false;
            scatterFrom = RiderFeet;
            scatterAt = Time.time;
            Sound("melon_roll", transform.position);
            Note("tumble on marbles");
        }
    }
}
