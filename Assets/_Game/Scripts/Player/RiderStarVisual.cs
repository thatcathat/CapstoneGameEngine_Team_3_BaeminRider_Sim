using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Presentation only (팀 메모 12/10: "무적 그 슈퍼마리오 별먹은거처럼 효과(이펙트만)"). While 무적 질주 runs, the rider's
    // body flashes through the rainbow (each part a little further round the colour wheel) and sparkles scatter around
    // it and stay behind as it runs on. For the last second the flashing and the colour turn slow down and the colour
    // blinks on and off, so the end can be seen coming. Sound and music are untouched; the colours and the sparkle are
    // made here, nothing is borrowed. It only reads RiderMotor. The colours go in through a MaterialPropertyBlock per
    // material slot, removed again when the run ends: the materials stay shared and as they were, and the vehicle, the
    // jetpack and the umbrella keep their own showing and hiding (they flash along while shown). The parts are found
    // anew each run among every mesh renderer under the rider, not by name or bone, so a new rider model works as is.
    // Added to every rider when a scene loads, so no scene or prefab has to change.
    [DisallowMultipleComponent]
    public sealed class RiderStarVisual : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // Test values: rainbow turns and flashes per second, and the same for the last EndSeconds. Flashes stay at 4 a second
        // or fewer (12/10 사용자 결정, photosensitivity: the usual limit is 3 a second for large areas; the rider is small).
        public const float HueTurns = 2.2f, Flashes = 4f, EndSeconds = 1f, EndHueTurns = 0.6f, EndFlashes = 2f;
        // How far the rainbow takes the colour, the bright beat (above 1 lights the part up), and how far round the
        // colour wheel the parts sit: feet to head across HeightSpread, each material slot SlotSpread further.
        private const float Mix = 0.85f, Bright = 1.75f, Saturation = 1f, HeightSpread = 0.5f, SlotSpread = 0.13f;
        private const float SparklesPerSecond = 72f, EndSparkleShare = 0.45f;

        private RiderMotor motor;
        private Rigidbody body;
        private readonly List<Renderer> parts = new List<Renderer>(24);
        private readonly List<Color[]> originals = new List<Color[]>(24);
        private readonly List<float> partHues = new List<float>(24);
        private MaterialPropertyBlock block;
        private ParticleSystem sparkles;
        private Material sparkleMaterial;
        private float hue, flash, owed;

        public bool IsFlashing { get; private set; }
        // Flashes per second now (0 when off): the checks read the slow-down before the end.
        public float FlashRate { get; private set; }
        public int TintedParts => IsFlashing ? parts.Count : 0;
        public IReadOnlyList<Renderer> Parts => parts;
        public int SparklesAlive => sparkles != null ? sparkles.particleCount : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallOnLoad()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToRiders();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToRiders();

        private static void AddToRiders()
        {
            foreach (var rider in FindObjectsByType<RiderMotor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!rider.TryGetComponent<RiderStarVisual>(out _)) rider.gameObject.AddComponent<RiderStarVisual>();
        }

        private void Awake()
        {
            motor = GetComponent<RiderMotor>();
            body = GetComponent<Rigidbody>();
            block = new MaterialPropertyBlock();
        }

        private void LateUpdate()
        {
            bool on = motor != null && motor.IsUnstoppable;
            if (on && !IsFlashing) Begin();
            else if (!on && IsFlashing) End();
            if (!on) return;
            float left = motor.SkillSecondsLeft(GrowthNode.Unstoppable), ending = Mathf.Clamp01(1f - left / EndSeconds);
            float dt = Time.deltaTime;
            FlashRate = Mathf.Lerp(Flashes, EndFlashes, ending);
            hue = Mathf.Repeat(hue + dt * Mathf.Lerp(HueTurns, EndHueTurns, ending), 1f);
            flash = Mathf.Repeat(flash + dt * FlashRate, 1f);
            // A sharp bright beat in every flash; near the end the other half of each flash fades to the rider's own colours.
            float beat = flash < 0.5f ? 1f : 0f;
            float mix = ending > 0f && beat == 0f ? Mix * (1f - ending) : Mix;
            Tint(mix, Mathf.Lerp(1f, Bright, beat));
            Sparkle(dt * SparklesPerSecond * Mathf.Lerp(1f, EndSparkleShare, ending));
        }

        private void OnDisable()
        {
            if (IsFlashing) End();
        }

        private void OnDestroy()
        {
            if (sparkleMaterial == null) return;
            Destroy(sparkleMaterial.mainTexture);
            Destroy(sparkleMaterial);
        }

        // Every mesh under the rider whose material has a base colour, the hidden ones too (a vehicle or the jetpack may
        // show during the run). Particles, lines and text are left alone.
        private void Begin()
        {
            parts.Clear();
            originals.Clear();
            foreach (var part in GetComponentsInChildren<Renderer>(true))
            {
                if (!(part is MeshRenderer || part is SkinnedMeshRenderer)) continue;
                var materials = part.sharedMaterials;
                var colors = new Color[materials.Length];
                bool coloured = false;
                for (int i = 0; i < colors.Length; i++)
                {
                    bool has = materials[i] != null && materials[i].HasProperty(BaseColorId);
                    colors[i] = has ? materials[i].GetColor(BaseColorId) : Color.white;
                    coloured |= has;
                }
                if (!coloured) continue;
                parts.Add(part);
                originals.Add(colors);
            }
            var reach = BodyBounds();
            partHues.Clear();
            foreach (var part in parts)
                partHues.Add(Mathf.InverseLerp(reach.min.y, reach.max.y, part.bounds.center.y) * HeightSpread);
            if (sparkles == null) sparkles = StarSparkles.Create(transform, out sparkleMaterial);
            IsFlashing = true;
        }

        private void End()
        {
            foreach (var part in parts)
            {
                if (part == null) continue;
                for (int i = 0; i < part.sharedMaterials.Length; i++) part.SetPropertyBlock(null, i);
                part.SetPropertyBlock(null);
            }
            IsFlashing = false;
            FlashRate = 0f;
        }

        private void Tint(float mix, float bright)
        {
            for (int p = 0; p < parts.Count; p++)
            {
                var part = parts[p];
                if (part == null) continue;
                var colors = originals[p];
                for (int i = 0; i < colors.Length; i++)
                {
                    var rainbow = Color.HSVToRGB(Mathf.Repeat(hue + partHues[p] + i * SlotSpread, 1f), Saturation, 1f) * bright;
                    var color = Color.Lerp(colors[i], rainbow, mix);
                    color.a = colors[i].a;
                    block.SetColor(BaseColorId, color);
                    part.SetPropertyBlock(block, i);
                }
            }
        }

        // Around the body (its drawn bounds, so a giant rider gets a wider ring), drifting out and up a little; they stay
        // where they were let go, so a running rider leaves them behind.
        private void Sparkle(float count)
        {
            if (sparkles == null) return;
            owed += count;
            if (owed < 1f) return;
            var bounds = BodyBounds();
            var lag = body != null ? -Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up) * 0.15f : Vector3.zero;
            float scale = Mathf.Clamp(bounds.size.y / 1.8f, 0.6f, 3f);
            for (; owed >= 1f; owed -= 1f)
            {
                float angle = Random.value * Mathf.PI * 2f;
                var around = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var at = bounds.center + Vector3.Scale(around, new Vector3(bounds.extents.x, 0f, bounds.extents.z)) * Random.Range(0.9f, 1.3f)
                    + Vector3.up * (bounds.extents.y * Random.Range(-0.85f, 0.95f));
                var velocity = around * Random.Range(0.3f, 1.1f) + Vector3.up * Random.Range(0.2f, 0.9f) + lag;
                var color = Random.value < 0.2f ? Color.white : Color.HSVToRGB(Random.value, 0.55f, 1f);
                StarSparkles.Emit(sparkles, at, velocity, Random.Range(0.22f, 0.42f) * scale, color);
            }
        }

        private Bounds BodyBounds()
        {
            bool any = false;
            var bounds = new Bounds(transform.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
            foreach (var part in parts)
            {
                if (!(part is SkinnedMeshRenderer) || !part.gameObject.activeInHierarchy) continue;
                if (!any) { bounds = part.bounds; any = true; }
                else bounds.Encapsulate(part.bounds);
            }
            return bounds;
        }
    }
}
