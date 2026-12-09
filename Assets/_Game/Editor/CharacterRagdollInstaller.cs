using System;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    public static class CharacterRagdollInstaller
    {
        private const string Folder = "Assets/_Game/Prefabs/Characters/";
        [MenuItem("Delivery Rider/Apply NPC Ragdolls")]
        public static void Apply() => Debug.Log(Install());
        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            foreach (string name in new[] { "Npc1", "Npc2", "Npc3", "Npc4", "Npc5", "Doll_Anim" })
            {
                string path = Folder + name + "Visual.prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Configure(root);
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new InvalidOperationException("Could not save " + path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            return "Ragdolls connected to Npc1~5 and the celebrity. " + RecipientModelInstaller.InstallAll();
        }
        public static void Configure(GameObject root)
        {
            var visual = root.GetComponentInChildren<CharacterModelVisual>();
            var animator = root.GetComponentInChildren<Animator>();
            if (visual == null || animator == null || !animator.isHuman) return;
            var ragdoll = root.GetComponent<CharacterRagdoll>();
            if (ragdoll == null) ragdoll = root.AddComponent<CharacterRagdoll>();
            ragdoll.Configure(animator); visual.ConfigureRagdoll(ragdoll);
        }
    }
}
