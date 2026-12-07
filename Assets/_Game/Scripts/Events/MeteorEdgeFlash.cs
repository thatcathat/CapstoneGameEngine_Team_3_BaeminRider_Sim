using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // C of design doc 8.9: a short orange glow at the screen's edges when the impact is close. There is no white-out;
    // the middle stays clear. Built at runtime on its own overlay canvas, so no scene or prefab is edited.
    public sealed class MeteorEdgeFlash : MonoBehaviour
    {
        private const int TextureWidth = 160, TextureHeight = 90;
        private static readonly Color FlashOrange = new Color(1f, 0.42f, 0.08f);
        private float seconds, peak, elapsed;
        private CanvasGroup group;
        private Texture2D texture;

        public static void Spawn(float duration, float alpha)
        {
            var go = new GameObject("MeteorEdgeFlash");
            go.AddComponent<MeteorEdgeFlash>().Begin(duration, alpha);
        }

        private void Begin(float duration, float alpha)
        {
            seconds = Mathf.Max(0.05f, duration);
            peak = Mathf.Clamp01(alpha);
            int ui = LayerMask.NameToLayer("UI");
            gameObject.layer = ui >= 0 ? ui : 5;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Above the camera-space HUD and the phone, under the pigeon flock's overlay (10).
            canvas.sortingOrder = 5;
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            group.alpha = 0f;

            var glow = new GameObject("Glow", typeof(RectTransform), typeof(RawImage)) { layer = gameObject.layer };
            glow.transform.SetParent(transform, false);
            var rect = (RectTransform)glow.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = glow.GetComponent<RawImage>();
            texture = BuildTexture();
            image.texture = texture;
            image.color = FlashOrange;
            image.raycastTarget = false;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / seconds);
            group.alpha = peak * Mathf.Sin(Mathf.PI * t);
            if (t >= 1f) Destroy(gameObject);
        }

        // Orange at the frame, clear in the middle.
        private static Texture2D BuildTexture()
        {
            var texture = new Texture2D(TextureWidth, TextureHeight, TextureFormat.RGBA32, false)
            {
                name = "MeteorEdgeFlash",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[TextureWidth * TextureHeight];
            for (int y = 0; y < TextureHeight; y++)
            {
                for (int x = 0; x < TextureWidth; x++)
                {
                    float nx = Mathf.Abs((x + 0.5f) / TextureWidth * 2f - 1f);
                    float ny = Mathf.Abs((y + 0.5f) / TextureHeight * 2f - 1f);
                    float edge = Mathf.InverseLerp(0.55f, 1f, Mathf.Max(nx, ny));
                    edge *= edge;
                    pixels[y * TextureWidth + x] = new Color32(255, 255, 255, (byte)(edge * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            if (texture != null) Destroy(texture);
        }
    }
}
