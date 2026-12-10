using System;
using UnityEngine;
using UnityEngine.Audio;

namespace DeliveryRider
{
    [CreateAssetMenu(menuName = "Delivery Rider/Audio Settings")]
    public sealed class GameAudioSettings : ScriptableObject
    {
        [Serializable]
        public sealed class Sound
        {
            [SerializeField] private string id;
            [SerializeField] private AudioClip clip;
            [SerializeField, Range(0, 1)] private float volume = 1;
            [SerializeField, Range(0.1f, 3)] private float pitch = 1;
            [SerializeField, Min(0.01f)] private float minDistance = 2;
            [SerializeField, Min(0.01f)] private float maxDistance = 35;
            [SerializeField, Min(0)] private float minimumInterval;
            [SerializeField] private bool persistAcrossScenes;
            public bool PersistAcrossScenes => persistAcrossScenes;
            public float MinimumInterval => Mathf.Max(0, minimumInterval);
            public string Id => id;
            public AudioClip Clip => clip;
            public float Volume => Mathf.Clamp01(volume);
            public float Pitch => Mathf.Clamp(pitch, 0.1f, 3);
            public float MinDistance => Mathf.Max(0.01f, minDistance);
            public float MaxDistance => Mathf.Max(MinDistance, maxDistance);
        }

        [SerializeField, Min(1)] private int sfxChannels = 20;
        [SerializeField, Min(1)] private int maxPendingSfx = 64;
        [SerializeField, Min(0)] private float crossfadeSeconds = 1;
        [SerializeField, Range(0, 1)] private float bgmVolume = 0.5f;
        [SerializeField, Range(0, 1)] private float sfxVolume = 1;
        [SerializeField] private AudioMixerGroup bgmOutput;
        [SerializeField] private AudioMixerGroup sfxOutput;
        [SerializeField] private Sound[] bgm = Array.Empty<Sound>();
        [SerializeField] private Sound[] sfx = Array.Empty<Sound>();
        public int SfxChannels => Mathf.Clamp(sfxChannels, 1, 128);
        public int MaxPendingSfx => Mathf.Clamp(maxPendingSfx, 1, 1024);
        public float CrossfadeSeconds => Mathf.Max(0, crossfadeSeconds);
        public float BgmVolume => Mathf.Clamp01(bgmVolume);
        public float SfxVolume => Mathf.Clamp01(sfxVolume);
        public AudioMixerGroup BgmOutput => bgmOutput;
        public AudioMixerGroup SfxOutput => sfxOutput;
        public Sound[] Bgm => bgm;
        public Sound[] Sfx => sfx;
    }
}
