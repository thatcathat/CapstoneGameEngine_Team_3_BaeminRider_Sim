using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Screen effects for what happens to the rider (mock-up: Tools/IncidentViewer/screenfx.html, approved 12/11 with soft
    // rims at 40%): soft coloured rims, speed lines, a short stop in time, a little colour loss and camera tilt. It only
    // reads the game and adds no words; the middle of the screen stays clear. Added to every rider when a scene loads,
    // so no scene or prefab has to change. The situations are in ScreenFx.Scenes.cs.
    [DisallowMultipleComponent, DefaultExecutionOrder(200)]
    public sealed partial class ScreenFx : MonoBehaviour
    {
        // The approved strength. Rims, lines, colour and camera movement all follow it.
        private const float Strength = 0.4f, RimDepth = 0.35f + 0.65f * Strength;
        private const float StopScale = 0.05f, StopGap = 0.6f;
        private static readonly Color Red = new Color32(226, 69, 47, 255), Brick = new Color32(158, 62, 19, 255),
            Amber = new Color32(255, 159, 46, 255), Navy = new Color32(44, 74, 120, 255), Blue = new Color32(63, 123, 224, 255),
            Gold = new Color32(255, 201, 51, 255), Plum = new Color32(90, 58, 110, 255), Night = new Color32(22, 34, 58, 255);
        private static readonly Color[] Scraps = { CartoonUiStyle.Mint, CartoonUiStyle.Yellow, CartoonUiStyle.Paper, CartoonUiStyle.Coral };
        private static readonly Color[] GoldScraps = { Gold, CartoonUiStyle.Yellow, CartoonUiStyle.Paper, CartoonUiStyle.Mint };

        // The phone's delivery clock reads these: how much bigger its plate is now, and its sideways shake.
        public static float ClockBump { get; private set; }
        public static float ClockShake { get; private set; }

        private RiderMotor motor;
        private DeliverySession session;
        private PoliceCrackdownEvent police;
        private WastedScreen wasted;
        private ThirdPersonCamera follow;
        private Camera view;
        private Canvas canvas;
        private ScreenFxGraphic art;
        private Volume volume;
        private ColorAdjustments colour;
        // Seconds of play, running on through the short stops and standing still while the street is covered.
        private float now;
        private float saturation, brightness, contrast, roll, zoom, drop;
        private float stopLeft, stopScale, nextStopAt;
        private bool holdingTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallOnLoad()
        {
            ClockBump = ClockShake = 0f;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToRiders();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToRiders();

        private static void AddToRiders()
        {
            foreach (var rider in FindObjectsByType<RiderMotor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!rider.TryGetComponent<ScreenFx>(out _)) rider.gameObject.AddComponent<ScreenFx>();
        }

        private void Awake() => motor = GetComponent<RiderMotor>();

        private void Start()
        {
            session = FindFirstObjectByType<DeliverySession>();
            police = FindFirstObjectByType<PoliceCrackdownEvent>(FindObjectsInactive.Include);
            wasted = FindFirstObjectByType<WastedScreen>(FindObjectsInactive.Include);
            follow = FindFirstObjectByType<ThirdPersonCamera>();
            view = follow != null ? follow.GetComponent<Camera>() : null;
            if (session != null) completed = session.CompletedCount;
        }

        private void OnEnable()
        {
            motor.ReactionImpulse += OnLaunch;
            motor.ContactImpact += OnContact;
            motor.HazardHit += OnAccident;
            motor.Mishap += OnAccident;
            motor.PersonBumped += OnBump;
        }

        private void OnDisable()
        {
            motor.ReactionImpulse -= OnLaunch;
            motor.ContactImpact -= OnContact;
            motor.HazardHit -= OnAccident;
            motor.Mishap -= OnAccident;
            motor.PersonBumped -= OnBump;
            Hide();
        }

        private void OnDestroy()
        {
            if (canvas != null) Destroy(canvas.gameObject);
            if (volume != null) { Destroy(volume.sharedProfile); Destroy(volume.gameObject); }
        }

        private bool Covered => session.IsPaused || session.IsSettled || session.IsMapOpen || session.IsCallOpen
            || SceneController.IsLoading || wasted != null && wasted.IsShowing;

        private void LateUpdate()
        {
            if (session == null || view == null || !view.isActiveAndEnabled) { if (canvas != null) Hide(); return; }
            if (Covered) { Hide(); return; }
            if (canvas == null) Build();
            canvas.enabled = true;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            now += dt;
            TickStop(dt);
            saturation = brightness = zoom = 1f;
            contrast = roll = drop = 0f;
            ClockBump = ClockShake = 0f;
            art.Clear();
            DrawScenes();
            art.Apply();
            bool coloured = !Mathf.Approximately(saturation, 1f) || !Mathf.Approximately(brightness, 1f) || contrast > 0f;
            volume.enabled = coloured;
            if (coloured)
            {
                colour.saturation.value = Mathf.Clamp((saturation - 1f) * 100f, -100f, 100f);
                colour.postExposure.value = Mathf.Log(Mathf.Max(0.1f, brightness), 2f);
                colour.contrast.value = contrast;
            }
            // The player's camera shake setting also covers this tilt and zoom.
            float move = Strength * GameSettings.ShakeScale;
            follow.SetFeel(roll * move, 1f + (zoom - 1f) * move, drop * move);
        }

        private void Hide()
        {
            ReleaseTime();
            ClockBump = ClockShake = 0f;
            if (canvas != null) canvas.enabled = false;
            if (volume != null) volume.enabled = false;
            if (follow != null) follow.SetFeel(0f, 1f, 0f);
        }

        // A very short slow-down in real seconds. Only when time runs normally; given back only if nobody (pause, call,
        // settlement, WASTED) changed it meanwhile.
        private void HoldTime(float seconds, float scale = StopScale)
        {
            if (now < nextStopAt || !Mathf.Approximately(Time.timeScale, 1f)) return;
            nextStopAt = now + seconds + StopGap;
            stopLeft = seconds;
            Time.timeScale = stopScale = scale;
            holdingTime = true;
        }

        private void TickStop(float dt)
        {
            if (!holdingTime) return;
            if (!Mathf.Approximately(Time.timeScale, stopScale)) { holdingTime = false; return; }
            stopLeft -= dt;
            if (stopLeft <= 0f) ReleaseTime();
        }

        private void ReleaseTime()
        {
            if (holdingTime && Mathf.Approximately(Time.timeScale, stopScale)) Time.timeScale = 1f;
            holdingTime = false;
        }

        private void Rim(Color tint, float depth, float alpha, Vector2 toward = default, bool oneSide = false)
            => art.Rim(tint, depth * RimDepth, Mathf.Min(1f, alpha * Strength), toward, oneSide);

        // A world point on the canvas (from its middle); false behind the camera.
        private bool Project(Vector3 world, out Vector2 point)
        {
            var at = view.WorldToViewportPoint(CurvedWorld.Bend(world));
            point = new Vector2((at.x - 0.5f) * art.Width, (at.y - 0.5f) * 1080f);
            return at.z > view.nearClipPlane;
        }

        // A world direction as a screen direction: ahead of the camera is up.
        private Vector2 OnScreen(Vector3 direction)
        {
            if (view == null) return Vector2.zero;
            var ahead = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
            return new Vector2(Vector3.Dot(direction, view.transform.right), Vector3.Dot(direction, ahead)).normalized;
        }

        private static float Fade(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
        private static float Ease(float age, float speed) => Mathf.Exp(-age * speed);

        private void Build()
        {
            var root = new GameObject("ScreenFx", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Under every HUD, so cards and clocks stay readable.
            canvas.sortingOrder = -5;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            art = new GameObject("Art", typeof(RectTransform)).AddComponent<ScreenFxGraphic>();
            art.rectTransform.SetParent(root.transform, false);
            art.rectTransform.anchorMin = Vector2.zero;
            art.rectTransform.anchorMax = Vector2.one;
            art.rectTransform.offsetMin = art.rectTransform.offsetMax = Vector2.zero;
            art.raycastTarget = false;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            colour = profile.Add<ColorAdjustments>();
            colour.saturation.Override(0f);
            colour.postExposure.Override(0f);
            colour.contrast.Override(0f);
            var holder = new GameObject("ScreenFxColour");
            SceneManager.MoveGameObjectToScene(holder, gameObject.scene);
            volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.sharedProfile = profile;
            volume.enabled = false;
        }
    }
}
