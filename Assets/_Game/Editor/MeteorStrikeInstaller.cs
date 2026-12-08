using System;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Puts the meteor strike host (design doc 8.9) into the game scenes and links it to the session, the traffic and
    // road networks, the settings asset and the developer tools. Re-running keeps the tuned scene values.
    public static class MeteorStrikeInstaller
    {
        private const string SettingsPath = "Assets/_Game/Settings/MeteorStrikeSettings.asset";
        private const string SiteMaterialPath = "Assets/_Game/Art/Props/MeteorSite.mat";
        private const string SkyMaterialPath = "Assets/_Game/Art/Props/MeteorSky.mat";
        private const string Myeongji = "Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity";
        private const string Expanded = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";

        [MenuItem("Delivery Rider/Apply Meteor Strikes")]
        public static void Apply()
        {
            var scene = GameScenes.RequireActive();
            Debug.Log(Install(scene));
        }

        [MenuItem("Delivery Rider/Apply Meteor Strikes (Both Myeongji Scenes)")]
        // Both Myeongji scenes, then back to the scene that was open.
        public static void ApplyBoth()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string previous = SceneManager.GetActiveScene().path;
            Debug.Log(Install(EditorSceneManager.OpenScene(Myeongji, OpenSceneMode.Single)));
            Debug.Log(Install(EditorSceneManager.OpenScene(Expanded, OpenSceneMode.Single)));
            if (!Application.isBatchMode && !string.IsNullOrEmpty(previous) && previous != SceneManager.GetActiveScene().path)
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        public static string Install(Scene scene)
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            if (Array.IndexOf(GameScenes.Paths, scene.path) < 0) throw new InvalidOperationException("Open a game scene: " + scene.path);
            var report = new StringBuilder();

            var session = Find<DeliverySession>(scene);
            var traffic = Find<TrafficNetwork>(scene);
            var roads = Find<RoadNetwork>(scene);
            if (session == null || traffic == null || roads == null)
                throw new InvalidOperationException("The scene needs DeliverySession, TrafficNetwork and RoadNetwork.");

            var settings = AssetDatabase.LoadAssetAtPath<MeteorStrikeSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<MeteorStrikeSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
                report.AppendLine("created " + SettingsPath);
            }

            var settingsData = new SerializedObject(settings);
            settingsData.FindProperty("siteMaterial").objectReferenceValue = EnsureSiteMaterial();
            AssignVisibilityAssets(settingsData);
            settingsData.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);

            var host = Find<MeteorStrikeEvent>(scene);
            if (host == null)
            {
                var go = new GameObject("MeteorStrikeEvent");
                SceneManager.MoveGameObjectToScene(go, scene);
                host = go.AddComponent<MeteorStrikeEvent>();
            }
            var data = new SerializedObject(host);
            data.FindProperty("session").objectReferenceValue = session;
            data.FindProperty("traffic").objectReferenceValue = traffic;
            data.FindProperty("roads").objectReferenceValue = roads;
            data.FindProperty("settings").objectReferenceValue = settings;
            data.ApplyModifiedPropertiesWithoutUndo();

            var tools = Find<DevTools>(scene);
            if (tools != null)
            {
                var toolData = new SerializedObject(tools);
                toolData.FindProperty("meteorEvent").objectReferenceValue = host;
                toolData.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
            AssetDatabase.SaveAssets();
            report.AppendLine($"{scene.name}: {traffic.JunctionCount} junctions, meteor host wired, dev tools {(tools != null ? "linked" : "missing")}");
            return report.ToString();
        }

        // A real material asset referenced by the settings, so the Curved Lit shader and its variant are included in
        // the build. The site clones it and paints each piece at runtime.
        private static Material EnsureSiteMaterial()
        {
            var shader = Shader.Find(CurvedWorldInstaller.LitShader);
            if (shader == null) throw new InvalidOperationException(CurvedWorldInstaller.LitShader + " is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SiteMaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "MeteorSite" };
                material.SetColor("_BaseColor", Color.white);
                AssetDatabase.CreateAsset(material, SiteMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return material;
        }

        // Can also update the shared assets without opening or saving either game scene.
        [MenuItem("Delivery Rider/Update Meteor Visibility Assets")]
        public static void UpdateVisibilityAssets()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var settings = AssetDatabase.LoadAssetAtPath<MeteorStrikeSettings>(SettingsPath);
            if (settings == null) throw new InvalidOperationException("Apply Meteor Strikes first.");
            var data = new SerializedObject(settings);
            AssignVisibilityAssets(data);
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        private static void AssignVisibilityAssets(SerializedObject data)
        {
            var shader = Shader.Find("DeliveryRider/MeteorSky");
            if (shader == null) throw new InvalidOperationException("MeteorSky shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "MeteorSky" };
                AssetDatabase.CreateAsset(material, SkyMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            data.FindProperty("skyMaterial").objectReferenceValue = material;
            var clouds = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Materials/Cloud.mat");
            if (clouds == null || clouds.shader == null || clouds.shader.name != "DeliveryRider/Cloud")
                throw new InvalidOperationException("The existing Cloud material is missing or uses a different shader.");
            data.FindProperty("cloudMaterial").objectReferenceValue = clouds;
            var shapes = CloudShapes.LoadOrBuildDust();
            var shapeData = data.FindProperty("cloudPuffShapes");
            shapeData.arraySize = shapes.Length;
            for (int i = 0; i < shapes.Length; i++) shapeData.GetArrayElementAtIndex(i).objectReferenceValue = shapes[i];
            var smoke = CloudShapes.LoadOrBuildMeteorSmoke();
            var smokeData = data.FindProperty("warningSmokeShapes");
            smokeData.arraySize = smoke.Length;
            for (int i = 0; i < smoke.Length; i++) smokeData.GetArrayElementAtIndex(i).objectReferenceValue = smoke[i];
            if (data.FindProperty("warningGuideFont").objectReferenceValue == null)
                data.FindProperty("warningGuideFont").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset");
            if (data.FindProperty("warningGuideCard").objectReferenceValue == null)
                data.FindProperty("warningGuideCard").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/RoundedCard.png");
            EnsureSkyLayer();
        }

        private static void EnsureSkyLayer()
        {
            if (LayerMask.NameToLayer(MeteorWarningVisual.SkyLayerName) >= 0) return;
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                if (!string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) continue;
                layers.GetArrayElementAtIndex(i).stringValue = MeteorWarningVisual.SkyLayerName;
                tags.ApplyModifiedPropertiesWithoutUndo();
                // ProjectSettings managers need an explicit dirty mark and a project asset save.
                EditorUtility.SetDirty(tags.targetObject);
                AssetDatabase.SaveAssets();
                return;
            }
            throw new InvalidOperationException("No empty user layer for MeteorSky.");
        }

        private static T Find<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                // Preserved legacy maps stay in the scene, but must never supply the live road network.
                if (!root.activeInHierarchy) continue;
                var found = root.GetComponentInChildren<T>(false);
                if (found != null) return found;
            }
            return null;
        }
    }
}
