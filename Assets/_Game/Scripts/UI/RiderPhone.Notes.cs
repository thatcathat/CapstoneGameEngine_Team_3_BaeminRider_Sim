using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Notifications. Delivery changes raise them here (an order accepted, food picked up, dropped, stolen or recovered,
    // the deadline near or passed, a delivery paid); accidents, the moving truck, the pigeon flock and the working day
    // raise them in RiderPhone.Alerts.cs. The newest comes first and pushes the others one place on; each leaves
    // noteSeconds after it came (5 s, user decision 2026-12-01) and the others move back into its place, with no limit
    // on how many show (user choice 2026-11-29). "New call" stays while a call can be opened. With the phone in the
    // hand they are speech bubbles around the rider (RiderPhone.Bubbles.cs); held up for the call or order screen they
    // are cards beside the phone's left edge, growing downward from its top (user choice 2026-11-29). The direction
    // arrow (RiderPhone.Arrow.cs) is one more bubble in the same order while an order lasts.
    public sealed partial class RiderPhone
    {
        [Header("Notifications (test values)")]
        [SerializeField, Min(0.5f)] private float noteSeconds = 5f;
        [Tooltip("Gap between the phone's top edge and the lowest card, in reference pixels.")]
        [SerializeField, Min(0f)] private float noteGap = 80f;
        [Tooltip("Gap between stacked cards, in reference pixels.")]
        [SerializeField, Min(0f)] private float noteSpacing = 12f;
        [Tooltip("Held up: gap between the phone's left edge and the stack, and how far below the phone's top edge the first card starts.")]
        [SerializeField, Min(0f)] private float noteSideGap = 24f;
        [SerializeField] private float noteSideTop = 42f;
        [Tooltip("Seconds left on the deadline when the late warning shows.")]
        [SerializeField, Min(0f)] private float lateWarningSeconds = 10f;

        private const float NoteWidth = 434f, NoteHeight = 108f;

        private enum Tone { Call, Done, Warn, Money }
        private static readonly Color DoneFill = new Color32(214, 247, 238, 255);
        private static readonly Color MoneyFill = new Color32(255, 216, 102, 255);

        private sealed class NoteCard
        {
            public RectTransform root, tail;
            public CanvasGroup group;
            public Image card, iconBox, tailImage;
            public TMP_Text icon, title, body;
            // The direction arrow's bubble (RiderPhone.Arrow.cs) has no texts, card or separate tail, but its arrow.
            public Image glyph;
            public bool isCall, isNew, isArrow;
            public Vector2 size = new Vector2(NoteWidth, NoteHeight);
            public float hideAt, x, xVelocity, y, yVelocity, scale, scaleVelocity, leaveY, corner = -1f;
            // Its own nudge off the bubble spot and its tilt, picked when it comes.
            public Vector2 nudge;
            public float tilt;
        }

        // Cards are reused; the pool grows when the stack needs more.
        private readonly List<NoteCard> notePool = new List<NoteCard>();
        // Showing, newest first: slot 0 sits right above the phone.
        private readonly List<NoteCard> noteStack = new List<NoteCard>();
        // Out of the stack, fading where they were.
        private readonly List<NoteCard> noteFading = new List<NoteCard>();
        private CanvasGroup noteLayerGroup;
        private bool notesHidden;
        private DeliveryOrderOffer lastOrder;
        private DeliveryStage lastStage;
        private int lastCompleted = -1;
        private bool warnedLate, notedLate;

        private void RefreshNotes(float dt)
        {
            if (lastCompleted < 0) { lastCompleted = session.CompletedCount; lastStage = session.Stage; lastOrder = session.ActiveOrder; }
            var order = session.ActiveOrder;
            var stage = session.Stage;

            if (session.CompletedCount > lastCompleted && session.LastResult != null)
            {
                var result = session.LastResult;
                Notify(Tone.Money, $"배달 완료 +{result.Reward:N0}원", result.WasLate ? "늦어서 줄어든 보상이에요" : "정시 배달!");
            }
            else if (order != null && order != lastOrder)
            {
                Notify(Tone.Done, "배차 완료", $"{order.RestaurantName}에서 음식을 받으세요");
                warnedLate = notedLate = false;
            }
            else if (order != null && stage != lastStage)
            {
                if (stage == DeliveryStage.Carrying && lastStage == DeliveryStage.Pickup)
                    Notify(Tone.Done, "음식을 받았어요", $"{order.TimeLimitSeconds:0}초 안에 {order.CustomerName}님에게");
                else if (stage == DeliveryStage.Carrying)
                    Notify(Tone.Done, "음식을 되찾았어요", $"{order.CustomerName}님에게 가세요");
                else if (stage == DeliveryStage.FoodDropped)
                    Notify(Tone.Warn, "음식을 떨어뜨렸어요", "닿으면 다시 주워요");
                else if (stage == DeliveryStage.FoodLost)
                    Notify(Tone.Warn, session.IsChasingFood ? "음식을 빼앗겼어요" : "음식을 잃어버렸어요",
                        session.IsChasingFood ? "도둑을 쳐서 되찾으세요" : $"{order.RestaurantName}에서 다시 받으세요");
            }
            else if (order != null && session.HasPickedUp)
            {
                if (!session.IsOrderLate && !warnedLate && session.OrderRemainingSeconds <= lateWarningSeconds)
                {
                    warnedLate = true;
                    Notify(Tone.Warn, "지각 임박", $"{Mathf.CeilToInt((float)session.OrderRemainingSeconds)}초 남았어요");
                }
                else if (session.IsOrderLate && !notedLate)
                {
                    notedLate = true;
                    Notify(Tone.Warn, "지각했어요", "늦어도 배달하면 보상을 받아요");
                }
            }
            lastCompleted = session.CompletedCount;
            lastStage = stage;
            lastOrder = order;
            RefreshAlerts();

            // While the big map, a pause or the settlement covers the screen the stack fades out and its clocks stop,
            // so what came in meanwhile still gets read.
            // IsMapOpen is also true on the call screen; there the stack stays, listed beside the raised phone.
            notesHidden = session.IsPaused || session.IsSettled || session.IsMapOpen && !session.IsCallOpen;
            if (notesHidden)
            {
                foreach (var note in noteStack) note.hideAt += dt;
                return;
            }
            // The new-call card stays on the call screen too, listed beside the raised phone like any other notice
            // (user request 2026-11-30: Tab while waiting for a call should look like Tab while delivering).
            bool callWaiting = session.CanOpenCall && order == null;
            // The direction arrow stays as long as the order, like the new-call card while a call waits.
            bool pointing = order != null;
            bool callShown = false, arrowShown = false;
            for (int i = noteStack.Count - 1; i >= 0; i--)
            {
                var note = noteStack[i];
                bool leave = note.isArrow ? !pointing || arrowShown
                    : note.isCall ? !callWaiting || callShown
                    : Time.unscaledTime >= note.hideAt;
                if (leave) Dismiss(i);
                else if (note.isArrow) arrowShown = true;
                else if (note.isCall) callShown = true;
            }
            if (callWaiting && !callShown) Push(Tone.Call, "새 콜을 받을 수 있어요", "Tab 을 눌러 콜 확인", true);
            // After this frame's notices, so on a new order it starts innermost, beside "배차 완료".
            if (pointing && !arrowShown) PushArrow();
        }

        private void Notify(Tone tone, string head, string body) => Push(tone, head, body, false);

        private void Push(Tone tone, string head, string body, bool isCall)
        {
            NoteCard note = null;
            foreach (var free in notePool)
                if (!free.root.gameObject.activeSelf) { note = free; break; }
            if (note == null)
            {
                note = BuildNoteCard(notePool.Count);
                notePool.Add(note);
            }
            note.title.text = head;
            note.body.text = body;
            (note.iconBox.color, note.icon.text) = tone switch
            {
                Tone.Call => (Mint, "콜"),
                Tone.Done => (DoneFill, "OK"),
                Tone.Warn => (Orange, "!"),
                _ => (MoneyFill, "₩"),
            };
            note.isCall = isCall;
            note.hideAt = Time.unscaledTime + noteSeconds;
            // Pops up where it first stands and overshoots a little (LayoutNotes places it); the newest draws in front.
            note.isNew = true;
            note.scale = 0.55f;
            note.scaleVelocity = 0f;
            note.nudge = Random.insideUnitCircle * bubbleJitter;
            note.tilt = Random.Range(-bubbleTilt, bubbleTilt);
            note.group.alpha = 0f;
            note.root.gameObject.SetActive(true);
            note.root.SetAsLastSibling();
            noteStack.Insert(0, note);
            // The phone in the rider's hand lights up.
            glow = 1f;
        }

        private void Dismiss(int index)
        {
            var note = noteStack[index];
            noteStack.RemoveAt(index);
            note.leaveY = note.y + 30f;
            noteFading.Add(note);
        }

        // Called from Move after the phone has moved. held: how far it is held up for Tab. head and hand: the rider's
        // head and phone hand on the canvas (from its centre); the layer sits at the head while the phone is in the hand.
        private void LayoutNotes(float held, float dt, Vector2 head, Vector2 hand)
        {
            noteLayerGroup.alpha = Mathf.MoveTowards(noteLayerGroup.alpha, notesHidden ? 0f : 1f, dt * 6f);
            float slot = NoteHeight + noteSpacing, o = outAmount, inHand = 1f - outAmount;
            int cards = 0;
            // The arrow's own first spot is the second one, beside the head on the phone hand's side (user request
            // 2026-12-01: where it stood under a single notice). Innermost, it takes that spot and the next bubble the
            // first, so one notice coming or going does not move it; further notices push it out as usual.
            bool arrowFirst = noteStack.Count > 0 && noteStack[0].isArrow;
            for (int i = 0; i < noteStack.Count; i++)
            {
                // A bubble on the i-th spot round the head, or a card in the stack beside the phone (growing downward).
                // The direction arrow takes its spot like any bubble but has no card: brought out, the phone's own
                // arrow takes over and the bubble fades where it is.
                var note = noteStack[i];
                int place = arrowFirst && i < 2 ? 1 - i : i;
                var spot = note.isArrow ? TowardHead(BubbleSpot(place), note.size * bubbleScale) : BubbleSpot(place);
                var centre = KeepOnScreen(spot + note.nudge, head);
                var bubble = centre - new Vector2(0f, note.size.y * bubbleScale / 2f);
                var stack = new Vector2(0f, Mathf.Lerp(cards * slot, -cards * slot, held));
                var goal = note.isArrow ? bubble : Vector2.LerpUnclamped(bubble, stack, o);
                if (!note.isArrow) cards++;
                if (note.isNew)
                {
                    note.isNew = false;
                    note.x = goal.x;
                    note.y = goal.y - 40f;
                    note.xVelocity = 0f;
                    note.yVelocity = 420f;
                }
                NoteSpring(ref note.x, ref note.xVelocity, goal.x, dt);
                NoteSpring(ref note.y, ref note.yVelocity, goal.y, dt);
                NoteSpring(ref note.scale, ref note.scaleVelocity, note.isArrow ? bubbleScale : Mathf.LerpUnclamped(bubbleScale, 1f, o), dt);
                note.group.alpha = Mathf.MoveTowards(note.group.alpha, note.isArrow ? inHand : 1f, dt * 6f);
                PlaceNote(note, note.tilt * inHand);
                if (note.isArrow) AimArrow(note, hand - head);
                else ShapeNote(note, inHand, hand - head);
            }
            for (int i = noteFading.Count - 1; i >= 0; i--)
            {
                // Drifts up a little and fades out.
                var note = noteFading[i];
                NoteSpring(ref note.y, ref note.yVelocity, note.leaveY, dt);
                NoteSpring(ref note.scale, ref note.scaleVelocity, note.scale > 0.95f ? 0.9f : note.scale * 0.95f, dt);
                note.group.alpha = Mathf.MoveTowards(note.group.alpha, 0f, dt * 5f);
                PlaceNote(note, note.tilt * (1f - outAmount));
                if (note.group.alpha > 0f) continue;
                note.root.gameObject.SetActive(false);
                noteFading.RemoveAt(i);
            }
        }

        private void NoteSpring(ref float value, ref float velocity, float goal, float dt)
        {
            velocity += (-noteStiffness * (value - goal) - noteDamping * velocity) * dt;
            value += velocity * dt;
        }

        private static void PlaceNote(NoteCard note, float tilt)
        {
            note.root.anchoredPosition3D = new Vector3(note.x, note.y, 0f);
            note.root.localScale = Vector3.one * note.scale;
            note.root.localRotation = Quaternion.Euler(0f, 0f, tilt);
        }

        // As a bubble (bubble 1): rounder, with its tail out toward the phone hand; as a card: square-ish, no tail.
        // toHand is from the head (the layer's origin) to the hand.
        private void ShapeNote(NoteCard note, float bubble, Vector2 toHand)
        {
            float corner = Mathf.Lerp(24f, NoteHeight / 2f, bubble);
            if (Mathf.Abs(corner - note.corner) > 0.5f)
            {
                note.corner = corner;
                note.card.pixelsPerUnitMultiplier = 48f / corner;
            }
            FitTail(note);
            var tint = note.tailImage.color;
            tint.a = bubble;
            note.tailImage.color = tint;
            if (bubble <= 0.01f) return;
            // From the card's centre to the hand, in the card's own (scaled, tilted) space.
            var centre = new Vector2(note.x, note.y + NoteHeight * note.scale / 2f);
            var inCard = Quaternion.Euler(0f, 0f, -note.tilt) * ((toHand - centre) / Mathf.Max(0.01f, note.scale));
            AimTail(note.tail, inCard);
        }
    }
}
