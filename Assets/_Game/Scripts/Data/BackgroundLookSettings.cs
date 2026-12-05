using UnityEngine;

namespace DeliveryRider
{
    [CreateAssetMenu(menuName = "Delivery Rider/Background Look")]
    public sealed class BackgroundLookSettings : ScriptableObject
    {
        [SerializeField] private bool enabled = true;
        [Header("Approved look: balanced cartoon")]
        [SerializeField, Range(0f,1f)] private float outline = 0.32f;
        [SerializeField, Range(0f,1f)] private float toon = 0.55f;
        [SerializeField, Range(0f,1f)] private float warmth = 0.48f;
        [SerializeField, Range(0f,1f)] private float vibrance = 0.42f;
        [SerializeField, Range(0f,1f)] private float atmosphere = 0.24f;
        [Tooltip("Daylight reference used for the HTML proposal; does not set or stop the game clock.")]
        [SerializeField, Range(0f,1f)] private float referenceDaylight = 0.32f;
        [SerializeField] private bool sunlitDust = true;
        public bool Enabled => enabled;
        public float Outline => outline;
        public Vector4 SurfaceLook => new Vector4(toon,warmth,vibrance,atmosphere);
        public bool SunlitDust => enabled && sunlitDust;
        public float ReferenceDaylight => referenceDaylight;
    }
}
