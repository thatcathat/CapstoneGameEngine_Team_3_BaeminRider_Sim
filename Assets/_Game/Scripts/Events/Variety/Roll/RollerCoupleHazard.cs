using UnityEngine;

namespace DeliveryRider
{
    // 27 Roller couple: two skaters holding hands glide down the road head-on, linked arms at waist height. Jump the
    // arms. Caught (arms or either skater), the rider is dragged backward between them for a moment and then slung
    // forward. A rider already flying from another hazard is slung at once (chain).
    public sealed class RollerCoupleHazard : RollActorHazard
    {
        [Header("Roller couple (test values)")]
        [SerializeField, Min(1f)] private float minimumLead = 16f;
        [SerializeField, Min(1f)] private float maximumLead = 22f;
        [SerializeField, Min(0f)] private float laneMargin = 1.4f;
        [SerializeField, Min(0.1f)] private float speed = 6f;
        [SerializeField, Min(1f)] private float travel = 40f;
        [SerializeField, Min(0.5f)] private float gap = 2.6f;
        [SerializeField, Min(0f)] private float sway = 0.5f;
        [SerializeField, Min(0f)] private float swayHz = 0.7f;
        [SerializeField, Min(0f)] private float armLow = 0.75f;
        [SerializeField, Min(0f)] private float armHigh = 1.05f;
        [SerializeField, Min(0.05f)] private float skaterRadius = 0.3f;
        [SerializeField, Min(0.1f)] private float skaterHeight = 1.7f;
        [SerializeField, Min(0.1f)] private float dragSeconds = 1.3f;
        [SerializeField, Range(0.1f, 2f)] private float dragSpeedScale = 0.7f;
        [SerializeField, Min(0f)] private float flingPush = 11f;
        [SerializeField, Min(0f)] private float flingUp = 6f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1f;
        private Vector3 lastLeft, lastRight;
        private float along, lane, sign, travelled, dragUntil;
        private bool caught, dragging;

        protected override bool ShouldStart()
            => RiderNear(transform.position, triggerRadius) && Mathf.Abs(RoadCoords(rider.transform.position).y) < spot.halfWidth + 2f
               && Approaching(transform.position);

        protected override void Warn()
        {
            HeadOn(minimumLead, maximumLead, laneMargin, out along, out lane, out sign);
            travelled = 0f;
            caught = dragging = false;
            ShowActors(true);
            PoseAt(RoadPoint(along, lane, 0.1f));
            Sound("melon_roll", actors[0].position);
        }

        protected override void Begin() { }

        protected override bool Step(float dt)
        {
            var direction = RoadAxis * sign;
            if (dragging)
            {
                var feet = Feet;
                PoseAt(new Vector3(feet.x, OnGround(feet, 0.1f).y, feet.z));
                if (elapsed >= dragUntil || !rider.IsRollDragged(this)) Fling(direction);
                return true;
            }
            float move = speed * dt;
            along += sign * move;
            travelled += move;
            float swing = Mathf.Sin(elapsed * swayHz * Mathf.PI * 2f) * sway;
            PoseAt(RoadPoint(along, lane + swing, 0.1f));
            if (!caught && Caught()) Catch(direction);
            return travelled < travel;
        }

        // Places both skaters around a centre point and stretches the linked arms between them.
        private void PoseAt(Vector3 center)
        {
            var facing = Quaternion.LookRotation(RoadAxis * sign);
            var half = Across * (gap * 0.5f);
            float kick = Mathf.Sin(Time.time * 4f) * 12f;
            lastLeft = actors[0].position;
            lastRight = actors[1].position;
            actors[0].SetPositionAndRotation(center - half, facing * Quaternion.Euler(0f, kick, 0f));
            actors[1].SetPositionAndRotation(center + half, facing * Quaternion.Euler(0f, -kick, 0f));
            actors[2].SetPositionAndRotation(center + Vector3.up * ((armLow + armHigh) * 0.5f), facing);
        }

        private bool Caught()
        {
            var left = actors[0].position;
            var right = actors[1].position;
            var arms = Vector3.up * armLow;
            return Touches(lastLeft, left, skaterRadius, skaterHeight) || Touches(lastRight, right, skaterRadius, skaterHeight)
                || Touches(left + arms, right + arms, 0.12f, armHigh - armLow);
        }

        private void Catch(Vector3 direction)
        {
            caught = true;
            if (rider.RollDrag(this, direction, dragSeconds))
            {
                rider.SetVarietySpeed(this, dragSpeedScale, dragSeconds);
                dragging = true;
                dragUntil = elapsed + dragSeconds;
                Trace("drag");
                AudioManager.Instance?.PlaySFX("monkey_grab");
            }
            else Fling(direction);
        }

        private void Fling(Vector3 direction)
        {
            dragging = false;
            rider.EndMonkeyCarry(this);
            rider.ClearVarietySpeed(this);
            if (Crash(this, direction * flingPush + Vector3.up * flingUp, recoverySeconds)) AudioManager.Instance?.PlaySFX("muscleman_hit");
            along = RoadCoords(actors[0].position + Across * (gap * 0.5f)).x;
        }
    }
}
