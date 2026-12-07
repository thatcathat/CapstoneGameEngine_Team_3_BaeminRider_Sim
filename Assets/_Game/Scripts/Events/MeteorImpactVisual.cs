using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // B of design doc 8.9: the impact flash, ground shockwave ring and dust at the struck junction. Everything is
    // made at runtime, like the warning visual, and the object removes itself once the dust has cleared.
    public sealed class MeteorImpactVisual : MonoBehaviour
    {
        // Included in every build through Graphics Settings. The URP particle shader is only a fallback because a
        // Shader.Find outside Assets is not guaranteed to survive shader stripping in a player build.
        private const string DustShader = "Sprites/Default";
        private const string FallbackDustShader = "Universal Render Pipeline/Particles/Unlit";
        private const string CurvedLitShader = "DeliveryRider/Curved Lit";
        private const int ShockwaveSegments = 64;
        private const int DustTextureSize = 32;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
        private static readonly Color FlashOrange = new Color(1f, 0.55f, 0.18f, 1f);
        private static readonly Color WaveOrange = new Color(1f, 0.5f, 0.12f, 1f);
        private static readonly Color DustBrown = new Color(0.45f, 0.39f, 0.33f, 0.75f);

        private MeteorStrikeSettings settings;
        private Light flash;
        private LineRenderer shockwave;
        private ParticleSystem dust;
        private Material waveMaterial;
        private Material dustMaterial;
        private Texture2D dustTexture;
        private Vector3 centre;
        private float groundY;
        private float flashLeft;
        private float waveElapsed;
        private float waveSeconds;
        private float dustSeconds;
        private Vector2 dustSize;
        private bool active;

        // Curved world bend support
        private CurvedWorld curvedWorld;
        private void Awake()
        {
            curvedWorld = FindAnyObjectByType<CurvedWorld>();
        }

        public void Begin(Vector3 siteCentre, Vector2[] footprint, MeteorStrikeSettings impactSettings)
        {
            settings = impactSettings;
            centre = siteCentre;
            if (curvedWorld != null) centre = CurvedWorld.Bend(centre);
            groundY = GroundY(new Vector2(centre.x, centre.z), centre.y);
            dustSize = DustSize(footprint);
            BuildFlash();
            BuildShockwave();
            BuildDust();
            active = true;
            float life = Mathf.Max(settings.ImpactShockwaveSeconds, settings.ImpactFlashSeconds);
            life = Mathf.Max(life, dustSeconds) + 0.25f;
            Destroy(gameObject, life);
        }

        private void Update()
        {
            if (!active) return;
            float dt = Time.deltaTime;
            if (flash != null)
            {
                flashLeft = Mathf.Max(0f, flashLeft - dt);
                float t = flashLeft / Mathf.Max(0.01f, settings.ImpactFlashSeconds);
                flash.intensity = settings.ImpactLightIntensity * t * t;
                if (flashLeft <= 0f) flash.enabled = false;
            }
            if (shockwave != null)
            {
                waveElapsed += dt;
                float t = Mathf.Clamp01(waveElapsed / Mathf.Max(0.01f, waveSeconds));
                float eased = 1f - (1f - t) * (1f - t);
                SetShockwaveRadius(Mathf.Lerp(1f, settings.ImpactShockwaveRadius, eased));
                float width = Mathf.Lerp(settings.ImpactShockwaveWidth, 0.02f, t);
                shockwave.startWidth = width;
                shockwave.endWidth = width;
                if (t >= 1f) shockwave.enabled = false;
            }
        }

        private void BuildFlash()
        {
            var go = new GameObject("MeteorFlash");
            go.transform.SetParent(transform, false);
            Vector3 bentCentre = centre;
            if (curvedWorld != null) bentCentre = CurvedWorld.Bend(bentCentre);
            go.transform.position = new Vector3(bentCentre.x, groundY + 2.2f, bentCentre.z);
            flash = go.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = FlashOrange;
            flash.intensity = settings.ImpactLightIntensity;
            flash.range = settings.ImpactLightRange;
            flash.shadows = LightShadows.None;
            flash.renderMode = LightRenderMode.Auto;
            flashLeft = settings.ImpactFlashSeconds;
        }

        private void BuildShockwave()
        {
            var go = new GameObject("MeteorShockwave");
            go.transform.SetParent(transform, false);
            shockwave = go.AddComponent<LineRenderer>();
            waveMaterial = MakeWaveMaterial();
            shockwave.sharedMaterial = waveMaterial;
            shockwave.useWorldSpace = true;
            shockwave.loop = true;
            shockwave.positionCount = ShockwaveSegments;
            shockwave.alignment = LineAlignment.View;
            shockwave.textureMode = LineTextureMode.Stretch;
            shockwave.numCapVertices = 0;
            shockwave.numCornerVertices = 0;
            shockwave.startColor = Color.white;
            shockwave.endColor = Color.white;
            shockwave.shadowCastingMode = ShadowCastingMode.Off;
            shockwave.receiveShadows = false;
            shockwave.startWidth = shockwave.endWidth = settings.ImpactShockwaveWidth;
            waveSeconds = settings.ImpactShockwaveSeconds;
            SetShockwaveRadius(1f);
        }

        private void SetShockwaveRadius(float radius)
        {
            if (shockwave == null) return;
            float y = groundY + 0.12f;
            Vector3 bentCentre = centre;
            if (curvedWorld != null) bentCentre = CurvedWorld.Bend(centre);
            for (int i = 0; i < ShockwaveSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / ShockwaveSegments;
                shockwave.SetPosition(i, new Vector3(bentCentre.x + Mathf.Cos(angle) * radius, y, bentCentre.z + Mathf.Sin(angle) * radius));
            }
        }

        private void BuildDust()
        {
            var go = new GameObject("MeteorDust");
            go.transform.SetParent(transform, false);
            Vector3 bentCentre = centre;
            if (curvedWorld != null) bentCentre = CurvedWorld.Bend(centre);
            go.transform.position = new Vector3(bentCentre.x, groundY + 0.5f, bentCentre.z);
            dust = go.AddComponent<ParticleSystem>();
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = dust.main;
            // The walls switch on at RevealSeconds. Keep the dust dense through that moment, then let it clear over
            // ImpactDustClearSeconds, so the switch is hidden instead of being revealed by a fading cloud.
            float reveal = Mathf.Max(settings.RevealSeconds, 0.1f);
            dustSeconds = reveal + settings.ImpactDustClearSeconds;
            float hold = Mathf.Clamp(reveal / dustSeconds, 0.05f, 0.99f);
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(100, settings.ImpactDustParticles * 2);
            main.startLifetime = dustSeconds;
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startColor = DustBrown;
            main.gravityModifier = -0.03f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var emission = dust.emission;
            emission.enabled = false;
            // A flat box covers the whole tested blocked footprint, not just the crater, so the barricade line sits
            // inside the dust while the collision walls come on.
            var shape = dust.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(dustSize.x, 1.4f, dustSize.y);
            var limit = dust.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.45f;
            limit.limit = 4f;
            var size = dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(hold, 1.25f), new Keyframe(1f, 1.6f)));
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(DustBrown, 0f), new GradientColorKey(DustBrown, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.08f), new GradientAlphaKey(0.85f, hold), new GradientAlphaKey(0f, 1f) });
            var color = dust.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
            dustMaterial = MakeDustMaterial();
            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            if (dustMaterial != null) renderer.sharedMaterial = dustMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            dust.Play();
            dust.Emit(settings.ImpactDustParticles);
        }

        private float GroundY(Vector2 point, float fallback)
        {
            if (settings == null) return fallback;
            var origin = new Vector3(point.x, 200f, point.y);
            float best = float.NegativeInfinity;
            float y = fallback;
            // Buildings and cars can sit above the road; the ring and dust belong on the deepest horizontal surface.
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 400f, settings.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance <= best) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return y;
        }

        private static Vector2 DustSize(Vector2[] footprint)
        {
            if (footprint == null || footprint.Length < 3) return new Vector2(8f, 8f);
            var min = footprint[0];
            var max = footprint[0];
            for (int i = 1; i < footprint.Length; i++)
            {
                min = Vector2.Min(min, footprint[i]);
                max = Vector2.Max(max, footprint[i]);
            }
            return new Vector2(Mathf.Max(4f, max.x - min.x + 2f), Mathf.Max(4f, max.y - min.y + 2f));
        }

        private Material MakeWaveMaterial()
        {
            Material material;
            var baseMaterial = settings != null ? settings.SiteMaterial : null;
            if (baseMaterial != null && baseMaterial.shader != null)
            {
                material = new Material(baseMaterial);
            }
            else
            {
                var shader = Shader.Find(CurvedLitShader);
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return null;
                material = new Material(shader);
            }
            material.hideFlags = HideFlags.DontSave;
            if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, WaveOrange);
            else if (material.HasProperty(ColorId)) material.SetColor(ColorId, WaveOrange);
            if (material.HasProperty(EmissionColor))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor(EmissionColor, WaveOrange * 0.8f);
            }
            return material;
        }

        private Material MakeDustMaterial()
        {
            var shader = Shader.Find(DustShader);
            if (shader == null) shader = Shader.Find(FallbackDustShader);
            if (shader == null) return null;
            dustTexture = BuildDustTexture();
            var material = new Material(shader) { hideFlags = HideFlags.DontSave, name = "MeteorImpactDust" };
            if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, Color.white);
            else if (material.HasProperty(ColorId)) material.SetColor(ColorId, Color.white);
            if (material.HasProperty(BaseMap)) material.SetTexture(BaseMap, dustTexture);
            if (material.HasProperty(MainTexture)) material.SetTexture(MainTexture, dustTexture);
            return material;
        }

        // A soft round puff; the particle material's default white texture would draw square dust.
        private static Texture2D BuildDustTexture()
        {
            var texture = new Texture2D(DustTextureSize, DustTextureSize, TextureFormat.RGBA32, false)
            {
                name = "MeteorImpactDust",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[DustTextureSize * DustTextureSize];
            for (int y = 0; y < DustTextureSize; y++)
            {
                for (int x = 0; x < DustTextureSize; x++)
                {
                    float dx = (x + 0.5f) / DustTextureSize * 2f - 1f;
                    float dy = (y + 0.5f) / DustTextureSize * 2f - 1f;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    alpha *= alpha;
                    pixels[y * DustTextureSize + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            if (waveMaterial != null) Destroy(waveMaterial);
            if (dustMaterial != null) Destroy(dustMaterial);
            if (dustTexture != null) Destroy(dustTexture);
        }
    }
}
