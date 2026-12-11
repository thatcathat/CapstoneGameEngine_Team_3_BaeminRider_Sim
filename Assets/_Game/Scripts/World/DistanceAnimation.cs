using UnityEngine;

namespace DeliveryRider
{
    // Presentation only. The owners keep route positions, orders and police state alive off screen.
    [DefaultExecutionOrder(-150)]
    public sealed class DistanceAnimation : MonoBehaviour
    {
        private static readonly int FadeId = Shader.PropertyToID("_ActorDistanceFade");
        private DeliverySession session;
        private Animator[] animators;
        private AnimatorCullingMode[] originalModes;
        private ISimulationPriority priority;
        private MonoBehaviour priorityOwner;
        private SimulationUpdateGate gate;
        private Renderer[] renderers;
        private bool[] originalForceOff, resumeAnimators;
        private bool canSuspend, appliedMode, appliedFullRate;
        private float appliedFade;
        private MaterialPropertyBlock fadeBlock;
        internal bool FullRate { get; private set; } = true;
        internal bool AnimateThisFrame { get; private set; } = true;
        internal float VisualDelta { get; private set; }
        internal bool VisualsSuspended { get; private set; }
        internal bool JustWoke { get; private set; }

        internal static DistanceAnimation Configure(GameObject root, DeliverySession session)
        {
            var animators = root.GetComponentsInChildren<Animator>(true);
            bool canSuspend = root.GetComponent<TrafficPedestrian>() != null || root.GetComponent<DeliveryResident>() != null
                || root.GetComponent<TrafficCar>() != null || root.GetComponent<PigeonFlockHazard>() != null;
            if (animators.Length == 0 && !canSuspend) return null;
            var renderers = canSuspend ? root.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            if (animators.Length == 0 && renderers.Length == 0) return null;
            var component = root.GetComponent<DistanceAnimation>() ?? root.AddComponent<DistanceAnimation>();
            component.Restore();
            component.session = session;
            component.animators = animators;
            component.originalModes = new AnimatorCullingMode[animators.Length];
            component.resumeAnimators = new bool[animators.Length];
            for (int i = 0; i < animators.Length; i++) component.originalModes[i] = animators[i].cullingMode;
            component.CacheRenderers(renderers);
            component.canSuspend = canSuspend;
            component.gate = default;
            component.FullRate = component.AnimateThisFrame = true;
            component.priority = null;
            component.priorityOwner = null;
            foreach (var source in root.GetComponents<MonoBehaviour>())
                if (source is ISimulationPriority priority)
                { component.priority = priority; component.priorityOwner = source; break; }
            foreach (var model in root.GetComponentsInChildren<AnimalModelVisual>(true)) model.SetSimulation(component);
            foreach (var model in root.GetComponentsInChildren<CharacterModelVisual>(true)) model.SetSimulation(component);
            foreach (var model in root.GetComponentsInChildren<MonkeyModelVisual>(true)) model.SetSimulation(component);
            return component;
        }

        // Cinematics can copy a distant NPC's native renderer/Animator state without its simulation owner.
        // Reset only distance-owned visibility; retain the copy's costume, tint and disabled accessories.
        internal static void RestoreCopiedVisuals(GameObject copy)
        {
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true))
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.enabled = true;
            }
            var block = new MaterialPropertyBlock();
            foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                renderer.forceRenderingOff = false;
                renderer.GetPropertyBlock(block);
                if (!block.isEmpty)
                {
                    block.SetFloat(FadeId, 0f);
                    renderer.SetPropertyBlock(block);
                }
                // A per-material block overrides the renderer-level block, so reset its coverage too.
                int materials = renderer.sharedMaterials.Length;
                for (int i = 0; i < materials; i++)
                {
                    renderer.GetPropertyBlock(block, i);
                    if (block.isEmpty) continue;
                    block.SetFloat(FadeId, 0f);
                    renderer.SetPropertyBlock(block, i);
                }
            }
        }

        private void Update()
        {
            JustWoke = false;
            bool near = gate.IsNear(session, transform.position);
            bool critical = !canSuspend && priorityOwner != null && priority.RequiresFullSimulation;
            FullRate = near || critical;
            var settings = session != null ? session.DistanceSimulation : null;
            if (canSuspend && settings != null && settings.SuspendHiddenVisuals && !near) SuspendVisuals();
            else WakeVisuals();
            ApplyFade(canSuspend && settings != null ? settings.FadeOut(session.Player, transform.position) : 0f);
            bool step = gate.VisualStep(session, transform.position, critical || JustWoke, out float dt);
            AnimateThisFrame = !VisualsSuspended && step;
            VisualDelta = JustWoke ? Time.deltaTime : dt;
            ApplyAnimationMode();
        }

        private void ApplyAnimationMode()
        {
            if (appliedMode && appliedFullRate == FullRate) return;
            appliedMode = true;
            appliedFullRate = FullRate;
            if (animators == null) return;
            for (int i = 0; i < animators.Length; i++)
            {
                var animator = animators[i];
                if (animator == null) continue;
                var mode = FullRate ? originalModes[i] : AnimatorCullingMode.CullCompletely;
                if (animator.cullingMode != mode) animator.cullingMode = mode;
            }
        }

        private void ApplyFade(float amount)
        {
            if (renderers == null || appliedFade == amount) return;
            appliedFade = amount;
            fadeBlock ??= new MaterialPropertyBlock();
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                // Keep coat tint, anger colour and police lamp emission in the same property block.
                renderer.GetPropertyBlock(fadeBlock);
                if (amount == 0f && fadeBlock.isEmpty) continue;
                fadeBlock.SetFloat(FadeId, amount);
                renderer.SetPropertyBlock(fadeBlock);
            }
        }

        // Ragdoll captures Animator.enabled; briefly restore it before that capture even off screen.
        internal void WakeForInteraction()
        {
            FullRate = AnimateThisFrame = true;
            WakeVisuals();
            ApplyAnimationMode();
        }

        internal void RefreshRenderers()
        {
            WakeVisuals();
            CacheRenderers(GetComponentsInChildren<Renderer>(true));
        }

        // Ending a physical ragdoll can re-enable its Animator after this owner's Update already ran.
        internal void RefreshAnimationSuspension()
        {
            if (!VisualsSuspended || animators == null) return;
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null && animators[i].enabled)
                { resumeAnimators[i] = true; animators[i].enabled = false; }
        }

        private void CacheRenderers(Renderer[] sources)
        {
            renderers = sources;
            originalForceOff = new bool[sources.Length];
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) originalForceOff[i] = sources[i].forceRenderingOff;
            appliedFade = float.NaN;
        }

        private void SuspendVisuals()
        {
            if (VisualsSuspended) return;
            VisualsSuspended = true;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null)
                { originalForceOff[i] = renderers[i].forceRenderingOff; renderers[i].forceRenderingOff = true; }
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null)
                { resumeAnimators[i] = animators[i].enabled; if (resumeAnimators[i]) animators[i].enabled = false; }
        }

        private void WakeVisuals()
        {
            if (!VisualsSuspended) return;
            VisualsSuspended = false;
            JustWoke = true;
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null && resumeAnimators[i])
                {
                    animators[i].enabled = true;
                    var mode = animators[i].cullingMode;
                    animators[i].cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    if (animators[i].gameObject.activeInHierarchy && animators[i].runtimeAnimatorController != null)
                        animators[i].Update(0f);
                    animators[i].cullingMode = mode;
                    resumeAnimators[i] = false;
                }
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].forceRenderingOff = originalForceOff[i];
        }

        private void OnDisable() => Restore();
        private void Restore()
        {
            WakeVisuals();
            ApplyFade(0f);
            appliedMode = false;
            if (animators == null) return;
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null) animators[i].cullingMode = originalModes[i];
        }
    }
}
