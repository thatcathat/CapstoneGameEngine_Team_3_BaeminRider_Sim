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
            if (!File.Exists(hoverPath)) CreateHover(click, hoverPath);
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

        // A short, softened fragment retains the supplied click's timbre, with silent endpoints.
        private static void CreateHover(AudioClip click, string path)
        {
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
            int frames = Mathf.Min(Mathf.RoundToInt(click.frequency * 0.12f), click.samples - onset);
            var pcm = new short[frames];
            float filtered = 0;
            for (int i = 0; i < frames; i++)
            {
                float sample = 0;
                for (int c = 0; c < click.channels; c++) sample += input[(onset + i) * click.channels + c] / click.channels;
                filtered += 0.45f * (sample - filtered);
                float t = (float)i / (frames - 1);
                float envelope = Mathf.Min(1, t / 0.06f) * Mathf.Pow(1 - t, 1.5f);
                pcm[i] = (short)Mathf.RoundToInt(Mathf.Clamp(filtered * envelope * 0.6f, -1, 1) * 32767);
            }
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + pcm.Length * 2);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(click.frequency);
                writer.Write(click.frequency * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(pcm.Length * 2);
                foreach (short sample in pcm) writer.Write(sample);
            }
        }
    }
}
