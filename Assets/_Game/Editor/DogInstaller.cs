using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class DogInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/Dog.prefab";
        [MenuItem("Delivery Rider/Apply Dog Hazard")]
        public static void Apply() => Debug.Log(ApplyToScene(GameScenes.RequireActive()));
        public static string ApplyToScene(Scene scene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var planner = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<HazardPlanner>(true)).Single();
            var data = new SerializedObject(planner);
            var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var places = candidates.Candidates.Where(c => c.type != "dog").ToList();
            AppendCandidates(places);
            if (!places.Any(c => c.type == "dog")) throw new InvalidOperationException("No dog candidates.");
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates);
            var kinds = settings.Kinds.ToList();
            var kind = kinds.FirstOrDefault(k => k.type == "dog");
            if (kind == null)
            {
                kind = new HazardSpawnSettings.Kind { type = "dog", role = HazardRole.Object, unlockDay = 1, countPerDay = new[] { 3 } };
                kinds.Add(kind);
            }
            kind.prefab = CreatePrefab();
            settings.Configure(kinds.ToArray()); EditorUtility.SetDirty(settings);
            RegisterAudio();
            AssetDatabase.SaveAssets();
            return $"{scene.name}: dog pattern installed; {places.Count(c => c.type == "dog")} candidates; day-one whole-map target {kind.Count(1)} (test value).";
        }
        public static void AppendCandidates(List<HazardCandidate> places)
        {
            foreach (var source in places.Where(c => c.type == "hydrant").ToArray())
            { var copy = source; copy.type = "dog"; places.Add(copy); }
        }
        public static GameObject CreatePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            AnimalModelInstaller.Build("Dog", 1f, 4f);
            var root = new GameObject("Dog"); root.SetActive(false);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Animals/DogVisual.prefab"));
                visual.transform.SetParent(root.transform, false);
                var hazard = root.AddComponent<DogHazard>();
                var data = new SerializedObject(hazard);
                data.FindProperty("model").objectReferenceValue = visual.GetComponent<AnimalModelVisual>();
                data.FindProperty("head").objectReferenceValue = visual.GetComponentsInChildren<Transform>(true).First(t => t.name == "Head" && t.GetComponent<Renderer>() == null);
                data.FindProperty("monkeyReference").objectReferenceValue = MonkeyInstaller.CreatePrefab().GetComponent<MonkeyHazard>();
                data.ApplyModifiedPropertiesWithoutUndo(); root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static void RegisterAudio()
        {
            var settings = Resources.Load<GameAudioSettings>(AudioManager.SettingsResource);
            if (settings == null) throw new InvalidOperationException("Audio settings missing.");
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Game/Sound/SoundEffect/dog_bark2.mp3");
            if (clip == null) throw new InvalidOperationException("Existing dog bark clip missing.");
            var data = new SerializedObject(settings); var sounds = data.FindProperty("sfx");
            for (int i = 0; i < sounds.arraySize; i++)
                if (sounds.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == "dog_bark") return;
            var entry = sounds.GetArrayElementAtIndex(sounds.arraySize++);
            entry.FindPropertyRelative("id").stringValue = "dog_bark";
            entry.FindPropertyRelative("clip").objectReferenceValue = clip;
            entry.FindPropertyRelative("volume").floatValue = 0.05f;
            entry.FindPropertyRelative("pitch").floatValue = 1f;
            entry.FindPropertyRelative("minDistance").floatValue = 4f;
            entry.FindPropertyRelative("maxDistance").floatValue = 35f;
            entry.FindPropertyRelative("minimumInterval").floatValue = 0f;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
