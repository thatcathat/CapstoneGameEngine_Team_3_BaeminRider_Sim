using UnityEngine;
using UnityEngine.InputSystem;

namespace DeliveryRider
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed partial class RiderMotor : MonoBehaviour
    {
        [SerializeField] private Transform view;
        [SerializeField] private DeliverySession session;
        [SerializeField] private float speed = 10f;
        [SerializeField] private float acceleration = 22f;
        [SerializeField] private float turnSpeed = 12f;
        [SerializeField] private float recoveryHeight = -8f;
        [SerializeField] private bool followSlopes;
        [SerializeField, Range(0, 60)] private float maximumSlope = 35;
        [SerializeField] private LayerMask groundMask = 1;
        [SerializeField, Min(0.05f)] private float groundReach = 0.3f;
        [Tooltip("Close support tolerance; groundReach is reserved for following a road already being walked on.")]
        [SerializeField, Min(0.001f)] private float groundContactTolerance = 0.03f;
        [SerializeField, Min(1)] private float safeFallDepth = 6;
        [Header("Punch and jump (test values)")]
        [SerializeField, Min(0.05f)] private float punchCooldown = 0.35f;
        [SerializeField, Min(0.1f)] private float punchReach = 1.2f;
        [SerializeField, Min(0.1f)] private float punchRadius = 0.9f;
        [SerializeField, Min(0f)] private float punchHeight = 0.9f;
        [SerializeField] private LayerMask punchMask = ~0;
        [SerializeField, Min(0.1f)] private float jumpSpeed = 5.5f;
        private readonly Collider[] punchHits = new Collider[16];
        // 회전 주먹 (RiderMotor.Moves2) keeps its own list; the plain punch uses punchImpact (ImpactAttack).
        private readonly System.Collections.Generic.List<IPunchable> punched = new System.Collections.Generic.List<IPunchable>(8);
        private float nextPunchAt;
        private bool jumpQueued;
        public const float ChickenEscapeSecondsPerPress = 0.25f, MonkeyEscapeSecondsPerPress = 0.1f;
        private int chickenEscapePresses, monkeyEscapePresses;
        private bool normalJumpActive;
        private bool playerJump;
        public event System.Action<float> Jumped;
        public event System.Action Punched;
        public event System.Action<float> ContactImpact;
        public event System.Action SafePositionRestored;
        // Ran into a person while on foot (world contact point); presentation only.
        public event System.Action<Vector3> PersonBumped;
        // Raised when an authored hazard actually hits (crash or slip); used for chain ignition.
        public event System.Action<UnityEngine.Object> HazardHit;
        // The other accidents, with what caused them: cars, the moving truck and thrown people knocking the rider down,
        // chickens clinging on and the monkey carrying the rider off. The phone names them; RunStats counts HazardHit only.
        public event System.Action<UnityEngine.Object> Mishap;
        private readonly RaycastHit[] groundHits = new RaycastHit[16];
        private readonly RaycastHit[] bodyHits = new RaycastHit[16];
        private CapsuleCollider capsule;
        private float trafficRecoveryUntil;
        private float nextTrafficHitAt;
        private float nextRelaunchAt;
        private bool trafficRecoveryActive;
        private UnityEngine.Object lastHazard;
        private float lastHazardHitAt = float.NegativeInfinity;
        [Header("Angry people (test values)")]
        [Tooltip("Shortest time between two angry people's punches landing on the rider.")]
        [SerializeField, Min(0f)] private float angryPunchInterval = 0.35f;
        private float lastAngryPunchAt = float.NegativeInfinity;
        private int hazardChainCount;
        [SerializeField, Min(0)] private float slipSteering = 4;
        [SerializeField, Min(0.1f)] private float slipMaximumSpeed = 8;
        private UnityEngine.Object slipOwner;
        private float slipUntil;
        private bool groundedForHazards;
        private Vector3 lastGroundPoint;
        private WetMudHazard.GroundMotion mudMotion;
        public bool IsGroundedForHazards => groundedForHazards;
        public bool IsSlipping => slipOwner != null && Time.time < slipUntil;
        public int HazardChainCount => Time.time - lastHazardHitAt <= 8 ? hazardChainCount : 0;
        private Rigidbody body;
        private InputActionMap gameplay;
        private InputAction move;
        private InputAction look;
        private InputAction pause;
        private InputAction map;
        private InputAction call;
        private InputAction punch;
        private InputAction jump;
        private Vector2 movement;
        [Header("Attached chickens")]
        [SerializeField, Range(0f, 1f)] private float chickenSpeedScale = 0.7f;
        [SerializeField, Min(0.1f)] private float chickenHopInterval = 1.5f;
        [SerializeField, Range(0f, 1f)] private float chickenHopHeightScale = 0.5f;
        private float chickenAttachedUntil, chickenAttachmentDuration, nextChickenHopAt;
        private readonly System.Collections.Generic.List<UnityEngine.Object> chickenSources = new System.Collections.Generic.List<UnityEngine.Object>(4);
        private bool HasAttachedChickens => chickenSources.Count > 0 && Time.time < chickenAttachedUntil;
        public bool IsChickenClinging => HasAttachedChickens;
        internal float ChickenEscapeRemaining => HasAttachedChickens
            ? Mathf.Clamp01((chickenAttachedUntil - Time.time) / chickenAttachmentDuration) : 0f;
        internal float MonkeyEscapeRemaining => IsMonkeyCarried && monkeyOwner is MonkeyHazard monkey
            ? monkey.EscapeRemaining : 0f;

        public bool TryAttachChicken(UnityEngine.Object source, float initialSeconds, float extraSeconds)
        {
            if (!isActiveAndEnabled || source == null || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled
                || IsAirCarried || ReactionState != RiderReactionState.Normal || StarShield(source)) return false;
            if (!HasAttachedChickens) ClearChickenAttachments();
            bool firstAttachment = chickenSources.Count == 0;
            if (!chickenSources.Contains(source)) chickenSources.Add(source);
            if (firstAttachment) nextChickenHopAt = Time.time + Mathf.Max(0.1f, chickenHopInterval);
            float duration = firstAttachment ? initialSeconds : extraSeconds;
            float added = Mathf.Max(0.1f, duration);
            chickenAttachmentDuration += added;
            chickenAttachedUntil = Mathf.Max(Time.time, chickenAttachedUntil) + added;
            // More birds landing only lengthen the same clinging.
            if (firstAttachment) Mishap?.Invoke(source);
            return true;
        }

        public bool HasChickenAttachment(UnityEngine.Object source)
            => isActiveAndEnabled && HasAttachedChickens && ReactionState == RiderReactionState.Normal && chickenSources.Contains(source);

        public void EndChickenAttachment(UnityEngine.Object source)
        {
            chickenSources.Remove(source);
            if (chickenSources.Count == 0) ClearChickenAttachments();
        }

        private void ClearChickenAttachments()
        {
            chickenSources.Clear();
            chickenAttachedUntil = chickenAttachmentDuration = nextChickenHopAt = 0f;
            chickenEscapePresses = 0;
        }
        private Vector3 spawn;
        public Vector2 Look => session.CanMove ? look.ReadValue<Vector2>() : Vector2.zero;
        public bool CanLook => session != null && !session.IsPaused && !session.IsMapOpen && !session.IsSettled && !session.IsGuideHold;
        public bool CameraFrozen => session == null || session.IsStreetPaused || session.IsCallOpen || session.IsSettled;
        public Vector2 CameraLook => CanLook ? look.ReadValue<Vector2>() : Vector2.zero;
        public float HorizontalSpeed => body == null ? 0f : Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude;
        public Vector3 Velocity => body == null ? Vector3.zero : body.linearVelocity;
        // Velocity before the latest contacts were solved; a hit uses it rather than the already-pushed velocity.
        public Vector3 ContactVelocity => collisionVelocity;
        // Today's vehicle sets the top speed (walking keeps the tuned speed); 빠른 발, chickens, a UFO pull, the landing
        // boost, the safe landing's stagger, the bulldozer and 분노 가속 scale it.
        public float Speed => (vehicleSpeed > 0f ? vehicleSpeed : speed) * RunSpeedScale * (HasAttachedChickens ? chickenSpeedScale : 1f)
            * (IsUfoPulling ? ufoPullSpeedScale : 1f) * LandingBoost * LandingStagger * StarSpeedScale * AngerSpeedScale;
        // Running speed before vehicles, chickens and boosts (angry people chase at a share of it).
        public float BaseSpeed => speed;
        private bool inputBlocked;

        internal void StartFrom(Vector3 position, Quaternion rotation)
        {
            spawn = position;
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        }

        // Developer tools take the keyboard and mouse while their panel is open; the world keeps running.
        public void SetInputBlocked(bool blocked)
        {
            inputBlocked = blocked;
            if (blocked) gameplay.Disable();
            else if (isActiveAndEnabled) gameplay.Enable();
        }
        public bool IsRecovering => trafficRecoveryActive;

        public bool TryTrafficCrash(Vector3 impulse, float recoverySeconds, UnityEngine.Object source = null)
        {
            if (CarCountered(source) || !TryContactCrash(impulse * LaunchScale, recoverySeconds, source)) return false;
            AudioManager.Instance?.PlaySFX("vehicle_hit");
            return true;
        }

        // A car that does not stop may hit the rider again while still down; each such hit relaunches
        // instead of pushing the rider along. minimumInterval keeps one contact from relaunching every step.
        public bool TryTrafficRelaunch(Vector3 velocity, float recoverySeconds, float minimumInterval, UnityEngine.Object source = null)
        {
            if (CarCountered(source) || StarShield(source)) return false;
            if (IsAirCarried || zoneHopping || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled || Time.time < nextRelaunchAt) return false;
            nextRelaunchAt = Time.time + minimumInterval;
            lastHazard = null;
            hazardChainCount = 0;
            velocity.y *= contactLiftScale;
            ApplyContactCrash(velocity * LaunchScale, recoverySeconds, source);
            Mishap?.Invoke(source);
            AudioManager.Instance?.PlaySFX("vehicle_hit");
            return true;
        }

        // Contact hazards share a short recovery.
        public bool TryContactCrash(Vector3 impulse, float recoverySeconds, UnityEngine.Object source = null)
        {
            if (StarShield(source)) return false;
            if (IsAirCarried || session == null || !session.CanMove || IsRecovering || Time.time < nextTrafficHitAt) return false;
            lastHazard = null;
            hazardChainCount = 0;
            impulse.y *= contactLiftScale;
            ApplyContactCrash(impulse, recoverySeconds, source);
            Mishap?.Invoke(source);
            return true;
        }

        // An angry person's punch (user choice 2026-12-05) lands wherever the rider is: flying, rolling, getting up or
        // just up. It starts a fresh flight. Only time stopped, the map or call screen, a zone hop, and two punches
        // closer than angryPunchInterval are refused, so several angry people can knock the rider down in turn.
        public bool TryAngryPunch(UnityEngine.Object source, Vector3 velocity, float recoverySeconds)
        {
            if (IsAirCarried || StarShield(source)) return false;
            if (zoneHopping || source == null || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled) return false;
            if (Time.time - lastAngryPunchAt < angryPunchInterval) return false;
            lastAngryPunchAt = Time.time;
            hazardChainCount = lastHazard != null && Time.time - lastHazardHitAt <= 8f ? hazardChainCount + 1 : 1;
            lastHazard = source;
            lastHazardHitAt = Time.time;
            ApplyContactCrash(velocity, recoverySeconds, source);
            // HazardHit only (not Mishap): alerts, the phone drop and the accident count each react once.
            HazardHit?.Invoke(source);
            return true;
        }

        // Distinct authored hazards may replace a contact impulse, never an owned incident.
        public bool TryHazardCrash(UnityEngine.Object source, Vector3 impulse, float recoverySeconds, bool allowJumpRecontact = false)
        {
            if (StarShield(source) || !AcceptHazard(source, allowJumpRecontact)) return false;
            ApplyContactCrash(impulse, recoverySeconds, source);
            HazardHit?.Invoke(source);
            return true;
        }

        // Melons use the same flight, rolling and get-up recovery as vehicle crashes.
        public bool TryHazardTumble(UnityEngine.Object source, float recoverySeconds, bool repeatContact = false, Vector3 extraVelocity = default)
        {
            if (StarShield(source)) return false;
            if (repeatContact)
            {
                if (IsAirCarried) return false;
                // Each melon is consumed on contact, so a new melon can restart the accident reaction.
                if (zoneHopping || source == null || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled) return false;
                hazardChainCount = lastHazard != null && Time.time - lastHazardHitAt <= 8f ? hazardChainCount + 1 : 1;
                lastHazard = source;
                lastHazardHitAt = Time.time;
            }
            else if (!AcceptHazard(source)) return false;
            // Preserve contact motion, with an optional small horizontal shove for an already downed rider.
            ApplyContactCrash(body.linearVelocity + Vector3.ProjectOnPlane(extraVelocity, Vector3.up), recoverySeconds, source);
            HazardHit?.Invoke(source);
            return true;
        }

        public bool TryHazardSlip(UnityEngine.Object source, Vector3 direction, float duration)
        {
            if (StarShield(source) || !groundedForHazards || !AcceptHazard(source)) return false;
            physicalTumble = false;
            trafficRecoveryActive = false;
            SetReactionState(RiderReactionState.Sliding);
            slipOwner = source;
            slipUntil = Time.time + Mathf.Max(0.1f, duration);
            var horizontal = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            if (horizontal.magnitude < Speed) horizontal = Vector3.ProjectOnPlane(direction, Vector3.up).normalized * Speed;
            horizontal = Vector3.ClampMagnitude(horizontal, slipMaximumSpeed);
            body.linearVelocity = new Vector3(horizontal.x, body.linearVelocity.y, horizontal.z);
            HazardHit?.Invoke(source);
            return true;
        }

        public void CancelSlip(UnityEngine.Object source)
        {
            if (slipOwner != source) return;
            slipOwner = null;
            if (ReactionState == RiderReactionState.Sliding) SetReactionState(RiderReactionState.Normal);
        }

        private bool AcceptHazard(UnityEngine.Object source, bool allowJumpRecontact = false)
        {
            if (IsAirCarried) return false;
            if (zoneHopping || source == null || session == null || session.IsPaused || session.IsMapOpen || session.IsSettled) return false;
            bool chain = lastHazard != null && lastHazard != source && Time.time - lastHazardHitAt <= 8;
            bool followsVehicleImpact = IsRecovering && activeAccidentSource is (TrafficCar or MovingTruck)
                && source is GroundContactHazard { IsManholeOrHydrant: true };
            if (!followsVehicleImpact && Time.time - lastHazardHitAt < 0.35f) return false;
            bool jumpRecontact = allowJumpRecontact && source == lastHazard && normalJumpActive && playerJump;
            if (!chain && !followsVehicleImpact && (IsRecovering || (Time.time < nextTrafficHitAt && !jumpRecontact))) return false;
            hazardChainCount = chain ? hazardChainCount + 1 : 1;
            lastHazard = source;
            lastHazardHitAt = Time.time;
            return true;
        }

        private void ApplyContactCrash(Vector3 impulse, float recoverySeconds, UnityEngine.Object source)
        {
            physicalTumble = false;
            slipOwner = null;
            groundedForHazards = false;
            trafficRecoveryActive = true;
            trafficRecoveryUntil = Time.time + Mathf.Max(0.1f, recoverySeconds);
            nextTrafficHitAt = trafficRecoveryUntil + 1;
            movement = Vector2.zero;
            body.linearVelocity = Vector3.zero;
            body.AddForce(impulse, ForceMode.VelocityChange);
            BeginFlight(impulse, source);
            ContactImpact?.Invoke(impulse.magnitude);
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            InitializeCollisionMaterials();
            spawn = transform.position;
            safeRecovery = GetComponent<RiderSafeRecovery>();
            gameplay = new InputActionMap("Gameplay");
            move = gameplay.AddAction("Move", InputActionType.Value);
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            look = gameplay.AddAction("Look", InputActionType.Value, "<Mouse>/delta");
            pause = gameplay.AddAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            map = gameplay.AddAction("Map", InputActionType.Button, "<Keyboard>/m");
            // Tab opens and closes the call screen on the phone; calls are accepted by clicking (user decision 2026-11-29).
            call = gameplay.AddAction("Call", InputActionType.Button, "<Keyboard>/tab");
            punch = gameplay.AddAction("Punch", InputActionType.Button, "<Keyboard>/f");
            punch.AddBinding("<Mouse>/leftButton");
            jump = gameplay.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            jump.performed += OnChickenEscapePress;
            // Pass-through reports each key independently, even if the other key is already held.
            var monkeyEscape = gameplay.AddAction("MonkeyEscape", InputActionType.PassThrough);
            monkeyEscape.AddBinding("<Keyboard>/a");
            monkeyEscape.AddBinding("<Keyboard>/d");
            monkeyEscape.performed += OnMonkeyEscapePress;
            // 1·2·3: the growth tree's skills (무적 질주 · 불도저 · 제트팩). E: off and on the vehicle (RiderMotor.Vehicle.cs).
            CreateSkillInput();
            CreateVehicleInput();
        }

        private void OnEnable()
        {
            if (!inputBlocked) gameplay.Enable();
            UpdateCollisionMaterial();
            if (session != null) session.OrderPickedUp += ChargeSkills;
        }

        private void OnDisable()
        {
            if (session != null) session.OrderPickedUp -= ChargeSkills;
            EndBulldozer(true);
            gameplay.Disable();
            movement = Vector2.zero;
            chickenEscapePresses = monkeyEscapePresses = 0;
            ResetReaction();
            capsule.sharedMaterial = originalCollisionMaterial;
        }

        private void OnDestroy()
        {
            gameplay.Dispose();
            Destroy(normalCollisionMaterial);
            Destroy(rollingCollisionMaterial);
        }

        private void Update()
        {
            if (SceneController.IsLoading)
            {
                movement = airMovement = Vector2.zero;
                jumpQueued = false;
                chickenEscapePresses = monkeyEscapePresses = 0;
                return;
            }
            if (session.IsSettled)
            {
                ClearUfoCarry();
                ClearDinosaurCarry();
                CancelZoneHop();
                slipOwner = null;
                trafficRecoveryActive = false;
                groundedForHazards = false;
                // While the ending plays the clock still runs, so a rider caught in the air comes down.
                body.linearVelocity = session.IsEnding ? Vector3.up * body.linearVelocity.y : Vector3.zero;
                body.angularVelocity = Vector3.zero;
                ResetReaction();
            }
            else if (session.IsMapOpen && IsSlipping) CancelSlip(slipOwner);
            if (pause.WasPressedThisFrame()) session.HandleEscape();
            else if (call.WasPressedThisFrame()) session.ToggleCall();
            else if (map.WasPressedThisFrame()) session.ToggleMap();
            bool spaceUsedForEscape = ApplyEscapePresses();
            movement = session.CanMove && !IsCarried ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f) : Vector2.zero;
            airMovement = CanLook && !IsCarried ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f) : Vector2.zero;
            UpdateMoves();
            UpdateSkills();
            UpdateMoves2();
            UpdateGiant();
            if (session.CanPickup) session.TryPickup();
            // The new-game guide's deliver step lets only the punch through: it ends the hold and lands this frame.
            if (session.IsGuideHold && (session.GuideAllows & GuideKeys.Punch) != 0 && punch.WasPressedThisFrame())
                session.SetGuideHold(false);
            if (session.CanMove && !IsCarried && punch.WasPressedThisFrame()) TryPunch();
            if (IsUfoPulling) jumpQueued = false;
            else if (session.CanMove && !IsCarried && !spaceUsedForEscape && jump.WasPressedThisFrame()) jumpQueued = true;
        }

        private void OnChickenEscapePress(InputAction.CallbackContext _) => MashChickens();

        private void OnMonkeyEscapePress(InputAction.CallbackContext input)
        {
            if (input.ReadValueAsButton()) MashGrab();
        }

        // One mash press (the measurement bot calls these too): Space shakes off clinging chickens; A/D shortens a
        // monkey's carry. 빠른 탈출 (growth tree) makes each press take off more.
        public void MashChickens()
        {
            if (session != null && session.CanMove && HasAttachedChickens) chickenEscapePresses++;
        }

        public void MashGrab()
        {
            if (session == null || !session.CanMove) return;
            if (IsMonkeyCarried && monkeyOwner is MonkeyHazard) monkeyEscapePresses++;
        }

        private bool ApplyEscapePresses()
        {
            int chickenPresses = chickenEscapePresses;
            int monkeyPresses = monkeyEscapePresses;
            chickenEscapePresses = monkeyEscapePresses = 0;
            if (!session.CanMove || inputBlocked) return false;
            if (chickenPresses > 0 && HasAttachedChickens)
                chickenAttachedUntil = Mathf.Max(Time.time,
                    chickenAttachedUntil - chickenPresses * (ChickenEscapeSecondsPerPress + session.Growth.ChickenMashBonusSeconds));
            if (monkeyPresses > 0 && IsMonkeyCarried && monkeyOwner is MonkeyHazard monkey)
                monkey.ShortenCarry(monkeyPresses * (MonkeyEscapeSecondsPerPress + session.Growth.MonkeyMashBonusSeconds));
            return chickenPresses > 0;
        }

        // Punches go where the camera looks, so a standing rider can still aim at the recipient.
        private readonly ImpactAttack punchImpact = new ImpactAttack();
        private Vector3 PunchCenter(out Vector3 forward)
        {
            forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : transform.forward;
            return body.position + forward * punchReach + Vector3.up * punchHeight;
        }

        // Would a punch now land on `target` (the same reach as TryPunch)? The new-game guide asks before its deliver step.
        internal bool PunchReaches(Component target)
        {
            if (target == null || body == null || view == null) return false;
            int count = Physics.OverlapSphereNonAlloc(PunchCenter(out _), PunchRadius, punchHits, punchMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = punchHits[i] != null ? punchHits[i].GetComponentInParent<IPunchable>() as Component : null;
                if (hit is RagdollBody limb) hit = limb.Owner;
                if (hit == target) return true;
            }
            return false;
        }

        private void TryPunch()
        {
            // Gliding holds the umbrella in the punching hand (user decision 12/10): no swing, sound or hit until down.
            if (Time.time < nextPunchAt || IsSlipping || IsGliding) return;
            nextPunchAt = Time.time + punchCooldown;
            var center = PunchCenter(out var forward);
            body.MoveRotation(Quaternion.LookRotation(forward));
            int count = Physics.OverlapSphereNonAlloc(center, PunchRadius, punchHits, punchMask, QueryTriggerInteraction.Ignore);
            punchImpact.Begin();
            int deliveredBefore = session.CompletedCount;
            bool connected = false;
            float nearestAudible = float.PositiveInfinity;
            Vector3 audiblePoint = default;
            Vector3 fistOrigin = body.position + Vector3.up * punchHeight;
            for (int i = 0; i < count; i++)
            {
                var hit = punchHits[i];
                if (hit == null || hit.attachedRigidbody == body) continue;
                var target = hit.GetComponentInParent<IPunchable>() as Component
                    ?? hit.GetComponentInParent<IWorldImpactReceiver>() as Component;
                if (target is RagdollBody limb) target = limb.Owner;
                if (target == null) continue;
                // Keep the point before the hit can launch, reset or despawn the target.
                Vector3 contact = hit is BoxCollider || hit is CapsuleCollider || hit is SphereCollider
                    || (hit is MeshCollider mesh && mesh.convex)
                    ? hit.ClosestPoint(fistOrigin) : hit.bounds.ClosestPoint(fistOrigin);
                if (!punchImpact.TryHit(this, target, ImpactKind.PlayerPunch, contact, forward, true)) continue;

                connected = true;
                // 퇴치 수당 counts what is not a walker or the recipient.
                session.TryPayKnock((UnityEngine.Object)target);
                RiderIncidentVfx.PlayPunchContact(this, contact - forward * .035f, forward, target);
                if (target is BoxerCatHazard)
                    continue; // Keep the cat's existing hit/KO audio instead of layering a second hit.
                float distance = (contact - fistOrigin).sqrMagnitude;
                if (distance >= nearestAudible) continue;
                nearestAudible = distance;
                audiblePoint = contact;
            }
            // 차 받아치기 · 먼저 치기 (growth tree): cars and animals the same punch reaches count as a hit.
            if (PunchGrowth(center, forward))
            {
                if (!connected) { nearestAudible = 0f; audiblePoint = center; }
                connected = true;
            }
            var audio = AudioManager.Instance;
            if (!connected) audio?.PlaySFX("punch_swing");
            else if (!float.IsPositiveInfinity(nearestAudible)) audio?.PlaySFX3D("punch_hit", audiblePoint);
            if (session.CompletedCount > deliveredBefore) audio?.PlaySFX("delivery_complete", .10f);
            Punched?.Invoke();
        }

        private void FixedUpdate()
        {
            IsJetting = false;
            TickAirTime();
            if (TickUfoCarry() || TickDinosaurCarry()) return;
            if (monkeyOwner != null && (Time.time >= monkeyUntil || session.IsMapOpen || session.IsSettled)) ClearMonkeyCarry();
            if (chickenSources.Count > 0 && Time.time >= chickenAttachedUntil) ClearChickenAttachments();
            bool wasGrounded = groundedForHazards;
            groundedForHazards = TryGround(out var supportNormal, false) && Vector3.Dot(body.linearVelocity, supportNormal) <= 0.5f;
            // Only keep an already grounded walk attached to a descending road.
            // A descending jump must retain gravity until close support is actually reached.
            if (!groundedForHazards && wasGrounded && !normalJumpActive && followSlopes
                && ReactionState == RiderReactionState.Normal)
                groundedForHazards = TryGround(out _, true);
            if (normalJumpActive && groundedForHazards && body.linearVelocity.y <= 0f) normalJumpActive = false;
            bool belowSafeGround = followSlopes && body.position.y < spawn.y - safeFallDepth;
            if (body.position.y < recoveryHeight || belowSafeGround)
            {
                RestoreSafePosition();
                return;
            }
            KnockPedestriansAhead();
            TickBulldozer();
            if (TickReaction())
            {
                TickJet(true);
                TickAirMoves(true, false);
                ApplyUfoPull();
                return;
            }
            if (TryReturnFromClosedZone()) return;
            if (TickJet(false)) return;
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            var right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
            var direction = session.CanMove ? forward * movement.y + right * movement.x : Vector3.zero;
            if (IsMonkeyCarried && session.CanMove) direction = monkeyDirection;
            var current = body.linearVelocity;
            bool jumping = jumpQueued && groundedForHazards && session.CanMove && !IsSlipping && !IsUfoPulling;
            // Space in the air: 2단 점프 (RiderMotor.Moves2.cs).
            bool airJump = jumpQueued && !jumping;
            jumpQueued = false;
            if (IsSlipping && session.CanMove && !IsMonkeyCarried)
            {
                var drift = Vector3.ProjectOnPlane(current, Vector3.up);
                drift += direction * (slipSteering * Time.fixedDeltaTime);
                if (groundedForHazards && TryGround(out var slipNormal))
                {
                    drift += Vector3.ProjectOnPlane(Physics.gravity, slipNormal) * Time.fixedDeltaTime;
                    drift = Vector3.ClampMagnitude(drift, slipMaximumSpeed);
                    body.linearVelocity = Vector3.ProjectOnPlane(drift, slipNormal).normalized * drift.magnitude;
                    body.AddForce(-Physics.gravity, ForceMode.Acceleration);
                }
                else
                {
                    drift = Vector3.ClampMagnitude(drift, slipMaximumSpeed);
                    body.linearVelocity = new Vector3(drift.x, current.y, drift.z);
                }
                collisionVelocity = body.linearVelocity;
                return;
            }
            // The bulldozer ignores mud (the mud easing below still runs, so leaving the bulldozer in mud slows as usual).
            float mudScale = groundedForHazards
                ? mudMotion.AtFeet(lastGroundPoint, Time.fixedDeltaTime) : mudMotion.Scale;
            float groundSpeedScale = IsBulldozing ? 1f : mudScale;
            float groundSpeed = Speed * groundSpeedScale;
            var horizontal = session.CanMove ? Vector3.MoveTowards(new Vector3(current.x, 0f, current.z), direction * groundSpeed,
                acceleration * vehicleAccelerationScale * Time.fixedDeltaTime) : Vector3.zero;
            if (normalJumpActive && !groundedForHazards && !IsCarried)
            {
                var airVelocity = new Vector3(current.x, 0f, current.z);
                // Retain launch speed; input can steer it, not restore dry-road running speed in the air.
                horizontal = session.CanMove && direction.sqrMagnitude > 0.01f
                    ? Vector3.ClampMagnitude(Vector3.MoveTowards(airVelocity, direction.normalized * airVelocity.magnitude,
                        acceleration * vehicleAccelerationScale * Time.fixedDeltaTime), airVelocity.magnitude)
                    : session.CanMove ? airVelocity : Vector3.zero;
            }
            if (IsMonkeyCarried && monkeySpeed >= 0f && session.CanMove) horizontal = monkeyDirection * (monkeySpeed * groundSpeedScale);
            bool chickenHop = HasAttachedChickens && Time.time >= nextChickenHopAt && session.CanMove && !IsMonkeyCarried && !IsUfoPulling;
            if (chickenHop)
            {
                nextChickenHopAt = Time.time + Mathf.Max(0.1f, chickenHopInterval);
                AudioManager.Instance?.PlaySFX("chicken_bounce");
                float angle = Random.Range(0f, Mathf.PI * 2f);
                horizontal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * groundSpeed;
            }
            if (jumping || chickenHop)
            {
                normalJumpActive = true;
                playerJump = jumping;
                groundedForHazards = false;
                float lift = jumping ? JumpLift : jumpSpeed * Mathf.Sqrt(chickenHopHeightScale);
                body.linearVelocity = new Vector3(horizontal.x, lift, horizontal.z);
                if (jumping)
                {
                    Jumped?.Invoke(lift);
                    AudioManager.Instance?.PlaySFX("jump");
                }
            }
            else if (!IsUfoPulling && followSlopes && groundedForHazards && TryGround(out var normal))
            {
                float curbDescent = 0f;
                bool correctedCurb = session.CanMove && !IsCarried && !IsSlipping && !normalJumpActive
                    && ReactionState == RiderReactionState.Normal && TryFollowCurb(horizontal, normal, out normal, out curbDescent);
                var tangent = Vector3.ProjectOnPlane(horizontal, normal).normalized * horizontal.magnitude;
                body.linearVelocity = curbDescent > 0f
                    ? horizontal + Vector3.down * (curbDescent / Time.fixedDeltaTime) : tangent;
                // Cancel gravity only while grounded; airborne accident impulses remain untouched.
                body.AddForce(-Physics.gravity, ForceMode.Acceleration);
                if (!correctedCurb && session.CanMove && SpawnAllowedHere) spawn = body.position;
            }
            else body.linearVelocity = new Vector3(horizontal.x, current.y, horizontal.z);
            TickAirMoves(false, airJump);
            ApplyUfoPull();
            if (direction.sqrMagnitude > 0.01f)
                body.MoveRotation(Quaternion.Slerp(body.rotation, Quaternion.LookRotation(direction), turnSpeed * Time.fixedDeltaTime));
        }

        // Running or tumbling into walkers bowls them over before their solid contact can stop the rider.
        // The pedestrian decides whether the speed is enough.
        private readonly ImpactAttack bodyImpact = new ImpactAttack();
        private void KnockPedestriansAhead()
        {
            var velocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
            float travel = velocity.magnitude * Time.fixedDeltaTime;
            if (travel < 0.01f) return;
            bodyImpact.Begin();
            var bounds = capsule.bounds;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.9f;
            var offset = Vector3.up * Mathf.Max(0f, bounds.extents.y - radius);
            int count = Physics.CapsuleCastNonAlloc(bounds.center + offset, bounds.center - offset, radius, velocity.normalized,
                bodyHits, travel + 0.15f, punchMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = bodyHits[i].rigidbody;
                if (other == null || other == body) continue;
                // The bulldozer throws what it runs into without angering anyone.
                if (IsBulldozing) { Bulldoze(other); continue; }
                if (other.TryGetComponent<TrafficPedestrian>(out var person))
                {
                    // A crowd slows the rider down, except while the ★ skill runs (speed stays as it is).
                    if (!bodyImpact.TryHit(this, person, ImpactKind.PlayerBody, bodyHits[i].point, velocity, true)) continue;
                    ReportBump(bodyHits[i].point);
                    if (person.BodyResistance > 1f && !IsStarActive)
                    {
                        var current = body.linearVelocity;
                        body.linearVelocity = new Vector3(current.x / person.BodyResistance, current.y, current.z / person.BodyResistance);
                    }
                }
                // The delivery recipient is only angered by it (and pushed), never delivered to.
                else if (other.TryGetComponent<DeliveryResident>(out var recipient)
                    && bodyImpact.TryHit(this, recipient, ImpactKind.PlayerBody, bodyHits[i].point, velocity, true))
                    ReportBump(bodyHits[i].point);
            }
        }

        private void ReportBump(Vector3 point)
        {
            if (ReactionState == RiderReactionState.Normal) PersonBumped?.Invoke(point);
        }

        private bool TryGround(out Vector3 normal, bool snap = true, float supportTolerance = -1f)
        {
            normal = Vector3.up;
            if (capsule == null) return false;
            var bounds = capsule.bounds;
            float radius = Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.85f;
            var origin = new Vector3(bounds.center.x, bounds.min.y + radius + 0.1f, bounds.center.z);
            float reach = snap ? groundReach : supportTolerance >= 0f ? supportTolerance : groundContactTolerance;
            int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, groundHits,
                reach + 0.1f, groundMask, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (hit.rigidbody != null || hit.transform == transform || hit.transform.IsChildOf(transform)
                    || hit.normal.y < Mathf.Cos(maximumSlope * Mathf.Deg2Rad) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                normal = hit.normal;
                lastGroundPoint = hit.point;
                found = true;
            }
            // Closing a small ground gap follows a descending road without cancelling a launch.
            if (snap && found && nearest > 0.1f) body.position += Vector3.down * Mathf.Min(nearest - 0.1f, groundReach);
            return found;
        }
    }
}
