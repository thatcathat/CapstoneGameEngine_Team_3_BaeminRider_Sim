using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class DeliveryComicUiInstaller
    {
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string Art = "Assets/_Game/Art/UI/DeliveryComics/";
        private static readonly string[] Kinds = { "Collision", "Fall", "Melon", "Water", "Chicken", "Pigeon", "Punch", "Truck", "Duck", "Crowd", "Air",
            "Dinosaur", "Banana", "Dog", "Monkey", "SkyDancer", "Tire" };
        // The first kinds have three words each; the later ones (user choice 2026-12-11) have one.
        private const int ThreeWordKinds = 11;

        [MenuItem("Delivery Rider/Apply Comic HUD")]
        public static void Apply() => Debug.Log(InstallCurrent());

        public static string InstallCurrent()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) throw new InvalidOperationException("Open the expanded Myeongji scene.");
            var phone = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<RiderPhone>(true)).Single();
            Configure(phone);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the comic UI.");
            return "Saved expanded scene: top guide 560x68 at 16px, no compass, event-hit comic reactions only, 39 comic words in 17 groups. No Play mode entered.";
        }

        public static void Configure(RiderPhone phone)
        {
            var data = new SerializedObject(phone);
            data.FindProperty("enableSituationHud").boolValue = true;
            data.FindProperty("objectiveTop").floatValue = 16f;
            data.FindProperty("comicSeconds").floatValue = 1.05f;
            data.FindProperty("comicScale").floatValue = 0.78f;
            data.FindProperty("comicRepeatGap").floatValue = 0.22f;
            var sets = data.FindProperty("comicSets");
            sets.arraySize = Kinds.Length;
            for (int i = 0; i < Kinds.Length; i++)
            {
                var set = sets.GetArrayElementAtIndex(i);
                var kind = set.FindPropertyRelative("kind");
                int enumIndex = Array.IndexOf(kind.enumNames, Kinds[i]);
                if (enumIndex < 0) throw new InvalidOperationException("Unknown comic kind " + Kinds[i]);
                kind.enumValueIndex = enumIndex;
                var variants = set.FindPropertyRelative("variants");
                variants.arraySize = i < ThreeWordKinds ? 3 : 1;
                for (int j = 0; j < variants.arraySize; j++)
                {
                    string path = Art + Kinds[i].ToLowerInvariant() + "_" + (j + 1) + ".png";
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new InvalidOperationException("Missing comic image: " + path);
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    var settings = new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);
                    settings.spriteMeshType = SpriteMeshType.FullRect;
                    importer.SetTextureSettings(settings);
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.maxTextureSize = 1024;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.SaveAndReimport();
                    variants.GetArrayElementAtIndex(j).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(path)
                        ?? throw new InvalidOperationException("Not imported as sprite: " + path);
                }
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            RemoveCompass(phone.gameObject.scene);
            EditorUtility.SetDirty(phone);
        }

        // Keep repeated UI installation from bringing the removed direction bar back.
        public static int RemoveCompass(Scene scene)
        {
            var guides = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<CompassBar>(true)).ToArray();
            foreach (var guide in guides)
            {
                if (guide.transform.parent == null && guide.name == "CompassBar") Undo.DestroyObjectImmediate(guide.gameObject);
                else
                {
                    var canvas = guide.transform.Find("CompassCanvas");
                    if (canvas != null) Undo.DestroyObjectImmediate(canvas.gameObject);
                    Undo.DestroyObjectImmediate(guide);
                }
            }
            return guides.Length;
        }
    }
}
