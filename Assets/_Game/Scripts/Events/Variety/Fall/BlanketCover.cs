using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // #56 blanket over the head: the whole screen is patterned cloth. Each mash press tugs it down a notch, uncovering
    // the view from the top; when the hold ends it slides off.
    public sealed class BlanketCover : CoverOverlay
    {
        private static readonly Color Base = new Color(0.86f, 0.33f, 0.38f);
        private static readonly Color Band = new Color(0.98f, 0.86f, 0.55f);
        private static readonly Color Dot = new Color(1f, 0.97f, 0.9f);
        private RectTransform cloth;
        private float offset, target, notch;

        protected override float FadeOutSeconds => 0.45f;

        protected override void Build()
        {
            cloth = Picture("Cloth", null, Base, Vector2.zero, new Vector2(2300f, 1400f)).rectTransform;
            for (int i = 0; i < 3; i++) Picture("Band", cloth, Band, new Vector2(0f, -420f + i * 420f), new Vector2(2300f, 90f));
            for (int y = 0; y < 6; y++)
                for (int x = 0; x < 10; x++)
                    Picture("Dot", cloth, Dot, new Vector2(-1035f + x * 230f + (y % 2) * 115f, -525f + y * 210f), Vector2.one * 70f, round: true);
            // A wavy hem so the bottom edge reads as cloth rather than a panel.
            for (int i = 0; i < 16; i++) Picture("Hem", cloth, Base, new Vector2(-1125f + i * 150f, -700f), new Vector2(170f, 120f), round: true);
            Picture("Fold", cloth, new Color(0f, 0f, 0f, 0.12f), new Vector2(-300f, 0f), new Vector2(160f, 1400f), 8f);
        }

        // presses: how many presses the hold lasts at most, so each press uncovers an equal share.
        public void Configure(int presses) => notch = 1f / Mathf.Max(1, presses);

        protected override void OnShow() { offset = target = 0f; if (notch <= 0f) notch = 0.1f; }
        protected override void OnPress() => target = Mathf.Min(0.9f, target + notch);
        protected override void OnHide() => target = 1.2f;

        protected override void Paint(float dt, float visibility)
        {
            offset = Mathf.MoveTowards(offset, target, dt * (Showing ? 3f : 2.5f));
            float wobble = Mathf.Sin(Time.time * 5f) * 18f;
            cloth.anchoredPosition = new Vector2(wobble, -offset * Size.y);
            cloth.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 3.1f) * 1.5f);
        }
    }
}
