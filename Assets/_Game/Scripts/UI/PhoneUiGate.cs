using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Hide phone information independently of pause, the lost-phone locator and actual accident effects.
    [DefaultExecutionOrder(600)]
    public sealed class PhoneUiGate : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        private readonly List<CanvasGroup> groups = new List<CanvasGroup>();
        private void OnEnable() { if (session != null) session.Changed += Apply; Apply(); }
        private void Start()
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                {
                    if (canvas.GetComponentInParent<PauseReceipt>(true) != null) continue;
                    if (canvas.GetComponentInParent<DroppedPhoneGuide>(true) != null) continue;
                    var phone = canvas.GetComponentInParent<RiderPhone>(true);
                    if (phone != null && (canvas == phone.ComicEffectsCanvas || canvas == phone.EscapeHudCanvas)) continue;
                    // Existing groups belong to UI controllers that keep their own visibility/input rules
                    // (e.g. DestinationGuide checks HasPhone; the meteor guide remains visible without it).
                    // Only groups created here may be reset or destroyed by this gate.
                    if (canvas.TryGetComponent<CanvasGroup>(out _)) continue;
                    var group = canvas.gameObject.AddComponent<CanvasGroup>();
                    if (group == null) continue;
                    group.hideFlags = HideFlags.DontSave;
                    groups.Add(group);
                }
            Apply();
        }
        private void Apply()
        {
            bool available = session == null || session.HasPhone;
            foreach (var group in groups)
            {
                if (group == null) continue;
                group.alpha = available ? 1f : 0f; group.interactable = available; group.blocksRaycasts = available;
            }
        }
        private void OnDisable()
        {
            if (session != null) session.Changed -= Apply;
            foreach (var group in groups) if (group != null) { group.alpha = 1f; group.interactable = group.blocksRaycasts = true; }
        }
        private void OnDestroy() { foreach (var group in groups) if (group != null) Destroy(group); }
    }
}
