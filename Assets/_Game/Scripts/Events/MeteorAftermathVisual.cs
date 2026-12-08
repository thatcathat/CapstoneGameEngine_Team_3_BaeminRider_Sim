using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // C of design doc 8.9: the thin smoke and the embers left after a strike. The smoke fades out after about twelve
    // seconds and nothing stays for the rest of the day. Like the other meteor visuals, everything is made at runtime.
    public sealed class MeteorAftermathVisual : MonoBehaviour
    {
        // Included in every build through Graphics Settings. The URP particle shader is only a fallback, as in B.
        private const string SmokeShader = "Sprites/Default";
        private const string FallbackSmokeShader = "Universal Render Pipeline/Particles/Unlit";
        private const int TextureSize = 32;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
        private static readonly Color SmokeBrown = new Color(0.44f, 0.41f, 0.37f, 1f);
        private static readonly Color EmberOrange = new Color(1f, 0.5f, 0.12f, 1f);
        private static readonly Color EmberRed = new Color(0.9f, 0.2f, 0.05f, 1f);

        private MeteorStrikeSettings settings;
        private Material particleMaterial;
        private Texture2D particleTexture;
        private ParticleSystem smoke;
        private ParticleSystem embers;

        public void Begin(Vector3 siteCentre, MeteorStrikeSettings aftermathSettings)
        {
            settings = aftermathSettings;
            transform.position = siteCentre;
            BuildMaterial();
            float ground = GroundY(new Vector2(siteCentre.x, siteCentre.z), siteCentre.y);
            BuildSmoke(new Vector3(siteCentre.x, ground + 0.4f, siteCentre.z));
            BuildEmbers(new Vector3(siteCentre.x, ground + 0.6f, siteCentre.z));
            Destroy(gameObject, settings.ImpactSmokeSeconds + 0.5f);
        }

        private void BuildMaterial()
        {
            var shader = Shader.Find(SmokeShader);
            if (shader == null) shader = Shader.Find(FallbackSmokeShader);
            if (shader == null) return;
            particleTexture = BuildSoftTexture();
            particleMaterial = new Material(shader) { hideFlags = HideFlags.DontSave, name = "MeteorAftermath" };
            if (particleMaterial.HasProperty(BaseColor)) particleMaterial.SetColor(BaseColor, Color.white);
            else if (particleMaterial.HasProperty(ColorId)) particleMaterial.SetColor(ColorId, Color.white);
            if (particleMaterial.HasProperty(BaseMap)) particleMaterial.SetTexture(BaseMap, particleTexture);
            if (particleMaterial.HasProperty(MainTexture)) particleMaterial.SetTexture(MainTexture, particleTexture);
        }

        private void BuildSmoke(Vector3 at)
        {
            smoke = BuildSystem("MeteorSmoke", at);
            var main = smoke.main;
            // Emission plus the longest puff ends as the object's life does, so the smoke never cuts off mid-puff.
            main.duration = Mathf.Max(1f, settings.ImpactSmokeSeconds * 0.55f);
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = Mathf.Max(20, settings.ImpactSmokeParticles * 2);
            main.startLifetime = new ParticleSystem.MinMaxCurve(
                Mathf.Max(2f, settings.ImpactSmokeSeconds * 0.3f),
                Mathf.Max(3f, settings.ImpactSmokeSeconds * 0.45f));
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.4f, 4.6f);
            main.startColor = SmokeBrown;
            main.gravityModifier = -0.02f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var emission = smoke.emission;
            emission.rateOverTime = settings.ImpactSmokeParticles / Mathf.Max(1f, main.duration);
            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            float width = Mathf.Max(2f, settings.CraterRadius * 1.4f);
            shape.scale = new Vector3(width, 0.5f, width);
            var size = smoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.5f, 1.1f), new Keyframe(1f, 1.7f)));
            // Thin from the start, thickest in the first half and gone by the end; the object's life matches.
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(SmokeBrown, 0f), new GradientColorKey(SmokeBrown, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.28f, 0.2f), new GradientAlphaKey(0.16f, 0.65f), new GradientAlphaKey(0f, 1f) });
            var color = smoke.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            smoke.Play();
        }

        private void BuildEmbers(Vector3 at)
        {
            embers = BuildSystem("MeteorEmbers", at);
            var main = embers.main;
            main.duration = 0.1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = Mathf.Max(1, settings.ImpactEmberParticles);
            main.startLifetime = new ParticleSystem.MinMaxCurve(settings.ImpactEmberSeconds * 0.6f, settings.ImpactEmberSeconds);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.17f);
            main.startColor = EmberOrange;
            main.gravityModifier = 0.6f;
            var shape = embers.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(1f, settings.CraterRadius * 0.6f);
            var size = embers.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)));
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(EmberOrange, 0f), new GradientColorKey(EmberRed, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            var color = embers.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            var emission = embers.emission;
            emission.enabled = false;
            embers.Play();
            embers.Emit(settings.ImpactEmberParticles);
        }

        private ParticleSystem BuildSystem(string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            if (particleMaterial != null) renderer.sharedMaterial = particleMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            // Move the whole local-space effect with the curved world, including puffs already emitted.
            go.AddComponent<CurvedWorldFollower>();
            return system;
        }

        private float GroundY(Vector2 point, float fallback)
        {
            if (settings == null) return fallback;
            var origin = new Vector3(point.x, 200f, point.y);
            float best = float.PositiveInfinity;
            float y = fallback;
            // Ignore cars and other moving bodies, as the impact ring and dust do.
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 400f, settings.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance >= best) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return y;
        }

        // A soft round puff, shared by the smoke and the embers.
        private static Texture2D BuildSoftTexture()
        {
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
            {
                name = "MeteorAftermathPuff",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[TextureSize * TextureSize];
            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float dx = (x + 0.5f) / TextureSize * 2f - 1f;
                    float dy = (y + 0.5f) / TextureSize * 2f - 1f;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    alpha *= alpha;
                    pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            if (particleMaterial != null) Destroy(particleMaterial);
            if (particleTexture != null) Destroy(particleTexture);
        }
    }
}
