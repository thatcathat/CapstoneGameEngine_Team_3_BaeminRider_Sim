using UnityEngine;

namespace DeliveryRider
{
    // Growth tree moves on the rider: turning a monkey, dog or dinosaur throw toward the held keys (방향 꺾기), and
    // reporting where an accident flight first comes down (공중 배달). 빠른 탈출 is the mash in RiderMotor (ApplyEscapePresses).
    public sealed partial class RiderMotor
    {
        private Vector2 heldMovement;
        private bool landedThisFlight;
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

        // Every frame: the held keys.
        private void UpdateMoves()
        {
            heldMovement = CanLook ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f) : Vector2.zero;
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
