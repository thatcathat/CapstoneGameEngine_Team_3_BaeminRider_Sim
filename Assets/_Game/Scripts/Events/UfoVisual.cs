using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class UfoVisual : MonoBehaviour
    {
        [SerializeField] private Transform saucer, ring, beam, footprint;
        [SerializeField] private Renderer beamRenderer, footprintRenderer;
        [SerializeField] private AudioSource pullAudio;
        private MaterialPropertyBlock properties;
        private float pullAmount;
        private bool audioPaused;
        private static readonly int Strength = Shader.PropertyToID("_Strength");
        private static readonly int Capture = Shader.PropertyToID("_Capture");
        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            var audio = Resources.Load<GameAudioSettings>(AudioManager.SettingsResource);
            if (pullAudio != null)
            {
                pullAudio.loop = true;
                if (audio != null) pullAudio.outputAudioMixerGroup = audio.SfxOutput;
            }
            PrepareEffects();
        }
        private void OnDisable()
        {
            pullAmount = 0f; audioPaused = false;
            if (pullAudio != null) pullAudio.Stop();
            ResetEffects();
        }
        private void LateUpdate()
        {
            ShowEffects();
            PlayPull();
        }
        private void PlayPull()
        {
            if (pullAudio == null) return;
            var audio = AudioManager.Instance;
            if (audio == null || !audio.TryGetSfxSettings("ufo_pull", out var sound))
            {
                pullAudio.Stop(); audioPaused = false;
                return;
            }
            if (pullAudio.clip != sound.Clip)
            {
                pullAudio.Stop(); pullAudio.clip = sound.Clip; audioPaused = false;
            }
            pullAudio.outputAudioMixerGroup = audio.Settings.SfxOutput;
            pullAudio.minDistance = sound.MinDistance;
            pullAudio.maxDistance = sound.MaxDistance;
            pullAudio.mute = audio.IsMuted;
            pullAudio.volume = sound.Volume * pullAmount * audio.SfxSourceVolume;
            pullAudio.pitch = Mathf.Clamp(sound.Pitch * Mathf.Lerp(0.7f, 1.8f, pullAmount), 0.01f, 3f);
            if (pullAmount <= 0.001f) { pullAudio.Stop(); audioPaused = false; return; }
            if (Time.timeScale <= 0f)
            {
                if (!audioPaused) { pullAudio.Pause(); audioPaused = true; }
                return;
            }
            if (audioPaused) { pullAudio.UnPause(); audioPaused = false; }
            if (!pullAudio.isPlaying) pullAudio.Play();
        }
        public void Pose(Vector3 ship, Vector3 floor, float radius, float light, float capture, Vector3 audioPosition)
        {
            saucer.position = ship + Vector3.up * (Mathf.Sin(Time.time * 2.5f) * 0.18f);
            saucer.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.7f) * 3f, 0f, Mathf.Sin(Time.time * 2.1f) * 3f);
            ring.localRotation = Quaternion.Euler(0f, Time.time * 55f, 0f);
            beam.position = floor;
            beam.localScale = new Vector3(radius, Mathf.Max(0.1f, ship.y - floor.y), radius);
            footprint.position = floor + Vector3.up * 0.02f;
            footprint.localScale = new Vector3(radius, 1f, radius);
            if (properties == null) properties = new MaterialPropertyBlock();
            pullAmount = Mathf.Clamp01(capture);
            if (pullAudio != null) pullAudio.transform.position = audioPosition + Vector3.up * 0.6f;
            properties.SetFloat(Strength, light * (1f + pullAmount * 0.7f));
            // With the rings the beam keeps its mint colour instead of washing out to white.
            properties.SetFloat(Capture, pullAmount * (fx != null ? 0.4f : 1f));
            beamRenderer.SetPropertyBlock(properties); footprintRenderer.SetPropertyBlock(properties);
            Follow(floor, radius);
        }
    }
}
