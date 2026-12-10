using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeliveryRider
{
    // WASTED (경찰 단속에 잡힘, 패러디): for a few real seconds the screen drains to grey, time runs slow and a big WASTED
    // sits in the middle. Only the form is borrowed: the word is set in the game's display face (Black Han Sans), no other
    // game's font or sound. Time: slowed only if it was running normally, given back only if nobody (pause, call screen,
    // settlement) changed it meanwhile.
    public sealed class WastedScreen : MonoBehaviour
    {
        public const string Word = "WASTED";
        [Tooltip("The game's display face (Black Han Sans); its Latin letters are made into a runtime font for the word.")]
        [SerializeField] private Font displayFace;
        [SerializeField] private Color wordColor = new Color32(214, 40, 40, 255);
        [SerializeField, Range(0f, 1f)] private float bandAlpha = 0.55f;
        [SerializeField, Min(0.01f)] private float fadeSeconds = 0.25f;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform word;
        private TMP_Text wordText;
        private Volume volume;
        private UniversalAdditionalCameraData cameraData;
        private bool postProcessingWas, slowed;
        private float shownAt = float.NegativeInfinity, seconds, slowScale = 1f;

        public bool IsShowing => Time.unscaledTime - shownAt < seconds;
        public float GreyWeight => volume != null ? volume.weight : 0f;
        public bool WordShown => group != null && group.alpha > 0.5f && wordText != null && wordText.text == Word;
        public bool IsSlowing => slowed;

        public void Play(float realSeconds, float timeScale)
        {
            Build();
            seconds = realSeconds;
            shownAt = Time.unscaledTime;
            slowScale = timeScale;
            slowed = Mathf.Approximately(Time.timeScale, 1f);
            if (slowed) Time.timeScale = slowScale;
            var camera = Camera.main;
            cameraData = camera != null ? camera.GetUniversalAdditionalCameraData() : null;
            if (cameraData != null) { postProcessingWas = cameraData.renderPostProcessing; cameraData.renderPostProcessing = true; }
            canvas.gameObject.SetActive(true);
            word.localScale = Vector3.one * 1.6f;
        }

        private void Update()
        {
            if (canvas == null || !canvas.gameObject.activeSelf) return;
            float age = Time.unscaledTime - shownAt;
            // Someone else stopped or restarted time (pause, call, settlement): it is theirs now.
            if (slowed && !Mathf.Approximately(Time.timeScale, slowScale)) slowed = false;
            if (age >= seconds) { End(); return; }
            float fadeIn = Mathf.Clamp01(age / fadeSeconds), fadeOut = Mathf.Clamp01((seconds - age) / fadeSeconds);
            float weight = Mathf.Min(fadeIn, fadeOut);
            volume.weight = weight;
            group.alpha = Mathf.Min(Mathf.Clamp01((age - 0.15f) / fadeSeconds), fadeOut);
            word.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - 0.15f) / 0.3f)));
        }

        private void End()
        {
            if (slowed && Mathf.Approximately(Time.timeScale, slowScale)) Time.timeScale = 1f;
            slowed = false;
            seconds = 0f;
            if (volume != null) volume.weight = 0f;
            if (cameraData != null) cameraData.renderPostProcessing = postProcessingWas;
            cameraData = null;
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        private void OnDisable() => End();

        private void OnDestroy()
        {
            if (canvas != null) Destroy(canvas.gameObject);
            if (volume != null) { Destroy(volume.sharedProfile); Destroy(volume.gameObject); }
        }

        private void Build()
        {
            if (canvas != null) return;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var colour = profile.Add<ColorAdjustments>(true);
            colour.saturation.Override(-100f);
            colour.postExposure.Override(-0.35f);
            colour.contrast.Override(10f);
            var holder = new GameObject("WastedGrey");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, gameObject.scene);
            volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.weight = 0f;
            volume.sharedProfile = profile;

            var root = new GameObject("WastedScreen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            group = root.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;
            var band = new GameObject("Band", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            band.SetParent(root.transform, false);
            band.anchorMin = new Vector2(0f, 0.5f); band.anchorMax = new Vector2(1f, 0.5f);
            band.sizeDelta = new Vector2(0f, 220f);
            var bandImage = band.GetComponent<Image>();
            bandImage.color = new Color(0f, 0f, 0f, bandAlpha);
            bandImage.raycastTarget = false;
            word = new GameObject("Word", typeof(RectTransform)).GetComponent<RectTransform>();
            word.SetParent(root.transform, false);
            word.sizeDelta = new Vector2(1400f, 260f);
            wordText = word.gameObject.AddComponent<TextMeshProUGUI>();
            var face = displayFace != null ? TMP_FontAsset.CreateFontAsset(displayFace) : null;
            wordText.font = face != null ? face : CartoonUiStyle.DisplayFont;
            wordText.text = Word;
            wordText.fontSize = 190f;
            wordText.characterSpacing = 6f;
            wordText.alignment = TextAlignmentOptions.Center;
            wordText.color = wordColor;
            wordText.raycastTarget = false;
            wordText.outlineWidth = 0.18f;
            wordText.outlineColor = new Color32(20, 12, 12, 255);
            root.SetActive(false);
        }

        public void Configure(Font face) => displayFace = face;
    }
}
