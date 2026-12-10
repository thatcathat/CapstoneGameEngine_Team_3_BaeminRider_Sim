using UnityEngine;

namespace DeliveryRider
{
    // The imported rig has only a run clip. Apply the bite/shake on its head and a jaw bone added by the installer.
    [DefaultExecutionOrder(100)]
    public sealed class DinosaurModelVisual : MonoBehaviour
    {
        [System.Serializable]
        public struct Volume
        {
            public Transform start, end;
            public Vector3 localStart, localEnd;
            public Vector3 startOffset, endOffset;
            public float radius;
        }
        [SerializeField] private Animator animator;
        [SerializeField] private Transform head, jaw, mouth;
        [SerializeField, HideInInspector] private float authoredHeight = 6.5f;
        [SerializeField, HideInInspector] private float clearanceRadius = 3.2f;
        [SerializeField] private Volume[] volumes = System.Array.Empty<Volume>();
        private bool running, started;
        private float headPitch, headYaw, jawAngle;
        private Quaternion animationHead;
        private bool posed, roared;
        private float roar;
        private Quaternion plainHead, plainJaw;
        public Transform Mouth => mouth;
        public float AuthoredHeight => authoredHeight;
        public float ClearanceRadius => clearanceRadius;
        public int VolumeCount => volumes.Length;
        public void ConfigureVolumes(Volume[] value) => volumes = value;
        public void Capsule(int index, Vector3 position, Quaternion rotation, float scale, out Vector3 a, out Vector3 b, out float radius)
        {
            var volume = volumes[index];
            a = position + rotation * (volume.localStart * scale);
            b = position + rotation * (volume.localEnd * scale);
            radius = volume.radius * scale;
        }
        public void LiveCapsule(int index, out Vector3 a, out Vector3 b, out float radius)
        {
            var volume = volumes[index];
            a = volume.start != null ? volume.start.TransformPoint(volume.startOffset) : transform.TransformPoint(volume.localStart);
            b = volume.end != null ? volume.end.TransformPoint(volume.endOffset) : transform.TransformPoint(volume.localEnd);
            radius = volume.radius * transform.lossyScale.x;
        }
        public void Configure(Animator animation, Transform neck, Transform chin, Transform anchor, float height, float width)
        { animator = animation; head = neck; jaw = chin; mouth = anchor; authoredHeight = height; clearanceRadius = width * 0.5f + 0.4f; }
        private void Awake()
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.updateWhenOffscreen = true;
                var bounds = skin.localBounds;
                // Include the distant bent position in CPU culling; the actual geometry still uses Curved Lit.
                bounds.Encapsulate(bounds.center + skin.transform.InverseTransformVector(Vector3.down * 100f));
                skin.localBounds = bounds;
            }
        }
        public void Pose(bool moving, float pitch, float yaw, float opening)
        {
            if (!started || running != moving)
            {
                animator.Play(moving ? "Base Layer.Move" : "Base Layer.Idle", 0, 0f);
                running = moving; started = true;
            }
            headPitch = pitch; headYaw = yaw; jawAngle = opening;
        }
        // A roar is only for the eyes: Mouth and the body volumes hang on these bones, so the event puts the plain pose
        // back with EndRoar before it measures anything.
        public void ShowRoar(float amount) => roar = amount;
        public void EndRoar()
        {
            if (!roared) return;
            roared = false;
            head.localRotation = plainHead;
            jaw.localRotation = plainJaw;
        }
        public void SetTravelSpeed(float speed, float runSpeed)
        { if (animator != null) animator.speed = Mathf.Clamp(speed / Mathf.Max(0.1f, runSpeed), 0f, 1.5f); }
        private void Update() { if (posed && head != null) head.localRotation = animationHead; }
        private void LateUpdate()
        {
            if (head == null || jaw == null) return;
            animationHead = head.localRotation; posed = true;
            head.rotation = Quaternion.AngleAxis(headYaw, Vector3.up) * Quaternion.AngleAxis(headPitch, transform.right) * head.rotation;
            jaw.rotation = Quaternion.AngleAxis(jawAngle, transform.right) * head.rotation;
            roared = roar > 0f;
            if (!roared) return;
            plainHead = head.localRotation;
            plainJaw = jaw.localRotation;
            head.rotation = Quaternion.AngleAxis(-22f * roar, transform.right) * head.rotation;
            jaw.rotation = Quaternion.AngleAxis(38f * roar, transform.right) * head.rotation;
        }
    }
}
