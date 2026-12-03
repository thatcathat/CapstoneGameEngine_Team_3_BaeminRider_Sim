using UnityEngine;
using UnityEngine.Audio;

namespace DeliveryRider
{
    // Player settings from the pause receipt's back (user decision 2026-11-30): mouse sensitivity, shake strength,
    // screen mode and sound volume. Kept in PlayerPrefs, so they last between runs; the volume (and a screen mode the
    // player has chosen) is put back when the game starts. The camera and the rider phone read the scales every frame.
    public static class GameSettings
    {
        private const string LookKey = "settings.lookPercent", ShakeKey = "settings.shakePercent";
        private const string FullscreenKey = "settings.fullscreen", VolumeKey = "settings.volumePercent";
        private const string VolumeScaleVersionKey = "settings.volumeScaleVersion";
        public const string MixerResource = "GameAudioMixer", MasterVolumeParameter = "MasterVolume";
        private static AudioMixer mixer;
        private static bool loaded, fullscreen = true;
        private static int look = 100, shake = 100, volume = 50;

        // Camera turn speed, 25 to 200 percent of the tuned sensitivity.
        public static int LookPercent
        {
            get { Load(); return look; }
            set { Load(); look = Mathf.Clamp(value, 25, 200); PlayerPrefs.SetInt(LookKey, look); PlayerPrefs.Save(); }
        }

        // Camera shake and the phone's and watch's jolts on jumps, landings and crashes; 0 turns them off.
        public static int ShakePercent
        {
            get { Load(); return shake; }
            set { Load(); shake = Mathf.Clamp(value, 0, 100); PlayerPrefs.SetInt(ShakeKey, shake); PlayerPrefs.Save(); }
        }

        public static int VolumePercent
        {
            get { Load(); return volume; }
            set
            {
                Load();
                volume = Mathf.Clamp(value, 0, 100);
                PlayerPrefs.SetInt(VolumeKey, volume);
                PlayerPrefs.Save();
                ApplyAudioVolume();
            }
        }

        public static bool Fullscreen
        {
            get { Load(); return fullscreen; }
            set
            {
                Load();
                fullscreen = value;
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                PlayerPrefs.Save();
                ApplyScreen();
            }
        }

        public static float LookScale => LookPercent / 100f;
        public static float ShakeScale => ShakePercent / 100f;

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            look = Mathf.Clamp(PlayerPrefs.GetInt(LookKey, 100), 25, 200);
            shake = Mathf.Clamp(PlayerPrefs.GetInt(ShakeKey, 100), 0, 100);
            // Preserve the previous loudness once: old 100% becomes new 50%.
            if (PlayerPrefs.GetInt(VolumeScaleVersionKey, 0) < 1)
            {
                int previous = Mathf.Clamp(PlayerPrefs.GetInt(VolumeKey, 100), 0, 100);
                PlayerPrefs.SetInt(VolumeKey, Mathf.RoundToInt(previous * 0.5f));
                PlayerPrefs.SetInt(VolumeScaleVersionKey, 1);
                PlayerPrefs.Save();
            }
            volume = Mathf.Clamp(PlayerPrefs.GetInt(VolumeKey, 50), 0, 100);
            fullscreen = PlayerPrefs.HasKey(FullscreenKey) ? PlayerPrefs.GetInt(FullscreenKey) == 1 : Screen.fullScreen;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplySaved()
        {
            loaded = false;
            Load();
            // Start on AudioManager applies the mixer after Unity's audio initialization.
            // Zero also gates the Listener, guaranteeing complete silence rather than -80 dB.
            AudioListener.volume = volume == 0 ? 0 : 1;
            // Only a mode the player chose; otherwise the player settings' own start-up mode stands.
            if (PlayerPrefs.HasKey(FullscreenKey)) ApplyScreen();
        }

        public static void ApplyAudioVolume()
        {
            Load();
            if (mixer == null) mixer = Resources.Load<AudioMixer>(MixerResource);
            float decibels = volume == 0 ? -80f : 20f * Mathf.Log10(volume / 50f);
            if (mixer != null && mixer.SetFloat(MasterVolumeParameter, decibels))
                AudioListener.volume = volume == 0 ? 0 : 1;
            else
            {
                AudioListener.volume = volume / 100f;
                Debug.LogWarning("Game audio mixer or MasterVolume parameter is missing. Using unamplified listener volume.");
            }
        }

        // The editor's game view has no screen mode to change.
        private static void ApplyScreen()
        {
            if (Application.isEditor) return;
            Screen.fullScreenMode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }
    }
}
