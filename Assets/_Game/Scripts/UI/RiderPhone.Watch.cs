using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace DeliveryRider
{
    // The pocket watch in the left hand (user decision 2026-11-30, web mock UiMock "3D 폰"): it replaces the sundial at
    // the top of the screen. Time stays abstract: behind a half-round window turns a printed paper disc, its left half
    // day (sky, sun, clouds) and its right half night (moon, stars). Over the working day the disc turns half a circle
    // counterclockwise, so the window is all day at opening and all night at closing, and the blue that is left reads
    // as the daylight that is left. Each half's picture is drawn upright for the moment it fills the window. A date
    // window shows the day. Down, only the top of the watch (the window) shows at the bottom left, like the phone's
    // top; Tab lifts it in place, a little bigger, with the part of the day written under the date. It moves on the
    // same springs as the phone, mirrored, and its chain swings like a pendulum.
    public sealed partial class RiderPhone
    {
        [Header("Pocket watch (test values, 1920 x 1080 reference pixels)")]
        [SerializeField] private bool showWatch = true;
        [Tooltip("Only the watch's top showing at the bottom left, from the corner: its pose while the map is out, and where it comes from when the left hand is off the screen.")]
        [SerializeField] private Vector2 watchRestPosition = new Vector2(330f, -10f);
        [Tooltip("Resting tilt, mirrored from the phone's: negative y turns its left side toward the player. Default is the user's own tuning (2026-11-30).")]
        [SerializeField] private Vector3 watchRestTilt = new Vector3(15f, -45f, 0f);
        [Tooltip("Held up with the phone (Tab): it rises in place, never past the left third, so it stays clear of the notices beside the raised phone.")]
        [SerializeField] private Vector2 watchOpenPosition = new Vector2(330f, 250f);
        [SerializeField] private Vector3 watchOpenTilt = new Vector3(0f, -6f, 0f);
        [SerializeField, Min(0.5f)] private float watchOpenScale = 1.3f;
        [Tooltip("A little softer than the phone, so the two hands do not move in lockstep.")]
        [SerializeField, Min(1f)] private float watchStiffness = 100f;
        [SerializeField, Min(0f)] private float watchDamping = 15f;
        [Tooltip("Share of the phone's jump, landing and crash kicks the watch takes.")]
        [SerializeField, Range(0f, 2f)] private float watchKickShare = 0.85f;
        [SerializeField, Min(1f)] private float chainStiffness = 40f;
        [SerializeField, Min(0f)] private float chainDamping = 4f;
        [Tooltip("How much further the disc turns after closing, as a share of the day, while the last delivery runs.")]
        [SerializeField, Range(0f, 0.5f)] private float overtimeTurn = 0.12f;

        private const float WatchSize = 300f, FaceSize = 256f, RimSize = 180f, DiscSize = 172f;
        private static readonly Color Brass = new Color32(201, 161, 79, 255);
        private static readonly Color BrassDark = new Color32(169, 130, 47, 255);
        private static readonly Color BrassLight = new Color32(227, 194, 122, 255);
        private static readonly Color BrassEdge = new Color32(122, 90, 36, 255);
        private static readonly Color FaceCream = new Color32(246, 239, 220, 255);
        private static readonly Color PaperRim = new Color32(239, 229, 200, 255);
        private static readonly Color WatchInk = new Color32(74, 58, 28, 255);
        private static readonly Color DaySky = new Color32(116, 195, 238, 255);
        private static readonly Color NightSky = new Color32(35, 44, 85, 255);
        private static readonly Color Moonlight = new Color32(243, 236, 210, 255);
        private static readonly Color CloudWhite = new Color32(255, 250, 240, 255);
        private static readonly float[] WatchPlateDepths = { 14f, 10f, 6f, 2f, -2f };

        private RectTransform watch, watchDisc, watchChain;
        private TMP_Text watchDate, watchPhase;
        private CanvasGroup watchPhaseGroup;
        // Watch: 0 x, 1 y, 2 rx, 3 ry, 4 rz offsets from its base pose, like the phone's.
        private readonly float[] watchPose = new float[5], watchVelocity = new float[5], watchTarget = new float[5];
        private float chainAngle, chainVelocity, dayLength;
        private int shownDay = -1;
        private string shownPhase;

        private void BuildWatch(RectTransform canvasRect)
        {
            watch = Rect("PocketWatch", canvasRect);
            watch.anchorMin = watch.anchorMax = Vector2.zero;
            watch.pivot = new Vector2(0.5f, 0.5f);
            watch.sizeDelta = new Vector2(WatchSize, WatchSize);
            watch.SetAsFirstSibling();

            // The chain hangs from the ring behind the case toward the hand at the screen's edge.
            watchChain = Rect("Chain", watch);
            watchChain.pivot = new Vector2(0.5f, 1f);
            watchChain.sizeDelta = new Vector2(8f, 520f);
            watchChain.anchoredPosition3D = new Vector3(0f, WatchSize / 2f + 30f, 20f);
            for (int i = 0; i < 32; i++)
            {
                var link = Panel("Link", watchChain, i % 2 == 0 ? new Color32(214, 177, 94, 255) : (Color)BrassEdge, 4f);
                Place(link.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -16f * i - 13f), new Vector2(0f, -16f * i));
            }

            foreach (float depth in WatchPlateDepths)
            {
                var plate = Circle("Plate", watch, BrassEdge, WatchSize, Vector2.zero);
                plate.rectTransform.localPosition += Vector3.forward * depth;
            }
            var bow = Circle("Bow", watch, Brass, 52f, new Vector2(0f, WatchSize / 2f + 32f));
            Circle("BowHole", bow.rectTransform, new Color32(138, 106, 46, 255), 34f, Vector2.zero);
            var crown = Panel("Crown", watch, Brass, 8f);
            crown.rectTransform.sizeDelta = new Vector2(40f, 30f);
            crown.rectTransform.anchoredPosition = new Vector2(0f, WatchSize / 2f + 7f);
            for (int i = -1; i <= 1; i++)
            {
                var ridge = Panel("Ridge", crown.rectTransform, BrassDark, 1.5f);
                ridge.rectTransform.sizeDelta = new Vector2(3f, 26f);
                ridge.rectTransform.anchoredPosition = new Vector2(i * 10f, 0f);
            }

            var front = Rect("Front", watch);
            Stretch(front, 0f);
            front.localPosition += Vector3.forward * -6f;
            Circle("CaseEdge", front, BrassDark, WatchSize, Vector2.zero);
            Circle("CaseShine", front, BrassLight, WatchSize - 10f, Vector2.zero);
            Circle("Case", front, Brass, WatchSize - 18f, Vector2.zero);
            Circle("FaceRim", front, new Color32(217, 199, 154, 255), FaceSize + 6f, Vector2.zero);
            var face = Circle("Face", front, FaceCream, FaceSize, Vector2.zero).rectTransform;

            BuildWatchWindow(face);

            var dateBorder = Panel("DateWindow", face, BrassDark, 8f);
            dateBorder.rectTransform.sizeDelta = new Vector2(88f, 36f);
            dateBorder.rectTransform.anchoredPosition = new Vector2(0f, -27f);
            var datePaper = Panel("Paper", dateBorder.rectTransform, new Color32(255, 250, 240, 255), 6f);
            Stretch(datePaper.rectTransform, 2f);
            watchDate = Label("Day", datePaper.rectTransform, 20f, WatchInk, true, TextAlignmentOptions.Center);
            Stretch(watchDate.rectTransform, 0f);
            watchPhase = Label("Phase", face, 26f, WatchInk, true, TextAlignmentOptions.Center);
            watchPhase.rectTransform.sizeDelta = new Vector2(180f, 40f);
            watchPhase.rectTransform.anchoredPosition = new Vector2(0f, -79f);
            watchPhaseGroup = watchPhase.gameObject.AddComponent<CanvasGroup>();
            watchPhaseGroup.alpha = 0f;

            watch.gameObject.SetActive(showWatch);
        }

        // The window: a brass frame and a cream paper rim, the turning disc clipped to a circle, and the face's own
        // cream laid over the lower half so only the top half shows, with a brass horizon.
        private void BuildWatchWindow(RectTransform face)
        {
            var window = Rect("Window", face);
            window.sizeDelta = new Vector2(RimSize, RimSize);
            window.anchoredPosition = new Vector2(0f, 8f);
            Circle("Frame", window, BrassDark, RimSize + 6f, Vector2.zero);
            var rim = Circle("PaperRim", window, PaperRim, RimSize, Vector2.zero);
            rim.gameObject.AddComponent<Mask>().showMaskGraphic = true;

            var disc = Circle("Disc", rim.rectTransform, NightSky, DiscSize, Vector2.zero);
            disc.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            watchDisc = disc.rectTransform;
            // Day: the half counterclockwise from the top. The sunset band trails it on the night side.
            Wedge("Day", watchDisc, DaySky, 0.5f, false);
            Wedge("Dusk", watchDisc, new Color32(76, 91, 146, 255), 12f / 360f, true);
            Wedge("Pink", watchDisc, new Color32(196, 134, 164, 255), 8f / 360f, true);
            Wedge("Glow", watchDisc, new Color32(242, 168, 120, 255), 4f / 360f, true);

            // Each half's picture, drawn upright in the top half of its own layer, turned onto its half of the disc.
            float k = DiscSize / 180f;
            var day = Rect("DayPicture", watchDisc);
            Stretch(day, 0f);
            day.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Cloud(day, new Vector2(-51f, 31f));
            Cloud(day, new Vector2(47f, 43f));
            Cloud(day, new Vector2(-33f, 10f));
            var sunAt = new Vector2(0f, 42f * k);
            Circle("SunHalo", day, new Color32(255, 228, 140, 115), 44f * k, sunAt);
            Circle("SunRing", day, new Color32(231, 162, 58, 255), 34f * k, sunAt);
            Circle("Sun", day, new Color32(255, 215, 94, 255), 28f * k, sunAt);

            var night = Rect("NightPicture", watchDisc);
            Stretch(night, 0f);
            night.localRotation = Quaternion.Euler(0f, 0f, -90f);
            foreach (var star in new[] { new Vector2(-54f, 28f), new Vector2(-32f, 50f), new Vector2(32f, 52f), new Vector2(56f, 30f),
                         new Vector2(22f, 20f), new Vector2(-62f, 6f), new Vector2(70f, 6f), new Vector2(-16f, 26f) })
                Circle("Star", night, Moonlight, 4f, star * k);
            // A crescent: a pale circle with the night's own colour over most of it.
            var moonAt = new Vector2(3f, 60f) * k;
            Circle("Moon", night, Moonlight, 26f * k, moonAt + new Vector2(-7f, -3f) * k);
            Circle("MoonShade", night, NightSky, 26f * k, moonAt);

            // Marks where the day/night edge stands when morning, midday, afternoon and evening begin.
            foreach (float mark in new[] { 0.25f, 0.5f, 0.75f })
            {
                float a = (90f - 180f * mark) * Mathf.Deg2Rad;
                var tick = Panel("Mark", window, BrassDark, 1.5f);
                tick.rectTransform.sizeDelta = new Vector2(3f, 12f);
                tick.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 84f;
                tick.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -a * Mathf.Rad2Deg);
            }
            // Reaches just past the frame's lowest point (93 px under the horizon), or a sliver of brass shows as a line
            // across the text below; 188 px wide keeps its corners inside the face.
            var cover = Rect("BelowHorizon", window).gameObject.AddComponent<Image>();
            cover.color = FaceCream;
            cover.raycastTarget = false;
            cover.rectTransform.sizeDelta = new Vector2(188f, 95f);
            cover.rectTransform.anchoredPosition = new Vector2(0f, -47.5f);
            var horizon = Panel("Horizon", window, BrassDark, 1.5f);
            horizon.rectTransform.sizeDelta = new Vector2(RimSize + 6f, 3f);
            horizon.rectTransform.anchoredPosition = Vector2.zero;
        }

        private Image Circle(string name, Transform parent, Color color, float size, Vector2 at)
        {
            var image = Panel(name, parent, color, size / 2f);
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.rectTransform.anchoredPosition = at;
            return image;
        }

        // A pie slice of the disc from its top: counterclockwise (the day half) or clockwise (the bands after it). The
        // disc's circle mask rounds the outside, so the sprite's own corners never show.
        private Image Wedge(string name, RectTransform parent, Color color, float share, bool clockwise)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = rounded;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = clockwise;
            image.fillAmount = share;
            image.color = color;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(DiscSize, DiscSize);
            return image;
        }

        private void Cloud(RectTransform parent, Vector2 at)
        {
            float k = DiscSize / 180f;
            var puff = Panel("Cloud", parent, CloudWhite, 5.5f * k);
            puff.rectTransform.sizeDelta = new Vector2(30f, 11f) * k;
            puff.rectTransform.anchoredPosition = at;
            var top = Panel("Puff", puff.rectTransform, CloudWhite, 6.5f * k);
            top.rectTransform.sizeDelta = new Vector2(32f, 13f) * k;
            top.rectTransform.anchoredPosition = new Vector2(9f, 5f) * k;
        }

        // Share of the working day gone: 0 before leaving home, 1 at closing time, a little more while the last
        // delivery runs after closing.
        private float WatchDayShare()
        {
            if (!session.HasDayStarted) return 0f;
            if (session.DayLengthSeconds > 0d) dayLength = (float)session.DayLengthSeconds;
            float share = dayLength > 0f ? (float)(session.DayElapsedSeconds / dayLength) : 1f;
            return session.IsSettled ? 1f + overtimeTurn : Mathf.Clamp(share, 0f, 1f + overtimeTurn);
        }

        // Also the pause receipt's name for the time of day.
        internal static string WatchPhaseName(float share, bool started)
            => !started ? "출발 전" : share < 0.25f ? "아침" : share < 0.5f ? "점심" : share < 0.75f ? "오후" : share < 1f ? "저녁" : "영업 종료";

        private void RefreshWatch(float held)
        {
            if (watch == null || !showWatch) return;
            float share = WatchDayShare();
            ShowWatchTime(share, session.Progress != null ? session.Progress.Day : 1, WatchPhaseName(share, session.HasDayStarted));
            watchPhaseGroup.alpha = Mathf.Clamp01(held * 1.4f - 0.3f);
        }

        // The disc's turn for a share of the day: the day/night edge goes from the right horizon to the left one.
        private void ShowWatchTime(float share, int day, string phase)
        {
            watchDisc.localRotation = Quaternion.Euler(0f, 0f, 180f * share - 90f);
            if (day != shownDay) { shownDay = day; watchDate.text = $"{day}일차"; }
            if (phase != shownPhase) { shownPhase = phase; watchPhase.text = phase; }
        }

        private void KickWatch(int axis, float amount) => watchVelocity[axis] += amount * watchKickShare;

        // Called from Move with the phone's inputs, so both hands follow the same camera, steps, air time and breath.
        private void MoveWatch(float dt, float sway, float nod, float hold, float stride, float rising, bool hidden, float shake, float held)
        {
            if (watch == null || !showWatch) return;
            watchTarget[0] = -sway * turnShift;
            watchTarget[1] = (hidden ? -hiddenDrop : 0f) - rising * airLag + Mathf.Abs(Mathf.Sin(stepPhase + 0.9f)) * -bobHeight * stride
                + Mathf.Sin(breathPhase - 0.6f) * breathLift * held + nod * pitchShift + hold;
            watchTarget[2] = rising * airTilt + Mathf.Sin(breathPhase - 1.4f) * breathTilt * held - nod * pitchTip;
            watchTarget[3] = sway * turnYaw;
            // The other hand: its stride roll swings the other way.
            watchTarget[4] = -sway * turnRoll + Mathf.Sin(stepPhase * 0.5f + 0.8f) * bobRoll * stride
                + Mathf.Sin(breathPhase * 0.5f + 0.4f) * breathTilt * 0.5f * held;
            Step(watchPose, watchVelocity, watchTarget, watchStiffness, watchDamping, dt);

            // From the left hand on screen up to its raised pose for Tab, or only its top for the map, where the
            // turned phone would cover a fully raised watch (RiderPhone.Hands.cs).
            var raisedPosition = Vector2.LerpUnclamped(watchOpenPosition, watchRestPosition, mapShare);
            var raisedTilt = Vector3.LerpUnclamped(watchOpenTilt, watchRestTilt, mapShare);
            var basePosition = Vector2.LerpUnclamped(WatchHandPosition, raisedPosition, outAmount);
            var baseTilt = Vector3.LerpUnclamped(WatchHandTilt, raisedTilt, outAmount);
            float o = outAmount;
            Vector3 jitter = shake > 0f ? new Vector3(Random.Range(-1f, 1f), Random.Range(-0.7f, 0.7f), 0f) * crashShake * 0.8f * shake : Vector3.zero;
            watch.anchoredPosition3D = new Vector3(basePosition.x + watchPose[0] * o, basePosition.y + watchPose[1] * o, 0f) + jitter * o;
            watch.localRotation = Quaternion.Euler(baseTilt.x + watchPose[2] * o, baseTilt.y + watchPose[3] * o, baseTilt.z + watchPose[4] * o);
            watch.localScale = Vector3.one * Mathf.LerpUnclamped(handScale, Mathf.LerpUnclamped(watchOpenScale, 1f, mapShare), outAmount);

            // The chain keeps hanging down while the watch rolls, and swings back when it is jerked sideways.
            float chainGoal = Mathf.Clamp(-watchVelocity[0] * 0.04f - (baseTilt.z + watchPose[4]), -40f, 40f);
            chainVelocity += (-chainStiffness * (chainAngle - chainGoal) - chainDamping * chainVelocity) * dt;
            chainAngle += chainVelocity * dt;
            watchChain.localRotation = Quaternion.Euler(0f, 0f, chainAngle);
        }
    }
}
