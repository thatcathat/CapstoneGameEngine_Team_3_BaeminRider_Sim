using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class BananaPeelInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/BananaPeel.prefab";
        private const string MeshPath = "Assets/_Game/Art/Props/BananaPeel.asset";

        public static HazardSpawnSettings.Kind CreateKind() => new HazardSpawnSettings.Kind
        {
            type = BananaPeelHazard.Type, prefab = CreatePrefab(), role = HazardRole.Object,
            unlockDay = 1, countPerDay = new[] { 6 },
        };

        [MenuItem("Delivery Rider/Apply Banana Peel (Game Scenes)")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var results = new List<string>();
            foreach (string path in GameScenes.Paths)
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool openTemporarily = !scene.isLoaded;
                if (openTemporarily) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try { results.Add(ApplyToScene(scene)); }
                finally { if (openTemporarily) EditorSceneManager.CloseScene(scene, true); }
            }
            return string.Join("; ", results);
        }

        public static string ApplyToScene(Scene scene)
        {
            var planner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HazardPlanner>(true)).Single();
            var data = new SerializedObject(planner);
            var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var places = candidates.Candidates.ToList();
            AppendCandidates(places);
            int count = places.Count(c => c.type == BananaPeelHazard.Type);
            if (count == 0) throw new InvalidOperationException("No sidewalk banana peel sites in " + scene.name);
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates);

            var kinds = settings.Kinds.ToList();
            var kind = kinds.FirstOrDefault(k => k.type == BananaPeelHazard.Type);
            if (kind == null) kinds.Add(CreateKind());
            else kind.prefab = CreatePrefab();
            settings.Configure(kinds.ToArray());
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(candidates);
            AssetDatabase.SaveAssetIfDirty(settings);
            return $"{scene.name}: {count} sidewalk banana peel candidates";
        }

        public static void AppendCandidates(List<HazardCandidate> places)
        {
            places.RemoveAll(c => c.type == BananaPeelHazard.Type);
            // Hydrants are baked past the kerb with clearance from buildings and junctions. Never use alley sites.
            foreach (var source in places.Where(c => c.type == "hydrant" && !c.alley).ToArray())
            {
                var copy = source;
                copy.type = BananaPeelHazard.Type;
                places.Add(copy);
            }
        }

        public static GameObject CreatePrefab()
        {
            var yellow = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/FourDistrict/DuckYellow.mat");
            if (yellow == null) throw new InvalidOperationException("Banana peel material missing.");
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null)
            {
                var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                try
                {
                    foreach (var renderer in contents.GetComponentsInChildren<Renderer>(true))
                    {
                        var materials = renderer.sharedMaterials;
                        for (int i = 0; i < materials.Length; i++) materials[i] = yellow;
                        renderer.sharedMaterials = materials;
                    }
                    return PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath)
                        ?? throw new InvalidOperationException("Could not update banana peel prefab.");
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
            var root = new GameObject("BananaPeel");
            root.SetActive(false);
            try
            {
                root.AddComponent<BananaPeelHazard>();
                var volume = root.GetComponent<BoxCollider>();
                volume.isTrigger = true;
                volume.center = new Vector3(0f, 0.18f, 0f);
                volume.size = new Vector3(1f, 0.3f, 1f);
                root.AddComponent<MeshFilter>().sharedMesh = CreateMesh();
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new[] { yellow, yellow };
                var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stem.name = "Stem";
                stem.transform.SetParent(root.transform, false);
                stem.transform.localPosition = new Vector3(0f, 0.23f, 0f);
                stem.transform.localScale = new Vector3(0.07f, 0.08f, 0.07f);
                stem.GetComponent<MeshRenderer>().sharedMaterial = yellow;
                UnityEngine.Object.DestroyImmediate(stem.GetComponent<Collider>());
                root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath)
                    ?? throw new InvalidOperationException("Could not save banana peel prefab.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static Mesh CreateMesh()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (existing != null) return existing;
            // Three short, folded leaves resting on the pavement.
            float[] reach = { 0f, 0.14f, 0.34f, 0.5f };
            float[] height = { 0.19f, 0.1f, 0.065f, 0.09f };
            float[] width = { 0.035f, 0.11f, 0.085f, 0.005f };
            var vertices = new Vector3[72];
            var inner = new List<int>();
            var outer = new List<int>();
            for (int leaf = 0; leaf < 3; leaf++)
            {
                var rotation = Quaternion.Euler(0f, leaf * 120f, 0f);
                int start = leaf * 24;
                for (int row = 0; row < 4; row++)
                    for (int x = 0; x < 3; x++)
                    {
                        int i = start + row * 3 + x;
                        float ridge = x == 1 ? 0.025f : 0f;
                        vertices[i] = rotation * new Vector3((x - 1) * width[row], height[row] + ridge, reach[row]);
                        vertices[i + 12] = vertices[i] - Vector3.up * 0.02f;
                    }
                for (int row = 0; row < 3; row++)
                {
                    for (int x = 0; x < 2; x++)
                    {
                        int i = start + row * 3 + x;
                        Quad(inner, i, i + 3, i + 4, i + 1);
                        Quad(outer, i + 12, i + 13, i + 16, i + 15);
                    }
                    int left = start + row * 3, right = left + 2;
                    Quad(outer, left, left + 12, left + 15, left + 3);
                    Quad(outer, right, right + 3, right + 15, right + 12);
                }
                Quad(outer, start, start + 2, start + 14, start + 12);
                Quad(outer, start + 9, start + 21, start + 23, start + 11);
            }
            var mesh = new Mesh { name = "Banana peel", vertices = vertices, subMeshCount = 2 };
            mesh.SetTriangles(inner, 0);
            mesh.SetTriangles(outer, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, MeshPath);
            return mesh;

            void Quad(List<int> triangles, int a, int b, int c, int d)
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(a); triangles.Add(c); triangles.Add(d);
            }
        }
    }
}
