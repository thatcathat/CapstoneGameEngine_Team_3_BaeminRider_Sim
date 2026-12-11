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
        private double previousPhysicsTime;
        private float sampledSpeed;
        private float? movementSpeed;
        private bool started, moving, forced, forcedMoving;
        private DistanceAnimation simulation;
        internal void SetSimulation(DistanceAnimation value) => simulation = value;

        public void Configure(Animator controller, Transform adjustment, Vector3 idle, Vector3 move, float speed, float duration)
        { animator = controller; alignment = adjustment; idlePosition = idle; movingPosition = move; referenceSpeed = speed; motionSeconds = duration; }
        public void SetMoving(bool value) { forced = true; forcedMoving = value; }
        public void SetAlwaysMoving(bool value) => alwaysMoving = value;
        public void UseAutomaticMovement() => forced = false;
        internal void SetMovementSpeed(float speed) => movementSpeed = speed;
        public void SetPhase(float value) => phaseOffset = Mathf.Repeat(value, 1f);
        private void OnEnable()
        {
            motionRoot = transform.parent;
            ResetMotionSample(MotionPosition, Time.fixedTimeAsDouble);
            started = false;
        }

        private Vector3 MotionPosition => motionRoot != null ? motionRoot.position : transform.position;

        private void ResetMotionSample(Vector3 position, double physicsTime)
        {
            previous = position;
            previousPhysicsTime = physicsTime;
            sampledSpeed = 0f;
        }

        private void Update()
        {
            if (animator == null || alignment == null) return;
            if (simulation != null && !simulation.AnimateThisFrame) return;
            TickVisual(simulation != null ? simulation.VisualDelta : Time.deltaTime, Time.fixedTimeAsDouble);
        }

        private void TickVisual(float dt, double physicsTime)
        {
            var position = MotionPosition;
            if (dt <= 0f)
            {
                ResetMotionSample(position, physicsTime);
                animator.speed = 0f;
                return;
            }

            // Keep the last speed between physics ticks. A render frame without a
            // physics tick is not a new zero-speed sample.
            double elapsed = physicsTime - previousPhysicsTime;
            float distance = Vector3.ProjectOnPlane(position - previous, Vector3.up).magnitude;
            if (elapsed > 0d || distance > 0f)
            {
                // A bird can be enabled and moved within the same physics tick.
                sampledSpeed = distance / Mathf.Max(Time.fixedDeltaTime, (float)elapsed);
                previous = position;
                previousPhysicsTime = physicsTime;
            }
            float speed = movementSpeed ?? sampledSpeed;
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
