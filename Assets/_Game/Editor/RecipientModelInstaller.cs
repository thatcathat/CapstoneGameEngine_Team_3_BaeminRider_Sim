using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class RecipientModelInstaller
    {
        [MenuItem("Delivery Rider/Apply Recipient Models")]
        public static void Apply() => Debug.Log(InstallAll());
        public static string InstallAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var previous = SceneManager.GetActiveScene(); int count = 0;
            try
            {
                foreach (string path in GameScenes.Paths)
                {
                    var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
                    if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    try
                    {
                        foreach (var resident in scene.GetRootGameObjects().Where(r => r.activeInHierarchy)
                            .SelectMany(r => r.GetComponentsInChildren<DeliveryResident>(true)))
                        {
                            if (!ActorModelInstaller.ConfigureRecipient(resident))
                                throw new InvalidOperationException("Apply Actor Models first: Npc1~5 visuals are missing.");
                            count++;
                        }
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + path);
                    }
                    finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
                }
            }
            finally { if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); }
            return $"{count} recipients connected to the five pedestrian models; delivery roots, colliders and labels preserved.";
        }
    }
}
