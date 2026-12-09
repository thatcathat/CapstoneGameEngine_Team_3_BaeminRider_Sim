using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class RiderMotor
    {
        private Object dinosaurOwner;
        private Transform dinosaurMouth;
        private float dinosaurUntil;
        private bool dinosaurAttached;
        public bool IsDinosaurCarried => dinosaurAttached && dinosaurOwner != null;
        public bool IsCarried => IsMonkeyCarried || IsDinosaurCarried;
        public bool TryBeginDinosaurCarry(Object source, Transform mouth, float seconds)
        {
            if (source == null || mouth == null || session == null || !session.CanMove || IsCarried || IsRecovering
                || ReactionState != RiderReactionState.Normal || zoneHopping || StarShield(source)) return false;
            dinosaurOwner = source; dinosaurMouth = mouth;
            dinosaurUntil = Time.time + Mathf.Max(0.1f, seconds) + 0.5f;
            dinosaurAttached = true;
            movement = airMovement = Vector2.zero; jumpQueued = false;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            // The grab itself does not emit an accident: item drops happen once, on the throw.
            return true;
        }
        public void EndDinosaurCarry(Object source, bool safeReturn)
        {
            if (!dinosaurAttached || source != dinosaurOwner) return;
            ClearDinosaurCarry();
            if (safeReturn && isActiveAndEnabled) RestoreSafePosition();
        }
        private void ClearDinosaurCarry()
        {
            if (!dinosaurAttached) return;
            dinosaurAttached = false; dinosaurOwner = null; dinosaurMouth = null;
            body.isKinematic = false;
        }
        private bool TickDinosaurCarry()
        {
            if (!dinosaurAttached) return false;
            if (dinosaurOwner == null || dinosaurMouth == null || Time.time >= dinosaurUntil || session.IsMapOpen || session.IsSettled)
            { ClearDinosaurCarry(); RestoreSafePosition(); return true; }
            if (session.IsPaused) return true;
            groundedForHazards = false;
            var target = dinosaurMouth.position - Vector3.up * 0.9f;
            body.MovePosition(Vector3.Lerp(body.position, target, 1f - Mathf.Exp(-25f * Time.fixedDeltaTime)));
            var forward = Vector3.ProjectOnPlane(dinosaurMouth.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.001f) body.MoveRotation(Quaternion.LookRotation(forward));
            return true;
        }
    }
}
