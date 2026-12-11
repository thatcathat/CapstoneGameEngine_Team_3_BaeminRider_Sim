using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Shared particles for the event visuals approved in Tools/IncidentViewer (events-after.js, events-medium-*.js). Presentation only: it
    // reads positions and never touches physics, timing or Unity's gameplay random numbers. It belongs to the scene
    // rather than to a hazard, so smoke and water can finish after the event itself has switched off.
    [DefaultExecutionOrder(1200)]
    [DisallowMultipleComponent]
    public sealed partial class IncidentFx : MonoBehaviour
    {
        internal enum Look
        {
            Puff, Rubble, Cube, Drop, Disc, Paper,
            Soft, Glow, Ring, Burst, Heart, Sparkle, Puddle, Streak, Spark, Beam,
            Feather, Alarm, Star, Tread, Halo,
            EmoteQuestion, EmoteNote, EmoteNotes, EmoteHeart, EmoteSpark, EmoteZed, EmoteMess, EmoteGloom, EmoteDrop, EmoteVein
        }
        // Size and fade over a particle's life. Once is drawn for a single frame by a caller that repeats it.
        internal enum Life { Steady, Puff, Rubble, Drop, Flash, Shock, Ripple, Heart, Twinkle, Spark, Wind, Fade, Once }
        // Trailing: a drop whose tail points back along its flight.
        internal enum Facing { Fixed, Velocity, Camera, Stretch, Trailing }

        internal struct Particle
        {
            public Vector3 position, velocity, size;
            public Quaternion rotation;
            public Color color, endColor;
            public float seconds, age, gravity, drag, angle, spin, floor, extra, endColorAt;
            public bool bounces, splashes;
            // A separate cinematic stage is shown by its own camera placement, not by rider distance.
            public bool ignoreDistanceCulling;
            public Life life;
            public Facing facing;
        }

        // Matches IncidentInstance in IncidentFx.hlsl.
        [StructLayout(LayoutKind.Sequential)]
        private struct Instance
        {
            public Vector3 position;
            public float extra;
            public Quaternion rotation;
            public Vector3 scale;
            public float unused;
            public Vector4 color;
        }

        private sealed class Batch
        {
            public Mesh mesh;
            public Material material;
            public Particle[] particles;
            public Instance[] instances;
            public GraphicsBuffer buffer;
            public int count;
            public float radius;
        }

        private static readonly int AmbientId = Shader.PropertyToID("_IncidentAmbient");
        private static readonly int SunId = Shader.PropertyToID("_IncidentSun");
        private static readonly int SunDirectionId = Shader.PropertyToID("_IncidentSunDirection");
        private static readonly int InstancesId = Shader.PropertyToID("_Instances");
        private static readonly int PictureId = Shader.PropertyToID("_MainTex");
        private static readonly Vector3 SpinAxis = new Vector3(1f, .4f, .2f).normalized;
        private const float BrightestLight = 1.1f;
        private static IncidentFx current;

        private Batch[] batches;
        private System.Random random;
        private Material waterMaterial;
        private Mesh waterMesh;
        private Light flashLight;
        private DeliverySession session;
        private Vector3 eye;
        private Quaternion gaze = Quaternion.identity;
        private bool ready, cleared;

        // Hazards call this while they load, so the pictures and meshes are never built in the middle of a hit.
        internal static IncidentFx For(Component owner)
        {
            if (owner == null) return null;
            if (current == null)
            {
                var root = new GameObject("Incident effects");
                if (owner.gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(root, owner.gameObject.scene);
                current = root.AddComponent<IncidentFx>();
            }
            return current.ready ? current : null;
        }

        private void Awake()
        {
            session = FindFirstObjectByType<DeliverySession>();
            random = new System.Random(7919);
            var meshShader = Resources.Load<Shader>("IncidentMesh");
            var spriteShader = Resources.Load<Shader>("IncidentSprite");
            var waterShader = Resources.Load<Shader>("IncidentWater");
            if (meshShader == null || spriteShader == null || waterShader == null || !meshShader.isSupported || !spriteShader.isSupported)
            {
                Debug.LogWarning("Incident effect shaders are unavailable; events keep their old visuals.", this);
                return;
            }

            batches = new Batch[(int)Look.EmoteVein + 1];
            AddMesh(Look.Puff, BuildPuff(), meshShader, 960, 0f);
            AddMesh(Look.Rubble, BuildSphere(0, true), meshShader, 160, 0f);
            AddMesh(Look.Cube, BuildCube(), meshShader, 192, 0f);
            AddMesh(Look.Drop, BuildSphere(2, false), meshShader, 640, .8f);
            AddMesh(Look.Disc, BuildTube(20, 1, .5f, .5f, 2f, true), meshShader, 8, .3f);
            AddMesh(Look.Paper, BuildCube(), meshShader, 128, 0f);
            var quad = BuildQuad();
            var soft = Draw(64, SoftPixel);
            var streak = Draw(32, StreakPixel);
            AddSprite(Look.Soft, quad, spriteShader, soft, 16, false, 1f);
            AddSprite(Look.Glow, quad, spriteShader, soft, 160, true, 0f);
            AddSprite(Look.Ring, quad, spriteShader, Draw(128, RingPixel), 200, false, .7f);
            AddSprite(Look.Burst, quad, spriteShader, Draw(256, BurstPixel), 24, false, 0f);
            AddSprite(Look.Heart, quad, spriteShader, Draw(64, HeartPixel), 48, false, .5f);
            AddSprite(Look.Sparkle, quad, spriteShader, Draw(64, SparklePixel), 96, true, 0f);
            AddSprite(Look.Puddle, quad, spriteShader, Draw(128, PuddlePixel), 8, false, 1f);
            AddSprite(Look.Streak, quad, spriteShader, streak, 32, false, .8f);
            AddSprite(Look.Spark, quad, spriteShader, Draw(4, _ => Color.white), 480, false, 0f);
            AddMesh(Look.Feather, BuildFeather(), meshShader, 96, 0f);
            AddSprite(Look.Alarm, quad, spriteShader, Draw(128, AlarmPixel), 16, false, 0f);
            AddSprite(Look.Star, quad, spriteShader, Draw(128, StarPixel), 48, false, 0f);
            AddSprite(Look.Tread, quad, spriteShader, Draw(64, TreadPixel), 64, false, 1f);
            AddSprite(Look.Halo, quad, spriteShader, Draw(128, RingPixel), 16, true, 0f);
            AddEmotes(quad, spriteShader);
            AddSprite(Look.Beam, BuildTube(32, 1, 1.25f, .35f, 5.5f, false), spriteShader, streak, 4, true, 0f);

            waterMesh = BuildTube(24, 36, 1f, 1f, 1f, false);
            waterMaterial = new Material(waterShader) { name = "Incident water", hideFlags = HideFlags.DontSave };
            var lamp = new GameObject("Incident flash light");
            lamp.transform.SetParent(transform, false);
            flashLight = lamp.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.range = 16f;
            flashLight.color = new Color(1f, .71f, .37f);
            flashLight.shadows = LightShadows.None;
            flashLight.enabled = false;
            ready = true;
        }

        private void AddMesh(Look look, Mesh mesh, Shader shader, int capacity, float gloss)
        {
            var material = new Material(shader) { name = "Incident " + look, hideFlags = HideFlags.DontSave };
            material.SetFloat("_Gloss", gloss);
            Add(look, mesh, material, capacity);
        }

        private void AddSprite(Look look, Mesh mesh, Shader shader, Texture2D picture, int capacity, bool additive, float sceneLight)
        {
            var material = new Material(shader) { name = "Incident " + look, hideFlags = HideFlags.DontSave };
            material.SetTexture(PictureId, picture);
            material.SetFloat("_SceneLight", sceneLight);
            material.SetFloat("_DestinationBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            // Marks on the ground go under the glows and stars.
            int order = look == Look.Puddle || look == Look.Soft || look == Look.Tread ? -2 : look == Look.Ring || look == Look.Streak ? -1 : 0;
            material.renderQueue = (int)RenderQueue.Transparent + order;
            Add(look, mesh, material, capacity);
        }

        private void Add(Look look, Mesh mesh, Material material, int capacity)
        {
            var batch = new Batch
            {
                mesh = mesh, material = material, particles = new Particle[capacity], instances = new Instance[capacity],
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, Marshal.SizeOf<Instance>()),
                radius = mesh.bounds.center.magnitude + mesh.bounds.extents.magnitude,
            };
            material.SetBuffer(InstancesId, batch.buffer);
            batches[(int)look] = batch;
        }

        // A full batch drops the new particle, like the rider's dust.
        internal void Emit(Look look, in Particle particle)
        {
            var batch = batches[(int)look];
            if (particle.life == Life.Once && SkipVisual(particle, batch.radius)) return;
            if (batch.count < batch.particles.Length) batch.particles[batch.count++] = particle;
        }

        private bool SkipVisual(in Particle particle, float meshRadius)
        {
            if (particle.ignoreDistanceCulling) return false;
            var settings = session != null ? session.DistanceSimulation : null;
            if (settings == null || !settings.SuspendHiddenVisuals || session.Player == null) return false;
            float scale = Mathf.Max(Mathf.Abs(particle.size.x), Mathf.Abs(particle.size.y), Mathf.Abs(particle.size.z));
            // Include stretched streaks and the full life-size range; keep elevated / large effects visible.
            float stretch = particle.facing == Facing.Stretch ? 2.7f : 1f;
            float extraLength = particle.facing == Facing.Stretch ? particle.velocity.magnitude * 0.09f : 0f;
            float radius = meshRadius * (scale * stretch + extraLength) + 2f;
            var offset = particle.position - settings.PlayerPosition(session.Player);
            float reach = settings.DetailDistance + radius;
            return offset.x * offset.x + offset.z * offset.z > reach * reach;
        }

        // Ends everything at once (settlement).
        internal static void Clear()
        {
            if (current == null || !current.ready) return;
            current.StopAllCoroutines();
            // Copies that were bouncing away would otherwise hang in the air.
            foreach (Transform child in current.transform)
                if (child != current.flashLight.transform) Destroy(child.gameObject);
            foreach (var batch in current.batches) batch.count = 0;
            current.flashLight.enabled = false;
        }

        private void LateUpdate()
        {
            if (!ready) return;
            // Time stands still behind the settlement screen, so nothing would ever fade there.
            if (session == null) session = FindFirstObjectByType<DeliverySession>();
            bool settled = session != null && session.IsSettled;
            if (settled && !cleared) Clear();
            cleared = settled;
            var lens = Camera.main;
            if (lens == null) return;
            eye = lens.transform.position;
            float dt = Time.deltaTime;
            var view = gaze = lens.transform.rotation;
            // The bend happens in the shader, so one generous box around the camera replaces exact bounds.
            var bounds = new Bounds(lens.transform.position, Vector3.one * 400f);
            SetLight();
            foreach (var batch in batches)
            {
                int alive = 0, drawn = 0;
                // Splashes may add rings while the drops are stepped, so the count is read again every time.
                for (int i = 0; i < batch.count; i++)
                {
                    var particle = batch.particles[i];
                    bool once = particle.life == Life.Once;
                    if (!once && !Step(ref particle, dt)) continue;
                    if (!once) batch.particles[alive++] = particle;
                    if (SkipVisual(particle, batch.radius)) continue;
                    batch.instances[drawn++] = Picture(particle, view);
                }
                batch.count = alive;
                if (drawn == 0) continue;
                batch.buffer.SetData(batch.instances, 0, 0, drawn);
                var settings = new RenderParams(batch.material)
                { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderMeshPrimitives(settings, batch.mesh, 0, drawn);
            }
        }

        private static void SetLight()
        {
            var ambient = RenderSettings.ambientLight.linear;
            var sun = RenderSettings.sun;
            bool shining = sun != null && sun.isActiveAndEnabled;
            var direct = shining ? sun.color.linear * sun.intensity : Color.black;
            // White steam must keep its shading at noon instead of burning out.
            float scale = Mathf.Min(1f, BrightestLight / Mathf.Max(.001f, (ambient + direct).maxColorComponent));
            Shader.SetGlobalVector(AmbientId, ambient * scale);
            Shader.SetGlobalVector(SunId, direct * scale);
            Shader.SetGlobalVector(SunDirectionId, shining ? -sun.transform.forward : Vector3.up);
        }

        private bool Step(ref Particle particle, float dt)
        {
            particle.age += dt;
            if (particle.age >= particle.seconds) return false;
            particle.velocity.y -= 9.81f * particle.gravity * dt;
            if (particle.drag > 0f) particle.velocity *= Mathf.Max(0f, 1f - particle.drag * dt);
            particle.position += particle.velocity * dt;
            particle.angle += particle.spin * dt;
            if (!particle.splashes && !particle.bounces || particle.position.y >= particle.floor) return true;
            particle.position.y = particle.floor;
            if (particle.splashes)
            {
                if (particle.facing == Facing.Trailing) Splash(particle.position, particle.size.x);
                else if (R() < .55f) Ripple(particle.position);
                return false;
            }
            particle.velocity = new Vector3(particle.velocity.x * .6f, particle.velocity.y * -.35f, particle.velocity.z * .6f);
            return true;
        }

        private static Instance Picture(in Particle particle, Quaternion view)
        {
            float t = particle.life == Life.Once ? 0f : particle.age / particle.seconds;
            var size = particle.size * Size(particle.life, t);
            var rotation = particle.rotation;
            switch (particle.facing)
            {
                case Facing.Fixed:
                    if (particle.angle != 0f) rotation *= Quaternion.AngleAxis(particle.angle * Mathf.Rad2Deg, SpinAxis);
                    break;
                case Facing.Velocity:
                    rotation = Quaternion.FromToRotation(Vector3.forward, particle.velocity);
                    break;
                case Facing.Camera:
                    rotation = view * Quaternion.AngleAxis(particle.angle * Mathf.Rad2Deg, Vector3.forward);
                    break;
                case Facing.Trailing:
                    var fall = Quaternion.Inverse(view) * particle.velocity;
                    rotation = view * Quaternion.AngleAxis(Mathf.Atan2(fall.x, -fall.y) * Mathf.Rad2Deg, Vector3.forward);
                    break;
                case Facing.Stretch:
                    var across = Quaternion.Inverse(view) * particle.velocity;
                    rotation = view * Quaternion.AngleAxis(Mathf.Atan2(across.y, across.x) * Mathf.Rad2Deg, Vector3.forward);
                    size.x = size.x * 2.7f + particle.velocity.magnitude * .09f;
                    break;
            }
            var color = particle.endColorAt > 0f
                ? Color.Lerp(particle.color, particle.endColor, Smooth(0f, 1f, t / particle.endColorAt)) : particle.color;
            color.a = particle.color.a * Fade(particle.life, t);
            return new Instance
            { position = particle.position, extra = particle.extra, rotation = rotation, scale = size, color = color };
        }

        internal static float Size(Life life, float t)
        {
            switch (life)
            {
                case Life.Puff:
                    return t < .22f ? Ease(.25f, 1f, 0f, .22f, t) : t < .55f ? Ease(1f, .92f, .22f, .55f, t) : Ease(.92f, 0f, .55f, 1f, t);
                case Life.Rubble: return Ease(1f, 0f, .8f, 1f, t);
                case Life.Drop: return t < .1f ? Ease(.6f, 1f, 0f, .1f, t) : 1f;
                case Life.Flash: return t < .25f ? Ease(.5f, 1f, 0f, .25f, t) : Ease(1f, 0f, .25f, 1f, t);
                case Life.Shock: return 1f - (1f - t) * (1f - t) * (1f - t);
                case Life.Ripple: return Ease(.2f, 1f, 0f, 1f, t);
                case Life.Heart: return t < .18f ? Ease(0f, 1f, 0f, .18f, t) : Ease(1f, .6f, .18f, 1f, t);
                case Life.Twinkle: return t < .35f ? Ease(0f, 1f, 0f, .35f, t) : Ease(1f, 0f, .35f, 1f, t);
                case Life.Wind: return t < .3f ? Ease(.3f, 1f, 0f, .3f, t) : Ease(1f, .2f, .3f, 1f, t);
                case Life.Spark: return t < .17f ? Ease(.8f, 1f, 0f, .17f, t) : Ease(1f, 0f, .17f, 1f, t);
                default: return 1f;
            }
        }

        private static float Fade(Life life, float t)
        {
            switch (life)
            {
                case Life.Shock: return 1f - t * t;
                case Life.Heart: return 1f - Smooth(.7f, 1f, t);
                case Life.Fade: return 1f - t;
                case Life.Wind:
                case Life.Ripple:
                case Life.Spark: return t < .35f ? Ease(1f, .8f, 0f, .35f, t) : Ease(.8f, 0f, .35f, 1f, t);
                default: return 1f;
            }
        }

        internal static float Smooth(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private static float Ease(float a, float b, float from, float to, float t) => Mathf.Lerp(a, b, Smooth(from, to, t));

        // 0..1 around a level circle.
        internal static Vector3 Around(float turn)
            => new Vector3(Mathf.Cos(turn * 2f * Mathf.PI), 0f, Mathf.Sin(turn * 2f * Mathf.PI));

        private float R() => (float)random.NextDouble();
        private float R(float min, float max) => Mathf.Lerp(min, max, R());
        private Vector3 Outward(float height) => new Vector3(R() - .5f, R() * height, R() - .5f).normalized;

        private static Color Tone(int r, int g, int b, float alpha = 1f)
        {
            var color = new Color(r / 255f, g / 255f, b / 255f).linear;
            color.a = alpha;
            return color;
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
            if (batches != null)
                foreach (var batch in batches)
                {
                    if (batch == null) continue;
                    batch.buffer.Dispose();
                    // Pictures loaded from the project are not ours to destroy.
                    var picture = batch.material.HasProperty(PictureId) ? batch.material.GetTexture(PictureId) : null;
                    if (picture != null && (picture.hideFlags & HideFlags.DontSave) != 0) Destroy(picture);
                    Destroy(batch.material);
                    Destroy(batch.mesh);
                }
            if (foodBag != null) Destroy(foodBag);
            if (waterMesh != null) Destroy(waterMesh);
            if (waterMaterial != null) Destroy(waterMaterial);
        }
    }
}
