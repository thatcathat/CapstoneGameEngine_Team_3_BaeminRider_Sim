using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: vehicles that carry the rider off (a reversing truck's roof, a braking bus's back, a tow
    // hook) and day effects that change grip for the day. A holder runs after the motor in FixedUpdate (execution order
    // above 0) and steers the rider to its point every physics step; the motor keeps running underneath, so input,
    // punches and mashing still work. A destroyed holder lets go by itself.
    public sealed partial class RiderMotor
    {
        private Object dayHolder;
        private float dayBaseAcceleration = -1f;

        public bool IsDayHeld => dayHolder != null;
        public bool IsDayHeldBy(Object source) => source != null && dayHolder == source;
        // Ground acceleration including upgrades: a push stronger than this outruns the rider's own steering.
        public float GroundAcceleration => acceleration * inlineAccelerationScale;

        // Takes the rider out of any reaction (flight, slide, chickens, monkey) and pins it to the holder.
        public bool TryBeginDayHold(Object source)
        {
            if (source == null || !isActiveAndEnabled || session == null || session.IsPaused || session.IsMapOpen
                || session.IsSettled || zoneHopping || dayHolder != null && dayHolder != source) return false;
            ResetReaction();
            dayHolder = source;
            movement = airMovement = Vector2.zero;
            return true;
        }

        // Each physics step: move to the holder's point (by velocity, so interpolation stays smooth) and float there.
        // Another hazard crashing the rider meanwhile breaks the hold, so the chain carries on. False = not held.
        public bool MoveDayHold(Object source, Vector3 position)
        {
            if (!IsDayHeldBy(source)) return false;
            if (ReactionState != RiderReactionState.Normal || zoneHopping || session.IsSettled) { dayHolder = null; return false; }
            body.linearVelocity = (position - body.position) / Time.fixedDeltaTime;
            body.AddForce(-Physics.gravity, ForceMode.Acceleration);
            groundedForHazards = false;
            return true;
        }

        // Lets go. A launch throws the rider like any crash (flight, roll, get up) without counting a second hit.
        public void EndDayHold(Object source, Vector3 launch = default, float recoverySeconds = 0.8f)
        {
            if (!IsDayHeldBy(source)) return;
            dayHolder = null;
            body.linearVelocity = Vector3.zero;
            if (launch.sqrMagnitude > 0.01f && session != null && !session.IsPaused && !session.IsSettled)
                ApplyContactCrash(launch, recoverySeconds);
        }

        // Day-long grip: 1 = normal; below 1 the rider speeds up, stops and turns slowly, like on a wet road.
        public void SetDayGrip(float accelerationScale)
        {
            if (dayBaseAcceleration < 0f) dayBaseAcceleration = acceleration;
            acceleration = dayBaseAcceleration * Mathf.Max(0.05f, accelerationScale);
        }
    }
}
