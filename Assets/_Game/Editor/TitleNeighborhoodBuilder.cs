using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // The title shows a scenery-only copy of the game map. Run the menu again after the map changes; the title's receipt
    // and light stay as they are, and the camera shots come from ReceiptTitleInstaller.
    public static class TitleNeighborhoodBuilder
    {
        private const string TitlePath = "Assets/_Game/Scenes/TitleScene.unity";
        private const string GamePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string PrefabPath = "Assets/_Game/Prefabs/UI/TitleNeighborhood.prefab";
        private const string MapFolder = "Assets/_Game/Prefabs/Myeongji/";
        private const string SkyPath = "Assets/_Game/Art/Materials/Sky.mat";
        private const string RootName = "TitleNeighborhood", SunName = "TitleSun";

        [MenuItem("Delivery Rider/Refresh Title Neighborhood")]
        public static void Refresh()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Refresh the title in edit mode after compiling.");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string before = SceneManager.GetActiveScene().path;
            var title = EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
            var old = title.GetRootGameObjects().Single(g => g.name == RootName);
            var sun = old.transform.Find(SunName);
            if (sun != null) sun.SetParent(null, true);
            Object.DestroyImmediate(old);
            var root = Build(title);
            if (sun != null) sun.SetParent(root.transform, true);
            UseGameSky(title);
            var controller = title.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TitleEnvironmentCamera>(true)).Single();
            ReceiptTitleInstaller.ApplyShots(controller, controller.GetComponent<Camera>());
            EditorSceneManager.MarkSceneDirty(title);
            if (!EditorSceneManager.SaveScene(title)) throw new InvalidOperationException("Could not save the title scene.");
            Debug.Log($"Title neighborhood refreshed: {root.GetComponentsInChildren<Renderer>(true).Length} renderers from "
                + string.Join(", ", root.transform.Cast<Transform>().Where(t => t != sun).Select(t => t.name)), root);
            if (!string.IsNullOrEmpty(before) && before != TitlePath) EditorSceneManager.OpenScene(before, OpenSceneMode.Single);
        }

        // Copies every visible piece of the game map, whatever it is called today, into the title scene and its prefab.
        internal static GameObject Build(Scene title)
        {
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, title);
            var game = SceneManager.GetSceneByPath(GamePath);
            bool opened = !game.IsValid() || !game.isLoaded;
            if (opened) game = EditorSceneManager.OpenScene(GamePath, OpenSceneMode.Additive);
            try
            {
                var pieces = game.GetRootGameObjects().Where(IsScenery).ToArray();
                if (pieces.Length == 0) throw new InvalidOperationException("The game scene has no map pieces.");
                foreach (var piece in pieces)
                {
                    var copy = Object.Instantiate(piece);
                    copy.name = piece.name;
                    SceneManager.MoveGameObjectToScene(copy, title);
                    copy.transform.SetParent(root.transform, true);
                    Strip(copy);
                }
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(game, true);
                SceneManager.SetActiveScene(title);
            }
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.AutomatedAction);
            return root;
        }

        private static bool IsScenery(GameObject piece)
            => piece.activeSelf && (piece.name == "BoundaryBuildings"
                || PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(piece).StartsWith(MapFolder, StringComparison.Ordinal));

        private static void Strip(GameObject copy)
        {
            foreach (var part in copy.GetComponentsInChildren<Transform>(true).Where(t => t != null && !t.gameObject.activeSelf).ToArray())
                if (part != null) Object.DestroyImmediate(part.gameObject);
            foreach (var component in copy.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component is Transform || component is MeshFilter || component is Renderer
                    || component is Light || component is LODGroup || component is Animator) continue;
                Object.DestroyImmediate(component);
            }
            foreach (var filter in copy.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && !EditorUtility.IsPersistent(filter.sharedMesh))
                    throw new InvalidOperationException("Background mesh must be a saved asset: " + filter.name);
        }

        private static void UseGameSky(Scene title)
        {
            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (sky == null) throw new InvalidOperationException("Missing " + SkyPath);
            RenderSettings.skybox = sky;
            foreach (var camera in title.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>(true)))
            {
                camera.clearFlags = CameraClearFlags.Skybox;
                EditorUtility.SetDirty(camera);
            }
        }
    }
}
