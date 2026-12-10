using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class RiderMotor
    {
        private Object ufoOwner;
        private bool ufoAttached;
        private Vector3 ufoTarget;
        private float ufoUntil;
        private Object ufoPullOwner;
        private float ufoPullUntil, ufoPullY, ufoPullPreviousY, ufoPullResponse;
        private float ufoPullSpeedScale = 1f;
        // CanMove deliberately excludes accident recovery; the beam does not require player input.
        internal bool CanUfoTarget => isActiveAndEnabled && body != null && session != null && !session.IsStreetPaused
            && !session.IsMapOpen && !session.IsSettled && !session.IsDayClosed && !IsCarried && !zoneHopping;
        public bool IsUfoPulling => ufoPullOwner != null && Time.time < ufoPullUntil && CanUfoTarget;
        public bool IsUfoCarried => ufoAttached && ufoOwner != null;
        public bool IsAirCarried => IsDinosaurCarried || IsUfoCarried;

        // A dynamic body keeps normal horizontal movement, punches and collision response.
        public bool PullFromUfo(Object source, float targetY, float responseSeconds, float movementScale)
        {
            if (source == null || !CanUfoTarget || ufoPullOwner != null && ufoPullOwner != source) return false;
            if (!IsUfoPulling) ufoPullY = body.position.y;
            ufoPullPreviousY = ufoPullY;
            ufoPullY = targetY; ufoPullOwner = source;
            ufoPullResponse = Mathf.Max(0.1f, responseSeconds);
            ufoPullSpeedScale = Mathf.Clamp(movementScale, 0.2f, 1f);
            ufoPullUntil = Time.time + Mathf.Max(0.1f, Time.fixedDeltaTime * 3f);
            jumpQueued = false;
            return true;
        }
        public void EndUfoPull(Object source) { if (source == ufoPullOwner) ClearUfoPull(); }
        private void ClearUfoPull() { ufoPullOwner = null; ufoPullUntil = 0f; ufoPullSpeedScale = 1f; jumpQueued = false; }
        private void ApplyUfoPull()
        {
            if (!IsUfoPulling) return;
            normalJumpActive = false; jumpQueued = false;
            float dt = Time.fixedDeltaTime;
            float rate = 2f / ufoPullResponse;
            float feedForward = (ufoPullY - ufoPullPreviousY) / dt;
            float desired = Mathf.Clamp(feedForward + (ufoPullY - body.position.y) * rate, -2f, 2f);
            var velocity = body.linearVelocity;
            velocity.y = Mathf.MoveTowards(velocity.y, desired, rate * 3f * dt);
            body.linearVelocity = velocity;
            body.AddForce(-Physics.gravity, ForceMode.Acceleration);
            collisionVelocity = velocity;
        }

        public bool TryBeginUfoCarry(Object source, float seconds)
        {
            if (source == null || !CanUfoTarget) return false;
            // End active recovery and hand the rig back before the carry becomes
            // kinematic. The same accident can resume on release.
            if (ReactionState != RiderReactionState.Normal) ResetReaction(continueAccident: inAccident);
            else ClearUfoPull();
            ufoOwner = source; ufoAttached = true; ufoTarget = body.position;
            ufoUntil = Time.time + Mathf.Max(0.1f, seconds) + 1f;
            ClearChickenAttachments();
            movement = airMovement = Vector2.zero; jumpQueued = false; groundedForHazards = false;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            // One incident notification; release/bounces do not drop items or count again.
            HazardHit?.Invoke(source);
            return true;
        }
        public bool MoveUfoCarry(Object source, Vector3 position)
        {
            if (source != ufoOwner || !IsUfoCarried) return false;
            ufoTarget = position;
            return true;
        }
        public void EndUfoCarry(Object source, bool safeReturn)
        {
            if (!ufoAttached || source != ufoOwner) return;
            ClearUfoCarry();
            if (!isActiveAndEnabled) return;
            if (safeReturn) { RestoreSafePosition(); return; }
            lastHazard = source; lastHazardHitAt = Time.time;
            trafficRecoveryUntil = Time.time + 0.3f;
            nextTrafficHitAt = Time.time + 1f;
            nextRelaunchAt = Time.time + 1f;
            var release = Vector3.down * 0.5f;
            body.linearVelocity = release;
            BeginFlight(release, source, continueAccident: inAccident);
        }
        private void ClearUfoCarry()
        {
            if (!ufoAttached) return;
            ufoAttached = false; ufoOwner = null; ufoUntil = 0f;
            if (body != null) body.isKinematic = false;
        }
        private bool TickUfoCarry()
        {
            if (!ufoAttached) return false;
            if (ufoOwner == null || Time.time >= ufoUntil || session.IsMapOpen || session.IsSettled)
            { ClearUfoCarry(); RestoreSafePosition(); return true; }
            if (session.IsPaused) return true;
            groundedForHazards = false;
            body.MovePosition(ufoTarget);
            body.MoveRotation(body.rotation * Quaternion.Euler(0f, 30f * Time.fixedDeltaTime, 0f));
            return true;
        }
    }
}
