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
        private ParticleSystem roadFlecks, steamJets, rimDust;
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
                fx.steamJets = fx.CreateSystem("Manhole steam jet", ParticleSystemRenderMode.Stretch, .45f, 24);
            if (fx.rimDust == null)
                fx.rimDust = fx.CreateSystem("Manhole expanding dust rim", ParticleSystemRenderMode.Billboard, 0f, 48);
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
                    up * Mathf.Lerp(4.4f, 6.6f, rhythm) + radial * .60f,
                    Mathf.Lerp(.35f, .54f, rhythm), Mathf.Lerp(.15f, .23f, rhythm), Steam);
            }

            StartIfNeeded(fx.rimDust);
            for (int i = 0; i < ManholeRimPuffs; i++)
            {
                var radial = Radial(i, ManholeRimPuffs, right, forward);
                float rhythm = (i * 7 % ManholeRimPuffs) / (float)(ManholeRimPuffs - 1);
                Emit(fx.rimDust, point + up * .14f + radial * .68f,
                    radial * Mathf.Lerp(1.45f, 2.30f, rhythm) + up * .21f,
                    Mathf.Lerp(.38f, .64f, rhythm), Mathf.Lerp(.19f, .34f, rhythm), RimDust);
            }
            return true;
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

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
