using UnityEngine;

namespace DeliveryRider
{
    // Growth tree moves on the rider: breaking free from a grab with A/D (빠른 탈출), turning a monkey, dog or dinosaur
    // throw toward the held keys (방향 꺾기), and reporting where an accident flight first comes down (공중 배달).
    public sealed partial class RiderMotor
    {
        private Object breakFreeOwner;
        private int breakFreeCount;
        private Vector2 heldMovement;
        private bool landedThisFlight;

        public bool CanBreakFree => IsCarried && session != null && session.Growth.BreakFreePresses > 0;
        public int BreakFreeCount => IsCarried ? breakFreeCount : 0;
        public int BreakFreeNeeded => session != null ? Mathf.Max(1, session.Growth.BreakFreePresses) : 1;
        public int BreakFrees { get; private set; }
        public event System.Action<Object> BrokeFree;
        // The last monkey, dog or dinosaur throw as the hazard gave it and as it left after 방향 꺾기.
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

        // Every frame: the held keys; a grab that ended forgets its presses.
        private void UpdateMoves()
        {
            heldMovement = CanLook ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f) : Vector2.zero;
            if (!IsCarried) { breakFreeOwner = null; breakFreeCount = 0; }
        }

        private void CountBreakFree()
        {
            var owner = monkeyOwner != null ? monkeyOwner : dinosaurOwner != null ? dinosaurOwner : ufoOwner;
            if (owner != breakFreeOwner) { breakFreeOwner = owner; breakFreeCount = 0; }
            if (++breakFreeCount < BreakFreeNeeded) return;
            var mouth = dinosaurMouth;
            breakFreeOwner = null;
            breakFreeCount = 0;
            ClearMonkeyCarry();
            ClearDinosaurCarry();
            ClearUfoCarry();
            // A small hop out of the hold; the carrier sees the carry has ended and lets go (no throw).
            var away = Vector3.ProjectOnPlane(mouth != null ? -mouth.forward : -transform.forward, Vector3.up);
            body.linearVelocity = (away.sqrMagnitude > 0.0001f ? away.normalized * 3f : Vector3.zero) + Vector3.up * jumpSpeed;
            normalJumpActive = true;
            playerJump = false;
            groundedForHazards = false;
            nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, Time.time + 1f);
            BreakFrees++;
            GrowthCallouts.Show("뿌리침!");
            BrokeFree?.Invoke(owner);
            AudioManager.Instance?.PlaySFX("jump");
        }

        // 방향 꺾기: a monkey, dog or dinosaur throw turns toward the held keys, up to the node's angle (0 keeps it).
        public Vector3 AimThrow(Vector3 impulse)
        {
            float limit = session != null ? session.Growth.RedirectDegrees : 0f;
            var horizontal = Vector3.ProjectOnPlane(impulse, Vector3.up);
            ThrowsAimed++;
            LastThrowGiven = impulse;
            LastThrowSteer = HeldSteerDirection;
            LastThrowAimed = GroundContactHazard.Aim(horizontal, LastThrowSteer, limit) + Vector3.up * impulse.y;
            return LastThrowAimed;
        }

        // The first floor contact of an accident flight (bounce, roll or safe landing): 공중 배달 may deliver there.
        private void NoteAccidentLanding()
        {
            if (landedThisFlight) return;
            landedThisFlight = true;
            if (session != null) session.TryAirDelivery(body.position);
        }
    }
}
