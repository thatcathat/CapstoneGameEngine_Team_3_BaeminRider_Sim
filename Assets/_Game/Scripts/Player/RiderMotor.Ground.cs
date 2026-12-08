using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Ground: rider hooks for floor events (list 3~10, 74~82, 97~99).
    // Pads the rider may use on purpose (list "이용") fly exactly like a hazard crash and join the chain counter, but
    // they are not accidents (user 2026-12-08): no HazardHit (phone drop, accident notice) and no food drop.
    public sealed partial class RiderMotor
    {
        private float groundShieldUntil;

        public bool IsGroundShielded => Time.time < groundShieldUntil;

        // Harmless launch. rebound lets the same pad throw the rider again while they are still down from it
        // (a trampoline landing on itself); anything else goes through the shared hazard acceptance.
        public bool TryGroundBoost(Object source, Vector3 velocity, float recoverySeconds, bool rebound = false)
        {
            if (!AcceptGroundPad(source, rebound)) return false;
            LaunchWithoutAccident(velocity, recoverySeconds);
            return true;
        }

        // Harmless launch from somewhere else (a manhole that swallows the rider and spits them out of another one).
        public bool TryGroundWarp(Object source, Vector3 position, Vector3 velocity, float recoverySeconds)
        {
            if (!AcceptGroundPad(source, false)) return false;
            CancelZoneHop();
            body.position = position;
            transform.position = position;
            body.linearVelocity = Vector3.zero;
            LaunchWithoutAccident(velocity, recoverySeconds);
            return true;
        }

        // A small hop that keeps control (steam vent, the end of a conveyor): an ordinary jump not pressed by the player.
        public bool TryGroundHop(float upwardSpeed)
        {
            if (session == null || !session.CanMove || ReactionState != RiderReactionState.Normal || !groundedForHazards || IsMonkeyCarried)
                return false;
            normalJumpActive = true;
            playerJump = false;
            jumpQueued = false;
            groundedForHazards = false;
            var v = body.linearVelocity;
            body.linearVelocity = new Vector3(v.x, Mathf.Max(v.y, upwardSpeed), v.z);
            return true;
        }

        // Continuous push (fan column, balloons, hot wind on a flying rider); the rise speed is capped.
        public void GroundAccelerate(Vector3 acceleration, float maximumRise)
        {
            if (body == null || zoneHopping) return;
            body.AddForce(acceleration, ForceMode.Acceleration);
            var v = body.linearVelocity;
            if (v.y > maximumRise) body.linearVelocity = new Vector3(v.x, maximumRise, v.z);
        }

        public bool IsGroundSlideOf(Object source) => source != null && slipOwner == source && IsSlipping;

        // Re-aims a slide this source started (wind, foam, oil); the slide's own speed limit still applies.
        public void GroundSteerSlide(Object source, Vector3 horizontalVelocity)
        {
            if (!IsGroundSlideOf(source)) return;
            var v = body.linearVelocity;
            horizontalVelocity = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(horizontalVelocity, Vector3.up), slipMaximumSpeed);
            body.linearVelocity = new Vector3(horizontalVelocity.x, v.y, horizontalVelocity.z);
        }

        public void GroundTurn(float degrees)
        {
            if (body != null) body.MoveRotation(body.rotation * Quaternion.Euler(0f, degrees, 0f));
        }

        // Moves a riding rider along with the floor under them (conveyor belt, a swallowing whirl).
        public void GroundCarry(Vector3 displacement)
        {
            if (body == null || zoneHopping || ReactionState != RiderReactionState.Normal) return;
            body.position += displacement;
        }

        // Feet stuck: horizontal motion stops at once (the speed scale then keeps it stopped).
        public void GroundHalt()
        {
            if (body == null) return;
            body.linearVelocity = new Vector3(0f, body.linearVelocity.y, 0f);
        }

        // A short shield (ice cream, list 99): hazards and vehicles are refused as during the usual post-accident
        // grace. Clearing the last hazard stops a chain from slipping past the shield. Chickens and the monkey still
        // grab, and a melon pile rolling over an already downed rider still counts (their own rules).
        public void GroundShield(float seconds)
        {
            groundShieldUntil = Mathf.Max(groundShieldUntil, Time.time + Mathf.Max(0f, seconds));
            nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, groundShieldUntil);
            lastHazard = null;
        }

        private bool AcceptGroundPad(Object source, bool rebound)
        {
            if (source == null || zoneHopping || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled) return false;
            if (Time.time - lastHazardHitAt < 0.35f) return false;
            // A shielded rider may still use a pad on purpose (it does not count toward a chain), and a pad may throw
            // the rider it has just thrown again.
            if (IsGroundShielded || rebound && source == lastHazard && Time.time - lastHazardHitAt <= 8f)
            {
                lastHazardHitAt = Time.time;
                return true;
            }
            return AcceptHazard(source);
        }

        private void LaunchWithoutAccident(Vector3 velocity, float recoverySeconds)
        {
            bool fresh = ReactionState == RiderReactionState.Normal || ReactionState == RiderReactionState.Sliding;
            // SetReactionState drops the food whenever an accident starts from riding or sliding. A pad is not an
            // accident, so the flight state is entered here first and announced to the visuals the same way.
            if (fresh) ReactionState = RiderReactionState.Airborne;
            ApplyContactCrash(velocity, recoverySeconds);
            nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, groundShieldUntil);
            if (!fresh) return;
            stableGroundTime = 0f;
            UpdateCollisionMaterial();
            ReactionChanged?.Invoke(RiderReactionState.Airborne);
        }
    }
}
