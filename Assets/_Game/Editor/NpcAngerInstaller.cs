using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Angry people (user choice 2026-12-05): fists and NpcAnger on the pedestrian prefab (walkers, fans and the
    // celebrity all spawn from it), the delivery recipient in both Myeongji scenes made to look like a walker with the
    // same fists and anger, and the two sounds. Safe to run again: parts are found by name and updated, never doubled.
    public static class NpcAngerInstaller
    {
        private const string PedestrianPrefab = "Assets/_Game/Prefabs/Traffic/Pedestrian.prefab";
        private const string AudioSettings = "Assets/_Game/Resources/GameAudioSettings.asset";
        private static readonly string[] Scenes =
        {
            "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity",
            "Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity",
        };
        // The recipient keeps its centre pivot (and its collider, references and door placement); its walker body
        // hangs below it with the feet at the bottom of the capsule.
        private const float RecipientPivot = 0.95f, RecipientHeight = 1.9f, RecipientRadius = 0.3f;

        [MenuItem("Delivery Rider/Apply NPC Anger")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var active = SceneManager.GetActiveScene();
            if (active.isDirty) throw new InvalidOperationException("Save or discard the open scene first: " + active.path);
            string start = active.path;
            var report = new StringBuilder("[NpcAnger] ");
            var (skin, face) = Pedestrian(report);
            Audio(report);
            foreach (string path in Scenes) Recipient(EditorSceneManager.OpenScene(path, OpenSceneMode.Single), skin, face, report);
            if (!string.IsNullOrEmpty(start)) EditorSceneManager.OpenScene(start, OpenSceneMode.Single);
            return report.Append("Play Mode not started.").ToString();
        }

        // Shared with PedestrianNetworkInstaller.CreatePrefab, so rebuilding the prefab keeps the fists.
        public static NpcAnger AddAngerParts(GameObject root, Transform visual, Renderer body, Renderer head, Material hand, float pivot)
        {
            var left = Hand(visual, "LeftHand", new Vector3(-0.3f, 1.12f, 0.24f), hand);
            var right = Hand(visual, "RightHand", new Vector3(0.3f, 1.12f, 0.24f), hand);
            var anger = root.GetComponent<NpcAnger>();
            if (anger == null) anger = root.AddComponent<NpcAnger>();
            anger.SetParts(body, head, left, right, pivot);
            return anger;
        }

        // A sphere without a collider, hidden until its owner gets angry.
        private static Transform Hand(Transform visual, string name, Vector3 at, Material material)
        {
            var existing = visual.Find(name);
            var go = existing != null ? existing.gameObject : Part(name, PrimitiveType.Sphere, visual);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.15f;
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.SetActive(false);
            return go.transform;
        }

        private static GameObject Part(string name, PrimitiveType kind, Transform parent)
        {
            var go = GameObject.CreatePrimitive(kind);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            return go;
        }

        private static (Material skin, Material face) Pedestrian(StringBuilder report)
        {
            var root = PrefabUtility.LoadPrefabContents(PedestrianPrefab);
            try
            {
                var visual = root.transform.Find("Visual") ?? throw new InvalidOperationException("No Visual in " + PedestrianPrefab);
                var body = visual.Find("Body").GetComponent<Renderer>();
                var head = visual.Find("Head").GetComponent<Renderer>();
                var face = visual.Find("Face").GetComponent<Renderer>().sharedMaterial;
                var anger = AddAngerParts(root, visual, body, head, head.sharedMaterial, 0f);
                root.GetComponent<TrafficPedestrian>().SetAnger(anger);
                PrefabUtility.SaveAsPrefabAsset(root, PedestrianPrefab);
                report.Append("pedestrian prefab: fists and anger; ");
                return (head.sharedMaterial, face);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // npc_angry and npc_punch, borrowing the cat boxer's warning and punch until clips of their own exist.
        private static void Audio(StringBuilder report)
        {
            var settings = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioSettings) ?? throw new InvalidOperationException("Missing " + AudioSettings);
            var data = new SerializedObject(settings);
            var list = data.FindProperty("sfx");
            SerializedProperty Find(string id)
            {
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == id) return list.GetArrayElementAtIndex(i);
                return null;
            }
            void Add(string id, string from, float volume, float interval)
            {
                if (Find(id) != null) { report.Append(id).Append(" kept; "); return; }
                var source = Find(from) ?? throw new InvalidOperationException("No sfx " + from);
                list.InsertArrayElementAtIndex(list.arraySize);
                var entry = list.GetArrayElementAtIndex(list.arraySize - 1);
                entry.FindPropertyRelative("id").stringValue = id;
                entry.FindPropertyRelative("clip").objectReferenceValue = source.FindPropertyRelative("clip").objectReferenceValue;
                entry.FindPropertyRelative("volume").floatValue = volume;
                entry.FindPropertyRelative("pitch").floatValue = 1f;
                entry.FindPropertyRelative("minDistance").floatValue = 2f;
                entry.FindPropertyRelative("maxDistance").floatValue = 35f;
                entry.FindPropertyRelative("minimumInterval").floatValue = interval;
                report.Append(id).Append(" <- ").Append(from).Append("; ");
            }
            Add("npc_angry", "cat_warning", 0.8f, 0.3f);
            Add("npc_punch", "cat_punch", 1f, 0.15f);
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        // The scene's one recipient keeps its object, name, components and references; only its look changes.
        private static void Recipient(Scene scene, Material skin, Material face, StringBuilder report)
        {
            var residents = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DeliveryResident>(true))
                .Where(r => r.gameObject.name == "Customer").ToArray();
            if (residents.Length != 1) throw new InvalidOperationException($"Expected one Customer recipient in {scene.path}, found {residents.Length}.");
            var resident = residents[0];
            var go = resident.gameObject;
            var shell = go.GetComponent<MeshRenderer>();
            var coat = shell != null ? shell.sharedMaterial : null;
            if (shell != null) shell.enabled = false;
            var capsule = go.GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                capsule.center = Vector3.zero;
                capsule.height = RecipientHeight;
                capsule.radius = RecipientRadius;
                capsule.direction = 1;
            }
            var visual = go.transform.Find("Visual");
            if (visual == null)
            {
                visual = new GameObject("Visual").transform;
                visual.SetParent(go.transform, false);
            }
            visual.localPosition = Vector3.down * RecipientPivot;
            visual.localRotation = Quaternion.identity;
            visual.localScale = Vector3.one;
            // Same shapes as PedestrianNetworkInstaller's walker; the coat keeps the recipient's own colour.
            var body = Shape(visual, "Body", PrimitiveType.Capsule, new Vector3(0f, 0.75f, 0f), new Vector3(0.5f, 0.75f, 0.5f), coat);
            var head = Shape(visual, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.65f, 0f), Vector3.one * 0.4f, skin);
            Shape(visual, "Face", PrimitiveType.Cube, new Vector3(0f, 1.65f, 0.18f), new Vector3(0.2f, 0.07f, 0.08f), face);
            var anger = AddAngerParts(go, visual, body, head, skin, RecipientPivot);
            resident.SetAnger(anger);
            EditorUtility.SetDirty(resident);
            EditorUtility.SetDirty(anger);
            // Door placement puts the pivot this high: the feet then rest on the ground.
            var session = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DeliverySession>(true)).FirstOrDefault();
            if (session != null)
            {
                var data = new SerializedObject(session);
                data.FindProperty("recipientHeight").floatValue = RecipientPivot + 0.02f;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            ActorModelInstaller.ConfigureRecipient(resident);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
            report.Append($"{scene.name}: recipient looks like a walker (coat {(coat != null ? coat.name : "none")}), fists and anger; ");
        }

        private static Renderer Shape(Transform parent, string name, PrimitiveType kind, Vector3 at, Vector3 scale, Material material)
        {
            var existing = parent.Find(name);
            var go = existing != null ? existing.gameObject : Part(name, kind, parent);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (material != null) renderer.sharedMaterial = material;
            return renderer;
        }
    }
}
