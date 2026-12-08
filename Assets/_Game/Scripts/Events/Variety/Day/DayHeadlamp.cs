using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#90 안개, #91 정전): a lamp on the rider's helmet, so the way ahead stays readable on dark or
    // foggy days. The light is this part's own child; it rides along with the rider and leaves with the effect.
    public sealed class DayHeadlamp : MonoBehaviour, IDayEffectPart
    {
        [SerializeField] private Color color = new Color(1f, 0.93f, 0.78f);
        [SerializeField, Min(0f)] private float intensity = 6f;
        [SerializeField, Min(1f)] private float range = 22f;
        [SerializeField, Range(10f, 120f)] private float angle = 70f;
        [Tooltip("From the rider's body centre, about 1 m above the feet.")]
        [SerializeField] private Vector3 mount = new Vector3(0f, 0.6f, 0.25f);
        [SerializeField, Range(0f, 45f)] private float tilt = 12f;
        private Light lamp;

        public void Begin(DayContext context)
        {
            if (context.Rider == null || lamp != null) return;
            var holder = new GameObject("DayHeadlamp").transform;
            holder.SetParent(context.Rider.transform, false);
            holder.localPosition = mount;
            holder.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            lamp = holder.gameObject.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = color;
            lamp.intensity = intensity;
            lamp.range = range;
            lamp.spotAngle = angle;
            lamp.shadows = LightShadows.None;
        }

        private void OnDisable()
        {
            if (lamp != null) Destroy(lamp.gameObject);
            lamp = null;
        }
    }
}
