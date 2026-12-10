using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // A short-lived hint toward the rendered sky meteor, independent of whether the rider still has their phone.
    [DefaultExecutionOrder(1100)]
    public sealed class MeteorDirectionGuide : MonoBehaviour
    {
        private static readonly Vector2 CardSize = new Vector2(164f, 48f);
        private static readonly Color Orange = new Color32(255, 170, 82, 255);
        private const float EdgePadding = 32f;
        private MeteorWarningVisual warning;
        private DeliverySession session;
        private Camera view;
        private RectTransform canvasRect, marker, arrow;
        private CanvasGroup visibility;
        private TMP_Text label;
        private int previousSeconds = -1;

        public void Begin(MeteorWarningVisual source, DeliverySession deliverySession, Camera camera, MeteorStrikeSettings settings)
        {
            warning = source;
            session = deliverySession;
            view = camera;
            canvasRect = Rect("MeteorDirectionCanvas", transform, Vector2.zero, Vector2.zero);
            canvasRect.anchorMin = Vector2.zero;
            canvasRect.anchorMax = Vector2.one;
            var canvas = canvasRect.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Below the pigeon flock's overlay, like the existing compass.
            canvas.sortingOrder = 6;
            var scaler = canvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            visibility = canvasRect.gameObject.AddComponent<CanvasGroup>();
            visibility.interactable = visibility.blocksRaycasts = false;
            visibility.alpha = 0f;
            marker = Rect("MeteorDirection", canvasRect, Vector2.zero, CardSize);
            var card = marker.gameObject.AddComponent<UnityEngine.UI.Image>();
            card.sprite = settings.WarningGuideCard;
            card.type = UnityEngine.UI.Image.Type.Sliced;
            card.color = Orange;
            card.raycastTarget = false;
            CartoonUiStyle.Frame(card);
            label = Rect("Label", marker, Vector2.zero, CardSize - Vector2.one * 12f).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = settings.WarningGuideFont;
            label.fontSize = 24f;
            label.fontStyle = FontStyles.Bold;
            label.color = CartoonUiStyle.Ink;
            label.alignment = TextAlignmentOptions.Midline;
            if (gameObject.scene.path == DestinationGuide.ExpandedScenePath)
                CartoonUiStyle.UseBubbleFont(label, 14f);
            label.raycastTarget = false;
            arrow = Rect("Arrow", marker, Vector2.zero, new Vector2(28f, 28f));
            AddArrowBar(new Vector2(0f, 5f), -45f);
            AddArrowBar(new Vector2(0f, -5f), 45f);
        }

        private void AddArrowBar(Vector2 at, float angle)
        {
            var rect = Rect("Chevron", arrow, at, new Vector2(20f, 6f));
            rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = Orange;
            image.raycastTarget = false;
            CartoonUiStyle.Frame(image, false, 1.5f);
        }

        private void LateUpdate()
        {
            if (visibility == null) return;
            bool visible = warning != null && warning.isActiveAndEnabled && warning.RemainingSeconds > 0f
                && view != null && session != null && !session.IsPaused && !session.IsMapOpen && !session.IsSettled;
            visibility.alpha = 0f;
            if (!visible) return;
            var size = canvasRect.rect.size;
            if (size.x < 1f || size.y < 1f || Screen.width < 1 || Screen.height < 1) return;
            var position = warning.DisplayPosition;
            var local = view.transform.InverseTransformPoint(position);
            var viewport = view.WorldToViewportPoint(position);
            if (local.z > view.nearClipPlane && local.z < view.farClipPlane
                && viewport.x >= 0.03f && viewport.x <= 0.97f && viewport.y >= 0.03f && viewport.y <= 0.97f) return;

            var safe = Screen.safeArea;
            var minimum = new Vector2(safe.xMin / Screen.width * size.x, safe.yMin / Screen.height * size.y) - size * 0.5f;
            var maximum = new Vector2(safe.xMax / Screen.width * size.x, safe.yMax / Screen.height * size.y) - size * 0.5f;
            var center = (minimum + maximum) * 0.5f;
            // Reserve the card, chevron and frame inside the safe area, even in narrow windows.
            var extent = Vector2.Max(Vector2.one, (maximum - minimum) * 0.5f - CardSize * 0.5f - Vector2.one * (EdgePadding + 36f));
            Vector2 direction;
            if (local.z > view.nearClipPlane)
            {
                var screen = view.WorldToScreenPoint(position);
                direction = new Vector2(screen.x / Screen.width * size.x, screen.y / Screen.height * size.y) - size * 0.5f - center;
            }
            else direction = new Vector2(local.x, local.y);
            if (direction.sqrMagnitude < 0.001f) direction = Vector2.down;
            direction.Normalize();
            marker.anchoredPosition = center + direction * EdgeScale(direction, extent);
            arrow.anchoredPosition = direction * EdgeScale(direction, CardSize * 0.5f + Vector2.one * 18f);
            arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            int seconds = Mathf.CeilToInt(warning.RemainingSeconds);
            if (seconds != previousSeconds)
            {
                label.text = $"운석 · {seconds}초";
                previousSeconds = seconds;
            }
            visibility.alpha = 1f;
        }

        private static float EdgeScale(Vector2 direction, Vector2 extent)
            => Mathf.Min(extent.x / Mathf.Max(0.0001f, Mathf.Abs(direction.x)), extent.y / Mathf.Max(0.0001f, Mathf.Abs(direction.y)));

        private static RectTransform Rect(string name, Transform parent, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
            return rect;
        }

        private void OnDisable() { if (visibility != null) visibility.alpha = 0f; }
    }
}
