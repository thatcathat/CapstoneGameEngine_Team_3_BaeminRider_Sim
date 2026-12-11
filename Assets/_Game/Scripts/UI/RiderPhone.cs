using UnityEngine;
using UnityEngine.Rendering.Universal;
using TMPro;

namespace DeliveryRider
{
    // The rider's phone (UI design 2026-11-29, web mock UiMock "3D 폰"): a 3D phone held at the bottom right that
    // shows only its top while down: the money in its status bar, then the arrow to the current target, where from
    // and to, the distance and the time limit. It replaces the objective card (top left) and the wallet card (top
    // right). The sundial at the top left tells the time of day and the compass bar at the top middle the way
    // (CompassBar.cs, user decision 2026-12-04). Its own overlay camera with a narrow lens draws it, so its perspective matches
    // the mock and the world camera's post-processing and fog never touch it. Springs make it lag behind camera turns,
    // bob with speed, dip on a jump, thump on landing and jolt on a crash (RiderPhone.Motion.cs); notifications are
    // flat cards floating above it in its own plane (RiderPhone.Notes.cs). The UI is built at runtime
    // (RiderPhone.Build.cs) and needs no scene objects beyond this component (Delivery Rider/Apply Rider Phone).
    public sealed partial class RiderPhone : MonoBehaviour
    {
        [SerializeField] private DeliverySession session;
        [SerializeField] private RiderMotor rider;
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private Sprite rounded;
        [Header("Placement (test values, 1920 x 1080 reference pixels)")]
        [Tooltip("Lens of the phone's own camera. About 25 degrees matches the web mock's perspective.")]
        [SerializeField, Range(10f, 60f)] private float lensAngle = 25f;
        [Tooltip("The bottom right corner spot (only the phone's top showing): where it comes from when the rider's right hand is off the screen. Normally it rests in the hand (RiderPhone.Hands.cs).")]
        [SerializeField] private Vector2 restPosition = new Vector2(-350f, -280f);
        [Tooltip("Resting tilt: x tips the top toward the player (negative), y turns it sideways (positive = right side forward), z rolls it (negative = clockwise). Defaults are the user's own tuning (2026-11-29).")]
        [SerializeField] private Vector3 restTilt = new Vector3(5f, 45f, 0f);
        [Tooltip("How far the phone drops out of view while the game is paused or the day is settled.")]
        [SerializeField, Min(0f)] private float hiddenDrop = 420f;
        [Tooltip("Corner radius of the phone body in reference pixels.")]
        [SerializeField, Range(10f, 120f)] private float bodyCornerRadius = 62f;

        private const string AppName = "라이더콜";
        private Camera phoneCamera;
        private Camera worldCamera;
        private bool phoneAudioOpen;
        private bool phoneAudioDirty;
        private bool PhoneIsExpanded => session != null && session.HasPhone && !session.IsPaused && !session.IsSettled
            && (session.IsCallOpen || session.IsOrderViewOpen || OnMap);

        private void Awake()
        {
            if (session == null) session = FindFirstObjectByType<DeliverySession>();
            if (rider == null) rider = FindFirstObjectByType<RiderMotor>();
            Build();
            BuildSituationHud();
            BuildEscapeHud();
            ResetMotion();
            // The phone in the rider's hand is made only in play: in edit mode it would sit on the scene's rider
            // (RiderPhone.Hands.cs).
            if (Application.isPlaying) BuildHeld();
        }

        private void Start() => AttachToWorldCamera();

        private void QueuePhoneAudioRefresh() => phoneAudioDirty = true;

        private void RefreshPhoneAudio()
        {
            bool open = PhoneIsExpanded;
            if (open == phoneAudioOpen) return;
            phoneAudioOpen = open;
            if (!SceneController.IsLoading)
                AudioManager.Instance?.PlaySFX(open ? "phone_open" : "phone_close");
        }

        private void OnEnable()
        {
            phoneAudioOpen = PhoneIsExpanded;
            phoneAudioDirty = false;
            if (session != null) session.Changed += QueuePhoneAudioRefresh;
            InvalidatePhoneText();
            if (situationCanvas != null) situationCanvas.enabled = true;
            if (comicCanvas != null) comicCanvas.enabled = true;
            if (escapeHudCanvas != null) escapeHudCanvas.enabled = true;
            SubscribeAlerts();
            if (rider == null) return;
            rider.Jumped += OnJumped;
            rider.ReactionChanged += OnReactionChanged;
            rider.ContactImpact += OnContactImpact;
        }

        private void OnDisable()
        {
            if (session != null) session.Changed -= QueuePhoneAudioRefresh;
            phoneAudioOpen = false;
            phoneAudioDirty = false;
            UnsubscribeAlerts();
            if (situationCanvas != null) situationCanvas.enabled = false;
            if (comicCanvas != null) comicCanvas.enabled = false;
            if (escapeHudCanvas != null) escapeHudCanvas.enabled = false;
            if (rider == null) return;
            rider.Jumped -= OnJumped;
            rider.ReactionChanged -= OnReactionChanged;
            rider.ContactImpact -= OnContactImpact;
        }

        // The phone draws after the world and its HUD: an overlay camera in the world camera's stack.
        private void AttachToWorldCamera()
        {
            worldCamera = Camera.main;
            if (worldCamera == null || phoneCamera == null) return;
            var stack = worldCamera.GetUniversalAdditionalCameraData().cameraStack;
            if (!stack.Contains(phoneCamera)) stack.Add(phoneCamera);
            // Clicks go to the phone before the HUD canvas behind it.
            phoneCamera.depth = worldCamera.depth + 1f;
        }

        private void OnDestroy()
        {
            DestroyHeld();
            DestroyTailSprite();
            DestroyStarSprites();
            DestroyCartoonNoteAssets();
            if (worldCamera != null && phoneCamera != null)
                worldCamera.GetUniversalAdditionalCameraData().cameraStack.Remove(phoneCamera);
        }

        private void LateUpdate()
        {
            if (session == null || screenRoot == null) return;
            // Opening a different phone view can close the old one first; use the frame's final state.
            if (phoneAudioDirty)
            {
                phoneAudioDirty = false;
                RefreshPhoneAudio();
            }
            // Unscaled: the call screen stops game time, and the phone should still settle while it is open.
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            RefreshEscapeHud(dt);
            bool missing = SuppressMissingPhone();
            if (missing) InvalidatePhoneText();
            if (!missing)
            {
                RefreshScreen();
                RefreshMapScreen();
                RefreshCalls();
                RefreshOrder();
                RefreshNotes(dt);
                RefreshSituationHud(dt);
                Move(dt);
            }
            bool covered = session.IsPaused || session.IsSettled || session.IsMapOpen || session.IsCallOpen || session.IsOrderViewOpen;
            RefreshComicEffects(dt, covered);
            RefreshStarAward(dt, covered);
        }
    }
}
