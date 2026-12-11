using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The guide's pictures: one torn-paper card (CartoonUiStyle, like the 「오늘도 배달 가이드!」 paper), a short band at the
    // top for steps that do not hold the day, and a pulsing frame with the rest of the screen dimmed around what a step
    // points at. The card stands on the other half of the screen from that, so it never covers it.
    public sealed partial class FirstRunGuide
    {
        private enum Where { Auto, Top, Bottom, Side }
        private const float Pad = 26f, TitleHeight = 54f, LineHeight = 38f, HintHeight = 30f;
        private static readonly Color Dim = new Color(0.10f, 0.15f, 0.14f, 0.55f);

        private Canvas canvas;
        private RectTransform root, card, band, frame, spot;
        private Image catcher;
        private TMP_Text bandText;
        private Sprite rounded;
        private TMP_FontAsset bodyFont;
        private RectTransform aimRect;
        private Collider[] aimWorld;
        private RectTransform phoneRect;
        private Where cardPlace;
        private float cardHeight, cardWidth = 900f;
        private UnityEngine.Rect sideBox;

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
                guide.rounded = phone.RoundedUiSprite;
                guide.bodyFont = phone.TutorialArt.BodyFont;
                fallbackFont = guide.bodyFont;
            }
            guide.catcher = Fill("Catcher", area, Color.clear);
            guide.catcher.raycastTarget = true;
            guide.catcher.gameObject.SetActive(false);
            guide.spot = Rect("Spot", area);
            for (int i = 0; i < 4; i++) Fill("Shade" + i, guide.spot, Dim);
            guide.spot.gameObject.SetActive(false);
            guide.frame = Rect("Frame", area);
            for (int i = 0; i < 4; i++) Fill("Outline" + i, guide.frame, CartoonUiStyle.Ink);
            for (int i = 0; i < 4; i++) Fill("Edge" + i, guide.frame, CartoonUiStyle.Yellow);
            guide.frame.gameObject.SetActive(false);
            return guide;
        }

        // Shows one step's card; the same step again changes nothing.
        private void Card(string step, string title, string body, RectTransform target, Where place, string key = null,
            bool keys = false, bool page = false, bool last = false, bool spotOnly = false, Transform world = null, RectTransform side = null)
        {
            if (Step == step && card != null) return;
            HideCard();
            Step = step;
            Shown = title;
            aimRect = target;
            aimWorld = world != null ? world.GetComponentsInChildren<Collider>() : null;
            bool aimed = target != null || world != null;
            foreach (var shade in spot.GetComponentsInChildren<Image>(true)) shade.raycastTarget = spotOnly;
            catcher.color = page && !aimed ? new Color(Dim.r, Dim.g, Dim.b, 0.35f) : Color.clear;
            catcher.gameObject.SetActive(page);

            // Side: a narrower card in the open space beside `side` (the settlement receipt), never over it.
            cardWidth = 900f;
            if (place == Where.Side && BoxOf(side, out sideBox))
            {
                float halfWidth = root.rect.width * 0.5f, room = Mathf.Max(halfWidth - sideBox.xMax, sideBox.xMin + halfWidth);
                cardWidth = Mathf.Clamp(room - 64f, 380f, 600f);
            }
            else if (place == Where.Side) place = Where.Auto;
            int lines = keys ? 4 : string.IsNullOrEmpty(body) ? 0 : body.Split('\n').Length;
            float bodyHeight = keys ? 4 * 58f : lines * LineHeight;
            float height = Pad + TitleHeight + 8f + bodyHeight + (page ? 10f + HintHeight : 0f) + Pad;
            card = Rect("Card", root);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(cardWidth, height);
            cardPlace = place;
            cardHeight = height;
            card.anchoredPosition = new Vector2(0f, CardY(place, height));
            var paper = card.gameObject.AddComponent<TornPaper>();
            paper.color = CartoonUiStyle.Paper;
            paper.ShowRules = false;
            paper.raycastTarget = false;

            float left = Pad + 10f;
            if (key != null)
            {
                var plate = Fill("KeyCap", card, CartoonUiStyle.Mint, rounded);
                float capHeight = Mathf.Min(96f, height - 2f * Pad);
                Place(plate.rectTransform, Pad + 6f, (height - capHeight) * 0.5f, 150f, capHeight);
                CartoonUiStyle.Frame(plate, false, 2.5f);
                var cap = Label(plate.rectTransform, key, 34f, FontStyles.Normal, TextAlignmentOptions.Center);
                Stretch(cap.rectTransform);
                left = Pad + 6f + 150f + 24f;
            }
            float top = Pad;
            var heading = Label(card, title, 38f, FontStyles.Normal, TextAlignmentOptions.Left);
            heading.name = "Title";
            Place(heading.rectTransform, left, top, cardWidth - left - Pad, TitleHeight);
            top += TitleHeight + 8f;
            if (keys) KeyGrid(left, top);
            else if (lines > 0)
                Place(Label(card, body, 26f, FontStyles.Normal, TextAlignmentOptions.TopLeft, bodyFont).rectTransform, left, top, cardWidth - left - Pad, bodyHeight);
            top += bodyHeight;
            if (page)
            {
                var hint = Label(card, last ? "Space / 클릭으로 닫기" : "Space / 클릭으로 넘기기", 20f, FontStyles.Normal, TextAlignmentOptions.Right);
                hint.color = CartoonUiStyle.Muted;
                Place(hint.rectTransform, left, top + 10f, cardWidth - left - Pad, HintHeight);
            }
            LateUpdate();
        }

        // The pause receipt's key list (PauseReceipt.Keys), two columns.
        private void KeyGrid(float left, float top)
        {
            var list = PauseReceipt.Keys;
            int rows = list.GetLength(0);
            float column = (cardWidth - left - Pad) / 2f;
            for (int i = 0; i < rows; i++)
            {
                float x = left + (i % 2) * column, y = top + (i / 2) * 58f;
                var plate = Fill("Key" + i, card, CartoonUiStyle.Mint, rounded);
                Place(plate.rectTransform, x, y + 6f, 138f, 44f);
                CartoonUiStyle.Frame(plate, false, 2f);
                // The title font (Black Han Sans) has no 「·」: 「F · 클릭」 reads 「F / 클릭」 on the key.
                var cap = Label(plate.rectTransform, list[i, 0].Replace(" · ", " / "), 22f, FontStyles.Normal, TextAlignmentOptions.Center);
                Stretch(cap.rectTransform);
                Place(Label(card, list[i, 1], 25f, FontStyles.Normal, TextAlignmentOptions.Left, bodyFont).rectTransform,
                    x + 152f, y + 6f, column - 160f, 44f);
            }
        }

        private float CardY(Where place, float height)
        {
            float half = root.rect.height * 0.5f;
            // Every card stands low on the screen, unless what it points at is down there.
            if (place == Where.Auto)
                place = (aimRect != null || aimWorld != null) && AimBox(out var box) && box.center.y < 0f ? Where.Top : Where.Bottom;
            if (place == Where.Side) return Mathf.Clamp(AimBox(out var aim) ? aim.center.y : sideBox.center.y, -half + height * 0.5f + 40f, half - height * 0.5f - 40f);
            if (place == Where.Top) return half - 150f - height * 0.5f;
            if (place == Where.Bottom) return -half + 190f + height * 0.5f;
            return 0f;
        }

        private void HideCard()
        {
            if (card != null) Destroy(card.gameObject);
            card = null;
            aimRect = null;
            aimWorld = null;
            Step = "";
            Shown = "";
            if (catcher != null) catcher.gameObject.SetActive(false);
            if (spot != null) spot.gameObject.SetActive(false);
            if (frame != null) frame.gameObject.SetActive(false);
        }

        // A line under the route bar that does not hold the day.
        private void Band(string text, string step = "Go")
        {
            if (card != null) return;
            Step = step;
            Shown = text;
            if (band == null)
            {
                band = Rect("Band", root);
                band.anchorMin = band.anchorMax = band.pivot = new Vector2(0.5f, 1f);
                band.sizeDelta = new Vector2(820f, 70f);
                band.anchoredPosition = new Vector2(0f, -122f);
                var paper = band.gameObject.AddComponent<TornPaper>();
                paper.color = CartoonUiStyle.Paper;
                paper.ShowRules = false;
                paper.raycastTarget = false;
                bandText = Label(band, text, 28f, FontStyles.Normal, TextAlignmentOptions.Center);
                Stretch(bandText.rectTransform, 24f);
            }
            if (bandText.text != text) bandText.text = text;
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
            // The phone's notices wait while a card speaks (RiderPhone.Notes), except the 「Tab」 bubble the first card marks.
            HidesNotes = card != null && Step != "Tab";
            // The canvas has its screen size only after its first layout.
            if (card != null)
            {
                float y = CardY(cardPlace, cardHeight), x = CardX(y);
                // A phone too wide to pass beside (the landscape map): the card drops to the screen's bottom edge.
                if (cardPlace != Where.Side && PhoneCovers(x, y))
                {
                    y = -root.rect.height * 0.5f + 28f + cardHeight * 0.5f;
                    x = CardX(y);
                }
                card.anchoredPosition = new Vector2(x, y);
            }
            var box = default(UnityEngine.Rect);
            bool aimed = (aimRect != null || aimWorld != null) && AimBox(out box);
            frame.gameObject.SetActive(aimed);
            spot.gameObject.SetActive(aimed);
            if (!aimed) return;
            box = new UnityEngine.Rect(box.xMin - 12f, box.yMin - 12f, box.width + 24f, box.height + 24f);
            var size = root.rect.size * 0.5f;
            Box(spot.GetChild(0), -size.x, -size.y, size.x, box.yMin);
            Box(spot.GetChild(1), -size.x, box.yMax, size.x, size.y);
            Box(spot.GetChild(2), -size.x, box.yMin, box.xMin, box.yMax);
            Box(spot.GetChild(3), box.xMax, box.yMin, size.x, box.yMax);
            // A yellow edge on a dark outline: clear on the dark street and on the paper receipt alike.
            Edges(0, box, 11f);
            Edges(4, new UnityEngine.Rect(box.xMin - 1.5f, box.yMin - 1.5f, box.width + 3f, box.height + 3f), 7f);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            for (int i = 4; i < 8; i++)
            {
                var image = frame.GetChild(i).GetComponent<Image>();
                var color = CartoonUiStyle.Yellow;
                color.a = pulse;
                image.color = color;
            }
        }

        private void Edges(int first, UnityEngine.Rect box, float edge)
        {
            Box(frame.GetChild(first), box.xMin - edge, box.yMin - edge, box.xMax + edge, box.yMin);
            Box(frame.GetChild(first + 1), box.xMin - edge, box.yMax, box.xMax + edge, box.yMax + edge);
            Box(frame.GetChild(first + 2), box.xMin - edge, box.yMin, box.xMin, box.yMax);
            Box(frame.GetChild(first + 3), box.xMax, box.yMin, box.xMax + edge, box.yMax);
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
            var corners = new Vector3[4];
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            var ownCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            int found = 0;
            if (aimRect != null) return BoxOf(aimRect, out box);
            if (aimWorld != null && Camera.main != null)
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

        // The held-up phone (RiderPhone "PhoneCanvas/Phone"): the card moves sideways off it.
        private float CardX(float y)
        {
            if (cardPlace == Where.Side)
            {
                float halfWidth = root.rect.width * 0.5f;
                return halfWidth - sideBox.xMax >= sideBox.xMin + halfWidth
                    ? (sideBox.xMax + halfWidth) * 0.5f : (sideBox.xMin - halfWidth) * 0.5f;
            }
            if (phoneRect == null)
            {
                var phone = FindFirstObjectByType<RiderPhone>();
                if (phone != null)
                    foreach (var part in phone.GetComponentsInChildren<RectTransform>(true))
                        if (part.name == "Phone" && part.parent != null && part.parent.name == "PhoneCanvas") { phoneRect = part; break; }
            }
            if (!PhoneCovers(0f, y, out var held)) return 0f;
            var half = root.rect.size * 0.5f;
            float limit = half.x - cardWidth * 0.5f - 24f;
            return held.center.x > 0f ? Mathf.Max(-limit, held.xMin - 32f - cardWidth * 0.5f) : Mathf.Min(limit, held.xMax + 32f + cardWidth * 0.5f);
        }

        private bool PhoneCovers(float x, float y) => PhoneCovers(x, y, out _);

        private bool PhoneCovers(float x, float y, out UnityEngine.Rect held)
        {
            held = default;
            // Only a raised phone (calls, the order, the map); the lowered one sits off the screen's corner.
            if (session == null || !(session.IsCallOpen || session.IsOrderViewOpen || session.IsMapOpen) || !BoxOf(phoneRect, out held)) return false;
            var half = root.rect.size * 0.5f;
            held = UnityEngine.Rect.MinMaxRect(Mathf.Max(held.xMin, -half.x), Mathf.Max(held.yMin, -half.y), Mathf.Min(held.xMax, half.x), Mathf.Min(held.yMax, half.y));
            var cardBox = new UnityEngine.Rect(x - cardWidth * 0.5f, y - cardHeight * 0.5f, cardWidth, cardHeight);
            return held.width > 0f && held.height > 0f && held.Overlaps(cardBox);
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

        private static void Stretch(RectTransform rect, float inset = 4f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, 2f);
            rect.offsetMax = new Vector2(-inset, -2f);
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
            if (sprite != null)
            {
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 3f;
            }
            return image;
        }

        private static TMP_FontAsset fallbackFont;

        private static TMP_Text Label(Transform parent, string value, float size, FontStyles style, TextAlignmentOptions alignment, TMP_FontAsset font = null)
        {
            var label = Rect("Label", parent).gameObject.AddComponent<TextMeshProUGUI>();
            // Like the 「오늘도 배달 가이드!」 paper: titles, keys and lines in the display font, bodies in the phone's body
            // font. The display font is a baked atlas (CartoonUiInstaller 「Refresh Cartoon Display Font」 adds the
            // Korean of the scripts); GuideCheck fails if a line would borrow a glyph from a fallback font.
            if (font == null) font = CartoonUiStyle.DisplayFont != null ? CartoonUiStyle.DisplayFont : fallbackFont;
            if (font != null) label.font = font;
            label.fontStyle = style;
            label.color = CartoonUiStyle.Ink;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = 12f;
            label.enableAutoSizing = true;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }
    }
}
