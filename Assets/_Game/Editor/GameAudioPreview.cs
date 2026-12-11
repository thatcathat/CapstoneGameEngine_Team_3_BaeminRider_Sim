using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    internal sealed class GameAudioPreview : IDisposable
    {
        private const int SampleRate = 48000, BufferFrames = SampleRate * 2, LeadFrames = 2048, BlockFrames = 1024;
        private static readonly Type AudioUtil = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AudioUtil");
        private static readonly BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly MethodInfo Play = AudioUtil?.GetMethod("PlayPreviewClip", Flags, null,
            new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
        private static readonly MethodInfo Stop = AudioUtil?.GetMethod("StopAllPreviewClips", Flags);
        private static readonly MethodInfo GetPosition = AudioUtil?.GetMethod("GetPreviewClipSamplePosition", Flags);
        private static readonly MethodInfo IsPlaying = AudioUtil?.GetMethod("IsPreviewClipPlaying", Flags);
        private readonly float[] initial = new float[BufferFrames * 2];
        private readonly float[] upcoming = new float[(BufferFrames - LeadFrames) * 2];
        private readonly float[] block = new float[BlockFrames * 2];
        private AudioClip previewClip;
        private Pcm bgmCache, sfxCache;
        private Voice bgm, sfx;
        private long playedFrames, renderedThrough;
        private int lastHead;
        private bool remixPending;
        private double nextRemix;

        private sealed class Pcm
        {
            public AudioClip Clip;
            public float[] Samples;
            public int Frames, Channels, Frequency;
        }

        private sealed class Voice
        {
            public string Id;
            public Pcm Data;
            public double StartFrame, Step;
            public float Gain;
            public bool Loop;
            public int Gap;
        }

        public string BgmId => Finished(bgm) ? null : bgm.Id;
        public string SfxId => Finished(sfx) ? null : sfx.Id;
        public double PlaybackSeconds => (double)playedFrames / SampleRate;

        private bool Finished(Voice voice) => voice == null
            || !voice.Loop && playedFrames >= voice.StartFrame + voice.Data.Frames / voice.Step;

        public void SetVoice(bool music, GameAudioSettings.Sound sound, float gain, bool loop, bool restart)
        {
            if (sound?.Clip == null) { StopVoice(music); return; }
            if (Play == null || Stop == null || GetPosition == null || IsPlaying == null)
                throw new NotSupportedException("이 Unity 버전의 오디오 미리 듣기 API를 찾지 못했습니다.");
            Pcm cache = music ? bgmCache : sfxCache;
            if (cache == null || cache.Clip != sound.Clip)
            {
                var clip = sound.Clip;
                clip.LoadAudioData();
                cache = new Pcm { Clip = clip, Frames = clip.samples, Channels = clip.channels, Frequency = clip.frequency };
                if (cache.Frames == 0) throw new InvalidOperationException("비어 있는 음원입니다: " + clip.name);
                cache.Samples = new float[checked(cache.Frames * cache.Channels)];
                if (!clip.GetData(cache.Samples, 0))
                    throw new InvalidOperationException("음원을 읽을 수 없습니다. AudioClip의 Load Type을 Decompress On Load로 확인하세요: " + clip.name);
                if (music) bgmCache = cache; else sfxCache = cache;
            }
            UpdateClock();
            var voice = music ? bgm : sfx;
            double step = (double)cache.Frequency / SampleRate * sound.Pitch;
            if (restart || voice == null || voice.Id != sound.Id || voice.Data != cache)
                voice = new Voice { Id = sound.Id, Data = cache, StartFrame = playedFrames + (previewClip != null ? LeadFrames : 0) };
            else if (Math.Abs(voice.Step - step) > .000001)
            {
                double elapsed = Math.Max(0, playedFrames - voice.StartFrame);
                if (voice.Loop) elapsed %= voice.Data.Frames / voice.Step + voice.Gap;
                voice.StartFrame = playedFrames - Math.Min(voice.Data.Frames, elapsed * voice.Step) / step;
            }
            voice.Step = step;
            voice.Gain = sound.Volume * gain;
            voice.Loop = loop;
            voice.Gap = music ? 0 : (int)(Math.Max(0, sound.MinimumInterval - (double)cache.Frames / cache.Frequency / sound.Pitch) * SampleRate);
            if (music) bgm = voice; else sfx = voice;
            if (previewClip == null)
            {
                // Inspector preview needs populated PCM; rendering ahead must not consume the playing voices.
                previewClip = AudioClip.Create("Audio Tuner Preview", BufferFrames, 2, SampleRate, false);
                previewClip.hideFlags = HideFlags.HideAndDontSave;
                Render(initial, 0);
                renderedThrough = BufferFrames;
                Play.Invoke(null, new object[] { previewClip, 0, true });
                // The inspector API reloads procedural clips and clears their PCM at playback start.
                Write(initial, 0);
            }
            else if (restart)
            {
                Remix();
                if (!previewClip.GetData(initial, 0)) throw new InvalidOperationException("미리 듣기 데이터를 읽지 못했습니다.");
                Play.Invoke(null, new object[] { previewClip, lastHead, true });
                Write(initial, 0);
            }
            else remixPending = true;
        }

        private void UpdateClock()
        {
            if (previewClip == null) return;
            int head = Math.Max(0, (int)GetPosition.Invoke(null, null)) % BufferFrames;
            int delta = head - lastHead;
            if (delta < 0) delta += BufferFrames;
            playedFrames += delta;
            lastHead = head;
        }

        private void Render(float[] buffer, long firstFrame)
        {
            for (int i = 0; i < buffer.Length; i += 2)
            {
                long frame = firstFrame + i / 2;
                Read(bgm, frame, out float bl, out float br);
                Read(sfx, frame, out float sl, out float sr);
                buffer[i] = Math.Max(-1f, Math.Min(1f, bl + sl));
                buffer[i + 1] = Math.Max(-1f, Math.Min(1f, br + sr));
            }
        }

        private static void Read(Voice voice, long frame, out float left, out float right)
        {
            left = right = 0;
            if (voice == null || frame < voice.StartFrame) return;
            var data = voice.Data;
            double elapsed = frame - voice.StartFrame;
            double duration = data.Frames / voice.Step;
            if (voice.Loop) elapsed %= duration + voice.Gap;
            if (elapsed >= duration) return;
            double position = elapsed * voice.Step;
            int index = (int)position;
            int next = index + 1 < data.Frames ? index + 1 : voice.Loop && voice.Gap == 0 ? 0 : index;
            float share = (float)(position - index);
            int lc = 0, rc = 0;
            for (int channel = 0; channel < data.Channels; channel++)
            {
                float a = data.Samples[index * data.Channels + channel], b = data.Samples[next * data.Channels + channel];
                float value = (a + (b - a) * share) * voice.Gain;
                if ((channel & 1) == 0) { left += value; lc++; }
                else { right += value; rc++; }
            }
            left /= lc;
            right = rc == 0 ? left : right / rc;
        }

        private void Write(float[] data, int offset)
        {
            if (!previewClip.SetData(data, offset)) throw new InvalidOperationException("미리 듣기 PCM 데이터를 적용하지 못했습니다.");
        }

        private void Remix()
        {
            Render(upcoming, playedFrames + LeadFrames);
            Write(upcoming, (lastHead + LeadFrames) % BufferFrames);
            renderedThrough = playedFrames + BufferFrames;
            remixPending = false;
            nextRemix = EditorApplication.timeSinceStartup + .05;
        }

        public void Tick()
        {
            if (previewClip == null) return;
            if (!(bool)IsPlaying.Invoke(null, null)) { StopAll(); return; }
            UpdateClock();
            if (Finished(bgm) && bgm != null) { bgm = null; remixPending = true; }
            if (Finished(sfx) && sfx != null) { sfx = null; remixPending = true; }
            if (bgm == null && sfx == null) { StopAll(); return; }
            if (remixPending && EditorApplication.timeSinceStartup >= nextRemix) Remix();
            long target = playedFrames + BufferFrames - LeadFrames;
            while (target - renderedThrough >= BlockFrames)
            {
                Render(block, renderedThrough);
                Write(block, (int)(renderedThrough % BufferFrames));
                renderedThrough += BlockFrames;
            }
        }

        public void StopVoice(bool music)
        {
            UpdateClock();
            if (music) bgm = null; else sfx = null;
            if (bgm == null && sfx == null) StopAll();
            else if (previewClip != null) Remix();
        }

        public void StopAll()
        {
            bgm = null; sfx = null;
            if (previewClip != null)
            {
                try { Stop?.Invoke(null, null); }
                finally { UnityEngine.Object.DestroyImmediate(previewClip); previewClip = null; }
            }
            playedFrames = renderedThrough = 0;
            lastHead = 0; remixPending = false;
        }

        public void Dispose()
        {
            StopAll();
            bgmCache = sfxCache = null;
        }
    }
}
