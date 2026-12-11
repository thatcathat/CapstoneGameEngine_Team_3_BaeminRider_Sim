using UnityEngine;

namespace DeliveryRider
{
    // Presentation only. Navigation, collision, knockdowns and hit timing stay on the owner.
    [DisallowMultipleComponent]
    public sealed class CharacterModelVisual : MonoBehaviour
    {
        public enum Motion { Idle, Walk, Run, Dance, Punch }
        [SerializeField] private Animator animator;
        [SerializeField] private Renderer[] bodyParts, headParts;
        [SerializeField] private Transform rightHand;
        [SerializeField] private Transform poseSpace;
        [SerializeField] private CharacterRagdoll ragdoll;
        [SerializeField, HideInInspector] private float height = 1.8f;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int[] States = {
            Animator.StringToHash("Base Layer.Idle"), Animator.StringToHash("Base Layer.Walk"),
            Animator.StringToHash("Base Layer.Run"), Animator.StringToHash("Base Layer.Dance"),
            Animator.StringToHash("Base Layer.Punch")
        };
        private Motion current;
        private bool started, paused, attackSample, fan, guard, reacting;
        private float punchOffset;
        private MaterialPropertyBlock block;
        private DistanceAnimation simulation;
        internal void SetSimulation(DistanceAnimation value) => simulation = value;
        public Transform RightHand => rightHand;
        internal Transform Bone(HumanBodyBones bone) => animator != null && animator.isHuman ? animator.GetBoneTransform(bone) : null;
        public GameObject Root => poseSpace != null ? poseSpace.gameObject : gameObject;
        public bool HasRagdoll => ragdoll != null;
        public bool IsReacting => reacting;
        public bool IsRagdollActive => ragdoll != null && ragdoll.IsActive;
        public Vector3 RagdollVelocity => ragdoll != null ? ragdoll.Velocity : Vector3.zero;
        public void ConfigureRagdoll(CharacterRagdoll physics) => ragdoll = physics;
        public void BeginRagdoll(Component owner, Rigidbody body)
        {
            simulation?.WakeForInteraction();
            if (ragdoll != null) ragdoll.Begin(owner, body);
        }
        public void SyncRagdollRoot() { if (ragdoll != null) ragdoll.SyncOwner(); }
        public void ThrowRagdoll(Vector3 velocity) { if (ragdoll != null) ragdoll.Throw(velocity); }
        public void EndRagdoll(bool immediate = false)
        {
            if (ragdoll != null) ragdoll.End(immediate);
            started = false;
            simulation?.RefreshAnimationSuspension();
        }

        public void Configure(Animator controller, Renderer[] body, Renderer[] head, Transform hand, float actorHeight, Transform feetSpace)
        { animator = controller; bodyParts = body; headParts = head; rightHand = hand; height = actorHeight; poseSpace = feetSpace; }

        private void OnEnable() { started = false; attackSample = false; }
        public void SetFan(bool value) => fan = value;
        public void SetReaction(bool value) => reacting = value;
        public void SetPaused(bool value)
        {
            paused = value;
            if (animator != null) animator.speed = paused || attackSample ? 0f : 1f;
        }

        public void SetMotion(Motion motion, float playback = 1f)
        {
            if (simulation != null && !simulation.AnimateThisFrame) return;
            if (animator == null || !animator.enabled || animator.runtimeAnimatorController == null) return;
            attackSample = false;
            animator.speed = paused ? 0f : playback;
            if (started && current == motion) return;
            current = motion;
            if (!started) animator.Play(States[(int)motion], 0, 0f);
            else animator.CrossFadeInFixedTime(States[(int)motion], 0.12f, 0);
            started = true;
        }

        public void SetLocomotion(float speed, bool dance = false)
        {
            var motion = speed > 2.5f ? Motion.Run : speed > 0.08f ? Motion.Walk : dance ? Motion.Dance : Motion.Idle;
            float rate = motion == Motion.Walk ? Mathf.Clamp(speed / 1.4f, 0.65f, 1.6f)
                : motion == Motion.Run ? Mathf.Clamp(speed / 5.6f, 0.75f, 1.6f) : 1f;
            SetMotion(motion, rate);
        }

        // Sampling the visual attack makes its extension coincide with the owner's existing strike phase.
        public void SetAttackProgress(float progress)
        {
            simulation?.WakeForInteraction();
            if (animator == null || !animator.enabled || animator.runtimeAnimatorController == null || paused) return;
            current = Motion.Punch; started = true; attackSample = true;
            animator.speed = 0f;
            animator.Play(States[(int)Motion.Punch], 0, Mathf.Clamp01(progress));
        }

        public void SetFightPose(bool raised, float extension) { guard = raised; punchOffset = extension; }
        private void OnAnimatorIK(int layer)
        {
            if (simulation != null && !simulation.FullRate) return;
            if (animator == null || !animator.isHuman) return;
            float scale = height / 1.8f;
            var space = poseSpace;
            if (space == null) return;
            GroundFoot(AvatarIKGoal.LeftFoot, animator.leftFeetBottomHeight, space);
            GroundFoot(AvatarIKGoal.RightFoot, animator.rightFeetBottomHeight, space);
            SetHand(AvatarIKGoal.LeftHand, guard && !reacting, new Vector3(-0.25f, 1.16f, 0.28f) * scale, space);
            SetHand(AvatarIKGoal.RightHand, (guard || fan) && !reacting,
                (guard ? new Vector3(0.25f, 1.16f, 0.28f + punchOffset) : new Vector3(0.36f, 1.42f, 0.1f)) * scale, space);
        }

        private void SetHand(AvatarIKGoal hand, bool raised, Vector3 local, Transform space)
        {
            animator.SetIKPositionWeight(hand, raised ? 1f : 0f);
            if (raised) animator.SetIKPosition(hand, space.TransformPoint(local));
        }

        private void GroundFoot(AvatarIKGoal foot, float bottomHeight, Transform space)
        {
            var point = animator.GetIKPosition(foot);
            float floor = space.position.y + bottomHeight;
            bool below = !reacting && point.y < floor;
            animator.SetIKPositionWeight(foot, below ? 1f : 0f);
            animator.SetIKRotationWeight(foot, below ? 1f : 0f);
            if (!below) return;
            point.y = floor;
            animator.SetIKPosition(foot, point);
            animator.SetIKRotation(foot, Quaternion.LookRotation(space.forward, space.up));
        }

        public void SetAnger(bool on, Color body, Color head, float amount)
        { Tint(bodyParts, on, body, amount); Tint(headParts, on, head, amount); }
        private void Tint(Renderer[] parts, bool on, Color colour, float amount)
        {
            if (parts == null) return;
            block ??= new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                if (part == null) continue;
                var material = part.sharedMaterial;
                var original = material != null && material.HasProperty(BaseColor) ? material.GetColor(BaseColor) : Color.white;
                part.GetPropertyBlock(block);
                block.SetColor(BaseColor, on ? Color.Lerp(original, colour, amount) : original);
                part.SetPropertyBlock(block);
            }
        }
    }
}
