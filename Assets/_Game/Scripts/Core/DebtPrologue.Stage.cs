using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The prologue's set and its props, built while the loading screen still covers everything. Outside is the town
    // itself; the room wears the house's colours and holds furniture the game already has.
    public sealed partial class DebtPrologue
    {
        private sealed class Hopper
        {
            public Transform part;
            public Vector3 place;
            public Quaternion turn;
            public float reach, late;
        }

        private static readonly Color WindowGlow = new Color32(255, 194, 97, 255);
        private const float PaperWidth = .82f, PaperLength = .9676f;
        private const int PaperRows = 24;

        private Vector3 Place(float x, float y, float z) => transform.position + Along(x, y, z);
        private Vector3 Street(float x, float y, float z) => middle + StreetWay(x, y, z + StreetLine);

        private readonly List<Hopper> hoppers = new List<Hopper>();
        private readonly SpriteRenderer[] strokes = new SpriteRenderer[12];
        private Transform street, room, bulb, door, pig, paperRoll;
        private Material windowLight;
        private Light lamp;
        private Mesh paper;
        private MeshRenderer paperView;
        private Vector3[] paperPoints;
        private Vector2[] paperUvs;
        private TextMeshPro paperTitle, paperAmount, paperUnit;
        private long shownAmount = -1;

        private Transform Hop(Transform part, float reach = 1f, float late = 0f)
        {
            hoppers.Add(new Hopper { part = part, place = part.localPosition, turn = part.localRotation, reach = reach, late = late });
            return part;
        }

        // ---- Outside: the rider's own house, which jumps with every shout
        private void BuildStreet()
        {
            street = Group(transform, "Street", 0f, 0f, 0f);
            // The town's sunlight reaches the room past this neighbour, which is behind every inside view.
            var tall = GameObject.Find(TallNeighbour);
            if (tall != null) tall.TryGetComponent(out neighbour);
            // Its upstairs windows are lit.
            var skins = (Material[])houseSkins.Clone();
            for (int i = 0; i < skins.Length; i++)
            {
                if (skins[i] == null || !skins[i].name.StartsWith("Evening_Window", StringComparison.Ordinal)) continue;
                if (windowLight == null) windowLight = NewPaint(skins[i].GetColor(BaseColorId), 1f, null);
                skins[i] = windowLight;
            }
            house.sharedMaterials = skins;
            var stroke = Picture(64, 64, (x, y) =>
            {
                float away = new Vector2(x - 31.5f, y - Mathf.Clamp(y, 12f, 52f)).magnitude;
                Color color = Color.Lerp(Color.white, Hex(0x28323a), Mathf.Clamp01(away - 4f));
                color.a = Mathf.Clamp01(8f - away);
                return color;
            });
            for (int i = 0; i < strokes.Length; i++) strokes[i] = Cutout(street, "Shout", stroke);
        }

        // ---- Inside: the rider's one room, in the house's own colours. Its door is where the house's front door is, so the
        // real street shows through the door and the window.
        private Material HousePaint(string skin, uint otherwise)
        {
            foreach (var material in houseSkins)
                if (material != null && material.name.StartsWith(skin, StringComparison.Ordinal) && material.HasProperty(BaseColorId))
                    return NewPaint(material.GetColor(BaseColorId), 0f, null);
            return Paint(otherwise);
        }

        private void BuildRoom()
        {
            room = Group(transform, "Room", 0f, 0f, 0f);
            Material wall = HousePaint("KIT_DistrictWall_DDD8C9", 0xddd8c9), trim = HousePaint("KIT_DistrictFrame", 0xddd9cc);
            Material wood = HousePaint("KIT_DoorOchre", 0xbe8b4a), dark = HousePaint("KIT_DarkTrim", 0x424b49);
            Material glass = HousePaint("KIT_DistrictGlass", 0x445e69), metal = HousePaint("KIT_DistrictRoof", 0x747e80);
            // Floorboards with dark gaps.
            Box(room, 6.4f, .06f, 5.4f, 0f, -.05f, .7f, dark, false);
            for (int i = 0; i < 18; i++) Box(room, 6.3f, .03f, .29f, 0f, -.015f, -1.83f + i * .3f, wood, false);
            // The back wall leaves its window open to the street.
            const float x = -.35f, y = 1.72f, wide = 1.6f, high = 1.1f, left = x - wide / 2f, right = x + wide / 2f, sill = y - high / 2f, top = y + high / 2f;
            Box(room, left + 3.2f, 4f, .1f, (left - 3.2f) / 2f, 2f, -2f, wall);
            Box(room, 3.2f - right, 4f, .1f, (right + 3.2f) / 2f, 2f, -2f, wall);
            Box(room, wide, sill, .1f, x, sill / 2f, -2f, wall);
            Box(room, wide, 4f - top, .1f, x, (4f + top) / 2f, -2f, wall);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(room, wide + .16f, .08f, .16f, x, y + side * high / 2f, -1.98f, trim);
                Box(room, .08f, high, .16f, x + side * wide / 2f, y, -1.98f, trim);
            }
            Box(room, .05f, high, .06f, x, y, -1.98f, trim);
            Box(room, .1f, 4f, 5f, 3.05f, 2f, .45f, wall);
            Box(room, .1f, 4f, .75f, -3.05f, 2f, -1.62f, wall);
            Box(room, .1f, 4f, 3f, -3.05f, 2f, 1.45f, wall);
            Box(room, .1f, 1.8f, 1.2f, -3.05f, 3.1f, -.65f, wall);
            Box(room, 6.3f, .14f, .04f, 0f, .07f, -1.93f, trim);
            Box(room, .04f, .14f, 4.8f, 2.98f, .07f, .45f, trim);
            // The front door, of glass with a metal handle as on the house.
            door = Group(room, "Door", -3.05f, 0f, -1.24f);
            Box(door, .07f, 2.18f, 1.18f, 0f, 1.1f, .59f, glass);
            Box(door, .05f, .4f, .06f, .12f, 1.1f, 1.02f, metal);
            Box(door, .12f, .05f, .05f, .06f, .95f, 1.02f, metal);
            Box(door, .12f, .05f, .05f, .06f, 1.25f, 1.02f, metal);
            // What the moving truck carries in the game: a fridge, a washing machine and boxes never unpacked.
            Furnish("MovingCargo_Fridge", -2.35f, 0f, -1.6f, 0f, .15f, 0f);
            Furnish("MovingCargo_Washer", -1.35f, 0f, -1.6f, 0f, .3f, 0f);
            float boxTop = Furnish("MovingCargo_Box", .2f, 0f, -1.6f, .08f, .6f, 0f);
            Furnish("MovingCargo_Box", .86f, 0f, -1.55f, -.12f, .7f, .01f);
            Furnish("MovingCargo_Box", .5f, boxTop, -1.6f, .3f, 1.1f, .03f);
            // The flyers that blow about the streets.
            var flyer = FindFlyer();
            if (flyer != null)
            {
                var print = NewPaint(Color.white, 0f, flyer);
                for (int i = 0; i < 2; i++)
                {
                    var sheet = Shape(PrimitiveType.Quad, room, new Vector3(.4f, .56f, 1f), i == 0 ? .98f : 1.5f, i == 0 ? 1.95f : 1.82f, -1.94f, print, false);
                    sheet.localRotation = Turn(0f, 0f, i == 0 ? .06f : -.09f);
                    Hop(sheet, .2f);
                }
            }
            bulb = Group(room, "Bulb", 0f, 2.95f, .1f);
            Tube(bulb, .012f, .012f, 1.9f, 0f, .25f, 0f, 0x3a3a3a, false);
            Tube(bulb, .2f, .07f, .13f, 0f, -.72f, 0f, 0x747e80);
            Ball(bulb, Vector3.one * .14f, 0f, -.8f, 0f, Bright(0xfff0b8));
            lamp = Group(room, "Lamp light", 0f, 2.05f, .1f).gameObject.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = Hex(0xffd79a);
            lamp.range = 7f;
            lamp.intensity = 2f;
        }

        // Stands a copy of the moving truck's cargo here, facing the viewer, and tells how high its top is. The prefabs are
        // loaded with the scene (MovingTruckEvent), so no link of its own is needed. A scene without them has an emptier room.
        private float Furnish(string cargo, float x, float y, float z, float yaw, float reach, float late)
        {
            GameObject model = null;
            foreach (var item in Resources.FindObjectsOfTypeAll<MovingTruckCargo>())
                if (item.name == cargo && !item.gameObject.scene.IsValid()) { model = item.gameObject; break; }
            if (model == null) { Debug.LogWarning("Prologue furniture is missing: " + cargo, this); return y; }
            var holder = Group(room, cargo, 0f, 0f, 0f);
            holder.gameObject.SetActive(false); // The copy's scripts are removed before any of them can start.
            var copy = Copy(model, holder);
            Performer.Strip(copy);
            copy.SetActive(true);
            holder.gameObject.SetActive(true);
            holder.localRotation = Quaternion.LookRotation(Along(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)));
            // Its own origin may be off its middle or its foot.
            var parts = copy.GetComponentsInChildren<Renderer>();
            if (parts.Length == 0) return y;
            var size = parts[0].bounds;
            foreach (var part in parts) size.Encapsulate(part.bounds);
            holder.position += Place(x, y, z) - new Vector3(size.center.x, size.min.y, size.center.z);
            Hop(holder, reach, late);
            return y + size.size.y;
        }

        private static Texture2D FindFlyer()
        {
            foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>()) if (sprite.name.StartsWith("FlyerPrototype", StringComparison.Ordinal)) return sprite.texture;
            return null;
        }

        // ---- Props
        private void BuildProps()
        {
            BuildPaper();
            BuildClock(room);
            BuildCoin(room);
            BuildRays(room);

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
