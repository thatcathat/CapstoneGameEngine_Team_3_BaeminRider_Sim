using UnityEngine;

namespace DeliveryRider
{
    // events-trial Crowd pack: an event that steers or holds the rider for a moment (the busking dance, the
    // arm-wrestling table) reuses the monkey carry's steering, without counting as an accident: no Mishap, so no phone
    // alert and no dropped phone. SteerMonkeyCarry and EndMonkeyCarry work with the same source.
    public sealed partial class RiderMotor
    {
        public bool TryBeginCrowdSteer(Object source, Vector3 direction, float seconds)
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

        public bool IsCrowdSteeredBy(Object source) => source != null && monkeyOwner == source && IsMonkeyCarried;
    }
}
