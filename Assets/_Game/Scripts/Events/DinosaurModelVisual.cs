using UnityEngine;

namespace DeliveryRider
{
    // The imported rig has only a run clip. Apply the bite/shake on its head and a jaw bone added by the installer.
    [DefaultExecutionOrder(100)]
    public sealed class DinosaurModelVisual : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform head, jaw, mouth;
        [SerializeField, HideInInspector] private float authoredHeight = 6.5f;
        [SerializeField, HideInInspector] private float clearanceRadius = 3.2f;
        private bool running, started;
        private float headPitch, headYaw, jawAngle;
        private Quaternion animationHead;
        private bool posed;
        public Transform Mouth => mouth;
        public float AuthoredHeight => authoredHeight;
        public float ClearanceRadius => clearanceRadius;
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
        private void Update() { if (posed && head != null) head.localRotation = animationHead; }
        private void LateUpdate()
        {
            if (head == null || jaw == null) return;
            animationHead = head.localRotation; posed = true;
            head.rotation = Quaternion.AngleAxis(headYaw, Vector3.up) * Quaternion.AngleAxis(headPitch, transform.right) * head.rotation;
            jaw.rotation = Quaternion.AngleAxis(jawAngle, transform.right) * head.rotation;
        }
    }
}
