using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day: switches a few renderers on and off (the film set's REC lamp and camera flash).
    public sealed class DayBlinkLight : MonoBehaviour
    {
        [SerializeField] private Renderer[] lamps = System.Array.Empty<Renderer>();
        [SerializeField, Min(0.1f)] private float rate = 1.5f;
        [SerializeField, Range(0.05f, 0.95f)] private float onShare = 0.5f;
        private float phase;

        private void OnEnable() => phase = Random.value;

        private void Update()
        {
            phase += Time.deltaTime * rate;
            bool on = Mathf.Repeat(phase, 1f) < onShare;
            foreach (var lamp in lamps) if (lamp != null && lamp.enabled != on) lamp.enabled = on;
        }
    }
}
