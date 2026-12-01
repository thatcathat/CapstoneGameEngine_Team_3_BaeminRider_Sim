using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The way to the current target while the phone is in the hand (user decision 2026-12-01, replacing the
    // "목적지 54m" marker on the screen): a small round speech bubble with a rounded arrow in it, turned like the arrow
    // on the phone (the target relative to where the camera looks), coloured like the ground ring (amber to the shop,
    // teal to the customer, purple after a thief). No distance: that is on the phone (Tab). It is one of the bubbles
    // round the rider and follows their rules (user decision 2026-12-01): it comes in innermost when an order starts,
    // the notices after it push it outward and it moves back in as they leave, but its innermost place is the second
    // spot, beside the head (LayoutNotes). It stays for as long as the order lasts. Its tail points at the phone in the hand, because it is the phone's information: brought out
    // (Tab, M) the phone's own arrow takes over and the bubble fades, and a dropped phone (a later step) will hide it.
    public sealed partial class RiderPhone
    {
        [Header("Direction arrow (test values, reference pixels)")]
        [Tooltip("Diameter of the arrow's round bubble, before Bubble Scale (like a notice).")]
        [SerializeField, Range(60f, 200f)] private float arrowBubbleSize = 112f;
        [Tooltip("Share of the bubble the arrow fills.")]
        [SerializeField, Range(0.3f, 0.9f)] private float arrowShare = 0.62f;
        [Tooltip("At most this many degrees the bubble turns its tail toward the phone hand.")]
        [SerializeField, Range(0f, 60f)] private float arrowTailLean = 30f;

        // The ground ring's colours, a shade deeper so they read on the white bubble.
        private static readonly Color ArrowToShop = new Color32(240, 160, 20, 255);
        private static readonly Color ArrowToCustomer = new Color32(20, 180, 160, 255);
        private static readonly Color ArrowToThief = new Color32(175, 95, 240, 255);

        private NoteCard arrowNote;
        private Sprite arrowBubbleSprite, arrowSprite;
        private Vector3 arrowBubbleDrawn;

        private NoteCard BuildArrowNote()
        {
            var note = new NoteCard { root = Rect("DirectionArrow", noteLayer), isArrow = true };
            note.root.anchorMin = note.root.anchorMax = new Vector2(0.5f, 0f);
            note.root.pivot = new Vector2(0.5f, 0f);
            note.group = note.root.gameObject.AddComponent<CanvasGroup>();
            // The bubble and its tail are one drawing, turned about the circle's centre to aim the tail.
            note.card = Rect("Bubble", note.root).gameObject.AddComponent<Image>();
            note.card.color = ScreenColor;
            note.card.raycastTarget = false;
            note.card.rectTransform.anchorMin = note.card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            note.glyph = Rect("Arrow", note.root).gameObject.AddComponent<Image>();
            note.glyph.sprite = ArrowSprite();
            note.glyph.raycastTarget = false;
            note.glyph.rectTransform.anchorMin = note.glyph.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            FitArrow(note);
            note.root.gameObject.SetActive(false);
            return note;
        }

        // Like Push for a notice, but the arrow is one object that comes back for each order.
        private void PushArrow()
        {
            var note = arrowNote;
            noteFading.Remove(note);
            note.isNew = true;
            note.scale = 0.55f;
            note.scaleVelocity = 0f;
            note.nudge = Random.insideUnitCircle * bubbleJitter;
            // No tilt: it would turn the arrow off its bearing.
            note.tilt = 0f;
            note.group.alpha = 0f;
            note.root.gameObject.SetActive(true);
            note.root.SetAsLastSibling();
            noteStack.Insert(0, note);
        }

        // A spot is made for a notice, much wider than the arrow's bubble: the bubble sits at the spot's point nearest
        // the head instead of its middle, so on a spot to the left or right it does not float far from the rider (user
        // request 2026-12-01). spot is from the head; size is the bubble's size on screen.
        private Vector2 TowardHead(Vector2 spot, Vector2 size)
        {
            var slack = Vector2.Max(Vector2.zero, (new Vector2(NoteWidth, NoteHeight) * bubbleScale - size) / 2f);
            return spot + new Vector2(Mathf.Clamp(-spot.x, -slack.x, slack.x), Mathf.Clamp(-spot.y, -slack.y, slack.y));
        }

        // Each frame: the tail toward the phone hand, the arrow toward the target, the colour for the stage.
        // toHand is from the head (the layer's origin) to the hand.
        private void AimArrow(NoteCard note, Vector2 toHand)
        {
            FitArrow(note);
            var centre = new Vector2(note.x, note.y + note.size.y * note.scale / 2f);
            var away = toHand - centre;
            // Straight down is no turn; a hand off to one side turns the tail that way (positive turns it right).
            float lean = Mathf.Atan2(away.x, Mathf.Max(1f, -away.y)) * Mathf.Rad2Deg;
            note.card.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Clamp(lean * 0.5f, -arrowTailLean, arrowTailLean));

            var target = session.Target;
            if (target != null) note.glyph.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -TargetBearing(target.position));
            bool toShop = session.Stage == DeliveryStage.Pickup || (session.IsRecoveringFood && !session.IsChasingFood);
            note.glyph.color = session.IsChasingFood ? ArrowToThief : toShop ? ArrowToShop : ArrowToCustomer;
        }

        // Puts the current bubble drawing on the arrow and sizes it (after a change of size or tail).
        private void FitArrow(NoteCard note)
        {
            var sprite = ArrowBubbleSprite();
            note.glyph.rectTransform.sizeDelta = Vector2.one * arrowBubbleSize * arrowShare;
            if (note.card.sprite == sprite) return;
            note.card.sprite = sprite;
            var rect = note.card.rectTransform;
            rect.sizeDelta = sprite.rect.size;
            rect.pivot = sprite.pivot / sprite.rect.size;
            rect.anchoredPosition = Vector2.zero;
            note.size = new Vector2(arrowBubbleSize, arrowBubbleSize);
            note.root.sizeDelta = note.size;
        }

        // The round bubble with the notices' triangle tail under it, drawn together as a distance field so the tail's
        // joins curve into the circle (a notice's tail meets a flat edge; a circle has none). Same tail length and
        // width as the notices (Speech bubbles), the width held to 60% of the circle. The pivot is the circle's centre.
        private Sprite ArrowBubbleSprite()
        {
            float width = Mathf.Min(bubbleTailWidth, arrowBubbleSize * 0.6f);
            var want = new Vector3(arrowBubbleSize, bubbleTailLength, width);
            if (arrowBubbleSprite != null && arrowBubbleDrawn == want) return arrowBubbleSprite;
            DestroySprite(ref arrowBubbleSprite);
            arrowBubbleDrawn = want;
            float radius = arrowBubbleSize / 2f, below = Mathf.Ceil(bubbleTailLength + 2f);
            int w = Mathf.CeilToInt(arrowBubbleSize + 4f);
            int h = Mathf.CeilToInt(below + arrowBubbleSize + 2f);
            var centre = new Vector2(w / 2f, below + radius);
            float round = Mathf.Min(TailTipRound, width / 4f, bubbleTailLength / 4f);
            float half = width / 2f - round;
            var a = new Vector2(centre.x - half, below + 8f);
            var b = new Vector2(centre.x + half, below + 8f);
            var c = new Vector2(centre.x, 2f + round);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float circle = Vector2.Distance(p, centre) - radius;
                    float triangle = TriangleDistance(p, a, b, c) - round;
                    float shape = SmoothUnion(circle, triangle, TailJoinRound);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - shape) * 255f));
                }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "ArrowBubble", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            arrowBubbleSprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(centre.x / w, centre.y / h), 100f, 0, SpriteMeshType.FullRect);
            return arrowBubbleSprite;
        }

        // A thick arrow pointing up, like the user's reference (2026-12-01): a shaft with round ends and a head whose
        // back corners are as round as the shaft and whose tip is only slightly rounded. Drawn once, 128 px with
        // mipmaps so it stays smooth when shown small.
        private Sprite ArrowSprite()
        {
            if (arrowSprite != null) return arrowSprite;
            const int n = 128;
            const float shaftRadius = 11f, tipRound = 5f, joinRound = 8f, back = 68f;
            var tip = new Vector2(64f, 121f);
            var left = new Vector2(22f, back);
            var right = new Vector2(106f, back);
            var leftOut = Outward(left, tip, true);
            var rightOut = Outward(right, tip, false);
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    // Distances past each side of the head (negative inside), its corners rounded pair by pair.
                    float l = Vector2.Dot(p - left, leftOut), r = Vector2.Dot(p - right, rightOut), b = back - p.y;
                    float head = Mathf.Max(RoundedMeet(l, b, shaftRadius), Mathf.Max(RoundedMeet(r, b, shaftRadius), RoundedMeet(l, r, tipRound)));
                    float shaft = SegmentDistance(p, new Vector2(64f, 16f), new Vector2(64f, back + 4f)) - shaftRadius;
                    float shape = SmoothUnion(head, shaft, joinRound);
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - shape) * 255f));
                }
            var texture = new Texture2D(n, n, TextureFormat.RGBA32, true)
            {
                name = "DirectionArrow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            arrowSprite = Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return arrowSprite;
        }

        // The unit normal of the edge from a back corner to the tip, pointing out of the head.
        private static Vector2 Outward(Vector2 corner, Vector2 tip, bool leftSide)
        {
            var along = (tip - corner).normalized;
            return leftSide ? new Vector2(-along.y, along.x) : new Vector2(along.y, -along.x);
        }

        // Where two straight edges meet, the corner rounded with radius r (distances negative inside).
        private static float RoundedMeet(float a, float b, float r)
        {
            var reach = new Vector2(Mathf.Max(a + r, 0f), Mathf.Max(b + r, 0f));
            return Mathf.Min(-r, Mathf.Max(a, b)) + reach.magnitude;
        }

        private void DestroyArrowSprites()
        {
            DestroySprite(ref arrowBubbleSprite);
            DestroySprite(ref arrowSprite);
        }

        private static void DestroySprite(ref Sprite sprite)
        {
            if (sprite == null) return;
            Object.DestroyImmediate(sprite.texture);
            Object.DestroyImmediate(sprite);
            sprite = null;
        }
    }
}
