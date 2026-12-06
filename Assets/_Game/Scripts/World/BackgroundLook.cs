using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    [ExecuteAlways]
    public sealed class BackgroundLook : MonoBehaviour
    {
        [SerializeField] private BackgroundLookSettings settings;
        [SerializeField] private Transform dustCenter;
        [SerializeField] private ParticleSystem dust;
        private static BackgroundLook active;
        private static readonly List<BackgroundLook> instances = new List<BackgroundLook>();
        private static readonly int EnabledId = Shader.PropertyToID("_BackgroundLookEnabled");
        private static readonly int LookId = Shader.PropertyToID("_BackgroundLook");
        public static BackgroundLookSettings CurrentSettings => active != null && active.isActiveAndEnabled ? active.settings : null;
        private void OnEnable()
        {
            if (!instances.Contains(this)) instances.Add(this);
            active = this;
            RenderPipelineManager.beginCameraRendering += Apply;
            Apply(default, null);
        }
        private void Apply(ScriptableRenderContext context, Camera camera)
        {
            if (active != this || settings == null) return;
            Shader.SetGlobalFloat(EnabledId, settings.Enabled ? 1f : 0f);
            Shader.SetGlobalVector(LookId, settings.SurfaceLook);
        }
        private void LateUpdate()
        {
            if (!Application.isPlaying || dust == null || settings == null) return;
            if (dustCenter != null) dust.transform.position = dustCenter.position + Vector3.up * 3f;
            var emission = dust.emission;
            if (emission.enabled != settings.SunlitDust) emission.enabled = settings.SunlitDust;
        }
        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Apply;
            instances.Remove(this);
            if (active != this) return;
            active = instances.Count > 0 ? instances[instances.Count - 1] : null;
            if (active != null) active.Apply(default, null);
            else Shader.SetGlobalFloat(EnabledId, 0f);
        }
    }
}
