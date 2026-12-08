using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // #62 octopus on the face: a big octopus clings to the screen with eight wriggling arms. Each mash press peels one
    // arm away; when it lets go it squirts ink blots that fade.
    public sealed class OctopusCover : CoverOverlay
    {
        private const int Arms = 8, Inks = 6;
        private static readonly Color Skin = new Color(0.78f, 0.27f, 0.42f);
        private static readonly Color Dark = new Color(0.6f, 0.17f, 0.32f);
        private static readonly Color Cup = new Color(1f, 0.78f, 0.8f);
        private RectTransform body;
        private readonly RectTransform[] arms = new RectTransform[Arms];
        private readonly Image[] inks = new Image[Inks];
        private readonly Vector2[] fall = new Vector2[Arms];
        private readonly bool[] loose = new bool[Arms];
        private int peeled;

        protected override float FadeOutSeconds => 1.4f;

        protected override void Build()
        {
            for (int i = 0; i < Arms; i++)
            {
                float angle = -160f + i * (320f / (Arms - 1));
                var arm = Picture($"Arm_{i}", null, Skin, Vector2.zero, new Vector2(170f, 900f), angle, true).rectTransform;
                arm.pivot = new Vector2(0.5f, 0.92f);
                for (int c = 0; c < 4; c++) Picture("Cup", arm, Cup, new Vector2(0f, -430f + c * 130f), Vector2.one * (58f - c * 6f), 0f, true);
                arms[i] = arm;
            }
            body = Picture("Body", null, Skin, new Vector2(0f, -40f), new Vector2(900f, 820f), 0f, true).rectTransform;
            Picture("Mantle", body, Dark, new Vector2(0f, 230f), new Vector2(640f, 560f), 0f, true);
            for (int side = -1; side <= 1; side += 2)
            {
                var eye = Picture("Eye", body, Color.white, new Vector2(side * 170f, 60f), Vector2.one * 170f, 0f, true).rectTransform;
                Picture("Pupil", eye, new Color(0.05f, 0.05f, 0.08f), new Vector2(side * -12f, -10f), new Vector2(60f, 80f), 0f, true);
            }
            for (int i = 0; i < Inks; i++) inks[i] = Picture($"Ink_{i}", null, new Color(0.04f, 0.03f, 0.06f, 0.9f), Vector2.zero, Vector2.one * 100f, 0f, true);
        }

        protected override void OnShow()
        {
            peeled = 0;
            body.gameObject.SetActive(true);
            for (int i = 0; i < Arms; i++) { loose[i] = false; arms[i].gameObject.SetActive(true); arms[i].anchoredPosition = Vector2.zero; }
            foreach (var ink in inks) ink.gameObject.SetActive(false);
        }

        protected override void OnPress()
        {
            if (peeled >= Arms) return;
            int i = (peeled * 3) % Arms;
            while (loose[i]) i = (i + 1) % Arms;
            loose[i] = true;
            fall[i] = new Vector2(Random.Range(-500f, 500f), Random.Range(200f, 600f));
            peeled++;
        }

        // Letting go: the octopus is gone at once and leaves ink on the screen.
        protected override void OnHide()
        {
            body.gameObject.SetActive(false);
            foreach (var arm in arms) arm.gameObject.SetActive(false);
            foreach (var ink in inks)
            {
                ink.gameObject.SetActive(true);
                ink.rectTransform.anchoredPosition = new Vector2(Random.Range(-0.4f, 0.4f) * Size.x, Random.Range(-0.4f, 0.4f) * Size.y);
                ink.rectTransform.localScale = new Vector3(Random.Range(3f, 7f), Random.Range(2.5f, 6f), 1f);
            }
        }

        protected override void Paint(float dt, float visibility)
        {
            if (!Showing) return;
            body.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 4f) * 0.03f);
            for (int i = 0; i < Arms; i++)
            {
                var arm = arms[i];
                if (!arm.gameObject.activeSelf) continue;
                float baseAngle = -160f + i * (320f / (Arms - 1));
                if (!loose[i])
                {
                    arm.localRotation = Quaternion.Euler(0f, 0f, baseAngle + Mathf.Sin(Time.time * 5f + i) * 9f);
                    continue;
                }
                fall[i] += Vector2.down * (2400f * dt);
                arm.anchoredPosition += fall[i] * dt;
                arm.localRotation *= Quaternion.Euler(0f, 0f, 200f * dt);
                if (arm.anchoredPosition.y < -Size.y) arm.gameObject.SetActive(false);
            }
        }
    }
}
