using UnityEngine;

namespace DeliveryRider
{
    // 23 Kickboard kid: a kid on a kick scooter shoots past from behind, weaving and drifting onto the rider's line,
    // and clips them on the way: a light shove into a short skid, no fall, no food drop. Step aside or hop as it
    // comes through. Placed on sidewalk spots (spot forward faces the road).
    public sealed class KickboardHazard : RollActorHazard
    {
        [Header("Kickboard (test values)")]
        [SerializeField, Min(1f)] private float startBehind = 16f;
        [SerializeField, Min(0f)] private float speedBonus = 6f;
        [SerializeField, Min(0.1f)] private float minimumSpeed = 12f;
        [Tooltip("Sideways drift toward the rider's line (m/s) and the weave on top of it.")]
        [SerializeField, Min(0f)] private float sideHoming = 3f;
        [SerializeField, Min(0f)] private float weave = 0.4f;
        [SerializeField, Min(0f)] private float weaveHz = 1.6f;
        [SerializeField, Min(0f)] private float sideRoom = 2.5f;
        [SerializeField, Min(0.05f)] private float radius = 0.35f;
        [SerializeField, Min(0.1f)] private float height = 1.4f;
        [SerializeField, Min(0.1f)] private float skidSeconds = 0.7f;
        [Tooltip("Gone after getting this far past the rider.")]
        [SerializeField, Min(0f)] private float passOn = 10f;
        private Vector3 last;
        private float along, side, sign;
        private bool hit;

        protected override void Warn()
        {
            var r = RoadCoords(rider.transform.position);
            float heading = Vector3.Dot(rider.Velocity, RoadAxis);
            sign = Mathf.Abs(heading) > 0.5f ? Mathf.Sign(heading) : (Random.value < 0.5f ? -1f : 1f);
            along = r.x - sign * startBehind;
            side = Mathf.Clamp(r.y + Random.Range(-1f, 1f), -(spot.halfWidth + sideRoom), spot.halfWidth + sideRoom);
            hit = false;
            last = RoadPoint(along, side, 0.05f);
            Show(0, true);
            actors[0].SetPositionAndRotation(last, Quaternion.LookRotation(RoadAxis * sign));
            Sound("pigeon_swoop", last);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            var r = RoadCoords(rider.transform.position);
            float speed = Mathf.Max(minimumSpeed, rider.HorizontalSpeed + speedBonus);
            along += sign * speed * dt;
            side = Mathf.MoveTowards(side, Mathf.Clamp(r.y, -(spot.halfWidth + sideRoom), spot.halfWidth + sideRoom), sideHoming * dt);
            float wobble = Mathf.Sin(elapsed * weaveHz * Mathf.PI * 2f) * weave;
            var feet = RoadPoint(along, side + wobble, 0.05f);
            var direction = RoadAxis * sign;
            actors[0].SetPositionAndRotation(feet, Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, -Mathf.Cos(elapsed * weaveHz * Mathf.PI * 2f) * 15f));
            if (!hit && Touches(last, feet, radius, height))
            {
                hit = true;
                var shove = direction + Across * (Mathf.Sign(r.y - (side + wobble)) * 0.8f);
                if (rider.TryHazardSlip(this, shove, skidSeconds)) AudioManager.Instance?.PlaySFX("duck_hit");
                else Trace($"touch refused ({rider.ReactionState}, grounded {rider.IsGroundedForHazards})");
            }
            last = feet;
            return (along - r.x) * sign < passOn;
        }
    }
}
