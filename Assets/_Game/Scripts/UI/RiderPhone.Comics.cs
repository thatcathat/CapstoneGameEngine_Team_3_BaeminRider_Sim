using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    public sealed partial class RiderPhone
    {
        private enum ComicKind { Collision, Fall, Melon, Water = 4, Chicken, Pigeon, Punch, Truck, Duck, Crowd, Air, Dinosaur, Banana, Dog, Monkey, SkyDancer, Tire }

        [Serializable]
        private sealed class ComicSet
        {
            public ComicKind kind;
            public Sprite[] variants;
            [NonSerialized] public int lastVariant = -1;
        }

        [Header("Comic reactions (approved HTML)")]
        [SerializeField] private ComicSet[] comicSets;
        [SerializeField, Min(0.3f)] private float comicSeconds = 1.05f;
        [SerializeField, Range(0.4f, 1.2f)] private float comicScale = 0.78f;
        [SerializeField, Min(0.05f)] private float comicRepeatGap = 0.22f;

        private sealed class ComicFrame
        {
            public Image image;
            public RectTransform rect;
            public Vector2 offset;
            public float age, angle;
            public bool active;
        }

        // Reuse two images: long strings, font-atlas writes and per-impact object creation are avoided.
        private readonly ComicFrame[] comicFrames = new ComicFrame[2];
        private Canvas comicCanvas;
        public Canvas ComicEffectsCanvas => comicCanvas;
        private RectTransform comicCanvasRect;
        private int nextComicFrame;
        private ComicKind lastComicKind;
        private float lastComicAt = float.NegativeInfinity;
        private bool wasBitten;

        private void BuildComicEffects()
        {
            // Accident feedback is independent of phone functions and the HUD hidden on phone loss.
            comicCanvasRect = Rect("ComicEffects", transform);
            comicCanvas = comicCanvasRect.gameObject.AddComponent<Canvas>();
            comicCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            comicCanvas.sortingOrder = 50;
            var scaler = comicCanvasRect.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            var group = comicCanvasRect.gameObject.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.interactable = group.blocksRaycasts = false;
            for (int i = 0; i < comicFrames.Length; i++)
            {
                var image = Rect("ComicReaction" + (i + 1), comicCanvasRect).gameObject.AddComponent<Image>();
                image.preserveAspect = true;
                image.raycastTarget = false;
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                comicFrames[i] = new ComicFrame { image = image, rect = rect };
                image.gameObject.SetActive(false);
            }
        }

        // Resolve menu coverage in LateUpdate, after all accident handlers have closed a dropped phone's screen.
        private bool CanShowComic => enableSituationHud && comicCanvas != null && session != null
            && !session.IsPaused && !session.IsSettled;

        private void ShowComic(ComicKind kind)
        {
            if (!CanShowComic || comicSets == null || comicFrames[0] == null) return;
            float now = Time.unscaledTime;
            if (kind == lastComicKind && now - lastComicAt < comicRepeatGap) return;
            ComicSet set = null;
            foreach (var candidate in comicSets)
                if (candidate != null && candidate.kind == kind) { set = candidate; break; }
            if (set == null || set.variants == null || set.variants.Length == 0) return;
            int count = set.variants.Length;
            int index = count == 1 ? 0 : UnityEngine.Random.Range(0, count - (set.lastVariant >= 0 ? 1 : 0));
            if (count > 1 && set.lastVariant >= 0 && index >= set.lastVariant) index++;
            var sprite = set.variants[index];
            if (sprite == null) return;
            set.lastVariant = index;
            lastComicKind = kind;
            lastComicAt = now;
            float side = nextComicFrame % 2 == 0 ? -1f : 1f;
            var frame = comicFrames[nextComicFrame++ % comicFrames.Length];
            frame.image.sprite = sprite;
            frame.image.color = Color.white;
            frame.rect.sizeDelta = sprite.rect.size * comicScale;
            frame.offset = new Vector2(side * (frame.rect.sizeDelta.x * 0.28f + 32f), UnityEngine.Random.Range(30f, 55f));
            frame.angle = side * UnityEngine.Random.Range(5f, 11f);
            frame.age = 0f;
            frame.active = true;
            frame.rect.SetAsLastSibling();
            PlaceComic(frame, ComicOrigin(), 0f);
            frame.image.gameObject.SetActive(true);
        }

        private void ClearComicEffects()
        {
            foreach (var frame in comicFrames)
            {
                if (frame == null || !frame.active) continue;
                frame.active = false;
                frame.image.gameObject.SetActive(false);
            }
        }

        private void RefreshComicEffects(float dt, bool covered)
        {
            if (comicCanvasRect == null) return;
            // The dinosaur's bite reports no accident (its throw does), so read the carried state instead.
            bool bitten = rider != null && rider.IsDinosaurCarried;
            if (bitten && !wasBitten) ShowComic(ComicKind.Dinosaur);
            wasBitten = bitten;
            if (covered) { ClearComicEffects(); return; }
            Vector2 origin = ComicOrigin();
            foreach (var frame in comicFrames)
            {
                if (frame == null || !frame.active) continue;
                frame.age += dt;
                float t = frame.age / comicSeconds;
                if (t >= 1f)
                {
                    frame.active = false;
                    frame.image.gameObject.SetActive(false);
                    continue;
                }
                PlaceComic(frame, origin, t);
            }
        }

        private Vector2 ComicOrigin()
        {
            var size = comicCanvasRect.rect.size;
            var anchor = new Vector2(0.53f, 0.43f);
            if (worldCamera != null && rider != null)
            {
                Vector3 point = worldCamera.WorldToViewportPoint(rider.transform.position + Vector3.up * 1.6f);
                if (point.z > 0f) anchor = new Vector2(point.x, point.y);
            }
            return Vector2.Scale(anchor - Vector2.one * 0.5f, size);
        }

        private void PlaceComic(ComicFrame frame, Vector2 origin, float t)
        {
            float pop = t < 0.12f ? Mathf.Lerp(0.35f, 1.16f, t / 0.12f)
                : t < 0.25f ? Mathf.Lerp(1.16f, 0.96f, (t - 0.12f) / 0.13f)
                : t < 0.4f ? Mathf.Lerp(0.96f, 1f, (t - 0.25f) / 0.15f)
                : Mathf.Lerp(1f, 1.06f, (t - 0.4f) / 0.6f);
            // Zero camera shake also calms the UI bounce, while keeping the readable reaction and fade.
            float motion = Mathf.Clamp01(GameSettings.ShakeScale);
            frame.rect.localScale = Vector3.one * Mathf.Lerp(1f, pop, motion);
            frame.rect.localRotation = Quaternion.Euler(0f, 0f, (frame.angle + Mathf.Lerp(-9f, 0f, Mathf.Clamp01(t / 0.12f))) * motion);
            Vector2 point = origin + frame.offset + Vector2.up * Mathf.Lerp(0f, 28f, Mathf.Clamp01((t - 0.4f) / 0.6f));
            var half = comicCanvasRect.rect.size * 0.5f;
            var margin = frame.rect.sizeDelta * 0.6f + Vector2.one * 20f;
            float xLimit = Mathf.Max(0f, half.x - margin.x);
            float yMin = -half.y + margin.y;
            float yMax = Mathf.Max(yMin, half.y - margin.y - 144f);
            frame.rect.anchoredPosition = new Vector2(Mathf.Clamp(point.x, -xLimit, xLimit), Mathf.Clamp(point.y, yMin, yMax));
            float alpha = Mathf.Min(Mathf.Clamp01(t / 0.04f), Mathf.Clamp01((1f - t) / 0.28f));
            frame.image.color = new Color(1f, 1f, 1f, alpha);
        }

        private ComicKind ComicForCause(string cause) => cause switch
        {
            "manhole" => ComicKind.Fall,
            "hydrant" => ComicKind.Water,
            "melon" or "bed" => ComicKind.Melon,
            "tire" => ComicKind.Tire,
            "banana" => ComicKind.Banana,
            "duck" => ComicKind.Duck,
            "chicken" => ComicKind.Chicken,
            "pigeonflock" => ComicKind.Pigeon,
            "celebrity" => ComicKind.Crowd,
            "boxercat" or "angry_pedestrian" or "angry_fan" or "angry_celebrity" or "angry_recipient" => ComicKind.Punch,
            "skydancer" => ComicKind.SkyDancer,
            // The catch has its own word; being thrown off afterwards keeps the shared ones.
            "dog" when rider.IsMonkeyCarried => ComicKind.Dog,
            "monkey" when rider.IsMonkeyCarried => ComicKind.Monkey,
            "monkey" => ComicKind.Air,
            "cargo" => ComicKind.Truck,
            _ => ComicKind.Collision
        };
    }
}
