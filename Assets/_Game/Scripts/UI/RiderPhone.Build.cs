using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TMPro;

namespace DeliveryRider
{
    // Builds the phone at runtime: its camera and canvas, a body of stacked rounded plates (the plates behind the
    // front show as the side and top edges once it is tilted), the screen's status bar, navigation strip and app
    // header, and the notification card. Sizes are 1920 x 1080 reference pixels, as in the web mock.
    public sealed partial class RiderPhone
    {
        private static readonly Color BodyColor = CartoonUiStyle.Yellow;
        private static readonly Color EdgeColor = CartoonUiStyle.Ink;
        private static readonly Color ScreenColor = CartoonUiStyle.Paper;
        private static readonly Color Ink = CartoonUiStyle.Ink;
        private static readonly Color Muted = CartoonUiStyle.Muted;
        private static readonly Color Mint = CartoonUiStyle.Mint;
        private static readonly Color SoftGray = CartoonUiStyle.SoftPaper;
        private static readonly Color Orange = CartoonUiStyle.Yellow;
        private static readonly Color Red = CartoonUiStyle.Coral;
        private const float PhoneWidth = 470f, PhoneHeight = 990f, Bezel = 12f;
        // Plates from the back to just behind the front (positive z is away from the player); about 36 px deep.
        private static readonly float[] PlateDepths = { 26f, 22f, 18f, 14f, 10f, 6f, 2f, -2f, -6f };

        private RectTransform phone, screenRoot, noteLayer, arrowGlyph;
        // The phone's own body (plates and front); hidden while it is in the hand, unlike the notices on it.
        private readonly System.Collections.Generic.List<GameObject> phoneBody = new System.Collections.Generic.List<GameObject>();
        private TMP_Text statusLeft, statusRight, title, subtitle, arrowText, timerText, headerRight;
        private Image arrowBox, timerChip;
        private int uiLayer;

        private void Build()
        {
            uiLayer = LayerMask.NameToLayer("UI");

            var cameraObject = new GameObject("PhoneCamera");
            cameraObject.transform.SetParent(transform, false);
            phoneCamera = cameraObject.AddComponent<Camera>();
            phoneCamera.clearFlags = CameraClearFlags.Depth;
            phoneCamera.cullingMask = 1 << uiLayer;
            phoneCamera.fieldOfView = lensAngle;
            phoneCamera.nearClipPlane = 0.1f;
            phoneCamera.farClipPlane = 100f;
            var cameraData = phoneCamera.GetUniversalAdditionalCameraData();
            cameraData.renderType = CameraRenderType.Overlay;
            cameraData.renderPostProcessing = false;
            cameraData.renderShadows = false;

            var canvasRect = Rect("PhoneCanvas", transform);
            canvasArea = canvasRect;
            var canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = phoneCamera;
            canvas.planeDistance = 20f;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            // Keeps the phone the same share of the screen height on wider screens.
            scaler.matchWidthOrHeight = 1f;
            // The call screen is clicked; the phone's own camera is the event camera.
            canvasRect.gameObject.AddComponent<GraphicRaycaster>();

            phone = Rect("Phone", canvasRect);
            phone.anchorMin = phone.anchorMax = new Vector2(1f, 0f);
            phone.sizeDelta = new Vector2(PhoneWidth, PhoneHeight);
            // It turns about its centre (user feedback 2026-11-29; it used to turn about its top bar).
            phone.pivot = new Vector2(0.5f, 0.5f);

            foreach (float depth in PlateDepths)
            {
                var plate = Panel("Plate", phone, EdgeColor, bodyCornerRadius);
                Stretch(plate.rectTransform, 0f);
                phoneBody.Add(plate.gameObject);
                plate.rectTransform.localPosition += Vector3.forward * depth;
            }
            var front = Panel("Front", phone, BodyColor, bodyCornerRadius);
            Stretch(front.rectTransform, 0f);
            phoneBody.Add(front.gameObject);
            front.rectTransform.localPosition += Vector3.forward * -10f;
            var screen = Panel("Screen", front.rectTransform, ScreenColor, Mathf.Max(8f, bodyCornerRadius - Bezel));
            Stretch(screen.rectTransform, Bezel);
            screenRoot = screen.rectTransform;

            BuildStatusBar();
            BuildStrip();
            BuildHeader();
            BuildCalls();
            BuildOrder();
            BuildMap();
            BuildNote();
        }

        // The day and cash on the left, debt on the right (the wallet card's job; the day moved here from the pocket
        // watch, user decision 2026-12-04). The time of day is the sundial's, and only abstractly (2026-11-30).
        private void BuildStatusBar()
        {
            var bar = Rect("StatusBar", screenRoot);
            Band(bar, 0f, 54f);
            // Stars (growth points) share the right side with the debt (12/10 사용자 요청); long amounts shrink, never cut.
            statusLeft = Label("Day", bar, 17f, Ink, true, TextAlignmentOptions.MidlineLeft);
            Place(statusLeft.rectTransform, new Vector2(0f, 0f), new Vector2(0.53f, 1f), new Vector2(24f, 0f), new Vector2(-4f, 0f));
            statusRight = Label("Money", bar, 17f, Ink, true, TextAlignmentOptions.MidlineRight);
            Place(statusRight.rectTransform, new Vector2(0.53f, 0f), new Vector2(1f, 1f), new Vector2(4f, 0f), new Vector2(-24f, 0f));
            foreach (var label in new[] { statusLeft, statusRight })
            {
                label.enableAutoSizing = true;
                label.fontSizeMin = 12f;
                label.fontSizeMax = 17f;
            }
        }

        // The arrow to the target, from and to, the distance, and the time limit: the objective card's job.
        private void BuildStrip()
        {
            var strip = Rect("NavStrip", screenRoot);
            Band(strip, 54f, 96f);
            arrowBox = Panel("ArrowBox", strip, Mint, 18f);
            Place(arrowBox.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(22f, -32f), new Vector2(86f, 32f));
            arrowText = Label("Arrow", arrowBox.rectTransform, 34f, Ink, true, TextAlignmentOptions.Center);
            arrowText.text = "▲";
            arrowGlyph = arrowText.rectTransform;
            Stretch(arrowGlyph, 0f);

            title = Label("Route", strip, 21f, Ink, true, TextAlignmentOptions.BottomLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(100f, 2f), new Vector2(-150f, -12f));
            subtitle = Label("Detail", strip, 16f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(subtitle.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(100f, 12f), new Vector2(-150f, -4f));

            timerChip = Panel("TimerChip", strip, SoftGray, 20f);
            Place(timerChip.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-142f, -21f), new Vector2(-20f, 21f));
            timerText = Label("Timer", timerChip.rectTransform, 17f, Ink, true, TextAlignmentOptions.Center);
            Stretch(timerText.rectTransform, 4f);
        }

        private void BuildHeader()
        {
            var header = Rect("AppHeader", screenRoot);
            Band(header, 150f, 64f);
            var name = Label("AppName", header, 26f, Ink, true, TextAlignmentOptions.MidlineLeft);
            name.text = AppName;
            Place(name.rectTransform, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(26f, 0f), Vector2.zero);
            var underline = Panel("Underline", header, CartoonUiStyle.Yellow, 1f);
            underline.transform.SetAsFirstSibling();
            Place(underline.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(23f, 12f), new Vector2(140f, 23f));
            underline.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -2f);
            var pill = Panel("OnDuty", header, new Color32(214, 247, 238, 255), 16f);
            Place(pill.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(142f, -16f), new Vector2(222f, 16f));
            var duty = Label("OnDutyLabel", pill.rectTransform, 15f, new Color32(10, 120, 104, 255), true, TextAlignmentOptions.Center);
            duty.text = "운행 중";
            Stretch(duty.rectTransform, 0f);
            headerRight = Label("Today", header, 17f, Muted, false, TextAlignmentOptions.MidlineRight);
            Place(headerRight.rectTransform, new Vector2(0.5f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-26f, 0f));
        }

        // The notification stack floats 80 px above the phone's top edge, a little in front of it, in its plane. A few
        // cards are made up front and more when the stack grows (RiderPhone.Notes.cs). Notes never take clicks, so they
        // cannot cover the call screen's buttons.
        private void BuildNote()
        {
            // On the canvas itself: at the rider's head for bubbles, carried beside the phone in its plane when it is out
            // (Move places it).
            noteLayer = Rect("Notes", canvasArea);
            noteLayer.anchorMin = noteLayer.anchorMax = new Vector2(0.5f, 0.5f);
            noteLayer.pivot = new Vector2(0.5f, 0f);
            noteLayer.sizeDelta = new Vector2(NoteWidth, NoteHeight);
            noteLayerGroup = noteLayer.gameObject.AddComponent<CanvasGroup>();
            noteLayerGroup.blocksRaycasts = false;
            noteLayerGroup.interactable = false;
            notePool.Clear();
            noteStack.Clear();
            noteFading.Clear();
            for (int i = 0; i < 4; i++) notePool.Add(BuildNoteCard(i));
        }

        private NoteCard BuildNoteCard(int index)
        {
            var note = new NoteCard { root = Rect("Note" + index, noteLayer) };
            note.root.anchorMin = note.root.anchorMax = new Vector2(0.5f, 0f);
            note.root.pivot = new Vector2(0.5f, 0f);
            note.root.sizeDelta = new Vector2(NoteWidth, NoteHeight);
            note.group = note.root.gameObject.AddComponent<CanvasGroup>();
            // The bubble's tail, behind the card so its top hides under the bottom edge (RiderPhone.Bubbles.cs draws and
            // places it).
            note.tailImage = Rect("Tail", note.root).gameObject.AddComponent<Image>();
            note.tailImage.color = ScreenColor;
            note.tailImage.raycastTarget = false;
            CartoonUiStyle.Frame(note.tailImage, false, 2f);
            note.tail = note.tailImage.rectTransform;
            note.tail.anchorMin = note.tail.anchorMax = new Vector2(0.5f, 0f);
            note.tail.pivot = new Vector2(0.5f, 1f);
            FitTail(note);
            var card = Panel("Card", note.root, ScreenColor, 24f);
            Stretch(card.rectTransform, 0f);
            note.card = card;
            note.iconBox = Panel("Icon", card.rectTransform, Mint, 16f);
            Place(note.iconBox.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, -30f), new Vector2(78f, 30f));
            note.icon = Label("Glyph", note.iconBox.rectTransform, 24f, Ink, true, TextAlignmentOptions.Center);
            Stretch(note.icon.rectTransform, 0f);
            note.source = Label("Source", card.rectTransform, 14f, Muted, false, TextAlignmentOptions.TopLeft);
            note.source.text = AppName + " · 지금";
            Place(note.source.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(94f, -34f), new Vector2(-18f, -8f));
            note.title = Label("Title", card.rectTransform, 19f, Ink, true, TextAlignmentOptions.TopLeft);
            Place(note.title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(94f, -64f), new Vector2(-18f, -32f));
            note.body = Label("Body", card.rectTransform, 15f, Muted, false, TextAlignmentOptions.TopLeft);
            Place(note.body.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(94f, -88f), new Vector2(-18f, -62f));
            BuildCartoonNote(note);
            note.root.gameObject.SetActive(false);
            return note;
        }

        private RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = uiLayer };
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        // The rounded sprite's 48 px corners are scaled to the asked radius.
        internal Sprite RoundedUiSprite => rounded;

        private Image Panel(string name, Transform parent, Color color, float radius, bool applyStyle = true)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            float corner = name is "Plate" or "Front" or "Screen" ? Mathf.Min(radius, 48f) : Mathf.Min(radius, 18f);
            image.pixelsPerUnitMultiplier = 48f / Mathf.Max(1f, corner);
            image.color = color;
            image.raycastTarget = false;
            if (applyStyle) CartoonUiStyle.PhonePanel(image, name);
            return image;
        }

        // Keep a label's box at least ~1.5x its font size tall: the Korean font's line is that high, and with the
        // ellipsis setting a line that does not fit vertically disappears.
        private TMP_Text Label(string name, Transform parent, float size, Color color, bool bold, TextAlignmentOptions align)
        {
            var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            if (CartoonUiStyle.DisplayRole(name)) CartoonUiStyle.Display(text);
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect, float inset)
            => Place(rect, Vector2.zero, Vector2.one, new Vector2(inset, inset), new Vector2(-inset, -inset));

        // A full-width band starting top pixels below the top of its parent.
        private static void Band(RectTransform rect, float top, float height)
            => Place(rect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -top - height), new Vector2(0f, -top));

        private static void Place(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }
}
