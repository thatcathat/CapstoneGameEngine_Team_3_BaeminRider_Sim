using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Growth v2 node icons: makes every node's PNG in Art/UI/GrowthIcons (file name = node key) a single sprite without
    // mipmaps, like the DeliveryIcons, and fills Resources/GrowthIconSet.asset with one icon per node. Run it again
    // after adding or redrawing an icon; it changes nothing that is already right.
    public static class GrowthIconInstaller
    {
        private const string Folder = "Assets/_Game/Art/UI/GrowthIcons/";
        private const string SetPath = "Assets/_Game/Resources/GrowthIconSet.asset";

        [MenuItem("Delivery Rider/Apply Growth Icons")]
        public static void Apply() => Debug.Log("[GrowthIcons] " + Install());

        // -executeMethod DeliveryRider.Editor.GrowthIconInstaller.Batch
        public static void Batch()
        {
            try { Debug.Log("[GrowthIcons] " + Install()); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var entries = new List<GrowthIconSet.Entry>();
            var missing = new List<string>();
            int reimported = 0;
            for (int i = 0; i < GrowthTree.NodeCount; i++)
            {
                var info = GrowthTree.Info((GrowthNode)i);
                string path = Folder + info.Key + ".png";
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) { missing.Add(info.Name); continue; }
                if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single
                    || importer.mipmapEnabled || !importer.alphaIsTransparency)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.mipmapEnabled = false;
                    importer.alphaIsTransparency = true;
                    importer.SaveAndReimport();
                    reimported++;
                }
                entries.Add(new GrowthIconSet.Entry { key = info.Key, icon = AssetDatabase.LoadAssetAtPath<Sprite>(path) });
            }
            if (missing.Count > 0) throw new InvalidOperationException("Missing icons: " + string.Join(", ", missing));
            var set = AssetDatabase.LoadAssetAtPath<GrowthIconSet>(SetPath);
            bool created = set == null;
            if (created)
            {
                set = ScriptableObject.CreateInstance<GrowthIconSet>();
                AssetDatabase.CreateAsset(set, SetPath);
            }
            set.SetIcons(entries.ToArray());
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            return $"{entries.Count} icons ({reimported} set to sprite) in {SetPath} ({(created ? "created" : "updated")}).";
        }
    }
}
