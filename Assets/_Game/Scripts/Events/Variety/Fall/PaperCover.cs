using UnityEngine;

namespace DeliveryRider
{
    // #59 newspaper on the face: one big flapping page fills the screen (bars stand in for print; no text). Every
    // mash press rips a scrap off and shoves the page further off the screen.
    public sealed class PaperCover : CoverOverlay
    {
        private static readonly Color Paper = new Color(0.93f, 0.92f, 0.87f);
        private static readonly Color Print = new Color(0.25f, 0.25f, 0.27f, 0.7f);
        private const int Scraps = 6;
        private RectTransform page;
        private readonly RectTransform[] scraps = new RectTransform[Scraps];
        private readonly Vector2[] scrapVelocity = new Vector2[Scraps];
        private readonly float[] scrapSpin = new float[Scraps];
        private Vector2 offset, target, corner;
        private float notch = 0.15f;
        private int nextScrap;

        public void Configure(int presses) => notch = 1f / Mathf.Max(1, presses);

        protected override void Build()
        {
            page = Picture("Page", null, Paper, Vector2.zero, new Vector2(1600f, 1100f), -7f).rectTransform;
            Picture("Masthead", page, new Color(0.12f, 0.12f, 0.14f), new Vector2(0f, 440f), new Vector2(1460f, 120f));
            Picture("Photo", page, new Color(0.55f, 0.56f, 0.58f), new Vector2(-430f, 140f), new Vector2(520f, 380f));
            for (int column = 0; column < 3; column++)
                for (int line = 0; line < 11; line++)
                {
                    if (column == 0 && line < 6) continue;
                    float width = 400f - (line * 37 % 60);
                    Picture("Line", page, Print, new Vector2(-460f + column * 470f, 300f - line * 62f), new Vector2(width, 16f));
                }
            for (int i = 0; i < Scraps; i++)
            {
                scraps[i] = Picture($"Scrap_{i}", null, Paper, Vector2.zero, new Vector2(300f, 380f)).rectTransform;
                Picture("Line", scraps[i], Print, new Vector2(0f, 60f), new Vector2(220f, 14f));
                Picture("Line", scraps[i], Print, new Vector2(0f, 0f), new Vector2(240f, 14f));
                scraps[i].gameObject.SetActive(false);
            }
        }

        protected override void OnShow()
        {
            offset = target = Vector2.zero;
            corner = new Vector2(Random.value < 0.5f ? -1f : 1f, Random.value < 0.5f ? -1f : 1f);
            nextScrap = 0;
            foreach (var s in scraps) s.gameObject.SetActive(false);
        }

        protected override void OnPress()
        {
            target = Vector2.Min(target + Vector2.one * notch, Vector2.one * 0.95f);
            var scrap = scraps[nextScrap++ % Scraps];
            scrap.gameObject.SetActive(true);
            scrap.anchoredPosition = new Vector2(Random.Range(-300f, 300f), Random.Range(-200f, 200f));
            int i = System.Array.IndexOf(scraps, scrap);
            scrapVelocity[i] = new Vector2(Random.Range(-900f, 900f), Random.Range(300f, 800f));
            scrapSpin[i] = Random.Range(-540f, 540f);
        }

        protected override void OnHide() => target = Vector2.one * 1.3f;

        protected override void Paint(float dt, float visibility)
        {
            offset = Vector2.MoveTowards(offset, target, dt * (Showing ? 4f : 3f));
            float flap = Mathf.Sin(Time.time * 11f);
            page.anchoredPosition = Vector2.Scale(offset, corner) * Size;
            page.localRotation = Quaternion.Euler(0f, 0f, -7f + flap * 2.5f);
            page.localScale = new Vector3(1f + flap * 0.02f, 1f - flap * 0.015f, 1f);
            for (int i = 0; i < Scraps; i++)
            {
                if (!scraps[i].gameObject.activeSelf) continue;
                scrapVelocity[i] += Vector2.down * (1800f * dt);
                scraps[i].anchoredPosition += scrapVelocity[i] * dt;
                scraps[i].localRotation *= Quaternion.Euler(0f, 0f, scrapSpin[i] * dt);
                if (scraps[i].anchoredPosition.y < -Size.y) scraps[i].gameObject.SetActive(false);
            }
        }
    }
}
