using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The compass bar at the top middle of the screen (user decision 2026-12-04, web mock UiMock/src/game/CompassBar.tsx).
    // It replaces the arrow bubble by the rider and the moving truck's screen marker. A dark strip whose ticks slide
    // sideways as the camera turns: 북·동·남·서 every 90 degrees (north is +z, the big map's up), a long tick every 45 and
    // a short one every 15, fading out at both ends; the small triangle in the middle is where the camera looks.
    // Markers sit on the strip at their bearing with a pill under them: the delivery target in its stage's colour with
    // its distance, and the moving truck (then the landlord's rolling bed) while that event runs. A marker outside the
    // strip's 180 degrees waits at its end with a chevron toward it. It fades out while the big map, a pause or the
    // settlement covers the screen, as those draw under it. Built at runtime on its own overlay canvas, which draws over
    // the camera-space HUD canvas and the phone but under the pigeon flock's overlay (order 10), so the flock still
    // covers it (Delivery Rider/Apply Rider Phone adds it).
    public sealed class CompassBar : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private MovingTruckEvent truckEvent;
        [SerializeField] private MeteorStrikeEvent meteorEvent;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite rounded;
        [Header("Placement (test values, 1920 x 1080 reference pixels)")]
        [Tooltip("Gap between the top of the screen and the bar.")]
        [SerializeField, Min(0f)] private float top = 18f;
        [SerializeField, Range(0.4f, 1f)] private float displayScale = 1f;
        [SerializeField] private bool hideDeliveryTarget;
        [Tooltip("A marker past the end of the strip stops this far in from it, leaving room for its chevron.")]
        [SerializeField, Min(0f)] private float edge = 44f;
        [Tooltip("How far in from each end the strip fades out.")]
        [SerializeField, Min(0)] private int fade = 90;

        // The strip shows 180 degrees across 720 px.
        private const float Width = 720f, Height = 52f, Span = 180f, PerDegree = Width / Span;
        private const float DotSize = 34f, RingSize = 40f, LabelY = -46f, LabelHeight = 26f, RowStep = 30f;
        private static readonly Color Track = new Color(14f / 255f, 18f / 255f, 22f / 255f, 0.52f);
        private static readonly Color North = new Color32(255, 122, 107, 255);
        private static readonly Color ToShop = new Color32(240, 160, 20, 255);
        private static readonly Color ToCustomer = new Color32(20, 180, 160, 255);
        private static readonly Color ToThief = new Color32(175, 95, 240, 255);
        private static readonly Color Truck = new Color32(226, 87, 59, 255);
        private static readonly Color Meteor = new Color32(238, 118, 40, 255);
        private static readonly Color Crater = new Color32(110, 88, 66, 255);
        private static readonly string[] Letters = { "북", "동", "남", "서" };

        private sealed class Marker
        {
            public RectTransform root, pin, label;
            public CanvasGroup pinGroup;
            public Image dot, pill;
            public TMP_Text glyph, text;
            public GameObject toLeft, toRight;
            public int meters = -1;
            public string name;
        }

        private RectTransform strip;
        private CanvasGroup group;
        private Marker target, truck, meteor;
        private Texture2D notchTexture;
        private Sprite notchSprite;
        private Camera view;
        private int uiLayer;

        private void Awake()
        {
            if (session == null) session = FindFirstObjectByType<DeliverySession>();
            if (truckEvent == null) truckEvent = FindFirstObjectByType<MovingTruckEvent>(FindObjectsInactive.Include);
            if (meteorEvent == null) meteorEvent = FindFirstObjectByType<MeteorStrikeEvent>(FindObjectsInactive.Include);
            Build();
        }

        private void OnDestroy()
        {
            if (notchSprite != null) Destroy(notchSprite);
            if (notchTexture != null) Destroy(notchTexture);
        }

        private void LateUpdate()
        {
            if (session == null || group == null) return;
            // Unscaled: it still fades while a pause or the settlement stops time.
            bool hidden = session.IsPaused || session.IsSettled || session.IsMapOpen && !session.IsCallOpen;
            group.alpha = Mathf.MoveTowards(group.alpha, hidden ? 0f : 1f, Time.unscaledDeltaTime * 4f);
            if (view == null) view = Camera.main;
            if (view == null || session.Player == null) return;

            float yaw = Mathf.Repeat(view.transform.eulerAngles.y, 360f);
            strip.anchoredPosition = new Vector2(Width / 2f - (yaw + 180f) * PerDegree, 0f);

            var order = session.ActiveOrder;
            var goal = session.Target;
            bool pointing = !hideDeliveryTarget && order != null && goal != null;
            if (pointing)
            {
                bool chasing = session.IsChasingFood;
                bool toShop = session.Stage == DeliveryStage.Pickup || session.IsRecoveringFood && !chasing;
                string word = chasing ? "도둑" : session.Stage == DeliveryStage.FoodDropped ? "음식" : toShop ? "가게" : "손님";
                Show(target, goal.position, yaw, chasing ? ToThief : toShop ? ToShop : ToCustomer, word, "", Mathf.RoundToInt(session.TargetDistance));
            }
            target.root.gameObject.SetActive(pointing);

            var lorry = truckEvent != null ? truckEvent.GuideTarget : null;
            if (lorry != null)
            {
                // The landlord asleep on the rolling bed: "Zz" until punched awake.
                string name = truckEvent.GuideLabel;
                Show(truck, lorry.position, yaw, Truck, name == "트럭" ? "트럭" : "Zz", name + " ", Mathf.RoundToInt(Flat(lorry.position - session.Player.position).magnitude));
            }
            truck.root.gameObject.SetActive(lorry != null);

            // C: the strike's warning or crater, only in scenes that carry this compass (the main scene does not).
            bool strikeMarked = meteorEvent != null && meteorEvent.HasMapMark;
            if (strikeMarked)
            {
                var at = meteorEvent.MapCentre;
                Show(meteor, at, yaw, meteorEvent.IsWarning ? Meteor : Crater, meteorEvent.IsWarning ? "경고" : "운석", "",
                    Mathf.RoundToInt(Flat(at - session.Player.position).magnitude));
                if (meteorEvent.IsWarning) meteor.pinGroup.alpha = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 7f);
            }
            meteor.root.gameObject.SetActive(strikeMarked);

            // Two pills that would overlap: the truck's drops a row.
            float row = 0f;
            if (pointing && lorry != null)
            {
                float gap = Mathf.Abs(target.root.anchoredPosition.x - truck.root.anchoredPosition.x);
                if (gap < (target.label.sizeDelta.x + truck.label.sizeDelta.x) / 2f + 6f) row = -RowStep;
            }
            truck.label.anchoredPosition = new Vector2(0f, LabelY + row);
        }

        // Puts a marker at its bearing on the strip, or at the strip's end with a chevron when it is behind the camera's
        // 180 degrees, and refreshes its words when the distance changes.
        private void Show(Marker marker, Vector3 at, float yaw, Color color, string word, string prefix, int meters)
        {
            var toward = Flat(at - session.Player.position);
            float bearing = toward.sqrMagnitude < 1e-6f ? yaw : Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
            float x = Width / 2f + Mathf.DeltaAngle(yaw, bearing) * PerDegree;
            bool left = x < edge, right = x > Width - edge;
            marker.root.anchoredPosition = new Vector2(Mathf.Clamp(x, edge, Width - edge), 0f);
            if (marker.toLeft.activeSelf != left) marker.toLeft.SetActive(left);
            if (marker.toRight.activeSelf != right) marker.toRight.SetActive(right);
            marker.pinGroup.alpha = left || right ? 0.8f : 1f;
            marker.dot.color = color;
            marker.pill.color = color;
            string name = prefix + word;
            if (meters == marker.meters && name == marker.name) return;
            marker.meters = meters;
            marker.name = name;
            marker.glyph.text = word;
            marker.text.text = $"{prefix}{meters}m";
            marker.label.sizeDelta = new Vector2(marker.text.GetPreferredValues(marker.text.text).x + 24f, LabelHeight);
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private void Build()
        {
            uiLayer = LayerMask.NameToLayer("UI");
            var canvasRect = Rect("CompassCanvas", transform);
            var canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // An overlay canvas draws over every camera-space canvas (the HUD, the phone) whatever its order; -1 keeps it
            // under the pigeon flock's overlay (10). The big map and the settlement are camera-space, so it hides itself.
            canvas.sortingOrder = -1;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            var bar = Rect("CompassBar", canvasRect);
            bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(0.5f, 1f);
            bar.sizeDelta = new Vector2(Width, Height);
            bar.anchoredPosition = new Vector2(0f, -top);
            bar.localScale = Vector3.one * displayScale;
            group = bar.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            // The track and its strip fade out toward both ends (a soft clip).
            var track = Rect("Track", bar);
            Stretch(track);
            track.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(fade, 0);
            Stretch(Panel("Back", track, Track, 14f).rectTransform);
            strip = Rect("Strip", track);
            strip.anchorMin = strip.anchorMax = strip.pivot = new Vector2(0f, 0.5f);
            strip.sizeDelta = new Vector2(Width * 4f, Height);
            // Ticks from -180 to 540 degrees, so any yaw has 90 degrees of ticks on each side without wrapping.
            for (int degrees = -180; degrees <= 540; degrees += 15)
            {
                int turn = (degrees % 360 + 360) % 360;
                float x = (degrees + 180) * PerDegree;
                if (turn % 90 == 0)
                {
                    var letter = Label("Letter", strip, 22f, turn == 0 ? North : Color.white, TextAlignmentOptions.Center);
                    letter.text = Letters[turn / 90];
                    var rect = letter.rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
                    rect.sizeDelta = new Vector2(48f, 40f);
                    rect.anchoredPosition = new Vector2(x, 0f);
                    continue;
                }
                bool mid = turn % 45 == 0;
                var tick = Rect("Tick", strip).gameObject.AddComponent<Image>();
                tick.raycastTarget = false;
                tick.color = new Color(1f, 1f, 1f, mid ? 0.7f : 0.45f);
                var t = tick.rectTransform;
                t.anchorMin = t.anchorMax = Vector2.zero;
                t.pivot = new Vector2(0.5f, 0f);
                t.sizeDelta = new Vector2(2f, mid ? 18f : 10f);
                t.anchoredPosition = new Vector2(x, mid ? 9f : 12f);
            }

            // Where the camera looks: a small notch at the top middle, with a soft shadow.
            notchSprite = Notch(out notchTexture);
            for (int i = 0; i < 2; i++)
            {
                var notch = Rect(i == 0 ? "NotchShadow" : "Notch", bar).gameObject.AddComponent<Image>();
                notch.sprite = notchSprite;
                notch.raycastTarget = false;
                notch.color = i == 0 ? new Color(0f, 0f, 0f, 0.5f) : Color.white;
                var n = notch.rectTransform;
                n.anchorMin = n.anchorMax = n.pivot = new Vector2(0.5f, 1f);
                n.sizeDelta = new Vector2(16f, 10f);
                n.anchoredPosition = new Vector2(0f, i == 0 ? 1f : 2f);
            }

            var markers = Rect("Markers", bar);
            Stretch(markers);
            // The truck first, so the delivery target draws over it.
            truck = BuildMarker(markers, "Truck");
            meteor = BuildMarker(markers, "Meteor");
            target = BuildMarker(markers, "Target");
        }

        private Marker BuildMarker(RectTransform parent, string name)
        {
            var marker = new Marker { root = Rect(name, parent) };
            marker.root.anchorMin = marker.root.anchorMax = new Vector2(0f, 0.5f);
            marker.root.sizeDelta = Vector2.zero;
            marker.pin = Rect("Pin", marker.root);
            marker.pinGroup = marker.pin.gameObject.AddComponent<CanvasGroup>();
            Circle("Ring", marker.pin, new Color(1f, 1f, 1f, 0.92f), RingSize);
            marker.dot = Circle("Dot", marker.pin, ToShop, DotSize);
            marker.glyph = Label("Glyph", marker.dot.rectTransform, 13f, Color.white, TextAlignmentOptions.Center);
            marker.glyph.rectTransform.sizeDelta = new Vector2(DotSize, DotSize);
            marker.toLeft = Chevron(marker.pin, -1f);
            marker.toRight = Chevron(marker.pin, 1f);

            marker.pill = Panel("Label", marker.root, ToShop, LabelHeight / 2f);
            marker.label = marker.pill.rectTransform;
            marker.label.sizeDelta = new Vector2(60f, LabelHeight);
            marker.label.anchoredPosition = new Vector2(0f, LabelY);
            marker.text = Label("Text", marker.label, 17f, Color.white, TextAlignmentOptions.Center);
            Stretch(marker.text.rectTransform);
            marker.root.gameObject.SetActive(false);
            return marker;
        }

        // A white chevron beside the dot, pointing the way to turn: two rounded bars meeting at the tip.
        private GameObject Chevron(RectTransform pin, float side)
        {
            var chevron = Rect(side < 0f ? "ToLeft" : "ToRight", pin);
            chevron.anchoredPosition = new Vector2(side * 30f + side * 5f, 0f);
            chevron.localScale = new Vector3(side, 1f, 1f);
            for (int i = 0; i < 2; i++)
            {
                var bar = Panel("Bar", chevron, Color.white, 1.75f);
                var b = bar.rectTransform;
                // Both pivot at the tip; one runs up and back, the other down and back.
                b.pivot = new Vector2(0.5f, i == 0 ? 0f : 1f);
                b.sizeDelta = new Vector2(3.5f, 13f);
                b.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
            }
            chevron.gameObject.SetActive(false);
            return chevron.gameObject;
        }

        // A downward triangle, anti-aliased, for the notch.
        private static Sprite Notch(out Texture2D texture)
        {
            const int w = 32, h = 20;
            texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            float slant = h / Mathf.Sqrt(w * w / 4f + h * h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Full width along the top row, a point at the bottom middle.
                    float px = x + 0.5f, py = y + 0.5f;
                    float half = py / h * (w / 2f);
                    float inside = Mathf.Min((half - Mathf.Abs(px - w / 2f)) * slant, h - py);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(inside + 0.5f) * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, w, h), new Vector2(0.5f, 1f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = uiLayer };
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        // The rounded sprite's 48 px corners are scaled to the asked radius.
        private Image Panel(string name, Transform parent, Color color, float radius)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 48f / Mathf.Max(1f, radius);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Image Circle(string name, Transform parent, Color color, float size)
        {
            var image = Panel(name, parent, color, size / 2f);
            image.rectTransform.sizeDelta = new Vector2(size, size);
            return image;
        }

        private TMP_Text Label(string name, Transform parent, float size, Color color, TextAlignmentOptions align)
        {
            var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.fontStyle = FontStyles.Bold;
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
