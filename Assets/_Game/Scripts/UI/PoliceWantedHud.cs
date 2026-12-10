using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // 수배 별 at the top right while the crackdown is on: filled ★ for each star, hollow ☆ up to the maximum. A new star
    // blinks; clearing them shows 「수배 해제」 for a moment. Built at runtime in the HUD's paper/ink/yellow look.
    [RequireComponent(typeof(PoliceCrackdownEvent))]
    public sealed class PoliceWantedHud : MonoBehaviour
    {
        [Tooltip("From the top right corner, 1920×1080 reference pixels.")]
        [SerializeField] private Vector2 offset = new Vector2(-36f, -150f);
        [SerializeField, Min(0.1f)] private float blinkSeconds = 1.2f;
        [SerializeField, Min(0.1f)] private float clearedSeconds = 2.5f;
        private PoliceCrackdownEvent crackdown;
        private DeliverySession session;
        private GameObject root;
        private RectTransform card;
        private Image face;
        private TMP_Text label, stars, banner;
        private RectTransform bannerBox;

        public bool IsShown => root != null && root.activeSelf && card.gameObject.activeSelf;
        public string StarText => stars != null ? stars.text : "";
        public string BannerText => bannerBox != null && bannerBox.gameObject.activeSelf ? banner.text : "";
        public bool IsBlinking => crackdown != null && Time.time - crackdown.StarsRaisedAt < blinkSeconds;

        private void Awake()
        {
            crackdown = GetComponent<PoliceCrackdownEvent>();
            session = FindFirstObjectByType<DeliverySession>();
        }

        private void LateUpdate()
        {
            bool cleared = Time.time - crackdown.ClearedAt < clearedSeconds;
            bool covered = session == null || session.IsPaused || session.IsSettled || session.IsMapOpen || SceneController.IsLoading;
            bool show = !covered && (crackdown.IsActive && !crackdown.IsLeaving || cleared);
            if (root == null) { if (!show) return; Build(); }
            card.gameObject.SetActive(show);
            bool unfair = Time.time - crackdown.UnfairAt < clearedSeconds;
            string note = unfair ? PoliceCrackdownEvent.UnfairText
                : crackdown.IsInspecting ? $"{PoliceCrackdownEvent.InspectHead} · {crackdown.InspectRemaining:0.0}초" : "";
            bannerBox.gameObject.SetActive(show && note.Length > 0);
            if (banner.text != note) banner.text = note;
            if (!show) return;
            int max = crackdown.Settings.MaximumStars, count = crackdown.Stars;
            string text = cleared && count == 0 ? "수배 해제" : new string('★', count) + new string('☆', max - count);
            if (stars.text != text) stars.text = text;
            label.text = "수배";
            bool blink = IsBlinking && Mathf.Repeat((Time.time - crackdown.StarsRaisedAt) * 6f, 1f) < 0.5f;
            face.color = blink ? CartoonUiStyle.Coral : count > 0 ? CartoonUiStyle.Yellow : CartoonUiStyle.Paper;
            float pulse = IsBlinking ? 1f + 0.12f * Mathf.Max(0f, 1f - (Time.time - crackdown.StarsRaisedAt) / blinkSeconds) : 1f;
            card.localScale = Vector3.one * pulse;
        }

        private void Build()
        {
            root = new GameObject("PoliceWantedHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            card = new GameObject("WantedCard", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            card.SetParent(root.transform, false);
            CartoonUiStyle.Box(card, Vector2.one, offset, new Vector2(330f, 72f));
            face = card.GetComponent<Image>();
            face.raycastTarget = false;
            CartoonUiStyle.Frame(face);
            label = Text("Label", 26f, CartoonUiStyle.Ink);
            Place(label.rectTransform, 14f, 74f);
            stars = Text("Stars", 40f, CartoonUiStyle.Ink);
            Place(stars.rectTransform, 88f, 230f);
            stars.characterSpacing = 4f;
            bannerBox = new GameObject("WantedNote", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            bannerBox.SetParent(root.transform, false);
            CartoonUiStyle.Box(bannerBox, Vector2.one, offset + new Vector2(0f, -84f), new Vector2(330f, 56f));
            var boxFace = bannerBox.GetComponent<Image>();
            boxFace.color = CartoonUiStyle.Coral;
            boxFace.raycastTarget = false;
            CartoonUiStyle.Frame(boxFace);
            banner = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            banner.rectTransform.SetParent(bannerBox, false);
            CartoonUiStyle.Display(banner);
            banner.fontSize = 28f; banner.enableAutoSizing = true; banner.fontSizeMin = 14f; banner.fontSizeMax = 28f;
            banner.color = CartoonUiStyle.Ink;
            banner.alignment = TextAlignmentOptions.Center;
            banner.raycastTarget = false;
            banner.rectTransform.anchorMin = Vector2.zero; banner.rectTransform.anchorMax = Vector2.one;
            banner.rectTransform.offsetMin = banner.rectTransform.offsetMax = Vector2.zero;
        }

        private TMP_Text Text(string name, float size, Color color)
        {
            var text = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.rectTransform.SetParent(card, false);
            CartoonUiStyle.Display(text);
            text.fontSize = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = 14f;
            text.fontSizeMax = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.raycastTarget = false;
            return text;
        }

        private static void Place(RectTransform rect, float left, float width)
        {
            rect.anchorMin = new Vector2(0f, 0f); rect.anchorMax = new Vector2(0f, 1f); rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(left, 0f);
            rect.sizeDelta = new Vector2(width, -8f);
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root);
        }
    }
}
