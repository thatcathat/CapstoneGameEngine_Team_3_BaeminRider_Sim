using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The ending's props (Tools/IncidentViewer/payoff-set.js): sunglasses, the money gun, the bill on the forehead, the
    // dazed face, the soul that leaves it and the debt receipt on the screen. Made once, when the debt is paid.
    public sealed partial class DebtPayoff
    {
        private const float LensRadius = .292f;

        private Transform glasses, gun, gunWheel, gunStack, gunTop, stuck;
        private Transform daze, mouth, tongue, whiskers, soul, halo;
        private readonly Transform[] eyes = new Transform[2], pupils = new Transform[2], soulArms = new Transform[2];
        private Mesh soulShape;
        private Vector3[] soulRest, soulPoints;
        private RectTransform layout, receipt, stamp;
        private TextMeshProUGUI owedText, skipText;
        private RawImage stampView;

        private void BuildProps()
        {
            BuildClock(set);
            BuildCoin(set);
            BuildRays(set);
            billPaint = NewPaint(Color.white, .16f, Resources.Load<Texture2D>("Prologue/Bill"));
            BuildGlasses();
            BuildGun();
            stuck = Solid(set, "Bill on the forehead", Bill(.012f), 0f, 0f, 0f, billPaint, true);
            BuildDaze();
            BuildSoul();
            BuildMoney();
        }

        // ---- Shapes
        // A bent sheet of across x up squares; point gives a place, as the preview writes it, for 0..1 across and up. Its
        // face is on the viewer's side when across runs to the right and up runs up. Edges that meet are smoothed.
        private Mesh Sheet(int across, int up, Func<float, float, Vector3> point, bool bothSides)
        {
            int count = (across + 1) * (up + 1), sides = bothSides ? 2 : 1;
            var points = new Vector3[count];
            var uvs = new Vector2[count];
            var faces = new List<int>(across * up * 6 * sides);
            for (int i = 0; i <= across; i++)
            for (int j = 0; j <= up; j++)
            {
                int a = i * (up + 1) + j, c = a + up + 1;
                float u = i / (float)across, v = j / (float)up;
                var at = point(u, v);
                points[a] = Along(at.x, at.y, at.z);
                uvs[a] = new Vector2(u, v);
                if (i < across && j < up) faces.AddRange(new[] { a, a + 1, c, c, a + 1, c + 1 });
            }
            var mesh = Keep(new Mesh { name = "Payoff shape", hideFlags = HideFlags.DontSave });
            mesh.vertices = points;
            mesh.uv = uvs;
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            var shared = new Dictionary<Vector3Int, Vector3>();
            Vector3Int Spot(Vector3 at) => Vector3Int.RoundToInt(at * 10000f);
            for (int i = 0; i < count; i++) { shared.TryGetValue(Spot(points[i]), out var sum); shared[Spot(points[i])] = sum + normals[i]; }
            for (int i = 0; i < count; i++) normals[i] = shared[Spot(points[i])].normalized;
            if (bothSides)
            {
                Array.Resize(ref points, count * 2);
                Array.Resize(ref uvs, count * 2);
                Array.Resize(ref normals, count * 2);
                for (int i = 0; i < count; i++) { points[count + i] = points[i]; uvs[count + i] = uvs[i]; normals[count + i] = -normals[i]; }
                int half = faces.Count;
                for (int i = 0; i < half; i += 3) { faces.Add(count + faces[i]); faces.Add(count + faces[i + 2]); faces.Add(count + faces[i + 1]); }
                mesh.vertices = points;
                mesh.uv = uvs;
                mesh.SetTriangles(faces, 0);
            }
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Part of a ring around the head, from one angle to another; 0 is straight ahead.
        private Transform Band(Transform parent, float from, float to, float height, float y, Material material, float radius = LensRadius)
            => Solid(parent, "Band", Sheet(10, 1, (u, v) =>
            {
                float angle = Mathf.Lerp(from, to, u);
                return new Vector3(radius * Mathf.Sin(angle), (v - .5f) * height, radius * Mathf.Cos(angle));
            }, true), 0f, y, 0f, material, true);

        private Mesh Ring(float radius, float thick, float arc, int around)
            => Sheet(around, 8, (u, v) =>
            {
                float a = u * arc, b = v * 2f * Mathf.PI, far = radius + thick * Mathf.Cos(b);
                return new Vector3(far * Mathf.Cos(a), far * Mathf.Sin(a), thick * Mathf.Sin(b));
            }, false);

        // Turned on a wheel from a profile of (radius, height), bottom to top.
        private Mesh Turned(int around, int up, Func<float, Vector2> profile)
            => Sheet(around, up, (u, v) =>
            {
                var at = profile(v);
                float angle = u * 2f * Mathf.PI;
                return new Vector3(at.x * Mathf.Sin(angle), at.y, at.x * Mathf.Cos(angle));
            }, false);

        private Mesh Bill(float bend) => Sheet(BillParts, 1, (u, v) => new Vector3((u - .5f) * .3f, (v - .5f) * .15f, bend * Mathf.Cos((u - .5f) * 5f)), true);

        private Material Glossy(uint color, float smooth, float metal)
        {
            var material = NewPaint(Hex(color), 0f, null);
            material.SetFloat(SmoothnessId, smooth);
            material.SetFloat(MetallicId, metal);
            return material;
        }

        // Balls here are told by their radius, as in the preview.
        private Transform Blob(Transform parent, float rx, float ry, float rz, float x, float y, float z, Material material, bool shadow = true)
            => Shape(PrimitiveType.Sphere, parent, new Vector3(rx, ry, rz) * 2f, x, y, z, material, shadow);

        // ---- On the rider
        private void BuildGlasses()
        {
            glasses = Group(set, "Sunglasses", 0f, 0f, 0f);
            Material black = Glossy(0x0b0e14, .88f, .35f), gold = Glossy(0xf2b92e, .7f, .4f), shine = Bright(0xffd9a8);
            for (int side = -1; side <= 1; side += 2)
            {
                float a = side > 0 ? .07f : -.64f, b = side > 0 ? .64f : -.07f;
                Band(glasses, a, b, .1f, -.004f, black);
                Band(glasses, a + .04f, b - .04f, .022f, -.062f, black);
                Band(glasses, side > 0 ? .62f : -1.75f, side > 0 ? 1.75f : -.62f, .024f, .036f, gold);
                // One line of the sky in each lens.
                float turn = side * .27f;
                Box(glasses, .012f, .07f, .002f, Mathf.Sin(turn) * (LensRadius + .003f), 0f, Mathf.Cos(turn) * (LensRadius + .003f), shine, false)
                    .localRotation = Turn(0f, turn, -.45f);
            }
            Band(glasses, -.64f, .64f, .02f, .052f, gold, LensRadius + .003f);
        }

        // The grip is at its origin and it shoots along +z.
        private void BuildGun()
        {
            gun = Group(set, "Money gun", 0f, 0f, 0f);
            Material red = Glossy(0xe0362c, .65f, 0f), gold = Glossy(0xf5bd35, .7f, .35f), dark = Paint(0x28323a);
            Box(gun, .085f, .24f, .11f, 0f, -.02f, 0f, dark).localRotation = Turn(.25f, 0f, 0f);
            Box(gun, .02f, .02f, .13f, 0f, .015f, .11f, gold);
            Box(gun, .02f, .09f, .02f, 0f, .05f, .17f, gold);
            Box(gun, .2f, .15f, .5f, 0f, .17f, .14f, red);
            Box(gun, .212f, .03f, .51f, 0f, .1f, .14f, gold);
            Box(gun, .23f, .17f, .05f, 0f, .17f, .4f, gold);
            Box(gun, .17f, .06f, .05f, 0f, .2f, .412f, dark);
            gunWheel = Group(gun, "Wheel", 0f, .235f, .3f);
            Solid(gunWheel, "Roller", Keep(IncidentFx.BuildTube(18, 1, .062f, .062f, .21f, true)), 0f, 0f, 0f, dark, true);
            gunStack = Box(gun, .15f, .13f, .32f, 0f, .31f, .06f, 0xbfe6b3);
            gunTop = Solid(gun, "Top bill", Bill(.012f), 0f, .378f, .06f, billPaint, true);
            gunTop.localRotation = Turn(-Mathf.PI / 2f, 0f, Mathf.PI / 2f);
            gunTop.localScale = Vector3.one * 1.02f;
            var won = NewPaint(Color.white, 0f, Resources.Load<Texture2D>("Prologue/Won"));
            for (int side = -1; side <= 1; side += 2)
                // A quad faces the viewer, so this turns it outward.
                Shape(PrimitiveType.Quad, gun, new Vector3(.11f, .11f, 1f), side * .103f, .175f, .1f, won, false).localRotation = Turn(0f, side * Mathf.PI / 2f, 0f);
        }

        // How many bills are still in the gun, 1 to 0.
        private void LoadGun(float share)
        {
            bool any = share > .02f;
            gunStack.gameObject.SetActive(any);
            gunTop.gameObject.SetActive(any);
            gunStack.localScale = new Vector3(.15f, .13f * Mathf.Max(.02f, share), .32f);
            gunStack.localPosition = Along(0f, .245f + .065f * share, .06f);
            gunTop.localPosition = Along(0f, .248f + .13f * share, .06f);
        }

        // ---- On the grandfather: only the whites of the eyes are left, and the jaw drops
        private void BuildDaze()
        {
            daze = Group(set, "Dazed face", 0f, 0f, 0f);
            Material white = NewPaint(Hex(0xfffdf6), .35f, null), ink = Paint(0x1c1416), hair = Paint(0xb9b6b0);
            for (int i = 0; i < 2; i++)
            {
                int side = i * 2 - 1;
                eyes[i] = Group(daze, "Eye", side * .088f, .165f, .225f);
                eyes[i].localRotation = Turn(0f, side * .33f, 0f);
                Blob(eyes[i], .078f, .092f, .014f, 0f, 0f, 0f, ink);
                Blob(eyes[i], .068f, .082f, .02f, 0f, 0f, .004f, white);
                pupils[i] = Blob(eyes[i], .011f, .011f, .004f, 0f, 0f, .026f, ink);
            }
            mouth = Blob(daze, 1f, 1f, 1f, 0f, 0f, 0f, ink);
            tongue = Blob(daze, 1f, 1f, 1f, 0f, 0f, 0f, Paint(0xd9596a));
            whiskers = Solid(daze, "Whiskers", Ring(1f, .24f, 2f * Mathf.PI, 28), 0f, 0f, 0f, hair, true);
        }

        // 0 the usual size, 1 the jaw all the way down.
        private void SetDaze(float k)
        {
            daze.gameObject.SetActive(k > .001f);
            if (k <= .001f) return;
            float h = Mix(.045f, .135f, k), w = Mix(.038f, .072f, k), y = Mix(.02f, -.055f, k);
            const float z = .258f;
            mouth.localPosition = Along(0f, y, z);
            mouth.localScale = new Vector3(w, h, .02f) * 2f;
            tongue.localPosition = Along(0f, y - h * .55f, z + .012f);
            tongue.localScale = new Vector3(w * .6f, h * .3f, .014f) * 2f;
            whiskers.localPosition = Along(0f, y, z);
            whiskers.localScale = new Vector3(w * 1.12f, h * 1.1f, .06f);
            for (int i = 0; i < 2; i++)
            {
                float size = Mix(.55f, 1f, k);
                eyes[i].localScale = new Vector3(size, size, 1f);
                pupils[i].localPosition = Along((i * 2 - 1) * .012f * k + Mathf.Sin(time * 1.7f + i * 2f) * .008f, -.012f + Mathf.Cos(time * 1.3f + i) * .008f, .026f);
            }
        }

        private static readonly Vector2[] SoulProfile =
        {
            new Vector2(.004f, -.62f), new Vector2(.03f, -.5f), new Vector2(.07f, -.36f), new Vector2(.13f, -.2f), new Vector2(.185f, -.02f),
            new Vector2(.205f, .13f), new Vector2(.18f, .27f), new Vector2(.11f, .36f), new Vector2(.001f, .39f)
        };

        private static Vector2 OnProfile(float v)
        {
            float at = v * (SoulProfile.Length - 1);
            int i = Mathf.Min((int)at, SoulProfile.Length - 2);
            float u = at - i, u2 = u * u, u3 = u2 * u;
            Vector2 b = SoulProfile[i], c = SoulProfile[i + 1], a = i > 0 ? SoulProfile[i - 1] : b, d = i + 2 < SoulProfile.Length ? SoulProfile[i + 2] : c;
            return .5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * u2 + (3f * b - a - 3f * c + d) * u3);
        }

        private void BuildSoul()
        {
            soul = Group(set, "Soul", 0f, 0f, 0f);
            var ghost = NewPaint(Hex(0xf6fbff), .6f, null);
            ghost.SetColor(BaseColorId, new Color(.965f, .984f, 1f, .86f));
            // See-through, but its own back never shows through its front.
            ghost.SetFloat("_Surface", 1f);
            ghost.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            ghost.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghost.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            ghost.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghost.SetFloat("_ZWrite", 1f);
            ghost.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ghost.SetOverrideTag("RenderType", "Transparent");
            ghost.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            soulShape = Turned(28, 36, OnProfile);
            soulShape.MarkDynamic();
            soulRest = soulShape.vertices;
            soulPoints = (Vector3[])soulRest.Clone();
            soulShape.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            Solid(soul, "Body", soulShape, 0f, 0f, 0f, ghost, false);
            Material ink = Bright(0x46566a), brow = Paint(0xc9d2dc);
            var closed = Ring(.028f, .008f, Mathf.PI, 14);
            for (int i = 0; i < 2; i++)
            {
                int side = i * 2 - 1;
                Solid(soul, "Closed eye", closed, side * .068f, .15f, .19f, ink, false).localRotation = Turn(0f, side * .3f, 0f);
                Box(soul, .1f, .05f, .16f, side * .185f, .2f, -.03f, brow, false); // The grandfather's side hair.
                soulArms[i] = Blob(soul, .085f, .035f, .04f, side * .23f, .05f, .05f, ghost, false);
            }
            Blob(soul, .018f, .026f, .008f, 0f, .08f, .205f, ink, false);
            halo = Solid(soul, "Halo", Ring(.12f, .016f, 2f * Mathf.PI, 32), 0f, .49f, 0f, Bright(0xffe06a), false);
            halo.localRotation = Turn(1.35f, 0f, 0f);
        }

        // The tail swims; wave 1 waves goodbye.
        private void SwaySoul(float wave)
        {
            for (int i = 0; i < soulRest.Length; i++)
            {
                float y = soulRest[i].y, k = Mathf.Clamp01((.1f - y) / .72f);
                soulPoints[i].x = soulRest[i].x + Mathf.Sin(time * 4f - y * 6f) * .13f * k * k;
            }
            soulShape.vertices = soulPoints;
            halo.localPosition = Along(0f, .49f + Mathf.Sin(time * 3f) * .012f, 0f);
            for (int i = 0; i < 2; i++)
            {
                int side = i * 2 - 1;
                soulArms[i].localRotation = Turn(0f, 0f, side * (.2f + .15f * Mathf.Sin(time * 3f + i)) + i * wave * (.7f + .5f * Mathf.Sin(time * 9f)));
                soulArms[i].localPosition = Along(side * .23f, .05f + i * wave * .08f, .05f);
            }
        }

        // ---- On the screen: what is still owed, counted down, and the stamp at the end. Laid out on a 1080 high screen.
        private void BuildScreen()
        {
            BuildWords("Payoff screen", 97, words);
            layout = new GameObject("Layout", typeof(RectTransform)).GetComponent<RectTransform>();
            layout.SetParent(screen, false);
            layout.sizeDelta = Vector2.zero;
            Color ink = Hex(0x23303a), red = Hex(0xd8352a), paper = Hex(0xfffaf0);
            receipt = new GameObject("Debt", typeof(RectTransform)).GetComponent<RectTransform>();
            receipt.SetParent(layout, false);
            receipt.pivot = new Vector2(.5f, 1f);
            receipt.sizeDelta = new Vector2(430f, 182f);
            Plate(5f, -7f, 430f, 182f, new Color(ink.r, ink.g, ink.b, .33f));
            Plate(0f, 0f, 430f, 182f, ink);
            Plate(0f, -3f, 424f, 176f, paper);
            for (int i = 0; i < 19; i++) Plate((i - 9) * 20f, -69f, 12f, 4f, ink);
            Line("남은 빚", -25f, 30f, 30f, ink);
            owedText = Line("", -87f, 66f, 66f, red);
            owedText.enableAutoSizing = true;
            owedText.fontSizeMin = 20f;
            owedText.fontSizeMax = 66f;
            stampView = new GameObject("Paid", typeof(RectTransform)).AddComponent<RawImage>();
            stampView.raycastTarget = false;
            stampView.texture = Resources.Load<Texture2D>("Prologue/Paid");
            stamp = stampView.rectTransform;
            stamp.SetParent(receipt, false);
            stamp.sizeDelta = Vector2.one * 180f;
            stamp.anchoredPosition = new Vector2(155f, -58f);
            receipt.gameObject.SetActive(false);

            skipText = new GameObject("Skip", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            skipText.transform.SetParent(screen, false);
            if (hud.BodyFont != null) skipText.font = hud.BodyFont;
            skipText.text = "아무 키나 누르면 건너뜁니다";
            skipText.alignment = TextAlignmentOptions.BottomRight;
            skipText.raycastTarget = false;
            skipText.rectTransform.anchorMin = skipText.rectTransform.anchorMax = skipText.rectTransform.pivot = new Vector2(1f, 0f);
            BuildCovers();
        }

        // Places on the receipt count from the middle of its top edge.
        private void Plate(float x, float y, float width, float height, Color color)
        {
            var plate = new GameObject("Paper", typeof(RectTransform)).AddComponent<Image>();
            plate.transform.SetParent(receipt, false);
            plate.color = color;
            plate.raycastTarget = false;
            CartoonUiStyle.Box(plate.rectTransform, new Vector2(.5f, 1f), new Vector2(x, y), new Vector2(width, height));
        }

        private TextMeshProUGUI Line(string words, float y, float height, float size, Color color)
        {
            var line = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            line.transform.SetParent(receipt, false);
            CartoonUiStyle.Display(line);
            line.text = words;
            line.fontSize = size;
            line.color = color;
            line.alignment = TextAlignmentOptions.Center;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            line.raycastTarget = false;
            CartoonUiStyle.Box(line.rectTransform, new Vector2(.5f, 1f), new Vector2(0f, y), new Vector2(372f, height));
            return line;
        }

        private void ShowReceipt()
        {
            bool shown = time > Fire - .25f && time < Leave + .5f;
            if (receipt.gameObject.activeSelf != shown) receipt.gameObject.SetActive(shown);
            if (!shown) return;
            float inward = Smooth(Fire - .25f, Fire + .05f, time), big = Smooth(Paid + .1f, Paid + .5f, time), gone = Smooth(Leave - .15f, Leave + .35f, time);
            float after = time - Stamp, rattle = time > Fire && time < Daze ? Mathf.Sin(time * 60f) * 1.4f : 0f;
            long owed = Owed();
            if (owed != shownOwed) { shownOwed = owed; owedText.text = owed.ToString("N0") + "원"; }
            receipt.anchoredPosition = new Vector2(rattle - big * 260f, 520f - Mix(-300f, 0f, inward) - big * 300f + gone * 900f);
            receipt.localRotation = Quaternion.Euler(0f, 0f, -Mix(1.5f, -3f, big) - (after > 0f ? 3f * Mathf.Exp(-after * 8f) * Mathf.Sin(after * 30f) : 0f));
            receipt.localScale = Vector3.one * Mix(.82f, 1.5f, big);
            float k = Mathf.Clamp01(after / .13f), rest = Mathf.Max(0f, after - .13f);
            stampView.enabled = after > 0f && stampView.texture != null;
            stampView.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 2f));
            stamp.localRotation = Quaternion.Euler(0f, 0f, 14f);
            stamp.localScale = Vector3.one * (Mix(3f, 1f, k * k) * (1f + .1f * Mathf.Exp(-rest * 9f) * Mathf.Sin(rest * 34f)));
        }

        // Falls while the gun runs, stops at the last coin, and that coin makes it nothing.
        private long Owed()
        {
            if (time < First) return debt;
            if (time >= Land) return 0;
            double share = 1.0 - Mathf.Clamp01((time - First) / (Last - First + .5f));
            return Math.Min(debt, Math.Max(10L, (long)Math.Round(debt * share / 10.0) * 10L));
        }

        private void ShowScreen(float open, Vector2 middle)
        {
            var area = screen.rect;
            float scale = Mathf.Min(area.height / 1080f, area.width / 800f);
            layout.localScale = Vector3.one * scale;
            bool playing = phase == Phase.Film;
            foreach (var word in words) ShowWord(word, playing);
            if (playing) ShowReceipt(); else if (receipt.gameObject.activeSelf) receipt.gameObject.SetActive(false);
            skipText.enabled = playing && time > .6f && time < 4f;
            skipText.color = new Color(1f, 1f, 1f, .9f * Smooth(.6f, 1f, time) * (1f - Smooth(3.5f, 4f, time)));
            skipText.fontSize = 24f * scale;
            skipText.rectTransform.anchoredPosition = new Vector2(-36f, 30f) * scale;
            skipText.rectTransform.sizeDelta = new Vector2(500f, 40f) * scale;
            ShowIris(open, middle);
        }
    }
}
