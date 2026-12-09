using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class WetMudInstaller
    {
        private const string PrefabPath = "Assets/_Game/Prefabs/Hazards/WetMud.prefab";
        private const string BarricadePath = "Assets/_Game/Prefabs/Hazards/WetMudBarricade.prefab";
        private const string MaterialPath = "Assets/_Game/Art/Roads/WetMud.mat";
        private const string TexturePath = "Assets/_Game/Art/Roads/WetMud.png";
        private const float ImportedSidewalkReach = 2f;

        public static HazardSpawnSettings.Kind CreateKind() => new HazardSpawnSettings.Kind
        {
            type = WetMudHazard.Type, prefab = CreatePrefab(), role = HazardRole.Object,
            unlockDay = 1, countPerDay = new[] { 4 },
        };

        [MenuItem("Delivery Rider/Apply Wet Mud (Game Scenes)")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var results = new List<string>();
            foreach (string path in GameScenes.Paths)
            {
                Scene scene = SceneManager.GetSceneByPath(path);
                bool openTemporarily = !scene.isLoaded;
                if (openTemporarily) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try { results.Add($"{scene.name}: {ApplyToScene(scene)} candidates"); }
                finally { if (openTemporarily) EditorSceneManager.CloseScene(scene, true); }
            }
            return string.Join("; ", results);
        }

        public static int ApplyToScene(Scene scene)
        {
            var planner = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HazardPlanner>(true)).Single();
            var data = new SerializedObject(planner);
            var ground = (RoadNetwork)data.FindProperty("ground").objectReferenceValue;
            var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var places = candidates.Candidates.Where(c => c.type != WetMudHazard.Type).ToList();
            int added = AppendCandidates(places, candidates.Spots, ground);
            if (added == 0) throw new InvalidOperationException("No straight road sites for wet mud in " + scene.name);
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates);

            var kinds = settings.Kinds.ToList();
            var kind = kinds.FirstOrDefault(k => k.type == WetMudHazard.Type);
            if (kind == null) kinds.Add(CreateKind());
            else if (kind.prefab == null) kind.prefab = CreatePrefab();
            settings.Configure(kinds.ToArray());
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(candidates);
            AssetDatabase.SaveAssetIfDirty(settings);
            return added;
        }

        public static int AppendCandidates(List<HazardCandidate> places, IReadOnlyList<HazardCandidates.Spot> spots, RoadNetwork ground)
        {
            var roads = ground.Roads.ToArray();
            foreach (var road in roads) road.UpdateFootprint();
            var straightRoads = places.Where(c => c.type == "duck" && !c.alley && c.spot >= 0 && c.spot < spots.Count)
                .GroupBy(c => c.spot).Select(group => group.First()).ToArray();
            int added = 0;
            foreach (var source in straightRoads)
            {
                var centre = ground.OnGround(spots[source.spot].position, 0f);
                var along = Vector3.ProjectOnPlane(source.rotation * Vector3.forward, Vector3.up).normalized;
                var road = roads.Where(r => r.Kind == RoadKind.Main && r.FootprintContains(centre, 0f))
                    .OrderBy(r => r.DistanceToCentre(centre)).FirstOrDefault();
                if (road == null || along == Vector3.zero || road.DistanceToCentre(centre) > 0.75f) continue;
                var start = centre - along * (WetMudHazard.HalfLength + 0.5f);
                var end = centre + along * (WetMudHazard.HalfLength + 0.5f);
                if (road.DistanceToCentre(start) > 0.65f || road.DistanceToCentre(end) > 0.65f ||
                    ground.InsideOtherCarriageway(road, start, 0.5f) || ground.InsideOtherCarriageway(road, centre, 0.5f) ||
                    ground.InsideOtherCarriageway(road, end, 0.5f)) continue;

                // Imported Myeongji splines describe the road only; use the same sidewalk reach as the duck crossing.
                float sidewalkWidth = road.SidewalkWidth > 0f ? road.SidewalkWidth : ImportedSidewalkReach;
                places.Add(new HazardCandidate
                {
                    type = WetMudHazard.Type, spot = source.spot, position = centre,
                    rotation = Quaternion.LookRotation(along), halfWidth = road.HalfWidth + sidewalkWidth,
                });
                added++;
            }
            return added;
        }

        private static GameObject CreatePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null)
            {
                var data = new SerializedObject(existing.GetComponent<WetMudHazard>());
                if (data.FindProperty("barricadePrefab").objectReferenceValue != null) return existing;
                var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                try
                {
                    AssignBarricade(contents.GetComponent<WetMudHazard>());
                    return PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath) ?? throw new InvalidOperationException("Could not link the barricade.");
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
            }
            var root = new GameObject("WetMud");
            try
            {
                AssignBarricade(root.AddComponent<WetMudHazard>());
                var renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = CreateMaterial();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) ?? throw new InvalidOperationException("Could not save wet mud prefab.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static string InstallBarricades()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var mud = CreatePrefab();
            var data = new SerializedObject(mud.GetComponent<WetMudHazard>());
            var barricade = (Rigidbody)data.FindProperty("barricadePrefab").objectReferenceValue;
            if (mud.GetComponent<Collider>() != null || barricade == null || barricade.isKinematic ||
                barricade.GetComponentsInChildren<BoxCollider>().Length != 5)
                throw new InvalidOperationException("Unexpected wet mud or barricade physics.");
            return $"Wet mud linked to dynamic barricade prefab (mass {barricade.mass:0.0} kg).";
        }

        private static void AssignBarricade(WetMudHazard hazard)
        {
            var data = new SerializedObject(hazard);
            data.FindProperty("barricadePrefab").objectReferenceValue = CreateBarricade();
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Rigidbody CreateBarricade()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(BarricadePath);
            if (existing != null) return existing.GetComponent<Rigidbody>();
            var orange = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/FourDistrict/BeakOrange.mat");
            var white = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/FourDistrict/ChickenWhite.mat");
            var rubber = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Art/Props/TireRubber.mat");
            var root = new GameObject("WetMudBarricade");
            try
            {
                var body = root.AddComponent<Rigidbody>();
                body.mass = 2.5f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.angularDamping = 0.35f;

                AddBarricadePart(root.transform, "Warning board", new Vector3(0f, 0.73f, 0f),
                    new Vector3(1.45f, 0.30f, 0.10f), orange);
                for (int side = -1; side <= 1; side += 2)
                {
                    AddBarricadePart(root.transform, "Leg", new Vector3(side * 0.52f, 0.34f, 0f),
                        new Vector3(0.09f, 0.62f, 0.085f), orange);
                    AddBarricadePart(root.transform, "Foot", new Vector3(side * 0.52f, 0.025f, 0f),
                        new Vector3(0.22f, 0.05f, 0.29f), rubber);
                    for (int i = 0; i < 4; i++)
                        AddBarricadePart(root.transform, "Reflector", new Vector3((i - 1.5f) * 0.32f, 0.73f, side * 0.052f),
                            new Vector3(0.105f, 0.285f, 0.006f), white, side * 33f);
                }
                // The light frame and high centre of mass let a push tip it onto its narrow feet.
                body.centerOfMass = new Vector3(0f, 0.68f, 0f);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, BarricadePath)
                    ?? throw new InvalidOperationException("Could not save barricade prefab.");
                return prefab.GetComponent<Rigidbody>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void AddBarricadePart(Transform root, string name, Vector3 position, Vector3 size, Material material, float tilt = 0f)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(root, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (tilt != 0f) UnityEngine.Object.DestroyImmediate(part.GetComponent<BoxCollider>());
        }

        private static Material CreateMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null) return material;
            var shader = Shader.Find(CurvedWorldInstaller.LitShader) ?? throw new InvalidOperationException("Curved Lit is missing.");
            material = new Material(shader) { name = "WetMud" };
            material.SetTexture("_BaseMap", CreateTexture());
            material.SetFloat("_Smoothness", 0.52f);
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        private static Texture2D CreateTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (existing != null) return existing;
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            try
            {
                var pixels = new Color32[size * size];
                var random = new System.Random(611);
                Color soil = new Color32(116, 82, 56, 255);
                Color wet = new Color32(62, 49, 41, 255);
                Color gravel = new Color32(123, 114, 102, 255);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)(size - 1), v = y / (float)(size - 1);
                        float damp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.73f, Mathf.PerlinNoise(u * 8f, v * 8f + 13f)));
                        float tracks = Mathf.Max(Track(u, 0.35f), Track(u, 0.65f)) * Mathf.PerlinNoise(u * 26f, v * 4f);
                        Color earth = Color.Lerp(soil, wet, Mathf.Max(damp, tracks));
                        float grain = Mathf.Lerp(0.82f, 1.16f, Mathf.PerlinNoise(u * 95f, v * 95f + 4f));
                        float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                        float flecks = (float)random.NextDouble();
                        pixels[y * size + x] = edge < 0.04f && flecks > 0.55f || flecks > 0.985f ? gravel * grain : earth * grain;
                    }
                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(TexturePath, texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        private static float Track(float u, float centre) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(u - centre) * 35f);
    }
}
