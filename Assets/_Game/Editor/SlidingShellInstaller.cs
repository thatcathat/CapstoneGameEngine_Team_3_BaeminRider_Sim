using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    public static class SlidingShellInstaller
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/Hazards/ShellPile.prefab";
        private const string ModelPath = "Assets/_Game/Art/Modeling/Objects/Shell.fbx";
        private const string Materials = "Assets/_Game/Art/Modeling/Materials/Objects/";

        private static float OriginalMelonDiameter(RiderMotor rider)
        {
            var capsule = rider.GetComponent<CapsuleCollider>();
            return capsule.height * Mathf.Abs(capsule.transform.lossyScale.y) * 0.3f;
        }

        // Keep the existing clearance used by the baked hazard candidates.
        public static float PlacementHalfExtent(RiderMotor rider) => OriginalMelonDiameter(rider) * 1.535f;

        public static GameObject CreatePrefab(DeliverySession session)
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            var root = new GameObject("ShellPile");
            try
            {
                Build(root, OriginalMelonDiameter(session.Player.GetComponent<RiderMotor>()) * 2f);
                return Save(root);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        public static void Build(GameObject root, float diameter)
        {
            var model = ObjectModelInstaller.LoadModel(ModelPath);
            Vector3 size = ObjectModelInstaller.Size(model);
            float scale = diameter / Mathf.Max(size.x, size.y, size.z);
            var shader = Shader.Find(CurvedWorldInstaller.LitShader);
            if (shader == null) throw new InvalidOperationException("CurvedLit shader missing.");
            var materials = new Dictionary<Material, Material>();
            var hazard = root.AddComponent<SlidingShellHazard>();
            var data = new SerializedObject(hazard);
            data.FindProperty("radius").floatValue = diameter * 0.5f;
            var shells = data.FindProperty("shells");
            shells.arraySize = SlidingShellHazard.ShellCount;
            for (int i = 0; i < shells.arraySize; i++)
            {
                var shell = new GameObject("SlidingShell_" + i).transform;
                shell.SetParent(root.transform, false);
                shell.localPosition = Vector3.up * (diameter * 0.5f + 0.03f);
                var visual = ObjectModelInstaller.Place(shell, model, Vector3.zero, model.transform.localRotation, scale);
                visual.localScale = Vector3.Scale(visual.localScale, model.transform.localScale);
                ObjectModelInstaller.Center(visual, shell.position);
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                {
                    var slots = renderer.sharedMaterials;
                    for (int slot = 0; slot < slots.Length; slot++)
                    {
                        var source = slots[slot];
                        if (source == null || source.shader == shader) continue;
                        if (!materials.TryGetValue(source, out var material))
                        {
                            string path = Materials + "Shell_" + source.name + ".mat";
                            material = AssetDatabase.LoadAssetAtPath<Material>(path);
                            if (material == null)
                            {
                                material = new Material(source) { shader = shader };
                                AssetDatabase.CreateAsset(material, path);
                            }
                            materials.Add(source, material);
                        }
                        slots[slot] = material;
                    }
                    renderer.sharedMaterials = slots;
                }
                shells.GetArrayElementAtIndex(i).objectReferenceValue = shell;
                shell.gameObject.SetActive(false);
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject Save(GameObject root) =>
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) ??
            throw new InvalidOperationException("Could not save " + PrefabPath);
    }
}
