using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // 48 selfie tourists: tourists pose in the road with a selfie stick; the phone faces them and the road behind them.
    // A rider passing in front of the flash is dazzled: the screen goes white for a moment and the rider slows. They
    // keep shooting while the rider stays in front. Pass behind them, or punch them (the stick flies off, shoot over).
    public sealed class CrowdSelfie : CrowdHazard
    {
        private enum Phase { Ready, Pose, Shooting, Spent }
        [SerializeField] private CrowdFigure[] tourists = System.Array.Empty<CrowdFigure>();
        [Tooltip("Stick with the phone, child of the first tourist; hidden once knocked away.")]
        [SerializeField] private GameObject stick;
        [Tooltip("The phone's flash; it fires along its local +Z.")]
        [SerializeField] private Transform flashPoint;
        [SerializeField] private GameObject flashBulb;
        [Tooltip("Sorting order of the white full-screen overlay (made at the first flash).")]
        [SerializeField] private int flashSortingOrder = 400;
        [Header("Test values")]
        [SerializeField, Min(1f)] private float flashRange = 9f;
        [SerializeField, Range(5f, 90f)] private float flashHalfAngle = 55f;
        [SerializeField, Min(0.05f)] private float poseSeconds = 0.5f;
        [SerializeField, Min(0.1f)] private float flashInterval = 1.4f;
        [SerializeField, Min(1)] private int flashesPerVisit = 3;
        [SerializeField, Min(0.1f)] private float whiteSeconds = 0.9f;
        [SerializeField, Range(0f, 1f)] private float dazzleSpeedScale = 0.4f;
        [SerializeField, Min(0.05f)] private float dazzleSeconds = 1.2f;
        [SerializeField] private string poseSound = "cat_ready", flashSound = "pigeon_swoop";
        private Phase phase;
        private float phaseAt, nextFlashAt, whiteUntil, bulbUntil;
        private int flashes;
        // Made at the first flash, after the phone UI gate has gathered the scene's canvases, so the gate never adds a
        // CanvasGroup to it and a lost phone does not hide the flash. Fades by the image's own alpha.
        private Image white;
        private GameObject overlay;
        private Vector3[] spots;
        private Quaternion[] facings;

        protected override bool Setup()
        {
            if (tourists.Length == 0 || flashPoint == null) return false;
            // Built facing the kerb on the candidate's +X side; mirror for the other kerb.
            if (spot.side < 0) transform.rotation = spot.rotation * Quaternion.Euler(0f, 180f, 0f);
            spots = new Vector3[tourists.Length];
            facings = new Quaternion[tourists.Length];
            for (int i = 0; i < tourists.Length; i++)
            {
                spots[i] = CrowdKit.Ground(ground, tourists[i].transform.position);
                facings[i] = tourists[i].transform.rotation;
                tourists[i].Show(spots[i], facings[i]);
                tourists[i].Punched += OnPunched;
            }
            ShowWhite(false);
            if (flashBulb != null) flashBulb.SetActive(false);
            return true;
        }

        private void OnDestroy() { foreach (var t in tourists) if (t != null) t.Punched -= OnPunched; }
        // Only clear it here: switching a child object while this one is being switched off is not allowed.
        private void OnDisable()
        {
            whiteUntil = 0f;
            if (white != null) white.color = new Color(1f, 1f, 1f, 0f);
        }

        private void Update()
        {
            if (overlay == null || !overlay.activeSelf) return;
            float left = whiteUntil - Time.time;
            if (left <= 0f) { ShowWhite(false); return; }
            white.color = new Color(1f, 1f, 1f, Mathf.Clamp01(left / whiteSeconds));
        }

        private void FixedUpdate()
        {
            if (!Live) return;
            float now = Time.time, age = now - phaseAt;
            if (flashBulb != null && flashBulb.activeSelf && now >= bulbUntil) flashBulb.SetActive(false);
            for (int i = 0; i < tourists.Length; i++)
            {
                var t = tourists[i];
                if (!t.Standing) continue;
                if (CrowdKit.FlatDistance(t.Feet, spots[i]) > 0.2f) { t.StepToward(spots[i], 1.5f, ground); continue; }
                t.MoveTo(spots[i], facings[i]);
                bool posing = phase == Phase.Pose || phase == Phase.Shooting;
                t.Pose(posing ? 0.05f : Mathf.Abs(Mathf.Sin(now * 1.5f + i)) * 0.02f, posing ? -8f : 0f);
            }
            switch (phase)
            {
                case Phase.Ready:
                    if (MayStart && StickUp() && InFlash()) { Enter(Phase.Pose, now); Sound(poseSound, flashPoint.position); }
                    break;
                case Phase.Pose:
                    if (!StickUp()) { Enter(Phase.Spent, now); break; }
                    if (age >= poseSeconds) { flashes = 0; nextFlashAt = now; Enter(Phase.Shooting, now); }
                    break;
                case Phase.Shooting:
                    if (!StickUp() || flashes >= flashesPerVisit) { Enter(Phase.Spent, now); break; }
                    if (now >= nextFlashAt && InFlash()) Flash(now);
                    else if (now >= nextFlashAt + flashInterval) Enter(Phase.Spent, now);
                    break;
                case Phase.Spent:
                    if (TryRearm(flashPoint.position))
                    {
                        if (stick != null) stick.SetActive(true);
                        Enter(Phase.Ready, now);
                    }
                    break;
            }
        }

        private bool StickUp() => stick == null || stick.activeInHierarchy;

        private bool InFlash()
        {
            var to = RiderPosition - flashPoint.position;
            var flat = CrowdKit.Flat(to);
            if (flat.magnitude > flashRange || Mathf.Abs(to.y) > 3f) return false;
            return Vector3.Angle(CrowdKit.Flat(flashPoint.forward), flat) <= flashHalfAngle;
        }

        private void Flash(float now)
        {
            flashes++;
            nextFlashAt = now + flashInterval;
            if (flashBulb != null) flashBulb.SetActive(true);
            bulbUntil = now + 0.15f;
            Sound(flashSound, flashPoint.position);
            if (rider.IsRecovering) return;
            whiteUntil = Time.time + whiteSeconds;
            ShowWhite(true);
            rider.SetVarietySpeed(this, dazzleSpeedScale, dazzleSeconds);
            rider.TryVarietyHit(this);
            Note("flash");
        }

        // Knocked tourists drop the stick: no more photos until the rider has gone and come back.
        private void OnPunched(CrowdFigure who, Vector3 direction)
        {
            if (stick != null) stick.SetActive(false);
            if (phase != Phase.Spent) Enter(Phase.Spent, Time.time);
        }

        private void ShowWhite(bool on)
        {
            if (white == null && !on) return;
            if (white == null) white = MakeWhite();
            white.color = new Color(1f, 1f, 1f, on ? 1f : 0f);
            if (overlay.activeSelf != on) overlay.SetActive(on);
        }

        private Image MakeWhite()
        {
            overlay = new GameObject("SelfieFlash", typeof(Canvas));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = flashSortingOrder;
            var fill = new GameObject("White", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fill.transform.SetParent(overlay.transform, false);
            var rect = (RectTransform)fill.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = fill.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private void Enter(Phase value, float now)
        {
            if (value == Phase.Spent && phase != Phase.Spent) Spend();
            phase = value;
            phaseAt = now;
        }
    }
}
