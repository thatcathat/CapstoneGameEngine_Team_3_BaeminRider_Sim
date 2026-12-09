using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Growth plan v1: creates the growth settings asset (tree points, node values, vehicle ladder) and connects it to the
    // delivery session of both Myeongji scenes. Running it again changes nothing that is already connected.
    public static class GrowthTreeInstaller
    {
        private const string SettingsPath = "Assets/_Game/Settings/GrowthSettings.asset";
        private static readonly string[] ScenePaths =
        {
            "Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity",
            "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity",
        };

        [MenuItem("Delivery Rider/Apply Growth Tree (Both Myeongji Scenes)")]
        public static void Apply() => Debug.Log(Install());

        // -executeMethod DeliveryRider.Editor.GrowthTreeInstaller.Batch
        public static void Batch()
        {
            try { Debug.Log("[GrowthInstall] " + Install()); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var settings = AssetDatabase.LoadAssetAtPath<GrowthSettings>(SettingsPath);
            bool created = settings == null;
            if (created)
            {
                settings = ScriptableObject.CreateInstance<GrowthSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            int connected = 0;
            var previous = SceneManager.GetActiveScene();
            try
            {
                foreach (string path in ScenePaths)
                {
                    var scene = SceneManager.GetSceneByPath(path);
                    bool opened = !scene.isLoaded;
                    if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    try { if (Connect(scene, settings)) connected++; }
                    finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
                }
            }
            finally { if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); }
            AssetDatabase.SaveAssets();
            return $"Growth settings {(created ? "created" : "kept")} at {SettingsPath}; connected in {connected} scene(s), "
                + $"already connected in {ScenePaths.Length - connected}.";
        }

        private static bool Connect(Scene scene, GrowthSettings settings)
        {
            DeliverySession session = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                session = root.GetComponentInChildren<DeliverySession>(true);
                if (session != null) break;
            }
            if (session == null) throw new InvalidOperationException("No DeliverySession in " + scene.path);
            var data = new SerializedObject(session);
            var field = data.FindProperty("growthSettings");
            if (field.objectReferenceValue == settings) return false;
            field.objectReferenceValue = settings;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
            return true;
        }
    }
}
