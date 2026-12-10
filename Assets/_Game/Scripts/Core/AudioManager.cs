using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Resources contains only the catalog; clips are explicit asset references, not name-based loads.
    public sealed class AudioManager : MonoBehaviour
    {
        public const string SettingsResource = "GameAudioSettings";
        private const string BgmVolumeKey = "audio.bgmVolume", SfxVolumeKey = "audio.sfxVolume";
        public static AudioManager Instance { get; private set; }
        public static AudioManager Singleton => Instance;
        [SerializeField] private GameAudioSettings settings;

        private readonly Dictionary<string, GameAudioSettings.Sound> bgm = new();
        private readonly Dictionary<string, GameAudioSettings.Sound> sfx = new();
        private readonly HashSet<string> warned = new();
        private readonly AudioSource[] music = new AudioSource[2];
        private readonly float[] weights = new float[2], from = new float[2], clipVolumes = new float[2];
        private readonly string[] musicIds = new string[2];
        private AudioSource[] effects;
        private float[] effectVolumes;
        private bool[] persistentEffects;
        private int target = -1;
        private float fadeElapsed, fadeDuration, bgmVolume, sfxVolume;
        private bool fading, muted, initialized;
        private readonly List<PendingSound> pending = new();
        private struct PendingSound
        {
            public GameAudioSettings.Sound Sound;
            public Vector3 Position;
            public bool Spatial;
            public float Due;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            var config = Resources.Load<GameAudioSettings>(SettingsResource);
            if (config == null) { Debug.LogWarning("AudioManager: GameAudioSettings is missing from Resources."); return; }
            var root = new GameObject("AudioManager");
            root.SetActive(false);
            root.AddComponent<AudioManager>().settings = config;
            root.SetActive(true);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            if (settings == null) settings = Resources.Load<GameAudioSettings>(SettingsResource);
            if (settings == null) { Debug.LogError("AudioManager requires audio settings.", this); Destroy(gameObject); return; }
            Instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            Register(settings.Bgm, bgm, "BGM");
            Register(settings.Sfx, sfx, "SFX");
            bgmVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(BgmVolumeKey, settings.BgmVolume));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumeKey, settings.SfxVolume));
            for (int i = 0; i < music.Length; i++) music[i] = CreateSource("BGM " + i, true);
            effects = new AudioSource[settings.SfxChannels];
            effectVolumes = new float[effects.Length];
            persistentEffects = new bool[effects.Length];
            for (int i = 0; i < effects.Length; i++) effects[i] = CreateSource("SFX " + i, false);
            initialized = true;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void Register(GameAudioSettings.Sound[] entries, Dictionary<string, GameAudioSettings.Sound> map, string category)
        {
            if (entries == null) return;
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id)) continue;
                if (!map.TryAdd(entry.Id, entry)) Debug.LogWarning($"AudioManager: duplicate {category} ID '{entry.Id}'. First entry wins.", settings);
            }
        }

        private AudioSource CreateSource(string label, bool isMusic)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = isMusic;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
            source.outputAudioMixerGroup = isMusic ? settings.BgmOutput : settings.SfxOutput;
            return source;
        }

        // Mixer parameters must be applied after Awake/OnEnable, once audio is initialized.
        private void Start()
        {
            if (initialized) GameSettings.ApplyAudioVolume();
        }

        private GameAudioSettings.Sound Find(Dictionary<string, GameAudioSettings.Sound> map, string id)
        {
            if (!string.IsNullOrEmpty(id) && map.TryGetValue(id, out var sound) && sound.Clip != null) return sound;
            if (warned.Add(id ?? "<null>")) Debug.LogWarning($"AudioManager: missing ID or clip '{id}'. Assign it in GameAudioSettings.", settings);
            return null;
        }

        public void PlayBGM(string id, float fadeSeconds = -1)
        {
            if (!initialized) return;
            var sound = Find(bgm, id);
            if (sound == null || (target >= 0 && musicIds[target] == id && music[target].isPlaying)) return;
            int next = -1;
            for (int i = 0; i < 2; i++)
                if (musicIds[i] == id && music[i].isPlaying) next = i;
            if (next < 0)
            {
                // On a third request during a fade, reuse the quieter channel.
                next = weights[0] <= weights[1] ? 0 : 1;
                music[next].Stop();
                weights[next] = 0;
                music[next].clip = sound.Clip;
                music[next].pitch = sound.Pitch;
                clipVolumes[next] = sound.Volume;
                musicIds[next] = id;
                music[next].volume = 0;
                music[next].Play();
            }
            target = next;
            BeginFade(fadeSeconds);
        }

        public void StopBGM(float fadeSeconds = -1)
        {
            if (!initialized) return;
            target = -1;
            BeginFade(fadeSeconds);
        }

        private void BeginFade(float seconds)
        {
            fadeDuration = seconds < 0 ? settings.CrossfadeSeconds : seconds;
            fadeElapsed = 0;
            for (int i = 0; i < 2; i++) from[i] = weights[i];
            fading = true;
            AdvanceFade(0);
        }

        private void AdvanceFade(float delta)
        {
            fadeElapsed += delta;
            float t = fadeDuration <= 0 ? 1 : Mathf.Clamp01(fadeElapsed / fadeDuration);
            for (int i = 0; i < 2; i++)
            {
                weights[i] = Mathf.Lerp(from[i], i == target ? 1 : 0, t);
                if (t >= 1 && i != target) { music[i].Stop(); music[i].clip = null; musicIds[i] = null; }
            }
            ApplyMusicVolume();
            fading = t < 1;
        }

        public void PlaySFX(string id, float delay = 0) => RequestSfx(id, Vector3.zero, false, delay);
        public void PlaySFX3D(string id, Vector3 position, float delay = 0) => RequestSfx(id, position, true, delay);

        private readonly Dictionary<string, float> nextEffectAt = new Dictionary<string, float>();

        private void RequestSfx(string id, Vector3 position, bool spatial, float delay)
        {
            if (!initialized) return;
            var sound = Find(sfx, id);
            if (sound == null) return;
            var request = new PendingSound { Sound = sound, Position = position, Spatial = spatial, Due = Time.unscaledTime + Mathf.Max(0, delay) };
            if (delay <= 0) Emit(request);
            else if (pending.Count < settings.MaxPendingSfx) pending.Add(request);
        }

        private void Emit(PendingSound request)
        {
            if (nextEffectAt.TryGetValue(request.Sound.Id, out float next) && Time.unscaledTime < next) return;
            for (int i = 0; i < effects.Length; i++)
            {
                var source = effects[i];
                if (source.isPlaying) continue;
                var sound = request.Sound;
                source.transform.position = request.Position;
                source.spatialBlend = request.Spatial ? 1 : 0;
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = sound.MinDistance;
                source.maxDistance = sound.MaxDistance;
                source.pitch = sound.Pitch;
                source.clip = sound.Clip;
                effectVolumes[i] = sound.Volume;
                persistentEffects[i] = sound.PersistAcrossScenes;
                source.volume = sound.Volume * sfxVolume;
                source.mute = muted;
                source.Play();
                nextEffectAt[sound.Id] = Time.unscaledTime + sound.MinimumInterval;
                return;
            }
            // A full pool drops this request instead of interrupting a playing effect.
        }

        private void Update()
        {
            if (!initialized) return;
            if (fading) AdvanceFade(Time.unscaledDeltaTime);
            for (int i = 0; i < pending.Count;)
            {
                if (pending[i].Due > Time.unscaledTime) { i++; continue; }
                Emit(pending[i]);
                pending.RemoveAt(i);
            }
        }

        public void StopSFX()
        {
            nextEffectAt.Clear();
            pending.Clear();
            if (effects == null) return;
            foreach (var source in effects) { source.Stop(); source.clip = null; }
        }

        public float BgmVolume => bgmVolume;
        public float SfxVolume => sfxVolume;
        public bool IsMuted => muted;
        public void SetBgmVolume(float value)
        {
            bgmVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(BgmVolumeKey, bgmVolume);
            PlayerPrefs.Save();
            if (initialized) ApplyMusicVolume();
        }
        public void SetSfxVolume(float value)
        {
            sfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
            PlayerPrefs.Save();
            if (initialized)
                for (int i = 0; i < effects.Length; i++) effects[i].volume = effectVolumes[i] * sfxVolume;
        }
        public void SetMuted(bool value)
        {
            muted = value;
            if (!initialized) return;
            foreach (var source in music) source.mute = muted;
            foreach (var source in effects) source.mute = muted;
        }
        private void ApplyMusicVolume()
        {
            for (int i = 0; i < 2; i++) music[i].volume = weights[i] * clipVolumes[i] * bgmVolume;
        }
        private void OnSceneUnloaded(Scene scene)
        {
            pending.Clear();
            nextEffectAt.Clear();
            if (effects == null) return;
            for (int i = 0; i < effects.Length; i++)
                if (!persistentEffects[i]) { effects[i].Stop(); effects[i].clip = null; }
        }
        private void OnDisable()
        {
            if (!initialized) return;
            StopSFX();
            StopBGM(0);
        }
        private void OnDestroy()
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (Instance == this) Instance = null;
        }
    }
}
