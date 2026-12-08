using UnityEngine;

namespace DeliveryRider
{
    // 19 Giant gym ball: bounces across the road in big hops. Touching its side bounces the rider high and away
    // without an accident (no food or phone drop). Landing on top of it is a super bounce with a burst of speed,
    // so a rider can use it as a shortcut. A rider already tumbling is bounced again inside the same accident.
    public sealed class GymBallHazard : RollActorHazard
    {
        [Header("Gym ball (test values)")]
        [SerializeField, Min(0.1f)] private float radius = 0.8f;
        [SerializeField, Min(0f)] private float startOutside = 2.5f;
        [SerializeField, Min(0f)] private float rollPastKerb = 4f;
        [SerializeField, Min(0.1f)] private float speed = 4.5f;
        [SerializeField, Min(0f)] private float hopHeight = 1.3f;
        [SerializeField, Min(0.1f)] private float hopSeconds = 0.75f;
        [Header("Bounce")]
        [SerializeField, Min(0f)] private float sideBounceUp = 8f;
        [SerializeField, Min(0f)] private float sideBouncePush = 5f;
        [SerializeField, Min(0f)] private float topBounceUp = 12f;
        [SerializeField, Min(0f)] private float topBounceForward = 3f;
        [SerializeField, Min(1f)] private float topSpeedScale = 1.5f;
        [SerializeField, Min(0.1f)] private float topSpeedSeconds = 2.5f;
        [SerializeField, Min(0.05f)] private float bounceCooldown = 0.6f;
        private Vector3 start, direction, lastBottom;
        private float travelled, length, spin, nextBounceAt;

        protected override bool ShouldStart()
        {
            var r = RoadCoords(rider.transform.position);
            return Mathf.Abs(r.x) < triggerRadius && Mathf.Abs(r.y) < spot.halfWidth + 3f;
        }

        protected override void Warn()
        {
            Crossing(startOutside, rollPastKerb, out start, out direction, out length);
            travelled = spin = 0f;
            nextBounceAt = 0f;
            Show(0, true);
            lastBottom = Pose(0f);
            Sound("chicken_bounce", start);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            travelled += speed * dt;
            spin += speed * dt / radius * Mathf.Rad2Deg;
            float hop = Mathf.Repeat(elapsed / hopSeconds, 1f);
            var bottom = Pose(4f * hop * (1f - hop) * hopHeight);
            if (Time.time >= nextBounceAt && Touches(lastBottom, bottom, radius, radius * 2f)) Bounce(bottom + Vector3.up * radius);
            lastBottom = bottom;
            return travelled < length;
        }

        private void Bounce(Vector3 center)
        {
            bool onTop = RiderAbove(center.y);
            var velocity = onTop
                ? Heading * topBounceForward + Vector3.up * topBounceUp
                : Toward(center, rider.transform.position, direction) * sideBouncePush + Vector3.up * sideBounceUp;
            if (!rider.RollBounce(this, velocity)) return;
            nextBounceAt = Time.time + bounceCooldown;
            Trace(onTop ? "super bounce" : "bounce");
            // The speed burst belongs to the ball model, so the event ending does not cut it short.
            if (onTop) rider.SetVarietySpeed(actors[0], topSpeedScale, topSpeedSeconds);
            AudioManager.Instance?.PlaySFX("chicken_bounce");
        }

        // Returns the bottom of the ball; it squashes a little as it lands.
        private Vector3 Pose(float height)
        {
            var bottom = OnGround(start + direction * travelled, 0.1f) + Vector3.up * height;
            float squash = height < 0.2f ? Mathf.Lerp(0.82f, 1f, height / 0.2f) : 1f;
            actors[0].SetPositionAndRotation(bottom + Vector3.up * (radius * squash), Quaternion.LookRotation(direction) * Quaternion.Euler(spin, 0f, 0f));
            actors[0].localScale = new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash));
            return bottom;
        }

        protected override void OnReset() { if (actors.Length > 0) actors[0].localScale = Vector3.one; }
    }
}
