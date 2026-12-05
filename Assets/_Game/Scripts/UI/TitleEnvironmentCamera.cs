using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Live cameras in the title's actual neighborhood geometry. No recorded background or gameplay session is used.
    public sealed class TitleEnvironmentCamera : MonoBehaviour
    {
        [Serializable]
        public struct Shot
        {
            public string label;
            public Vector3 fromPosition, toPosition, fromTarget, toTarget;
            public float fieldOfView;
        }

        private const string MotionKey = "settings.titleBackgroundMotion";
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Camera incomingCamera;
        [SerializeField] private RawImage transitionImage;
        [SerializeField] private Vector2 shotSeconds = new Vector2(13f, 17f);
        [SerializeField, Min(0.1f)] private float transitionSeconds = 1.4f;
        [SerializeField] private Shot[] shots = Array.Empty<Shot>();
        private RenderTexture transitionTexture;
        private int current = -1, next = -1;
        private float elapsed, duration, nextDuration, blendElapsed;
        private bool blending;
        public bool MotionEnabled { get; private set; } = true;
        public string CurrentLabel => current >= 0 && current < shots.Length ? shots[current].label : "사거리의 아침";
        public event Action<string> ShotChanged;

        private void Awake() => MotionEnabled = PlayerPrefs.GetInt(MotionKey, 1) != 0;
        private void Start()
        {
            if (viewCamera == null || shots.Length == 0) { enabled = false; return; }
            current = UnityEngine.Random.Range(0, shots.Length);
            duration = NextDuration(); elapsed = 0f;
            ApplyPose(viewCamera, current, elapsed, duration);
            ShotChanged?.Invoke(CurrentLabel);
        }

        private void LateUpdate()
        {
            if (!MotionEnabled || current < 0 || viewCamera == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (!blending)
            {
                elapsed += dt;
                ApplyPose(viewCamera, current, elapsed, duration);
                if (elapsed >= duration && shots.Length > 1) BeginTransition();
                return;
            }
            blendElapsed += dt;
            ApplyPose(incomingCamera, next, blendElapsed, nextDuration);
            transitionImage.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, blendElapsed / transitionSeconds));
            if (blendElapsed >= transitionSeconds) CompleteTransition();
        }

        public void SetMotion(bool value)
        {
            MotionEnabled = value;
            PlayerPrefs.SetInt(MotionKey, value ? 1 : 0); PlayerPrefs.Save();
            if (!value) CancelTransition();
        }

        private float NextDuration() => UnityEngine.Random.Range(Mathf.Max(3f, shotSeconds.x), Mathf.Max(shotSeconds.x, shotSeconds.y));

        private void BeginTransition()
        {
            if (incomingCamera == null || transitionImage == null) return;
            next = UnityEngine.Random.Range(0, shots.Length - 1);
            if (next >= current) next++;
            nextDuration = NextDuration(); blendElapsed = 0f;
            EnsureTexture();
            incomingCamera.targetTexture = transitionTexture;
            ApplyPose(incomingCamera, next, 0f, nextDuration);
            incomingCamera.enabled = true;
            transitionImage.texture = transitionTexture; transitionImage.color = new Color(1f, 1f, 1f, 0f);
            transitionImage.enabled = true; blending = true;
        }

        private void CompleteTransition()
        {
            current = next; duration = nextDuration; elapsed = blendElapsed;
            ApplyPose(viewCamera, current, elapsed, duration);
            CancelTransition(); ShotChanged?.Invoke(CurrentLabel);
        }

        private void CancelTransition()
        {
            blending = false;
            if (incomingCamera != null) { incomingCamera.enabled = false; incomingCamera.targetTexture = null; }
            if (transitionImage != null) transitionImage.enabled = false;
        }

        private void EnsureTexture()
        {
            float scale = Mathf.Min(1f, 1920f / Mathf.Max(1, Screen.width));
            int width = Mathf.Max(16, Mathf.RoundToInt(Screen.width * scale));
            int height = Mathf.Max(16, Mathf.RoundToInt(Screen.height * scale));
            if (transitionTexture != null && transitionTexture.width == width && transitionTexture.height == height) return;
            if (transitionTexture != null) { transitionTexture.Release(); Destroy(transitionTexture); }
            transitionTexture = new RenderTexture(width, height, 24) { name = "TitleNeighborhoodTransition", useMipMap = false };
            transitionTexture.Create();
        }

        private void ApplyPose(Camera camera, int index, float time, float seconds)
        {
            var shot = shots[index];
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / Mathf.Max(0.1f, seconds)));
            camera.transform.position = Vector3.Lerp(shot.fromPosition, shot.toPosition, t);
            var target = Vector3.Lerp(shot.fromTarget, shot.toTarget, t);
            camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position, Vector3.up);
            camera.fieldOfView = shot.fieldOfView;
        }

        private void OnDisable() => CancelTransition();
        private void OnDestroy()
        {
            if (transitionTexture == null) return;
            transitionTexture.Release(); Destroy(transitionTexture);
        }
    }
}
