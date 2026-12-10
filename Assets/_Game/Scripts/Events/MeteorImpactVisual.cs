using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Design doc 8.9: hot flash, shockwave and flying fragments. MeteorCloudPuffs owns the mesh dust cover.
    [DefaultExecutionOrder(1100)]
    public sealed class MeteorImpactVisual : MonoBehaviour
    {
        private const int ShockwaveSegments = 64;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color FlashWhite = new Color(1f, 0.88f, 0.64f, 1f);
        private static readonly Color FlashOrange = new Color(1f, 0.55f, 0.18f, 1f);
        private static readonly Color WaveOrange = new Color(1f, 0.5f, 0.12f, 1f);

        private MeteorStrikeSettings settings;
        private MeteorGround ground;
        private Light flash;
        private LineRenderer shockwave;
        private ParticleSystem debris;
        private Material waveMaterial;
        private Material flashMaterial;
        private Material debrisMaterial;
        private Mesh debrisMesh;
        private System.Random random;
        private Vector3 centre;
        private float groundY;
        private double beganAt;
        private float dustDelay;
        private float effectLife;
        private bool debrisStarted;
        private bool active;
        private readonly List<Renderer> renderers = new List<Renderer>(3);

        internal void Begin(Vector3 siteCentre, MeteorStrikeSettings impactSettings, MeteorGround siteGround)
        {
            settings = impactSettings;
            beganAt = Time.timeAsDouble;
            ground = siteGround;
            centre = siteCentre;
            groundY = GroundY(new Vector2(centre.x, centre.z), centre.y);
            int seed = Mathf.RoundToInt(centre.x * 100f) ^ (Mathf.RoundToInt(centre.z * 100f) * 397);
            random = new System.Random(seed);
            dustDelay = settings.ImpactDustStartSeconds;
            waveMaterial = MakeImpactMaterial(false, false, true);
            waveMaterial.SetFloat("_TrailFeather", 1f);
            flashMaterial = MakeImpactMaterial(true, false, true);
            debrisMaterial = MakeImpactMaterial(false, true);
            debrisMaterial.SetColor(BaseColor, new Color(0.28f, 0.24f, 0.19f));
            BuildFlash();
            BuildShockwave();
            BuildDebris();
            active = true;
            float life = Mathf.Max(dustDelay * 0.25f + settings.ImpactShockwaveSeconds, settings.ImpactFlashSeconds);
            life = Mathf.Max(life, dustDelay * 0.5f + settings.ImpactFlyingDebrisSeconds) + 0.25f;
            effectLife = life;
            var fx = IncidentFx.For(this);
            if (fx != null) fx.PlayMeteorImpact(new Vector3(centre.x, groundY, centre.z), settings.CraterRadius / 10f, ground);
        }

        private void Update()
        {
            if (!active) return;
            // Match the cloud controller's scaled clock, including the first impact frame and pauses.
            float elapsed = Mathf.Max(0f, (float)(Time.timeAsDouble - beganAt));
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
            if (!debrisStarted && elapsed >= dustDelay * 0.5f)
            {
                EmitDebris();
                debrisStarted = true;
            }
            if (elapsed >= effectLife) Destroy(gameObject);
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

        private void EmitDebris()
        {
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
            => ground.Height(point, fallback);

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
            if (flashMaterial != null) Destroy(flashMaterial);
            if (debrisMaterial != null) Destroy(debrisMaterial);
            if (debrisMesh != null) Destroy(debrisMesh);
        }
    }
}
