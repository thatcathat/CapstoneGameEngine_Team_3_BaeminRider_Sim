using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The guide's pictures (approved HTML Tools/IncidentViewer/guide.html, option 1): a paper bubble as large as its words,
    // right beside what it speaks of, with its tail on it; a rounded yellow ring there and the rest of the screen dimmed;
    // keys drawn as keys, pressing themselves when they are what to press; dots for how far the guide has come. While the
    // day runs, only a small line hangs under the route bar. Sizes are the mock's, in reference pixels.
    public sealed partial class FirstRunGuide
    {
        // Auto: beside the target, or mid-screen without one. Rider: beside the rider's head. Low: at the bottom edge.
        // Side: beside `side` (the settlement receipt), level with the target.
        private enum Where { Auto, Rider, Bottom, Low, Side }
        private const float PadX = 28f, PadTop = 20f, PadBottom = 21f, TitleSize = 31f, TitleLine = 45f, BodySize = 22f, BodyLine = 33f;
        private const float KeyRow = 46f, KeyWidth = 104f, RingPad = 10f, Margin = 24f, PopSeconds = 0.2f, PressSeconds = 1.5f, PingSeconds = 1.8f;
        private const int StepCount = 6;
        private static readonly Color Dim = new Color(0.10f, 0.15f, 0.14f, 0.45f), BodyInk = new Color32(66, 81, 75, 255), DotNow = new Color32(47, 174, 146, 255);

        private Canvas canvas;
        private RectTransform root, card, band, spot, marks;
        private CanvasGroup cardGroup;
        private GuideShape cardShape, bandShape, hole, ring, ping;
        private Image catcher;
        private TMP_Text bandText;
        private TMP_FontAsset bodyFont;
        private Sprite checkSprite;
        private RectTransform[] aimRects;
        private Collider[] aimWorld;
        private RectTransform sideRect, routeBar;
        private Where cardPlace;
        private float cardAge;

        private struct Pressed { public RectTransform Face; public GuideShape Shape; public float Drop; }
        private readonly List<Pressed> pressed = new List<Pressed>();

        private static FirstRunGuide Build(DeliverySession session)
        {
            var area = Rect("FirstRunGuide", null);
            SceneManager.MoveGameObjectToScene(area.gameObject, session.gameObject.scene);
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) area.gameObject.layer = uiLayer;
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            var canvas = area.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Over the HUD and the settlement, under the paper guide (32000).
            canvas.sortingOrder = 31000;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = area.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            area.gameObject.AddComponent<GraphicRaycaster>();
            var guide = area.gameObject.AddComponent<FirstRunGuide>();
            guide.canvas = canvas;
            guide.root = area;
            var phone = session.GetComponentInChildren<RiderPhone>() ?? FindFirstObjectByType<RiderPhone>();
            if (phone != null)
            {
                guide.bodyFont = phone.TutorialArt.BodyFont;
                guide.checkSprite = phone.TutorialArt.Check;
                fallbackFont = guide.bodyFont;
            }
            guide.catcher = Fill("Catcher", area, Color.clear);
            guide.catcher.raycastTarget = true;
            guide.catcher.gameObject.SetActive(false);
            guide.spot = Rect("Spot", area);
            for (int i = 0; i < 4; i++) Fill("Shade" + i, guide.spot, Dim);
            // GuideFlickerCheck watches the four shades alone under Spot.
            guide.marks = Rect("Marks", area);
            guide.hole = Shape("Corners", guide.marks, GuideShape.Look.HoleCorners, Dim, 20f, 0f, Color.clear);
            guide.ping = Shape("Ping", guide.marks, GuideShape.Look.Panel, Color.clear, 20f, 4f, CartoonUiStyle.Yellow);
            guide.ring = Shape("Ring", guide.marks, GuideShape.Look.Panel, Color.clear, 20f, 4f, CartoonUiStyle.Yellow, 2.5f);
            guide.spot.gameObject.SetActive(false);
            guide.marks.gameObject.SetActive(false);
            return guide;
        }

        private static int Progress(string step)
        {
            switch (step)
            {
                case "Tab": case "Call": return 0;
                case "Clock": return 1;
                case "Route": return 2;
                case "Keys": return 3;
                case "Map": case "MapOpen": return 4;
                case "Deliver": return 5;
                default: return -1;
            }
        }

        // Shows one step's bubble; the same step again changes nothing. In the words [Tab] is drawn as that key and
        // [왼클릭] as a mouse.
        private void Card(string step, string title, string body, Where place = Where.Auto, RectTransform[] targets = null,
            bool keys = false, bool page = false, bool last = false, bool spotOnly = false, Transform world = null, RectTransform side = null)
        {
            if (Step == step && card != null) return;
            HideCard();
            Step = step;
            Shown = title.Replace("[", "").Replace("]", "");
            aimRects = targets;
            aimWorld = world != null ? world.GetComponentsInChildren<Collider>() : null;
            sideRect = side;
            cardPlace = place;
            cardAge = 0f;
            foreach (var shade in spot.GetComponentsInChildren<Image>(true)) shade.raycastTarget = spotOnly;
            bool aimed = targets != null || world != null;
            catcher.color = page && !aimed ? new Color(Dim.r, Dim.g, Dim.b, 0.36f) : Color.clear;
            catcher.gameObject.SetActive(page);

            cardShape = Shape("Card", root, GuideShape.Look.Panel, CartoonUiStyle.Paper, 20f, 3f, CartoonUiStyle.Ink);
            card = cardShape.rectTransform;
            cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.blocksRaycasts = false;
            var display = CartoonUiStyle.DisplayFont != null ? CartoonUiStyle.DisplayFont : fallbackFont;
            // Only the key to press moves; one named in passing stays still.
            bool titleKey = !page && title.Contains("[");
            float top = PadTop, width = Write(card, title, PadX, top, TitleLine, TitleSize, display, CartoonUiStyle.Ink, "Title", titleKey);
            top += TitleLine;
            if (!string.IsNullOrEmpty(body))
            {
                top += 5f;
                foreach (string line in body.Split('\n'))
                {
                    width = Mathf.Max(width, Write(card, line, PadX, top, BodyLine, BodySize, bodyFont != null ? bodyFont : display, BodyInk, "Body", !page && !titleKey));
                    top += BodyLine;
                }
            }
            if (keys)
            {
                top += 17f;
                width = Mathf.Max(width, KeyGrid(PadX, top));
                top += (PauseReceipt.Keys.GetLength(0) + 1) / 2 * KeyRow - 13f;
            }
            int progress = Progress(step);
            if (progress >= 0 || page)
            {
                top += 17f;
                float line = page ? 30f : 9f;
                float dots = progress < 0 ? 0f : Dots(PadX, top + line * 0.5f, progress);
                if (page)
                {
                    // Written at the left first to learn its width, then moved to the right edge.
                    var next = Rect("Next", card);
                    float wide = Write(next, last ? "[Space]닫기" : "[Space]다음", 0f, 0f, line, 19f, display, CartoonUiStyle.Ink, "NextLabel", false, 16f);
                    width = Mathf.Max(width, dots + (dots > 0f ? 56f : 0f) + wide);
                    Place(next, PadX + width - wide, top, wide, line);
                }
                top += line;
            }
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(width + PadX * 2f, top + PadBottom);
            LateUpdate();
        }

        private float Dots(float left, float middle, int progress)
        {
            float x = left;
            for (int i = 0; i < StepCount; i++)
            {
                float wide = i == progress ? 26f : 9f;
                var color = i == progress ? DotNow : i < progress ? CartoonUiStyle.Ink : new Color(CartoonUiStyle.Ink.r, CartoonUiStyle.Ink.g, CartoonUiStyle.Ink.b, 0.2f);
                Place(Shape("Dot" + i, card, GuideShape.Look.Panel, color, 4.5f, 0f, Color.clear).rectTransform, x, middle - 4.5f, wide, 9f);
                x += wide + 7f;
            }
            return x - 7f - left;
        }

        // The pause receipt's key list (PauseReceipt.Keys), two columns.
        private float KeyGrid(float left, float top)
        {
            var list = PauseReceipt.Keys;
            int count = list.GetLength(0);
            float x = left;
            for (int column = 0; column < 2; column++)
            {
                float widest = 0f;
                for (int i = column; i < count; i += 2)
                {
                    float y = top + i / 2 * KeyRow;
                    string key = list[i, 0];
                    var cell = Rect("Key" + i, card);
                    float wide;
                    if (key == "마우스") wide = MouseIcon(cell, 0f, 0f, BodyLine, 21f, Color.white, false);
                    else if (key.Contains("클릭"))
                    {
                        wide = KeyCap(cell, "F", 0f, 0f, BodyLine, 21f, false) + 10f;
                        wide += MouseIcon(cell, wide, 0f, BodyLine, 21f, CartoonUiStyle.Mint, false);
                    }
                    else wide = KeyCap(cell, key, 0f, 0f, BodyLine, 21f, false);
                    Place(cell, x + (KeyWidth - wide) * 0.5f, y, wide, BodyLine);
                    widest = Mathf.Max(widest, Write(card, list[i, 1], x + KeyWidth + 14f, y, BodyLine, BodySize, bodyFont, CartoonUiStyle.Ink, "Use" + i, false));
                }
                x += KeyWidth + 14f + widest + 40f;
            }
            return x - 40f - left;
        }

        // One line of words and [keys] from the left; returns its width.
        private float Write(RectTransform parent, string text, float left, float top, float line, float size, TMP_FontAsset font, Color color,
            string name, bool press, float keySize = 0f)
        {
            if (keySize <= 0f) keySize = font == bodyFont ? size * 0.77f : size;
            float x = left;
            for (int at = 0; at < text.Length;)
            {
                if (text[at] == '[')
                {
                    int end = text.IndexOf(']', at);
                    string key = text.Substring(at + 1, end - at - 1);
                    at = end + 1;
                    if (key != "왼클릭") { x += KeyCap(parent, key, x, top, line, keySize, press) + keySize * 0.2f; continue; }
                    x += MouseIcon(parent, x, top, line, keySize, press ? Color.white : CartoonUiStyle.Mint, press) + keySize * 0.2f;
                    x += Words(parent, key, x, top, line, size, font, color, name);
                    continue;
                }
                int stop = text.IndexOf('[', at);
                if (stop < 0) stop = text.Length;
                string words = text.Substring(at, stop - at);
                at = stop;
                x += Words(parent, words.TrimEnd(), x, top, line, size, font, color, name);
                // TMP does not count a trailing space.
                if (words.EndsWith(" ")) x += size * 0.3f;
            }
            return x - left;
        }

        private static float Words(RectTransform parent, string words, float left, float top, float line, float size, TMP_FontAsset font, Color color, string name)
        {
            var label = Label(parent, words, size, color, font);
            label.name = name;
            float width = Mathf.Ceil(label.GetPreferredValues(words, float.PositiveInfinity, float.PositiveInfinity).x);
            Place(label.rectTransform, left, top, width, line);
            return width;
        }

        private float KeyCap(RectTransform parent, string key, float left, float top, float line, float size, bool press)
        {
            var font = CartoonUiStyle.DisplayFont != null ? CartoonUiStyle.DisplayFont : fallbackFont;
            var label = Label(parent, key, size, CartoonUiStyle.Ink, font);
            label.alignment = TextAlignmentOptions.Midline;
            float width = Mathf.Max(size * 1.7f, label.GetPreferredValues(key, float.PositiveInfinity, float.PositiveInfinity).x + size), height = size * 1.52f, drop = size * 0.2f;
            float y = top + (line - height - drop) * 0.5f;
            var foot = Shape("KeyFoot", parent, GuideShape.Look.Panel, CartoonUiStyle.Ink, size * 0.36f, 2.5f, CartoonUiStyle.Ink);
            Place(foot.rectTransform, left, y + drop, width, height);
            var face = Shape("KeyCap", parent, GuideShape.Look.Panel, Color.white, size * 0.36f, 2.5f, CartoonUiStyle.Ink);
            Place(face.rectTransform, left, y, width, height);
            label.transform.SetParent(face.transform, false);
            Place(label.rectTransform, 0f, 0f, width, height);
            if (press) pressed.Add(new Pressed { Face = face.rectTransform, Shape = face, Drop = drop });
            return width;
        }

        private float MouseIcon(RectTransform parent, float left, float top, float line, float size, Color button, bool press)
        {
            float width = size * 1.04f, height = size * 1.46f;
            var mouse = Shape("Mouse", parent, GuideShape.Look.Mouse, Color.white, width * 0.5f, 2.5f, CartoonUiStyle.Ink);
            mouse.Accent = button;
            Place(mouse.rectTransform, left, top + (line - height) * 0.5f, width, height);
            if (press) pressed.Add(new Pressed { Shape = mouse });
            return width;
        }

        private void HideCard()
        {
            if (card != null) Destroy(card.gameObject);
            card = null;
            pressed.Clear();
            aimRects = null;
            aimWorld = null;
            sideRect = null;
            Step = "";
            Shown = "";
            if (catcher != null) catcher.gameObject.SetActive(false);
            if (spot != null) spot.gameObject.SetActive(false);
            if (marks != null) marks.gameObject.SetActive(false);
        }

        // A line hanging under the route bar; it does not hold the day.
        private void Band(string text, string step = "Go")
        {
            if (card != null) return;
            Step = step;
            Shown = text;
            if (band == null)
            {
                bandShape = Shape("Band", root, GuideShape.Look.Panel, CartoonUiStyle.Paper, 16f, 3f, CartoonUiStyle.Ink);
                band = bandShape.rectTransform;
                band.anchorMin = band.anchorMax = new Vector2(0.5f, 0.5f);
                band.pivot = new Vector2(0.5f, 1f);
                bandText = Label(band, "", 23f, CartoonUiStyle.Ink, CartoonUiStyle.DisplayFont != null ? CartoonUiStyle.DisplayFont : fallbackFont);
                routeBar = HudPart("Objective");
            }
            if (bandText.text == text) return;
            bandText.text = text;
            float width = Mathf.Ceil(bandText.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x), left = 22f;
            if (step == "Done" && checkSprite != null)
            {
                var check = Fill("Check", band, new Color32(21, 138, 114, 255), checkSprite);
                Place(check.rectTransform, left, 13f, 24f, 24f);
                left += 36f;
            }
            Place(bandText.rectTransform, left, 0f, width, 50f);
            band.sizeDelta = new Vector2(left + width + 22f, 50f);
            PlaceBand();
        }

        private void PlaceBand()
        {
            if (band == null) return;
            if (routeBar == null) routeBar = HudPart("Objective");
            bool hangs = BoxOf(routeBar, out var bar);
            band.anchoredPosition = hangs ? new Vector2(bar.center.x, bar.yMin - GuideShape.TailLength - 2f) : new Vector2(0f, root.rect.height * 0.5f - 106f);
            bandShape.SetTail(hangs && Step == "Go" ? GuideShape.Tail.Top : GuideShape.Tail.None, 0f);
        }

        private void HideBand()
        {
            if (band != null) Destroy(band.gameObject);
            band = null;
            if (card == null) { Step = ""; Shown = ""; }
        }

        private void LateUpdate()
        {
            if (canvas == null) return;
            // The pause receipt and the paper guide come first; the guide waits under them.
            canvas.enabled = session != null && !session.IsPaused;
            // The phone's notices wait while the guide speaks (RiderPhone.Notes), also between two of its held steps.
            HidesNotes = card != null || inMainSteps && session != null && session.IsGuideHold;
            PlaceBand();
            if (card == null) return;
            // The canvas has its screen size only after its first layout: placed again every frame.
            bool aimed = AimBox(out var box);
            PlaceCard(aimed, box);
            PlaceSpot(aimed && cardPlace != Where.Rider, box);

            cardAge += Time.unscaledDeltaTime;
            float pop = Mathf.Clamp01(cardAge / PopSeconds), back = pop - 1f;
            card.localScale = Vector3.one * Mathf.LerpUnclamped(0.86f, 1f, 1f + 2.4f * back * back * back + 1.4f * back * back);
            cardGroup.alpha = Mathf.Clamp01(pop * 2f);
            float beat = Mathf.Repeat(cardAge, PressSeconds) / PressSeconds;
            float push = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.70f, beat)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.80f, 1f, beat)));
            foreach (var key in pressed)
            {
                var tint = Color.Lerp(Color.white, CartoonUiStyle.Mint, push);
                if (key.Face == null) { key.Shape.Accent = tint; continue; }
                key.Shape.color = tint;
                // The label is the face's child and goes down with it.
                key.Face.anchoredPosition = new Vector2(key.Face.anchoredPosition.x, KeyTop(key) - key.Drop * 0.85f * push);
            }
        }

        // A key's foot, its sibling just before it, keeps the resting place.
        private static float KeyTop(Pressed key)
            => ((RectTransform)key.Face.parent.GetChild(key.Face.GetSiblingIndex() - 1)).anchoredPosition.y + key.Drop;

        private void PlaceCard(bool aimed, UnityEngine.Rect box)
        {
            var half = root.rect.size * 0.5f;
            var size = card.sizeDelta;
            var at = Vector2.zero;
            var side = GuideShape.Tail.None;
            const float edge = GuideShape.TailLength;
            float gap = edge + (cardPlace == Where.Rider ? 6f : RingPad + 12f);
            if (cardPlace == Where.Low) at.y = -half.y + 28f + size.y * 0.5f;
            else if (cardPlace == Where.Bottom) at.y = -half.y + 190f + size.y * 0.5f;
            else if (aimed && cardPlace == Where.Side && BoxOf(sideRect, out var holder))
            {
                bool right = half.x - holder.xMax >= holder.xMin + half.x;
                at = new Vector2(right ? holder.xMax + edge + 8f + size.x * 0.5f : holder.xMin - edge - 8f - size.x * 0.5f, box.center.y);
                side = right ? GuideShape.Tail.Left : GuideShape.Tail.Right;
            }
            else if (aimed)
            {
                // Away from the rider when there is a choice: a customer left of them gets the bubble on the left.
                bool fitsRight = box.xMax + gap + size.x + Margin <= half.x, fitsLeft = box.xMin - gap - size.x - Margin >= -half.x;
                bool leftFirst = aimWorld != null && box.center.x < 0f;
                at = box.center;
                if (box.height < 160f && box.yMax > half.y - 160f)
                {
                    at.y = box.yMin - gap - size.y * 0.5f;
                    side = GuideShape.Tail.Top;
                }
                else if (fitsRight && !(leftFirst && fitsLeft)) { at.x = box.xMax + gap + size.x * 0.5f; side = GuideShape.Tail.Left; }
                else if (fitsLeft) { at.x = box.xMin - gap - size.x * 0.5f; side = GuideShape.Tail.Right; }
                else { at.y = box.yMax + gap + size.y * 0.5f; side = GuideShape.Tail.Bottom; }
            }
            at.x = Mathf.Clamp(at.x, -half.x + Margin + size.x * 0.5f, Mathf.Max(-half.x + Margin + size.x * 0.5f, half.x - Margin - size.x * 0.5f));
            at.y = Mathf.Clamp(at.y, -half.y + Margin + size.y * 0.5f, Mathf.Max(-half.y + Margin + size.y * 0.5f, half.y - Margin - size.y * 0.5f));
            card.anchoredPosition = at;
            bool upright = side == GuideShape.Tail.Top || side == GuideShape.Tail.Bottom;
            float reach = (upright ? size.x : size.y) * 0.5f - 20f - GuideShape.TailHalf;
            cardShape.SetTail(side, Mathf.Clamp(upright ? box.center.x - at.x : box.center.y - at.y, -reach, reach));
        }

        private void PlaceSpot(bool shown, UnityEngine.Rect box)
        {
            spot.gameObject.SetActive(shown);
            marks.gameObject.SetActive(shown);
            if (!shown) return;
            box = new UnityEngine.Rect(box.xMin - RingPad, box.yMin - RingPad, box.width + RingPad * 2f, box.height + RingPad * 2f);
            var size = root.rect.size * 0.5f;
            Box(spot.GetChild(0), -size.x, -size.y, size.x, box.yMin);
            Box(spot.GetChild(1), -size.x, box.yMax, size.x, size.y);
            Box(spot.GetChild(2), -size.x, box.yMin, box.xMin, box.yMax);
            Box(spot.GetChild(3), box.xMax, box.yMin, size.x, box.yMax);
            float round = Mathf.Min(28f, box.height * 0.34f);
            foreach (var shape in new[] { hole, ring, ping })
            {
                Box(shape.transform, box.xMin, box.yMin, box.xMax, box.yMax);
                shape.Radius = round;
            }
            // A second ring runs outwards and fades, over and over.
            float wave = Mathf.Clamp01(Mathf.Repeat(cardAge, PingSeconds) / (PingSeconds * 0.7f)), spread = 17f * (1f - (1f - wave) * (1f - wave));
            Box(ping.transform, box.xMin - spread, box.yMin - spread, box.xMax + spread, box.yMax + spread);
            ping.Radius = round + spread;
            ping.canvasRenderer.SetAlpha(0.9f * (1f - wave));
        }

        // The widest panel holding `rect` that is still narrower than the screen (the settlement receipt).
        private RectTransform Holder(RectTransform rect)
        {
            RectTransform best = null;
            for (var up = rect != null ? rect.parent as RectTransform : null; up != null; up = up.parent as RectTransform)
                if (BoxOf(up, out var box) && box.width < root.rect.width * 0.85f) best = up;
            return best;
        }

        // What the step points at, in the guide's own canvas units (centred).
        private bool AimBox(out UnityEngine.Rect box)
        {
            box = default;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            var ownCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            int found = 0;
            if (aimRects != null)
                foreach (var rect in aimRects)
                {
                    if (!BoxOf(rect, out var part)) continue;
                    min = Vector2.Min(min, part.min);
                    max = Vector2.Max(max, part.max);
                    found++;
                }
            else if (cardPlace == Where.Rider && rider != null && Camera.main != null)
            {
                // The middle of the rider's head: their origin is at the body's middle, a metre up.
                var head = rider.transform.position + Vector3.up * (1.7f * rider.BodyScale - 1f);
                var across = Camera.main.transform.right * (0.42f * rider.BodyScale);
                foreach (var point in new[] { head - across, head + across })
                {
                    var screen = Camera.main.WorldToScreenPoint(point);
                    if (screen.z > 0f) found += Grow(screen, ownCamera, ref min, ref max);
                }
            }
            else if (aimWorld != null && Camera.main != null)
            {
                bool any = false;
                var bounds = default(Bounds);
                foreach (var part in aimWorld)
                {
                    if (part == null || !part.enabled || part.isTrigger) continue;
                    if (!any) { bounds = part.bounds; any = true; } else bounds.Encapsulate(part.bounds);
                }
                if (!any) return false;
                for (int i = 0; i < 8; i++)
                {
                    var point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2f - Vector3.one);
                    var screen = Camera.main.WorldToScreenPoint(point);
                    if (screen.z <= 0f) continue;
                    found += Grow(screen, ownCamera, ref min, ref max);
                }
            }
            if (found == 0) return false;
            box = UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        // A rect of any screen canvas (the HUD's, the phone's own camera's) in the guide's canvas units.
        private bool BoxOf(RectTransform rect, out UnityEngine.Rect box)
        {
            box = default;
            if (rect == null || !rect.gameObject.activeInHierarchy) return false;
            var other = rect.GetComponentInParent<Canvas>();
            if (other == null) return false;
            other = other.rootCanvas;
            var camera = other.renderMode == RenderMode.ScreenSpaceOverlay ? null : other.worldCamera;
            var ownCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            int found = 0;
            foreach (var corner in corners) found += Grow(RectTransformUtility.WorldToScreenPoint(camera, corner), ownCamera, ref min, ref max);
            if (found == 0) return false;
            box = UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        private int Grow(Vector2 screen, Camera ownCamera, ref Vector2 min, ref Vector2 max)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, ownCamera, out var local)) return 0;
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
            return 1;
        }

        private static void Box(Transform part, float xMin, float yMin, float xMax, float yMax)
        {
            var rect = (RectTransform)part;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(xMin, Mathf.Min(yMin, yMax));
            rect.offsetMax = new Vector2(Mathf.Max(xMin, xMax), yMax);
        }

        // From the card's top left corner, in canvas units.
        private static void Place(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            if (parent != null) rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Image Fill(string name, Transform parent, Color color, Sprite sprite = null)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            image.sprite = sprite;
            image.preserveAspect = sprite != null;
            return image;
        }

        private static GuideShape Shape(string name, Transform parent, GuideShape.Look look, Color fill, float radius, float border, Color line, float halo = 0f)
        {
            var shape = Rect(name, parent).gameObject.AddComponent<GuideShape>();
            shape.color = fill;
            shape.Set(look, radius, border, line, halo);
            return shape;
        }

        private static TMP_FontAsset fallbackFont;

        // Titles, keys and the band are in the display font, bodies in the phone's body font. The display font is a baked
        // atlas (CartoonUiInstaller 「Refresh Cartoon Display Font」 adds the Korean of the scripts); GuideCheck fails if a
        // line would borrow a glyph from a fallback font.
        private static TMP_Text Label(Transform parent, string value, float size, Color color, TMP_FontAsset font)
        {
            var label = Rect("Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.color = color;
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }
    }
}
