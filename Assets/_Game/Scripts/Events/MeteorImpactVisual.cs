using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Design doc 8.9: flash, shockwave, ejecta, then the dust cover. Cosmetic timing never delays the actual hit/site.
    [DefaultExecutionOrder(1100)]
    public sealed class MeteorImpactVisual : MonoBehaviour
    {
        private const int ShockwaveSegments = 64;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color FlashWhite = new Color(1f, 0.88f, 0.64f, 1f);
        private static readonly Color FlashOrange = new Color(1f, 0.55f, 0.18f, 1f);
        private static readonly Color WaveOrange = new Color(1f, 0.5f, 0.12f, 1f);
        private static readonly Color DustBrown = new Color(0.45f, 0.39f, 0.33f, 0.75f);

        private MeteorStrikeSettings settings;
        private Light flash;
        private LineRenderer shockwave;
        private ParticleSystem dust;
        private ParticleSystem ejecta;
        private ParticleSystem debris;
        private Material waveMaterial;
        private Material dustMaterial;
        private Material flashMaterial;
        private Material debrisMaterial;
        private Mesh debrisMesh;
        private System.Random random;
        private Vector3 centre;
        private float groundY;
        private float elapsed;
        private float dustDelay;
        private float dustSeconds;
        private Vector2 dustSize;
        private Vector2 dustOffset;
        private bool dustStarted, ejectaStarted;
        private bool active;
        private readonly List<Renderer> renderers = new List<Renderer>(5);

        public void Begin(Vector3 siteCentre, Vector2[] footprint, MeteorStrikeSettings impactSettings)
        {
            settings = impactSettings;
            centre = siteCentre;
            groundY = GroundY(new Vector2(centre.x, centre.z), centre.y);
            int seed = Mathf.RoundToInt(centre.x * 100f) ^ (Mathf.RoundToInt(centre.z * 100f) * 397);
            random = new System.Random(seed);
            dustSize = DustSize(footprint, out dustOffset);
            // Dust must already be present when the site walls turn on, even with a very short reveal setting.
            dustDelay = Mathf.Min(settings.ImpactDustDelay, Mathf.Max(settings.RevealSeconds, 0.1f) * 0.25f);
            waveMaterial = MakeImpactMaterial(false, false, true);
            waveMaterial.SetFloat("_TrailFeather", 1f);
            dustMaterial = MakeImpactMaterial(true);
            flashMaterial = MakeImpactMaterial(true, false, true);
            debrisMaterial = MakeImpactMaterial(false, true);
            debrisMaterial.SetColor(BaseColor, new Color(0.28f, 0.24f, 0.19f));
            BuildFlash();
            BuildShockwave();
            BuildDust();
            BuildEjecta();
            BuildDebris();
            active = true;
            float life = Mathf.Max(dustDelay * 0.25f + settings.ImpactShockwaveSeconds, settings.ImpactFlashSeconds);
            life = Mathf.Max(life, dustDelay + dustSeconds);
            life = Mathf.Max(life, dustDelay * 0.5f + Mathf.Max(1.1f, settings.ImpactFlyingDebrisSeconds)) + 0.25f;
            Destroy(gameObject, life);
        }

        private void Update()
        {
            if (!active) return;
            elapsed += Time.deltaTime;
            if (flash != null)
            {
                float t = 1f - Mathf.Clamp01(elapsed / settings.ImpactFlashSeconds);
                flash.color = Color.Lerp(FlashOrange, FlashWhite, t);
                flash.intensity = settings.ImpactLightIntensity * t * t;
                if (t <= 0f) flash.enabled = false;
            }
            if (shockwave != null)
            {
                float waveElapsed = elapsed - dustDelay * 0.25f;
                float t = Mathf.Clamp01(waveElapsed / settings.ImpactShockwaveSeconds);
                float eased = 1f - (1f - t) * (1f - t);
                SetShockwaveRadius(Mathf.Lerp(1f, settings.ImpactShockwaveRadius, eased));
                float width = settings.ImpactShockwaveWidth * Mathf.Lerp(1f, 0.2f, t);
                shockwave.startWidth = width;
                shockwave.endWidth = width;
                var color = Color.Lerp(FlashWhite, WaveOrange, t);
                color.a = (1f - t) * (1f - t);
                shockwave.startColor = shockwave.endColor = color;
                shockwave.enabled = waveElapsed >= 0f && t < 1f;
            }
            if (!ejectaStarted && elapsed >= dustDelay * 0.5f)
            {
                EmitEjecta();
                ejectaStarted = true;
            }
            if (!dustStarted && elapsed >= dustDelay)
            {
                EmitDust();
                dustStarted = true;
            }
        }

        private void LateUpdate()
        {
            // Every mesh/particle stays in raw world space; the shared shader bends it once, including its bounds.
            foreach (var renderer in renderers)
            {
                renderer.ResetBounds();
                var bounds = renderer.bounds;
                var min = bounds.min; var max = bounds.max;
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(min.x, min.y, min.z)));
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(min.x, min.y, max.z)));
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(max.x, min.y, min.z)));
                bounds.Encapsulate(CurvedWorld.Bend(new Vector3(max.x, min.y, max.z)));
                renderer.bounds = bounds;
            }
        }

        private void BuildFlash()
        {
            var go = new GameObject("MeteorFlash");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(centre.x, groundY + 2.2f, centre.z);
            go.AddComponent<CurvedWorldFollower>();
            flash = go.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = FlashWhite;
            flash.intensity = settings.ImpactLightIntensity;
            flash.range = settings.ImpactLightRange;
            flash.shadows = LightShadows.None;
            flash.renderMode = LightRenderMode.Auto;
            // A visible hot core accompanies the light; a point light alone is easy to miss in daylight.
            var bloom = MakeParticles("MeteorImpactBloom", flashMaterial, 1, 2.2f);
            var main = bloom.main;
            main.startLifetime = settings.ImpactFlashSeconds;
            main.startSize = settings.ImpactFlashSize;
            var size = bloom.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.15f)));
            var color = bloom.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(new Color(3f, 2.5f, 1.3f), 0f), new GradientColorKey(FlashOrange, 0.55f), new GradientColorKey(WaveOrange, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.35f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            bloom.Play();
            bloom.Emit(1);
        }

        private void BuildShockwave()
        {
            var go = new GameObject("MeteorShockwave");
            go.transform.SetParent(transform, false);
            shockwave = go.AddComponent<LineRenderer>();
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
            shockwave.enabled = false;
            Register(shockwave);
            SetShockwaveRadius(1f);
        }

        private void SetShockwaveRadius(float radius)
        {
            if (shockwave == null) return;
            float y = groundY + 0.12f;
            for (int i = 0; i < ShockwaveSegments; i++)
            {
                float angle = i * Mathf.PI * 2f / ShockwaveSegments;
                shockwave.SetPosition(i, new Vector3(centre.x + Mathf.Cos(angle) * radius, y, centre.z + Mathf.Sin(angle) * radius));
            }
        }

        private void BuildDust()
        {
            dust = MakeParticles("MeteorDust", dustMaterial, settings.ImpactDustParticles, 0.5f);
            dust.transform.position += new Vector3(dustOffset.x, 0f, dustOffset.y);
            var main = dust.main;
            // The walls switch on at RevealSeconds. Keep the dust dense through that moment, then let it clear over
            // ImpactDustClearSeconds, so the switch is hidden instead of being revealed by a fading cloud.
            float reveal = Mathf.Max(settings.RevealSeconds, 0.1f);
            dustSeconds = reveal + settings.ImpactDustClearSeconds - dustDelay;
            float hold = Mathf.Clamp((reveal - dustDelay) / dustSeconds, 0.05f, 0.99f);
            main.startLifetime = dustSeconds;
            main.startSize = new ParticleSystem.MinMaxCurve(2f, 3.6f);
            main.gravityModifier = -0.03f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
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
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, Mathf.Min(0.08f, hold * 0.5f)), new GradientAlphaKey(0.85f, hold), new GradientAlphaKey(0f, 1f) });
            var color = dust.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
        }

        private void EmitDust()
        {
            dust.Play();
            for (int i = 0; i < settings.ImpactDustParticles; i++)
            {
                var position = new Vector3(Range(-0.5f, 0.5f) * dustSize.x, Range(0f, 0.7f), Range(-0.5f, 0.5f) * dustSize.y);
                var outward = new Vector3(position.x + dustOffset.x, 0f, position.z + dustOffset.y).normalized;
                var particle = new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = outward * Range(0.8f, 2f) + Vector3.up * Range(0.35f, 0.9f),
                };
                dust.Emit(particle, 1);
            }
        }

        private void BuildEjecta()
        {
            ejecta = MakeParticles("MeteorRisingDust", dustMaterial, settings.ImpactEjectaParticles, 0.5f);
            var main = ejecta.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.gravityModifier = 0.4f;
            var size = ejecta.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.45f, 1.1f), new Keyframe(1f, 1.8f)));
            var color = ejecta.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(new Color(0.65f, 0.42f, 0.22f), 0f), new GradientColorKey(DustBrown, 0.35f), new GradientColorKey(new Color(0.55f, 0.5f, 0.44f), 1f) },
                new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0.45f, 0.65f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
        }

        private void BuildDebris()
        {
            debris = MakeParticles("MeteorFlyingDebris", debrisMaterial, settings.ImpactFlyingDebrisCount, 0.7f);
            var main = debris.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(settings.ImpactFlyingDebrisSeconds * 0.65f, settings.ImpactFlyingDebrisSeconds);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.65f);
            main.gravityModifier = 1.3f;
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var rotation = debris.rotationOverLifetime;
            rotation.enabled = true;
            rotation.separateAxes = true;
            rotation.x = rotation.y = rotation.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
            var size = debris.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));
            // Only visual particles bounce. No collision messages or force are sent to gameplay objects.
            var collision = debris.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.collidesWith = settings.GroundMask;
            collision.enableDynamicColliders = false;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.bounce = 0.18f;
            collision.dampen = 0.65f;
            collision.lifetimeLoss = 0.35f;
            collision.colliderForce = 0f;
            collision.sendCollisionMessages = false;
            debrisMesh = MeteorRockMesh.BuildFragment();
            var renderer = debris.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.mesh = debrisMesh;
        }

        private void EmitEjecta()
        {
            ejecta.Play();
            for (int i = 0; i < settings.ImpactEjectaParticles; i++)
            {
                var direction = RadialDirection();
                ejecta.Emit(new ParticleSystem.EmitParams
                {
                    position = direction * Range(0f, settings.CraterRadius * 0.3f),
                    velocity = direction * Range(1.5f, 3.5f) + Vector3.up * (settings.ImpactEjectaLift * Range(0.7f, 1f)),
                }, 1);
            }
            debris.Play();
            for (int i = 0; i < settings.ImpactFlyingDebrisCount; i++)
            {
                var direction = RadialDirection();
                debris.Emit(new ParticleSystem.EmitParams
                {
                    position = direction * Range(0f, settings.CraterRadius * 0.35f),
                    velocity = (direction * Range(0.45f, 1f) + Vector3.up * Range(0.55f, 1f)) * settings.ImpactFlyingDebrisSpeed,
                }, 1);
            }
        }

        private ParticleSystem MakeParticles(string name, Material material, int capacity, float height)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(centre.x, groundY + height, centre.z);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.duration = 0.1f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = Mathf.Max(1, capacity);
            main.startSpeed = 0f;
            main.startColor = Color.white;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Register(renderer);
            return system;
        }

        private void Register(Renderer renderer)
        {
            renderer.allowOcclusionWhenDynamic = false;
            renderers.Add(renderer);
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        private Vector3 RadialDirection()
        {
            float angle = Range(0f, Mathf.PI * 2f);
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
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

        private Vector2 DustSize(Vector2[] footprint, out Vector2 offset)
        {
            offset = Vector2.zero;
            if (footprint == null || footprint.Length < 3) return new Vector2(8f, 8f);
            var min = footprint[0];
            var max = footprint[0];
            for (int i = 1; i < footprint.Length; i++)
            {
                min = Vector2.Min(min, footprint[i]);
                max = Vector2.Max(max, footprint[i]);
            }
            offset = (min + max) * 0.5f - new Vector2(centre.x, centre.z);
            return new Vector2(Mathf.Max(4f, max.x - min.x + 2f), Mathf.Max(4f, max.y - min.y + 2f));
        }

        private Material MakeImpactMaterial(bool round, bool opaque = false, bool additive = false)
        {
            // The settings asset references MeteorSky, so the curved/transparent shader is retained in builds.
            var material = new Material(settings.SkyMaterial) { hideFlags = HideFlags.DontSave };
            material.SetColor(BaseColor, Color.white);
            material.SetColor(EmissionColor, Color.black);
            material.SetColor("_LeadingHeatColor", Color.black);
            material.SetFloat("_CurveShare", 1f);
            material.SetFloat("_VertexHeat", 0f);
            material.SetFloat("_Lit", opaque ? 1f : 0f);
            material.SetFloat("_TrailFeather", 0f);
            material.SetFloat("_RoundParticle", round ? 1f : 0f);
            material.SetFloat("_SrcBlend", (float)(opaque ? BlendMode.One : BlendMode.SrcAlpha));
            material.SetFloat("_DstBlend", (float)(opaque ? BlendMode.Zero : additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", opaque ? 1f : 0f);
            material.SetOverrideTag("RenderType", opaque ? "Opaque" : "Transparent");
            material.renderQueue = (int)(opaque ? RenderQueue.Geometry : RenderQueue.Transparent);
            return material;
        }

        private void OnDestroy()
        {
            if (waveMaterial != null) Destroy(waveMaterial);
            if (dustMaterial != null) Destroy(dustMaterial);
            if (flashMaterial != null) Destroy(flashMaterial);
            if (debrisMaterial != null) Destroy(debrisMaterial);
            if (debrisMesh != null) Destroy(debrisMesh);
        }
    }
}
