using UnityEngine;

namespace DeliveryRider
{
    // Generic animal rigs only control the visible model. The existing hazard owns movement and contact.
    [DefaultExecutionOrder(50)]
    public sealed class AnimalModelVisual : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform alignment;
        [SerializeField, HideInInspector] private Vector3 idlePosition, movingPosition;
        [SerializeField, HideInInspector] private float referenceSpeed = 1f, motionSeconds = 1f, phaseOffset;
        [SerializeField, HideInInspector] private bool alwaysMoving;
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Move = Animator.StringToHash("Base Layer.Move");
        private Transform motionRoot;
        private Vector3 previous;
        private bool started, moving, forced, forcedMoving;
        private DistanceAnimation simulation;
        internal void SetSimulation(DistanceAnimation value) => simulation = value;

        public void Configure(Animator controller, Transform adjustment, Vector3 idle, Vector3 move, float speed, float duration)
        { animator = controller; alignment = adjustment; idlePosition = idle; movingPosition = move; referenceSpeed = speed; motionSeconds = duration; }
        public void SetMoving(bool value) { forced = true; forcedMoving = value; }
        public void SetAlwaysMoving(bool value) => alwaysMoving = value;
        public void UseAutomaticMovement() => forced = false;
        public void SetPhase(float value) => phaseOffset = Mathf.Repeat(value, 1f);
        private void OnEnable()
        {
            motionRoot = transform.parent;
            previous = motionRoot != null ? motionRoot.position : transform.position;
            started = false;
        }
        private void Update()
        {
            if (animator == null || alignment == null) return;
            if (simulation != null && !simulation.AnimateThisFrame) return;
            float dt = simulation != null ? simulation.VisualDelta : Time.deltaTime;
            var position = motionRoot != null ? motionRoot.position : transform.position;
            float speed = Vector3.ProjectOnPlane(position - previous, Vector3.up).magnitude / Mathf.Max(0.001f, dt);
            previous = position;
            if (dt <= 0f) { animator.speed = 0f; return; }
            bool next = alwaysMoving || (forced ? forcedMoving : speed > 0.08f);
            animator.speed = alwaysMoving || forced || !next ? 1f : Mathf.Clamp(speed / Mathf.Max(0.1f, referenceSpeed), 0.5f, 1.8f);
            if (!started || moving != next)
            {
                if (!started) animator.Play(next ? Move : Idle, 0, next ? phaseOffset : 0f);
                else animator.CrossFadeInFixedTime(next ? Move : Idle, 0.12f, 0, next ? phaseOffset * motionSeconds : 0f);
                moving = next; started = true;
            }
            alignment.localPosition = Vector3.Lerp(alignment.localPosition, moving ? movingPosition : idlePosition,
                1f - Mathf.Exp(-20f * dt));
        }
    }
}
