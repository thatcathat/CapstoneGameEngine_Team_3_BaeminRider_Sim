using UnityEngine;

namespace DeliveryRider
{
    // #60 barbecue smoke: thick grey clouds roll over the screen while the rider is in the smoke; each mash press fans
    // some away, and it creeps back while they stay in it.
    public sealed class SmokeCover : CoverOverlay
    {
        private const int Count = 14;
        private readonly RectTransform[] clouds = new RectTransform[Count];
        private readonly UnityEngine.UI.Image[] images = new UnityEngine.UI.Image[Count];
        private readonly Vector2[] positions = new Vector2[Count];
        private readonly float[] speeds = new float[Count];
        private UnityEngine.UI.Image haze;
        private float density;

        protected override float FadeInSeconds => 0.5f;
        protected override float FadeOutSeconds => 0.8f;

        protected override void Build()
        {
            haze = Picture("Haze", null, new Color(0.55f, 0.55f, 0.55f, 0.35f), Vector2.zero, new Vector2(2400f, 1500f));
            for (int i = 0; i < Count; i++)
            {
                images[i] = Picture($"Cloud_{i:00}", null, new Color(0.62f, 0.62f, 0.6f, 0.6f), Vector2.zero, Vector2.one * 100f, round: true);
                clouds[i] = images[i].rectTransform;
            }
        }

        protected override void OnShow()
        {
            density = 1f;
            for (int i = 0; i < Count; i++)
            {
                positions[i] = new Vector2(Random.Range(-0.6f, 0.6f) * Size.x, Random.Range(-0.5f, 0.5f) * Size.y);
                speeds[i] = Random.Range(40f, 120f) * (i % 2 == 0 ? 1f : -1f);
                clouds[i].localScale = Vector3.one * Random.Range(5f, 10f);
            }
        }

        protected override void OnPress() => density = Mathf.Max(0.15f, density - 0.2f);

        protected override void Paint(float dt, float visibility)
        {
            if (Showing) density = Mathf.MoveTowards(density, 1f, dt * 0.3f);
            haze.color = new Color(0.55f, 0.55f, 0.55f, 0.35f * density);
            for (int i = 0; i < Count; i++)
            {
                positions[i].x += speeds[i] * dt;
                if (positions[i].x > Size.x * 0.75f) positions[i].x = -Size.x * 0.75f;
                if (positions[i].x < -Size.x * 0.75f) positions[i].x = Size.x * 0.75f;
                clouds[i].anchoredPosition = positions[i] + Vector2.up * Mathf.Sin(Time.time * 0.8f + i) * 30f;
                images[i].color = new Color(0.62f, 0.62f, 0.6f, 0.6f * density);
            }
        }
    }
}
