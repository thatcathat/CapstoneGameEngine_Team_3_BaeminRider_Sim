using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // events-trial pack Day: the single line that names today's effect when the day starts. It counts down only while
    // it can be seen and never shows over a pause, the phone map or call, or the settlement and its upgrade shop.
    // Same light card as the moving truck's banner, a little higher so the two never sit on each other.
    public sealed class DayBanner : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite card;
        [SerializeField] private Vector2 position = new Vector2(0f, -220f);
        [SerializeField] private Vector2 size = new Vector2(720f, 64f);
        [SerializeField] private int sortingOrder = 39;

        private GameObject root;
        private TMP_Text label;
        private float remaining;

        public void Show(string line, float seconds)
        {
            if (string.IsNullOrEmpty(line) || font == null) return;
            if (root == null) Build();
            label.text = line;
            remaining = Mathf.Max(0.1f, seconds);
            Refresh();
        }

        private void Update()
        {
            if (root == null) return;
            if (Visible) remaining -= Time.deltaTime;
            Refresh();
        }

        private bool Visible => remaining > 0f && session != null && !session.IsPaused && !session.IsSettled && !session.IsMapOpen;

        private void Refresh()
        {
            bool show = Visible;
            if (root.activeSelf != show) root.SetActive(show);
        }

        private void Build()
        {
            root = new GameObject("DayBannerCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = new GameObject("Card", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)panel.transform;
            rect.SetParent(root.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = panel.GetComponent<Image>();
            image.sprite = card;
            image.type = card != null ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = 48f / 20f;
            image.color = new Color(1f, 1f, 1f, 0.96f);
            image.raycastTarget = false;

            var text = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            var textRect = (RectTransform)text.transform;
            textRect.SetParent(rect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(24f, 6f);
            textRect.offsetMax = new Vector2(-24f, -6f);
            label = text.GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.enableAutoSizing = true;
            label.fontSizeMin = 20f;
            label.fontSizeMax = 30f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color32(29, 43, 51, 255);
            label.raycastTarget = false;
            root.SetActive(false);
        }
    }
}
