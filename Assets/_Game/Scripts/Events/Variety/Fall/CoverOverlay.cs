using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // events-trial pack Fall: a short screen cover (bubbles, newspaper, smoke, flash, octopus, blanket). Each event
    // builds its own overlay canvas under itself at runtime, so the prefab needs no scene UI. No text is drawn.
    // Hidden while a menu, the map or the call screen is open, like the pigeon flock cover.
    [RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
    public abstract class CoverOverlay : MonoBehaviour
    {
        private static Sprite circle;
        protected RectTransform area;
        private CanvasGroup group;
        private DeliverySession session;
        private float shownAt, length, alpha;
        private bool built;

        public bool Showing { get; private set; }
        protected float Elapsed => Time.time - shownAt;
        protected float Length => length;
        protected Vector2 Size => area.rect.size;
        protected virtual float FadeInSeconds => 0.12f;
        protected virtual float FadeOutSeconds => 0.25f;

        public static T Create<T>(Transform owner, DeliverySession session) where T : CoverOverlay
        {
            var root = new GameObject(typeof(T).Name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            root.transform.SetParent(owner, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var cover = root.AddComponent<T>();
            cover.session = session;
            return cover;
        }

        // Shows for at most `seconds` (the event may hide it sooner).
        public void Show(float seconds)
        {
            if (!built) { built = true; Build(); }
            Showing = true;
            shownAt = Time.time;
            length = Mathf.Max(0.1f, seconds);
            OnShow();
        }

        public void Press() { if (Showing) OnPress(); }

        public void Hide()
        {
            if (!Showing) return;
            Showing = false;
            OnHide();
        }

        protected abstract void Build();
        protected virtual void OnShow() { }
        protected virtual void OnPress() { }
        protected virtual void OnHide() { }
        // Called every frame while visible (also during the fade-out) with alpha 0..1.
        protected abstract void Paint(float dt, float visibility);

        private void Awake()
        {
            area = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;
        }

        private void Update()
        {
            if (Showing && (Time.time - shownAt >= length || session != null && session.IsSettled)) Hide();
            float dt = Time.deltaTime;
            alpha = Showing ? Mathf.MoveTowards(alpha, 1f, dt / FadeInSeconds) : Mathf.MoveTowards(alpha, 0f, dt / FadeOutSeconds);
            bool menu = session != null && (session.IsPaused || session.IsMapOpen || session.IsCallOpen);
            group.alpha = menu ? 0f : alpha;
            if (alpha > 0f && built) Paint(dt, alpha);
        }

        protected Image Picture(string name, Transform parent, Color color, Vector2 position, Vector2 size, float degrees = 0f, bool round = false)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)obj.transform;
            rect.SetParent(parent != null ? parent : transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, degrees);
            var image = obj.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (round) image.sprite = Circle;
            return image;
        }

        // A soft-edged white disc made at runtime (no texture asset), shared by every cover.
        protected static Sprite Circle
        {
            get
            {
                if (circle != null) return circle;
                const int size = 64;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * (size * 0.5f)) / (size * 0.5f);
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01((1f - d) * 12f) * 255f));
                    }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                circle = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
                circle.hideFlags = HideFlags.HideAndDontSave;
                return circle;
            }
        }
    }
}
