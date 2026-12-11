using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace DeliveryRider
{
    // What the two scenes about the debt share: the prologue of a new game (DebtPrologue) and the ending once the debt is
    // paid (DebtPayoff). Their people, props, marks, comic words and camera; no story of its own. Every picture is worked
    // out from the time alone.
    // Places and turns are written as in Tools/IncidentViewer, whose z points at the viewer; Along and Turn are the only
    // places that mirror them into Unity.
    public abstract partial class DebtScene : MonoBehaviour
    {
        // A comic sound: when, its picture and that picture's drawn width, its place on screen (centre 0, edges 1), size
        // and tilt.
        protected struct Word { public float start, x, y, size, tilt, width; public string picture; public RawImage view; }

        // How far out of the rider's house the preview's street scene has its z = 0.
        protected const float StreetLine = 8.08f;
        protected static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        protected static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), BaseMapId = Shader.PropertyToID("_BaseMap");
        protected static readonly int EmissionId = Shader.PropertyToID("_EmissionColor"), EmissionMapId = Shader.PropertyToID("_EmissionMap");
        protected static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness"), MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly Color Dust = new Color32(236, 228, 210, 255);

        protected Camera lens;
        protected IncidentFx fx;
        protected Shader lit;
        protected float time;
        protected Transform clock, coin;
        protected SpriteRenderer rays;
        protected RectTransform screen;
        protected PrologueIris iris;
        protected Image cover;
        private readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        private readonly Dictionary<uint, Material> paints = new Dictionary<uint, Material>();
        private readonly List<Renderer> movedAside = new List<Renderer>();
        private readonly Transform[] bells = new Transform[2];
        private Transform longHand, shortHand, hammer;
        private CurvedWorld bend;
        private Vector3 lensPosition;
        private Quaternion lensRotation;
        private float lensFov, lensNear;
        private bool lensTaken;

        // ---- From the preview's right-handed space to Unity's
        protected static Vector3 Along(float x, float y, float z) => new Vector3(x, y, -z);
        // The street scene faces the house front, which looks along the world's -x.
        protected static Vector3 StreetWay(float x, float y, float z) => new Vector3(-z, y, -x);
        protected static Quaternion Turn(float x, float y, float z) => Spin(x, Vector3.left) * Spin(y, Vector3.down) * Spin(z, Vector3.forward);
        protected static Quaternion Spin(float radians, Vector3 axis) => Quaternion.AngleAxis(radians * Mathf.Rad2Deg, axis);

        // ---- Shapes and paints
        protected static Color32 Hex(uint color) => new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);

        protected Material Paint(uint color)
        {
            if (!paints.TryGetValue(color, out var material)) paints[color] = material = NewPaint(Hex(color), 0f, null);
            return material;
        }

        protected Material NewPaint(Color color, float glow, Texture2D picture)
        {
            var material = Keep(new Material(lit) { name = "Prologue paint" });
            material.SetColor(BaseColorId, color);
            material.SetFloat(SmoothnessId, .1f);
            material.SetFloat(MetallicId, 0f);
            if (picture != null) material.SetTexture(BaseMapId, picture);
            if (glow <= 0f) return material;
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor(EmissionId, color.linear * glow);
            if (picture != null) material.SetTexture(EmissionMapId, picture);
            return material;
        }

        // Shines by itself, whatever the light.
        protected Material Bright(uint color)
        {
            var material = NewPaint(Hex(color), 1f, null);
            material.SetColor(BaseColorId, Color.black);
            return material;
        }

        protected T Keep<T>(T item) where T : UnityEngine.Object { made.Add(item); return item; }

        protected static Transform Group(Transform parent, string label, float x, float y, float z)
        {
            var group = new GameObject(label).transform;
            group.SetParent(parent, false);
            group.localPosition = Along(x, y, z);
            return group;
        }

        protected static Transform Shape(PrimitiveType type, Transform parent, Vector3 size, float x, float y, float z, Material material, bool shadow)
        {
            var part = GameObject.CreatePrimitive(type);
            DestroyImmediate(part.GetComponent<Collider>()); // Only to be seen.
            Dress(part.GetComponent<MeshRenderer>(), material, shadow);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = Along(x, y, z);
            part.transform.localScale = size;
            return part.transform;
        }

        protected static void Dress(MeshRenderer view, Material material, bool shadow)
        {
            view.sharedMaterial = material;
            view.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            view.lightProbeUsage = LightProbeUsage.Off;
            view.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        protected static Transform Box(Transform parent, float w, float h, float d, float x, float y, float z, Material material, bool shadow = true)
            => Shape(PrimitiveType.Cube, parent, new Vector3(w, h, d), x, y, z, material, shadow);
        protected Transform Box(Transform parent, float w, float h, float d, float x, float y, float z, uint color, bool shadow = true)
            => Box(parent, w, h, d, x, y, z, Paint(color), shadow);
        protected Transform Ball(Transform parent, Vector3 size, float x, float y, float z, Material material)
            => Shape(PrimitiveType.Sphere, parent, size, x, y, z, material, true);

        protected Transform Tube(Transform parent, float foot, float top, float height, float x, float y, float z, uint color, bool shadow = true)
            => Solid(parent, "Tube", Keep(IncidentFx.BuildTube(24, 1, foot, top, height, true)), x, y, z, Paint(color), shadow);

        protected static Transform Solid(Transform parent, string label, Mesh mesh, float x, float y, float z, Material material, bool shadow)
        {
            var part = Group(parent, label, x, y, z);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            Dress(part.gameObject.AddComponent<MeshRenderer>(), material, shadow);
            return part;
        }

        // Pixels counted from the top left, as on the preview's canvas.
        protected Texture2D Picture(int width, int height, Func<int, int, Color32> pixel)
        {
            var picture = Keep(new Texture2D(width, height, TextureFormat.RGBA32, true)
                { name = "Prologue picture", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave });
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) pixels[(height - 1 - y) * width + x] = pixel(x, y);
            picture.SetPixels32(pixels);
            picture.Apply(true, true);
            return picture;
        }

        // An unlit see-through picture, one metre wide before scaling.
        protected SpriteRenderer Cutout(Transform parent, string label, Texture2D picture)
        {
            var view = Group(parent, label, 0f, 0f, 0f).gameObject.AddComponent<SpriteRenderer>();
            view.sprite = Keep(Sprite.Create(picture, new Rect(0f, 0f, picture.width, picture.height), Vector2.one * .5f, picture.width, 0, SpriteMeshType.FullRect));
            return view;
        }

        // ---- People
        // The old man of the streets (Npc3). The town's people are loaded with the scene, so no link of its own is needed.
        protected static GameObject FindElder()
        {
            GameObject found = null;
            foreach (var model in Resources.FindObjectsOfTypeAll<CharacterRagdoll>())
            {
                if (!HasController(model, "Npc3")) continue;
                found = model.gameObject;
                // The untouched prefab rather than someone already walking about.
                if (!found.scene.IsValid()) break;
            }
            return found;
        }

        protected static bool HasController(Component model, string name)
        {
            var animator = model.GetComponentInChildren<Animator>(true);
            return animator != null && animator.runtimeAnimatorController != null && animator.runtimeAnimatorController.name == name;
        }

        protected static GameObject Copy(GameObject model, Transform parent)
        {
            var copy = Instantiate(model, parent, false);
            copy.transform.localPosition = Vector3.zero;
            return copy;
        }

        // A copy of a model to act with; prepare changes the copy before its scripts are removed.
        protected Performer Cast(string label, GameObject model, Transform parent, Action<GameObject> prepare = null)
        {
            var root = Group(parent, label, 0f, 0f, 0f);
            root.gameObject.SetActive(false); // The copy's scripts are removed before any of them can start.
            var body = Group(root, "Body", 0f, 0f, 0f);
            var copy = Copy(model, body);
            prepare?.Invoke(copy);
            return new Performer(root, body, copy);
        }

        // ---- Props of both scenes
        protected void BuildClock(Transform parent)
        {
            clock = Group(parent, "Alarm clock", 0f, 0f, 0f);
            Tube(clock, .3f, .3f, .16f, 0f, 0f, 0f, 0xd8452f).localRotation = Turn(0f, 0f, Mathf.PI / 2f);
            var face = Cutout(clock, "Face", Picture(256, 256, (x, y) =>
            {
                var at = new Vector2(x - 127.5f, y - 127.5f);
                float step = Mathf.PI / 6f, hour = Mathf.Round(Mathf.Atan2(at.x, -at.y) / step);
                var mark = new Vector2(Mathf.Sin(hour * step), -Mathf.Cos(hour * step)) * 98f;
                float size = Mathf.RoundToInt(hour) % 3 == 0 ? 12f : 6f;
                Color color = Color.Lerp(Hex(0x23303a), Hex(0xfffdf5), Mathf.Clamp01((at - mark).magnitude - size));
                color.a = Mathf.Clamp01(127f - at.magnitude);
                return color;
            })).transform;
            face.localPosition = Along(.085f, 0f, 0f);
            face.localRotation = Turn(0f, Mathf.PI / 2f, 0f);
            face.localScale = Vector3.one * .51f;
            longHand = Group(clock, "Long hand", .095f, 0f, 0f);
            Box(longHand, .012f, .2f, .025f, 0f, .1f, 0f, 0x23303a, false);
            shortHand = Group(clock, "Short hand", .095f, 0f, 0f);
            Box(shortHand, .012f, .13f, .035f, 0f, .065f, 0f, 0x23303a, false);
            for (int i = 0; i < bells.Length; i++)
            {
                int side = i * 2 - 1;
                bells[i] = Ball(clock, new Vector3(.26f, .2f, .26f), 0f, .28f, side * .17f, Paint(0xf0c04a));
                bells[i].localRotation = Turn(side * .55f, 0f, 0f);
                Tube(clock, .025f, .025f, .14f, 0f, -.3f, side * .16f, 0x555555).localRotation = Turn(-side * .5f, 0f, 0f);
            }
            hammer = Box(clock, .04f, .13f, .04f, 0f, .36f, 0f, 0x555555);
        }

        protected void RunClock(float at)
        {
            longHand.localRotation = Turn(-at * 14f, 0f, 0f);
            shortHand.localRotation = Turn(-at * 1.6f, 0f, 0f);
            hammer.localPosition = Along(0f, .36f, Mathf.Sin(at * 90f) * .06f);
            for (int i = 0; i < bells.Length; i++)
                bells[i].localPosition = Along(0f, .28f + Mathf.Abs(Mathf.Sin(at * 60f + i)) * .02f, (i * 2 - 1) * .17f);
        }

        protected void BuildCoin(Transform parent)
        {
            coin = Group(parent, "Last coin", 0f, 0f, 0f);
            Tube(coin, .085f, .085f, .022f, 0f, 0f, 0f, 0xe9a552).localRotation = Turn(Mathf.PI / 2f, 0f, 0f);
            Tube(coin, .06f, .06f, .028f, 0f, 0f, 0f, 0xf6c987).localRotation = Turn(Mathf.PI / 2f, 0f, 0f);
        }

        protected void BuildRays(Transform parent)
        {
            rays = Cutout(parent, "Rays", Picture(512, 512, (x, y) =>
            {
                var at = new Vector2(x - 255.5f, y - 255.5f);
                float part = Mathf.Repeat(Mathf.Atan2(at.y, at.x), 2f * Mathf.PI / 14f), far = at.magnitude / 256f;
                float edge = Mathf.Clamp01(Mathf.Min(part, .24f - part) * at.magnitude + .5f);
                return new Color(1f, Mathf.Lerp(.94f, .88f, far), Mathf.Lerp(.67f, .47f, far), .95f * Mathf.Clamp01(1f - far) * edge);
            }));
        }

        // ---- The town and the camera, borrowed and given back
        protected void HideAll(Component item)
        {
            foreach (var part in item.GetComponentsInChildren<Renderer>())
            {
                if (part.forceRenderingOff) continue;
                part.forceRenderingOff = true;
                movedAside.Add(part);
            }
        }

        protected void TakeLens()
        {
            lensTaken = true;
            lensPosition = lens.transform.position;
            lensRotation = lens.transform.rotation;
            lensFov = lens.fieldOfView;
            lensNear = lens.nearClipPlane;
            lens.nearClipPlane = .05f;
            // Flat meanwhile: the world's bend would move the shapes but not the flat pictures and letters on them.
            bend = lens.GetComponent<CurvedWorld>();
            if (bend != null) bend.enabled = false;
        }

        // A narrow window still shows both sides of each picture.
        protected void SetFov(float fov)
            => lens.fieldOfView = lens.aspect < 1.5f ? 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * 1.5f / lens.aspect) : fov;

        protected void Release()
        {
            foreach (var part in movedAside) if (part != null) part.forceRenderingOff = false;
            foreach (var item in made) if (item != null) Destroy(item);
            if (lens == null || !lensTaken) return;
            if (bend != null) bend.enabled = true;
            lens.transform.SetPositionAndRotation(lensPosition, lensRotation);
            lens.fieldOfView = lensFov;
            lens.nearClipPlane = lensNear;
        }

        protected static bool SkipPressed() => Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame
            || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        // ---- Timing
        protected static float Smooth(float from, float to, float value) => IncidentFx.Smooth(from, to, value);
        // Up between the first two times, down again between the last two.
        protected static float Window(float a, float b, float c, float d, float value) => Smooth(a, b, value) * (1f - Smooth(c, d, value));
        protected static float Overshoot(float k) => k <= 0f ? 0f : k >= 1f ? 1f : 1f + 2.7f * Mathf.Pow(k - 1f, 3f) + 1.7f * (k - 1f) * (k - 1f);
        protected static float Mix(float a, float b, float k) => Mathf.LerpUnclamped(a, b, k);

        // ---- Marks and dust, drawn by the event effects for this frame only
        private protected void Mark(IncidentFx.Look look, Vector3 position, float size, float turn = 0f, float alpha = 1f)
        {
            if (fx == null || size < .001f || alpha < .01f) return;
            fx.Emit(look, new IncidentFx.Particle
            {
                position = position, size = Vector3.one * size, color = new Color(1f, 1f, 1f, alpha), angle = turn,
                life = IncidentFx.Life.Once, facing = IncidentFx.Facing.Camera, ignoreDistanceCulling = true
            });
        }

        protected void Puff(Vector3 position, float size, float age, Color color, Quaternion turn)
        {
            if (fx == null) return;
            fx.Emit(IncidentFx.Look.Puff, new IncidentFx.Particle
            {
                position = position, size = Vector3.one * (size * IncidentFx.Size(IncidentFx.Life.Puff, age)), color = color.linear, rotation = turn,
                life = IncidentFx.Life.Once, facing = IncidentFx.Facing.Fixed, ignoreDistanceCulling = true
            });
        }

        // Dust that rose at start; every piece keeps its own path.
        protected void Smoke(float start, Vector3 centre, int count, float spread, float size, float life = .8f, Vector3 drift = default)
        {
            float k = (time - start) / life;
            if (k < 0f || k >= 1f) return;
            for (int i = 0; i < count; i++)
            {
                float R(int salt) => Mathf.Repeat(Mathf.Sin(start * 977f + i * 12.9898f + salt * 78.233f) * 43758.5453f, 1f);
                float angle = i / (float)count * 2f * Mathf.PI + R(0), far = spread * (.5f + R(1) * .6f) * (1f - Mathf.Pow(1f - k, 3f));
                var place = centre + new Vector3(Mathf.Cos(angle) * far, .06f + R(2) * .25f * spread * k, Mathf.Sin(angle) * far) + drift * k;
                Puff(place, size * (.6f + R(3) * .6f), k, Dust, Quaternion.Euler(R(4) * 360f, R(5) * 360f, 0f));
            }
        }

        // ---- On the screen: comic sounds, the circle that opens and closes, and the black a skip passes through
        protected void BuildWords(string label, int order, Word[] words)
        {
            var root = new GameObject(label, typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            screen = (RectTransform)root.transform;
            for (int i = 0; i < words.Length; i++)
            {
                var picture = Resources.Load<Texture2D>("Prologue/" + words[i].picture);
                if (picture == null) { Debug.LogWarning("Word picture is missing: " + words[i].picture, this); continue; }
                words[i].view = Layer<RawImage>("Word");
                words[i].view.texture = picture;
                words[i].view.enabled = false;
            }
        }

        protected void BuildCovers()
        {
            iris = Layer<PrologueIris>("Iris");
            iris.color = Color.black;
            Fill(iris.rectTransform);
            cover = Layer<Image>("Cover");
            cover.color = Color.clear;
            Fill(cover.rectTransform);
        }

        protected T Layer<T>(string label) where T : MaskableGraphic
        {
            var graphic = new GameObject(label, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(screen, false);
            graphic.raycastTarget = false;
            return graphic;
        }

        protected static void Fill(RectTransform area)
        {
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
        }

        // Pops like the game's comic words.
        protected void ShowWord(in Word word, bool allowed)
        {
            if (word.view == null) return;
            float k = (time - word.start) / .95f;
            word.view.enabled = allowed && k >= 0f && k < 1f;
            if (!word.view.enabled) return;
            float pop = k < .12f ? Mix(.35f, 1.16f, k / .12f) : k < .25f ? Mix(1.16f, .96f, (k - .12f) / .13f) : k < .4f ? Mix(.96f, 1f, (k - .25f) / .15f) : Mix(1f, 1.06f, (k - .4f) / .6f);
            var area = screen.rect;
            var rect = word.view.rectTransform;
            // Drawn for a 1080 high screen; every picture was made 292 high. The import may round its size to powers of
            // two, so its drawn width is given.
            float scale = word.size * 1.15f * area.height / 1080f;
            rect.sizeDelta = new Vector2(word.width, 292f) * scale;
            rect.anchoredPosition = new Vector2(word.x * area.width, word.y * area.height) * .5f;
            rect.localRotation = Quaternion.Euler(0f, 0f, -word.tilt);
            rect.localScale = Vector3.one * pop;
            word.view.color = new Color(1f, 1f, 1f, Mathf.Min(Mathf.Clamp01(k / .04f), Mathf.Clamp01((1f - k) / .25f)));
        }

        // Open 1 shows the whole screen, 0 none of it; middle is a point of the view.
        protected void ShowIris(float open, Vector2 middle)
        {
            var area = screen.rect;
            iris.Set((middle - Vector2.one * .5f) * area.size, open * area.size.magnitude, area.size.magnitude * 2f);
            iris.enabled = open < .995f;
        }
    }
}
