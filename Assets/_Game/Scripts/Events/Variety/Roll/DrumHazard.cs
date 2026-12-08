using UnityEngine;

namespace DeliveryRider
{
    // 14 Drum: a steel drum rolls off the kerb and keeps speeding up across the road, as if down a slope. It does not
    // stop for the rider: whoever it meets is bowled along the ground beside it (low and far, not a high launch).
    // Dodge by braking or swerving. A rider already flying from another hazard can still be caught (chain).
    public sealed class DrumHazard : RollActorHazard
    {
        [Header("Drum (test values)")]
        [SerializeField, Min(0.1f)] private float radius = 0.45f;
        [SerializeField, Min(0f)] private float startOutside = 2f;
        [SerializeField, Min(0f)] private float rollPastKerb = 6f;
        [SerializeField, Min(0.1f)] private float startSpeed = 4f;
        [SerializeField, Min(0.1f)] private float topSpeed = 10f;
        [SerializeField, Min(0f)] private float acceleration = 6f;
        [Tooltip("The rider is bowled along at this share of the drum's speed, never slower than minimumCarry.")]
        [SerializeField, Min(0f)] private float carryShare = 1.3f;
        [SerializeField, Min(0f)] private float minimumCarry = 8f;
        [SerializeField, Min(0f)] private float lift = 2f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1.4f;
        private Vector3 position, direction;
        private float speed, travelled, length, spin;
        private bool hit;

        protected override bool ShouldStart()
        {
            var r = RoadCoords(rider.transform.position);
            return Mathf.Abs(r.x) < triggerRadius && Mathf.Abs(r.y) < spot.halfWidth + 3f;
        }

        protected override void Warn()
        {
            Crossing(startOutside, rollPastKerb, out position, out direction, out length);
            position += Vector3.up * (radius + 0.1f);
            spin = 0f;
            Pose(position);
            Show(0, true);
            Sound("tire_roll", position);
        }

        // Rattles on the kerb before it goes.
        protected override void WarnStep(float dt) => Pose(position + Vector3.up * (Mathf.Abs(Mathf.Sin(elapsed * 25f)) * 0.06f));

        protected override void Begin()
        {
            speed = startSpeed;
            travelled = 0f;
            hit = false;
        }

        protected override bool Step(float dt)
        {
            speed = Mathf.Min(topSpeed, speed + acceleration * dt);
            float move = speed * dt;
            var from = position;
            travelled += move;
            position = OnGround(position + direction * move, radius + 0.1f);
            spin += move / radius * Mathf.Rad2Deg;
            Pose(position);
            KnockWalkers(position, radius + 0.3f, direction * speed + Vector3.up * 3f);
            if (!hit && Touches(from - Vector3.up * radius, position - Vector3.up * radius, radius, radius * 2f))
            {
                hit = true;
                if (Crash(this, direction * Mathf.Max(minimumCarry, speed * carryShare) + Vector3.up * lift, recoverySeconds))
                    AudioManager.Instance?.PlaySFX("tire_hit");
            }
            return travelled < length;
        }

        private void Pose(Vector3 at) => actors[0].SetPositionAndRotation(at, Quaternion.LookRotation(direction) * Quaternion.Euler(spin, 0f, 0f));
    }
}
