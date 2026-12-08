using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The world-space warning for design doc 8.9: a low-poly meteor coming down from the north-west and an orange
    // line around the tested blocked footprint. Everything is made at runtime so the scene and prefabs stay untouched.
    // There is no collider or physics here; MeteorStrikeEvent owns the warning clock and destroys this object at impact.
    [DefaultExecutionOrder(1000)]
    public sealed class MeteorWarningVisual : MonoBehaviour
    {
        public const string SkyLayerName = "MeteorSky";
        private const string CurvedLitShader = "DeliveryRider/Curved Lit";
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int CurveShareId = Shader.PropertyToID("_CurveShare");
        private static readonly Color WarningOrange = new Color(1f, 0.46f, 0.08f, 1f);

        private MeteorStrikeSettings settings;
        private Transform meteor;
        private LineRenderer groundLine;
        private LineRenderer fireTrail;
        private LineRenderer coreTrail;
        private ParticleSystem smokeTrail;
        private ParticleSystem sparks;
        private LineRenderer beaconOuter;
        private LineRenderer beaconInner;
        private SpriteRenderer glow;
        private Sprite glowSprite;
        private Texture2D glowTexture;
        private Mesh rockMesh;
        private Material rockMaterial;
        private Material warningMaterial;
        private Material fireMaterial;
        private Material coreMaterial;
        private Material smokeMaterial;
        private Material sparkMaterial;
        private Material beaconMaterial;
        private Material glowMaterial;
        private Vector3 start;
        private Vector3 target;
        private Vector3 back, trailSide, trailUp;
        private float duration;
        private double endsAt;
        private float pulse;
        private bool active;
        private Camera view;
        private int skyLayer;
        private float originalFarClip;
        private int originalCullingMask;
        private float[] originalCullDistances;
        private float curveShare;
        private float diveStrength;
        private readonly List<Renderer> skyRenderers = new List<Renderer>(8);

        public Vector3 DisplayPosition => meteor != null ? BendSky(meteor.position) : target;
        public float RemainingSeconds => Mathf.Max(0f, (float)(endsAt - Time.timeAsDouble));

        public void Begin(Vector3 centre, Vector2[] footprint, double impactTime, MeteorStrikeSettings strikeSettings, DeliverySession session)
        {
            settings = strikeSettings;
            endsAt = impactTime;
            duration = Mathf.Max(0.1f, RemainingSeconds);
            target = new Vector3(centre.x, GroundY(new Vector2(centre.x, centre.z), centre.y), centre.z);
            Vector3 northWest = new Vector3(-1f, 0f, 1f).normalized;
            start = target + northWest * settings.WarningSkyApproach + Vector3.up * settings.WarningSkyHeight;
            back = (start - target).normalized;
            trailSide = Vector3.Cross(back, Vector3.up).normalized;
            trailUp = Vector3.Cross(trailSide, back).normalized;

            view = Camera.main;
            skyLayer = LayerMask.NameToLayer(SkyLayerName);
            ExtendSkyView();
            rockMaterial = MakeSkyMaterial(Color.white, true, false);
            rockMaterial.SetFloat("_VertexHeat", 1f);
            rockMaterial.SetColor(EmissionColor, Color.white * settings.WarningRockEmission);
            rockMaterial.SetColor("_LeadingHeatColor", settings.WarningRockLeadingHeat);
            rockMaterial.SetVector("_HeatDirection", (target - start).normalized);
            warningMaterial = MakeMaterial(WarningOrange, true);
            fireMaterial = MakeSkyMaterial(WarningOrange, false, true);
            coreMaterial = MakeSkyMaterial(Color.white, false, true);
            smokeMaterial = MakeSkyMaterial(Color.white, false, true);
            sparkMaterial = MakeSkyMaterial(Color.white, false, true);
            PrepareTrailMaterial(fireMaterial, false, false);
            PrepareTrailMaterial(coreMaterial, false, true);
            PrepareTrailMaterial(smokeMaterial, true, false);
            PrepareTrailMaterial(sparkMaterial, true, true);
            BuildMeteor();
            BuildGroundLine(footprint, centre.y);
            BuildTrails();
            BuildBeacon();
            BuildGlow();
            active = true;
            ApplyPosition(0f);
            UpdateCurvature();
            if (settings.WarningDirectionGuide && view != null)
                gameObject.AddComponent<MeteorDirectionGuide>().Begin(this, session, view, settings);
        }

        // Extend only this event's sky layer. All other layers keep their previous effective distance.
        private void ExtendSkyView()
        {
            if (view == null || skyLayer < 0) return;
            originalFarClip = view.farClipPlane;
            originalCullingMask = view.cullingMask;
            originalCullDistances = view.layerCullDistances;
            var distances = (float[])originalCullDistances.Clone();
            float far = Mathf.Max(originalFarClip, settings.WarningViewDistance);
            for (int i = 0; i < distances.Length; i++)
                distances[i] = i == skyLayer ? far : distances[i] > 0f ? Mathf.Min(distances[i], originalFarClip) : originalFarClip;
            view.farClipPlane = far;
            view.layerCullDistances = distances;
            view.cullingMask |= 1 << skyLayer;
        }

        private void RestoreSkyView()
        {
            if (view == null || originalCullDistances == null) return;
            view.farClipPlane = originalFarClip;
            view.layerCullDistances = originalCullDistances;
            view.cullingMask = originalCullingMask;
            originalCullDistances = null;
        }

        private void Update()
        {
            if (!active) return;
            float remaining = RemainingSeconds;
            if (remaining <= 0f)
            {
                ApplyPosition(1f);
                active = false;
                return;
            }
            float progress = 1f - remaining / duration;
            ApplyPosition(progress);
            float period = remaining <= 2f ? settings.WarningFastPulseSeconds : settings.WarningPulseSeconds;
            pulse += Time.deltaTime / period * Mathf.PI * 2f;
            if (groundLine != null)
            {
                float width = settings.WarningLineWidth * (0.72f + 0.28f * (0.5f + 0.5f * Mathf.Sin(pulse)));
                groundLine.startWidth = width;
                groundLine.endWidth = width;
            }
            PulseBeacon();
        }

        private void ApplyPosition(float progress)
        {
            float eased = FallProgress(progress);
            if (meteor != null)
            {
                meteor.position = Vector3.LerpUnclamped(start, target, eased);
                meteor.Rotate(new Vector3(35f, 70f, 20f) * Time.deltaTime, Space.Self);
            }
            if (glow != null && meteor != null) glow.transform.position = meteor.position;
            UpdateTrails();
        }

        private float FallProgress(float progress)
        {
            float diveSeconds = Mathf.Min(duration, settings.WarningFinalDiveSeconds);
            float approachSeconds = duration - diveSeconds;
            float elapsed = Mathf.Clamp01(progress) * duration;
            if (approachSeconds < 0.001f)
            {
                diveStrength = Mathf.Clamp01(progress);
                return diveStrength * diveStrength;
            }
            // Cap the approach speed for very short warnings too, so the final section always accelerates.
            float share = Mathf.Min(settings.WarningApproachShare, 0.8f * approachSeconds / duration);
            float speed = share / approachSeconds;
            diveStrength = Mathf.Clamp01((elapsed - approachSeconds) / diveSeconds);
            if (elapsed < approachSeconds) return elapsed * speed;
            // Match both position and speed at the join, and arrive at exactly 1 without slowing before impact.
            float entryTravel = speed * diveSeconds;
            return share + entryTravel * diveStrength + (1f - share - entryTravel) * diveStrength * diveStrength;
        }

        private void LateUpdate()
        {
            if (meteor == null) return;
            UpdateCurvature();
            if (glow != null)
            {
                glow.transform.position = DisplayPosition;
                if (view != null) glow.transform.rotation = view.transform.rotation;
            }
            // Shader bending changes the visible bounds. Include both poses so CPU culling cannot discard the sky
            // warning before its deformed geometry reaches the screen. Never enlarge the whole world's bounds.
            foreach (var renderer in skyRenderers)
            {
                renderer.ResetBounds();
                var bounds = renderer.bounds;
                var minimum = bounds.min;
                var maximum = bounds.max;
                bounds.Encapsulate(BendForMaterial(new Vector3(minimum.x, minimum.y, minimum.z), renderer));
                bounds.Encapsulate(BendForMaterial(new Vector3(minimum.x, minimum.y, maximum.z), renderer));
                bounds.Encapsulate(BendForMaterial(new Vector3(maximum.x, minimum.y, minimum.z), renderer));
                bounds.Encapsulate(BendForMaterial(new Vector3(maximum.x, minimum.y, maximum.z), renderer));
                renderer.bounds = bounds;
            }
        }

        private Vector3 BendSky(Vector3 position) => Vector3.LerpUnclamped(position, CurvedWorld.Bend(position), curveShare);

        private Vector3 BendForMaterial(Vector3 position, Renderer renderer)
            => renderer.sharedMaterial == beaconMaterial ? CurvedWorld.Bend(position) : BendSky(position);

        private void UpdateCurvature()
        {
            float blendSeconds = Mathf.Min(duration, settings.WarningGroundBlendSeconds);
            float blend = 1f - Mathf.Clamp01(RemainingSeconds / blendSeconds);
            blend = blend * blend * (3f - 2f * blend);
            curveShare = Mathf.Lerp(settings.WarningSkyCurveShare, 1f, blend);
            rockMaterial.SetFloat(CurveShareId, curveShare);
            fireMaterial.SetFloat(CurveShareId, curveShare);
            coreMaterial.SetFloat(CurveShareId, curveShare);
            smokeMaterial.SetFloat(CurveShareId, curveShare);
            sparkMaterial.SetFloat(CurveShareId, curveShare);
        }

        private void RegisterSky(Renderer renderer)
        {
            if (skyLayer >= 0) renderer.gameObject.layer = skyLayer;
            renderer.allowOcclusionWhenDynamic = false;
            skyRenderers.Add(renderer);
        }

        private void BuildMeteor()
        {
            var go = new GameObject("Meteor");
            go.transform.SetParent(transform, false);
            meteor = go.transform;
            meteor.localScale = Vector3.one * settings.WarningMeteorRadius;
            meteor.position = start;

            int visualSeed = Mathf.RoundToInt(target.x * 100f) ^ (Mathf.RoundToInt(target.z * 100f) * 397);
            rockMesh = MeteorRockMesh.Build(settings, visualSeed);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = rockMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = rockMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            RegisterSky(renderer);
        }

        private void BuildGroundLine(Vector2[] footprint, float fallbackY)
        {
            if (footprint == null || footprint.Length < 3) return;
            groundLine = MakeLine("MeteorWarningLine", warningMaterial, settings.WarningLineWidth);
            groundLine.loop = true;
            groundLine.positionCount = footprint.Length;
            for (int i = 0; i < footprint.Length; i++)
            {
                var point = footprint[i];
                groundLine.SetPosition(i, new Vector3(point.x, GroundY(point, fallbackY) + settings.WarningLineLift, point.y));
            }
        }

        private void BuildTrails()
        {
            fireTrail = MakeLine("MeteorFireTrail", fireMaterial, settings.WarningTrailWidth);
            coreTrail = MakeLine("MeteorTrailCore", coreMaterial, settings.WarningTrailWidth * 0.3f);
            fireTrail.positionCount = coreTrail.positionCount = 16;
            var taper = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.12f, 1f), new Keyframe(0.55f, 0.6f), new Keyframe(1f, 0f));
            fireTrail.widthCurve = coreTrail.widthCurve = taper;
            fireTrail.colorGradient = Fade(new Color(1f, 0.72f, 0.22f), WarningOrange, new Color(0.48f, 0.06f, 0.005f), 0.85f);
            coreTrail.colorGradient = Fade(new Color(2f, 1.5f, 0.6f), new Color(1.4f, 0.7f, 0.12f), WarningOrange, 0.95f);
            RegisterSky(fireTrail);
            RegisterSky(coreTrail);

            smokeTrail = MakeTrailParticles("MeteorSmokeWake", smokeMaterial, 128);
            var main = smokeTrail.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(settings.WarningSmokeTrailSeconds * 0.75f, settings.WarningSmokeTrailSeconds);
            main.startSize = new ParticleSystem.MinMaxCurve(settings.WarningTrailWidth * 0.65f, settings.WarningTrailWidth * 1.1f);
            main.startSpeed = 0f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var emission = smokeTrail.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = settings.WarningSmokePerMetre;
            var shape = smokeTrail.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = settings.WarningMeteorRadius * 0.3f;
            var velocity = smokeTrail.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = back.x * 0.6f;
            velocity.y = 1.2f;
            velocity.z = back.z * 0.6f;
            var size = smokeTrail.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.55f, 1.1f), new Keyframe(1f, 1.6f)));
            var color = smokeTrail.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(0.1f, 0.08f, 0.065f), new Color(0.22f, 0.2f, 0.18f), new Color(0.3f, 0.28f, 0.25f), 0.48f);
            var noise = smokeTrail.noise;
            noise.enabled = true;
            noise.strength = settings.WarningTrailWobble * 0.5f;
            noise.frequency = 0.45f;
            noise.scrollSpeed = 0.25f;
            noise.quality = ParticleSystemNoiseQuality.Low;

            sparks = MakeTrailParticles("MeteorFlightSparks", sparkMaterial, 96);
            main = sparks.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.18f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f);
            main.gravityModifier = 0.35f;
            emission = sparks.emission;
            emission.rateOverTime = settings.WarningSparksPerSecond;
            emission.rateOverDistance = 0f;
            shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = settings.WarningMeteorRadius * 0.35f;
            size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            color = sparks.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(new Color(2f, 1.4f, 0.4f), WarningOrange, new Color(0.6f, 0.08f, 0.005f), 1f);
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2.2f;
            renderer.velocityScale = 0.08f;
            UpdateTrails();
            smokeTrail.Play();
            sparks.Play();
        }

        private ParticleSystem MakeTrailParticles(string name, Material material, int capacity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = start + back * (settings.WarningMeteorRadius * 0.65f);
            go.transform.rotation = Quaternion.LookRotation(back);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.duration = Mathf.Max(1f, duration);
            main.loop = true;
            main.playOnAwake = false;
            // Positions stay behind in raw world space. MeteorSky bends every puff with the current sky/ground blend.
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = capacity;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            RegisterSky(renderer);
            return system;
        }

        private static Gradient Fade(Color head, Color middle, Color end, float opacity)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(head, 0f), new GradientColorKey(middle, 0.35f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(opacity * 0.5f, 0f), new GradientAlphaKey(opacity, 0.15f), new GradientAlphaKey(opacity * 0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private static void PrepareTrailMaterial(Material material, bool particle, bool additive)
        {
            material.SetColor(BaseColor, Color.white);
            material.SetColor(EmissionColor, Color.black);
            material.SetFloat("_TrailFeather", particle ? 0f : 1f);
            material.SetFloat("_RoundParticle", particle ? 1f : 0f);
            if (additive) material.SetFloat("_DstBlend", (float)BlendMode.One);
        }

        // A tall, faint orange column at the impact point. It rises above the district's roofs, so the warning can be
        // found from anywhere on the map, while the enlarged glowing meteor stays the main sky signal.
        private void BuildBeacon()
        {
            beaconMaterial = MakeSkyMaterial(Color.white, false, true);
            beaconMaterial.SetFloat(CurveShareId, 1f);
            beaconMaterial.SetColor(EmissionColor, Color.black);
            beaconOuter = MakeLine("MeteorBeaconOuter", beaconMaterial, settings.WarningBeaconWidth);
            beaconInner = MakeLine("MeteorBeaconInner", beaconMaterial, settings.WarningBeaconWidth * 0.32f);
            var basePoint = new Vector3(target.x, target.y + 0.08f, target.z);
            var top = basePoint + Vector3.up * settings.WarningBeaconHeight;
            foreach (var line in new[] { beaconOuter, beaconInner })
            {
                RegisterSky(line);
                line.positionCount = 2;
                line.SetPosition(0, basePoint);
                line.SetPosition(1, top);
            }
            PulseBeacon();
        }

        private void PulseBeacon()
        {
            float strength = 0.65f + 0.35f * (0.5f + 0.5f * Mathf.Sin(pulse));
            if (beaconOuter != null)
            {
                float width = settings.WarningBeaconWidth * (0.85f + 0.15f * strength);
                beaconOuter.startWidth = beaconOuter.endWidth = width;
                beaconOuter.startColor = new Color(1f, 0.42f, 0.06f, 0.2f * strength);
                beaconOuter.endColor = new Color(1f, 0.3f, 0.03f, 0f);
            }
            if (beaconInner != null)
            {
                float width = settings.WarningBeaconWidth * 0.32f * (0.9f + 0.1f * strength);
                beaconInner.startWidth = beaconInner.endWidth = width;
                beaconInner.startColor = new Color(1f, 0.55f, 0.12f, 0.72f * strength);
                beaconInner.endColor = new Color(1f, 0.35f, 0.05f, 0f);
            }
            if (glow != null)
            {
                glow.color = new Color(1f, 0.5f, 0.12f, 0.55f + 0.35f * strength);
                glow.transform.localScale = Vector3.one * (settings.WarningGlowSize * (0.92f + 0.08f * strength) * (1f + diveStrength * 0.15f));
            }
        }

        private void BuildGlow()
        {
            glowMaterial = MakeUnlitMaterial(Color.white);
            glowTexture = BuildGlowTexture();
            glowSprite = Sprite.Create(glowTexture, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 64f);
            glowSprite.hideFlags = HideFlags.DontSave;
            var go = new GameObject("MeteorGlow");
            if (skyLayer >= 0) go.layer = skyLayer;
            go.transform.SetParent(transform, false);
            glow = go.AddComponent<SpriteRenderer>();
            glow.sprite = glowSprite;
            glow.color = new Color(1f, 0.5f, 0.12f, 0.8f);
            if (glowMaterial != null) glow.sharedMaterial = glowMaterial;
            glow.shadowCastingMode = ShadowCastingMode.Off;
            glow.receiveShadows = false;
            glow.allowOcclusionWhenDynamic = false;
            glow.sortingOrder = -1;
            glow.transform.localScale = Vector3.one * settings.WarningGlowSize;
            PulseBeacon();
        }

        private LineRenderer MakeLine(string name, Material material, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.alignment = LineAlignment.View;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.startWidth = width;
            line.endWidth = width;
            line.startColor = Color.white;
            line.endColor = Color.white;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void UpdateTrails()
        {
            if (meteor == null) return;
            float scale = Mathf.Lerp(1f, settings.WarningDiveTrailScale, diveStrength);
            float length = settings.WarningTrailLength * scale;
            var root = meteor.position + back * (settings.WarningMeteorRadius * 0.65f);
            float phase = (duration - RemainingSeconds) * 9f;
            if (fireTrail != null && coreTrail != null)
            {
                fireTrail.widthMultiplier = settings.WarningTrailWidth * Mathf.Lerp(1f, 1.3f, diveStrength);
                coreTrail.widthMultiplier = fireTrail.widthMultiplier * 0.3f;
                for (int i = 0; i < fireTrail.positionCount; i++)
                {
                    float t = i / (fireTrail.positionCount - 1f);
                    var flutter = (trailSide * Mathf.Sin(phase - t * 12f) + trailUp * (Mathf.Sin(phase * 0.7f - t * 8f) * 0.5f))
                        * (settings.WarningTrailWobble * t * t);
                    fireTrail.SetPosition(i, root + back * (length * t) + flutter);
                    coreTrail.SetPosition(i, root + back * (length * t * 0.72f) + flutter * 0.4f);
                }
            }
            if (smokeTrail != null) smokeTrail.transform.position = root;
            if (sparks != null)
            {
                sparks.transform.position = root;
                var emission = sparks.emission;
                emission.rateOverTime = settings.WarningSparksPerSecond * Mathf.Lerp(1f, 2.5f, diveStrength);
            }
            rockMaterial.SetColor(EmissionColor, Color.white * (settings.WarningRockEmission * Mathf.Lerp(1f, 1.3f, diveStrength)));
            rockMaterial.SetColor("_LeadingHeatColor", settings.WarningRockLeadingHeat * Mathf.Lerp(1f, 1.5f, diveStrength));
        }

        private float GroundY(Vector2 point, float fallback)
        {
            if (settings == null) return fallback;
            var origin = new Vector3(point.x, 200f, point.y);
            float best = float.NegativeInfinity;
            float y = fallback;
            // Buildings have flat roofs (normal.y ~ 1) just like ground, so the normal filter alone cannot tell
            // them apart. The ground is the deepest horizontal surface along the ray, so pick the farthest hit.
            foreach (var hit in Physics.RaycastAll(origin, Vector3.down, 400f, settings.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != null || hit.normal.y < 0.7f || hit.distance <= best) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return y;
        }

        private static Material MakeUnlitMaterial(Color color)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return null;
            var material = new Material(shader) { hideFlags = HideFlags.DontSave };
            material.color = color;
            return material;
        }

        private Material MakeSkyMaterial(Color color, bool lit, bool transparent)
        {
            var material = new Material(settings.SkyMaterial) { hideFlags = HideFlags.DontSave };
            material.SetColor(BaseColor, color);
            material.SetFloat("_Lit", lit ? 1f : 0f);
            material.SetColor(EmissionColor, lit ? Color.black : color * 0.2f);
            if (transparent)
            {
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            return material;
        }

        // A soft orange core for the wide halo sprite.
        private static Texture2D BuildGlowTexture()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MeteorWarningGlow",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float distance = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    float alpha = Mathf.Pow(1f - distance, 2.4f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private Material MakeMaterial(Color color, bool emissive)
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
            if (material.HasProperty(BaseColor)) material.SetColor(BaseColor, color);
            else if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
            if (emissive && material.HasProperty(EmissionColor))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor(EmissionColor, color * 0.7f);
            }
            return material;
        }

        private void OnDisable() => RestoreSkyView();

        private void OnDestroy()
        {
            RestoreSkyView();
            if (rockMesh != null) Destroy(rockMesh);
            if (rockMaterial != null) Destroy(rockMaterial);
            if (warningMaterial != null) Destroy(warningMaterial);
            if (fireMaterial != null) Destroy(fireMaterial);
            if (coreMaterial != null) Destroy(coreMaterial);
            if (smokeMaterial != null) Destroy(smokeMaterial);
            if (sparkMaterial != null) Destroy(sparkMaterial);
            if (beaconMaterial != null) Destroy(beaconMaterial);
            if (glowMaterial != null) Destroy(glowMaterial);
            if (glowSprite != null) Destroy(glowSprite);
            if (glowTexture != null) Destroy(glowTexture);
        }
    }
}
