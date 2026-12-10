using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // 배달 로봇 그랩 (패러디): candidates on the hydrants' sidewalk spots, the prefab, and the robot in the scene's spawn
    // settings from day 5 (레퍼런스조사_패러디.md 6절, whole-map counts). The prefab keeps its look in one child, "Visual"
    // (a CC0 rover, Assets/_Game/Art/ThirdParty/QuaterniusUltimateSpaceKit); the arm, claw, line and arm origin are
    // primitives and empties outside it, so the model can be swapped (Assets/_Game/Art/ThirdParty/README_로봇모델교체.txt).
    // An existing prefab is kept (it may hold a swapped model); RebuildBatch makes it again from the rover.
    public static class DeliveryRobotInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/DeliveryRobot.prefab";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string ModelFolder = "Assets/_Game/Art/ThirdParty/QuaterniusUltimateSpaceKit/";
        private const string MaterialFolder = "Assets/_Game/Art/Materials/";
        private const int UnlockDay = 5;
        private static readonly int[] RobotsPerDay = { 0, 0, 0, 0, 2, 2, 3, 3, 3, 4, 4, 4, 5 };
        // Body box (matches DeliveryRobotHazard.bodyHalfExtents): the model is fitted inside it.
        private static readonly Vector3 Body = new Vector3(1.1f, 1.2f, 1.5f);
        private const float ClawHeight = 0.75f;
        // The rover's front (the dark windscreen) is on its local +Z once imported, the robot's forward.
        private const float ModelYaw = 0f;

        [MenuItem("Delivery Rider/Apply Delivery Robot Hazard")]
        public static void Apply() => Debug.Log(ApplyToScene(GameScenes.RequireActive()));

        // ucheck3.sh method DeliveryRider.Editor.DeliveryRobotInstaller.ApplyBatch: the wide Myeongji scene the title uses.
        public static void ApplyBatch() => RunBatch(false);
        public static void RebuildBatch() => RunBatch(true);

        private static void RunBatch(bool rebuild)
        {
            int code = 0;
            try
            {
                if (rebuild && AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) AssetDatabase.DeleteAsset(PrefabPath);
                Debug.Log("[RobotInstall] " + ApplyToScene(EditorSceneManager.OpenScene(ScenePath)));
            }
            catch (Exception error) { Debug.LogError("[RobotInstall] " + error); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        public static string ApplyToScene(Scene scene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var planner = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<HazardPlanner>(true)).Single();
            var data = new SerializedObject(planner);
            var settings = (HazardSpawnSettings)data.FindProperty("settings").objectReferenceValue;
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var places = candidates.Candidates.ToList();
            AppendCandidates(places);
            if (!places.Any(c => c.type == DeliveryRobotHazard.Type)) throw new InvalidOperationException("No robot candidates (no hydrant sidewalk spots).");
            candidates.Configure(candidates.Spots.ToArray(), places.ToArray());
            EditorUtility.SetDirty(candidates);
            var kinds = settings.Kinds.ToList();
            var kind = kinds.FirstOrDefault(k => k.type == DeliveryRobotHazard.Type);
            if (kind == null) kinds.Add(kind = new HazardSpawnSettings.Kind { type = DeliveryRobotHazard.Type });
            kind.role = HazardRole.Object;
            kind.unlockDay = UnlockDay;
            kind.countPerDay = (int[])RobotsPerDay.Clone();
            kind.prefab = CreatePrefab();
            settings.Configure(kinds.ToArray());
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(candidates);
            AssetDatabase.SaveAssetIfDirty(settings);
            return $"{scene.name}: delivery robot from day {UnlockDay}, whole-map {string.Join(",", RobotsPerDay)}; "
                + $"{places.Count(c => c.type == DeliveryRobotHazard.Type)} candidates. Scene not saved, no Play Mode.";
        }

        // A robot may stand wherever a hydrant may: on the sidewalk edge, facing the road. Safe to run again.
        public static void AppendCandidates(List<HazardCandidate> places)
        {
            places.RemoveAll(c => c.type == DeliveryRobotHazard.Type);
            foreach (var source in places.Where(c => c.type == "hydrant").ToArray())
            {
                var copy = source;
                copy.type = DeliveryRobotHazard.Type;
                places.Add(copy);
            }
        }

        public static GameObject CreatePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            var model = ImportModel();
            var root = new GameObject("DeliveryRobot");
            root.SetActive(false);
            try
            {
                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);
                var rover = (GameObject)PrefabUtility.InstantiatePrefab(model);
                rover.transform.SetParent(visual, false);
                FitInsideBody(rover.transform);
                var body = Lit("RobotBody", Color.white, AssetDatabase.LoadAssetAtPath<Texture2D>(ModelFolder + "Atlas.png"));
                foreach (var renderer in rover.GetComponentsInChildren<Renderer>(true))
                    renderer.sharedMaterials = Enumerable.Repeat(body, renderer.sharedMaterials.Length).ToArray();
                var accent = Lit("RobotAccent", new Color(0.1f, 0.72f, 0.66f));
                var metal = Lit("RobotClawMetal", new Color(0.22f, 0.24f, 0.27f));
                // A pennant on a pole at the back, like the sidewalk delivery robots: part of the look, so under Visual.
                float top = visual.InverseTransformPoint(Bounds(rover.transform).max).y;
                Vector3 pole = new Vector3(-Body.x * 0.32f, top * 0.55f, -Body.z * 0.36f);
                Part(visual, "FlagPole", pole + Vector3.up * 0.45f, new Vector3(0.03f, 0.45f, 0.03f), metal, PrimitiveType.Cylinder);
                Part(visual, "Flag", pole + new Vector3(0f, 0.78f, -0.16f), new Vector3(0.02f, 0.2f, 0.3f), accent);

                var origin = new GameObject("ClawOrigin").transform;
                origin.SetParent(root.transform, false);
                origin.localPosition = new Vector3(0f, ClawHeight, Body.z * 0.5f);
                var arm = Part(root.transform, "Arm", origin.localPosition, new Vector3(0.1f, 0.1f, 0.1f), metal);
                var claw = new GameObject("Claw").transform;
                claw.SetParent(root.transform, false);
                claw.localPosition = origin.localPosition;
                Part(claw, "Palm", new Vector3(0f, 0f, 0.05f), new Vector3(0.36f, 0.26f, 0.12f), accent);
                for (int side = -1; side <= 1; side += 2)
                {
                    var finger = Part(claw, side < 0 ? "FingerLeft" : "FingerRight", new Vector3(side * 0.15f, 0f, 0.24f), new Vector3(0.07f, 0.18f, 0.34f), metal);
                    finger.localRotation = Quaternion.Euler(0f, -side * 22f, 0f);
                }
                var line = GameObject.CreatePrimitive(PrimitiveType.Quad);
                line.name = "WarningLine";
                UnityEngine.Object.DestroyImmediate(line.GetComponent<Collider>());
                line.transform.SetParent(root.transform, false);
                line.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                line.GetComponent<MeshFilter>().sharedMesh = StripMesh();
                var lineRenderer = line.GetComponent<MeshRenderer>();
                lineRenderer.sharedMaterial = WarningMaterial();
                lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
                lineRenderer.receiveShadows = false;
                lineRenderer.enabled = false;

                var hazard = root.AddComponent<DeliveryRobotHazard>();
                var fields = new SerializedObject(hazard);
                fields.FindProperty("visual").objectReferenceValue = visual;
                var wheels = rover.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Wheel")).ToArray();
                var wheelList = fields.FindProperty("wheels");
                wheelList.arraySize = wheels.Length;
                for (int i = 0; i < wheels.Length; i++) wheelList.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i];
                fields.FindProperty("clawOrigin").objectReferenceValue = origin;
                fields.FindProperty("arm").objectReferenceValue = arm;
                fields.FindProperty("claw").objectReferenceValue = claw;
                fields.FindProperty("warningLine").objectReferenceValue = lineRenderer;
                fields.FindProperty("bodyHalfExtents").vector3Value = Body * 0.5f;
                fields.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // Model only: no cameras, lights, animation or its own materials; the atlas keeps its exact palette cells.
        private static GameObject ImportModel()
        {
            string path = ModelFolder + "Rover_1.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path) ?? throw new InvalidOperationException("Missing " + path);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.addCollider = false;
            importer.SaveAndReimport();
            var atlas = (TextureImporter)AssetImporter.GetAtPath(ModelFolder + "Atlas.png");
            if (atlas != null)
            {
                atlas.filterMode = FilterMode.Point;
                atlas.mipmapEnabled = false;
                atlas.textureCompression = TextureImporterCompression.Uncompressed;
                atlas.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException("Could not load " + path);
        }

        // Turned to face +Z, scaled to fit the body's length and width, feet at zero, centred.
        private static void FitInsideBody(Transform model)
        {
            model.localRotation = Quaternion.Euler(0f, ModelYaw, 0f);
            model.localScale = Vector3.one;
            var bounds = Bounds(model);
            float scale = Mathf.Min(Body.x / Mathf.Max(0.001f, bounds.size.x), Body.z / Mathf.Max(0.001f, bounds.size.z));
            model.localScale = Vector3.one * scale;
            bounds = Bounds(model);
            var parent = model.parent;
            var centre = parent.InverseTransformPoint(bounds.center);
            var bottom = parent.InverseTransformPoint(bounds.min).y;
            model.localPosition -= new Vector3(centre.x, bottom, centre.z);
        }

        private static Bounds Bounds(Transform model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("The robot model has no renderers.");
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static Transform Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material, PrimitiveType type = PrimitiveType.Cube)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }

        // Curved-world Lit, so the robot bends with the street at a distance like everything else.
        private static Material Lit(string name, Color color, Texture texture = null)
        {
            string path = MaterialFolder + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find(CurvedWorldInstaller.LitShader) ?? throw new InvalidOperationException(CurvedWorldInstaller.LitShader + " is missing.");
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            if (texture != null) material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", 0.2f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // See-through glowing red on the ground; the hazard pulses its alpha while aiming.
        private static Material WarningMaterial()
        {
            var material = Lit("RobotWarningLine", new Color(1f, 0.1f, 0.06f, 0.8f));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_ReceiveShadows", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(1f, 0.06f, 0.03f));
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        // A unit quad (like Unity's Quad: XY plane, centred) cut into 48 pieces along Y. The line is scaled up to 18 m;
        // the curved world bends vertices, so a plain two-triangle quad would sag under the bent street in its middle.
        private static Mesh StripMesh()
        {
            const string path = "Assets/_Game/Prefabs/Hazards/DeliveryRobotWarningStrip.asset";
            const int pieces = 48;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;
            var vertices = new Vector3[(pieces + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[pieces * 6];
            for (int i = 0; i <= pieces; i++)
            {
                float v = (float)i / pieces;
                for (int side = 0; side < 2; side++)
                {
                    vertices[i * 2 + side] = new Vector3(side - 0.5f, v - 0.5f, 0f);
                    uvs[i * 2 + side] = new Vector2(side, v);
                    normals[i * 2 + side] = Vector3.back;
                }
                if (i == pieces) continue;
                int a = i * 2, t = i * 6;
                triangles[t] = a; triangles[t + 1] = a + 2; triangles[t + 2] = a + 1;
                triangles[t + 3] = a + 1; triangles[t + 4] = a + 2; triangles[t + 5] = a + 3;
            }
            mesh = new Mesh { name = "DeliveryRobotWarningStrip", vertices = vertices, uv = uvs, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
    }
}
