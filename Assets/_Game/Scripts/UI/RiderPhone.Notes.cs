using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Notifications stacked above the phone. Delivery changes raise them here (an order accepted, food picked up,
    // dropped, stolen or recovered, the deadline near or passed, a delivery paid); accidents, the moving truck, the
    // pigeon flock and the working day raise them in RiderPhone.Alerts.cs. A new notice appears right above the phone
    // and pushes the earlier ones up a slot; each leaves noteSeconds after it came and the cards above slide down into
    // its place, with no limit on how many show (user choice 2026-11-29). "New call" stays while a call can be opened.
    // Held up for the call or order screen, the stack moves beside the phone's left edge and grows downward from its
    // top, so it covers nothing on the phone's screen (user choice 2026-11-29).
    public sealed partial class RiderPhone
    {
        [Header("Notifications (test values)")]
        [SerializeField, Min(0.5f)] private float noteSeconds = 3.5f;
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
            public RectTransform root;
            public CanvasGroup group;
            public Image iconBox;
            public TMP_Text icon, title, body;
            public bool isCall;
            public float hideAt, y, yVelocity, scale, scaleVelocity, leaveY;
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
            bool callShown = false;
            for (int i = noteStack.Count - 1; i >= 0; i--)
            {
                var note = noteStack[i];
                if (note.isCall ? !callWaiting || callShown : Time.unscaledTime >= note.hideAt) Dismiss(i);
                else if (note.isCall) callShown = true;
            }
            if (callWaiting && !callShown) Push(Tone.Call, "새 콜을 받을 수 있어요", "Tab 을 눌러 콜 확인", true);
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
            // Pops up out of the phone's top edge and overshoots a little; the newest draws in front.
            note.y = -70f;
            note.yVelocity = 700f;
            note.scale = 0.55f;
            note.scaleVelocity = 0f;
            note.group.alpha = 0f;
            note.root.gameObject.SetActive(true);
            note.root.SetAsLastSibling();
            noteStack.Insert(0, note);
        }

        private void Dismiss(int index)
        {
            var note = noteStack[index];
            noteStack.RemoveAt(index);
            note.leaveY = note.y + 30f;
            noteFading.Add(note);
        }

        // Called from Move after the phone has moved. held: 0 resting at the bottom right, 1 raised.
        private void LayoutNotes(float held, float dt)
        {
            noteLayerGroup.alpha = Mathf.MoveTowards(noteLayerGroup.alpha, notesHidden ? 0f : 1f, dt * 6f);
            float slot = NoteHeight + noteSpacing;
            for (int i = 0; i < noteStack.Count; i++)
            {
                // Above the phone the stack grows upward; beside it, downward from the phone's top.
                var note = noteStack[i];
                NoteSpring(ref note.y, ref note.yVelocity, Mathf.Lerp(i * slot, -i * slot, held), dt);
                NoteSpring(ref note.scale, ref note.scaleVelocity, 1f, dt);
                note.group.alpha = Mathf.MoveTowards(note.group.alpha, 1f, dt * 6f);
                PlaceNote(note);
            }
            for (int i = noteFading.Count - 1; i >= 0; i--)
            {
                // Drifts up a little and fades out.
                var note = noteFading[i];
                NoteSpring(ref note.y, ref note.yVelocity, note.leaveY, dt);
                NoteSpring(ref note.scale, ref note.scaleVelocity, 0.9f, dt);
                note.group.alpha = Mathf.MoveTowards(note.group.alpha, 0f, dt * 5f);
                PlaceNote(note);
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

        private static void PlaceNote(NoteCard note)
        {
            note.root.anchoredPosition3D = new Vector3(0f, note.y, 0f);
            note.root.localScale = Vector3.one * note.scale;
        }
    }
}
