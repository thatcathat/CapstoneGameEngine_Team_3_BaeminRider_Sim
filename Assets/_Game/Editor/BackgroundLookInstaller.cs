using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.EditorTools
{
    public static class BackgroundLookInstaller
    {
        public const string GameScene = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        public const string TitleScene = "Assets/_Game/Scenes/TitleScene.unity";
        public const string SettingsPath = "Assets/_Game/Settings/MyeongjiBackgroundLook.asset";
        private const string DustMaterialPath = "Assets/_Game/Art/Myeongji/BackgroundLook/SunlitDust.mat";

        [MenuItem("Delivery Rider/Apply Approved Background Look")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Apply the background in edit mode after compiling.");
            if (EditorSceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Save the open scene before applying background settings.");
            var toon = Shader.Find("DeliveryRider/Background Toon");
            var outline = Shader.Find("Hidden/DeliveryRider/BackgroundOutline");
            var dustShader = Shader.Find("DeliveryRider/SunlitDust");
            if (toon == null || outline == null || dustShader == null) throw new InvalidOperationException("Background shaders must be imported first.");
            foreach (var shader in new[] { toon, outline, dustShader })
                if (ShaderUtil.GetShaderMessages(shader).Any(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error))
                    throw new InvalidOperationException("Shader compile errors: " + shader.name);
            var settings = AssetDatabase.LoadAssetAtPath<BackgroundLookSettings>(SettingsPath);
            if (settings == null) { settings = ScriptableObject.CreateInstance<BackgroundLookSettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != GameScene) scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects().Where(r => r.activeSelf && (r.name.StartsWith("MyeongjiMap") || r.name == "BoundaryBuildings")).ToArray();
            var title = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/UI/TitleNeighborhood.prefab");
            var materials = roots.SelectMany(r => r.GetComponentsInChildren<Renderer>(true)).SelectMany(r => r.sharedMaterials)
                .Concat(title.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials))
                .Where(IsBackgroundMaterial).Distinct().ToArray();
            foreach (var material in materials)
            {
                int queue = new SerializedObject(material).FindProperty("m_CustomRenderQueue").intValue;
                Undo.RecordObject(material, "Apply background toon material");
                material.shader = toon; material.renderQueue = queue;
                EditorUtility.SetDirty(material);
            }
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            var feature = renderer.rendererFeatures.OfType<BackgroundOutlineFeature>().SingleOrDefault();
            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<BackgroundOutlineFeature>(); feature.name = "Background Outlines";
                AssetDatabase.AddObjectToAsset(feature, renderer); renderer.rendererFeatures.Add(feature);
            }
            var featureData = new SerializedObject(feature);
            Link(featureData, "shader", outline); featureData.ApplyModifiedPropertiesWithoutUndo();
            feature.SetActive(true); feature.Create(); EditorUtility.SetDirty(feature); EditorUtility.SetDirty(renderer); renderer.SetDirty();
            var dustMaterial = MakeDustMaterial(dustShader);
            ConfigureScene(scene, settings, dustMaterial, true);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            scene = EditorSceneManager.OpenScene(TitleScene, OpenSceneMode.Single);
            ConfigureScene(scene, settings, dustMaterial, false);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        }

        private static bool IsBackgroundMaterial(Material material)
            => material != null && (material.shader.name == "DeliveryRider/Curved Lit" || material.shader.name == "DeliveryRider/Background Toon")
            && AssetDatabase.GetAssetPath(material).StartsWith("Assets/_Game/Art/Myeongji/")
            && !material.name.StartsWith("PED_") && !material.name.StartsWith("ST_SignalRed")
            && !material.name.StartsWith("ST_SignalGreen") && !material.name.StartsWith("ST_SignalAmber")
            && material.name != "PickupPoint" && material.name != "DeliveryPoint";
        private static void Link(SerializedObject data, string field, Object value) => data.FindProperty(field).objectReferenceValue = value;

        private static Material MakeDustMaterial(Shader shader)
        {
            string folder = "Assets/_Game/Art/Myeongji/BackgroundLook";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/_Game/Art/Myeongji", "BackgroundLook");
            var material = AssetDatabase.LoadAssetAtPath<Material>(DustMaterialPath);
            if (material != null) return material;
            material = new Material(shader) { name = "SunlitDust" };
            material.SetColor("_Tint", new Color(1f,0.88f,0.62f,0.22f));
            AssetDatabase.CreateAsset(material, DustMaterialPath); return material;
        }
        private static void ConfigureScene(Scene scene, BackgroundLookSettings settings, Material dustMaterial, bool gameplay)
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "BackgroundAppearance");
            if (root == null) { root = new GameObject("BackgroundAppearance"); SceneManager.MoveGameObjectToScene(root, scene); }
            var look = root.GetComponent<BackgroundLook>();
            if (look == null) look = root.AddComponent<BackgroundLook>();
            var data = new SerializedObject(look); Link(data, "settings", settings);
            if (gameplay)
            {
                var session = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DeliverySession>(true)).Single();
                var existing = root.transform.Find("SunlitDust");
                var particle = existing != null ? existing.GetComponent<ParticleSystem>() : null;
                if (particle == null)
                {
                    var item = new GameObject("SunlitDust"); item.transform.SetParent(root.transform, false);
                    item.transform.position = session.Player.position + Vector3.up * 3f;
                    particle = item.AddComponent<ParticleSystem>();
                    ConfigureDust(particle, dustMaterial);
                }
                Link(data, "dustCenter", session.Player); Link(data, "dust", particle);
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void ConfigureDust(ParticleSystem system, Material material)
        {
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.duration = 20f; main.loop = true; main.prewarm = true; main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.useUnscaledTime = false;
            main.maxParticles = 140; main.startLifetime = new ParticleSystem.MinMaxCurve(10f,18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f,0.07f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f,0.08f);
            main.startColor = Color.white; main.gravityModifier = 0f;
            var emission = system.emission; emission.enabled = true; emission.rateOverTime = 4f;
            var shape = system.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(32f,8f,32f);
            var velocity = system.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = 0.08f; velocity.y = 0.035f; velocity.z = 0.025f;
            var noise = system.noise; noise.enabled = true; noise.strength = 0.06f; noise.frequency = 0.14f; noise.quality = ParticleSystemNoiseQuality.Low;
            var alpha = new Gradient();
            alpha.SetKeys(new[] {new GradientColorKey(Color.white,0f),new GradientColorKey(Color.white,1f)},
                new[] {new GradientAlphaKey(0f,0f),new GradientAlphaKey(1f,0.15f),new GradientAlphaKey(1f,0.75f),new GradientAlphaKey(0f,1f)});
            var lifetime = system.colorOverLifetime; lifetime.enabled = true; lifetime.color = alpha;
            var renderer = system.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard; renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        }
    }
}
