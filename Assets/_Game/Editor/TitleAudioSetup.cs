using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    public static class TitleAudioSetup
    {
        private const string Folder = "Assets/_Game/Sound/SoundEffect/";
        [MenuItem("Tools/Delivery Rider/Audio/Assign Title Sounds")]
        public static void Apply()
        {
            AssetDatabase.Refresh();
            var click = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "start_click.mp3");
            if (click == null) throw new InvalidOperationException("Missing start_click.mp3");
            string hoverPath = Folder + "start_hover_soft.wav";
            if (!File.Exists(hoverPath)) CreateHover(hoverPath);
            AssetDatabase.ImportAsset(hoverPath, ImportAssetOptions.ForceSynchronousImport);
            var hover = AssetDatabase.LoadAssetAtPath<AudioClip>(hoverPath);
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioManagerSetup.SettingsPath);
            if (settings == null || hover == null) throw new InvalidOperationException("Missing title audio settings or hover clip.");
            Undo.RecordObject(settings, "Assign title sounds");
            var serialized = new SerializedObject(settings);
            var sounds = serialized.FindProperty("sfx");
            Assign(sounds, "title_start_click", click, 0.25f, 0.2f, true);
            Assign(sounds, "title_start_hover", hover, 0.3f, 0.12f, false);
            serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("Title click and hover sounds assigned.");
        }

        private static void Assign(SerializedProperty sounds, string id, AudioClip clip, float volume, float gap, bool persist)
        {
            for (int i = 0; i < sounds.arraySize; i++)
                if (sounds.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id) return;
            int index = sounds.arraySize++;
            var entry = sounds.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("id").stringValue = id;
            entry.FindPropertyRelative("clip").objectReferenceValue = clip;
            entry.FindPropertyRelative("volume").floatValue = volume;
            entry.FindPropertyRelative("pitch").floatValue = 1;
            entry.FindPropertyRelative("minimumInterval").floatValue = gap;
            entry.FindPropertyRelative("minDistance").floatValue = 2;
            entry.FindPropertyRelative("maxDistance").floatValue = 35;
            entry.FindPropertyRelative("persistAcrossScenes").boolValue = persist;
        }

        [MenuItem("Tools/Delivery Rider/Audio/Regenerate Soft Title Hover")]
        public static void RegenerateHover()
        {
            string path = Folder + "start_hover_soft.wav";
            CreateHover(path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }

        [MenuItem("Tools/Delivery Rider/Audio/Generate Medium UI Click")]
        public static void GenerateMediumUiClick()
        {
            var source = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "start_click.mp3");
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioManagerSetup.SettingsPath);
            if (source == null || settings == null) throw new InvalidOperationException("Missing click source or audio settings.");
            source.LoadAudioData();
            var input = new float[source.samples * source.channels];
            if (!source.GetData(input, 0)) throw new InvalidOperationException("Could not decode click audio.");
            int onset = 0;
            for (; onset < source.samples; onset++)
            {
                float level = 0f;
                for (int c = 0; c < source.channels; c++) level = Mathf.Max(level, Mathf.Abs(input[onset * source.channels + c]));
                if (level > 0.015f) break;
            }
            const float duration = 0.18f;
            int rate = source.frequency;
            int frames = Mathf.Min(Mathf.RoundToInt(rate * duration), source.samples - onset);
            if (frames < 2) throw new InvalidOperationException("Click source has no audible samples.");
            var processed = new float[frames];
            float bass = 0f, filtered = 0f, peak = 0f;
            float bassBlend = 1f - Mathf.Exp(-2f * Mathf.PI * 140f / rate);
            double sourceFrame = onset;
            for (int i = 0; i < frames; i++)
            {
                float age = (float)i / rate;
                // Keep the initial click, then lift its tail almost an octave before it fades.
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - 0.065f) / 0.08f));
                int frame = (int)sourceFrame, nextFrame = Mathf.Min(frame + 1, source.samples - 1);
                float blend = (float)(sourceFrame - frame);
                float sample = 0f;
                for (int c = 0; c < source.channels; c++)
                    sample += Mathf.Lerp(input[frame * source.channels + c], input[nextFrame * source.channels + c], blend) / source.channels;
                sourceFrame = Math.Min(source.samples - 1, sourceFrame + Mathf.Lerp(1f, 1.8f, rise));
                // Remove the low thump, soften sharp transients and keep a short, clear body.
                bass += bassBlend * (sample - bass);
                float trebleBlend = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Lerp(3600f, 5200f, rise) / rate);
                filtered += trebleBlend * (sample - bass - filtered);
                float compressed = (float)Math.Tanh(filtered / 0.12f) * 0.12f;
                float attack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.006f));
                float release = Mathf.Exp(-Mathf.Max(0f, age - 0.025f) / 0.065f);
                float tail = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((frames - 1 - i) / (rate * 0.02f)));
                processed[i] = compressed * attack * release * tail;
                peak = Mathf.Max(peak, Mathf.Abs(processed[i]));
            }
            if (peak <= 0.00001f) throw new InvalidOperationException("Processed UI click is silent.");
            var pcm = new short[frames];
            for (int i = 0; i < frames; i++) pcm[i] = (short)Mathf.RoundToInt(processed[i] * (0.12f / peak) * 32767f);
            string path = Folder + "start_click_medium.wav";
            WriteMonoWave(path, rate, pcm);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var importSettings = importer.defaultSampleSettings;
            importSettings.loadType = AudioClipLoadType.DecompressOnLoad;
            importSettings.compressionFormat = AudioCompressionFormat.PCM;
            importSettings.preloadAudioData = true;
            importer.defaultSampleSettings = importSettings;
            importer.SaveAndReimport();
            var click = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (click == null) throw new InvalidOperationException("Could not import medium UI click.");
            Undo.RecordObject(settings, "Assign medium UI click");
            var serialized = new SerializedObject(settings);
            var sounds = serialized.FindProperty("sfx");
            Assign(sounds, "ui_click", click, 0.1f, 0f, true);
            for (int i = 0; i < sounds.arraySize; i++)
            {
                var entry = sounds.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("id").stringValue != "ui_click") continue;
                entry.FindPropertyRelative("clip").objectReferenceValue = click;
                break;
            }
            serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(settings);
            if (AudioManager.Instance != null) AudioManager.Instance.RefreshSettings();
            Debug.Log("Medium UI click generated from start_click and assigned to ui_click.");
        }

        // Restore the original 120 ms click fragment and its low-pass/gain.
        // Smooth only the envelope corners to avoid abrupt boundary changes.
        private static void CreateHover(string path)
        {
            var click = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + "start_click.mp3");
            if (click == null) throw new InvalidOperationException("Missing start_click.mp3");
            click.LoadAudioData();
            var input = new float[click.samples * click.channels];
            if (!click.GetData(input, 0)) throw new InvalidOperationException("Could not decode click audio.");
            int onset = 0;
            for (int i = 0; i < click.samples; i++)
            {
                float peak = 0;
                for (int c = 0; c < click.channels; c++) peak = Mathf.Max(peak, Mathf.Abs(input[i * click.channels + c]));
                if (peak > 0.015f) { onset = i; break; }
            }
            int rate = click.frequency;
            int frames = Mathf.Min(Mathf.RoundToInt(rate * 0.12f), click.samples - onset);
            var pcm = new short[frames];
            float filtered = 0;
            for (int i = 0; i < frames; i++)
            {
                float sample = 0;
                for (int c = 0; c < click.channels; c++) sample += input[(onset + i) * click.channels + c] / click.channels;
                filtered += 0.45f * (sample - filtered);
                float t = (float)i / (frames - 1);
                float attack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.06f));
                float tail = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - t) / 0.04f));
                float envelope = attack * Mathf.Pow(1 - t, 1.5f) * tail;
                pcm[i] = (short)Mathf.RoundToInt(Mathf.Clamp(filtered * envelope * 0.6f, -1, 1) * 32767);
            }
            WriteMonoWave(path, rate, pcm);
        }

        private static void WriteMonoWave(string path, int rate, short[] pcm)
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + pcm.Length * 2);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
                writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(pcm.Length * 2);
                foreach (short sample in pcm) writer.Write(sample);
            }
        }
    }
}
