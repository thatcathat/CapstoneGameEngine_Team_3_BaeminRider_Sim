using UnityEngine;

namespace DeliveryRider
{
    // 26 Rival delivery bike: a rival rider roars up from behind on the road, pulls alongside and swerves into the
    // rider, shoving them sideways off their line, then speeds away. Brake hard, or hop as it cuts in.
    public sealed class RivalBikeHazard : RollActorHazard
    {
        [Header("Rival bike (test values)")]
        [SerializeField, Min(1f)] private float startBehind = 18f;
        [SerializeField, Min(0f)] private float speedBonus = 7f;
        [SerializeField, Min(0.1f)] private float minimumSpeed = 13f;
        [SerializeField, Min(0f)] private float sideGap = 1.4f;
        [Tooltip("Starts cutting in this far behind the rider, for swerveSeconds.")]
        [SerializeField, Min(0f)] private float swerveAt = 3f;
        [SerializeField, Min(0.1f)] private float swerveSeconds = 0.45f;
        [SerializeField, Min(0.1f)] private float sideSpeed = 8f;
        [SerializeField, Min(0.05f)] private float radius = 0.45f;
        [SerializeField, Min(0.1f)] private float height = 1.5f;
        [SerializeField, Min(0f)] private float shoveSide = 7f;
        [SerializeField, Min(0f)] private float shoveForward = 4f;
        [SerializeField, Min(0f)] private float shoveUp = 3.5f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField, Min(0f)] private float passOn = 25f;
        private Vector3 last;
        private float along, side, sign, gapSide, swerveTime;
        private bool swerving, hit;

        protected override void Warn()
        {
            var r = RoadCoords(rider.transform.position);
            float heading = Vector3.Dot(rider.Velocity, RoadAxis);
            sign = Mathf.Abs(heading) > 0.5f ? Mathf.Sign(heading) : 1f;
            gapSide = r.y > 0f ? -1f : 1f;
            along = r.x - sign * startBehind;
            side = Lane(r.y + gapSide * sideGap);
            swerving = hit = false;
            swerveTime = 0f;
            last = RoadPoint(along, side, 0.1f);
            Show(0, true);
            actors[0].SetPositionAndRotation(last, Quaternion.LookRotation(RoadAxis * sign));
            Sound("tire_roll", last);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            var r = RoadCoords(rider.transform.position);
            float speed = Mathf.Max(minimumSpeed, rider.HorizontalSpeed + speedBonus);
            along += sign * speed * dt;
            float behind = (r.x - along) * sign;
            if (!swerving && swerveTime == 0f && behind < swerveAt) swerving = true;
            if (swerving && (swerveTime += dt) >= swerveSeconds) swerving = false;
            float target = Lane(swerving ? r.y : r.y + gapSide * sideGap);
            float before = side;
            side = Mathf.MoveTowards(side, target, sideSpeed * dt);
            var feet = RoadPoint(along, side, 0.1f);
            var direction = RoadAxis * sign;
            float lean = (side - before) / Mathf.Max(0.0001f, dt) / sideSpeed * 18f;
            actors[0].SetPositionAndRotation(feet, Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, -lean * sign));
            if (!hit && Touches(last, feet, radius, height))
            {
                hit = true;
                var shove = Across * (Mathf.Sign(r.y - side) * shoveSide) + direction * shoveForward + Vector3.up * shoveUp;
                if (Crash(this, shove, recoverySeconds)) AudioManager.Instance?.PlaySFX("vehicle_hit");
            }
            last = feet;
            return -behind < passOn;
        }

        private float Lane(float value) => Mathf.Clamp(value, -(spot.halfWidth + 1f), spot.halfWidth + 1f);
    }
}
