using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryRider
{
    // One line of the title's menu (approved HTML Tools/IncidentViewer/title.html, option 3). All four lines share one
    // mint box: it sits on the line the mouse or the keys chose, and on "새 배달 시작" otherwise. TitleReceiptView says
    // which line is lit; the Button keeps its click. Pointing at a line also selects it, so Enter presses the lit one.
    [RequireComponent(typeof(Button))]
    public sealed class TitleMenuRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal const float Inset = 24f, ArrowSize = 26f;
        private const float ArrowGap = 14f, ArrowSlide = 8f, Seconds = 0.1f;
        private static readonly Color Unavailable = new Color32(152, 160, 151, 255);
        private Button button;
        private Image plate, arrow;
        private TMP_Text caption;
        private GameObject home;
        private float lit = -1f;

        internal bool Available => button.IsInteractable();

        // home: the line the box goes back to when the pointer leaves.
        internal void Build(Sprite arrowSprite, TMP_Text note, bool usable, GameObject homeLine)
        {
            button = GetComponent<Button>();
            home = homeLine;
            caption = note;
            plate = (Image)button.targetGraphic;
            plate.pixelsPerUnitMultiplier = 4f;
            foreach (var effect in GetComponents<Shadow>())
                if (effect.GetType() == typeof(Shadow)) effect.enabled = false;
            CartoonUiStyle.Frame(plate, false);
            // The box is this line's only feedback: no lift and no tint of its own, just a darker mint while held.
            if (TryGetComponent<CartoonButtonFeedback>(out var feedback)) feedback.enabled = false;
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = colors.highlightedColor = colors.disabledColor = Color.white;
            colors.pressedColor = new Color(0.85f, 0.94f, 0.9f);
            button.colors = colors;

            var label = transform.Find("Label").GetComponent<TMP_Text>();
            foreach (Transform part in transform)
                if (part != label.transform && (note == null || part != note.transform)) part.gameObject.SetActive(false);
            CartoonUiStyle.Display(label);
            Line(label, 28f, usable ? CartoonUiStyle.Ink : Unavailable, TextAlignmentOptions.MidlineLeft);
            if (caption != null) Line(caption, 20f, usable ? CartoonUiStyle.Muted : Unavailable, TextAlignmentOptions.MidlineRight);

            arrow = new GameObject("Go", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            arrow.gameObject.layer = gameObject.layer;
            arrow.transform.SetParent(transform, false);
            arrow.sprite = arrowSprite;
            arrow.raycastTarget = false;
            CartoonUiStyle.Box(arrow.rectTransform, new Vector2(1f, 0.5f), Vector2.zero, Vector2.one * ArrowSize);
            Show(0f, usable);
        }

        private static void Line(TMP_Text text, float size, Color color, TextAlignmentOptions align)
        {
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one * 0.5f;
            rect.offsetMin = new Vector2(Inset, 0f);
            rect.offsetMax = new Vector2(-Inset, 0f);
            text.enableAutoSizing = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.raycastTarget = false;
        }

        internal void Light(bool on)
        {
            float next = Mathf.MoveTowards(lit, on ? 1f : 0f, Time.unscaledDeltaTime / Seconds);
            if (!Mathf.Approximately(next, lit)) Show(next, true);
        }

        private void Show(float amount, bool usable)
        {
            lit = amount;
            var mint = CartoonUiStyle.Mint;
            mint.a = amount;
            plate.color = mint;
            var ink = CartoonUiStyle.Ink;
            ink.a = amount;
            arrow.color = ink;
            arrow.rectTransform.anchoredPosition = new Vector2(-Inset - ArrowSlide * (1f - amount), 0f);
            if (caption == null || !usable) return;
            // The day steps aside for the arrow.
            caption.color = Color.Lerp(CartoonUiStyle.Muted, CartoonUiStyle.Ink, amount);
            caption.rectTransform.offsetMax = new Vector2(-Inset - (ArrowSize + ArrowGap) * amount, 0f);
        }

        public void OnPointerEnter(PointerEventData data)
        {
            if (button != null && Available && !SceneController.IsLoading) Select(gameObject);
        }

        public void OnPointerExit(PointerEventData data)
        {
            // An opened window has already moved the selection to itself; leave that alone.
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject && Available) Select(home);
        }

        private static void Select(GameObject line)
        {
            if (EventSystem.current != null && line != null) EventSystem.current.SetSelectedGameObject(line);
        }
    }
}
