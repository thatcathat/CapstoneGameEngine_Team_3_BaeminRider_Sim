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
                root.AddComponent<DinosaurModelVisual>().Configure(animator, head, jaw, mouth, 6.5f, width);
                PrefabUtility.SaveAsPrefabAsset(root, Visual, out bool saved);
                if (!saved) throw new InvalidOperationException("Dinosaur prefab save failed.");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
