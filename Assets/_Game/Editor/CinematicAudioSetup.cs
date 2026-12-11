using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Adds the sounds of the cinematics (CinematicSounds) to the audio settings. The files come from
    // Tools/Audio/generate_opening_sfx.py and generate_day_ending_sfx.py. Sounds already there keep the clip and volume they were given.
    public static class CinematicAudioSetup
    {
        private const string Folder = "Assets/_Game/Sound/SoundEffect/";
        private static readonly (string id, string file, float volume)[] Sounds =
        {
            ("opening_yell", "opening_yell_far", 1f), ("opening_yell_2", "opening_yell_far2", 1f), ("opening_pigeons", "opening_pigeons", 1f),
            ("opening_stomp", "land_hard", .7f), ("opening_boom", "opening_boom", 1f),
            ("opening_paper", "loading_feed", .07f), ("opening_count", "opening_count_tick", 1f),
            ("opening_alarm", "opening_alarm_clock_ring", 1f), ("opening_piggy", "opening_piggy_bank_shake", 1f), ("opening_coin", "opening_coin_drop_roll", 1f),
            ("opening_shout", "angry_owner", 1f), ("opening_shine", "opening_bag_shine", 1f),
            ("opening_bag_lift", "opening_bag_lift", 1f), ("opening_bag_on", "opening_bag_on", 1f), ("opening_proud", "combo_4", .6f),
            ("opening_door", "opening_door_open", 1f), ("opening_run", "opening_run_steps_leave", 1f),
            // The day's start and end.
            ("day_birds", "day_morning_birds", .5f), ("day_door_open", "day_door_open", 1f), ("day_door_close", "day_door_close", 1f),
            ("step_floor", "step_floor", 1f), ("step_street_1", "step_street_1", 1f), ("step_street_2", "step_street_2", 1f),
            ("day_paper_fly", "day_paper_fly", 1f), ("day_paper_slap", "day_paper_slap", 1f),
            // Paying off the debt.
            ("step_street_mid_1", "step_street_1", .65f), ("step_street_mid_2", "step_street_2", .65f),
            ("step_street_far_1", "step_street_1", .35f), ("step_street_far_2", "step_street_2", .35f),
            ("ending_receipt_tear", "loading_tear", .12f), ("ending_clock_tick", "opening_count_tick", .8f), ("ending_foot_tap", "land_soft", .5f),
            ("ending_notice", "muscleman_notice", .6f), ("ending_fanfare", "tip_fanfare", 1f),
            ("ending_glint", "ending_glint", 1f), ("ending_gun_spin", "ending_gun_spin", 1f), ("ending_gun_cock", "ending_gun_cock", 1f), ("ending_money", "ending_money", 1f),
            ("ending_clock_fall", "ending_clock_fall", 1f), ("ending_soul", "ending_soul", 1f), ("ending_gun_empty", "ending_gun_empty", 1f),
            ("ending_coin_flick", "ending_coin_flick", 1f), ("ending_coin_head", "ending_coin_head", 1f), ("ending_coin_heap", "ending_coin_heap", 1f),
            ("ending_stamp", "ending_stamp", 1f), ("ending_fall", "ending_fall", 1f),
            // The stars of a finished delivery (RiderPhone.Stars, Tools/Audio/generate_star_sfx.py).
            ("star_1", "star_1", .55f), ("star_2", "star_2", .55f), ("star_3", "star_3", .55f),
        };

        [MenuItem("Tools/Delivery Rider/Audio/Assign Cinematic Sounds")]
        public static void Apply()
        {
            AssetDatabase.Refresh();
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioManagerSetup.SettingsPath);
            if (settings == null) throw new InvalidOperationException("Create audio settings first.");
            var clips = Sounds.Select(s => AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + s.file + ".wav")).ToArray();
            int missing = Array.IndexOf(clips, null);
            if (missing >= 0) throw new InvalidOperationException("Missing " + Folder + Sounds[missing].file + ".wav");
            var serialized = new SerializedObject(settings);
            var list = serialized.FindProperty("sfx");
            int added = 0;
            for (int i = 0; i < Sounds.Length; i++)
            {
                if (settings.Sfx.Any(s => s.Id == Sounds[i].id)) continue;
                var entry = list.GetArrayElementAtIndex(list.arraySize++);
                entry.FindPropertyRelative("id").stringValue = Sounds[i].id;
                entry.FindPropertyRelative("clip").objectReferenceValue = clips[i];
                entry.FindPropertyRelative("volume").floatValue = Sounds[i].volume;
                entry.FindPropertyRelative("pitch").floatValue = 1f;
                entry.FindPropertyRelative("minDistance").floatValue = 2f;
                entry.FindPropertyRelative("maxDistance").floatValue = 35f;
                entry.FindPropertyRelative("minimumInterval").floatValue = 0f;
                entry.FindPropertyRelative("persistAcrossScenes").boolValue = false;
                added++;
            }
            serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(settings);
            if (AudioManager.Instance != null) AudioManager.Instance.RefreshSettings();
            Debug.Log($"Cinematic sounds assigned: {added} added, {Sounds.Length - added} kept.", settings);
        }
    }
}
