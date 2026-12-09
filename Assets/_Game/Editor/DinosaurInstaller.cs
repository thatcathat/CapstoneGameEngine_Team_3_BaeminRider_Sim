using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    public static class DinosaurInstaller
    {
        private const string Model = "Assets/_Game/Art/Modeling/Animals/Dino.fbx";
        private const string Visual = "Assets/_Game/Prefabs/Animals/DinosaurVisual.prefab";
        private const string Controller = "Assets/_Game/Art/Modeling/Animations/Animals/Dinosaur.controller";
        private const string Settings = "Assets/_Game/Settings/DinosaurSettings.asset";
        [MenuItem("Delivery Rider/Apply Dinosaur Event (Both Myeongji Scenes)")]
        public static void Apply() => Debug.Log(InstallBoth());
        public static string InstallBoth()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            BuildModel();
            AudioManagerSetup.AssignHazardSounds();
            var settings = AssetDatabase.LoadAssetAtPath<DinosaurSettings>(Settings);
            if (settings == null) { settings = ScriptableObject.CreateInstance<DinosaurSettings>(); AssetDatabase.CreateAsset(settings, Settings); }
            var previous = SceneManager.GetActiveScene();
            try
            {
                foreach (string path in new[] { "Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity", "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity" })
                {
                    var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
                    if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    try { Install(scene, settings); }
                    finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
                }
            }
            finally { if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); }
            AssetDatabase.SaveAssets();
            return "Dinosaur (day 2), meteor evacuation, audio and accident dev tools connected in both Myeongji scenes.";
        }
        private static void Install(Scene scene, DinosaurSettings settings)
        {
            var session = Find<DeliverySession>(scene); var roads = Find<RoadNetwork>(scene); var traffic = Find<TrafficNetwork>(scene);
            if (session == null || roads == null || traffic == null) throw new InvalidOperationException("Missing scene networks.");
            var host = Find<DinosaurEvent>(scene);
            if (host == null)
            {
                var go = new GameObject("DinosaurEvent"); SceneManager.MoveGameObjectToScene(go, scene);
                host = go.AddComponent<DinosaurEvent>();
            }
            var data = new SerializedObject(host);
            data.FindProperty("session").objectReferenceValue = session;
            data.FindProperty("traffic").objectReferenceValue = traffic;
            data.FindProperty("pedestrians").objectReferenceValue = Find<PedestrianNetwork>(scene);
            data.FindProperty("roads").objectReferenceValue = roads;
            data.FindProperty("settings").objectReferenceValue = settings;
            data.FindProperty("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(Visual).GetComponent<DinosaurModelVisual>();
            data.FindProperty("meteor").objectReferenceValue = Find<MeteorStrikeEvent>(scene);
            data.ApplyModifiedPropertiesWithoutUndo();
            var tools = Find<DevTools>(scene);
            if (tools != null)
            {
                var tool = new SerializedObject(tools); tool.FindProperty("dinosaurEvent").objectReferenceValue = host;
                tool.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
        }
        private static T Find<T>(Scene scene) where T : Component
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.activeInHierarchy) continue;
                var component = root.GetComponentInChildren<T>(); if (component != null) return component;
            }
            return null;
        }
        private static void BuildModel()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var clip = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(Controller);
            var machine = controller.layers[0].stateMachine;
            foreach (string name in new[] { "Idle", "Move" })
            {
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name) ?? machine.AddState(name);
                state.motion = clip; state.speed = name == "Idle" ? 0f : 1f;
                if (name == "Idle") machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            var root = new GameObject("DinosaurVisual");
            try
            {
                var alignment = new GameObject("Alignment"); alignment.transform.SetParent(root.transform, false);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source); model.transform.SetParent(alignment.transform, false);
                var animator = model.GetComponent<Animator>(); if (animator == null) animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind(); animator.Play("Base Layer.Idle", 0, 0f); animator.Update(0f);
                var head = model.GetComponentsInChildren<Transform>().First(t => t.name == "Head" && t.GetComponent<Renderer>() == null);
                var chin = model.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name == "Chin");
                var facing = Vector3.ProjectOnPlane(ActorModelInstaller.BoundsOf(chin.gameObject).center - head.position, Vector3.up);
                alignment.transform.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg, 0f);
                ActorModelInstaller.Fit(alignment, Vector3.up * 6.5f);
                var bounds = ActorModelInstaller.BoundsOf(chin.gameObject);
                var jaw = new GameObject("BiteJaw").transform; jaw.SetParent(head, false);
                chin.bones = chin.bones.Select(b => b == head ? jaw : b).ToArray();
                var mouth = new GameObject("MouthGrip").transform; mouth.SetParent(head, false);
                mouth.position = bounds.center + root.transform.forward * (bounds.extents.z * 0.7f);
                mouth.rotation = root.transform.rotation;
                float width = ActorModelInstaller.BoundsOf(alignment).size.x;
                var visual = root.AddComponent<DinosaurModelVisual>();
                visual.Configure(animator, head, jaw, mouth, 6.5f, width);
                ConfigureVolumes(root, visual);
                PrefabUtility.SaveAsPrefabAsset(root, Visual, out bool saved);
                if (!saved) throw new InvalidOperationException("Dinosaur prefab save failed.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void ConfigureVolumes(GameObject root, DinosaurModelVisual visual)
        {
            var bones = root.GetComponentsInChildren<Transform>();
            Transform Bone(string name) => bones.First(t => t.name == name);
            DinosaurModelVisual.Volume Shape(string start, string end, float radius)
            {
                var a = Bone(start); var b = Bone(end);
                return new DinosaurModelVisual.Volume { start = a, end = b, radius = radius,
                    localStart = root.transform.InverseTransformPoint(a.position), localEnd = root.transform.InverseTransformPoint(b.position) };
            }
            // Bone-sized capsules avoid treating empty space below the head/tail as a solid cylinder.
            var volumes = new[] {
                Shape("Pelvis", "Chest", 1.05f), Shape("Chest", "Head", 0.85f), Shape("Head", "Head_end", 1.05f),
                Shape("Tail.01", "Tail.02", 0.7f), Shape("Tail.02", "Tail.03", 0.45f), Shape("Tail.03", "Tail.03_end", 0.25f),
                Shape("Leg.L.Thigh", "Leg.L.Shin", 0.65f), Shape("Leg.R.Thigh", "Leg.R.Shin", 0.65f),
                Shape("Leg.L.Shin", "Leg.L.Foot_end", 0.48f), Shape("Leg.R.Shin", "Leg.R.Foot_end", 0.48f),
                Shape("Arm.L.Upper", "Arm.L.Forearm_end", 0.3f), Shape("Arm.R.Upper", "Arm.R.Forearm_end", 0.3f)
            };
            // Keep the anatomical cores slender. Cover mesh details outside them with small
            // bone-attached capsules, rather than inflating a whole leg to fit a single toe.
            var details = new System.Collections.Generic.List<Vector3>[volumes.Length];
            for (int i = 0; i < details.Length; i++) details[i] = new System.Collections.Generic.List<Vector3>();
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = new Mesh();
                try
                {
                    skin.BakeMesh(mesh, true); // Compensate for the FBX import scale.
                    foreach (var vertex in mesh.vertices)
                    {
                        var point = root.transform.InverseTransformPoint(skin.transform.TransformPoint(vertex));
                        int closest = 0; float best = float.PositiveInfinity;
                        for (int i = 0; i < volumes.Length; i++)
                        {
                            var edge = volumes[i].localEnd - volumes[i].localStart;
                            float t = edge.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(point - volumes[i].localStart, edge) / edge.sqrMagnitude) : 0f;
                            float surface = Vector3.Distance(point, volumes[i].localStart + edge * t) - volumes[i].radius;
                            if (surface < best) { best = surface; closest = i; }
                        }
                        if (best > -0.04f) details[closest].Add(point);
                    }
                }
                finally { Object.DestroyImmediate(mesh); }
            }
            var result = volumes.ToList();
            void Cover(System.Collections.Generic.List<Vector3> points, Transform anchor, int depth)
            {
                if (points.Count == 0) return;
                var bounds = new Bounds(points[0], Vector3.zero);
                foreach (var point in points) bounds.Encapsulate(point);
                int axis = bounds.size.x > bounds.size.y ? 0 : 1;
                if (bounds.size.z > bounds.size[axis]) axis = 2;
                var center = bounds.center;
                float radius = 0f;
                foreach (var point in points)
                {
                    var perpendicular = point - center; perpendicular[axis] = 0f;
                    radius = Mathf.Max(radius, perpendicular.magnitude);
                }
                if (radius > 0.65f && depth < 8 && points.Count > 3)
                {
                    points.Sort((a,b) => a[axis].CompareTo(b[axis]));
                    int half = points.Count / 2;
                    Cover(points.GetRange(0, half), anchor, depth + 1);
                    Cover(points.GetRange(half, points.Count - half), anchor, depth + 1);
                    return;
                }
                var a = center; var b = center; a[axis] = bounds.min[axis]; b[axis] = bounds.max[axis];
                result.Add(new DinosaurModelVisual.Volume { start = anchor, end = anchor, localStart = a, localEnd = b,
                    startOffset = anchor.InverseTransformPoint(root.transform.TransformPoint(a)),
                    endOffset = anchor.InverseTransformPoint(root.transform.TransformPoint(b)), radius = Mathf.Max(0.12f, radius + 0.04f) });
            }
            for (int i = 0; i < volumes.Length; i++)
            {
                // Each cluster follows the corresponding limb/head/tail during animation.
                var anchor = volumes[i].end;
                Cover(details[i], anchor, 0);
            }
            visual.ConfigureVolumes(result.ToArray());
        }
    }
}
