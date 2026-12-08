using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // #58 bubbles: the screen fills with soap bubbles that drift up and pop one by one; each mash press pops a few.
    public sealed class BubbleCover : CoverOverlay
    {
        private const int Count = 26;
        private static readonly Color[] Tints = { new Color(0.7f, 0.95f, 1f, 0.24f), new Color(1f, 0.8f, 0.95f, 0.24f), new Color(0.85f, 0.8f, 1f, 0.24f) };
        private readonly RectTransform[] bubbles = new RectTransform[Count];
        private readonly float[] bornAt = new float[Count], popAt = new float[Count], sizes = new float[Count], phases = new float[Count];
        private readonly Vector2[] positions = new Vector2[Count];
        private int popsPerPress = 4;

        public bool Cleared { get; private set; }
        public void Configure(int pops) => popsPerPress = Mathf.Max(1, pops);

        protected override void Build()
        {
            for (int i = 0; i < Count; i++)
            {
                var bubble = Picture($"Bubble_{i:00}", null, Tints[i % Tints.Length], Vector2.zero, Vector2.one * 100f, round: true);
                Picture("Shine", bubble.transform, new Color(1f, 1f, 1f, 0.8f), new Vector2(-25f, 25f), new Vector2(26f, 18f), 35f, true);
                Picture("Glint", bubble.transform, new Color(1f, 1f, 1f, 0.6f), new Vector2(22f, -26f), Vector2.one * 9f, 0f, true);
                bubbles[i] = bubble.rectTransform;
            }
        }

        protected override void OnShow()
        {
            Cleared = false;
            for (int i = 0; i < Count; i++)
            {
                positions[i] = new Vector2(Random.Range(-0.5f, 0.5f) * Size.x, Random.Range(-0.5f, 0.5f) * Size.y);
                sizes[i] = Random.Range(180f, 520f);
                bornAt[i] = Time.time + Random.Range(0f, 0.45f);
                popAt[i] = Time.time + Random.Range(0.9f, Mathf.Max(1f, Length - 0.2f));
                phases[i] = Random.Range(0f, 6.28f);
            }
        }

        protected override void OnPress()
        {
            int popped = 0;
            for (int i = 0; i < Count && popped < popsPerPress; i++)
            {
                if (popAt[i] <= Time.time) continue;
                popAt[i] = Time.time;
                popped++;
            }
        }

        protected override void Paint(float dt, float visibility)
        {
            int alive = 0;
            for (int i = 0; i < Count; i++)
            {
                float grow = Mathf.Clamp01((Time.time - bornAt[i]) / 0.25f);
                float pop = Time.time - popAt[i];
                float scale = pop < 0f ? grow : 1f + pop * 2.5f;
                bool visible = pop < 0.12f && grow > 0f;
                if (pop < 0f) alive++;
                positions[i] += new Vector2(Mathf.Sin(Time.time * 1.7f + phases[i]) * 30f, 45f) * dt;
                bubbles[i].gameObject.SetActive(visible);
                if (!visible) continue;
                bubbles[i].anchoredPosition = positions[i];
                bubbles[i].localScale = Vector3.one * (sizes[i] * scale / 100f);
            }
            if (Showing && alive == 0 && Elapsed > 0.5f) Cleared = true;
        }
    }
}
