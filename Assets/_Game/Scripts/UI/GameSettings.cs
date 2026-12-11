using UnityEngine;
using UnityEngine.Audio;

namespace DeliveryRider
{
    // Player settings from the pause receipt's back (user decision 2026-11-30): mouse sensitivity, shake strength,
    // screen mode and separate music/effects volume. Kept in PlayerPrefs, so they last between runs; the volume (and a screen mode the
    // player has chosen) is put back when the game starts. The camera and the rider phone read the scales every frame.
    public static class GameSettings
    {
        private const string LookKey = "settings.lookPercent", ShakeKey = "settings.shakePercent";
        private const string FullscreenKey = "settings.fullscreen", VolumeKey = "settings.volumePercent";
        private const string VolumeScaleVersionKey = "settings.volumeScaleVersion";
        private const string BgmPercentKey = "settings.bgmVolumePercent", SfxPercentKey = "settings.sfxVolumePercent";
        private const string BgmReferenceKey = "settings.bgmReferenceGain", SfxReferenceKey = "settings.sfxReferenceGain";
        public const int DefaultAudioPercent = 50;
        public const string MixerResource = "GameAudioMixer", MasterVolumeParameter = "MasterVolume";
        private static AudioMixer mixer;
        private static bool loaded, fullscreen = true;
        private static int look = 100, shake = 100, bgmPercent, sfxPercent;
        private static float bgmReference, sfxReference;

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

        public static int BgmVolumePercent
        {
            get { Load(); return bgmPercent; }
            set
            {
                Load();
                bgmPercent = Mathf.Clamp(value, 0, 100);
                PlayerPrefs.SetInt(BgmPercentKey, bgmPercent);
                PlayerPrefs.Save();
                ApplyAudioVolume();
            }
        }

        public static int SfxVolumePercent
        {
            get { Load(); return sfxPercent; }
            set
            {
                Load();
                sfxPercent = Mathf.Clamp(value, 0, 100);
                PlayerPrefs.SetInt(SfxPercentKey, sfxPercent);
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
            if (PlayerPrefs.GetInt(VolumeScaleVersionKey, 0) < 2)
            {
                var audio = Resources.Load<GameAudioSettings>(AudioManager.SettingsResource);
                float defaultBgm = audio != null ? audio.BgmVolume : 0.5f;
                float defaultSfx = audio != null ? audio.SfxVolume : 1f;
                float previousMaster = Mathf.Clamp(PlayerPrefs.GetInt(VolumeKey, 50), 0, 100) / 50f;
                float previousBgm = Mathf.Clamp01(PlayerPrefs.GetFloat("audio.bgmVolume", defaultBgm));
                float previousSfx = Mathf.Clamp01(PlayerPrefs.GetFloat("audio.sfxVolume", defaultSfx));
                // Anchor each slider to the previous audible gain, retaining an unmute reference for muted saves.
                float referenceMaster = previousMaster > 0f ? previousMaster : 1f;
                PlayerPrefs.SetFloat(BgmReferenceKey, referenceMaster * (previousBgm > 0f ? previousBgm : Mathf.Max(defaultBgm, 0.01f)));
                PlayerPrefs.SetFloat(SfxReferenceKey, referenceMaster * (previousSfx > 0f ? previousSfx : Mathf.Max(defaultSfx, 0.01f)));
                PlayerPrefs.SetInt(BgmPercentKey, previousMaster > 0f && previousBgm > 0f ? DefaultAudioPercent : 0);
                PlayerPrefs.SetInt(SfxPercentKey, previousMaster > 0f && previousSfx > 0f ? DefaultAudioPercent : 0);
                PlayerPrefs.SetInt(VolumeScaleVersionKey, 3);
                PlayerPrefs.Save();
            }
            if (PlayerPrefs.GetInt(VolumeScaleVersionKey, 0) < 3)
            {
                const int previousDefaultAudioPercent = 70;
                int previousBgmPercent = Mathf.Clamp(PlayerPrefs.GetInt(BgmPercentKey, previousDefaultAudioPercent), 0, 100);
                int previousSfxPercent = Mathf.Clamp(PlayerPrefs.GetInt(SfxPercentKey, previousDefaultAudioPercent), 0, 100);
                float previousBgmReference = Mathf.Max(0f, PlayerPrefs.GetFloat(BgmReferenceKey, 0.5f));
                float previousSfxReference = Mathf.Max(0f, PlayerPrefs.GetFloat(SfxReferenceKey, 1f));
                // Make the current audible gain the new midpoint; keep muted channels silent.
                PlayerPrefs.SetFloat(BgmReferenceKey, previousBgmReference * (previousBgmPercent > 0 ? (float)previousBgmPercent / previousDefaultAudioPercent : 1f));
                PlayerPrefs.SetFloat(SfxReferenceKey, previousSfxReference * (previousSfxPercent > 0 ? (float)previousSfxPercent / previousDefaultAudioPercent : 1f));
                PlayerPrefs.SetInt(BgmPercentKey, previousBgmPercent > 0 ? DefaultAudioPercent : 0);
                PlayerPrefs.SetInt(SfxPercentKey, previousSfxPercent > 0 ? DefaultAudioPercent : 0);
                PlayerPrefs.SetInt(VolumeScaleVersionKey, 3);
                PlayerPrefs.Save();
            }
            bgmPercent = Mathf.Clamp(PlayerPrefs.GetInt(BgmPercentKey, DefaultAudioPercent), 0, 100);
            sfxPercent = Mathf.Clamp(PlayerPrefs.GetInt(SfxPercentKey, DefaultAudioPercent), 0, 100);
            bgmReference = Mathf.Max(0f, PlayerPrefs.GetFloat(BgmReferenceKey, 0.5f));
            sfxReference = Mathf.Max(0f, PlayerPrefs.GetFloat(SfxReferenceKey, 1f));
            fullscreen = PlayerPrefs.HasKey(FullscreenKey) ? PlayerPrefs.GetInt(FullscreenKey) == 1 : Screen.fullScreen;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplySaved()
        {
            loaded = false;
            Load();
            // Start on AudioManager applies the mixer after Unity's audio initialization.
            // Zero also gates the Listener, guaranteeing complete silence rather than -80 dB.
            AudioListener.volume = bgmPercent == 0 && sfxPercent == 0 ? 0 : 1;
            // Only a mode the player chose; otherwise the player settings' own start-up mode stands.
            if (PlayerPrefs.HasKey(FullscreenKey)) ApplyScreen();
        }

        public static void ApplyAudioVolume()
        {
            GetAudioVolumes(out float bgmGain, out float sfxGain, out float masterGain);
            if (mixer == null) mixer = Resources.Load<AudioMixer>(MixerResource);
            bool silent = bgmGain == 0f && sfxGain == 0f;
            float decibels = silent ? -80f : 20f * Mathf.Log10(masterGain);
            if (mixer != null && mixer.SetFloat(MasterVolumeParameter, decibels))
                AudioListener.volume = silent ? 0 : 1;
            else
            {
                AudioListener.volume = silent ? 0 : 1;
                Debug.LogWarning("Game audio mixer or MasterVolume parameter is missing. Using unamplified listener volume.");
            }
            AudioManager.Instance?.ApplyChannelVolumes(bgmGain, sfxGain);
        }

        public static void GetAudioVolumes(out float bgmGain, out float sfxGain, out float masterGain)
        {
            Load();
            bgmGain = bgmReference * bgmPercent / DefaultAudioPercent;
            sfxGain = sfxReference * sfxPercent / DefaultAudioPercent;
            // Factor out shared gain so AudioSource.volume never clips a slider's upper range.
            masterGain = Mathf.Max(1f, Mathf.Max(bgmGain, sfxGain));
            bgmGain /= masterGain;
            sfxGain /= masterGain;
        }

        // The editor's game view has no screen mode to change.
        private static void ApplyScreen()
        {
            if (Application.isEditor) return;
            Screen.fullScreenMode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }
    }
}
