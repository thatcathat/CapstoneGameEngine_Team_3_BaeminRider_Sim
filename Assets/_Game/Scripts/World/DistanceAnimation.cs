using UnityEngine;

namespace DeliveryRider
{
    // Native animation culls only when distant AND offscreen. Actor scripts and active incidents retain control.
    [DefaultExecutionOrder(-150)]
    public sealed class DistanceAnimation : MonoBehaviour
    {
        private DeliverySession session;
        private Animator[] animators;
        private AnimatorCullingMode[] originalModes;
        private ISimulationPriority priority;
        private MonoBehaviour priorityOwner;
        private SimulationUpdateGate gate;
        internal bool FullRate { get; private set; } = true;
        internal bool AnimateThisFrame { get; private set; } = true;
        internal float VisualDelta { get; private set; }

        internal static void Configure(GameObject root, DeliverySession session)
        {
            var animators = root.GetComponentsInChildren<Animator>(true);
            if (animators.Length == 0) return;
            var component = root.GetComponent<DistanceAnimation>() ?? root.AddComponent<DistanceAnimation>();
            component.Restore();
            component.session = session;
            component.animators = animators;
            component.originalModes = new AnimatorCullingMode[animators.Length];
            for (int i = 0; i < animators.Length; i++) component.originalModes[i] = animators[i].cullingMode;
            foreach (var source in root.GetComponents<MonoBehaviour>())
                if (source is ISimulationPriority priority)
                { component.priority = priority; component.priorityOwner = source; break; }
            foreach (var model in root.GetComponentsInChildren<AnimalModelVisual>(true)) model.SetSimulation(component);
            foreach (var model in root.GetComponentsInChildren<CharacterModelVisual>(true)) model.SetSimulation(component);
            foreach (var model in root.GetComponentsInChildren<MonkeyModelVisual>(true)) model.SetSimulation(component);
        }

        private void Update()
        {
            bool critical = priorityOwner != null && priority.RequiresFullSimulation;
            FullRate = gate.IsNear(session, transform.position) || critical;
            AnimateThisFrame = gate.VisualStep(session, transform.position, critical, out float dt);
            VisualDelta = dt;
            if (animators == null) return;
            for (int i = 0; i < animators.Length; i++)
            {
                var animator = animators[i];
                if (animator == null) continue;
                var mode = FullRate ? originalModes[i] : AnimatorCullingMode.CullCompletely;
                if (animator.cullingMode != mode) animator.cullingMode = mode;
            }
        }

        private void OnDisable() => Restore();
        private void Restore()
        {
            if (animators == null) return;
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null) animators[i].cullingMode = originalModes[i];
        }
    }
}
