using UnityEngine;

namespace DeliveryRider
{
    // Clone materials only when fading starts; never change the shared animal materials.
    // Restoring the originals also restores opaque depth/shadow rendering when a model is shown again.
    internal sealed class AnimalModelFade
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private readonly Renderer[] renderers;
        private readonly Material[][] originals, transparent;
        private bool fading;
        public AnimalModelFade(Transform root)
        {
            renderers = root.GetComponentsInChildren<Renderer>(true);
            originals = new Material[renderers.Length][];
            transparent = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++) originals[i] = renderers[i].sharedMaterials;
        }
        public void SetOpacity(float alpha)
        {
            if (alpha >= 1f)
            {
                if (fading)
                    for (int i = 0; i < renderers.Length; i++)
                        if (renderers[i] != null) renderers[i].sharedMaterials = originals[i];
                fading = false;
                return;
            }
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (transparent[i] == null)
                {
                    transparent[i] = new Material[originals[i].Length];
                    for (int j = 0; j < originals[i].Length; j++)
                    {
                        if (originals[i][j] == null) continue;
                        var m = new Material(originals[i][j]);
                        m.SetFloat("_Surface", 1f);
                        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                        m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_ZWrite", 0f);
                        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                        m.SetShaderPassEnabled("ShadowCaster", false);
                        transparent[i][j] = m;
                    }
                }
                if (!fading) renderers[i].sharedMaterials = transparent[i];
                for (int j = 0; j < transparent[i].Length; j++)
                {
                    var m = transparent[i][j];
                    if (m == null || !m.HasProperty(BaseColor)) continue;
                    var color = originals[i][j].GetColor(BaseColor);
                    color.a *= alpha;
                    m.SetColor(BaseColor, color);
                }
            }
            fading = true;
        }
        public void Dispose()
        {
            SetOpacity(1f);
            foreach (var materials in transparent)
                if (materials != null)
                    foreach (var material in materials) if (material != null) Object.Destroy(material);
        }
    }
}
