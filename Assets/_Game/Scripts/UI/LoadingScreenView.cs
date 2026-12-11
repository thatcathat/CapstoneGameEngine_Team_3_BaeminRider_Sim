using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeliveryRider
{
    public sealed class LoadingScreenView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform cover, paper, stamp;
        [SerializeField] private TMP_Text heading, context, equipment, balance, checklist, waitHint, approval;
        [SerializeField] private GameObject errorActions;
        [SerializeField] private Button retry, backToTitle;
        [SerializeField] private AudioSource effects;
        [SerializeField] private AudioClip feedSound, stampSound, tearSound;

        private const float PreApprovalTravel = 0.76f, LeadInTravel = 0.25f, FeedStep = 5f, FeedInterval = 0.095f;
        // A stalled scene-load frame must not finish the presentation before the next draw.
        private static float AnimationDelta => Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        private UnityEngine.UI.Image backdropImage;
        private float progress, shownTravel, shownAt, nextFeedAt;
        private bool failed, ready, leaving, shiftDetailsReady;

        public void Configure(CanvasGroup canvasGroup, RectTransform backdrop, RectTransform receipt, RectTransform seal,
            TMP_Text title, TMP_Text place, TMP_Text gear, TMP_Text cash, TMP_Text checks, TMP_Text waiting, TMP_Text sealText,
            GameObject actions, Button again, Button titleButton, AudioSource soundSource, AudioClip feed, AudioClip mark, AudioClip tear)
        {
            group = canvasGroup; cover = backdrop; paper = receipt; stamp = seal;
            heading = title; context = place; equipment = gear; balance = cash; checklist = checks; waitHint = waiting; approval = sealText;
            errorActions = actions; retry = again; backToTitle = titleButton;
            effects = soundSource; feedSound = feed; stampSound = mark; tearSound = tear;
        }

        private void Awake() => backdropImage = cover.GetComponent<UnityEngine.UI.Image>();

        public void Bind(Action retryAction, Action titleAction)
        {
            retry.onClick.AddListener(() => retryAction());
            backToTitle.onClick.AddListener(() => titleAction());
        }

        public void Show(string place, bool game, bool immediate)
        {
            gameObject.SetActive(true);
            failed = ready = leaving = false;
            shiftDetailsReady = !game;
            errorActions.SetActive(false);
            waitHint.gameObject.SetActive(false);
            stamp.gameObject.SetActive(false);
            paper.gameObject.SetActive(true);
            paper.localRotation = Quaternion.identity;
            paper.localScale = Vector3.one;
            SetCoverOpacity(1f);
            progress = shownTravel = 0f;
            shownAt = nextFeedAt = Time.unscaledTime;
            heading.text = game ? "배달 준비표" : "배달 센터";
            context.text = place;
            equipment.text = game ? "" : "업무 · 타이틀로 이동";
            balance.text = game ? "" : "오늘도 무사 배달!";
            checklist.text = game ? "동네 지도  /  교통\n행인  /  오늘의 거리" : "메뉴 화면 준비";
            approval.text = game ? "출발 승인" : "준비 완료";
            effects.Stop();
            group.alpha = immediate ? 1f : 0f;
            group.blocksRaycasts = true;
            group.interactable = true;
            DrawPaper();
        }

        public void SetShiftDetails(int day, string vehicle, long cash, long stars)
        {
            equipment.text = $"{day}일차  ·  {vehicle}";
            balance.text = $"보유 현금  {cash:N0}원   /   누적 별  {stars:N0}개";
            shiftDetailsReady = true;
        }

        public void SetProgress(float value) => progress = Mathf.Max(progress, Mathf.Clamp01(value));

        private float ViewHeight => ((RectTransform)group.transform).rect.height;

        private void DrawPaper()
        {
            // At rest the sheet is centered and 76% of the viewport height. At zero its top is just below the screen.
            float travelDistance = (ViewHeight + paper.rect.height) * 0.5f + FeedStep;
            float remaining = (1f - shownTravel) * travelDistance;
            if (!ready || shownTravel < 1f) remaining = Mathf.Ceil(remaining / FeedStep) * FeedStep;
            paper.anchoredPosition = Vector2.down * remaining;
        }

        public IEnumerator Present()
        {
            // Let the header actually reach the screen before scene activation can stall rendering.
            float alphaFrom = group.alpha;
            const float duration = 0.24f;
            for (float elapsed = 0f; elapsed < duration; elapsed += AnimationDelta)
            {
                group.alpha = Mathf.Lerp(alphaFrom, 1f, Smooth(0f, 0.16f, elapsed));
                yield return null;
            }
            group.alpha = 1f;
            yield return null;
        }

        public IEnumerator Finish()
        {
            // Only the finished load can reveal the last line and barcode.
            ready = true;
            waitHint.gameObject.SetActive(false);
            while (shownTravel < 1f) yield return null;
            stamp.gameObject.SetActive(true);
            PlayEffect(stampSound, 0.62f);
            const float stampHold = 0.35f;
            for (float elapsed = 0f; elapsed < stampHold; elapsed += AnimationDelta)
            {
                stamp.localScale = Vector3.one * Mathf.Lerp(1.24f, 1f, Mathf.Clamp01(elapsed / 0.095f));
                yield return null;
            }
            stamp.localScale = Vector3.one;
            PlayEffect(tearSound, 0.48f);
            leaving = true;
            yield return FlyReceipt(paper, (RectTransform)group.transform, SetCoverOpacity);
            group.blocksRaycasts = false;
            gameObject.SetActive(false);
        }

        internal static IEnumerator FlyReceipt(RectTransform paper, RectTransform area, Action<float> coverOpacity = null)
        {
            const float duration = 0.62f;
            var size = paper.rect.size;
            var page = CapturePrint(paper, area, size);
            ReceiptSheet flight = null;
            try
            {
                float focal = area.rect.height / (2f * Mathf.Tan(ReceiptSheet.FieldOfView * 0.5f * Mathf.Deg2Rad));
                float rest = focal / Mathf.Max(1f, size.y);
                if (page != null)
                {
                    flight = new GameObject("Departing receipt", typeof(RectTransform)).AddComponent<ReceiptSheet>();
                    var flightRect = flight.rectTransform;
                    flightRect.SetParent(area, false);
                    flightRect.anchorMin = Vector2.zero;
                    flightRect.anchorMax = Vector2.one;
                    flightRect.offsetMin = flightRect.offsetMax = Vector2.zero;
                    flight.raycastTarget = false;
                    flight.SetPrint(page, Color.white, size);
                    paper.gameObject.SetActive(false);
                }
                for (float elapsed = 0f; elapsed < duration; elapsed += AnimationDelta)
                {
                    float t = elapsed / duration;
                    float lift = Smooth(0f, 0.26f, t);
                    float travel = Mathf.Pow(Mathf.InverseLerp(0.08f, 1f, t), 2f);
                    float distance = rest * (1f - 0.09f * lift + 1.3f * travel);
                    var center = new Vector2(area.rect.width * 0.72f, area.rect.height * 0.72f) * travel;
                    center += new Vector2(-0.02f * area.rect.width, 0.045f * area.rect.height) * lift * (1f - travel);
                    if (flight != null)
                    {
                        float depthScale = distance / Mathf.Max(1f, focal);
                        flight.Show(new ReceiptSheet.Pose {
                            X = center.x * depthScale, Y = center.y * depthScale, Distance = distance,
                            Turn = new Vector3(-0.42f * lift + 0.9f * travel, 0.2f * lift + 1.04f * travel, -0.17f * lift - 0.28f * travel),
                            Held = Mathf.Lerp(0.5f, 0f, Smooth(0.02f, 0.42f, t)),
                            Bow = 1.7f * lift * (1f - 0.73f * travel),
                            Curl = 0.46f * lift * (1f - 0.55f * travel),
                            Wave = 0.40f * Smooth(0.12f, 0.55f, t), Time = elapsed,
                            Calm = 1f - 0.66f * lift
                        });
                    }
                    else
                    {
                        // Retain a visible departure if the active renderer cannot capture a receipt.
                        paper.anchoredPosition = center;
                        paper.localScale = Vector3.one * (rest / Mathf.Max(0.01f, distance));
                        paper.localRotation = Quaternion.Euler(0f, 0f, -24f * lift);
                    }
                    coverOpacity?.Invoke(1f - Smooth(0.04f, 0.92f, t));
                    yield return null;
                }
                coverOpacity?.Invoke(0f);
            }
            finally
            {
                if (flight != null)
                {
                    flight.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(flight.gameObject);
                }
                if (page != null) RenderTexture.ReleaseTemporary(page);
            }
        }

        private static RenderTexture CapturePrint(RectTransform paper, RectTransform area, Vector2 size)
        {
            if (size.x < 1f || size.y < 1f) return null;
            var printer = new GameObject("Receipt printer");
            RenderTexture page = null;
            bool captured = false;
            try
            {
                // A canvas under the on-screen canvas inherits its overlay render mode and the print camera sees nothing.
                printer.transform.position = Vector3.down * 3000f;
                var printCanvas = new GameObject("Print surface", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                printCanvas.transform.SetParent(printer.transform, false);
                printCanvas.transform.localPosition = Vector3.forward * 5f;
                printCanvas.transform.localScale = Vector3.one * 0.01f;
                printCanvas.renderMode = RenderMode.WorldSpace;
                var sourceCanvas = area.GetComponent<Canvas>();
                if (sourceCanvas != null) printCanvas.additionalShaderChannels = sourceCanvas.additionalShaderChannels;
                ((RectTransform)printCanvas.transform).sizeDelta = size;
                var copy = UnityEngine.Object.Instantiate(paper, printCanvas.transform, false);
                copy.anchorMin = copy.anchorMax = Vector2.one * 0.5f;
                copy.sizeDelta = size;
                copy.anchoredPosition = Vector2.zero;
                foreach (var part in printCanvas.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = area.gameObject.layer;

                var eye = new GameObject("Print camera").AddComponent<Camera>();
                eye.transform.SetParent(printer.transform, false);
                eye.enabled = false;
                eye.orthographic = true;
                eye.orthographicSize = size.y * 0.005f;
                eye.aspect = size.x / size.y;
                eye.nearClipPlane = 0.1f;
                eye.farClipPlane = 10f;
                eye.clearFlags = CameraClearFlags.SolidColor;
                eye.backgroundColor = Color.clear;
                eye.cullingMask = 1 << area.gameObject.layer;
                eye.allowHDR = false;
                var data = eye.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = data.renderShadows = false;
                data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.Off;

                float captureScale = Mathf.Min(2f, 1600f / Mathf.Max(size.x, size.y));
                page = RenderTexture.GetTemporary(Mathf.CeilToInt(size.x * captureScale), Mathf.CeilToInt(size.y * captureScale),
                    24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                page.filterMode = FilterMode.Bilinear;
                page.wrapMode = TextureWrapMode.Clamp;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = page };
                if (!RenderPipeline.SupportsRenderRequest(eye, request)) return null;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(eye, request);
                captured = true;
                return page;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Could not render the receipt for flight: {exception.Message}", paper);
                return null;
            }
            finally
            {
                printer.SetActive(false);
                UnityEngine.Object.Destroy(printer);
                if (!captured && page != null) RenderTexture.ReleaseTemporary(page);
            }
        }

        private void SetCoverOpacity(float alpha)
        {
            var color = backdropImage.color;
            color.a = alpha;
            backdropImage.color = color;
        }

        private static float Smooth(float from, float to, float value)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        public void ShowError()
        {
            gameObject.SetActive(true);
            failed = true;
            effects.Stop();
            group.alpha = 1f;
            group.blocksRaycasts = true;
            SetCoverOpacity(1f);
            paper.gameObject.SetActive(false);
            waitHint.gameObject.SetActive(false);
            errorActions.SetActive(true);
            retry.Select();
        }

        private void Update()
        {
            if (failed || leaving) return;
            float target = ready ? 1f : Mathf.Lerp(LeadInTravel, PreApprovalTravel, progress);
            // The shift snapshot must be filled before its first line reaches the screen edge.
            if (!shiftDetailsReady) target = Mathf.Min(target, 0.29f);
            float previous = shownTravel;
            shownTravel = Mathf.MoveTowards(shownTravel, target, AnimationDelta * 1.45f);
            if (shownTravel > previous && Time.unscaledTime >= nextFeedAt)
            {
                nextFeedAt = Time.unscaledTime + FeedInterval;
                PlayEffect(feedSound, 0.25f);
            }
            DrawPaper();
            if (!ready && !waitHint.gameObject.activeSelf && Time.unscaledTime - shownAt > 1.2f)
                waitHint.gameObject.SetActive(true);
        }

        private void PlayEffect(AudioClip clip, float volume)
        {
            var audio = AudioManager.Instance;
            if (clip != null && (audio == null || !audio.IsMuted))
                effects.PlayOneShot(clip, volume * (audio != null ? audio.SfxVolume : 1f));
        }
    }
}
