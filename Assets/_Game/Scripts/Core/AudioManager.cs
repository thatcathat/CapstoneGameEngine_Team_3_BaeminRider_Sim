using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Resources contains only the catalog; clips are explicit asset references, not name-based loads.
    public sealed class AudioManager : MonoBehaviour
    {
        public const string SettingsResource = "GameAudioSettings";
        public static AudioManager Instance { get; private set; }
        public static AudioManager Singleton => Instance;
        [SerializeField] private GameAudioSettings settings;
        public GameAudioSettings Settings => settings;

        private readonly Dictionary<string, GameAudioSettings.Sound> bgm = new();
        private readonly Dictionary<string, GameAudioSettings.Sound> sfx = new();
        private readonly HashSet<string> warned = new();
        private readonly AudioSource[] music = new AudioSource[2];
        private readonly float[] weights = new float[2], from = new float[2], clipVolumes = new float[2];
        private readonly string[] musicIds = new string[2];
        private AudioSource[] effects;
        private float[] effectVolumes, effectGains;
        private string[] effectIds;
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
            public float Due, Gain;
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
            GameSettings.GetAudioVolumes(out bgmVolume, out sfxVolume, out _);
            for (int i = 0; i < music.Length; i++) music[i] = CreateSource("BGM " + i, true);
            effects = new AudioSource[settings.SfxChannels];
            effectVolumes = new float[effects.Length];
            effectGains = new float[effects.Length];
            effectIds = new string[effects.Length];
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

        public void RefreshSettings()
        {
            if (!initialized || settings == null) return;
            bgm.Clear(); sfx.Clear(); warned.Clear();
            Register(settings.Bgm, bgm, "BGM"); Register(settings.Sfx, sfx, "SFX");
            for (int i = 0; i < music.Length; i++)
            {
                var source = music[i];
                if (string.IsNullOrEmpty(musicIds[i]) || source.clip == null) continue;
                if (!bgm.TryGetValue(musicIds[i], out var sound) || sound.Clip == null)
                {
                    source.Stop(); source.clip = null; musicIds[i] = null; weights[i] = 0;
                    if (target == i) target = -1;
                    continue;
                }
                bool playing = source.isPlaying;
                if (source.clip != sound.Clip) { source.clip = sound.Clip; if (playing) source.Play(); }
                source.pitch = sound.Pitch; source.outputAudioMixerGroup = settings.BgmOutput;
                clipVolumes[i] = sound.Volume;
            }
            for (int i = 0; i < effects.Length; i++)
            {
                var source = effects[i];
                if (string.IsNullOrEmpty(effectIds[i])) continue;
                if (!sfx.TryGetValue(effectIds[i], out var sound) || sound.Clip == null)
                {
                    source.Stop(); source.clip = null; effectIds[i] = null; effectVolumes[i] = 0;
                    continue;
                }
                bool playing = source.isPlaying;
                if (source.clip != sound.Clip) { source.clip = sound.Clip; if (playing) source.Play(); }
                source.pitch = sound.Pitch;
                source.minDistance = sound.MinDistance; source.maxDistance = sound.MaxDistance;
                source.outputAudioMixerGroup = settings.SfxOutput;
                effectVolumes[i] = sound.Volume * effectGains[i]; persistentEffects[i] = sound.PersistAcrossScenes;
            }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var request = pending[i];
                if (!sfx.TryGetValue(request.Sound.Id, out var sound) || sound.Clip == null) { pending.RemoveAt(i); continue; }
                request.Sound = sound; pending[i] = request;
            }
            GameSettings.ApplyAudioVolume();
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

        public bool TryGetSfxSettings(string id, out GameAudioSettings.Sound sound)
        {
            sound = null;
            return initialized && !string.IsNullOrEmpty(id) && sfx.TryGetValue(id, out sound) && sound?.Clip != null;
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

        // gain is on top of the sound's own volume.
        public void PlaySFX(string id, float delay = 0, float gain = 1) => RequestSfx(id, Vector3.zero, false, delay, gain);
        public void PlaySFX3D(string id, Vector3 position, float delay = 0) => RequestSfx(id, position, true, delay);

        private readonly Dictionary<string, float> nextEffectAt = new Dictionary<string, float>();

        private void RequestSfx(string id, Vector3 position, bool spatial, float delay, float gain = 1)
        {
            if (!initialized) return;
            var sound = Find(sfx, id);
            if (sound == null) return;
            var request = new PendingSound { Sound = sound, Position = position, Spatial = spatial, Due = Time.unscaledTime + Mathf.Max(0, delay), Gain = gain };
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
                effectGains[i] = request.Gain;
                effectVolumes[i] = sound.Volume * request.Gain;
                effectIds[i] = sound.Id;
                persistentEffects[i] = sound.PersistAcrossScenes;
                source.volume = effectVolumes[i] * sfxVolume;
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
            System.Array.Clear(effectIds, 0, effectIds.Length);
        }

        public float BgmVolume => GameSettings.BgmVolumePercent / 100f;
        public float SfxVolume => GameSettings.SfxVolumePercent / 100f;
        public float SfxSourceVolume => sfxVolume;
        public bool IsMuted => muted;
        public void SetBgmVolume(float value)
        {
            GameSettings.BgmVolumePercent = Mathf.RoundToInt(Mathf.Clamp01(value) * 100f);
        }
        public void SetSfxVolume(float value)
        {
            GameSettings.SfxVolumePercent = Mathf.RoundToInt(Mathf.Clamp01(value) * 100f);
        }
        internal void ApplyChannelVolumes(float bgmGain, float sfxGain)
        {
            bgmVolume = Mathf.Clamp01(bgmGain);
            sfxVolume = Mathf.Clamp01(sfxGain);
            if (!initialized) return;
            ApplyMusicVolume();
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
                if (!persistentEffects[i]) { effects[i].Stop(); effects[i].clip = null; effectIds[i] = null; }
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
