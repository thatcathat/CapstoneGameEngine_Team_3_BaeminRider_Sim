using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: keeps a weather emitter (rain, blowing litter, confetti) around the camera. Particles live
    // in world space, so they fall and drift on their own while the emitter travels with the view.
    public sealed class DayFollowView : MonoBehaviour, IDayEffectPart
    {
        [Tooltip("Offset from the camera, horizontal part in the camera's facing (yaw only).")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 10f, 6f);
        private Transform view;

        public void Begin(DayContext context)
        {
            view = context.View != null ? context.View.transform : null;
            Follow();
        }

        private void LateUpdate() => Follow();

        private void Follow()
        {
            if (view == null) return;
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            var yaw = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward.normalized) : Quaternion.identity;
            transform.position = view.position + yaw * offset;
        }
    }
}
