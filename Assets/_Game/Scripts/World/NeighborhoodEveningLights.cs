using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Shares DaySky's displayed timeline, including the F1 preview. All material changes use private copies.
    [DefaultExecutionOrder(100)]
    public sealed class NeighborhoodEveningLights : MonoBehaviour
    {
        [Serializable] public struct Surface { public Renderer renderer; public int slot; public int group; }
        [SerializeField] private DaySky daySky;
        [SerializeField] private Material windowMaterial;
        [SerializeField] private Material lampMaterial;
        [SerializeField] private Surface[] windows = Array.Empty<Surface>();
        [SerializeField] private Surface[] lamps = Array.Empty<Surface>();
        [SerializeField] private Light[] streetLights = Array.Empty<Light>();
        [SerializeField] private Renderer[] streetBeams = Array.Empty<Renderer>();
        [SerializeField] private Material beamMaterial;
        [SerializeField, Range(0f, .5f)] private float beamOpacity = .26f;
        [SerializeField, Range(0f, 1f)] private float lightsBegin = .72f;
        [SerializeField, Range(.01f, .3f)] private float fadeDuration = .14f;
        [SerializeField, Range(0f, .08f)] private float windowStagger = .035f;
        [SerializeField] private Color windowWarm = new Color(1f, .70f, .36f);
        [SerializeField] private Color lampWarm = new Color(1f, .83f, .60f);
        [SerializeField, Min(0f)] private float windowEmission = 1.35f;
        [SerializeField, Min(0f)] private float lampEmission = 2.2f;
        [SerializeField, Min(0f)] private float streetIntensity = 2.2f;
        [SerializeField, Min(1)] private int nearbyLightLimit = 8;
        [SerializeField, Min(1f)] private float lightDistance = 32f;
        private static readonly int WindowNightMask = Shader.PropertyToID("_WindowNightMask");
        private static readonly int WindowTiming = Shader.PropertyToID("_WindowNightTiming");
        private static readonly int WindowWarm = Shader.PropertyToID("_WindowNightWarm");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BeamColor = Shader.PropertyToID("_BeamColor");
        private static readonly int BeamDistance = Shader.PropertyToID("_MaxDistance");
        private readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
        private Material[] windowCopies;
        private Material lampCopy, beamCopy;
        private Camera viewer;
        private bool[] chosen;
        private float shown = float.NaN, nextLightUpdate;

        private void Awake()
        {
            if (daySky == null) daySky = FindFirstObjectByType<DaySky>();
            viewer = Camera.main;
            if (daySky == null) { Debug.LogError("Neighborhood lighting needs DaySky.", this); enabled = false; }
        }
        private void OnEnable() { if (Application.isPlaying) Initialize(); }
        private void OnDisable() => Restore();
        private void OnDestroy() => Restore();
        private bool Initialize()
        {
            if (windowCopies != null) return true;
            if (windowMaterial == null || lampMaterial == null) return false;
            windowCopies = new Material[4];
            for (int i = 0; i < 4; i++)
            {
                windowCopies[i] = new Material(windowMaterial) { name = "Evening Windows " + i, hideFlags = HideFlags.HideAndDontSave };
                windowCopies[i].EnableKeyword("_EMISSION");
            }
            lampCopy = new Material(lampMaterial) { name = "Evening Lamps", hideFlags = HideFlags.HideAndDontSave };
            lampCopy.EnableKeyword("_EMISSION");
            if (beamMaterial != null && beamOpacity > .001f)
            {
                beamCopy = new Material(beamMaterial) { name = "Evening Lamp Beams", hideFlags = HideFlags.HideAndDontSave };
                beamCopy.SetFloat(BeamDistance, lightDistance);
                foreach (var beam in streetBeams) Bind(new Surface { renderer = beam, slot = 0 }, beamCopy);
            }
            chosen = new bool[streetLights.Length];
            foreach (var surface in windows)
            {
                if (surface.renderer == null) continue;
                var materials = surface.renderer.sharedMaterials;
                if (surface.slot >= 0 && surface.slot < materials.Length && materials[surface.slot] != null && materials[surface.slot].HasProperty(WindowNightMask)) continue;
                Bind(surface, windowCopies[Mathf.Clamp(surface.group, 0, 3)]);
            }
            foreach (var surface in lamps) Bind(surface, lampCopy);
            shown = float.NaN;
            return true;
        }
        private void Bind(Surface surface, Material material)
        {
            if (surface.renderer == null) return;
            var materials = surface.renderer.sharedMaterials;
            if (surface.slot < 0 || surface.slot >= materials.Length) return;
            if (!originals.ContainsKey(surface.renderer)) originals.Add(surface.renderer, materials);
            materials = (Material[])materials.Clone();
            materials[surface.slot] = material;
            surface.renderer.sharedMaterials = materials;
        }
        private float Blend(float timeline, int group) => Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(lightsBegin + group * windowStagger, lightsBegin + group * windowStagger + fadeDuration, timeline));
        private void LateUpdate()
        {
            if (daySky == null || !Initialize()) return;
            float timeline = daySky.ShownTimeline;
            if (float.IsNaN(shown) || Mathf.Abs(timeline - shown) > .001f) ApplyMaterials(timeline);
            if (Time.unscaledTime >= nextLightUpdate)
            {
                UpdateNearbyLights(timeline, viewer != null ? viewer.transform.position : transform.position);
                nextLightUpdate = Time.unscaledTime + .25f;
            }
        }
        private void ApplyMaterials(float timeline)
        {
            Shader.SetGlobalVector(WindowTiming, new Vector4(timeline, lightsBegin, fadeDuration, windowStagger));
            Shader.SetGlobalColor(WindowWarm, new Color(windowWarm.r, windowWarm.g, windowWarm.b, windowEmission));
            for (int i = 0; i < 4; i++)
            {
                float blend = Blend(timeline, i);
                windowCopies[i].SetColor(BaseColor, Color.Lerp(windowMaterial.GetColor(BaseColor), windowWarm * .65f, blend));
                windowCopies[i].SetColor(EmissionColor, windowWarm * (windowEmission * blend));
            }
            float lampsOn = Blend(timeline, 0);
            lampCopy.SetColor(BaseColor, Color.Lerp(lampMaterial.GetColor(BaseColor), lampWarm, lampsOn));
            lampCopy.SetColor(EmissionColor, lampWarm * (lampEmission * lampsOn));
            if (beamCopy != null) beamCopy.SetColor(BeamColor, new Color(lampWarm.r, lampWarm.g, lampWarm.b, beamOpacity * lampsOn));
            shown = timeline;
        }
        private void UpdateNearbyLights(float timeline, Vector3 viewPosition)
        {
            Array.Clear(chosen, 0, chosen.Length);
            float brightness = Blend(timeline, 0);
            if (brightness > .01f)
                for (int rank = 0; rank < nearbyLightLimit; rank++)
                {
                    int best = -1; float distance = lightDistance * lightDistance;
                    for (int i = 0; i < streetLights.Length; i++)
                    {
                        if (chosen[i] || streetLights[i] == null) continue;
                        float d = (streetLights[i].transform.position - viewPosition).sqrMagnitude;
                        if (d < distance) { best = i; distance = d; }
                    }
                    if (best < 0) break;
                    chosen[best] = true;
                }
            for (int i = 0; i < streetLights.Length; i++) if (streetLights[i] != null)
            {
                streetLights[i].intensity = streetIntensity * brightness;
                streetLights[i].enabled = chosen[i];
            }
            for (int i = 0; i < streetBeams.Length; i++) if (streetBeams[i] != null)
                streetBeams[i].enabled = beamOpacity > .001f && beamCopy != null && i < chosen.Length && chosen[i] && brightness > .01f;
        }
        // Editor previews use the same appearance code without entering Play Mode or changing the clock.
        public void PreviewAt(float timeline, Vector3 viewPosition)
        {
            if (!Initialize()) return;
            ApplyMaterials(timeline);
            UpdateNearbyLights(timeline, viewPosition);
        }
        public void Restore()
        {
            Shader.SetGlobalVector(WindowTiming, Vector4.zero);
            Shader.SetGlobalColor(WindowWarm, Color.clear);
            foreach (var pair in originals) if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            originals.Clear();
            foreach (var light in streetLights) if (light != null) { light.enabled = false; light.intensity = 0f; }
            foreach (var beam in streetBeams) if (beam != null) beam.enabled = false;
            if (windowCopies != null) foreach (var material in windowCopies) Release(material);
            Release(lampCopy);
            Release(beamCopy);
            windowCopies = null; lampCopy = null; beamCopy = null; chosen = null; shown = float.NaN;
        }
        private static void Release(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
    }
}

