using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Puts the team's object models (Art/Modeling, c253a02) on the hazards that already exist: hydrant, manhole, rolling
    // tire and melon pile. Only the look changes. The old primitive renderers are switched off rather than removed,
    // because triggers, colliders and the hazard code keep using those objects. The models' materials move from URP Lit
    // to CurvedLit so they bend with the curved world like the rest of the city. Safe to run repeatedly.
    public static class ObjectModelInstaller
    {
        private const string Models = "Assets/_Game/Art/Modeling/Objects/";
        private const string Materials = "Assets/_Game/Art/Modeling/Materials/Objects";
        private const string Hazards = "Assets/_Game/Prefabs/Hazards/";
        private const string CurvedLitPath = "Assets/_Game/Art/Shaders/CurvedLit.shader";
        private const string ModelName = "Model";

        [MenuItem("Delivery Rider/Apply Object Models")]
        public static void Apply() => Debug.Log(Install());

        public static string Install()
        {
            var report = new StringBuilder();
            UseCurvedLit(report);
            Edit("Hydrant", root =>
            {
                // The model is the same 1 m height as the primitive post and cap it replaces.
                Hide(root, "Post", "Cap");
                Place(root.transform, Load("Hydrant"), Vector3.zero, Quaternion.identity, 1f);
                return "post and cap";
            }, report);
            Edit("Manhole", root =>
            {
                // The lid is a 1.7 m disc; the model is 0.76 m wide, so it grows to the lid's size and sits just above the road.
                var lid = Hide(root, "Lid")[0];
                float width = ShapeSize(lid).x;
                var model = Load("Manhole");
                Place(root.transform, model, new Vector3(0f, 0.01f, 0f), Quaternion.identity, width / Size(model).x);
                return $"lid, model scaled to {width:0.##} m";
            }, report);
            Edit("RollingTire", root =>
            {
                // The script spins Wheel about its local X axis; the model's axle is its Z axis, so it turns 90 degrees.
                var wheel = root.transform.Find("Wheel");
                var old = Hide(root, "Wheel", "RotationMarker");
                var model = Load("Tire");
                var size = Size(model);
                var tire = ShapeSize(old[0]);
                float diameter = Mathf.Max(tire.x, Mathf.Max(tire.y, tire.z));
                var placed = Place(wheel, model, Vector3.zero, Quaternion.Euler(0f, 90f, 0f), diameter / Mathf.Max(size.x, size.y));
                Center(placed, ShapeCenter(old[0]));
                return $"wheel and marker, diameter {diameter:0.##} m";
            }, report);
            Edit("MelonPile", root =>
            {
                // Each rolling melon keeps its sphere collider; the model is scaled to the sphere's size and turned a little
                // differently per melon so the pile does not look stamped.
                var melons = root.GetComponentsInChildren<RollingMelon>(true);
                var model = Load("Watermelon");
                var size = Size(model);
                float average = (size.x + size.y + size.z) / 3f;
                for (int i = 0; i < melons.Length; i++)
                {
                    var renderer = melons[i].GetComponent<MeshRenderer>();
                    renderer.enabled = false;
                    var shape = ShapeSize(renderer);
                    float diameter = Mathf.Max(shape.x, Mathf.Max(shape.y, shape.z));
                    var placed = Place(melons[i].transform, model, Vector3.zero, Quaternion.Euler(0f, i * 137.5f, 0f), diameter / average);
                    Center(placed, ShapeCenter(renderer));
                }
                return $"{melons.Length} melons";
            }, report);
            AssetDatabase.SaveAssets();
            return report.ToString();
        }

        private static void UseCurvedLit(StringBuilder report)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(CurvedLitPath) ?? throw new InvalidOperationException("CurvedLit shader missing.");
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Materials }))
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (material.shader == shader) continue;
                // CurvedLit shares URP Lit's properties and keywords, so colours and textures carry over.
                material.shader = shader;
                EditorUtility.SetDirty(material);
                changed++;
            }
            report.AppendLine($"materials moved to CurvedLit: {changed}");
        }

        private static void Edit(string prefab, Func<GameObject, string> change, StringBuilder report)
        {
            string path = Hazards + prefab + ".prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var old in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == ModelName).ToArray())
                    if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
                string what = change(root);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save " + path);
                report.AppendLine($"{prefab}: model added, hid {what}");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static GameObject Load(string model) => LoadModel(Models + model + ".fbx");

        // The team's exports carry Blender's default camera and light. Imported, every placed hazard brought its own
        // camera and light into the game, which drew over the real view and the HUD, so both are switched off here.
        internal static GameObject LoadModel(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter ?? throw new InvalidOperationException("Model missing: " + path);
            if (importer.importCameras || importer.importLights)
            {
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private static MeshRenderer[] Hide(GameObject root, params string[] names)
        {
            var renderers = names.Select(name => root.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == name)
                ?? throw new InvalidOperationException($"{root.name} has no {name}")).ToArray();
            foreach (var renderer in renderers) renderer.enabled = false;
            return renderers;
        }

        // The old shape's size along its own axes. World bounds would overstate it: the melons lie at random angles,
        // and a tilted 0.6 m ball has a box of up to 1 m.
        private static Vector3 ShapeSize(MeshRenderer renderer)
        {
            var size = renderer.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            var scale = renderer.transform.lossyScale;
            return new Vector3(size.x * Mathf.Abs(scale.x), size.y * Mathf.Abs(scale.y), size.z * Mathf.Abs(scale.z));
        }

        private static Vector3 ShapeCenter(MeshRenderer renderer) =>
            renderer.transform.TransformPoint(renderer.GetComponent<MeshFilter>().sharedMesh.bounds.center);

        // The model's own size, from its renderers at the identity pose.
        private static Vector3 Size(GameObject model)
        {
            var copy = UnityEngine.Object.Instantiate(model);
            try
            {
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var renderers = copy.GetComponentsInChildren<Renderer>();
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                return bounds.size;
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        // The scale is the model's world scale; the parent's own scale is divided out.
        private static Transform Place(Transform parent, GameObject model, Vector3 localPosition, Quaternion localRotation, float worldScale)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            instance.name = ModelName;
            var t = instance.transform;
            t.localPosition = localPosition;
            t.localRotation = localRotation;
            var lossy = parent.lossyScale;
            t.localScale = new Vector3(worldScale / Mathf.Abs(lossy.x), worldScale / Mathf.Abs(lossy.y), worldScale / Mathf.Abs(lossy.z));
            return t;
        }

        // Moves the model so the middle of its renderers sits where the old shape's middle was.
        private static void Center(Transform placed, Vector3 worldCenter)
        {
            var renderers = placed.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            placed.position += worldCenter - bounds.center;
        }
    }
}
