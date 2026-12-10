using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Impact cues stay where the hit happened; they do not follow the launched rider.
    [DisallowMultipleComponent]
    public sealed class RiderIncidentVfx : MonoBehaviour
    {
        private const int VehicleFlecks = 12, ManholeJets = 8, ManholeRimPuffs = 15;
        private const string ParticleShader = "Sprites/Default";

        private static readonly Color32 HotFleck = new Color32(255, 200, 112, 255);
        private static readonly Color32 WarmFleck = new Color32(218, 135, 67, 255);
        private static readonly Color32 Steam = new Color32(185, 219, 225, 230);
        private static readonly Color32 RimDust = new Color32(197, 185, 161, 185);

        private Material material;
        private ParticleSystem roadFlecks, steamJets, rimDust, manholeSeep, punchStars, punchRings;
        private Material steamMaterial, punchStarMaterial, punchRingMaterial;
        private bool shaderUnavailable;

        internal static void PlayVehicleHit(RiderMotor rider, Collision collision, Vector3 direction)
        {
            var point = collision.contactCount > 0 ? collision.GetContact(0).point : rider.transform.position;
            var fx = For(rider);
            if (fx == null) return;
            var particles = fx.roadFlecks;
            if (particles == null)
                fx.roadFlecks = particles = fx.CreateSystem("Vehicle impact flecks", ParticleSystemRenderMode.Stretch, .20f, 48);
            if (particles == null) return;

            var heading = Vector3.ProjectOnPlane(direction, Vector3.up);
            heading = heading.sqrMagnitude > .01f ? heading.normalized : rider.transform.forward;
            var side = Vector3.Cross(Vector3.up, heading);
            StartIfNeeded(particles);
            for (int i = 0; i < VehicleFlecks; i++)
            {
                float spread = i / (VehicleFlecks - 1f) * 2f - 1f;
                float rhythm = (i * 7 % VehicleFlecks) / (float)(VehicleFlecks - 1);
                var velocity = heading * Mathf.Lerp(3.4f, 6.4f, rhythm)
                    + side * (spread * 3.1f) + Vector3.up * Mathf.Lerp(.4f, 1.35f, rhythm);
                Emit(particles, point + side * spread * .23f + Vector3.up * .11f, velocity,
                    Mathf.Lerp(.30f, .46f, 1f - rhythm), Mathf.Lerp(.10f, .17f, rhythm),
                    i % 3 == 0 ? HotFleck : WarmFleck);
            }
        }

        internal static bool PlayManholeBurst(RiderMotor rider, Vector3 point, Vector3 up)
        {
            var fx = For(rider);
            if (fx == null) return false;
            if (fx.steamJets == null)
                fx.steamJets = fx.CreateSteamSystem("Manhole steam jet", -.10f, 32);
            if (fx.rimDust == null)
                fx.rimDust = fx.CreateSteamSystem("Manhole expanding dust rim", 0f, 48);
            if (fx.steamJets == null || fx.rimDust == null) return false;

            var right = Vector3.Cross(up, Vector3.forward);
            if (right.sqrMagnitude < .01f) right = Vector3.Cross(up, Vector3.right);
            right.Normalize();
            var forward = Vector3.Cross(right, up);
            StartIfNeeded(fx.steamJets);
            for (int i = 0; i < ManholeJets; i++)
            {
                var radial = Radial(i, ManholeJets, right, forward);
                float rhythm = (i * 3 % ManholeJets) / (float)(ManholeJets - 1);
                Emit(fx.steamJets, point + up * .14f + radial * .16f,
                    up * Mathf.Lerp(3.3f, 5.5f, rhythm) + radial * Mathf.Lerp(.38f, 1.05f, rhythm),
                    Mathf.Lerp(.30f, .56f, rhythm), Mathf.Lerp(.52f, .86f, rhythm), Steam);
            }

            StartIfNeeded(fx.rimDust);
            for (int i = 0; i < ManholeRimPuffs; i++)
            {
                var radial = Radial(i, ManholeRimPuffs, right, forward);
                float rhythm = (i * 7 % ManholeRimPuffs) / (float)(ManholeRimPuffs - 1);
                Emit(fx.rimDust, point + up * .14f + radial * .68f,
                    radial * Mathf.Lerp(1.45f, 2.30f, rhythm) + up * .21f,
                    Mathf.Lerp(.28f, .58f, rhythm), Mathf.Lerp(.39f, .64f, rhythm), RimDust);
            }
            return true;
        }

        internal static void PlayManholeSeep(RiderMotor rider, Vector3 point, Vector3 up)
        {
            var fx = For(rider);
            if (fx == null) return;
            fx.manholeSeep ??= fx.CreateSteamSystem("Manhole rim seep", -.09f, 64);
            var system = fx.manholeSeep;
            if (system == null) return;
            var right = Vector3.Cross(up, Vector3.forward);
            if (right.sqrMagnitude < .01f) right = Vector3.Cross(up, Vector3.right);
            right.Normalize();
            var forward = Vector3.Cross(right, up);
            float angle = Time.time * 2.8f + point.x;
            var rim = right * Mathf.Cos(angle) + forward * Mathf.Sin(angle);
            StartIfNeeded(system);
            Emit(system, point + rim * .66f + up * .06f, up * .63f + rim * .21f,
                .53f, .34f, new Color32(220, 232, 229, 155));
        }

        private ParticleSystem CreateSteamSystem(string name, float gravity, int capacity)
        {
            var system = CreateSystem(name, ParticleSystemRenderMode.Billboard, gravity, capacity);
            if (system == null) return null;
            if (steamMaterial == null)
            {
                const int side = 32;
                var texture = new Texture2D(side, side, TextureFormat.RGBA32, false)
                    { name = "Soft steam", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var pixels = new Color32[side * side];
                for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                {
                    float u = (x + .5f) / side * 2f - 1f;
                    float v = (y + .5f) / side * 2f - 1f;
                    float distance = Mathf.Sqrt(u * u + v * v);
                    float lobes = .87f + .08f * Mathf.Cos(Mathf.Atan2(v, u) * 5f);
                    byte alpha = (byte)Mathf.RoundToInt(240f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.20f, lobes, distance))));
                    pixels[y * side + x] = new Color32(255, 255, 255, alpha);
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                steamMaterial = new Material(material) { name = "Manhole steam", mainTexture = texture, hideFlags = HideFlags.DontSave };
            }
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = steamMaterial;
            var size = system.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .38f), new Keyframe(1f, 1.35f)));
            return system;
        }

        internal static void PlayPunchContact(RiderMotor rider, Vector3 contact, Vector3 direction)
        {
            var fx = For(rider);
            if (fx == null) return;
            if (fx.punchStars == null)
            {
                fx.punchStars = fx.CreatePunchSystem(false, out fx.punchStarMaterial);
                if (fx.punchStars == null) return;
                fx.punchRings = fx.CreatePunchSystem(true, out fx.punchRingMaterial);
            }

            // Float just off the surface so the impact isn't hidden inside the target.
            Vector3 centre = contact + Vector3.up * .16f - direction * .09f;
            if (fx.punchRings != null)
            {
                StartIfNeeded(fx.punchRings);
                Emit(fx.punchRings, centre, Vector3.zero, .30f, 1.55f, new Color32(255, 191, 103, 225));
            }

            var stars = fx.punchStars;
            StartIfNeeded(stars);
            Color32 cream = new Color32(255, 239, 195, 255);
            Color32 amber = new Color32(255, 176, 78, 255);
            var side = Vector3.Cross(Vector3.up, direction).normalized;
            Emit(stars, centre - direction * .025f, Vector3.up * .4f, .28f, 1.02f, cream);
            for (int i = 0; i < 5; i++)
            {
                Vector3 ray = Radial(i, 5, side, Vector3.up);
                Emit(stars, centre + ray * .32f, ray * (i % 2 == 0 ? 2.9f : 2.3f),
                    i % 2 == 0 ? .23f : .29f, i % 2 == 0 ? .28f : .23f, i % 2 == 0 ? amber : cream);
            }
        }

        private ParticleSystem CreatePunchSystem(bool ring, out Material punchMaterial)
        {
            punchMaterial = null;
            var system = CreateSystem(ring ? "Punch contact ring" : "Punch contact stars",
                ParticleSystemRenderMode.Billboard, 0f, 64);
            if (system == null) return null;

            punchMaterial = new Material(material)
            {
                name = ring ? "Punch contact ring material" : "Punch contact star material",
                hideFlags = HideFlags.DontSave,
                mainTexture = BuildPunchTexture(ring)
            };
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = punchMaterial;
            renderer.sortingFudge = ring ? .08f : -.08f;
            var size = system.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, ring
                ? new AnimationCurve(new Keyframe(0f, .52f), new Keyframe(.36f, .87f), new Keyframe(1f, 1f))
                : new AnimationCurve(new Keyframe(0f, .89f), new Keyframe(.22f, 1f),
                    new Keyframe(.60f, .88f), new Keyframe(1f, 0f)));
            return system;
        }

        private static Texture2D BuildPunchTexture(bool ring)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = ring ? "Punch ring" : "Punch star",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = Mathf.Abs(((x + .5f) / size * 2f - 1f) * 1.13f);
                float v = Mathf.Abs(((y + .5f) / size * 2f - 1f) * 1.13f);
                float edge = ring ? .74f + Mathf.Abs(Mathf.Sqrt(u * u + v * v) - .83f) * 3.7f
                    : Mathf.Min(u + 2.80f * v, v + 2.80f * u);
                float fill = 1f - Mathf.InverseLerp(.79f, .86f, edge);
                byte alpha = (byte)Mathf.RoundToInt(255f * (1f - Mathf.InverseLerp(.98f, 1.045f, edge)));
                pixels[y * size + x] = new Color32((byte)Mathf.Lerp(66f, 255f, fill),
                    (byte)Mathf.Lerp(34f, 255f, fill), (byte)Mathf.Lerp(33f, 255f, fill), alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }


        private static RiderIncidentVfx For(RiderMotor rider)
        {
            if (rider == null || !rider.gameObject.activeInHierarchy) return null;
            return rider.TryGetComponent<RiderIncidentVfx>(out var fx) ? fx : rider.gameObject.AddComponent<RiderIncidentVfx>();
        }

        private static Vector3 Radial(int index, int count, Vector3 right, Vector3 forward)
        {
            float angle = index * (2f * Mathf.PI / count);
            return right * Mathf.Cos(angle) + forward * Mathf.Sin(angle);
        }

        private static void StartIfNeeded(ParticleSystem system)
        {
            if (!system.isPlaying) system.Play(false);
        }

        private static void Emit(ParticleSystem system, Vector3 point, Vector3 velocity, float lifetime, float size, Color32 color)
        {
            system.Emit(new ParticleSystem.EmitParams
            {
                position = point, velocity = velocity, startLifetime = lifetime, startSize = size, startColor = color
            }, 1);
        }

        private ParticleSystem CreateSystem(string label, ParticleSystemRenderMode mode, float gravity, int capacity)
        {
            if (shaderUnavailable) return null;
            if (material == null)
            {
                var shader = Shader.Find(ParticleShader);
                if (shader == null) { shaderUnavailable = true; return null; }
                material = new Material(shader) { name = "Rider impact cue material", hideFlags = HideFlags.DontSave };
            }

            var child = new GameObject(label);
            child.SetActive(false);
            child.transform.SetParent(transform, false);
            var system = child.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = .7f;
            main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = gravity;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f,
                new AnimationCurve(new Keyframe(0f, .80f), new Keyframe(.17f, 1f), new Keyframe(1f, 0f)));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.80f, .35f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = fade;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = mode;
            renderer.lengthScale = 2.7f;
            renderer.velocityScale = .09f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            child.SetActive(true);
            return system;
        }

        private static void DestroyTexturedMaterial(Material effectMaterial)
        {
            if (effectMaterial == null) return;
            Destroy(effectMaterial.mainTexture);
            Destroy(effectMaterial);
        }

        private void OnDestroy()
        {
            DestroyTexturedMaterial(punchStarMaterial);
            DestroyTexturedMaterial(punchRingMaterial);
            DestroyTexturedMaterial(steamMaterial);
            if (material != null) Destroy(material);
        }
    }
}
