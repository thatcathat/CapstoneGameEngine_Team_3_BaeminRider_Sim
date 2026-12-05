using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Pointer feedback only. Button continues to own submit, click and gameplay callbacks.
    [RequireComponent(typeof(Button))]
    public sealed class CartoonButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private RectTransform rect;
        private Button button;
        private Vector2 rest;
        private bool pressed;
        private void Awake() { rect = (RectTransform)transform; button = GetComponent<Button>(); }
        public void OnPointerDown(PointerEventData data)
        {
            if (pressed || !button.IsInteractable() || data.button != PointerEventData.InputButton.Left) return;
            rest = rect.anchoredPosition;
            rect.anchoredPosition = rest + Vector2.down * 3f;
            pressed = true;
        }
        public void OnPointerUp(PointerEventData data) => Restore();
        public void OnPointerExit(PointerEventData data) => Restore();
        private void OnDisable() => Restore();
        private void Restore() { if (!pressed || rect == null) return; rect.anchoredPosition = rest; pressed = false; }
    }
}
