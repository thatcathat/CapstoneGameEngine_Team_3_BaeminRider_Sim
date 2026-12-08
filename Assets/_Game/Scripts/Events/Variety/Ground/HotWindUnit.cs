using UnityEngine;

namespace DeliveryRider
{
    // List 9 "실외기 열풍" (avoid): an outdoor AC unit set back at the road side blows hot air across the road in bursts. A rider
    // on foot in the blast slides sideways toward the middle of the road (and the traffic); a flying rider is blown
    // off course. Between bursts the air is still, so the rider can time the dash past it.
    public sealed class HotWindUnit : GroundEvent
    {
        [SerializeField] private Transform fan;
        [Tooltip("Each child is one heat streak.")]
        [SerializeField] private Transform gusts;
        [Header("Test values")]
        [SerializeField] private Vector3 windCenter = new Vector3(0f, 1f, 2f);
        [SerializeField] private Vector3 windSize = new Vector3(2.2f, 2f, 4.8f);
        [SerializeField, Min(0.1f)] private float blowSeconds = 2.2f;
        [SerializeField, Min(0.1f)] private float stillSeconds = 1.6f;
        [SerializeField, Min(0f)] private float pushSpeed = 8f;
        [SerializeField, Range(0f, 1f)] private float keepAlongShare = 0.4f;
        [SerializeField, Min(0.1f)] private float slideSeconds = 1.1f;
        [SerializeField, Min(0f)] private float airPush = 14f;
        [SerializeField, Min(0f)] private float fanDegrees = 1400f;

        private float offset;

        // The unit stands at the road edge and blows toward the middle of the road.
        public override void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate at)
        {
            base.Place(owner, ground, at);
            var right = at.rotation * Vector3.right;
            var inward = Flat(-right * (at.side == 0 ? 1 : at.side));
            if (inward.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(inward.normalized, Vector3.up);
        }

        protected override void Begin() => offset = Random.Range(0f, blowSeconds + stillSeconds);

        private bool Blowing => (Time.time + offset) % (blowSeconds + stillSeconds) < blowSeconds;

        private void Update()
        {
            if (!Ready) return;
            float power = Blowing ? 1f : 0.08f;
            if (fan != null) fan.Rotate(0f, 0f, fanDegrees * power * Time.deltaTime, Space.Self);
            if (gusts == null) return;
            for (int i = 0; i < gusts.childCount; i++)
            {
                var streak = gusts.GetChild(i);
                if (streak.gameObject.activeSelf != Blowing) streak.gameObject.SetActive(Blowing);
                if (!Blowing) continue;
                float t = (Time.time * 1.8f + i * 0.37f) % 1f;
                streak.localPosition = new Vector3((i % 3 - 1) * 0.5f, 0.5f + (i % 2) * 0.6f + Mathf.Sin(Time.time * 9f + i) * 0.1f, -0.1f + t * 4f);
            }
        }

        private void FixedUpdate()
        {
            if (!Running || !Blowing || !RiderIn(windCenter, windSize)) return;
            var blow = transform.forward;
            if (rider.IsAccidentAirborne) { rider.GroundAccelerate(blow * airPush, float.PositiveInfinity); return; }
            if (rider.IsGroundSlideOf(this) || !CanStrike || !RiderOnFeet) return;
            if (!rider.TryHazardSlip(this, blow, slideSeconds)) return;
            var along = Vector3.ProjectOnPlane(Flat(rider.Velocity), blow) * keepAlongShare;
            rider.GroundSteerSlide(this, blow * pushSpeed + along);
            Sound("hydrant_spray", transform.position);
            Note("blown sideways");
        }
    }
}
