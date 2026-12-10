using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    // The skill the Q key runs: the deepest of the three the build has taken (제트팩, else 불도저, else 무적 질주).
    // 무적 질주 and 불도저 hold one charge, filled by the first pickup of each call (it never stacks), and run for their
    // seconds on the growth effects (무적 연장 · 불도저 연장 included). The jetpack burns fuel while Q is held, gains a
    // cell each time the rider is thrown and starts each day with one. What the running skill refuses and throws is in
    // RiderMotor.Shield.cs; the other timings and amounts are on the growth settings.
    public sealed partial class RiderMotor
    {
        private InputAction starKey;
        private GrowthNode? boundStar;
        private bool starCharged, starKeyHeld;
        private float starActiveUntil, jetFuel;

        private GrowthSettings Tuning => session.GrowthSettings;
        // The skill Q runs (null without one); the rider follows it from the next frame.
        public GrowthNode? Star => session == null ? null
            : session.Growth.SkillRank(GrowthNode.Jetpack) > 0 ? GrowthNode.Jetpack
            : session.Growth.SkillRank(GrowthNode.Bulldozer) > 0 ? GrowthNode.Bulldozer
            : session.Growth.SkillRank(GrowthNode.Unstoppable) > 0 ? GrowthNode.Unstoppable : (GrowthNode?)null;
        public bool StarCharged => starCharged;
        public bool IsStarActive => Time.time < starActiveUntil;
        public float StarSecondsLeft => Mathf.Max(0f, starActiveUntil - Time.time);
        public bool IsUnstoppable => IsStarActive && boundStar == GrowthNode.Unstoppable;
        public bool IsBulldozing => IsStarActive && boundStar == GrowthNode.Bulldozer;
        public float JetFuelCells => session != null ? jetFuel / Tuning.JetCellSeconds : 0f;
        public bool IsJetting { get; private set; }
        public bool StarKeyHeld => starKeyHeld;
        public event System.Action<GrowthNode> StarUsed;
        private float StarSpeedScale => IsBulldozing ? Tuning.BulldozerSpeedScale : 1f;
        private bool HasTimedStar => boundStar == GrowthNode.Unstoppable || boundStar == GrowthNode.Bulldozer;

        private void CreateStarInput() => starKey = gameplay.AddAction("Star", InputActionType.Button, "<Keyboard>/q");

        // Every frame: follow the chosen star, read Q.
        private void UpdateStar()
        {
            var star = Star;
            if (star != boundStar) BindStar(star);
            starKeyHeld = CanLook && starKey.IsPressed();
            if (CanLook && starKey.WasPressedThisFrame()) TryUseStar();
        }

        // A new day (a new rider) or a changed build starts the skill afresh: no charge, the jetpack's start fuel.
        private void BindStar(GrowthNode? star)
        {
            boundStar = star;
            starCharged = false;
            starActiveUntil = 0f;
            bulldozed.Clear();
            jetFuel = star == GrowthNode.Jetpack ? Tuning.JetStartCells * Tuning.JetCellSeconds : 0f;
        }

        // Q for 무적 질주·불도저: spends the charge. Only on the feet and free (not flying, carried or stopped).
        public bool TryUseStar()
        {
            if (!HasTimedStar || !starCharged || IsStarActive || session == null || !session.CanMove || IsCarried
                || ReactionState != RiderReactionState.Normal) return false;
            starCharged = false;
            starActiveUntil = Time.time + session.Growth.SkillSeconds(boundStar.Value);
            bulldozed.Clear();
            StarUsed?.Invoke(boundStar.Value);
            return true;
        }

        private void ChargeStar()
        {
            if (HasTimedStar) starCharged = true;
        }

        // Thrown by an accident: the jetpack gains a cell, up to its tank.
        private void RefuelJet()
        {
            if (boundStar != GrowthNode.Jetpack || session == null) return;
            jetFuel = Mathf.Min(Tuning.JetFuelCells * Tuning.JetCellSeconds, jetFuel + Tuning.JetCellSeconds);
        }

        // Developer tools: a charge, or a full tank.
        public void DevFillStar()
        {
            if (boundStar == GrowthNode.Jetpack) jetFuel = Tuning.JetFuelCells * Tuning.JetCellSeconds;
            else ChargeStar();
        }

        // The jetpack while Q is held: on the feet it replaces the normal movement (true), in an accident flight it adds
        // to it. It holds a climb speed and pushes toward the held keys (or ahead) without slowing a faster flight.
        private bool TickJet(bool accident)
        {
            IsJetting = starKeyHeld && boundStar == GrowthNode.Jetpack && jetFuel > 0f && session != null
                && !session.IsPaused && !session.IsMapOpen && !session.IsSettled && !IsCarried && !zoneHopping
                && (accident ? ReactionState == RiderReactionState.Airborne : ReactionState == RiderReactionState.Normal && !IsSlipping);
            if (!IsJetting) return false;
            var s = Tuning;
            float dt = Time.fixedDeltaTime;
            jetFuel = Mathf.Max(0f, jetFuel - dt);
            var velocity = body.linearVelocity;
            var horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
            var aim = SteerDirection;
            if (aim.sqrMagnitude < 0.01f) aim = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            aim = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector3.forward;
            horizontal = Vector3.ClampMagnitude(horizontal + aim * (s.JetAcceleration * dt), Mathf.Max(s.JetForwardSpeed, horizontal.magnitude));
            float climb = velocity.y < s.JetClimbSpeed ? Mathf.Min(s.JetClimbSpeed, velocity.y + s.JetAcceleration * dt) : velocity.y;
            body.linearVelocity = horizontal + Vector3.up * climb;
            // Cancel this step's gravity, including the accident flight's extra pull.
            body.AddForce(-Physics.gravity * (accident ? airGravityScale : 1f), ForceMode.Acceleration);
            collisionVelocity = body.linearVelocity;
            if (accident) return true;
            normalJumpActive = true;
            playerJump = false;
            jumpQueued = false;
            groundedForHazards = false;
            if (horizontal.sqrMagnitude > 0.01f)
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(horizontal), turnSpeed * dt));
            return true;
        }
    }
}
