using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Short growth callouts (GrowthCallouts.Shown, e.g. 「폰 지킴!」「+60 퇴치 수당」): a small card at the bottom centre that
    // rises and fades out in 0.8 s. While earlier ones still float, a new one starts one step above them. It sits just
    // above the team's escape cue (RiderPhone.SituationHud, bottom 138, 82 high).
    public sealed partial class DeliveryDayHud
    {
        private const float CalloutSeconds = 0.8f, CalloutBottom = 236f, CalloutStep = 52f, CalloutRise = 44f, CalloutHeight = 46f;
        private readonly List<RectTransform> callouts = new List<RectTransform>();

        private void ShowCallout(string words)
        {
            if (!isActiveAndEnabled || string.IsNullOrEmpty(words)) return;
            callouts.RemoveAll(card => card == null);
            var card = Panel("GrowthCallout", GrowthOverlay(), CartoonUiStyle.Paper, CardLook(), true);
            card.GetComponent<Image>().raycastTarget = false;
            var label = PanelText("Words", card, 26f, false);
            label.fontStyle = FontStyles.Bold;
            label.enableAutoSizing = false;
            label.alignment = TextAlignmentOptions.Center;
            label.text = words;
            float width = label.GetPreferredValues(words).x + 40f;
            CartoonUiStyle.Box(card, new Vector2(0.5f, 0f), new Vector2(0f, CalloutBottom + callouts.Count * CalloutStep), new Vector2(width, CalloutHeight));
            Stretch(label.rectTransform);
            var group = card.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            callouts.Add(card);
            StartCoroutine(FloatCallout(card, group));
        }

        private IEnumerator FloatCallout(RectTransform card, CanvasGroup group)
        {
            var start = card.anchoredPosition;
            for (float t = 0f; t < CalloutSeconds; t += Time.unscaledDeltaTime)
            {
                float share = t / CalloutSeconds;
                card.anchoredPosition = start + Vector2.up * (CalloutRise * (1f - (1f - share) * (1f - share)));
                group.alpha = share < 0.55f ? 1f : 1f - (share - 0.55f) / 0.45f;
                yield return null;
            }
            callouts.Remove(card);
            Destroy(card.gameObject);
        }

        private void ClearCallouts()
        {
            foreach (var card in callouts) if (card != null) Destroy(card.gameObject);
            callouts.Clear();
        }
    }
}
