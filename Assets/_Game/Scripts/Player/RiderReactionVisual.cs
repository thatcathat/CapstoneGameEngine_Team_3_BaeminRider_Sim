using UnityEngine;

namespace DeliveryRider
{
    // Shared accident orientation; model-backed riders supply their own get-up pose.
    [DefaultExecutionOrder(100)]
    public sealed class RiderReactionVisual : MonoBehaviour
    {
        [SerializeField] private RiderMotor motor;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private bool animatedGetUp;
        [SerializeField] private Vector2 flightSpinRange = new Vector2(180f, 540f);
        [SerializeField, Min(0.01f)] private float poseSmoothTime = 0.12f;
        [SerializeField, Min(0f)] private float groundVisualClearance = 0.02f;
        private Vector3 restPosition, restScale;
        private Bounds capsuleMeshBounds;
        private Quaternion restRotation;
        private float spin, hitUntil, getUpStarted;
        private Quaternion getUpRotation;
        private bool ready, attemptedRig;
        private Animator riderAnimator;
        private Rigidbody riderBody;
        private CharacterRagdoll riderRig;
        private Vector3 uprightHipsOffset, guidedOffset, impactHeading;
        private Quaternion uprightHipsRotation;
        private float rollAngle, rigAge;
        public bool GetUpOnBack { get; private set; }

        private void Awake()
        {
            if (visualRoot == null || motor == null) { enabled = false; return; }
            restPosition = visualRoot.localPosition;
            restRotation = visualRoot.localRotation;
            restScale = visualRoot.localScale;
            var mesh = visualRoot.GetComponent<MeshFilter>();
            capsuleMeshBounds = mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.bounds : new Bounds(Vector3.zero, new Vector3(1f, 2f, 1f));
            if (animatedGetUp)
            {
                riderAnimator = visualRoot.GetComponentInChildren<Animator>();
                riderBody = motor.GetComponent<Rigidbody>();
            }
            ready = true;
        }
        private void OnEnable()
        {
            if (motor == null) return;
            motor.ReactionChanged += OnState;
            motor.ReactionImpulse += OnImpulse;
            motor.SafePositionRestored += Restore;
        }
        private void OnDisable()
        {
            if (motor != null)
            {
                motor.ReactionChanged -= OnState;
                motor.ReactionImpulse -= OnImpulse;
                motor.SafePositionRestored -= Restore;
            }
            Restore();
        }
        private void OnState(RiderReactionState state)
        {
            if (!ready) return;
            if (state == RiderReactionState.GettingUp)
            {
                getUpStarted = Time.time;
                getUpRotation = visualRoot.localRotation;
                var up = motor.IsReactionGrounded ? motor.ReactionGroundNormal : Vector3.up;
                GetUpOnBack = riderRig != null && riderRig.IsActive
                    ? riderRig.VisualOnBack(up) : Vector3.Dot(visualRoot.forward, up) > 0f;
                if (riderRig != null) riderRig.End(false);
                attemptedRig = false;
            }
            if (UsesLimpPose(state)) TryStartRig();
            if (state == RiderReactionState.Normal)
            {
                // Let a completed get-up blend finish; an explicit safe-position restore cancels it.
                if (riderRig != null && riderRig.IsActive) riderRig.End(true);
                ResetRoot();
            }
        }
        private void OnImpulse(Vector3 velocity)
        {
            hitUntil = Time.time + poseSmoothTime;
            var horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (horizontal.sqrMagnitude > .04f) impactHeading = horizontal.normalized;
        }

        private static bool UsesLimpPose(RiderReactionState state)
            => state == RiderReactionState.Airborne || state == RiderReactionState.Rolling || state == RiderReactionState.Sliding;

        private void TryStartRig()
        {
            if (attemptedRig || riderAnimator == null || !riderAnimator.isHuman || riderBody == null) return;
            attemptedRig = true;
            var hips = riderAnimator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips == null) return;
            uprightHipsOffset = guidedOffset = hips.position - riderBody.position;
            uprightHipsRotation = Quaternion.Inverse(motor.transform.rotation) * hips.rotation;
            impactHeading = Vector3.ProjectOnPlane(motor.Velocity, Vector3.up).normalized;
            if (impactHeading.sqrMagnitude < .01f) impactHeading = motor.transform.forward;
            rollAngle = rigAge = 0f;
            if (riderRig == null)
            {
                riderRig = riderAnimator.gameObject.AddComponent<CharacterRagdoll>();
                riderRig.Configure(riderAnimator);
            }
            if (!riderRig.BeginVisual(motor, riderBody)) return;
            visualRoot.localPosition = restPosition;
            visualRoot.localRotation = restRotation;
            visualRoot.localScale = restScale;
        }

        private void FixedUpdate()
        {
            if (!ready || motor.CameraFrozen || riderRig == null || !riderRig.IsActive) return;
            var state = motor.ReactionState;
            if (!UsesLimpPose(state)) return;
            float dt = Time.fixedDeltaTime;
            rigAge += dt;
            var velocity = motor.Velocity;
            var planar = Vector3.ProjectOnPlane(velocity, Vector3.up);
            if (planar.sqrMagnitude > 1f)
                impactHeading = Vector3.Slerp(impactHeading, planar.normalized, 1f - Mathf.Exp(-dt * 7f));
            bool grounded = motor.IsReactionGrounded;
            var up = grounded ? motor.ReactionGroundNormal : Vector3.up;
            var forward = Vector3.ProjectOnPlane(impactHeading, up).normalized;
            if (forward.sqrMagnitude < .01f) forward = motor.transform.forward;
            var facing = Quaternion.LookRotation(forward, up);
            float rollSpeed = Mathf.Clamp(planar.magnitude * 31f, 0f, 290f);
            if (state == RiderReactionState.Airborne) rollSpeed = Mathf.Max(85f, rollSpeed);
            if (state == RiderReactionState.Sliding) rollSpeed = 0f;
            // Keep momentum at the first contact, then let the body settle on the closest side.
            rollAngle += dt * rollSpeed;
            if (state == RiderReactionState.Rolling && rollSpeed < 52f)
            {
                float rest = 90f + 180f * Mathf.Round((rollAngle - 90f) / 180f);
                rollAngle = Mathf.MoveTowardsAngle(rollAngle, rest, dt * 180f);
            }
            float pitch = state == RiderReactionState.Sliding ? -78f : rollAngle;
            var target = facing * Quaternion.Euler(pitch, 0f, Mathf.Lerp(14f, 3f, Mathf.Clamp01(rigAge * 2f)))
                * uprightHipsRotation;
            float engage = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rigAge / .16f));
            target = Quaternion.Slerp(motor.transform.rotation * uprightHipsRotation, target, engage);
            Vector3 position = riderBody.position + uprightHipsOffset;
            if (grounded)
            {
                float height = Mathf.Clamp(uprightHipsOffset.magnitude * .42f, .22f, .40f);
                position += up * (height - Vector3.Dot(position - motor.ReactionGroundPoint, up));
            }
            guidedOffset = Vector3.Lerp(guidedOffset, position - riderBody.position, 1f - Mathf.Exp(-dt * 13f));
            riderRig.GuideVisual(riderBody.position + guidedOffset, target, velocity, grounded, motor.ReactionGroundPoint, up);
        }
        private void Restore()
        {
            if (riderRig != null) riderRig.End(true);
            ResetRoot();
        }

        private void ResetRoot()
        {
            if (!ready || visualRoot == null) return;
            attemptedRig = false;
            visualRoot.localPosition = restPosition;
            visualRoot.localRotation = restRotation;
            visualRoot.localScale = restScale;
            spin = hitUntil = 0f;
        }
        private void LateUpdate()
        {
            if (!ready || motor.CameraFrozen || Time.deltaTime <= 0f) return;
            var state = motor.ReactionState;
            if (UsesLimpPose(state))
            {
                TryStartRig();
                if (riderRig != null && riderRig.IsActive) return;
            }
            Quaternion pose = restRotation;
            var horizontal = Vector3.ProjectOnPlane(motor.Velocity, Vector3.up);
            var forward = horizontal.sqrMagnitude > 0.01f ? horizontal.normalized : motor.transform.forward;
            var worldFacing = Quaternion.LookRotation(forward);
            var localFacing = Quaternion.Inverse(motor.transform.rotation) * worldFacing;
            switch (state)
            {
                case RiderReactionState.Airborne:
                    spin += Mathf.Lerp(flightSpinRange.x, flightSpinRange.y, Mathf.Clamp01(motor.Velocity.magnitude / 25f)) * Time.deltaTime;
                    pose = localFacing * Quaternion.Euler(spin % 360f, 0f, Mathf.Sin(Time.time * 9f) * 18f) * restRotation;
                    break;
                case RiderReactionState.Sliding:
                    pose = localFacing * Quaternion.Euler(-65f, 0f, Mathf.Sin(Time.time * 13f) * 12f) * restRotation;
                    break;
                case RiderReactionState.Rolling:
                    spin += horizontal.magnitude * 90f * Time.deltaTime;
                    pose = localFacing * Quaternion.Euler(horizontal.magnitude > 1.5f ? spin % 360f : 90f, 0f, 10f) * restRotation;
                    break;
                case RiderReactionState.GettingUp:
                    pose = animatedGetUp ? restRotation : Quaternion.Slerp(getUpRotation, restRotation, Mathf.Clamp01((Time.time - getUpStarted) / motor.GetUpDuration));
                    break;
            }
            if (motor.IsMonkeyCarried) pose = Quaternion.Euler(0f, 0f, 65f) * restRotation;
            if (motor.IsDinosaurCarried) pose = Quaternion.Euler(0f, 0f, 110f) * restRotation;
            if (motor.IsUfoCarried) pose = Quaternion.Euler(12f + Mathf.Sin(Time.time * 9f) * 7f, 0f, Mathf.Sin(Time.time * 6f) * 12f) * restRotation;
            visualRoot.localRotation = state == RiderReactionState.GettingUp ? pose
                : Quaternion.Slerp(visualRoot.localRotation, pose, 1f - Mathf.Exp(-Time.deltaTime / poseSmoothTime));
            float squash = state != RiderReactionState.Normal && Time.time < hitUntil ? 0.85f : 1f;
            visualRoot.localScale = Vector3.Scale(restScale, new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash)));
            AlignCapsuleWithGround(state);
        }

        private void AlignCapsuleWithGround(RiderReactionState state)
        {
            var position = restPosition;
            if (motor.IsMonkeyCarried) position += Vector3.up * 0.35f;
            if (motor.IsReactionGrounded && (state == RiderReactionState.Rolling || state == RiderReactionState.GettingUp
                || state == RiderReactionState.Sliding))
            {
                var normal = motor.ReactionGroundNormal;
                var extents = Vector3.Scale(capsuleMeshBounds.extents, visualRoot.lossyScale);
                float radius = Mathf.Max(Mathf.Abs(extents.x), Mathf.Abs(extents.z));
                float middle = Mathf.Max(0f, Mathf.Abs(extents.y) - radius);
                float reach = radius + middle * Mathf.Abs(Vector3.Dot(visualRoot.up, normal));
                var centre = visualRoot.parent.TransformPoint(restPosition)
                    + visualRoot.TransformVector(capsuleMeshBounds.center);
                float offset = reach + groundVisualClearance - Vector3.Dot(centre - motor.ReactionGroundPoint, normal);
                position += visualRoot.parent.InverseTransformVector(normal * offset);
            }
            visualRoot.localPosition = state == RiderReactionState.GettingUp ? position
                : Vector3.Lerp(visualRoot.localPosition, position, 1f - Mathf.Exp(-Time.deltaTime / poseSmoothTime));
        }
    }
}
