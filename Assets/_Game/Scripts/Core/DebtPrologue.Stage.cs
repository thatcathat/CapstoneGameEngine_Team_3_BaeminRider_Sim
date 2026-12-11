using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The prologue's two sets and its props, built from simple shapes while the loading screen still covers everything.
    // Places and turns are written as in Tools/IncidentViewer/intro-set.js, whose z points at the viewer; Along and Turn
    // are the only places that mirror them into Unity.
    public sealed partial class DebtPrologue
    {
        private sealed class Hopper
        {
            public Transform part;
            public Vector3 place;
            public Quaternion turn;
            public float reach, late;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor"), EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness"), MetallicId = Shader.PropertyToID("_Metallic");
        private const float PaperWidth = .82f, PaperLength = .9676f;
        private const int PaperRows = 24;

        private readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        private readonly Dictionary<uint, Material> paints = new Dictionary<uint, Material>();
        private readonly List<Hopper> hoppers = new List<Hopper>();
        private readonly Transform[] trees = new Transform[2], neighbours = new Transform[2], bells = new Transform[2];
        private readonly SpriteRenderer[] strokes = new SpriteRenderer[12];
        private Shader lit;
        private Transform street, room, villa, bulb, door, clock, longHand, shortHand, hammer, pig, coin, paperRoll;
        private Material windowLight;
        private Light lamp;
        private SpriteRenderer rays;
        private Mesh paper;
        private MeshRenderer paperView;
        private Vector3[] paperPoints;
        private Vector2[] paperUvs;
        private TextMeshPro paperTitle, paperAmount, paperUnit;
        private long shownAmount = -1;

        // ---- From the preview's right-handed space to Unity's
        private static Vector3 Along(float x, float y, float z) => new Vector3(x, y, -z);
        private Vector3 Place(float x, float y, float z) => transform.position + Along(x, y, z);
        private static Quaternion Turn(float x, float y, float z) => Spin(x, Vector3.left) * Spin(y, Vector3.down) * Spin(z, Vector3.forward);
        private static Quaternion Spin(float radians, Vector3 axis) => Quaternion.AngleAxis(radians * Mathf.Rad2Deg, axis);

        // ---- Shapes and paints
        private static Color32 Hex(uint color) => new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);

        private Material Paint(uint color)
        {
            if (!paints.TryGetValue(color, out var material)) paints[color] = material = NewPaint(Hex(color), 0f, null);
            return material;
        }

        private Material NewPaint(Color color, float glow, Texture2D picture)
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
        private Material Bright(uint color)
        {
            var material = NewPaint(Hex(color), 1f, null);
            material.SetColor(BaseColorId, Color.black);
            return material;
        }

        private T Keep<T>(T item) where T : UnityEngine.Object { made.Add(item); return item; }

        private static Transform Group(Transform parent, string label, float x, float y, float z)
        {
            var group = new GameObject(label).transform;
            group.SetParent(parent, false);
            group.localPosition = Along(x, y, z);
            return group;
        }

        private static Transform Shape(PrimitiveType type, Transform parent, Vector3 size, float x, float y, float z, Material material, bool shadow)
        {
            var part = GameObject.CreatePrimitive(type);
            DestroyImmediate(part.GetComponent<Collider>()); // Only to be seen.
            Dress(part.GetComponent<MeshRenderer>(), material, shadow);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = Along(x, y, z);
            part.transform.localScale = size;
            return part.transform;
        }

        private static void Dress(MeshRenderer view, Material material, bool shadow)
        {
            view.sharedMaterial = material;
            view.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            view.lightProbeUsage = LightProbeUsage.Off;
            view.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static Transform Box(Transform parent, float w, float h, float d, float x, float y, float z, Material material, bool shadow = true)
            => Shape(PrimitiveType.Cube, parent, new Vector3(w, h, d), x, y, z, material, shadow);
        private Transform Box(Transform parent, float w, float h, float d, float x, float y, float z, uint color, bool shadow = true)
            => Box(parent, w, h, d, x, y, z, Paint(color), shadow);
        private Transform Ball(Transform parent, Vector3 size, float x, float y, float z, Material material)
            => Shape(PrimitiveType.Sphere, parent, size, x, y, z, material, true);

        private Transform Tube(Transform parent, float foot, float top, float height, float x, float y, float z, uint color, bool shadow = true)
            => Solid(parent, "Tube", Keep(IncidentFx.BuildTube(24, 1, foot, top, height, true)), x, y, z, Paint(color), shadow);

        private static Transform Solid(Transform parent, string label, Mesh mesh, float x, float y, float z, Material material, bool shadow)
        {
            var part = Group(parent, label, x, y, z);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            Dress(part.gameObject.AddComponent<MeshRenderer>(), material, shadow);
            return part;
        }

        // Pixels counted from the top left, as on the preview's canvas.
        private Texture2D Picture(int width, int height, Func<int, int, Color32> pixel)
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
        private SpriteRenderer Cutout(Transform parent, string label, Texture2D picture)
        {
            var view = Group(parent, label, 0f, 0f, 0f).gameObject.AddComponent<SpriteRenderer>();
            view.sprite = Keep(Sprite.Create(picture, new Rect(0f, 0f, picture.width, picture.height), Vector2.one * .5f, picture.width, 0, SpriteMeshType.FullRect));
            return view;
        }

        private Transform Hop(Transform part, float reach = 1f, float late = 0f)
        {
            hoppers.Add(new Hopper { part = part, place = part.localPosition, turn = part.localRotation, reach = reach, late = late });
            return part;
        }

        // ---- Outside: the villa that jumps with every shout
        private void BuildStreet()
        {
            street = Group(transform, "Street", 0f, 0f, 0f);
            Box(street, 60f, .1f, 30f, 0f, -.05f, 13f, 0x454a54, false);
            Box(street, 60f, .16f, 5f, 0f, 0f, .2f, 0xcac4b8, false);
            Box(street, 60f, .18f, .25f, 0f, 0f, 2.8f, 0xada99f, false);
            Box(street, 60f, .1f, 20f, 0f, -.04f, -12f, 0x8fae70, false);
            for (float x = -18f; x < 20f; x += 3.2f) Box(street, 1.5f, .02f, .14f, x, .012f, 7f, 0xf2edd9, false);
            neighbours[0] = House(-7.6f, 6.4f, 5.6f, 0x7fa6c4, 2);
            neighbours[1] = House(7.8f, 6.6f, 8f, 0xc295ac, 3);
            House(15.6f, 7f, 6f, 0x86b285, 2);
            House(-15f, 7f, 7.6f, 0xd8b36a, 3);
            villa = House(0f, 6.8f, 7.8f, 0xe0b36a, 3, true);
            Box(villa, 1.3f, 2.2f, .1f, -.1f, 1.1f, .08f, 0x5f4433);
            Box(villa, 2f, .14f, .9f, -.1f, 2.42f, .4f, 0x4f8f86);
            Tube(villa, .55f, .55f, 1f, 2.1f, 8.4f, -2.4f, 0x3f87c9);
            Box(villa, .06f, 1.6f, .06f, -2.2f, 8.6f, -1f, 0x555555);
            Box(villa, .9f, .05f, .05f, -2.2f, 9.2f, -1f, 0x555555);
            // Second floor, right: the lit window the shouting comes from.
            windowLight = Bright(0xffd06a);
            Box(villa, 2.74f, 1.8f, .06f, 1.65f, 4.3f, .04f, 0xf7efdb);
            Box(villa, 2.5f, 1.56f, .02f, 1.65f, 4.3f, .08f, windowLight, false);
            Box(villa, .07f, 1.56f, .04f, 1.65f, 4.3f, .09f, 0xf7efdb, false);
            Box(villa, 2.5f, .07f, .04f, 1.65f, 4.3f, .09f, 0xf7efdb, false);
            var leaves = Keep(IncidentFx.BuildSphere(1, true));
            for (int i = 0; i < trees.Length; i++)
            {
                trees[i] = Group(street, "Tree", i == 0 ? -4.4f : 5.6f, 0f, 1.3f);
                Tube(trees[i], .13f, .1f, 2f, 0f, 1f, 0f, 0x73543c);
                Solid(trees[i], "Leaves", leaves, 0f, 2.7f, 0f, Paint(0x659e54), true).localScale = Vector3.one * 2.2f;
            }
            var stroke = Picture(64, 64, (x, y) =>
            {
                float away = new Vector2(x - 31.5f, y - Mathf.Clamp(y, 12f, 52f)).magnitude;
                Color color = Color.Lerp(Color.white, Hex(0x28323a), Mathf.Clamp01(away - 4f));
                color.a = Mathf.Clamp01(8f - away);
                return color;
            });
            for (int i = 0; i < strokes.Length; i++) strokes[i] = Cutout(street, "Shout", stroke);
        }

        private Transform House(float x, float width, float height, uint color, int floors, bool lightRoom = false)
        {
            var house = Group(street, "House", x, 0f, -2.3f);
            Box(house, width, height, 6f, 0f, height / 2f, -3f, color);
            Box(house, width + .3f, .22f, 6.3f, 0f, height + .1f, -3f, 0x6d665e);
            for (int floor = 0; floor < floors; floor++)
            for (int side = -1; side <= 1; side += 2)
            {
                if (lightRoom && floor == 1 && side > 0) continue;
                float at = side * width * .25f, up = 1.75f + floor * 2.5f;
                Box(house, width * .3f + .16f, 1.36f, .06f, at, up, .03f, 0xf3ead6);
                Box(house, width * .3f, 1.2f, .08f, at, up, .04f, 0x4d6b7c);
            }
            return house;
        }

        // ---- Inside: the rider's one room
        private void BuildRoom()
        {
            room = Group(transform, "Room", 0f, 0f, 0f);
            var planks = new[] { Hex(0xc4935b), Hex(0xcfa26c), Hex(0xbf8d55), Hex(0xcb9d66) };
            var wood = Picture(512, 512, (x, y) =>
            {
                int row = y / 64, from = row * 197 % 512;
                return y % 64 >= 62 || x >= from && x < from + 3 ? Hex(0xa8794a) : planks[row % 4];
            });
            wood.wrapMode = TextureWrapMode.Repeat;
            var floorPaint = NewPaint(Color.white, 0f, wood);
            floorPaint.SetTextureScale(BaseMapId, new Vector2(1.6f, 1.2f));
            Box(room, 6.4f, .1f, 5.4f, 0f, -.05f, .7f, floorPaint, false);
            const uint wall = 0xe9d9b4, trim = 0xb98d5e, frame = 0xf8f1df;
            Box(room, 6.4f, 4f, .1f, 0f, 2f, -2f, wall);
            Box(room, .1f, 4f, 5f, 3.05f, 2f, .45f, wall);
            Box(room, .1f, 4f, .75f, -3.05f, 2f, -1.62f, wall);
            Box(room, .1f, 4f, 3f, -3.05f, 2f, 1.45f, wall);
            Box(room, .1f, 1.8f, 1.2f, -3.05f, 3.1f, -.65f, wall);
            Box(room, 6.3f, .14f, .04f, 0f, .07f, -1.93f, trim);
            Box(room, .04f, .14f, 4.8f, 2.98f, .07f, .45f, trim);
            Box(room, 1.7f, 1.2f, .05f, -.35f, 1.7f, -1.95f, frame);
            Box(room, 1.52f, 1.02f, .06f, -.35f, 1.7f, -1.94f, Bright(0xa9dcf5), false);
            Box(room, .06f, 1.05f, .08f, -.35f, 1.7f, -1.93f, frame);
            // The front door in the left wall, with daylight behind it.
            Box(room, .02f, 2.6f, 1.5f, -3.5f, 1.2f, -.65f, Bright(0xfff6d8), false);
            door = Group(room, "Door", -3.05f, 0f, -1.24f);
            Box(door, .07f, 2.18f, 1.18f, 0f, 1.1f, .59f, 0x5f8f86);
            Box(door, .12f, .05f, .16f, .05f, 1.05f, 1.02f, 0xd9c88a);
            // A calendar full of red rings and payment reminders.
            var dates = Picture(200, 250, (x, y) =>
            {
                if (y < 46) return Hex(0xd8452f);
                int column = Mathf.Clamp(Mathf.RoundToInt((x - 28) / 36f), 0, 4), row = Mathf.Clamp(Mathf.RoundToInt((y - 74) / 46f), 0, 3);
                float dx = x - 28 - column * 36, dy = y - 74 - row * 46;
                if (Mathf.Abs(dx) <= 7f && Mathf.Abs(dy) <= 7f) return Hex(0x5b5b5b);
                return row * 5 + column > 8 && Mathf.Abs(new Vector2(dx, dy).magnitude - 16f) < 2f ? Hex(0xd8452f) : Hex(0xfffdf5);
            });
            Hop(Shape(PrimitiveType.Quad, room, new Vector3(.52f, .65f, 1f), .95f, 1.75f, -1.94f, NewPaint(Color.white, 0f, dates), false), .25f);
            foreach (var note in new[] { new Vector3(1.5f, 1.95f, .08f), new Vector3(1.82f, 1.6f, -.12f), new Vector3(1.42f, 1.5f, -.05f) })
            {
                var sheet = Group(room, "Reminder", note.x, note.y, -1.94f);
                sheet.localRotation = Turn(0f, 0f, note.z);
                Box(sheet, .26f, .34f, .012f, 0f, 0f, 0f, 0xfff3ea);
                Box(sheet, .2f, .05f, .004f, 0f, .1f, .008f, 0xd8452f, false);
                Box(sheet, .18f, .02f, .004f, 0f, .01f, .008f, 0x9a9a9a, false);
                Box(sheet, .18f, .02f, .004f, 0f, -.05f, .008f, 0x9a9a9a, false);
            }
            // The table with its cup noodles, the bedding, the pile of bills and the cushion.
            var table = Group(room, "Table", .35f, 0f, -1.25f);
            Box(table, 1.05f, .05f, .6f, 0f, .36f, 0f, 0x9c6a40);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2) Box(table, .05f, .34f, .05f, x * .42f, .17f, z * .22f, 0x7d5230);
            Hop(table, .7f);
            for (int i = 0; i < 3; i++)
            {
                var cup = Group(room, "Noodles", .35f + new[] { -.2f, .12f, .33f }[i], .385f, -1.25f + new[] { .05f, -.08f, .1f }[i]);
                Tube(cup, .055f, .075f, .13f, 0f, .065f, 0f, i == 1 ? 0xf0a63au : 0xd8452fu);
                Tube(cup, .077f, .077f, .012f, 0f, .132f, 0f, 0xfff8ea);
                Hop(cup, 1.6f, .02f);
            }
            var bed = Group(room, "Bedding", -2.05f, 0f, -1.45f);
            Box(bed, 1.5f, .12f, .85f, 0f, .06f, 0f, 0x9fb7d6);
            Box(bed, .34f, .13f, .6f, -.52f, .17f, 0f, 0xfaf6ea);
            Box(bed, .9f, .08f, .88f, .26f, .15f, 0f, 0x6f8fc0);
            Hop(bed, .35f);
            for (int i = 0; i < 7; i++)
            {
                var bill = Box(room, .3f, .018f, .22f, -.75f + i % 2 * .02f, .02f + i * .02f, -1.5f, i % 3 > 0 ? 0xfdf7e8u : 0xf3b7a8u);
                bill.localRotation = Turn(0f, i * .7f, 0f);
                Hop(bill, .5f + i * .28f, .01f * i);
            }
            Box(room, .9f, .03f, .75f, 1.35f, .015f, .05f, 0xc9574b);
            bulb = Group(room, "Bulb", 0f, 2.95f, .1f);
            Tube(bulb, .012f, .012f, 1.9f, 0f, .25f, 0f, 0x3a3a3a, false);
            Tube(bulb, .2f, .07f, .13f, 0f, -.72f, 0f, 0x4f8f86);
            Ball(bulb, Vector3.one * .14f, 0f, -.8f, 0f, Bright(0xfff0b8));
            lamp = Group(room, "Lamp light", 0f, 2.05f, .1f).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = Hex(0xffd79a);
            lamp.range = 7f;
            lamp.intensity = 2f;
        }

        // ---- Props
        private void BuildProps()
        {
            BuildPaper();
            clock = Group(room, "Alarm clock", 0f, 0f, 0f);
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

            pig = Group(room, "Piggy bank", 0f, 0f, 0f);
            const uint pink = 0xf2a0b0;
            Ball(pig, new Vector3(.408f, .34f, .34f), 0f, 0f, 0f, Paint(pink));
            Tube(pig, .065f, .065f, .07f, -.2f, .01f, 0f, 0xe68095).localRotation = Turn(0f, 0f, Mathf.PI / 2f);
            for (int side = -1; side <= 1; side += 2)
            {
                Tube(pig, .03f, .03f, .09f, -.1f, -.17f, side * .08f, pink);
                Tube(pig, .03f, .03f, .09f, .11f, -.17f, side * .08f, pink);
                Tube(pig, .045f, .002f, .09f, -.1f, .18f, side * .07f, pink);
                Ball(pig, Vector3.one * .036f, -.18f, .06f, side * .077f, Paint(0x222222));
            }
            Box(pig, .1f, .012f, .02f, 0f, .168f, 0f, 0x7a3d4a, false);
            coin = Group(room, "Last coin", 0f, 0f, 0f);
            Tube(coin, .085f, .085f, .022f, 0f, 0f, 0f, 0xe9a552).localRotation = Turn(Mathf.PI / 2f, 0f, 0f);
            Tube(coin, .06f, .06f, .028f, 0f, 0f, 0f, 0xf6c987).localRotation = Turn(Mathf.PI / 2f, 0f, 0f);

            rays = Cutout(room, "Rays", Picture(512, 512, (x, y) =>
            {
                var at = new Vector2(x - 255.5f, y - 255.5f);
                float part = Mathf.Repeat(Mathf.Atan2(at.y, at.x), 2f * Mathf.PI / 14f), far = at.magnitude / 256f;
                float edge = Mathf.Clamp01(Mathf.Min(part, .24f - part) * at.magnitude + .5f);
                return new Color(1f, Mathf.Lerp(.94f, .88f, far), Mathf.Lerp(.67f, .47f, far), .95f * Mathf.Clamp01(1f - far) * edge);
            }));
        }

        private void BuildPaper()
        {
            var ink = Hex(0x23303a);
            var sheet = Picture(250, 295, (x, y) => (y >= 101 && y < 104 || y >= 252 && y < 255) && x >= 15 && x < 235 && (x - 15) % 12 < 7
                ? ink : Hex(0xfffaf0));
            paper = Keep(new Mesh { name = "Debt receipt", hideFlags = HideFlags.DontSave });
            paper.MarkDynamic();
            // Front and back have their own corners, so each side is lit for itself.
            paperPoints = new Vector3[(PaperRows + 1) * 4];
            paperUvs = new Vector2[paperPoints.Length];
            var faces = new int[PaperRows * 12];
            for (int i = 0; i <= PaperRows; i++)
            {
                if (i == PaperRows) continue;
                int a = i * 4, f = i * 12;
                int[] quad = { a, a + 1, a + 4, a + 1, a + 5, a + 4, a + 2, a + 6, a + 3, a + 3, a + 6, a + 7 };
                for (int k = 0; k < 12; k++) faces[f + k] = quad[k];
            }
            paper.vertices = paperPoints;
            paper.triangles = faces;
            paperView = Solid(room, "Debt receipt", paper, 0f, 0f, 0f, NewPaint(Color.white, .25f, sheet), true).GetComponent<MeshRenderer>();
            paperRoll = Tube(room, .07f, .07f, PaperWidth, 0f, 0f, 0f, 0xf4ecd8);
            paperTitle = Print("빚", 2.05f, ink, 0f);
            paperAmount = Print(debt.ToString("N0"), 2.1f, Hex(0xd8352a), PaperWidth - .09f);
            paperUnit = Print("원", 1.56f, Hex(0xd8352a), 0f);
        }

        private TextMeshPro Print(string words, float size, Color color, float fit)
        {
            var text = Group(room, "Receipt text", 0f, 0f, 0f).gameObject.AddComponent<TextMeshPro>();
            CartoonUiStyle.Display(text);
            text.text = words;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta = new Vector2(PaperWidth, .3f);
            // The whole debt fits the paper, however large it is set.
            float wide = fit > 0f ? text.GetPreferredValues(words).x : 0f;
            if (wide > fit) text.fontSize = size * fit / wide;
            // Read from the rider's side, looking along the room's -x.
            text.transform.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            return text;
        }

        // Hangs from the grandfather's hand (a point of the room) and has unrolled by length.
        private void ShowPaper(Vector3 top, float length, long amount)
        {
            float Sway(float s) => Mathf.Sin(s * 5f - time * 9f) * .012f * Mathf.Min(1f, s * 2f);
            for (int i = 0; i <= PaperRows; i++)
            {
                float s = length * i / PaperRows;
                for (int k = 0; k < 4; k++)
                {
                    paperPoints[i * 4 + k] = new Vector3(top.x + Sway(s), top.y - s, top.z + (k % 2 - .5f) * PaperWidth);
                    paperUvs[i * 4 + k] = new Vector2(k % 2, 1f - s / PaperLength);
                }
            }
            paper.vertices = paperPoints;
            paper.uv = paperUvs;
            paper.RecalculateNormals();
            paper.RecalculateBounds();
            float radius = Mathf.Lerp(.1f, .035f, length / PaperLength);
            paperRoll.localScale = new Vector3(radius / .07f, 1f, radius / .07f);
            paperRoll.localRotation = Quaternion.AngleAxis(90f, Vector3.right);
            paperRoll.localPosition = new Vector3(top.x + Sway(length) + radius, Mathf.Max(radius, top.y - length), top.z);
            if (amount != shownAmount) { shownAmount = amount; paperAmount.text = amount.ToString("N0"); }
            void Line(TextMeshPro text, float s, float half)
            {
                text.enabled = length > s + half;
                text.transform.localPosition = new Vector3(top.x + Sway(s) + .008f, top.y - s, top.z);
            }
            Line(paperTitle, .195f, .09f);
            Line(paperAmount, .48f, .09f);
            Line(paperUnit, .693f, .07f);
        }
    }
}
