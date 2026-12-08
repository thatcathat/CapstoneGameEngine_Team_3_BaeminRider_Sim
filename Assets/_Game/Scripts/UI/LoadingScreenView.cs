using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    public sealed class LoadingScreenView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private TMP_Text heading, context, stage, tip;
        [SerializeField] private RectTransform bag;
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private GameObject progressBar;
        [SerializeField] private GameObject errorActions;
        [SerializeField] private Button retry, backToTitle;
        private Vector2 bagRest;
        private bool failed;
        private float progress, shownProgress;
        private static readonly string[] Tips = {
            "음식은 가게에서 받은 순간부터 배달 시간이 흐릅니다.",
            "배달할 음식을 들고, 받는 사람에게 주먹으로 전달하세요.",
            "비둘기에게 빼앗긴 음식은 쫓아가 되찾을 수 있어요.",
            "지도를 보는 동안에도 거리의 시간은 흐릅니다."
        };
        public void Configure(CanvasGroup canvasGroup, TMP_Text title, TMP_Text place, TMP_Text message, TMP_Text hint,
            RectTransform icon, RectTransform fill, GameObject bar, GameObject actions, Button again, Button titleButton)
        {
            group = canvasGroup; heading = title; context = place; stage = message; tip = hint;
            bag = icon; progressFill = fill; progressBar = bar; errorActions = actions; retry = again; backToTitle = titleButton;
        }
        private void Awake() { if (bag != null) bagRest = bag.anchoredPosition; }
        public void Bind(Action retryAction, Action titleAction)
        { retry.onClick.AddListener(() => retryAction()); backToTitle.onClick.AddListener(() => titleAction()); }
        public void Show(string title, string place, bool immediate)
        {
            gameObject.SetActive(true); failed = false; errorActions.SetActive(false);
            progressBar.SetActive(true);
            progress = shownProgress = 0f;
            DrawProgress();
            heading.text = title; context.text = place; stage.text = "잠시만 기다려 주세요";
            // Does not consume gameplay's random sequence.
            tip.text = Tips[(DateTime.Now.DayOfYear + Time.frameCount) % Tips.Length];
            group.alpha = immediate ? 1f : 0f;
            group.blocksRaycasts = true; group.interactable = true;
        }
        public void SetStage(string message) => stage.text = message;
        public void SetProgress(float value, bool immediate = false)
        {
            progress = Mathf.Max(progress, Mathf.Clamp01(value));
            if (immediate) { shownProgress = progress; DrawProgress(); }
        }
        private void DrawProgress()
        {
            progressFill.anchorMax = new Vector2(shownProgress, 1f);
            progressFill.gameObject.SetActive(shownProgress > 0f);
        }
        public IEnumerator Fade(bool visible)
        {
            const float duration = 0.16f;
            float from = group.alpha, to = visible ? 1f : 0f, elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, elapsed / duration));
                yield return null;
            }
            group.alpha = to;
            if (!visible) { group.blocksRaycasts = false; gameObject.SetActive(false); }
        }
        public void ShowError()
        {
            gameObject.SetActive(true); failed = true; group.alpha = 1f;
            heading.text = "준비를 마치지 못했어요";
            stage.text = "다시 시도하거나 타이틀로 돌아가 주세요.";
            tip.text = "준비 상태를 확인한 뒤 다시 시도해 주세요.";
            errorActions.SetActive(true);
            progressBar.SetActive(false);
            retry.Select();
        }
        private void Update()
        {
            if (failed) return;
            float t = Time.unscaledTime;
            if (bag != null)
            {
                bag.anchoredPosition = bagRest + Vector2.up * (Mathf.Sin(t * 4f) * 5f);
                bag.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 2f) * 3f);
            }
            shownProgress = Mathf.MoveTowards(shownProgress, progress, Time.unscaledDeltaTime * 1.8f);
            DrawProgress();
        }
    }
}
