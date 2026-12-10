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
    // settings from day 1 (whole-map counts). The prefab keeps its look in one child, "Visual" (the team's own model,
    // Assets/_Game/Art/Modeling/Character/GrabRobot); the arm, claw, line and arm origin are primitives and empties
    // outside it, so the model can be swapped (Assets/_Game/Art/ThirdParty/README_로봇모델교체.txt). An existing prefab
    // is kept; DressBatch puts the team's model into it in place, RebuildBatch makes it again from scratch.
    public static class DeliveryRobotInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/DeliveryRobot.prefab";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string ModelFolder = "Assets/_Game/Art/Modeling/Character/GrabRobot/";
        private const string ModelPath = ModelFolder + "GrabRobot_v3.fbx";
        private const string MaterialFolder = "Assets/_Game/Art/Materials/";
        // Day 1 on (user 12/10 "1일차부터 등장하게해"), whole-map counts as RobotCheck expects.
        private const int UnlockDay = 1;
        private static readonly int[] RobotsPerDay = { 10, 6, 4, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5 };
        // Body box (matches DeliveryRobotHazard.bodyHalfExtents): the model's torso is as wide as it.
        private static readonly Vector3 Body = new Vector3(1.1f, 1.2f, 1.5f);
        private const float ClawHeight = 0.75f;
        // Object names in robot_v3.blend: the torso, an eye (its front), the right fist that flies and its shoulder pivot.
        private const string TorsoName = "Body", EyeName = "Eye.L", FistName = "Fist_Ctrl.R", ShoulderName = "Arm_Pivot.R";
        private static readonly string[] TopNames = { "Pipe.L", "Pipe.R" }, BottomNames = { "Leg.L", "Leg.R" };
        private const string ArmPaint = "Chain_Steel";
        // The .blend's materials: base colour (linear), smoothness (1 - roughness), metallic, glow.
        private static readonly (string name, Color color, float smoothness, float metallic, bool glow)[] Paints =
        {
            ("Paint_Yellow", new Color(0.84f, 0.44f, 0.025f), 0.28f, 0.1f, false),
            ("Paint_Orange_Dark", new Color(0.5f, 0.19f, 0.008f), 0.4f, 0.1f, false),
            ("Head_Paint", new Color(0.55f, 0.22f, 0.01f), 0.4f, 0.1f, false),
            ("Steel", new Color(0.25f, 0.26f, 0.3f), 0.6f, 0.45f, false),
            ("Chain_Steel", new Color(0.4f, 0.4f, 0.44f), 0.65f, 0.7f, false),
            ("Rubber_Black", new Color(0.06f, 0.06f, 0.07f), 0.5f, 0.1f, false),
            ("Hole_Dark", new Color(0.012f, 0.008f, 0.005f), 0.1f, 0f, false),
            ("Eye_Glow", new Color(1f, 0.97f, 0.9f), 0.5f, 0f, true),
        };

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
            var root = BuildMechanism();
            try
            {
                Dress(root);
                root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // ucheck3.sh method DeliveryRider.Editor.DeliveryRobotInstaller.DressBatch: the team's robot into the existing prefab
        // in place (the spawn settings keep pointing at it); spawn settings and scenes are not touched.
        public static void DressBatch()
        {
            int code = 0;
            try
            {
                var root = PrefabUtility.LoadPrefabContents(PrefabPath);
                try
                {
                    Dress(root);
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                Debug.Log("[RobotInstall] " + ModelPath + " dressed into " + PrefabPath);
            }
            catch (Exception error) { Debug.LogError("[RobotInstall] " + error); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // The behaviour's parts, all outside Visual: arm origin, arm, a plain claw (shown only when no fist model is set)
        // and the warning line. Left inactive; the caller dresses and saves it.
        private static GameObject BuildMechanism()
        {
            var root = new GameObject("DeliveryRobot");
            root.SetActive(false);
            new GameObject("Visual").transform.SetParent(root.transform, false);
            var accent = Lit("RobotAccent", new Color(0.1f, 0.72f, 0.66f));
            var metal = Lit("RobotClawMetal", new Color(0.22f, 0.24f, 0.27f));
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

            var fields = new SerializedObject(root.AddComponent<DeliveryRobotHazard>());
            fields.FindProperty("clawOrigin").objectReferenceValue = origin;
            fields.FindProperty("arm").objectReferenceValue = arm;
            fields.FindProperty("claw").objectReferenceValue = claw;
            fields.FindProperty("warningLine").objectReferenceValue = lineRenderer;
            fields.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        // The team's robot under Visual (anything there before is removed), its torso fitted to the body box; the arm
        // leaves at the right fist, the chain-steel arm is the cable, and DeliveryRobotFistLook flies the fist.
        private static void Dress(GameObject root)
        {
            var hazard = root.GetComponent<DeliveryRobotHazard>();
            var visual = root.transform.Find("Visual");
            var origin = root.transform.Find("ClawOrigin");
            if (hazard == null || visual == null || origin == null) throw new InvalidOperationException("The prefab needs DeliveryRobotHazard, Visual and ClawOrigin.");
            for (int i = visual.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(visual.GetChild(i).gameObject);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(ImportModel());
            model.transform.SetParent(visual, false);
            FitInsideBody(model.transform);
            var fist = Child(model.transform, FistName);
            origin.localPosition = root.transform.InverseTransformPoint(fist.position);
            origin.localRotation = Quaternion.identity;
            var arm = root.transform.Find("Arm");
            if (arm != null)
            {
                arm.localPosition = origin.localPosition;
                arm.GetComponent<Renderer>().sharedMaterial = Paint(Paints.First(p => p.name == ArmPaint));
            }
            var claw = root.transform.Find("Claw");
            if (claw != null) claw.localPosition = origin.localPosition;

            var fields = new SerializedObject(hazard);
            fields.FindProperty("visual").objectReferenceValue = visual;
            fields.FindProperty("wheels").arraySize = 0;
            fields.FindProperty("bodyHalfExtents").vector3Value = Body * 0.5f;
            fields.ApplyModifiedPropertiesWithoutUndo();
            var look = root.GetComponent<DeliveryRobotFistLook>();
            if (look == null) look = root.AddComponent<DeliveryRobotFistLook>();
            var lookFields = new SerializedObject(look);
            lookFields.FindProperty("hazard").objectReferenceValue = hazard;
            lookFields.FindProperty("fist").objectReferenceValue = fist;
            lookFields.FindProperty("aimArm").objectReferenceValue = Child(model.transform, ShoulderName);
            lookFields.ApplyModifiedPropertiesWithoutUndo();
        }

        // Model only: no cameras, lights or animation (the grab is staged in code); its materials are remapped by name.
        private static GameObject ImportModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath) ?? throw new InvalidOperationException("Missing " + ModelPath);
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.addCollider = false;
            // Blender is Z-up: the axis turn is baked into the nodes, so every part keeps its pose under an unrotated root.
            importer.bakeAxisConversion = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var paint in Paints)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), paint.name), Paint(paint));
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) ?? throw new InvalidOperationException("Could not load " + ModelPath);
        }

        // Stood up (legs to exhaust pipes = +Y) and turned so the eyes face +Z, read from the parts themselves so the
        // importer's axis handling does not matter; scaled so the torso is as wide as the body box, feet at zero, centred.
        private static void FitInsideBody(Transform model)
        {
            var parent = model.parent;
            model.localRotation = Quaternion.identity;
            model.localScale = Vector3.one;
            model.localPosition = Vector3.zero;
            var torso = Child(model, TorsoName);
            Vector3 At(string name) => parent.InverseTransformPoint(Child(model, name).position);
            var up = (At(TopNames[0]) + At(TopNames[1]) - At(BottomNames[0]) - At(BottomNames[1])) * 0.5f;
            var front = Vector3.ProjectOnPlane(At(EyeName) - LocalBounds(parent, torso).center, up);
            model.localRotation = Quaternion.Inverse(Quaternion.LookRotation(front, up));
            model.localScale = Vector3.one * (Body.x / Mathf.Max(0.001f, LocalBounds(parent, torso).size.x));
            var centre = LocalBounds(parent, torso).center;
            model.localPosition -= new Vector3(centre.x, LocalBounds(parent, model).min.y, centre.z);
        }

        // Bounds of the meshes at and under a transform, in the given space (prefab contents have no live renderer bounds).
        private static Bounds LocalBounds(Transform space, Transform under)
        {
            var filters = under.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
            if (filters.Length == 0) throw new InvalidOperationException(under.name + " has no meshes.");
            var bounds = new Bounds(space.InverseTransformPoint(filters[0].transform.position), Vector3.zero);
            foreach (var filter in filters)
            {
                var box = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var sign = new Vector3(corner & 1, corner >> 1 & 1, corner >> 2 & 1) * 2f - Vector3.one;
                    bounds.Encapsulate(space.InverseTransformPoint(filter.transform.TransformPoint(box.center + Vector3.Scale(box.extents, sign))));
                }
            }
            return bounds;
        }

        private static Transform Child(Transform model, string name)
            => model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)
               ?? throw new InvalidOperationException($"{ModelPath} has no {name}.");

        // Curved-world Lit from the .blend's colours (linear there, so .gamma here), in the model's own folder.
        private static Material Paint((string name, Color color, float smoothness, float metallic, bool glow) paint)
        {
            string path = ModelFolder + "Materials/GrabRobot_" + paint.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find(CurvedWorldInstaller.LitShader) ?? throw new InvalidOperationException(CurvedWorldInstaller.LitShader + " is missing.");
                material = new Material(shader) { name = "GrabRobot_" + paint.name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", paint.color.gamma);
            material.SetFloat("_Smoothness", paint.smoothness);
            material.SetFloat("_Metallic", paint.metallic);
            if (paint.glow)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", paint.color.gamma * 1.5f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(material);
            return material;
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
