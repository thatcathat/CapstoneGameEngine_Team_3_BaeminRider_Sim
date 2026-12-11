using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    public enum RiderReactionState { Normal, Airborne, Sliding, Rolling, GettingUp }

    public sealed partial class RiderMotor
    {
        [Header("Accident movement (test values)")]
        [SerializeField, Min(0f)] private float airSteering = 5f;
        [SerializeField, Min(0f)] private float airInputSpeedLimit = 10f;
        [SerializeField, Range(0f, 1f)] private float wallReflection = 0.5f;
        [SerializeField, Range(0f, 1f)] private float floorReflection = 0.35f;
        [SerializeField, Min(0f)] private float minimumBounceSpeed = 5f;
        [SerializeField, Min(0)] private int maximumFloorBounces = 4;
        // Flight C from html-tuning (user choice 2026-12-01): an accident flight falls 2.24 times as fast (the HTML
        // prototype's gravity 22 over Unity's 9.81) and hazards launch at the prototype's own speeds, so height, air
        // time and distance match it. Ordinary jumps keep normal gravity.
        [Tooltip("Gravity multiplier while flying after an accident (HTML prototype 22 / 9.81).")]
        [SerializeField, Min(1f)] private float airGravityScale = 2.24f;
        public float AccidentGravityScale => airGravityScale;
        // Cars, the moving truck, thrown cars and thrown people have no HTML launch values of their own (cars bounce off
        // their bonnet). Their upward speed is raised the same way the HTML values relate to Unity's (user choice
        // 2026-12-01), so they keep the air time and distance they had under normal gravity and arc 2.24 times higher.
        [Tooltip("Upward speed multiplier for vehicle and pedestrian hits under the accident gravity.")]
        [SerializeField, Min(0f)] private float contactLiftScale = 2.24f;
        [SerializeField, Min(0.01f)] private float contactInterval = 0.12f;
        [SerializeField, Min(0f)] private float rollDeceleration = 8f;
        [SerializeField, Min(0f)] private float getUpSpeed = 1.5f;
        [SerializeField, Min(0f)] private float stableGroundSeconds = 0.15f;
        [SerializeField, Min(0.01f)] private float getUpSeconds = 0.45f;
        [SerializeField, Min(1f)] private float accidentTimeout = 8f;
        [SerializeField, Min(0.1f)] private float stuckSeconds = 2f;
        [Header("Rolling friction (test values)")]
        [SerializeField, Range(0f, 1f)] private float rollingStaticFriction = 0.6f;
        [SerializeField, Range(0f, 1f)] private float rollingDynamicFriction = 0.6f;
        private PhysicsMaterial normalCollisionMaterial, rollingCollisionMaterial, originalCollisionMaterial;
        public RiderReactionState ReactionState { get; private set; }
        public bool IsAccidentAirborne => ReactionState == RiderReactionState.Airborne;
        // The breakfall node (growth tree) shortens lying still and getting up.
        public float GetUpDuration => getUpSeconds * GetUpScale;
        public bool IsReactionGrounded { get; private set; }
        public Vector3 ReactionGroundNormal { get; private set; } = Vector3.up;
        public Vector3 ReactionGroundPoint { get; private set; }
        public event Action<RiderReactionState> ReactionChanged;
        // World-space outgoing velocity, usable by a future ragdoll presenter.
        public event Action<Vector3> ReactionImpulse;
        private InputAction recover;
        private RiderSafeRecovery safeRecovery;
        private Vector2 airMovement;
        private Vector3 collisionVelocity, pendingNormal, pendingVelocity, lastProgressPosition;
        private float pendingStrength, nextContactAt, reactionStartedAt, stableGroundTime, getUpStartedAt, noProgressTime;
        private int floorBounces;
        private bool physicalTumble;
        private float supportContactAt = float.NegativeInfinity;
        private Vector3 supportContactNormal, supportContactPoint;
        private Collider supportCollider;

        private struct AccidentSurfaceContact
        {
            public Vector3 point, normal, incoming;
            public float strength;
        }

        private struct AccidentSurfaceCue
        {
            private int count;
            private float lastAt;
            private Vector3 lastPoint;

            public bool TryAccept(float now, Vector3 point, float strength, bool floor, out bool heavy, out float size)
            {
                heavy = count == 0;
                size = 0f;
                float strongThreshold = floor ? 4.2f : 3.4f;
                if (strength < (heavy ? strongThreshold : 2.2f) || count >= 3) return false;
                if (!heavy && (now - lastAt < .24f || (point - lastPoint).sqrMagnitude < .55f * .55f)) return false;
                size = heavy ? Mathf.InverseLerp(strongThreshold, 11f, strength) : .25f;
                count++;
                lastAt = now;
                lastPoint = point;
                return true;
            }
        }

        private AccidentSurfaceContact wallCueContact, floorCueContact;
        private AccidentSurfaceCue wallCue, floorCue;
        private UnityEngine.Object activeAccidentSource;
        private float accidentFxStartedAt;

        private void InitializeCollisionMaterials()
        {
            originalCollisionMaterial = capsule.sharedMaterial;
            normalCollisionMaterial = new PhysicsMaterial("Rider Normal (No Friction)")
            {
                hideFlags = HideFlags.DontSave,
                staticFriction = 0f,
                dynamicFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            rollingCollisionMaterial = new PhysicsMaterial("Rider Rolling (Friction)")
            {
                hideFlags = HideFlags.DontSave,
                staticFriction = rollingStaticFriction,
                dynamicFriction = rollingDynamicFriction,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            UpdateCollisionMaterial();
        }

        private void UpdateCollisionMaterial()
        {
            if (capsule == null || normalCollisionMaterial == null) return;
            // Sliding hazards and airborne reactions must not regain wall friction.
            var material = ReactionState == RiderReactionState.Rolling || ReactionState == RiderReactionState.GettingUp
                ? rollingCollisionMaterial : normalCollisionMaterial;
            if (capsule.sharedMaterial != material) capsule.sharedMaterial = material;
        }

        private void SetReactionState(RiderReactionState state, UnityEngine.Object accidentSource = null, bool continueAccident = false)
        {
            if (state != RiderReactionState.Normal) { ClearMonkeyCarry(); ClearDinosaurCarry(); ClearUfoCarry(); }
            if (state != RiderReactionState.Normal) ClearChickenAttachments();
            trafficRecoveryActive = state == RiderReactionState.Airborne || state == RiderReactionState.Rolling || state == RiderReactionState.GettingUp;
            if (!trafficRecoveryActive) activeAccidentSource = null;
            if (ReactionState == state) return;
            bool enteringAccident = trafficRecoveryActive &&
                (ReactionState == RiderReactionState.Normal || ReactionState == RiderReactionState.Sliding);
            ReactionState = state;
            // 분노 가속 · 위험 수당 count the accident (before the food can drop); 맷집 starts when it is over.
            if (enteringAccident && !continueAccident) OnAccidentStarted();
            else if (state == RiderReactionState.Normal && !continueAccident) OnAccidentEnded();
            if (enteringAccident && !continueAccident && !GroundContactHazard.KeepsCarriedItems(accidentSource))
                session.TryDropFoodOnAccident(body.position, groundMask);
            UpdateCollisionMaterial();
            if (state == RiderReactionState.Normal) physicalTumble = false;
            stableGroundTime = 0f;
            if (state == RiderReactionState.GettingUp) getUpStartedAt = Time.time;
            ReactionChanged?.Invoke(state);
        }

        private void BeginFlight(Vector3 velocity, UnityEngine.Object accidentSource = null, bool continueAccident = false)
        {
            normalJumpActive = false;
            jumpQueued = false;
            reactionStartedAt = Time.time;
            accidentFxStartedAt = Time.time;
            activeAccidentSource = accidentSource;
            wallCueContact = floorCueContact = default;
            wallCue = floorCue = default;
            noProgressTime = 0f;
            lastProgressPosition = body.position;
            floorBounces = 0;
            landedThisFlight = false;
            // Each flight gets 2단 점프 and 활공 anew.
            ResetAirMoves();
            supportContactAt = float.NegativeInfinity;
            IsReactionGrounded = false;
            pendingStrength = 0f;
            collisionVelocity = velocity;
            nextContactAt = Time.time + Time.fixedDeltaTime;
            SetReactionState(RiderReactionState.Airborne, accidentSource, continueAccident);
            ReactionImpulse?.Invoke(velocity);
        }

        private void ResetReaction(bool continueAccident = false)
        {
            ClearUfoPull();
            ClearUfoCarry();
            ClearDinosaurCarry();
            ClearMonkeyCarry();
            ClearChickenAttachments();
            CancelZoneHop();
            slipOwner = null;
            airMovement = Vector2.zero;
            jumpQueued = false;
            normalJumpActive = false;
            pendingStrength = noProgressTime = 0f;
            wallCueContact = floorCueContact = default;
            supportContactAt = float.NegativeInfinity;
            IsReactionGrounded = false;
            if (ReactionState == RiderReactionState.Normal && !continueAccident) OnAccidentEnded();
            SetReactionState(RiderReactionState.Normal, continueAccident: continueAccident);
        }

        private void RestoreSafePosition()
        {
            CancelZoneHop();
            Vector3 destination = spawn;
            if (safeRecovery != null) destination = safeRecovery.FindSafePosition(body.position, spawn, OpenRoads);
            body.position = destination;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            spawn = destination;
            ResetReaction();
            nextTrafficHitAt = Time.time + 1f;
            SafePositionRestored?.Invoke();
        }

        private bool TickReaction()
        {
            float dt = Time.fixedDeltaTime;
            if (zoneHopping) { AdvanceZoneHop(); return true; }
            FlushAccidentSurfaceCues();
            if (ReactionState == RiderReactionState.Sliding && !IsSlipping) SetReactionState(RiderReactionState.Normal);
            if (ReactionState == RiderReactionState.Airborne && airGravityScale > 1f && !IsUfoPulling)
                body.AddForce(Physics.gravity * (airGravityScale - 1f), ForceMode.Acceleration);
            ApplyPendingContact();
            IsReactionGrounded = ReactionState != RiderReactionState.Normal && TryReactionSupport();
            if (ReactionState != RiderReactionState.Normal) groundedForHazards = IsReactionGrounded;
            if (!IsRecovering)
            {
                collisionVelocity = body.linearVelocity;
                return false;
            }
            if ((body.position - lastProgressPosition).sqrMagnitude >= 0.04f)
            {
                lastProgressPosition = body.position;
                noProgressTime = 0f;
            }
            else noProgressTime += dt;
            // Road membership is a save/recovery destination rule, not a get-up prerequisite.
            // Never teleport a character that has already reached walkable support.
            if (!IsReactionGrounded && (Time.time - reactionStartedAt >= accidentTimeout
                || noProgressTime >= stuckSeconds && body.linearVelocity.magnitude <= getUpSpeed))
            {
                RestoreSafePosition();
                return true;
            }
            switch (ReactionState)
            {
                case RiderReactionState.Airborne:
                    if (physicalTumble)
                    {
                        if (groundedForHazards && body.linearVelocity.y > -minimumBounceSpeed) { NoteAccidentLanding(); SetReactionState(RiderReactionState.Rolling); }
                        break;
                    }
                    if (groundedForHazards && body.linearVelocity.y > -minimumBounceSpeed && LandsOnFeet) { NoteAccidentLanding(); LandOnFeet(body.linearVelocity); }
                    else if (groundedForHazards && body.linearVelocity.y > -minimumBounceSpeed && Time.time >= trafficRecoveryUntil && Time.time >= nextContactAt)
                    {
                        NoteAccidentLanding();
                        SetReactionState(RiderReactionState.Rolling);
                    }
                    else
                    {
                        var horizontal = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
                        var direction = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized * airMovement.y
                            + Vector3.ProjectOnPlane(view.right, Vector3.up).normalized * airMovement.x;
                        var controlled = horizontal + direction * (AirSteering * dt);
                        controlled = Vector3.ClampMagnitude(controlled, Mathf.Max(airInputSpeedLimit, horizontal.magnitude));
                        body.linearVelocity = controlled + Vector3.up * body.linearVelocity.y;
                    }
                    break;
                case RiderReactionState.Rolling:
                    if (!groundedForHazards) { SetReactionState(RiderReactionState.Airborne); break; }
                    if (IsReactionGrounded)
                    {
                        var tangent = Vector3.MoveTowards(Vector3.ProjectOnPlane(body.linearVelocity, ReactionGroundNormal), Vector3.zero, rollDeceleration * dt);
                        // Only a rider coming to rest is checked: flying over a closed zone is allowed.
                        if (stableGroundTime == 0f && tangent.magnitude <= getUpSpeed && TryBeginZoneHop()) break;
                        body.linearVelocity = tangent;
                        stableGroundTime = tangent.magnitude <= getUpSpeed ? stableGroundTime + dt : 0f;
                        if (stableGroundTime >= stableGroundSeconds * GetUpScale && (!physicalTumble || Time.time >= trafficRecoveryUntil)) SetReactionState(RiderReactionState.GettingUp);
                    }
                    break;
                case RiderReactionState.GettingUp:
                    if (!groundedForHazards) { SetReactionState(RiderReactionState.Airborne); break; }
                    body.linearVelocity = Vector3.zero;
                    if (Time.time >= getUpStartedAt + GetUpDuration)
                    {
                        nextTrafficHitAt = Mathf.Max(nextTrafficHitAt, Time.time + 1f);
                        if (SpawnAllowedHere) spawn = body.position;
                        SetReactionState(RiderReactionState.Normal);
                        BeginLandingBoost();
                    }
                    break;
            }
            collisionVelocity = body.linearVelocity;
            return true;
        }

        private void OnCollisionEnter(Collision collision)
        {
            GatherContact(collision);
            GatherAccidentSurfaceCue(collision);
        }
        private void OnCollisionStay(Collision collision) => GatherContact(collision);
        private void GatherContact(Collision collision)
        {
            if (IsMonkeyCarried && monkeyOwner is DogHazard dog) dog.CarriedCollision(collision);
            // Keep actual supporting contacts even when no new impact is accepted.
            // A narrow proximity cast can miss support on a slope or at a collider seam.
            if (collision.rigidbody == null)
                for (int i = 0; i < collision.contactCount; i++)
                {
                    var contact = collision.GetContact(i);
                    if (contact.normal.y < Mathf.Cos(maximumSlope * Mathf.Deg2Rad)) continue;
                    supportContactAt = Time.fixedTime;
                    supportContactNormal = contact.normal;
                    supportContactPoint = contact.point;
                    supportCollider = collision.collider;
                    break;
                }
            if (physicalTumble || ReactionState != RiderReactionState.Airborne && ReactionState != RiderReactionState.Sliding) return;
            if (Time.time < nextContactAt) return;
            var incoming = collisionVelocity;
            // Gravity acts after FixedUpdate, so include this step for falling contacts.
            if (ReactionState == RiderReactionState.Airborne) incoming += Physics.gravity * (airGravityScale * Time.fixedDeltaTime);
            for (int i = 0; i < collision.contactCount; i++)
            {
                var normal = collision.GetContact(i).normal;
                float strength = -Vector3.Dot(incoming, normal);
                if (strength <= pendingStrength || strength < 1f) continue;
                pendingStrength = strength;
                pendingNormal = normal;
                pendingVelocity = incoming;
            }
        }

        private bool CanShowAccidentSurfaceCue()
            => !zoneHopping && session != null && !session.IsPaused && !session.IsSettled
                && (ReactionState == RiderReactionState.Airborne || ReactionState == RiderReactionState.Rolling);

        private void GatherAccidentSurfaceCue(Collision collision)
        {
            // This is independent of the bounce branch; a physical tumble has
            // capsule contacts too. Vehicle hits already have their own cue.
            if (!CanShowAccidentSurfaceCue() || collision.rigidbody != null) return;
            var obstacle = collision.collider;
            if (obstacle == null) return;
            var source = activeAccidentSource as Component;
            var sourceObject = activeAccidentSource as GameObject;
            var sourceRoot = source != null ? source.transform : sourceObject != null ? sourceObject.transform : null;
            if (sourceRoot != null && obstacle.transform.IsChildOf(sourceRoot)) return;

            var incoming = collisionVelocity;
            if (ReactionState == RiderReactionState.Airborne)
                incoming += Physics.gravity * (airGravityScale * Time.fixedDeltaTime);
            float floorNormal = Mathf.Cos(maximumSlope * Mathf.Deg2Rad);
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                float strength = -Vector3.Dot(incoming, contact.normal);
                if (strength < 2.2f) continue;
                bool floor = contact.normal.y >= floorNormal;
                // Do not read ground still touching at takeoff as a landing,
                // but let a nearby wall register immediately after launch.
                if (floor && Time.time - accidentFxStartedAt < .06f) continue;
                ref var candidate = ref (floor ? ref floorCueContact : ref wallCueContact);
                if (strength > candidate.strength)
                    candidate = new AccidentSurfaceContact
                    { point = contact.point, normal = contact.normal, incoming = incoming, strength = strength };
            }
        }

        private void FlushAccidentSurfaceCues()
        {
            if (CanShowAccidentSurfaceCue())
            {
                PlayAccidentSurfaceCue(wallCueContact, ref wallCue, false);
                PlayAccidentSurfaceCue(floorCueContact, ref floorCue, true);
            }
            wallCueContact = floorCueContact = default;
        }

        private void PlayAccidentSurfaceCue(AccidentSurfaceContact contact, ref AccidentSurfaceCue cue, bool floor)
        {
            if (contact.strength <= 0f
                || !cue.TryAccept(Time.time, contact.point, contact.strength, floor, out bool heavy, out float size)) return;
            RiderIncidentVfx.PlayAccidentSurface(this, contact.point, contact.normal, contact.incoming, floor, heavy, size);
        }

        private bool TryReactionSupport()
        {
            if (supportCollider != null && supportCollider.enabled && supportCollider.gameObject.activeInHierarchy
                && Time.fixedTime - supportContactAt <= Time.fixedDeltaTime * 2f
                && Vector3.Dot(body.linearVelocity, supportContactNormal) <= 0.5f)
            {
                ReactionGroundNormal = supportContactNormal;
                ReactionGroundPoint = supportContactPoint;
                return true;
            }
            // Include the physical contact skin for resting reactions; leave jump tolerance unchanged.
            float tolerance = groundContactTolerance + capsule.contactOffset + Physics.defaultContactOffset;
            if (!TryGround(out var normal, false, tolerance) || Vector3.Dot(body.linearVelocity, normal) > 0.5f) return false;
            ReactionGroundNormal = normal;
            ReactionGroundPoint = lastGroundPoint;
            return true;
        }

        private void ApplyPendingContact()
        {
            if (pendingStrength <= 0f) return;
            float strength = pendingStrength;
            pendingStrength = 0f;
            if (Time.time < nextContactAt || ReactionState != RiderReactionState.Airborne && ReactionState != RiderReactionState.Sliding) return;
            nextContactAt = Time.time + contactInterval;
            bool floor = pendingNormal.y >= Mathf.Cos(maximumSlope * Mathf.Deg2Rad);
            if (ReactionState == RiderReactionState.Sliding && floor) return;
            if (floor && ReactionState == RiderReactionState.Airborne) NoteAccidentLanding();
            if (floor && ReactionState == RiderReactionState.Airborne && LandsOnFeet) { LandOnFeet(pendingVelocity); return; }
            if (floor && (strength < minimumBounceSpeed || floorBounces >= maximumFloorBounces))
            {
                body.linearVelocity = Vector3.ProjectOnPlane(pendingVelocity, pendingNormal);
                SetReactionState(RiderReactionState.Rolling);
                return;
            }
            var outgoing = pendingVelocity + pendingNormal * (strength * (1f + (floor ? floorReflection : wallReflection)));
            if (floor) floorBounces++;
            if (ReactionState == RiderReactionState.Sliding)
            {
                slipOwner = null;
                outgoing += Vector3.up * Mathf.Min(3f, strength * 0.3f);
                trafficRecoveryUntil = Time.time + 0.1f;
                BeginFlight(outgoing);
                nextContactAt = Time.time + contactInterval;
            }
            else ReactionImpulse?.Invoke(outgoing);
            body.linearVelocity = outgoing;
            collisionVelocity = outgoing;
            groundedForHazards = false;
            ContactImpact?.Invoke(strength);
        }
    }
}
