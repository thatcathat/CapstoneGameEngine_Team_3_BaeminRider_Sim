using UnityEngine;

namespace DeliveryRider
{
    // 16 Bowling ball: a small, very fast ball comes straight down the rider's lane. Jump it. A hit flips the rider
    // straight up like a pin (high, little sideways travel); walkers in its path are skittled as well.
    public sealed class BowlingBallHazard : RollActorHazard
    {
        [Header("Bowling ball (test values)")]
        [SerializeField, Min(1f)] private float minimumLead = 16f;
        [SerializeField, Min(1f)] private float maximumLead = 24f;
        [SerializeField, Min(0f)] private float laneMargin = 0.4f;
        [SerializeField, Min(0.1f)] private float speed = 14f;
        [SerializeField, Min(1f)] private float travel = 45f;
        [SerializeField, Min(0.05f)] private float radius = 0.24f;
        [SerializeField, Min(0f)] private float pinBack = 4f;
        [SerializeField, Min(0f)] private float pinUp = 11f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1.3f;
        [SerializeField, Min(0f)] private float walkerKnock = 9f;
        private Vector3 position, direction;
        private float travelled, spin;
        private bool hit;

        protected override bool ShouldStart()
            => RiderNear(transform.position, triggerRadius) && Mathf.Abs(RoadCoords(rider.transform.position).y) < spot.halfWidth + 2f
               && Approaching(transform.position);

        protected override void Warn()
        {
            HeadOn(minimumLead, maximumLead, laneMargin, out float along, out float lane, out float sign);
            direction = RoadAxis * sign;
            position = RoadPoint(along, lane, radius + 0.1f);
            travelled = 0f;
            spin = 0f;
            hit = false;
            Show(0, true);
            Pose();
            Sound("tire_roll", position);
        }

        // Spins on the spot before it is bowled.
        protected override void WarnStep(float dt) { spin += 900f * dt; Pose(); }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            float move = speed * dt;
            var from = position;
            travelled += move;
            position = OnGround(position + direction * move, radius + 0.1f);
            spin += move / radius * Mathf.Rad2Deg;
            Pose();
            KnockWalkers(position, radius + 0.35f, direction * walkerKnock + Vector3.up * 6f);
            if (!hit && Touches(from - Vector3.up * radius, position - Vector3.up * radius, radius, radius * 2f))
            {
                hit = true;
                if (Crash(this, direction * pinBack + Vector3.up * pinUp, recoverySeconds))
                    AudioManager.Instance?.PlaySFX("duck_hit");
            }
            return travelled < travel;
        }

        private void Pose() => actors[0].SetPositionAndRotation(position, Quaternion.LookRotation(direction) * Quaternion.Euler(spin, 0f, 0f));
    }
}
