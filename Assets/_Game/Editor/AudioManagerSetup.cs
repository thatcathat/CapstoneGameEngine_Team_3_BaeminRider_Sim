using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    public static class AudioManagerSetup
    {
        public const string SettingsPath = "Assets/_Game/Resources/GameAudioSettings.asset";

        [MenuItem("Tools/Delivery Rider/Audio/Create or Select Audio Settings")]
        public static void CreateOrSelect()
        {
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(SettingsPath);
            if (settings == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/_Game/Resources"))
                    AssetDatabase.CreateFolder("Assets/_Game", "Resources");
                settings = ScriptableObject.CreateInstance<GameAudioSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
                var serialized = new SerializedObject(settings);
                var tracks = serialized.FindProperty("bgm");
                var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Game/Sound/BGM" });
                System.Array.Sort(guids, (a, b) => string.CompareOrdinal(AssetDatabase.GUIDToAssetPath(a), AssetDatabase.GUIDToAssetPath(b)));
                tracks.arraySize = guids.Length;
                for (int i = 0; i < guids.Length; i++)
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guids[i]));
                    SetEntry(tracks.GetArrayElementAtIndex(i), clip.name, clip);
                }
                // Intentional unassigned slots: choose the actual sounds before wiring gameplay events.
                string[] ids = { "player_hit", "delivery_start", "delivery_complete", "event_door", "event_cat", "event_pigeon" };
                var effects = serialized.FindProperty("sfx");
                effects.arraySize = ids.Length;
                for (int i = 0; i < ids.Length; i++) SetEntry(effects.GetArrayElementAtIndex(i), ids[i], null);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
            Debug.Log("Audio settings ready: " + SettingsPath);
        }

        [MenuItem("Tools/Delivery Rider/Audio/Assign Basic Gameplay Sounds")]
        public static void AssignBasicGameplaySounds()
        {
            CreateOrSelect();
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(SettingsPath);
            Undo.RecordObject(settings, "Assign gameplay sounds");
            var serialized = new SerializedObject(settings);
            var effects = serialized.FindProperty("sfx");
            AssignClip(effects, "jump", "jump");
            AssignClip(effects, "delivery_start", "food_pickup");
            AssignClip(effects, "vehicle_hit", "vehicle_crash");
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }

        private static void AssignClip(SerializedProperty entries, string id, string filename)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/_Game/Sound/SoundEffect/{filename}.wav");
            if (clip == null) throw new System.InvalidOperationException("Missing sound: " + filename);
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("id").stringValue != id) continue;
                // Keep a sound or tuning already chosen in the Inspector.
                var reference = entry.FindPropertyRelative("clip");
                if (reference.objectReferenceValue == null) reference.objectReferenceValue = clip;
                return;
            }
            int index = entries.arraySize++;
            SetEntry(entries.GetArrayElementAtIndex(index), id, clip);
        }

        [MenuItem("Tools/Delivery Rider/Audio/Connect Audio Mixer")]
        public static void ConnectAudioMixer()
        {
            var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/_Game/Resources/GameAudioMixer.mixer");
            if (mixer == null || !mixer.GetFloat(GameSettings.MasterVolumeParameter, out _))
                throw new System.InvalidOperationException("Create GameAudioMixer and expose Master volume as MasterVolume first.");
            var bgmGroups = mixer.FindMatchingGroups("Master/BGM");
            var sfxGroups = mixer.FindMatchingGroups("Master/SFX");
            if (bgmGroups.Length != 1 || sfxGroups.Length != 1)
                throw new System.InvalidOperationException("Expected one Master/BGM and Master/SFX group.");
            CreateOrSelect();
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(SettingsPath);
            Undo.RecordObject(settings, "Connect audio mixer");
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("bgmOutput").objectReferenceValue = bgmGroups[0];
            serialized.FindProperty("sfxOutput").objectReferenceValue = sfxGroups[0];
            serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        private static void SetEntry(SerializedProperty entry, string id, AudioClip clip)
        {
            entry.FindPropertyRelative("id").stringValue = id;
            entry.FindPropertyRelative("clip").objectReferenceValue = clip;
            entry.FindPropertyRelative("volume").floatValue = 1;
            entry.FindPropertyRelative("pitch").floatValue = 1;
            entry.FindPropertyRelative("minDistance").floatValue = 2;
            entry.FindPropertyRelative("maxDistance").floatValue = 35;
        }
    }
}
