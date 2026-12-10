using UnityEngine;

namespace DeliveryRider
{
    // Presentation only; RiderMotor retains all movement, collision, hit and recovery timing.
    [DisallowMultipleComponent]
    public sealed class RiderModelVisual : MonoBehaviour
    {
        [SerializeField] private RiderMotor motor;
        [SerializeField] private DeliverySession session;
        [SerializeField] private Animator animator;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform feetSpace;
        [SerializeField] private Transform phoneGrip;
        [SerializeField] private Renderer[] skateParts;
        // Tier 2·3: the bicycle or scooter under the rider; while it shows, its riding loop plays (RiderVehicleVisual).
        [SerializeField] private RiderVehicleVisual vehicle;

        private const int Idle = 0, Walk = 1, Run = 2, Inline = 3, Jump = 4, GetUpFront = 5, GetUpBack = 6, Bike = 7, Scooter = 8;
        private const float GroundLossGrace = .08f;
        // Bike_Rider is one crank turn per second at speed 1: this many m/s per turn per second (the pedals catch up
        // with the speed only up to the cap).
        private const float BikeMetresPerTurn = 6f, BikeMaxCadence = 2.2f;
        // The glide umbrella's hand over the head (README_vehicles.txt, rider model units): the canopy clears the head.
        private static readonly Vector3 UmbrellaHand = new Vector3(.19f, .75f, .01f);
        private static readonly int[] States = {
            Animator.StringToHash("Base Layer.Idle"), Animator.StringToHash("Base Layer.Walk"),
            Animator.StringToHash("Base Layer.Run"), Animator.StringToHash("Base Layer.Inline"),
            Animator.StringToHash("Base Layer.Jump"), Animator.StringToHash("Base Layer.GetUpFront"),
            Animator.StringToHash("Base Layer.GetUpBack"), Animator.StringToHash("Base Layer.Bike_Rider"),
            Animator.StringToHash("Base Layer.Scooter_Rider")
        };

        private RiderReactionVisual reactionVisual;
        private RuntimeAnimatorController boundController;
        private int current = -1, gait = Idle;
        private float jumpElapsed, jumpSeconds, jumpOffset, jumpClipSeconds = 1f;
        private float airElapsed, smoothedSpeed, locomotionRate = 1f, groundedIK;
        private float getUpStarted, punchStarted = float.NegativeInfinity;
        private bool jumpActive, restartJump, fallbackGetUpOnBack, wasSampling, hasInline, skateVisibilitySet;
        public Transform PhoneGrip => phoneGrip;
        // The model's root, its pivot at the feet: the bulldozer's giant body scales it (RiderMotor.Giant.cs).
        public Transform ModelRoot => feetSpace;
        private int Ride => vehicle == null ? -1 : vehicle.Riding == RiderVehicleVisual.Bicycle ? Bike
            : vehicle.Riding == RiderVehicleVisual.Scooter ? Scooter : -1;

        private void OnEnable()
        {
            ResetMotion();
            skateVisibilitySet = false;
            if (vehicle == null) vehicle = GetComponent<RiderVehicleVisual>();
            if (motor == null) return;
            reactionVisual = motor.GetComponent<RiderReactionVisual>();
            motor.Jumped += OnJump;
            motor.Punched += OnPunch;
            motor.ReactionChanged += OnReaction;
            motor.SafePositionRestored += ResetMotion;
        }

        private void OnDisable()
        {
            if (motor == null) return;
            motor.Jumped -= OnJump;
            motor.Punched -= OnPunch;
            motor.ReactionChanged -= OnReaction;
            motor.SafePositionRestored -= ResetMotion;
        }

        private void OnJump(float lift)
        {
            StartJump(Mathf.Max(.25f, 2f * lift / Mathf.Max(.1f, Mathf.Abs(Physics.gravity.y))), 0f);
        }

        private void StartJump(float seconds, float normalizedOffset)
        {
            jumpElapsed = 0f;
            jumpSeconds = seconds;
            jumpOffset = normalizedOffset;
            jumpActive = restartJump = true;
        }

        private void OnPunch() => punchStarted = Time.time;

        private void ResetMotion()
        {
            jumpActive = restartJump = wasSampling = false;
            punchStarted = float.NegativeInfinity;
            current = -1;
            gait = Idle;
            airElapsed = smoothedSpeed = groundedIK = 0f;
            locomotionRate = 1f;
        }

        private void OnReaction(RiderReactionState state)
        {
            if (state != RiderReactionState.Normal)
            {
                jumpActive = restartJump = false;
                punchStarted = float.NegativeInfinity;
            }

            if (state != RiderReactionState.GettingUp) return;
            getUpStarted = Time.time;
            fallbackGetUpOnBack = visualRoot != null && Vector3.Dot(visualRoot.forward, Vector3.up) > 0f;
        }

        private void Update()
        {
            if (motor == null || animator == null || animator.runtimeAnimatorController == null) return;
            if (!skateVisibilitySet || hasInline != motor.HasInline)
            {
                hasInline = motor.HasInline;
                skateVisibilitySet = true;
                if (skateParts != null)
                    foreach (var part in skateParts) if (part != null) part.enabled = hasInline;
            }

            // A skeletal accident can take ownership of the model. The
            // reaction event still records get-up timing while the animator is disabled.
            if (!animator.isActiveAndEnabled)
            {
                current = -1;
                wasSampling = false;
                groundedIK = 0f;
                return;
            }

            if (session != null && (session.IsPaused || session.IsSettled || session.IsCallOpen))
            {
                animator.speed = 0f;
                return;
            }

            if (boundController != animator.runtimeAnimatorController)
            {
                boundController = animator.runtimeAnimatorController;
                jumpClipSeconds = 1f;
                foreach (var clip in boundController.animationClips)
                {
                    if (clip == null || !clip.name.EndsWith("Jump_Rider", System.StringComparison.Ordinal)) continue;
                    jumpClipSeconds = Mathf.Max(.01f, clip.length);
                    break;
                }
                current = -1;
                wasSampling = false;
            }

            float dt = Time.deltaTime;
            bool grounded = motor.IsGroundedForHazards;
            bool normal = motor.ReactionState == RiderReactionState.Normal && !motor.IsCarried;
            bool plantFeet = normal && grounded && !jumpActive && Ride < 0;
            groundedIK = Mathf.MoveTowards(groundedIK, plantFeet ? 1f : 0f, dt / (plantFeet ? .13f : .065f));

            if (motor.ReactionState == RiderReactionState.GettingUp)
            {
                // Reaction listeners can run in either order; read the
                // physical torso orientation only after they have all finished.
                bool onBack = reactionVisual != null ? reactionVisual.GetUpOnBack : fallbackGetUpOnBack;
                Sample(onBack ? GetUpBack : GetUpFront, (Time.time - getUpStarted) / Mathf.Max(.01f, motor.GetUpDuration));
                return;
            }
            if (!normal)
            {
                jumpActive = restartJump = false;
                airElapsed = 0f;
                Sample(Jump, .48f);
                return;
            }
            if (Ride >= 0)
            {
                // Seated on the bicycle or scooter: its riding loop plays on the ground and in the air alike.
                jumpActive = restartJump = false;
                airElapsed = 0f;
                UpdateGait(dt);
                animator.speed = locomotionRate;
                if (current != gait || wasSampling) BlendLocomotion(gait, .16f);
                return;
            }
            if (motor.IsJetting)
            {
                // Flying on the jetpack: the airborne pose, not a run in the air.
                jumpActive = restartJump = false;
                airElapsed = 0f;
                Sample(Jump, .48f);
                return;
            }

            UpdateGait(dt);
            airElapsed = grounded ? 0f : airElapsed + dt;
            // A small loss of ground on slopes should not play the jump.
            // For a genuine fall, enter at the airborne pose, not takeoff.
            if (!jumpActive && airElapsed >= GroundLossGrace && motor.Velocity.y < -.45f)
                StartJump(.38f, .46f);

            bool landed = jumpActive && grounded && jumpElapsed >= GroundLossGrace;
            if (landed) jumpActive = restartJump = false;
            if (jumpActive)
            {
                animator.speed = Mathf.Clamp((1f - jumpOffset) * jumpClipSeconds / jumpSeconds, .25f, 3.5f);
                if (restartJump)
                {
                    float offset = jumpOffset * jumpClipSeconds;
                    if (current < 0 || (current == Jump && !wasSampling))
                        animator.Play(States[Jump], 0, jumpOffset);
                    else
                        animator.CrossFadeInFixedTime(States[Jump], .12f * Mathf.Max(1f, animator.speed), 0, offset);
                    current = Jump;
                    wasSampling = restartJump = false;
                }
                jumpElapsed += dt;
                // Jump is a non-looping state; its final pose holds until actual ground contact.
                return;
            }

            animator.speed = locomotionRate;
            if (current != gait || wasSampling)
                BlendLocomotion(gait, landed ? .18f : .16f);
        }

        private void UpdateGait(float dt)
        {
            float speed = motor.HorizontalSpeed;
            smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-dt / .07f));
            // Keep a deadband around thresholds so small speed changes do
            // not restart walk, run or idle crossfades over and over.
            int ride = Ride;
            if (ride >= 0) gait = ride;
            else if (smoothedSpeed < (gait == Idle ? .16f : .075f)) gait = Idle;
            else if (hasInline) gait = Inline;
            else gait = smoothedSpeed >= (gait == Run ? 2.25f : 2.65f) ? Run : Walk;

            float target = gait == Walk ? Mathf.Clamp(smoothedSpeed / 1.4f, .65f, 1.6f)
                : gait == Run ? Mathf.Clamp(smoothedSpeed / 5.6f, .75f, 1.6f)
                : gait == Inline ? Mathf.Clamp(smoothedSpeed / 9f, .70f, 1.5f)
                : gait == Bike ? Mathf.Clamp(smoothedSpeed / BikeMetresPerTurn, 0f, BikeMaxCadence) : 1f;
            locomotionRate = Mathf.Lerp(locomotionRate, target, 1f - Mathf.Exp(-dt / .09f));
        }

        private void BlendLocomotion(int state, float seconds)
        {
            if (current < 0) animator.Play(States[state], 0, 0f);
            else if (!wasSampling && (current == Walk || current == Run) && (state == Walk || state == Run))
            {
                // Both source clips loop. Start the next gait at the same
                // cycle phase to avoid resetting the planted foot mid-step.
                var info = animator.GetCurrentAnimatorStateInfo(0);
                if (animator.IsInTransition(0))
                {
                    var next = animator.GetNextAnimatorStateInfo(0);
                    if (next.fullPathHash == States[current]) info = next;
                }
                if (info.fullPathHash == States[current] && info.length > 0f)
                    animator.CrossFade(States[state], Mathf.Clamp01(seconds / info.length), 0, Mathf.Repeat(info.normalizedTime, 1f));
                else animator.CrossFadeInFixedTime(States[state], seconds, 0, 0f);
            }
            else animator.CrossFadeInFixedTime(States[state], seconds, 0, 0f);
            current = state;
            wasSampling = false;
        }

        private void Sample(int state, float progress)
        {
            animator.speed = 0f;
            animator.Play(States[state], 0, Mathf.Clamp01(progress));
            current = state;
            wasSampling = true;
        }

        private void OnAnimatorIK(int layer)
        {
            if (animator == null || !animator.isHuman || visualRoot == null || motor == null) return;
            GroundFoot(AvatarIKGoal.LeftFoot, animator.leftFeetBottomHeight);
            GroundFoot(AvatarIKGoal.RightFoot, animator.rightFeetBottomHeight);
            if (motor.IsGliding)
            {
                // The umbrella (RiderSkillPropVisual) is held up over the head.
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 1f);
                animator.SetIKPosition(AvatarIKGoal.RightHand, transform.TransformPoint(UmbrellaHand));
                return;
            }
            float p = (Time.time - punchStarted) / .28f;
            float weight = p >= 0f && p < 1f && motor.ReactionState == RiderReactionState.Normal
                ? Mathf.Sin(p * Mathf.PI) : 0f;
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
            if (weight > 0f) animator.SetIKPosition(AvatarIKGoal.RightHand,
                visualRoot.TransformPoint(new Vector3(.24f, .28f, .85f)));
        }

        private void GroundFoot(AvatarIKGoal foot, float bottomHeight)
        {
            if (feetSpace == null) return;
            var point = animator.GetIKPosition(foot);
            float floor = feetSpace.position.y + bottomHeight + (motor.HasInline ? .055f : 0f);
            float penetration = floor - point.y;
            float weight = motor.ReactionState == RiderReactionState.Normal && !motor.IsCarried
                ? groundedIK * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(penetration / .035f)) : 0f;
            animator.SetIKPositionWeight(foot, weight);
            animator.SetIKRotationWeight(foot, weight);
            if (weight <= 0f) return;
            point.y = floor;
            animator.SetIKPosition(foot, point);
            animator.SetIKRotation(foot, Quaternion.LookRotation(feetSpace.forward, feetSpace.up));
        }
    }
}
