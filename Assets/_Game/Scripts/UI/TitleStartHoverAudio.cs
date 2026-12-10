using UnityEngine;
using UnityEngine.EventSystems;

namespace DeliveryRider
{
    [RequireComponent(typeof(UnityEngine.UI.Button))]
    public sealed class TitleStartHoverAudio : MonoBehaviour, IPointerEnterHandler
    {
        private UnityEngine.UI.Button button;
        private void Awake() => button = GetComponent<UnityEngine.UI.Button>();
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (button != null && button.IsActive() && button.IsInteractable() && !SceneController.IsLoading)
                AudioManager.Instance?.PlaySFX("title_start_hover");
        }
    }
}
