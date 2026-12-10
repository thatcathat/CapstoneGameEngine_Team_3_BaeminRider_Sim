using UnityEngine;

namespace DeliveryRider
{
    // Presentation only: movement, colliders, traffic reservations and incident timers keep running.
    [DefaultExecutionOrder(-150)]
    public sealed class DistanceAnimation : MonoBehaviour
    {
        private DeliverySession session;
        private Animator[] animators;
        private AnimatorCullingMode[] originalModes;
        private ISimulationPriority priority;
        private MonoBehaviour priorityOwner;
        private SimulationUpdateGate gate;
        private Renderer[] renderers;
        private bool[] originalForceOff, resumeAnimators;
        private Bounds localBounds;
        private bool canSuspend, appliedMode, appliedFullRate;
        private float nextVisibilityCheck, interactionUntil;
        internal bool FullRate { get; private set; } = true;
        internal bool AnimateThisFrame { get; private set; } = true;
        internal float VisualDelta { get; private set; }
        internal bool VisualsSuspended { get; private set; }
        internal bool JustWoke { get; private set; }

        internal static DistanceAnimation Configure(GameObject root, DeliverySession session)
        {
            var animators = root.GetComponentsInChildren<Animator>(true);
            bool canSuspend = root.GetComponent<TrafficPedestrian>() != null || root.GetComponent<DeliveryResident>() != null
                || root.GetComponent<TrafficCar>() != null;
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
            component.ScheduleVisibilityCheck(session != null ? session.DistanceSimulation.VisibilityInterval : 0.1f);
            return component;
        }

        private void Update()
        {
            JustWoke = false;
            bool critical = priorityOwner != null && priority.RequiresFullSimulation;
            FullRate = gate.IsNear(session, transform.position) || critical;
            var settings = session != null ? session.DistanceSimulation : null;
            if (FullRate || Time.unscaledTime < interactionUntil || settings == null || !settings.SuspendHiddenVisuals)
                WakeVisuals();
            else if (canSuspend && Time.unscaledTime >= nextVisibilityCheck)
            {
                ScheduleVisibilityCheck(settings.VisibilityInterval);
                var offset = settings.PlayerPosition(session.Player) - transform.position;
                float distance = VisualsSuspended ? settings.VisualWakeDistance : settings.VisualSleepDistance;
                bool far = offset.x * offset.x + offset.z * offset.z > distance * distance;
                float margin = settings.HorizonMargin * (VisualsSuspended ? 1f : 2f);
                if (far && CurvedWorld.HiddenBeyondGround(WorldBounds(), distance, margin, settings.GroundClearance))
                    SuspendVisuals();
                else WakeVisuals();
            }
            bool step = gate.VisualStep(session, transform.position, critical || JustWoke, out float dt);
            AnimateThisFrame = !VisualsSuspended && step;
            VisualDelta = dt;
            ApplyAnimationMode();
        }

        private static float Phase(Vector3 position) => Mathf.Repeat(position.x * 0.17f + position.z * 0.31f, 1f);

        private void ScheduleVisibilityCheck(float interval)
        {
            float phase = Phase(transform.position);
            nextVisibilityCheck = (Mathf.Floor(Time.unscaledTime / interval - phase) + 1f + phase) * interval;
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

        // Call before ragdoll captures Animator.enabled, so distance suspension cannot become its restore state.
        internal void WakeForInteraction()
        {
            interactionUntil = Time.unscaledTime + 0.25f;
            FullRate = AnimateThisFrame = true;
            WakeVisuals();
            ApplyAnimationMode();
        }

        internal void RefreshRenderers()
        {
            WakeVisuals();
            CacheRenderers(GetComponentsInChildren<Renderer>(true));
            ScheduleVisibilityCheck(session != null ? session.DistanceSimulation.VisibilityInterval : 0.1f);
        }

        private void CacheRenderers(Renderer[] sources)
        {
            renderers = sources;
            originalForceOff = new bool[sources.Length];
            localBounds = new Bounds(Vector3.up, Vector3.one * 4f);
            var matrix = transform.worldToLocalMatrix;
            foreach (var renderer in sources)
            {
                if (renderer == null) continue;
                var bounds = renderer.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                    localBounds.Encapsulate(matrix.MultiplyPoint3x4(point));
                }
            }
            localBounds.Expand(2f);
        }

        private Bounds WorldBounds()
        {
            var matrix = transform.localToWorldMatrix;
            var e = localBounds.extents;
            var extents = new Vector3(Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y + Mathf.Abs(matrix.m02) * e.z,
                Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y + Mathf.Abs(matrix.m12) * e.z,
                Mathf.Abs(matrix.m20) * e.x + Mathf.Abs(matrix.m21) * e.y + Mathf.Abs(matrix.m22) * e.z);
            return new Bounds(matrix.MultiplyPoint3x4(localBounds.center), extents * 2f);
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
                    // Refresh the frozen pose before rendering or a physics reaction uses its bones.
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
            appliedMode = false;
            if (animators == null) return;
            for (int i = 0; i < animators.Length; i++)
                if (animators[i] != null) animators[i].cullingMode = originalModes[i];
        }
    }
}
