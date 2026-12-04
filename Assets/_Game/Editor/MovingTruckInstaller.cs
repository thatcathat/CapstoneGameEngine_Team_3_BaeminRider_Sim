using System;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Builds the moving-truck event (design doc 9.1) in the open game scene: the truck, cargo and bed prefabs from the
    // team's object models, and a MovingTruckEvent object wired to the session, the traffic lanes, the HUD font and the
    // developer tools. The prefabs are rebuilt on every run; the event's tuned values in the scene stay.
    public static class MovingTruckInstaller
    {
        private const string Folder = "Assets/_Game/Prefabs/Events";
        private const string Models = "Assets/_Game/Art/Modeling/Objects/";
        private const string Materials = "Assets/_Game/Art/Materials/";
        private const string CardPath = "Assets/_Game/Art/UI/RoundedCard.png";
        private const string CurvedLitPath = "Assets/_Game/Art/Shaders/CurvedLit.shader";
        // The pedestrians' skin, clothes and face, so the landlord looks like the people in the street.
        private const string SkinGuid = "fd48686d142d7a54782339aff265cd7c", ClothesGuid = "bd38234d5153287458bf858e75ce5ff5", FaceGuid = "f37948c7f98bdfe4596483bc050de1db";
        // The truck model is about 1 m long; this makes it about 6.4 m. Boxes are scaled down to a carryable size.
        private const float TruckScale = 6.5f, BoxScale = 0.6f;

        [MenuItem("Delivery Rider/Apply Moving Truck")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var scene = GameScenes.RequireActive();
            var report = new StringBuilder();
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Game/Prefabs", "Events");
            var preview = EditorSceneManager.NewPreviewScene();
            MovingTruck truck;
            MovingTruckCargo box;
            MovingTruckCargo[] furniture;
            MovingTruckBed bed;
            try
            {
                truck = BuildTruck(preview, report);
                box = BuildCargo(preview, "MovingCargo_Box", "Box", BoxScale, 25f, new[] { "Box_Open" }, report);
                furniture = new[]
                {
                    BuildCargo(preview, "MovingCargo_Washer", "Washing", 1f, 70f, Array.Empty<string>(), report),
                    BuildCargo(preview, "MovingCargo_Fridge", "Refriger", 1f, 90f, Array.Empty<string>(), report),
                    BuildCargo(preview, "MovingCargo_Sofa", "Sofa", 1f, 80f, Array.Empty<string>(), report),
                };
                bed = BuildBed(preview, report);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }

            Wire(scene, truck, box, furniture, bed, report);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
            AssetDatabase.SaveAssets();
            return report.ToString();
        }

        private static MovingTruck BuildTruck(Scene preview, StringBuilder report)
        {
            var root = Root(preview, "MovingTruck");
            Model(root.transform, "Car_Truck", TruckScale);
            var bounds = Bounds(root);
            var collider = root.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            var body = root.AddComponent<Rigidbody>();
            body.mass = 3000f;
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            // The model faces +Z (its headlights), the lane direction; cargo leaves just behind the container.
            var rear = new GameObject("Rear").transform;
            rear.SetParent(root.transform, false);
            rear.localPosition = new Vector3(0f, bounds.size.y * 0.55f, bounds.min.z - 0.9f);
            var truck = root.AddComponent<MovingTruck>();
            var data = new SerializedObject(truck);
            data.FindProperty("rear").objectReferenceValue = rear;
            data.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine($"truck {bounds.size.x:0.0}x{bounds.size.y:0.0}x{bounds.size.z:0.0} m");
            return Save(root, "MovingTruck").GetComponent<MovingTruck>();
        }

        private static MovingTruckCargo BuildCargo(Scene preview, string name, string model, float scale, float mass, string[] openParts, StringBuilder report)
        {
            var root = Root(preview, name);
            var placed = Model(root.transform, model, scale);
            var hidden = placed.GetComponentsInChildren<Transform>(true).Where(t => openParts.Contains(t.name)).Select(t => t.gameObject).ToArray();
            foreach (var part in hidden) part.SetActive(false);
            // The collider fits the closed shape; open flaps are only for show.
            var bounds = Bounds(root);
            var collider = root.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            var body = root.AddComponent<Rigidbody>();
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var cargo = root.AddComponent<MovingTruckCargo>();
            var data = new SerializedObject(cargo);
            var list = data.FindProperty("openParts");
            list.arraySize = hidden.Length;
            for (int i = 0; i < hidden.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = hidden[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine($"{name} {bounds.size.x:0.00}x{bounds.size.y:0.00}x{bounds.size.z:0.00} m, {mass:0} kg");
            return Save(root, name).GetComponent<MovingTruckCargo>();
        }

        // No bed or landlord model yet: plain shapes, with the pedestrians' materials for the landlord.
        private static MovingTruckBed BuildBed(Scene preview, StringBuilder report)
        {
            var root = Root(preview, "MovingBed");
            var frame = Material("MovingBedFrame", new Color32(138, 94, 62, 255));
            var sheet = Material("MovingBedSheet", new Color32(242, 238, 228, 255));
            var blanket = Material("MovingBedBlanket", new Color32(92, 140, 200, 255));
            var wheel = Material("MovingBedWheel", new Color32(48, 52, 58, 255));
            Shape(root.transform, "Frame", PrimitiveType.Cube, new Vector3(0f, 0.36f, 0f), new Vector3(1.4f, 0.3f, 2.1f), frame);
            Shape(root.transform, "Mattress", PrimitiveType.Cube, new Vector3(0f, 0.62f, 0f), new Vector3(1.3f, 0.22f, 2f), sheet);
            Shape(root.transform, "Headboard", PrimitiveType.Cube, new Vector3(0f, 0.72f, 1.02f), new Vector3(1.4f, 0.75f, 0.08f), frame);
            Shape(root.transform, "Pillow", PrimitiveType.Cube, new Vector3(0f, 0.8f, 0.74f), new Vector3(0.9f, 0.14f, 0.38f), sheet);
            Shape(root.transform, "Blanket", PrimitiveType.Cube, new Vector3(0f, 0.8f, -0.42f), new Vector3(1.24f, 0.16f, 1.12f), blanket);
            var wheels = new Transform[4];
            int w = 0;
            foreach (float x in new[] { -0.6f, 0.6f })
                foreach (float z in new[] { -0.9f, 0.9f })
                {
                    var t = Shape(root.transform, "Wheel", PrimitiveType.Cylinder, new Vector3(x, 0.12f, z), new Vector3(0.24f, 0.04f, 0.24f), wheel);
                    t.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    wheels[w++] = t;
                }
            // The landlord turns about the hip to sit up; lying, his torso runs toward the pillow (+Z).
            var landlord = new GameObject("Landlord").transform;
            landlord.SetParent(root.transform, false);
            landlord.localPosition = new Vector3(0f, 0.84f, -0.05f);
            var skin = (Material)AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(SkinGuid));
            var clothes = (Material)AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(ClothesGuid));
            var face = (Material)AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(FaceGuid));
            var torso = Shape(landlord, "Torso", PrimitiveType.Capsule, new Vector3(0f, 0.08f, 0.32f), new Vector3(0.46f, 0.36f, 0.34f), clothes);
            torso.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Shape(landlord, "Head", PrimitiveType.Sphere, new Vector3(0f, 0.1f, 0.84f), Vector3.one * 0.34f, skin);
            Shape(landlord, "Face", PrimitiveType.Cube, new Vector3(0f, 0.26f, 0.86f), new Vector3(0.2f, 0.02f, 0.12f), face);
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.6f, 0f);
            collider.size = new Vector3(1.45f, 1.1f, 2.2f);
            var body = root.AddComponent<Rigidbody>();
            body.mass = 150f;
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var bed = root.AddComponent<MovingTruckBed>();
            var data = new SerializedObject(bed);
            data.FindProperty("landlord").objectReferenceValue = landlord;
            var list = data.FindProperty("wheels");
            list.arraySize = wheels.Length;
            for (int i = 0; i < wheels.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine("bed 1.45x1.1x2.2 m with the landlord");
            return Save(root, "MovingBed").GetComponent<MovingTruckBed>();
        }

        private static void Wire(Scene scene, MovingTruck truck, MovingTruckCargo box, MovingTruckCargo[] furniture, MovingTruckBed bed, StringBuilder report)
        {
            var session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>(FindObjectsInactive.Include);
            var traffic = UnityEngine.Object.FindFirstObjectByType<TrafficNetwork>(FindObjectsInactive.Include);
            var hud = UnityEngine.Object.FindFirstObjectByType<GameHud>(FindObjectsInactive.Include);
            if (session == null || traffic == null || hud == null) throw new InvalidOperationException("The scene needs DeliverySession, TrafficNetwork and GameHud.");
            var font = ((TMP_Text)new SerializedObject(hud).FindProperty("objective").objectReferenceValue).font;
            var card = AssetDatabase.LoadAllAssetsAtPath(CardPath).OfType<Sprite>().FirstOrDefault();
            var host = UnityEngine.Object.FindFirstObjectByType<MovingTruckEvent>(FindObjectsInactive.Include);
            if (host == null)
            {
                var go = new GameObject("MovingTruckEvent");
                SceneManager.MoveGameObjectToScene(go, scene);
                host = go.AddComponent<MovingTruckEvent>();
            }
            var data = new SerializedObject(host);
            data.FindProperty("session").objectReferenceValue = session;
            data.FindProperty("traffic").objectReferenceValue = traffic;
            data.FindProperty("truckPrefab").objectReferenceValue = truck;
            data.FindProperty("boxPrefab").objectReferenceValue = box;
            var list = data.FindProperty("furniturePrefabs");
            list.arraySize = furniture.Length;
            for (int i = 0; i < furniture.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = furniture[i];
            data.FindProperty("bedPrefab").objectReferenceValue = bed;
            data.FindProperty("font").objectReferenceValue = font;
            data.FindProperty("card").objectReferenceValue = card;
            data.ApplyModifiedPropertiesWithoutUndo();

            // The compass bar marks the truck while the event runs (Apply Rider Phone adds the bar and links it too).
            var guide = UnityEngine.Object.FindFirstObjectByType<CompassBar>(FindObjectsInactive.Include);
            if (guide != null)
            {
                var guideData = new SerializedObject(guide);
                guideData.FindProperty("truckEvent").objectReferenceValue = host;
                guideData.ApplyModifiedPropertiesWithoutUndo();
            }
            var tools = UnityEngine.Object.FindFirstObjectByType<DevTools>(FindObjectsInactive.Include);
            if (tools != null)
            {
                var toolData = new SerializedObject(tools);
                toolData.FindProperty("truckEvent").objectReferenceValue = host;
                toolData.ApplyModifiedPropertiesWithoutUndo();
            }
            report.AppendLine($"{scene.name}: event wired, lanes {traffic.PathCount}, font {(font != null ? font.name : "none")}, card {(card != null ? card.name : "none")}, dev tools {(tools != null ? "linked" : "missing")}, compass {(guide != null ? "linked" : "missing")}");
        }

        private static GameObject Root(Scene preview, string name)
        {
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, preview);
            return root;
        }

        private static Transform Model(Transform parent, string model, float scale)
        {
            var asset = ObjectModelInstaller.LoadModel(Models + model + ".fbx");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            instance.name = "Model";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * scale;
            return instance.transform;
        }

        private static Transform Shape(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        // Bounds of the visible renderers in the root's local space (the roots sit at the origin, unrotated).
        private static Bounds Bounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(false);
            var bounds = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            bounds.center -= root.transform.position;
            return bounds;
        }

        private static Material Material(string name, Color color)
        {
            string path = Materials + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(CurvedLitPath) ?? throw new InvalidOperationException("CurvedLit shader missing.");
            material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.2f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static GameObject Save(GameObject root, string name)
        {
            var saved = PrefabUtility.SaveAsPrefabAsset(root, $"{Folder}/{name}.prefab", out bool ok);
            if (!ok) throw new InvalidOperationException("Could not save prefab " + name);
            return saved;
        }
    }
}
