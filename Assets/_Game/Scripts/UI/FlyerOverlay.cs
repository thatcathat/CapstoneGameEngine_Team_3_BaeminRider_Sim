using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class FlyerOverlay : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private Image paper;
        private CanvasGroup group;
        private RectTransform area, image;
        private float duration, until, side = 1f;

        private void Awake()
        {
            area = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;
            group.ignoreParentGroups = true; // PhoneUiGate hides the whole HUD while the phone is lost; a flyer still hits the face.
            if (paper != null)
            {
                image = paper.rectTransform;
                paper.raycastTarget = false;
                var shade = paper.gameObject.AddComponent<Shadow>();
                shade.effectColor = new Color(.12f, .08f, .04f, .24f);
                shade.effectDistance = new Vector2(0f, -14f);
            }
        }

        private void OnEnable() { if (session != null) session.FlyerObscured += Show; }

        private void OnDisable()
        {
            if (session != null) session.FlyerObscured -= Show;
            until = 0f;
            if (group != null) group.alpha = 0f;
        }

        private void Show(float seconds, Vector3 direction)
        {
            if (image == null || paper.sprite == null) return;
            var camera = Camera.main;
            side = camera != null && Vector3.Dot(direction, camera.transform.right) > 0f ? -1f : 1f;
            duration = seconds;
            until = Time.time + seconds;
            Draw();
        }

        private void Update() { if (until > 0f) Draw(); }

        private void Draw()
        {
            float left = until - Time.time;
            if (left <= 0f || session.IsSettled || SceneController.IsLoading)
            { until = 0f; group.alpha = 0f; return; }
            if (session.IsPaused || session.IsMapOpen)
            { group.alpha = 0f; return; }

            var size = area.rect.size;
            float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((duration - left) / .10f));
            float peel = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Clamp01(left / .30f));
            float width = Mathf.Min(size.x * .58f, size.y * .81f);
            image.sizeDelta = new Vector2(width, width * paper.sprite.rect.height / paper.sprite.rect.width);
            image.anchoredPosition = new Vector2(side * size.x * (.54f * (1f - enter) - .17f * peel),
                size.y * (.07f * (1f - enter) - .56f * peel));
            image.localScale = new Vector3(1.12f - .12f * enter - .14f * peel, 1.10f - .10f * enter - .38f * peel, 1f);
            image.localRotation = Quaternion.Euler(-62f * peel, side * 32f * peel,
                side * (9f + 19f * (1f - enter) + 21f * peel));
            group.alpha = 1f - Mathf.InverseLerp(.69f, 1f, peel);
            Flutter(duration - left, Mathf.Clamp01(left / .30f));
        }

        // The wind shakes the sheet while it sticks.
        private void Flutter(float age, float stuck)
        {
            float now = Time.time, share = stuck * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.04f, .12f, age));
            image.localRotation *= Quaternion.Euler(Mathf.Sin(now * 23f + 1f) * 9f * share, Mathf.Sin(now * 31f) * 11f * share, Mathf.Sin(now * 31f) * 1.2f * share);
            image.localScale = Vector3.Scale(image.localScale,
                new Vector3(1f + .012f * Mathf.Sin(now * 38f) * share, 1f - .03f * Mathf.Abs(Mathf.Sin(now * 19f)) * share, 1f));
        }
    }
}
