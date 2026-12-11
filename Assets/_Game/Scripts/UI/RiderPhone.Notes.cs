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
    // are cards beside the phone's left edge, growing downward from its top (user choice 2026-11-29). The way to the
    // target is the compass bar's (CompassBar.cs, user decision 2026-12-04), not a bubble.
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

        private enum Tone { Call, Done, Warn, Money, DayStart, Assignment, Robot }
        private static readonly Color DoneFill = CartoonUiStyle.Mint;
        private static readonly Color MoneyFill = CartoonUiStyle.Yellow;

        private sealed class NoteCard
        {
            public RectTransform root, tail;
            public CanvasGroup group;
            public Image card, iconBox, tailImage;
            public TMP_Text icon, source, title, body;
            public bool isCall, isNew, isDayStart, isAssignment, isRobot;
            public Image joinedTail, gloss, sun, callPhone, robot;
            public Outline outline;
            public Shadow shadow;
            public float buzzElapsed;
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
                if (enableSituationHud) DeliverySituation(result.Reward, result.WasLate, result.Stars);
                else Notify(Tone.Money, $"배달 완료 +{result.Reward:N0}원 · 별 +{result.Stars}", result.WasLate ? "늦어서 줄어든 보상이에요" : "정시 배달!");
            }
            else if (order != null && order != lastOrder)
            {
                Notify(Tone.Assignment, "배차 완료", $"{order.RestaurantName}에서 음식을 받으세요");
                warnedLate = notedLate = false;
            }
            else if (!enableSituationHud && order != null && stage != lastStage)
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
            else if (!enableSituationHud && order != null && session.HasPickedUp)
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
            notesHidden = session.IsPaused || session.IsSettled || session.IsMapOpen && !session.IsCallOpen || FirstRunGuide.HidesNotes;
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
                bool leave = note.isCall ? !callWaiting || callShown : Time.unscaledTime >= note.hideAt;
                if (leave) Dismiss(i);
                else if (note.isCall) callShown = true;
            }
            if (callWaiting && !callShown) Push(Tone.Call, "새 콜을 받을 수 있어요", "Tab 을 눌러 콜 확인", true);
        }

        private Sprite noticeTailSprite, noticeGlossSprite, noticeSunSprite, noticePhoneSprite, noticeRobotSprite;
        private const float CallBuzzSeconds = 0.48f, CallBuzzPeriod = 1.4f;

        private void BuildCartoonNote(NoteCard note)
        {
            if (gameObject.scene.path != DestinationGuide.ExpandedScenePath) return;

            if (noticeTailSprite == null)
            {
                noticeTailSprite = DestinationGuide.MakeJoinedTailGlyph(ScreenColor);
                noticeGlossSprite = DestinationGuide.MakeGlossGlyph();
                noticeSunSprite = MakeNoticeIcon("DayStartSun", SunIconPixel);
                noticePhoneSprite = MakeCallPhoneIcon();
                noticeRobotSprite = MakeNoticeIcon("RobotWarning", RobotIconPixel);
            }

            note.outline = note.card.GetComponent<Outline>();
            foreach (var effect in note.card.GetComponents<Shadow>())
                if (effect.GetType() == typeof(Shadow)) note.shadow = effect;

            note.joinedTail = NoteDecoration("JoinedTail", note.root, noticeTailSprite);
            note.joinedTail.rectTransform.anchorMin = note.joinedTail.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            note.joinedTail.rectTransform.pivot = new Vector2(0.5f, 1f);
            note.joinedTail.rectTransform.sizeDelta = new Vector2(46f, 30f);
            note.gloss = NoteDecoration("Gloss", note.card.rectTransform, noticeGlossSprite);
            Place(note.gloss.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(15f, -40f), new Vector2(47f, -8f));
            note.gloss.color = new Color(1f, 1f, 1f, 0.72f);
            note.sun = NoteDecoration("Sun", note.iconBox.rectTransform, noticeSunSprite);
            Stretch(note.sun.rectTransform, 8f);
            note.sun.preserveAspect = true;
            note.callPhone = NoteDecoration("CallPhone", note.iconBox.rectTransform, noticePhoneSprite);
            Stretch(note.callPhone.rectTransform, 8f);
            note.callPhone.preserveAspect = true;
            note.robot = NoteDecoration("Robot", note.iconBox.rectTransform, noticeRobotSprite);
            Stretch(note.robot.rectTransform, 8f);
            note.robot.preserveAspect = true;
            note.outline.effectDistance = Vector2.one * 4f;
            if (note.shadow != null) note.shadow.enabled = false;
            note.tailImage.enabled = false;
            note.title.fontSize = 23f;
            note.source.alignment = note.title.alignment = note.body.alignment = TextAlignmentOptions.Center;
            var top = new Vector2(0f, 1f);
            Place(note.source.rectTransform, top, Vector2.one, new Vector2(94f, -35f), new Vector2(-16f, -12f));
            Place(note.title.rectTransform, top, Vector2.one, new Vector2(94f, -72f), new Vector2(-16f, -35f));
            Place(note.body.rectTransform, top, Vector2.one, new Vector2(94f, -101f), new Vector2(-16f, -72f));
            CartoonUiStyle.UseBubbleFont(note.icon, 16f);
            CartoonUiStyle.FitBubbleText(note.source, 10f);
            CartoonUiStyle.UseBubbleFont(note.title, 14f);
            CartoonUiStyle.FitBubbleText(note.body, 8f);
            note.body.textWrappingMode = TextWrappingModes.Normal;
            UpdateCartoonNote(note, 0f, 0f);
        }

        private Image NoteDecoration(string name, Transform parent, Sprite sprite)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private void UpdateCartoonNote(NoteCard note, float bubble, float dt)
        {
            if (note.joinedTail == null) return;

            note.joinedTail.enabled = bubble > 0.5f;
            note.joinedTail.rectTransform.anchoredPosition = new Vector2(note.tail.anchoredPosition.x, 5f);
            bool showPhone = note.isCall || note.isAssignment;
            note.icon.enabled = !showPhone && !note.isDayStart && !note.isRobot;
            note.robot.enabled = note.isRobot;
            note.sun.enabled = note.isDayStart;
            note.callPhone.enabled = showPhone;

            float angle = 0f;
            if (note.isCall)
            {
                note.buzzElapsed = Mathf.Repeat(note.buzzElapsed + dt, CallBuzzPeriod);
                if (note.buzzElapsed < CallBuzzSeconds)
                {
                    float progress = note.buzzElapsed / CallBuzzSeconds;
                    angle = Mathf.Sin(progress * 6f * Mathf.PI) * (1f - progress) * 17f;
                }
            }
            note.callPhone.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        internal static Sprite MakeCallPhoneIcon() => MakeNoticeIcon("CallNoticePhone", PhoneIconPixel);

        private static Sprite MakeNoticeIcon(string name, System.Func<Vector2, Color> drawPixel)
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f) - Vector2.one * (size * 0.5f);
                pixels[y * size + x] = drawPixel(point);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, size);
        }

        private static Color PhoneIconPixel(Vector2 point)
        {
            var corner = new Vector2(Mathf.Abs(point.x) - 9f, Mathf.Abs(point.y) - 15f);
            float edge = Vector2.Max(corner, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(corner.x, corner.y), 0f) - 4f;
            float screen = Mathf.Clamp01(0.5f + Mathf.Min(9f - Mathf.Abs(point.x), 12f - Mathf.Abs(point.y - 2f)));
            float button = Mathf.Clamp01(2f - Vector2.Distance(point, new Vector2(0f, -14f)));
            var color = Color.Lerp(Ink, ScreenColor, Mathf.Max(screen, button));
            color.a = Mathf.Clamp01(0.5f - edge);
            return color;
        }

        private static Color SunIconPixel(Vector2 point)
        {
            float angle = Mathf.Atan2(point.y, point.x);
            float rayAngle = Mathf.Round(angle / (Mathf.PI / 4f)) * (Mathf.PI / 4f);
            var ray = new Vector2(Mathf.Cos(rayAngle), Mathf.Sin(rayAngle));
            float rayDistance = SegmentDistance(point, ray * 14f, ray * 19f);
            float alpha = Mathf.Max(Mathf.Clamp01(11.5f - point.magnitude), Mathf.Clamp01(2f - rayDistance));
            var color = Color.Lerp(Ink, CartoonUiStyle.Yellow, Mathf.Clamp01(8.5f - point.magnitude));
            color.a = alpha;
            return color;
        }

        private static Color RobotIconPixel(Vector2 point)
        {
            var head = new Vector2(point.x, point.y + 2f);
            var corner = new Vector2(Mathf.Abs(head.x) - 11f, Mathf.Abs(head.y) - 8f);
            float edge = Vector2.Max(corner, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(corner.x, corner.y), 0f) - 4f;
            float ears = Vector2.Distance(new Vector2(Mathf.Abs(head.x), head.y), new Vector2(15f, 0f)) - 4f;
            float antenna = Mathf.Max(Mathf.Abs(point.x) - 1.5f, Mathf.Max(9f - point.y, point.y - 17f));
            float tip = Vector2.Distance(point, new Vector2(0f, 18f)) - 3f;
            float eyes = Mathf.Clamp01(3f - Vector2.Distance(new Vector2(Mathf.Abs(head.x), head.y), new Vector2(5.5f, 2f)));
            float mouth = Mathf.Clamp01(0.5f + Mathf.Min(5f - Mathf.Abs(head.x), 1.25f - Mathf.Abs(head.y + 5f)));
            var color = Color.Lerp(Ink, ScreenColor, Mathf.Max(eyes, mouth));
            color.a = Mathf.Clamp01(0.5f - Mathf.Min(Mathf.Min(edge, ears), Mathf.Min(antenna, tip)));
            return color;
        }

        private void DestroyCartoonNoteAssets()
        {
            foreach (var sprite in new[] { noticeTailSprite, noticeGlossSprite, noticeSunSprite, noticePhoneSprite, noticeRobotSprite, callMegaphoneSprite, callCoinSprite, callBadgeGlossSprite })
            {
                if (sprite == null) continue;
                Destroy(sprite.texture);
                Destroy(sprite);
            }
        }

        private void Notify(Tone tone, string head, string body) => Push(tone, head, body, false);

        // seconds: a one-off lifetime for notices that must outlast the usual noteSeconds (0 keeps noteSeconds).
        private NoteCard Push(Tone tone, string head, string body, bool isCall, float seconds = 0f)
        {
            if (session != null && !session.HasPhone) return null;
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
                Tone.Done or Tone.DayStart or Tone.Assignment => (DoneFill, "OK"),
                Tone.Warn or Tone.Robot => (Orange, "!"),
                _ => (MoneyFill, "₩"),
            };
            note.isCall = isCall;
            note.isDayStart = tone == Tone.DayStart;
            note.isAssignment = tone == Tone.Assignment;
            note.isRobot = tone == Tone.Robot;
            note.buzzElapsed = 0f;
            UpdateCartoonNote(note, 0f, 0f);
            note.hideAt = Time.unscaledTime + (seconds > 0f ? seconds : noteSeconds);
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
            return note;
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
            // The new-game guide holds time while its card speaks: the notices leave at once then.
            noteLayerGroup.alpha = FirstRunGuide.HidesNotes ? 0f : Mathf.MoveTowards(noteLayerGroup.alpha, notesHidden ? 0f : 1f, dt * 6f);
            float slot = NoteHeight + noteSpacing, o = outAmount, inHand = 1f - outAmount;
            for (int i = 0; i < noteStack.Count; i++)
            {
                // A bubble on the i-th spot round the head, or a card in the stack beside the phone (growing downward).
                var note = noteStack[i];
                var centre = KeepOnScreen(BubbleSpot(i) + note.nudge, head);
                var bubble = centre - new Vector2(0f, NoteHeight * bubbleScale / 2f);
                var stack = new Vector2(0f, Mathf.Lerp(i * slot, -i * slot, held));
                var goal = Vector2.LerpUnclamped(bubble, stack, o);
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
                NoteSpring(ref note.scale, ref note.scaleVelocity, Mathf.LerpUnclamped(bubbleScale, 1f, o), dt);
                note.group.alpha = Mathf.MoveTowards(note.group.alpha, 1f, dt * 6f);
                PlaceNote(note, note.tilt * inHand);
                ShapeNote(note, inHand, hand - head, dt);
            }
            for (int i = noteFading.Count - 1; i >= 0; i--)
            {
                // Drifts up a little and fades out.
                var note = noteFading[i];
                NoteSpring(ref note.y, ref note.yVelocity, note.leaveY, dt);
                NoteSpring(ref note.scale, ref note.scaleVelocity, note.scale > 0.95f ? 0.9f : note.scale * 0.95f, dt);
                note.group.alpha = Mathf.MoveTowards(note.group.alpha, 0f, dt * 5f);
                PlaceNote(note, note.tilt * (1f - outAmount));
                if (note.joinedTail != null)
                    ShapeNote(note, inHand, hand - head, dt);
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
        private void ShapeNote(NoteCard note, float bubble, Vector2 toHand, float dt)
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
            if (bubble <= 0.01f)
            {
                UpdateCartoonNote(note, bubble, dt);
                return;
            }
            // From the card's centre to the hand, in the card's own (scaled, tilted) space.
            var centre = new Vector2(note.x, note.y + NoteHeight * note.scale / 2f);
            var inCard = Quaternion.Euler(0f, 0f, -note.tilt) * ((toHand - centre) / Mathf.Max(0.01f, note.scale));
            AimTail(note.tail, inCard);
            UpdateCartoonNote(note, bubble, dt);
        }
    }
}
