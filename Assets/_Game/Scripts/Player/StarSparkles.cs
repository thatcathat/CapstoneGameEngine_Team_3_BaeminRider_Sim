using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The sparkles of 무적 질주 (RiderStarVisual): one world-space particle system under the rider, fed by Emit, drawn
    // with a four-pointed twinkle made here (a pinched star with a soft glow in the middle), white so each particle's
    // own colour shows. They pop up, turn a little and shrink away within about half a second.
    public static class StarSparkles
    {
        private const string ShaderName = "Sprites/Default";
        private const int Capacity = 160, TextureSize = 64;

        public static ParticleSystem Create(Transform parent, out Material material)
        {
            material = null;
            var shader = Shader.Find(ShaderName);
            if (shader == null) return null;
            material = new Material(shader) { name = "Star sparkle", hideFlags = HideFlags.DontSave, mainTexture = Twinkle() };
            var child = new GameObject("StarSparkles");
            child.SetActive(false);
            child.transform.SetParent(parent, false);
            var system = child.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = Capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = 0f;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.2f), new Keyframe(0.15f, 1f), new Keyframe(0.55f, 0.75f), new Keyframe(1f, 0f)));
            var turn = system.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            child.SetActive(true);
            system.Play(false);
            return system;
        }

        public static void Emit(ParticleSystem system, Vector3 at, Vector3 velocity, float size, Color color)
        {
            if (!system.isPlaying) system.Play(false);
            system.Emit(new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startSize = size, startColor = color,
                startLifetime = Random.Range(0.45f, 0.7f), rotation = Random.Range(0f, 90f),
            }, 1);
        }

        // |u|^½ + |v|^½ < 1 is a star with four thin points; a soft round glow sits under its middle.
        private static Texture2D Twinkle()
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "Star sparkle", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
                for (int x = 0; x < TextureSize; x++)
                {
                    float u = (x + 0.5f) / TextureSize * 2f - 1f, v = (y + 0.5f) / TextureSize * 2f - 1f;
                    float star = 1f - Mathf.InverseLerp(0.82f, 1f, Mathf.Sqrt(Mathf.Abs(u)) + Mathf.Sqrt(Mathf.Abs(v)));
                    float glow = Mathf.Exp(-(u * u + v * v) * 9f) * 0.7f;
                    pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(Mathf.Max(star, glow))));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
