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
        private Sprite triangle;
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
            int meters = Mathf.CeilToInt(Vector3.Distance(session.Player.position, position));
            if (meters != previousMeters) { distance.text = $"핸드폰 {meters}m"; previousMeters = meters; }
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
            var card = Panel(marker, CartoonUiStyle.Yellow); CartoonUiStyle.Frame(card);
            var icon = Rect("PhoneIcon", marker, new Vector2(-83f, 0f), new Vector2(24f, 38f));
            Panel(icon, CartoonUiStyle.Ink);
            Panel(Rect("Screen", icon, new Vector2(0f, 2f), new Vector2(16f, 25f)), CartoonUiStyle.Mint);
            Panel(Rect("Home", icon, new Vector2(0f, -14f), new Vector2(7f, 2f)), CartoonUiStyle.Yellow);
            distance = Rect("PhoneDistance", marker, new Vector2(23f, 0f), new Vector2(164f, 46f)).gameObject.AddComponent<TextMeshProUGUI>();
            distance.font = font; distance.fontSize = 24f; distance.fontStyle = FontStyles.Bold;
            distance.color = CartoonUiStyle.Ink; distance.alignment = TextAlignmentOptions.Midline;
            distance.raycastTarget = false; distance.text = "핸드폰";
            arrow = Rect("Direction", marker, new Vector2(0f, -44f), new Vector2(28f, 20f));
            var arrowImage = arrow.gameObject.AddComponent<Image>();
            triangle = Triangle(); arrowImage.sprite = triangle;
            arrowImage.color = CartoonUiStyle.Yellow; arrowImage.raycastTarget = false;
            CartoonUiStyle.Frame(arrowImage, false, 2f);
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
        private void OnDestroy() { if (triangle != null) { Destroy(triangle.texture); Destroy(triangle); } }
    }
}
