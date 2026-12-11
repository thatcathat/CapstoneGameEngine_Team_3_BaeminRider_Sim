using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class RiderMotor
    {
        private Object monkeyOwner;
        private Vector3 monkeyDirection;
        private float monkeyUntil;
        private float monkeySpeed = -1f;
        public float JumpHeight => jumpSpeed * jumpSpeed / (2f * Mathf.Max(0.01f, -Physics.gravity.y));
        public bool IsMonkeyCarried => monkeyOwner != null && Time.time < monkeyUntil && ReactionState == RiderReactionState.Normal;

        public bool TryBeginMonkeyCarry(Object source, Vector3 direction, float seconds, float carrySpeed = -1f)
        {
            if (source == null || !isActiveAndEnabled || session == null || !session.CanMove || IsCarried
                || ReactionState != RiderReactionState.Normal || StarShield(source)) return false;
            monkeyOwner = source;
            monkeySpeed = carrySpeed;
            monkeyUntil = Time.time + Mathf.Max(0.1f, seconds);
            monkeyDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            jumpQueued = false;
            movement = airMovement = Vector2.zero;
            if (carrySpeed >= 0f)
                body.linearVelocity = monkeyDirection * carrySpeed + Vector3.up * body.linearVelocity.y;
            Mishap?.Invoke(source);
            return true;
        }

        public bool SteerMonkeyCarry(Object source, Vector3 direction)
        {
            if (source != monkeyOwner || !IsMonkeyCarried) return false;
            monkeyDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            return true;
        }

        public void EndMonkeyCarry(Object source)
        {
            if (source == monkeyOwner) ClearMonkeyCarry();
        }

        public void SetMonkeyCarrySpeed(Object source, float value)
        {
            if (source == monkeyOwner) monkeySpeed = Mathf.Max(0f, value);
        }

        public bool CrashFromMonkeyCarry(Object source, Vector3 impulse, float recoverySeconds)
        {
            // The catch already succeeded; a lingering post-accident grace period must not swallow its release.
            if (source != monkeyOwner) return false;
            ClearMonkeyCarry();
            lastHazard = source;
            lastHazardHitAt = Time.time;
            ApplyContactCrash(impulse, recoverySeconds, source);
            HazardHit?.Invoke(source);
            return true;
        }

        private void ClearMonkeyCarry()
        {
            monkeyOwner = null;
            monkeyEscapePresses = 0;
            monkeySpeed = -1f;
            monkeyUntil = 0f;
            monkeyDirection = Vector3.zero;
            // Do not touch velocity: an accident may already have supplied its launch impulse.
        }
    }
}
