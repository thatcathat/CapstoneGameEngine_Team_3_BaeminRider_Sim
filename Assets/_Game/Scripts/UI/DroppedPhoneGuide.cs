using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The one gameplay marker available without a phone: find the physical item, including behind the camera.
    [DefaultExecutionOrder(700)]
    public sealed class DroppedPhoneGuide : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private RiderPhoneRecovery recovery;
        [SerializeField] private Camera view;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite rounded;
        [SerializeField, Min(0f)] private float edgePadding = 24f;
        private static readonly Vector2 CardSize = new Vector2(220f, 58f);
        private RectTransform canvasRect, marker, arrow;
        private CanvasGroup visibility;
        private TMP_Text distance;
        private Sprite triangle, joinedTailSprite, glossSprite, phoneSprite;
        private Image joinedTail;
        private int previousMeters = -1;

        private void Awake()
        {
            if (view == null) view = Camera.main;
            Build();
        }

        private void LateUpdate()
        {
            bool visible = session != null && recovery != null && !recovery.IsAvailable && !session.IsPaused && !session.IsSettled && view != null;
            visibility.alpha = visible ? 1f : 0f;
            if (!visible) { previousMeters = -1; return; }
            var size = canvasRect.rect.size;
            if (size.x < 1f || size.y < 1f) return;
            var position = recovery.DroppedPosition;
            var bent = CurvedWorld.Bend(position);
            var local = view.transform.InverseTransformPoint(bent);
            var safe = Screen.safeArea;
            var minimum = new Vector2(safe.xMin / Screen.width * size.x, safe.yMin / Screen.height * size.y) - size * 0.5f;
            var maximum = new Vector2(safe.xMax / Screen.width * size.x, safe.yMax / Screen.height * size.y) - size * 0.5f;
            // Reserve space for both the card and the arrow, on narrow windows as well as full screen.
            var center = (minimum + maximum) * 0.5f;
            var extent = Vector2.Max(Vector2.one, (maximum - minimum) * 0.5f - CardSize * 0.5f - Vector2.one * (edgePadding + 36f));
            Vector2 direction, point;
            bool onScreen = false;
            if (local.z > view.nearClipPlane)
            {
                var viewport = view.WorldToViewportPoint(bent);
                var projected = new Vector2((viewport.x - 0.5f) * size.x, (viewport.y - 0.5f) * size.y);
                point = projected + Vector2.up * 72f;
                onScreen = point.x >= center.x - extent.x && point.x <= center.x + extent.x
                    && point.y >= center.y - extent.y && point.y <= center.y + extent.y;
                direction = projected - center;
            }
            else { point = center; direction = new Vector2(local.x, local.y); }
            if (onScreen)
            {
                marker.anchoredPosition = point;
                arrow.anchoredPosition = new Vector2(0f, -44f);
                arrow.localRotation = Quaternion.identity;
            }
            else
            {
                if (direction.sqrMagnitude < 0.001f) direction = Vector2.down;
                direction.Normalize();
                float EdgeScale(Vector2 limit) => Mathf.Min(limit.x / Mathf.Max(0.0001f, Mathf.Abs(direction.x)),
                    limit.y / Mathf.Max(0.0001f, Mathf.Abs(direction.y)));
                marker.anchoredPosition = center + direction * EdgeScale(extent);
                arrow.anchoredPosition = direction * EdgeScale(CardSize * 0.5f + Vector2.one * 18f);
                arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg + 90f);
            }
            if (joinedTail != null)
            {
                joinedTail.enabled = onScreen;
                arrow.gameObject.SetActive(!onScreen);
            }
            int meters = Mathf.CeilToInt(Vector3.Distance(session.Player.position, position));
            if (meters == previousMeters) return;
            if (joinedTail != null) distance.SetText(CartoonUiStyle.DistanceTextFormat, meters);
            else distance.text = $"핸드폰 {meters}m";
            previousMeters = meters;
        }

        private void Build()
        {
            canvasRect = Rect("PhoneRecoveryCanvas", transform, Vector2.zero, Vector2.zero);
            canvasRect.anchorMin = Vector2.zero; canvasRect.anchorMax = Vector2.one;
            var canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 60;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f); scaler.matchWidthOrHeight = 1f;
            visibility = canvasRect.gameObject.AddComponent<CanvasGroup>();
            visibility.alpha = 0f; visibility.interactable = visibility.blocksRaycasts = false;
            marker = Rect("PhoneLocation", canvasRect, Vector2.zero, CardSize);
            var card = Panel(marker, CartoonUiStyle.Yellow);
            if (gameObject.scene.path == DestinationGuide.ExpandedScenePath)
            {
                card.pixelsPerUnitMultiplier = 48f / 14f;
                CartoonUiStyle.Frame(card, false, 3.5f);
                BuildCartoonCard();
            }
            else
            {
                CartoonUiStyle.Frame(card);
                var icon = Rect("PhoneIcon", marker, new Vector2(-83f, 0f), new Vector2(24f, 38f));
                Panel(icon, CartoonUiStyle.Ink);
                Panel(Rect("Screen", icon, new Vector2(0f, 2f), new Vector2(16f, 25f)), CartoonUiStyle.Mint);
                Panel(Rect("Home", icon, new Vector2(0f, -14f), new Vector2(7f, 2f)), CartoonUiStyle.Yellow);
                distance = Label("PhoneDistance", new Vector2(23f, 0f), new Vector2(164f, 46f), 24f);
                distance.text = "핸드폰";
            }
            arrow = Rect("Direction", marker, new Vector2(0f, -44f), new Vector2(28f, 20f));
            var arrowImage = arrow.gameObject.AddComponent<Image>();
            triangle = Triangle(); arrowImage.sprite = triangle;
            arrowImage.color = CartoonUiStyle.Yellow; arrowImage.raycastTarget = false;
            CartoonUiStyle.Frame(arrowImage, false, 2f);
        }

        private void BuildCartoonCard()
        {
            joinedTailSprite = DestinationGuide.MakeJoinedTailGlyph(CartoonUiStyle.Yellow);
            glossSprite = DestinationGuide.MakeGlossGlyph();
            phoneSprite = RiderPhone.MakeCallPhoneIcon();
            joinedTail = Decoration(Rect("JoinedTail", marker, Vector2.zero, new Vector2(34f, 24f)), joinedTailSprite);
            joinedTail.rectTransform.pivot = new Vector2(0.5f, 1f);
            joinedTail.rectTransform.anchoredPosition = new Vector2(0f, -25f);
            AddGloss(marker, new Vector2(-94f, 16f), 21f, 0.76f);

            var badge = Panel(Rect("PhoneBadge", marker, new Vector2(-81f, 0f), new Vector2(39f, 39f)), CartoonUiStyle.Mint);
            badge.pixelsPerUnitMultiplier = 48f / 19.5f;
            CartoonUiStyle.Frame(badge, false, 2f);
            AddGloss(badge.rectTransform, new Vector2(-10f, 9f), 17f, 0.8f);
            Decoration(Rect("PhoneIcon", badge.rectTransform, Vector2.zero, new Vector2(29f, 29f)), phoneSprite);

            var title = Label("PhoneLabel", new Vector2(-13f, 0f), new Vector2(84f, 39f), 19f);
            CartoonUiStyle.UseBubbleFont(title, 14f);
            title.text = "핸드폰";
            var capsule = Panel(Rect("DistanceCapsule", marker, new Vector2(68f, 0f), new Vector2(65f, 30f)),
                new Color32(248, 230, 188, 255));
            capsule.pixelsPerUnitMultiplier = 48f / 15f;
            AddGloss(capsule.rectTransform, new Vector2(-22f, 5f), 15f, 0.75f);
            distance = Label("PhoneDistance", new Vector2(68f, 0f), new Vector2(61f, 30f), 19f);
            CartoonUiStyle.UseBubbleFont(distance, 10f);
            distance.richText = true;
            distance.color = new Color32(22, 18, 14, 255);
            distance.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private TMP_Text Label(string name, Vector2 position, Vector2 size, float fontSize)
        {
            var label = Rect(name, marker, position, size).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.color = CartoonUiStyle.Ink;
            label.alignment = TextAlignmentOptions.Midline;
            label.raycastTarget = false;
            return label;
        }

        private void AddGloss(RectTransform parent, Vector2 position, float size, float opacity)
        {
            var gloss = Decoration(Rect("Gloss", parent, position, Vector2.one * size), glossSprite);
            gloss.color = new Color(1f, 1f, 1f, opacity);
        }

        private static Image Decoration(RectTransform rect, Sprite sprite)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private Image Panel(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>(); image.sprite = rounded;
            image.type = Image.Type.Sliced; image.color = color; image.raycastTarget = false;
            return image;
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
            rect.anchoredPosition = at; rect.sizeDelta = size; return rect;
        }
        private static Sprite Triangle()
        {
            const int width = 48, height = 32;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "PhoneGuideArrow", hideFlags = HideFlags.DontSave };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                pixels[y * width + x] = Mathf.Abs(x - 23.5f) <= (y + 0.5f) / height * 24f ? new Color32(255, 255, 255, 255) : new Color32();
            texture.SetPixels32(pixels); texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), Vector2.one * 0.5f, 100f);
        }
        private void OnDisable() { if (visibility != null) visibility.alpha = 0f; }
        private void OnDestroy()
        {
            foreach (var sprite in new[] { triangle, joinedTailSprite, glossSprite, phoneSprite })
            {
                if (sprite == null) continue;
                Destroy(sprite.texture);
                Destroy(sprite);
            }
        }
    }
}
