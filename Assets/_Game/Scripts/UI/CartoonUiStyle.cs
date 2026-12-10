using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Shared visual rules for the approved HTML: paper, ink, mint and yellow. No gameplay state lives here.
    public static class CartoonUiStyle
    {
        public static readonly Color Ink = new Color32(38, 53, 49, 255);
        public static readonly Color Paper = new Color32(255, 251, 237, 255);
        public static readonly Color SoftPaper = new Color32(241, 242, 221, 255);
        public static readonly Color Mint = new Color32(120, 223, 200, 255);
        public static readonly Color Yellow = new Color32(255, 218, 101, 255);
        public static readonly Color Coral = new Color32(255, 156, 134, 255);
        public static readonly Color Muted = new Color32(99, 113, 105, 255);
        internal const string DistanceTextFormat = "{0}<size=65%>m</size>";
        public static Color CallBadge(int index) => index == 0 ? Yellow : Mint;
        private static TMP_FontAsset displayFont;
        public static TMP_FontAsset DisplayFont => displayFont != null ? displayFont : displayFont = Resources.Load<TMP_FontAsset>("DeliveryCartoonDisplay");

        public static void Display(TMP_Text text)
        {
            var display = DisplayFont;
            if (display == null) return;
            if (text.font != display) text.font = display;
            // Black Han Sans already carries the headline weight. Don't add TMP's synthetic bold.
            text.fontStyle &= ~FontStyles.Bold;
            text.fontWeight = FontWeight.Regular;
        }

        internal static void UseBubbleFont(TMP_Text text, float minimumSize)
        {
            Display(text);
            FitBubbleText(text, minimumSize);
        }

        internal static void FitBubbleText(TMP_Text text, float minimumSize)
        {
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = Mathf.Min(minimumSize, text.fontSizeMax);
            text.enableAutoSizing = true;
        }

        public static bool DisplayRole(string name)
            => name is "AppName" or "Reward" or "Pay" or "Timer" or "Clock" or "Time" or "Payment" or "Completed" or "Phase" or "Title" or "Target" or "Distance";

        public static void Frame(Image image, bool shadow = true, float border = 2.5f)
        {
            if (shadow)
            {
                Shadow hard = null;
                foreach (var effect in image.GetComponents<Shadow>()) if (effect.GetType() == typeof(Shadow)) { hard = effect; break; }
                if (hard == null) hard = image.gameObject.AddComponent<Shadow>();
                hard.effectColor = Ink;
                hard.effectDistance = new Vector2(3f, -4f);
                hard.useGraphicAlpha = true;
            }
            var outline = image.GetComponent<Outline>();
            if (outline == null) outline = image.gameObject.AddComponent<Outline>();
            outline.effectColor = Ink;
            outline.effectDistance = Vector2.one * border;
            outline.useGraphicAlpha = true;
        }

        public static void PhonePanel(Image image, string name)
        {
            if (name.EndsWith("Shadow")) { image.color = Color.clear; return; }
            if (name is "Plate" or "Progress" or "DayTrack" or "Divider" or "Underline") return;
            Frame(image, name is "Front" or "Card" or "Call1" or "Call2" or "Info" or "DeliveryReward" or "DayCue", name == "Screen" ? 2f : 2.5f);
        }

        public static void Button(Button button)
        {
            if (button.targetGraphic is Image image) Frame(image);
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 0.96f);
            colors.pressedColor = new Color(0.96f, 0.98f, 0.94f);
            colors.disabledColor = new Color(0.75f, 0.75f, 0.7f, 0.55f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            if (button.GetComponent<CartoonButtonFeedback>() == null) button.gameObject.AddComponent<CartoonButtonFeedback>();
        }

        public static void Box(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
