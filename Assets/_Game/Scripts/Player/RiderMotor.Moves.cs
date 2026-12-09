using UnityEngine;

namespace DeliveryRider
{
    // ◆ action nodes on the rider (growth plan v1, sections 5–6): breaking free from a carry with F (뿌리치기), stepping
    // on a muscleman or running crew to jump higher (근육맨 발판), turning a monkey, dog or dinosaur throw toward the
    // held keys (역이용), and reporting where an accident flight first comes down (공중 배달).
    public sealed partial class RiderMotor
    {
        private Object breakFreeOwner;
        private int breakFreeCount;
        private Vector2 heldMovement;
        private float lastJumpPressAt = float.NegativeInfinity, stepWindowUntil = float.NegativeInfinity;
        private Object stepSource, pendingShoveSource;
        private bool stepQueued, landedThisFlight;
        // What the rider last stepped on: the running crew keeps touching the rider for a few steps, and until the rider
        // lands from that step it is neither a second step nor a shove.
        private Object steppedOn;
        private Vector3 pendingShoveImpulse;
        private float pendingShoveRecovery;

        public bool CanBreakFree => IsCarried && session != null && session.Growth.BreakFree;
        public int BreakFreeCount => IsCarried ? breakFreeCount : 0;
        public int BreakFreeNeeded => session != null ? Tuning.BreakFreePresses : 1;
        public bool HasPendingShove => pendingShoveSource != null;
        public bool StepWindowOpen => Time.time <= stepWindowUntil;
        public int MuscleSteps { get; private set; }
        public int BreakFrees { get; private set; }
        public event System.Action<Object> MuscleStepped, BrokeFree;
        // The last monkey, dog or dinosaur throw as the hazard gave it and as it left after 역이용.
        public Vector3 LastThrowGiven { get; private set; }
        public Vector3 LastThrowAimed { get; private set; }
        public Vector3 LastThrowSteer { get; private set; }
        public int ThrowsAimed { get; private set; }

        // The held movement keys in world space even while carried (SteerDirection reads zero then).
        public Vector3 HeldSteerDirection
        {
            get
            {
                if (view == null) return Vector3.zero;
                var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
                var right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
                return forward * heldMovement.y + right * heldMovement.x;
            }
        }

        // Every frame: the held keys, F while carried, and a jump inside the step window.
        private void UpdateMoves()
        {
            heldMovement = CanLook ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f) : Vector2.zero;
            if (!IsCarried) { breakFreeOwner = null; breakFreeCount = 0; }
            else if (CanLook && punch.WasPressedThisFrame() && CanBreakFree) CountBreakFree();
            if (CanLook && jump.WasPressedThisFrame())
            {
                lastJumpPressAt = Time.time;
                if (Time.time <= stepWindowUntil) stepQueued = true;
            }
        }

        // Every physics step, before the movement: a queued step, or the muscleman's held shove once its window ends.
        private void TickMoves()
        {
            if (stepQueued)
            {
                stepQueued = false;
                if (CanStep) Step(stepSource);
            }
            if (pendingShoveSource != null && Time.time > stepWindowUntil)
            {
                var source = pendingShoveSource;
                pendingShoveSource = null;
                TryHazardCrash(source, pendingShoveImpulse, pendingShoveRecovery);
            }
        }

        private void CountBreakFree()
        {
            var owner = monkeyOwner != null ? monkeyOwner : dinosaurOwner;
            if (owner != breakFreeOwner) { breakFreeOwner = owner; breakFreeCount = 0; }
            if (++breakFreeCount < BreakFreeNeeded) return;
            var mouth = dinosaurMouth;
            breakFreeOwner = null;
            breakFreeCount = 0;
            ClearMonkeyCarry();
            ClearDinosaurCarry();
            // A small hop out of the hold; the carrier sees the carry has ended and lets go (no throw).
            var away = Vector3.ProjectOnPlane(mouth != null ? -mouth.forward : -transform.forward, Vector3.up);
            body.linearVelocity = (away.sqrMagnitude > 0.0001f ? away.normalized * 3f : Vector3.zero) + Vector3.up * jumpSpeed;
            normalJumpActive = true;
            playerJump = false;
            groundedForHazards = false;
            nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, Time.time + 1f);
            BreakFrees++;
            BrokeFree?.Invoke(owner);
            AudioManager.Instance?.PlaySFX("jump");
        }

        private bool CanStep => session != null && session.Growth.MuscleStep && session.CanMove && !IsCarried && !zoneHopping
            && ReactionState == RiderReactionState.Normal;

        // The muscleman and the running crew call this when they reach the rider. A jump pressed just before steps on
        // them now (true: they must not shove); otherwise the after-contact window opens for a jump.
        public bool TryMuscleStep(Object source)
        {
            if (source == null || !CanStep) return false;
            if (source == steppedOn && normalJumpActive) return true;
            if (Time.time - lastJumpPressAt <= Tuning.StepWindowBefore) { Step(source); return true; }
            stepSource = source;
            stepWindowUntil = Time.time + Tuning.StepWindowAfter;
            return false;
        }

        // The muscleman's shove. With the node it waits out the after-contact window so a late jump can still step; true
        // means it was taken (stepped on, held, or a crash).
        public bool TryStepOrShove(Object source, Vector3 impulse, float recoverySeconds)
        {
            if (TryMuscleStep(source)) return true;
            if (!CanStep || IsStarActive || stepSource != source) return TryHazardCrash(source, impulse, recoverySeconds);
            pendingShoveSource = source;
            pendingShoveImpulse = impulse;
            pendingShoveRecovery = recoverySeconds;
            return true;
        }

        private void Step(Object source)
        {
            pendingShoveSource = null;
            stepWindowUntil = float.NegativeInfinity;
            stepQueued = jumpQueued = false;
            lastJumpPressAt = float.NegativeInfinity;
            steppedOn = source;
            float lift = jumpSpeed * Mathf.Sqrt(Tuning.StepHeightScale);
            normalJumpActive = true;
            playerJump = true;
            groundedForHazards = false;
            var velocity = body.linearVelocity;
            body.linearVelocity = new Vector3(velocity.x, lift, velocity.z);
            collisionVelocity = body.linearVelocity;
            MuscleSteps++;
            MuscleStepped?.Invoke(source);
            Jumped?.Invoke(lift);
            AudioManager.Instance?.PlaySFX("jump");
        }

        // 역이용: a monkey, dog or dinosaur throw turns toward the held keys, up to the node's angle (0 keeps it).
        public Vector3 AimThrow(Vector3 impulse)
        {
            float limit = session != null ? session.Growth.ReversalDegrees : 0f;
            var horizontal = Vector3.ProjectOnPlane(impulse, Vector3.up);
            ThrowsAimed++;
            LastThrowGiven = impulse;
            LastThrowSteer = HeldSteerDirection;
            LastThrowAimed = GroundContactHazard.Aim(horizontal, LastThrowSteer, limit) + Vector3.up * impulse.y;
            return LastThrowAimed;
        }

        // The first floor contact of an accident flight (bounce, roll or cat landing): 공중 배달 may deliver there.
        private void NoteAccidentLanding()
        {
            if (landedThisFlight) return;
            landedThisFlight = true;
            if (session != null) session.TryAirDelivery(body.position);
        }
    }
}
