using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Stars of a finished delivery over the rider's head (approved HTML Tools/IncidentViewer/star-pop.html, option 2):
    // they spin out one at a time, each with a bell, and "+N" lands under them. The number and the stars are what the
    // delivery really paid (on time 2, late 1, 공중 배달 adds its bonus). Positions and times are the mock's, in
    // reference pixels and seconds. They share the comic canvas, so they also show while the phone is lost.
    public sealed partial class RiderPhone
    {
        private const int MaxStars = 5, StarSparks = 6;
        private const float StarDelay = 0.32f, StarGap = 0.11f, StarSpacing = 62f, StarRadius = 29f, StarLift = 46f;
        private const float StarFeet = 1f, StarHead = 1.95f, StarHeadDown = 0.55f, SparkSeconds = 0.45f;
        private const int StarTexture = 128;
        private const float StarShape = 53f, StarBorder = 0.17f;

        private RectTransform starRoot;
        private CanvasGroup starGroup;
        private TMP_Text starCount;
        private readonly RectTransform[] starImages = new RectTransform[MaxStars];
        private readonly RectTransform[] sparkImages = new RectTransform[MaxStars * StarSparks];
        private Sprite starSprite, sparkSprite;
        private int starCompleted = -1, starsShown, starsRung;
        private float starAge, starHead, starGain;
        private bool starsActive;

        private void BuildStarAward()
        {
            starSprite = PointedSprite("AwardStar", 5, 0.5f);
            sparkSprite = PointedSprite("AwardSpark", 4, 0.38f);
            starRoot = Rect("DeliveryStars", comicCanvasRect);
            CartoonUiStyle.Box(starRoot, Vector2.one * 0.5f, Vector2.zero, Vector2.zero);
            starGroup = starRoot.gameObject.AddComponent<CanvasGroup>();
            for (int i = 0; i < sparkImages.Length; i++)
                sparkImages[i] = StarImage("Spark", sparkSprite, i % 2 == 0 ? CartoonUiStyle.Paper : CartoonUiStyle.Yellow);
            for (int i = 0; i < starImages.Length; i++)
                starImages[i] = StarImage("Star", starSprite, CartoonUiStyle.Yellow);
            starCount = Label("Count", starRoot, 46f, CartoonUiStyle.Paper, true, TextAlignmentOptions.Center);
            CartoonUiStyle.Display(starCount);
            starCount.enableAutoSizing = false;
            starCount.overflowMode = TextOverflowModes.Overflow;
            CartoonUiStyle.Box(starCount.rectTransform, Vector2.one * 0.5f, new Vector2(0f, -26f), new Vector2(200f, 80f));
            // The outline grows inwards and outwards alike; widening the face by the same amount keeps the digits whole.
            starCount.outlineColor = CartoonUiStyle.Ink;
            starCount.outlineWidth = 0.4f;
            starCount.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, 0.4f);
            starCount.UpdateMeshPadding();
            starRoot.gameObject.SetActive(false);
        }

        private RectTransform StarImage(string name, Sprite sprite, Color colour)
        {
            var image = Rect(name, starRoot).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = colour;
            image.raycastTarget = false;
            CartoonUiStyle.Box(image.rectTransform, Vector2.one * 0.5f, Vector2.zero, Vector2.one * StarTexture);
            return image.rectTransform;
        }

        private void RefreshStarAward(float dt, bool covered)
        {
            if (starRoot == null) return;
            int completed = session.CompletedCount;
            bool delivered = starCompleted >= 0 && completed > starCompleted && session.LastResult != null;
            starCompleted = completed;
            if (covered) { ClearStarAward(); return; }
            if (delivered)
            {
                int stars = session.LastResult.Stars;
                starsShown = Mathf.Clamp(stars, 1, MaxStars);
                starCount.text = "+" + stars;
                // A late delivery's single bell is softer.
                starGain = session.LastResult.WasLate ? 0.7f : 1f;
                starAge = -StarDelay;
                starsRung = 0;
                starHead = StarHeadNow;
                starsActive = true;
                starRoot.SetAsLastSibling();
            }
            if (!starsActive) return;
            starAge += dt;
            float lasts = 1.45f + (starsShown - 1) * 0.06f;
            if (starAge >= lasts) { ClearStarAward(); return; }
            starHead = Mathf.Lerp(starHead, StarHeadNow, 1f - Mathf.Exp(-7.7f * dt));
            bool visible = starAge >= 0f && StarOrigin(out _);
            if (starRoot.gameObject.activeSelf != visible) starRoot.gameObject.SetActive(visible);
            for (; starsRung < starsShown && starAge >= starsRung * StarGap; starsRung++)
                AudioManager.Instance?.PlaySFX("star_" + Mathf.Min(starsRung + 1, 3), 0f, starGain);
            if (visible) PlaceStars(Mathf.SmoothStep(0f, 1f, (starAge - lasts + 0.28f) / 0.28f));
        }

        private void PlaceStars(float leaving)
        {
            StarOrigin(out var origin);
            starRoot.anchoredPosition = origin + Vector2.up * (34f * leaving);
            starGroup.alpha = 1f - leaving;
            float middle = (starsShown - 1) * 0.5f;
            for (int i = 0; i < MaxStars; i++)
            {
                float age = starAge - i * StarGap, side = i - middle;
                bool shown = i < starsShown && age >= 0f;
                starImages[i].gameObject.SetActive(shown);
                var rest = new Vector2(side * StarSpacing, 34f + (1f - Mathf.Abs(side) / starsShown) * 12f);
                for (int j = 0; j < StarSparks; j++) PlaceSpark(sparkImages[i * StarSparks + j], rest, j, shown ? age : -1f);
                if (!shown) continue;
                float out3 = EaseOut(age / 0.3f), size = Overshoot(age / 0.22f) * StarRadius / StarShape;
                float turn = Mathf.Cos((1f - Mathf.SmoothStep(0f, 1f, age / 0.38f)) * Mathf.PI * 2f);
                starImages[i].anchoredPosition = Vector2.Lerp(new Vector2(0f, -26f), rest, out3);
                starImages[i].localScale = new Vector3(Mathf.Max(0.06f, Mathf.Abs(turn)) * size, size, 1f);
                starImages[i].localRotation = Quaternion.Euler(0f, 0f, -side * 0.16f * Mathf.Rad2Deg);
            }
            starCount.rectTransform.localScale = Vector3.one * Overshoot((starAge - (starsShown - 1) * StarGap - 0.1f) / 0.2f);
        }

        private static void PlaceSpark(RectTransform spark, Vector2 centre, int index, float age)
        {
            bool shown = age >= 0f && age < SparkSeconds;
            spark.gameObject.SetActive(shown);
            if (!shown) return;
            float flown = EaseOut(age / SparkSeconds), angle = index * Mathf.PI * 2f / StarSparks + 0.5f;
            spark.anchoredPosition = centre + new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle)) * (34f * (0.7f + 0.9f * flown));
            spark.localScale = Vector3.one * ((11f * (1f - flown) + 1f) / StarShape);
        }

        private void ClearStarAward()
        {
            if (!starsActive) return;
            starsActive = false;
            starRoot.gameObject.SetActive(false);
        }

        // Metres from the rider's origin (the middle of the body, StarFeet above the ground) up to just over the head,
        // lower while the rider lies on the road. A bulldozer grows from the feet.
        private float StarHeadNow => rider == null || rider.ReactionState is RiderReactionState.Rolling or RiderReactionState.GettingUp
            ? StarHeadDown : StarHead * rider.BodyScale - StarFeet;

        private bool StarOrigin(out Vector2 origin)
        {
            origin = Vector2.zero;
            if (worldCamera == null || rider == null) return false;
            var point = worldCamera.WorldToViewportPoint(rider.transform.position + Vector3.up * starHead);
            if (point.z <= 0f) return false;
            var size = comicCanvasRect.rect.size;
            origin = new Vector2((point.x - 0.5f) * size.x, (point.y - 0.5f) * size.y + StarLift);
            // Whole on the screen and under the compass, also when the rider is thrown high.
            float x = Mathf.Max(0f, size.x * 0.5f - starsShown * StarSpacing * 0.5f - 30f);
            origin.x = Mathf.Clamp(origin.x, -x, x);
            origin.y = Mathf.Clamp(origin.y, 80f - size.y * 0.5f, size.y * 0.5f - 230f);
            return true;
        }

        private static float EaseOut(float t) { t = 1f - Mathf.Clamp01(t); return 1f - t * t * t; }

        private static float Overshoot(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            t -= 1f;
            return 1f + 2.9f * t * t * t + 1.9f * t * t;
        }

        // One flat colour inside an ink outline, drawn as a distance field so that the edges come out smooth. White inside,
        // for the image to tint. The display font has no star glyph of its own.
        private static Sprite PointedSprite(string name, int points, float inner)
        {
            var corners = new Vector2[points * 2];
            for (int i = 0; i < corners.Length; i++)
            {
                float angle = i * Mathf.PI / points + Mathf.PI * 0.5f;
                corners[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (i % 2 == 0 ? StarShape : StarShape * inner);
            }
            var pixels = new Color32[StarTexture * StarTexture];
            for (int y = 0; y < StarTexture; y++)
                for (int x = 0; x < StarTexture; x++)
                {
                    float distance = OutlineDistance(new Vector2(x + 0.5f, y + 0.5f) - Vector2.one * (StarTexture * 0.5f), corners);
                    Color colour = Color.Lerp(CartoonUiStyle.Ink, Color.white, Mathf.Clamp01(0.5f - distance));
                    colour.a = Mathf.Clamp01(0.5f + StarShape * StarBorder - distance);
                    pixels[y * StarTexture + x] = colour;
                }
            var texture = new Texture2D(StarTexture, StarTexture, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return Sprite.Create(texture, new Rect(0f, 0f, StarTexture, StarTexture), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
        }

        // Distance to the closed outline, negative inside.
        private static float OutlineDistance(Vector2 point, Vector2[] corners)
        {
            float nearest = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = corners.Length - 1; i < corners.Length; j = i++)
            {
                Vector2 edge = corners[j] - corners[i], from = point - corners[i];
                nearest = Mathf.Min(nearest, (from - edge * Mathf.Clamp01(Vector2.Dot(from, edge) / edge.sqrMagnitude)).sqrMagnitude);
                if (corners[i].y > point.y != corners[j].y > point.y && from.x < edge.x * from.y / edge.y) inside = !inside;
            }
            return inside ? -Mathf.Sqrt(nearest) : Mathf.Sqrt(nearest);
        }

        private void DestroyStarSprites()
        {
            foreach (var sprite in new[] { starSprite, sparkSprite })
            {
                if (sprite == null) continue;
                Destroy(sprite.texture);
                Destroy(sprite);
            }
        }
    }
}
