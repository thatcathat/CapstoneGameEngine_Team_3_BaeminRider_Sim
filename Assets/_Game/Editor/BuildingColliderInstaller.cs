using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Building details changed the look of the upper floors but left the colliders in their old shape. Each building
    // now collides with the mesh it shows, and the row outside the map edge gets colliders so the camera stays out of it.
    // Safe to run again: buildings that already match are skipped.
    public static class BuildingColliderInstaller
    {
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string MapPrefix = "MyeongjiMap";
        private const string BoundaryName = "BoundaryBuildings";
        private const string GroupPrefix = "Buildings";
        private const int BuildingCount = 220;
        private const int BoundaryCount = 85;

        // This building's look has openings in its ground-floor wall with nothing behind them. They stay closed.
        private const string OpenBuilding = "D_Expanded_040";
        private const string BlockName = "DoorwayBlock";
        private static readonly Vector3 BlockMin = new Vector3(-97.85f, 0f, 80.58f);   // in metres, before dividing by the building's scale
        private static readonly Vector3 BlockMax = new Vector3(-93.75f, 3.1f, 80.88f);

        [MenuItem("Delivery Rider/Fit Building Colliders")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Stop Play Mode and finish compilation first.");
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
                if (EditorSceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save scene changes first.");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath || EditorSceneManager.sceneCount != 1) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // Check everything before changing anything.
            var roots = scene.GetRootGameObjects();
            var buildings = roots.Where(r => r.name.StartsWith(MapPrefix, StringComparison.Ordinal))
                .SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true))
                .Where(f => f.sharedMesh != null && InBuildingGroup(f.transform)).ToArray();
            var boundaryRoot = roots.SingleOrDefault(r => r.name == BoundaryName);
            if (boundaryRoot == null) throw new InvalidOperationException("Missing " + BoundaryName + ".");
            var boundary = boundaryRoot.GetComponentsInChildren<MeshFilter>(true);
            if (buildings.Length != BuildingCount || boundary.Length != BoundaryCount)
                throw new InvalidOperationException($"Expected {BuildingCount} buildings and {BoundaryCount} edge buildings, found {buildings.Length} and {boundary.Length}. Nothing changed.");
            var broken = buildings.FirstOrDefault(f => f.GetComponents<MeshCollider>().Length != 1) ?? boundary.FirstOrDefault(f => f.sharedMesh == null);
            if (broken != null) throw new InvalidOperationException("Unexpected building setup: " + broken.name + ". Nothing changed.");
            var open = buildings.Single(f => f.name == OpenBuilding).transform;

            int fitted = 0, added = 0;
            foreach (var filter in buildings)
            {
                var collider = filter.GetComponent<MeshCollider>();
                if (collider.sharedMesh == filter.sharedMesh) continue;
                collider.sharedMesh = filter.sharedMesh;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
                fitted++;
            }
            foreach (var filter in boundary)
            {
                var collider = filter.GetComponent<MeshCollider>();
                if (collider == null) { collider = filter.gameObject.AddComponent<MeshCollider>(); added++; }
                collider.sharedMesh = filter.sharedMesh;
            }
            bool blocked = open.Find(BlockName) == null;
            if (blocked) AddBlock(open);

            if (fitted + added > 0 || blocked)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the building colliders.");
            }
            Debug.Log($"Building colliders: fitted {fitted} of {buildings.Length}, added {added} of {boundary.Length} at the map edge, " +
                $"{OpenBuilding} openings {(blocked ? "closed" : "already closed")}. Play Mode not started.");
        }

        private static bool InBuildingGroup(Transform t)
        {
            for (t = t.parent; t != null; t = t.parent)
                if (t.name.StartsWith(GroupPrefix, StringComparison.Ordinal)) return true;
            return false;
        }

        private static void AddBlock(Transform building)
        {
            var block = new GameObject(BlockName) { layer = building.gameObject.layer };
            block.transform.SetParent(building, false);
            var scale = building.localScale;
            var min = new Vector3(BlockMin.x / scale.x, BlockMin.y / scale.y, BlockMin.z / scale.z);
            var max = new Vector3(BlockMax.x / scale.x, BlockMax.y / scale.y, BlockMax.z / scale.z);
            var box = block.AddComponent<BoxCollider>();
            box.center = (min + max) * 0.5f;
            box.size = max - min;
        }
    }
}
