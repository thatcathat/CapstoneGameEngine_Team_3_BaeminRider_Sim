using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // #61 firework flash: every burst whites out the screen and leaves coloured after-image blots that fade.
    public sealed class FlashCover : CoverOverlay
    {
        private const int Blots = 6;
        private Image white;
        private readonly Image[] blots = new Image[Blots];
        private float flashAt = float.NegativeInfinity, strength;
        private Color tint = Color.white;

        protected override float FadeInSeconds => 0.02f;
        protected override float FadeOutSeconds => 0.3f;

        protected override void Build()
        {
            white = Picture("White", null, Color.white, Vector2.zero, new Vector2(2400f, 1500f));
            for (int i = 0; i < Blots; i++) blots[i] = Picture($"Blot_{i}", null, Color.white, Vector2.zero, Vector2.one * 100f, round: true);
        }

        // A new burst: full white at `power` (0..1), after-images in `color`.
        public void Flash(float power, Color color, float seconds = 1.6f)
        {
            Show(seconds);
            flashAt = Time.time;
            strength = Mathf.Clamp01(power);
            tint = color;
            for (int i = 0; i < Blots; i++)
            {
                var rect = blots[i].rectTransform;
                rect.anchoredPosition = new Vector2(Random.Range(-0.4f, 0.4f) * Size.x, Random.Range(-0.35f, 0.35f) * Size.y);
                rect.localScale = Vector3.one * Random.Range(2.5f, 5.5f);
            }
        }

        protected override void Paint(float dt, float visibility)
        {
            float since = Time.time - flashAt;
            white.color = new Color(1f, 1f, 1f, strength * Mathf.Clamp01(1f - since / 0.7f));
            float blot = Mathf.Clamp01(1f - (since - 0.2f) / 1.2f) * Mathf.Clamp01(since / 0.15f);
            for (int i = 0; i < Blots; i++)
                blots[i].color = new Color(tint.r, tint.g, tint.b, 0.55f * blot * (0.6f + 0.4f * Mathf.Sin(Time.time * 8f + i)));
        }
    }
}
