using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    // The three keyed skills of growth tree v2: 무적 질주 on 1, 불도저 on 2, 제트팩 on 3. Every skill the build has is
    // used on its own key, so one call can use all three. The first pickup of each call adds one charge to each skill
    // the build has, up to its maximum (2 with 무적 2회 · 제트팩 2회). 무적 질주 and 불도저 spend a charge and run for
    // their seconds. A 제트팩 charge opens a tank of JetSecondsPerCharge seconds that burns while 3 is held; once it is
    // empty, the next press opens the next charge. A press the rider cannot use now (carried, knocked down, the map or
    // call screen open) keeps the charge. What the running skills refuse and throw is in RiderMotor.Shield.cs, the giant
    // body in RiderMotor.Giant.cs; every timing and amount is on the growth settings.
    public sealed partial class RiderMotor
    {
        public static readonly GrowthNode[] Skills = { GrowthNode.Unstoppable, GrowthNode.Bulldozer, GrowthNode.Jetpack };
        private const int UnstoppableSlot = 0, BulldozerSlot = 1, JetSlot = 2;
        private readonly InputAction[] skillKeys = new InputAction[3];
        private readonly int[] skillCharges = new int[3];
        private readonly float[] skillUntil = new float[3];
        private float jetFuel;
        private bool jetKeyHeld, jetHeldByCode;

        private GrowthSettings Tuning => session.GrowthSettings;
        public event Action<GrowthNode> SkillUsed;
        public bool IsJetting { get; private set; }
        public bool IsUnstoppable => Time.time < skillUntil[UnstoppableSlot];
        public bool IsBulldozing => Time.time < skillUntil[BulldozerSlot];
        // 무적 질주 or 불도저 running: every accident entry is refused (the team's running crew reads it too).
        public bool IsStarActive => IsUnstoppable || IsBulldozing;
        // The open jetpack charge: 1 just opened, 0 empty.
        public float JetChargeFuel01 => session != null && jetFuel > 0f ? Mathf.Clamp01(jetFuel / Mathf.Max(0.01f, session.Growth.JetSecondsPerCharge)) : 0f;
        private float StarSpeedScale => IsBulldozing ? Tuning.BulldozerSpeedScale : 1f;

        private static int SlotOf(GrowthNode skill) => skill == GrowthNode.Unstoppable ? UnstoppableSlot
            : skill == GrowthNode.Bulldozer ? BulldozerSlot : skill == GrowthNode.Jetpack ? JetSlot : -1;

        // Charges held now (never above the maximum) and the maximum the build allows (0 without the skill).
        public int SkillCharges(GrowthNode skill)
        {
            int slot = SlotOf(skill);
            return slot < 0 ? 0 : Mathf.Min(skillCharges[slot], SkillMaxCharges(skill));
        }

        public int SkillMaxCharges(GrowthNode skill) => session != null && SlotOf(skill) >= 0 ? session.Growth.SkillMaxCharges(skill) : 0;

        // Seconds left of the running skill; for the jetpack, of the open charge's tank.
        public float SkillSecondsLeft(GrowthNode skill)
        {
            int slot = SlotOf(skill);
            if (slot < 0) return 0f;
            return slot == JetSlot ? jetFuel : Mathf.Max(0f, skillUntil[slot] - Time.time);
        }

        public bool IsSkillActive(GrowthNode skill) => skill == GrowthNode.Jetpack ? IsJetting
            : skill == GrowthNode.Unstoppable ? IsUnstoppable : skill == GrowthNode.Bulldozer && IsBulldozing;

        private void CreateSkillInput()
        {
            for (int i = 0; i < skillKeys.Length; i++)
                skillKeys[i] = gameplay.AddAction("Skill" + (i + 1), InputActionType.Button, "<Keyboard>/" + (i + 1));
        }

        // Every frame: charges follow the build (a node taken away takes its charges), then the keys.
        private void UpdateSkills()
        {
            for (int i = 0; i < Skills.Length; i++)
            {
                int max = SkillMaxCharges(Skills[i]);
                if (skillCharges[i] > max) skillCharges[i] = max;
                if (max == 0 && i != JetSlot && skillUntil[i] > 0f) { skillUntil[i] = 0f; if (i == BulldozerSlot) EndBulldozer(true); }
            }
            if (SkillMaxCharges(GrowthNode.Jetpack) == 0) jetFuel = 0f;
            jetKeyHeld = CanLook && skillKeys[JetSlot].IsPressed();
            if (!CanLook) return;
            for (int i = 0; i < Skills.Length; i++)
                if (skillKeys[i].WasPressedThisFrame()) TryUseSkill(Skills[i]);
        }

        // What the keys run (the measurement bot calls it too). 무적 질주·불도저: only on the feet and free. 제트팩: on the
        // feet or in an accident flight, not carried; a tank that still holds fuel is burned first.
        public bool TryUseSkill(GrowthNode skill)
        {
            int slot = SlotOf(skill);
            if (slot < 0 || session == null || SkillCharges(skill) <= 0 || !CanLook || IsCarried || zoneHopping) return false;
            if (slot == JetSlot)
            {
                bool flying = ReactionState == RiderReactionState.Airborne;
                if (jetFuel > 0f || !(flying || ReactionState == RiderReactionState.Normal && !IsSlipping)) return false;
                jetFuel = session.Growth.JetSecondsPerCharge;
            }
            else
            {
                if (Time.time < skillUntil[slot] || !session.CanMove || ReactionState != RiderReactionState.Normal) return false;
                skillUntil[slot] = Time.time + session.Growth.SkillSeconds(skill);
                if (slot == BulldozerSlot) BeginBulldozer();
            }
            skillCharges[slot]--;
            SkillUsed?.Invoke(skill);
            return true;
        }

        // The first pickup of each call: one charge for every skill the build has.
        private void ChargeSkills()
        {
            for (int i = 0; i < Skills.Length; i++)
                skillCharges[i] = Mathf.Min(SkillMaxCharges(Skills[i]), skillCharges[i] + 1);
        }

        // The measurement bot holds the jetpack without a keyboard.
        public void HoldJet(bool held) => jetHeldByCode = held;

        // Developer tools: every skill the build has at its maximum charges.
        public void DevFillSkills()
        {
            for (int i = 0; i < Skills.Length; i++) skillCharges[i] = SkillMaxCharges(Skills[i]);
        }

        // The jetpack while 3 is held: on the feet it replaces the normal movement (true), in an accident flight it adds
        // to it. It holds a climb speed and pushes toward the held keys (or ahead) without slowing a faster flight.
        private bool TickJet(bool accident)
        {
            IsJetting = (jetKeyHeld || jetHeldByCode) && jetFuel > 0f && session != null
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
