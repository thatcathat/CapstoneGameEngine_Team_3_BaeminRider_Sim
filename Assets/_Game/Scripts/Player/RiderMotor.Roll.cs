using UnityEngine;

namespace DeliveryRider
{
    // events-trial Roll pack: rider hooks for being bounced without an accident, being pulled along without the
    // monkey's Mishap notice, and holding a flyer that keeps the punch busy. Every name starts with Roll so other
    // packs' partial parts can never clash with these.
    public sealed partial class RiderMotor
    {
        // A soft launch (gym ball, bee-sting hop, goose peck): no accident, so no food, phone or notice. The rider
        // keeps normal air control. A rider already tumbling is thrown again inside that same accident, so chains
        // keep going without a second food drop.
        public bool RollBounce(Object source, Vector3 velocity)
        {
            if (source == null || zoneHopping || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled) return false;
            if (IsRecovering)
            {
                body.linearVelocity = velocity;
                collisionVelocity = velocity;
                groundedForHazards = false;
                if (ReactionState == RiderReactionState.Airborne) ReactionImpulse?.Invoke(velocity);
                else BeginFlight(velocity);
                return true;
            }
            if (!session.CanMove || IsMonkeyCarried || IsSlipping) return false;
            normalJumpActive = true;
            playerJump = false;
            jumpQueued = false;
            groundedForHazards = false;
            body.linearVelocity = velocity;
            Jumped?.Invoke(velocity.y);
            return true;
        }

        // Pulled along (a dog on the trouser leg, a roller couple, a rolling bin): the monkey carry's forced run,
        // without its Mishap notice. The event that pulls raises its own single hit. End it with EndMonkeyCarry.
        public bool RollDrag(Object source, Vector3 direction, float seconds)
        {
            if (source == null || !isActiveAndEnabled || session == null || !session.CanMove || IsMonkeyCarried
                || ReactionState != RiderReactionState.Normal) return false;
            monkeyOwner = source;
            monkeyUntil = Time.time + Mathf.Max(0.1f, seconds);
            monkeyDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            jumpQueued = false;
            movement = airMovement = Vector2.zero;
            return true;
        }

        public bool IsRollDragged(Object source) => source != null && source == monkeyOwner && IsMonkeyCarried;

        // A flyer pushed into the hand: punching waits until then.
        public void RollHoldPunch(float seconds) => nextPunchAt = Mathf.Max(nextPunchAt, Time.time + Mathf.Max(0f, seconds));
        public float RollPunchFreeIn => Mathf.Max(0f, nextPunchAt - Time.time);
    }
}
