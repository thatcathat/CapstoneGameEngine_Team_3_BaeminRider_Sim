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
            AssignHazard(effects, "punch_swing", "punch_swing", .62f, .1f);
            AssignHazard(effects, "punch_hit", "punch_hit", .93f, .1f);
            AssignHazard(effects, "delivery_complete", "delivery_complete", 0.5f, 0f);
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }


        [MenuItem("Tools/Delivery Rider/Audio/Assign Rider Surface Impacts")]
        public static void AssignRiderSurfaceImpacts()
        {
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(SettingsPath);
            if (settings == null) throw new System.InvalidOperationException("Create audio settings first.");
            Undo.RecordObject(settings, "Assign rider surface impacts");
            var serialized = new SerializedObject(settings);
            var effects = serialized.FindProperty("sfx");
            AssignHazard(effects, "rider_impact_wall", "wall_hit", .73f, .18f, 1f, 24f);
            AssignHazard(effects, "rider_impact_land", "land_hard", .66f, .18f, 1f, 24f);
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        [MenuItem("Tools/Delivery Rider/Audio/Assign Hazard Sounds")]
        public static void AssignHazardSounds()
        {
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(SettingsPath);
            if (settings == null) throw new System.InvalidOperationException("Create audio settings first.");
            Undo.RecordObject(settings, "Assign hazard sounds");
            var serialized = new SerializedObject(settings);
            var effects = serialized.FindProperty("sfx");
            AssignHazard(effects, "chicken_chase", "chicken_cluck", 1f, 0.5f);
            AssignHazard(effects, "chicken_attach", "chicken_peck", 1f, 0.15f);
            AssignHazard(effects, "chicken_bounce", "bounce_soft", 0.7f, 0.2f);
            AssignHazard(effects, "duck_cross", "duck_2", 0.065f, 0f);
            AssignHazard(effects, "duck_hit", "bounce_hard", 1f, 0.15f);
            AssignHazard(effects, "banana_slip", "banana_slip.mp3", 0.05f, 0.1f);
            AssignHazard(effects, "manhole_burst", "manhole_burst", 1f, 0.15f);
            AssignHazard(effects, "hydrant_spray", "hydrant_spray", 1f, 0.15f);
            AssignHazard(effects, "melon_roll", "rolling_tires_group", 0.65f, 0.5f);
            AssignHazard(effects, "melon_hit", "falling_object_hit", 1f, 0.15f);
            AssignHazard(effects, "tire_roll", "rolling_tires_large", 0.7f, 0.5f);
            AssignHazard(effects, "tire_hit", "tire_hit", 1f, 0.15f);
            AssignHazard(effects, "pigeon_swoop", "pigeon", 0.8f, 0.3f);
            AssignHazard(effects, "food_drop", "food_drop", 1f, 0.15f);
            AssignHazard(effects, "food_recover", "food_recover", 1f, 0.15f);
            AssignHazard(effects, "bird_flock", "bird_flock", 1f, 0.5f);
            AssignHazard(effects, "muscleman_notice", "muscleman_notice", 1f, 0.5f);
            AssignHazard(effects, "muscleman_step", "muscleman_footstep", 0.35f, 0.2f);
            AssignHazard(effects, "muscleman_hit", "muscleman_hit", 1f, 0.15f);
            AssignHazard(effects, "cat_ready", "boxing_bell.mp3", 0.09f, 0.5f);
            AssignHazard(effects, "cat_warning", "cat_jab_warning", 0.8f, 0.15f);
            AssignHazard(effects, "cat_punch", "cat_punch", 1f, 0.15f);
            AssignHazard(effects, "cat_hit", "cat_hit", 1f, 0.1f);
            AssignHazard(effects, "cat_ko", "cat_ko", 1f, 0.2f);
            AssignHazard(effects, "monkey_jump", "punch_swing", 0.8f, 0.2f);
            AssignHazard(effects, "monkey_grab", "stun", 0.8f, 0.2f);
            AssignHazard(effects, "rider_throw", "throw2.mp3", 0.32f, 0.1f);
            AssignHazard(effects, "crowd_cheer", "crowd_cheer", 0.8f, 0.5f);
            AssignHazard(effects, "crowd_ambience", "crowd_cheer2.mp3", 0.03f, 6f);
            AssignHazard(effects, "truck_warning", "truck_horn", 0.65f, 0.5f);
            AssignHazard(effects, "cargo_throw", "throw", 0.6f, 0.15f);
            AssignHazard(effects, "cargo_hit", "moving_cargo_hit", 1f, 0.15f);
            AssignHazard(effects, "bed_hit", "trampoline", 1f, 0.15f);
            AssignHazard(effects, "meteor_impact", "explosion", 1f, 1f, 0.9f, 95f);
            AssignHazard(effects, "meteor_warning", "explosion", 0.35f, 0.5f, 0.32f, 80f);
            AssignHazard(effects, "dinosaur_warning", "explosion", 0.22f, 1f, 0.25f, 150f);
            AssignHazard(effects, "dinosaur_step", "bounce_hard", 0.7f, 0.35f, 0.45f, 85f);
            AssignHazard(effects, "dinosaur_grab", "stun", 0.8f, 0.5f, 0.6f, 35f);
            serialized.ApplyModifiedProperties();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log("Hazard sounds assigned.");
        }

        private static void AssignHazard(SerializedProperty entries, string id, string filename, float volume, float interval,
            float pitch = 1f, float maxDistance = 35f)
        {
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id)
                { AssignClip(entries, id, filename); return; } // Preserve later Inspector tuning.
            AssignClip(entries, id, filename);
            var entry = entries.GetArrayElementAtIndex(entries.arraySize - 1);
            entry.FindPropertyRelative("volume").floatValue = volume;
            entry.FindPropertyRelative("minimumInterval").floatValue = interval;
            entry.FindPropertyRelative("pitch").floatValue = pitch;
            entry.FindPropertyRelative("maxDistance").floatValue = maxDistance;
        }

        private static void AssignClip(SerializedProperty entries, string id, string filename)
        {
            string clipFilename = System.IO.Path.HasExtension(filename) ? filename : filename + ".wav";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/_Game/Sound/SoundEffect/{clipFilename}");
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
