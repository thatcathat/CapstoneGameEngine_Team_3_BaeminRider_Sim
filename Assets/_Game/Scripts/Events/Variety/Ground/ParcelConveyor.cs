using UnityEngine;

namespace DeliveryRider
{
    // List 82 "택배 컨베이어" (use): a parcel conveyor left running on the road. A rider standing on it is carried fast
    // the way it runs (they can still walk on it), and riding it off the far end pops them out with a hop and a burst
    // of speed. Going against it is slow. The belt runs one way or the other, picked per placement.
    public sealed class ParcelConveyor : GroundEvent
    {
        [Tooltip("Each child is a belt slat or a parcel moving along the belt.")]
        [SerializeField] private Transform movers;
        [Header("Test values")]
        [SerializeField] private Vector3 beltCenter = new Vector3(0f, 0.4f, 0f);
        [SerializeField] private Vector3 beltSize = new Vector3(1.3f, 0.8f, 5.0f);
        [SerializeField, Min(0f)] private float beltSpeed = 12f;
        [SerializeField, Min(0f)] private float exitHopSpeed = 5f;
        [SerializeField, Min(1f)] private float exitBoost = 1.3f;
        [SerializeField, Min(0.1f)] private float exitBoostSeconds = 1.4f;
        [Tooltip("Speed the slats and parcels are drawn at (a share of the belt speed, to stay readable).")]
        [SerializeField, Range(0f, 1f)] private float drawnSpeedShare = 0.25f;

        private bool riding;

        public override void Place(DeliverySession owner, RoadNetwork ground, HazardCandidate at)
        {
            base.Place(owner, ground, at);
            if (Random.value < 0.5f) transform.rotation *= Quaternion.Euler(0f, 180f, 0f);
        }

        private void Update()
        {
            if (!Ready || movers == null) return;
            float length = beltSize.z;
            float shift = Time.time * beltSpeed * drawnSpeedShare;
            for (int i = 0; i < movers.childCount; i++)
            {
                var m = movers.GetChild(i);
                var p = m.localPosition;
                float z = Mathf.Repeat(i * (length / movers.childCount) + shift, length) - length * 0.5f;
                m.localPosition = new Vector3(p.x, p.y, z);
            }
        }

        private void FixedUpdate()
        {
            if (!Running) return;
            bool on = RiderIn(beltCenter, beltSize) && RiderOnFeet;
            if (on)
            {
                if (!riding)
                {
                    if (!CanStrike) return;
                    Sound("tire_roll", transform.position);
                    Note("riding the conveyor");
                }
                riding = true;
                rider.GroundCarry(transform.forward * (beltSpeed * Time.fixedDeltaTime));
                return;
            }
            if (!riding) return;
            riding = false;
            // Off the far end (not the sides or the back): out with a hop and a burst.
            var local = transform.InverseTransformPoint(RiderCenter);
            if (local.z < beltSize.z * 0.5f - 0.2f || Mathf.Abs(local.x) > beltSize.x * 0.5f + RiderRadius + 0.3f) return;
            rider.TryGroundHop(exitHopSpeed);
            rider.SetVarietySpeed(this, exitBoost, exitBoostSeconds);
            Note("shot off the end");
        }
    }
}
