using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Notices as speech bubbles around the rider while the phone is in the hand (user decision 2026-12-01). Around the
    // rider's head on screen lie spots in rings, ordered from the innermost out (upper right first, the side of the
    // phone hand). The newest notice takes the first spot and pushes the others one spot out; when one leaves, the
    // ones beyond it slide one spot in. Each bubble is a smaller, rounder card, tipped a little and nudged off its spot
    // at random, with a small downward triangle under it on the side nearer the phone in the right hand: the notices
    // come from the phone. The triangle's tip is rounded and its joins with the bubble curve in smoothly (user request
    // 2026-12-01, after a curved comic tail looked busy). Brought out (Tab, M), they turn back into the card stack
    // beside the phone (RiderPhone.Notes.cs).
    public sealed partial class RiderPhone
    {
        [Header("Speech bubbles (test values, reference pixels)")]
        [Tooltip("Bubble size as a share of a card beside the phone.")]
        [SerializeField, Range(0.4f, 1f)] private float bubbleScale = 0.7f;
        [Tooltip("Distance from the head to the innermost ring, and the space kept between bubbles.")]
        [SerializeField, Min(40f)] private float bubbleRadius = 120f;
        [SerializeField, Min(0f)] private float bubbleGap = 10f;
        [Tooltip("Random nudge off a bubble's spot and its tilt, so the rings do not look drawn with a ruler.")]
        [SerializeField, Min(0f)] private float bubbleJitter = 10f;
        [SerializeField, Range(0f, 15f)] private float bubbleTilt = 3f;
        [Tooltip("Kept clear around the rider's body below the head: half width, how far below the head, how far above.")]
        [SerializeField] private Vector3 bubbleBodyClear = new Vector3(80f, 320f, 30f);
        [Tooltip("The bubble's triangle tail: how far it hangs below the bubble and how wide it is where it meets it, in card pixels (a bubble is drawn at Bubble Scale of a card). Changes show at once, also in play. Length 20 is the user's own tuning (2026-12-01).")]
        [SerializeField, Range(10f, 120f)] private float bubbleTailLength = 20f;
        [SerializeField, Range(16f, 120f)] private float bubbleTailWidth = 44f;

        // Spot centres around the head, innermost first.
        private readonly List<Vector2> bubbleSpots = new List<Vector2>();
        // Angles tried on each ring, upper right (the phone hand's side) first, then working round both ways.
        private static readonly float[] SpotAngles = { 55f, 125f, 90f, 25f, 155f, 0f, 180f, 70f, 110f, 40f, 140f, 10f, 170f, -15f, 195f };
        private Transform riderHead;
        private Sprite tailSprite;
        private Vector2 tailDrawn;
        // The tail's drawing, one texel per card pixel: its top TailTop rows sit under the bubble's bottom edge, the
        // triangle hangs below; the tip and the two joins are rounded by these.
        private const float TailTop = 12f, TailTipRound = 5f, TailJoinRound = 10f;

        // Fits bubbles ring by ring: a spot is taken when its bubble overlaps no earlier one and stays off the body.
        private void BuildBubbleSpots()
        {
            bubbleSpots.Clear();
            var size = new Vector2(NoteWidth, NoteHeight) * bubbleScale + Vector2.one * bubbleGap;
            var body = new Rect(-bubbleBodyClear.x, -bubbleBodyClear.y, bubbleBodyClear.x * 2f, bubbleBodyClear.y + bubbleBodyClear.z);
            var taken = new List<Rect>();
            // Wide bubbles: the rings are ellipses about twice as wide as tall.
            for (float r = bubbleRadius; bubbleSpots.Count < 40 && r < 2000f; r += 20f)
                foreach (float angle in SpotAngles)
                {
                    float a = angle * Mathf.Deg2Rad;
                    var centre = new Vector2(Mathf.Cos(a) * r * 2f, Mathf.Sin(a) * r);
                    var box = new Rect(centre - size / 2f, size);
                    if (box.Overlaps(body)) continue;
                    bool free = true;
                    foreach (var other in taken) if (box.Overlaps(other)) { free = false; break; }
                    if (!free) continue;
                    taken.Add(box);
                    bubbleSpots.Add(centre);
                }
        }

        private Vector2 BubbleSpot(int index)
        {
            if (bubbleSpots.Count == 0) BuildBubbleSpots();
            if (index < bubbleSpots.Count) return bubbleSpots[index];
            // Past the prepared spots (dozens at once): keep stacking above the last one.
            var last = bubbleSpots[bubbleSpots.Count - 1];
            return last + Vector2.up * (NoteHeight * bubbleScale + bubbleGap) * (index - bubbleSpots.Count + 1);
        }

        // The rider's head on the phone canvas, from the canvas centre; with the rider out of sight, low in the middle.
        private Vector2 HeadOnCanvas()
        {
            if (riderHead == null && rider != null)
            {
                var body = rider.transform.Find("VisualRoot");
                riderHead = body != null ? body.Find("Head") ?? body : rider.transform;
            }
            var fallback = new Vector2(0f, -200f);
            if (riderHead == null || worldCamera == null || canvasArea == null) return fallback;
            var screen = worldCamera.WorldToScreenPoint(riderHead.position + Vector3.up * 0.15f);
            if (screen.z <= 0f) return fallback;
            float k = canvasArea.rect.height / Mathf.Max(1f, worldCamera.pixelHeight);
            return new Vector2(screen.x * k - canvasArea.rect.width / 2f, screen.y * k - canvasArea.rect.height / 2f);
        }

        // The phone hand on the canvas, from the centre (where the bubbles' tails point).
        private Vector2 PhoneHandFromCentre()
            => HandOnCanvas(heldPhone, out var at) ? at - canvasArea.rect.size / 2f : new Vector2(canvasArea.rect.width / 2f - 200f, -canvasArea.rect.height / 2f + 150f);

        // Keeps a bubble whole on the screen: its centre, head-relative, pulled inside the canvas edges.
        private Vector2 KeepOnScreen(Vector2 centre, Vector2 head)
        {
            var half = canvasArea.rect.size / 2f - new Vector2(NoteWidth, NoteHeight) * (bubbleScale / 2f) - Vector2.one * 12f;
            var onCanvas = head + centre;
            onCanvas.x = Mathf.Clamp(onCanvas.x, -half.x, half.x);
            onCanvas.y = Mathf.Clamp(onCanvas.y, -half.y, half.y);
            return onCanvas - head;
        }

        // The tail, drawn as a distance field so its edges come out smooth: a downward triangle, rounded by growing a
        // smaller one by TailTipRound, joined to a band above the bubble's edge with a smooth union, which curves its two
        // top corners into the edge instead of meeting it at an angle. Drawn again when its length or width is changed.
        // The pivot is the top middle.
        private Sprite TailSprite()
        {
            var want = new Vector2(bubbleTailLength, bubbleTailWidth);
            if (tailSprite != null && tailDrawn == want) return tailSprite;
            DestroyTailSprite();
            tailDrawn = want;
            int w = Mathf.CeilToInt(bubbleTailWidth + TailJoinRound * 2f + 8f);
            int h = Mathf.CeilToInt(TailTop + bubbleTailLength + 2f);
            float edge = h - TailTop, round = Mathf.Min(TailTipRound, bubbleTailWidth / 4f, bubbleTailLength / 4f);
            float half = bubbleTailWidth / 2f - round, middle = w / 2f;
            var a = new Vector2(middle - half, edge + 8f);
            var b = new Vector2(middle + half, edge + 8f);
            var c = new Vector2(middle, 2f + round);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float triangle = TriangleDistance(p, a, b, c) - round;
                    // Above the line two texels inside the bubble: hidden under it, there only to join the triangle to.
                    float band = edge + 2f - p.y;
                    float shape = SmoothUnion(triangle, band, TailJoinRound);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - shape) * 255f));
                }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "BubbleTail", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            tailSprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(0.5f, 1f), 100f, 0, SpriteMeshType.FullRect);
            return tailSprite;
        }

        // Puts the current tail drawing on a note (after a change of length or width).
        private void FitTail(NoteCard note)
        {
            var sprite = TailSprite();
            if (note.tailImage.sprite == sprite) return;
            note.tailImage.sprite = sprite;
            note.tail.sizeDelta = sprite.rect.size;
        }

        // Signed distance to a triangle: negative inside.
        private static float TriangleDistance(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d = Mathf.Min(SegmentDistance(p, a, b), Mathf.Min(SegmentDistance(p, b, c), SegmentDistance(p, c, a)));
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            bool inside = (s1 >= 0f && s2 >= 0f && s3 >= 0f) || (s1 <= 0f && s2 <= 0f && s3 <= 0f);
            return inside ? -d : d;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        private static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        // Two shapes joined with a rounded seam about k texels wide.
        private static float SmoothUnion(float d1, float d2, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(d1 - d2), 0f) / k;
            return Mathf.Min(d1, d2) - h * h * k * 0.25f;
        }

        private void DestroyTailSprite()
        {
            if (tailSprite == null) return;
            Object.DestroyImmediate(tailSprite.texture);
            Object.DestroyImmediate(tailSprite);
            tailSprite = null;
        }

        // The triangle hangs straight down from the bubble's bottom edge, moved along the flat of the edge toward the
        // phone hand's side. Its top sits a little inside the bubble so the rounded join meets the edge exactly.
        // toHand is in the card's own space, from its centre.
        private static void AimTail(RectTransform tail, Vector2 toHand)
        {
            float along = Mathf.Clamp(toHand.x * 0.5f, -NoteWidth / 2f + 80f, NoteWidth / 2f - 80f);
            tail.anchoredPosition = new Vector2(along, TailTop);
            tail.localRotation = Quaternion.identity;
            tail.localScale = Vector3.one;
        }
    }
}
