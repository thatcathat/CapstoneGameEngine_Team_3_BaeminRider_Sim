using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial: shared helpers for building pool-event prefabs from primitive shapes, in the same style as the
    // team's MonkeyInstaller (CurvedLit materials so models bend with the curved world). Prefabs are rebuilt on every
    // run so art changes show up after re-applying.
    public static class EventArt
    {
        public const string PrefabFolder = "Assets/_Game/Prefabs/Hazards/Variety";
        public const string MaterialFolder = "Assets/_Game/Art/Materials/Variety";

        public static string PrefabPath(string type) => $"{PrefabFolder}/{type}.prefab";

        // Root is inactive while being built so hazard Awake does not run without a session.
        public static GameObject Root(string name)
        {
            var root = new GameObject(name);
            root.SetActive(false);
            return root;
        }

        public static Transform Child(Transform parent, string name, Vector3 position = default, Vector3? euler = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            if (euler.HasValue) t.localEulerAngles = euler.Value;
            return t;
        }

        // A visual-only primitive (its collider is removed).
        public static GameObject Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material,
            PrimitiveType shape = PrimitiveType.Cube, Vector3? euler = null)
        {
            var obj = GameObject.CreatePrimitive(shape);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            if (euler.HasValue) obj.transform.localEulerAngles = euler.Value;
            UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
            obj.GetComponent<Renderer>().sharedMaterial = material;
            return obj;
        }

        public static Material Mat(string name, Color color, bool transparent = false)
        {
            EnsureFolder(MaterialFolder);
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var source = AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Game/Art/Materials" })
                    .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g)))
                    .FirstOrDefault(m => m != null && m.shader != null && m.shader.name.Contains("Curved"));
                material = source != null ? new Material(source) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.name = name;
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Saves (overwrites) the prefab and destroys the scene copy.
        public static GameObject Save(GameObject root, string type)
        {
            EnsureFolder(PrefabFolder);
            try
            {
                root.SetActive(true);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(type));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // Copies a team hazard prefab (for example Assets/_Game/Prefabs/Hazards/RollingTire.prefab) to the pool folder,
        // lets edit() change it (hide old renderers, add a new model, change serialized numbers), and saves it.
        public static GameObject Variant(string sourcePrefabPath, string type, Action<GameObject> edit)
        {
            EnsureFolder(PrefabFolder);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefabPath) == null)
                throw new InvalidOperationException("Missing source prefab " + sourcePrefabPath);
            var contents = PrefabUtility.LoadPrefabContents(sourcePrefabPath);
            try
            {
                contents.name = type;
                edit(contents);
                return PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath(type));
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
        }

        // Turns off every renderer under root (keeps objects, colliders and script references intact).
        public static void HideRenderers(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        }

        // Sets serialized fields by name on a component; values: float, int, bool, Vector3, Object, string.
        public static void Set(Component component, params (string field, object value)[] values)
        {
            var data = new SerializedObject(component);
            foreach (var (field, value) in values)
            {
                var p = data.FindProperty(field) ?? throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
                switch (value)
                {
                    case float f: p.floatValue = f; break;
                    case int i when p.propertyType == SerializedPropertyType.Float: p.floatValue = i; break;
                    case int i: p.intValue = i; break;
                    case bool b: p.boolValue = b; break;
                    case Vector3 v: p.vector3Value = v; break;
                    case Vector2 v2: p.vector2Value = v2; break;
                    case string s: p.stringValue = s; break;
                    case Color c: p.colorValue = c; break;
                    case UnityEngine.Object o: p.objectReferenceValue = o; break;
                    case null: p.objectReferenceValue = null; break;
                    default: throw new InvalidOperationException($"Unsupported value for {field}");
                }
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        public static VarietyEventPool.Entry Entry(string type, string label, string archetype, GameObject prefab, string candidateType,
            int unlockDay = 1, float weight = 1f, bool needsFood = false, bool beneficial = false)
            => new VarietyEventPool.Entry
            {
                type = type, label = label, archetype = archetype, prefab = prefab, candidateType = candidateType,
                unlockDay = unlockDay, weight = weight, needsFood = needsFood, beneficial = beneficial,
            };

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
