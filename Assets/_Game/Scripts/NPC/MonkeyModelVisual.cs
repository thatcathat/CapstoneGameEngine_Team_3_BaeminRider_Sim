using UnityEngine;

namespace DeliveryRider
{
    // Authored poses only; MonkeyHazard remains the owner of contact, movement and carrying.
    [DefaultExecutionOrder(50)]
    public sealed class MonkeyModelVisual : MonoBehaviour
    {
        public enum Motion { Idle, Walk, Jump, Carry }
        [SerializeField] private Animator animator;
        [SerializeField] private Transform alignment, hips;
        [SerializeField, HideInInspector] private Vector3[] positions, hipAnchors;
        [SerializeField] private Transform[] feet;
        [SerializeField, HideInInspector] private float[] footLevels;
        private static readonly int[] States = {
            Animator.StringToHash("Base Layer.Idle"), Animator.StringToHash("Base Layer.Walk"),
            Animator.StringToHash("Base Layer.Jump"), Animator.StringToHash("Base Layer.Carry")
        };
        private int current = -1;
        private bool paused;
        private DistanceAnimation simulation;
        internal void SetSimulation(DistanceAnimation value) => simulation = value;
        public void Configure(Animator controller, Transform adjustment, Transform anchor, Vector3[] offsets, Vector3[] targets, Transform[] supports, float[] levels)
        { animator = controller; alignment = adjustment; hips = anchor; positions = offsets; hipAnchors = targets; feet = supports; footLevels = levels; }
        private void OnEnable() => current = -1;
        public void SetPaused(bool value) { paused = value; if (paused && animator != null) animator.speed = 0f; }
        public void SetMotion(Motion motion, float progress = 0f, float rate = 1f)
        {
            if (simulation != null && !simulation.AnimateThisFrame) return;
            if (animator == null || paused) return;
            int next = (int)motion;
            if (motion == Motion.Jump)
            {
                animator.speed = 0f;
                animator.Play(States[next], 0, Mathf.Clamp01(progress));
            }
            else
            {
                animator.speed = rate;
                if (current < 0) animator.Play(States[next], 0, 0f);
                else if (current != next) animator.CrossFadeInFixedTime(States[next], .10f, 0);
            }
            current = next;
        }
        private void LateUpdate()
        {
            if (simulation != null && !simulation.AnimateThisFrame) return;
            if (current < 0 || alignment == null || hips == null || positions == null || hipAnchors == null) return;
            alignment.localPosition = positions[current];
            // Remove exported travel from the visual so it cannot drift away from the hazard root.
            var delta = transform.InverseTransformPoint(hips.position) - hipAnchors[current];
            alignment.localPosition -= new Vector3(delta.x, current == (int)Motion.Jump ? delta.y : 0f, delta.z);
            if (current != (int)Motion.Jump && feet != null && feet.Length == 2 && footLevels != null)
            {
                float floor = Mathf.Min(transform.InverseTransformPoint(feet[0].position).y,
                    transform.InverseTransformPoint(feet[1].position).y);
                alignment.localPosition += Vector3.up * (footLevels[current] - floor);
            }
        }
    }
}
