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
        private static readonly int[] States = {
            Animator.StringToHash("Base Layer.Idle"), Animator.StringToHash("Base Layer.Walk"),
            Animator.StringToHash("Base Layer.Run"), Animator.StringToHash("Base Layer.Inline"),
            Animator.StringToHash("Base Layer.Jump"), Animator.StringToHash("Base Layer.GetUpFront"),
            Animator.StringToHash("Base Layer.GetUpBack")
        };
        private int current = -1;
        private float jumpStarted = float.NegativeInfinity, jumpSeconds = 1f;
        private float getUpStarted, punchStarted = float.NegativeInfinity;
        private bool backGetUp, wasSampling, hasInline;
        public Transform PhoneGrip => phoneGrip;

        private void OnEnable()
        {
            current = -1;
            if (motor == null) return;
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
            jumpStarted = Time.time;
            jumpSeconds = Mathf.Max(.25f, 2f * lift / Mathf.Max(.1f, Mathf.Abs(Physics.gravity.y)));
        }
        private void OnPunch() => punchStarted = Time.time;
        private void ResetMotion()
        {
            jumpStarted = punchStarted = float.NegativeInfinity;
            current = -1;
        }
        private void OnReaction(RiderReactionState state)
        {
            if (state != RiderReactionState.Normal) jumpStarted = punchStarted = float.NegativeInfinity;
            if (state != RiderReactionState.GettingUp) return;
            getUpStarted = Time.time;
            backGetUp = visualRoot != null && Vector3.Dot(visualRoot.forward, Vector3.up) > 0f;
        }
        private void Update()
        {
            if (motor == null || animator == null || animator.runtimeAnimatorController == null) return;
            if (current < 0 || hasInline != motor.HasInline)
            {
                hasInline = motor.HasInline;
                foreach (var part in skateParts) if (part != null) part.enabled = hasInline;
            }
            if (session != null && (session.IsPaused || session.IsSettled || session.IsCallOpen))
            { animator.speed = 0f; return; }
            if (motor.ReactionState == RiderReactionState.GettingUp)
            {
                Sample(backGetUp ? 6 : 5, (Time.time - getUpStarted) / Mathf.Max(.01f, motor.GetUpDuration));
                return;
            }
            if (motor.ReactionState != RiderReactionState.Normal || motor.IsCarried)
            { Sample(4, .48f); return; }
            if (Time.time - jumpStarted > .12f && motor.IsGroundedForHazards) jumpStarted = float.NegativeInfinity;
            if (Time.time - jumpStarted < jumpSeconds + .25f)
            { Sample(4, Mathf.Min(.97f, (Time.time - jumpStarted) / jumpSeconds)); return; }
            float speed = motor.HorizontalSpeed;
            int state = speed < .08f ? 0 : motor.HasInline ? 3 : speed > 2.5f ? 2 : 1;
            float rate = state == 1 ? Mathf.Clamp(speed / 1.4f, .65f, 1.6f)
                : state == 2 ? Mathf.Clamp(speed / 5.6f, .75f, 1.6f)
                : state == 3 ? Mathf.Clamp(speed / 9f, .70f, 1.5f) : 1f;
            animator.speed = rate;
            if (current != state || wasSampling)
            {
                if (current < 0) animator.Play(States[state], 0, 0f);
                else animator.CrossFadeInFixedTime(States[state], .12f, 0);
                current = state;
            }
            wasSampling = false;
        }
        private void Sample(int state, float progress)
        {
            animator.speed = 0f;
            animator.Play(States[state], 0, Mathf.Clamp01(progress));
            current = state; wasSampling = true;
        }
        private void OnAnimatorIK(int layer)
        {
            if (animator == null || !animator.isHuman || visualRoot == null || motor == null) return;
            GroundFoot(AvatarIKGoal.LeftFoot, animator.leftFeetBottomHeight);
            GroundFoot(AvatarIKGoal.RightFoot, animator.rightFeetBottomHeight);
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
            bool below = motor.ReactionState == RiderReactionState.Normal && motor.IsGroundedForHazards && point.y < floor;
            animator.SetIKPositionWeight(foot, below ? 1f : 0f);
            animator.SetIKRotationWeight(foot, below ? 1f : 0f);
            if (!below) return;
            point.y = floor;
            animator.SetIKPosition(foot, point);
            animator.SetIKRotation(foot, Quaternion.LookRotation(feetSpace.forward, feetSpace.up));
        }
    }
}
