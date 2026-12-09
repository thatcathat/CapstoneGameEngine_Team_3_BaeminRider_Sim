using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    public static class AnimalModelInstaller
    {
        private const string Models = "Assets/_Game/Art/Modeling/Animals/";
        private const string Visuals = "Assets/_Game/Prefabs/Animals/";
        private const string Animations = "Assets/_Game/Art/Modeling/Animations/Animals/";
        private const string Hazards = "Assets/_Game/Prefabs/Hazards";

        [MenuItem("Delivery Rider/Apply Animal Models")]
        public static void Apply() => Debug.Log(Install());
        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            Folder(Visuals.TrimEnd('/')); Folder(Animations.TrimEnd('/'));
            foreach (string name in new[] { "Chicken", "Duck", "Pigeon", "Cat", "Dog", "Dino" }) PrepareImport(name);
            Build("Chicken", 0.6f, 5.2f); Build("Duck", 0.6f, 2.6f);
            foreach (var path in HazardPaths())
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset.GetComponent<ChaseFlockHazard>() != null || asset.GetComponent<CrossingFlockHazard>() != null) Edit(path);
            }
            Build("Pigeon", 0.45f, 7.7f);
            foreach (var path in HazardPaths())
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset.GetComponent<PigeonSnatchHazard>() != null || asset.GetComponent<PigeonFlockHazard>() != null) Edit(path);
            }
            Build("Cat", 0.65f, 1f);
            ActorModelInstaller.BuildCharacter("CatBoxer_Anim", 1.4f);
            Edit(Hazards + "/BoxerCat.prefab");
            AssetDatabase.SaveAssets();
            return "Chicken/duck, pigeon thief/flock, ordinary cat and corrected boxer visuals connected. Dog/dino reserved.";
        }

        private static string[] HazardPaths() => AssetDatabase.FindAssets("t:Prefab", new[] { Hazards }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
        private static void PrepareImport(string name)
        {
            var importer = AssetImporter.GetAtPath(Models + name + ".fbx") as ModelImporter;
            if (importer == null) throw new InvalidOperationException("Missing animal " + name);
            importer.importCameras = false; importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.motionNodeName = "Root";
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.loopTime = true; clip.loopPose = true;
                clip.lockRootRotation = true; clip.keepOriginalOrientation = true;
                clip.lockRootPositionXZ = true; clip.keepOriginalPositionXZ = true;
                clip.lockRootHeightY = true; clip.keepOriginalPositionY = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static AnimatorController Controller(string name, AnimationClip move, AnimationClip idle)
        {
            string path = Animations + name + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            foreach (string stateName in new[] { "Idle", "Move" })
            {
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == stateName) ?? machine.AddState(stateName);
                state.motion = stateName == "Idle" ? idle : move;
                state.speed = 1f; state.writeDefaultValues = true;
                if (stateName == "Idle") machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller); return controller;
        }

        internal static void Build(string name, float height, float speed)
        {
            string path = Models + name + ".fbx";
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var motion = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
            var idle = IdlePose(name, source);
            var controller = Controller(name, motion, idle);
            var wrapper = new GameObject(name + "Visual");
            try
            {
                var alignment = new GameObject("Alignment"); alignment.transform.SetParent(wrapper.transform, false);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
                model.name = "Model"; model.transform.SetParent(alignment.transform, false);
                var animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().First();
                animator.runtimeAnimatorController = controller; animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                var preview = Object.Instantiate(alignment); preview.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    Sample(preview, "Idle", 0f);
                    var direction = Facing(preview, name);
                    float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
                    alignment.transform.localRotation = Quaternion.Euler(0f, -yaw, 0f);
                }
                finally { Object.DestroyImmediate(preview); }
                ActorModelInstaller.Fit(alignment, new Vector3(0f, height, 0f));
                Vector3 idlePosition = alignment.transform.localPosition, movePosition = idlePosition;
                if (name == "Pigeon")
                {
                    // The physical pigeon root is its body centre at the existing eye-height flight plane.
                    preview = Object.Instantiate(alignment); preview.hideFlags = HideFlags.HideAndDontSave;
                    try
                    {
                        Sample(preview, "Idle", 0f); idlePosition -= Bone(preview, "Body").position;
                        Sample(preview, "Move", 0.25f); movePosition -= Bone(preview, "Body").position;
                    }
                    finally { Object.DestroyImmediate(preview); }
                    alignment.transform.localPosition = idlePosition;
                }
                wrapper.AddComponent<AnimalModelVisual>().Configure(animator, alignment.transform, idlePosition, movePosition, speed, motion.length);
                Save(wrapper, Visuals + name + "Visual.prefab");
            }
            finally { Object.DestroyImmediate(wrapper); }
        }

        // Ground animals have no authored idle clip. Use a static bind pose; fold birds' wings while waiting.
        private static AnimationClip IdlePose(string name, GameObject source)
        {
            string path = Animations + name + "Idle.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool create = clip == null;
            if (create) clip = new AnimationClip { name = name + "Idle", frameRate = 30f };
            clip.ClearCurves();
            var pose = Object.Instantiate(source); pose.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                if (name == "Pigeon" || name == "Chicken") FoldWings(pose, name);
                foreach (var node in pose.GetComponentsInChildren<Transform>(true))
                {
                    if (node == pose.transform) continue;
                    string relative = AnimationUtility.CalculateTransformPath(node, pose.transform);
                    var position = node.localPosition; var rotation = node.localRotation; var scale = node.localScale;
                    Set(clip, relative, "m_LocalPosition.x", position.x); Set(clip, relative, "m_LocalPosition.y", position.y); Set(clip, relative, "m_LocalPosition.z", position.z);
                    Set(clip, relative, "m_LocalRotation.x", rotation.x); Set(clip, relative, "m_LocalRotation.y", rotation.y);
                    Set(clip, relative, "m_LocalRotation.z", rotation.z); Set(clip, relative, "m_LocalRotation.w", rotation.w);
                    Set(clip, relative, "m_LocalScale.x", scale.x); Set(clip, relative, "m_LocalScale.y", scale.y); Set(clip, relative, "m_LocalScale.z", scale.z);
                }
                var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                clip.EnsureQuaternionContinuity();
                if (create) AssetDatabase.CreateAsset(clip, path); else EditorUtility.SetDirty(clip);
            }
            finally { Object.DestroyImmediate(pose); }
            return clip;
        }
        private static void Set(AnimationClip clip, string path, string property, float value)
            => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), property), AnimationCurve.Constant(0f, 1f, value));
        private static void FoldWings(GameObject model, string name)
        {
            var forward = Facing(model, name); var right = Vector3.Cross(Vector3.up, forward);
            foreach (string side in new[] { "L", "R" })
            {
                var upper = Bone(model, "Wing." + side + ".Upper"); var tip = Bone(model, "Wing." + side + ".Tip");
                if (upper == null || tip == null) continue;
                var direction = tip.position - upper.position;
                var folded = -forward * 0.9f + right * (side == "L" ? -0.12f : 0.12f) - Vector3.up * 0.2f;
                if (direction.sqrMagnitude > 0.0001f) upper.rotation = Quaternion.FromToRotation(direction, folded) * upper.rotation;
            }
        }
        internal static Vector3 Facing(GameObject model, string name)
        {
            var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var marker = renderers.First(r => r.name == (name == "Dog" ? "Tongue" : name == "Cat" ? "Nose" : "Beak"));
            var head = renderers.FirstOrDefault(r => r.name == "Head");
            var centre = head != null ? ActorModelInstaller.BoundsOf(head.gameObject).center : Bone(model, "Head").position;
            var direction = Vector3.ProjectOnPlane(ActorModelInstaller.BoundsOf(marker.gameObject).center - centre, Vector3.up);
            if (direction.sqrMagnitude < 0.000001f) throw new InvalidOperationException("Cannot determine " + name + " facing.");
            return direction.normalized;
        }
        private static Transform Bone(GameObject model, string name) => model.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(t => t.name == name && t.GetComponent<Renderer>() == null);
        private static void Sample(GameObject model, string state, float time)
        {
            var animator = model.GetComponentInChildren<Animator>(); animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind(); animator.Play("Base Layer." + state, 0, time); animator.Update(0f);
        }

        public static void ConfigureHazard(GameObject root)
        {
            var chicken = root.GetComponent<ChaseFlockHazard>();
            var duck = root.GetComponent<CrossingFlockHazard>();
            var flock = root.GetComponent<PigeonFlockHazard>();
            var thief = root.GetComponent<PigeonSnatchHazard>();
            if (chicken != null) ConfigureBirds(chicken, "Chicken", false);
            if (duck != null) ConfigureBirds(duck, "Duck", false);
            if (flock != null)
            {
                ConfigureBirds(flock, "Pigeon", true);
                if (Visual("Pigeon") != null)
                {
                    var data = new SerializedObject(flock);
                    data.FindProperty("leftWings").arraySize = data.FindProperty("rightWings").arraySize = 0;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            if (thief != null && Visual("Pigeon") != null)
            {
                var data = new SerializedObject(thief);
                var pigeon = data.FindProperty("pigeon").objectReferenceValue as FoodThief;
                Attach("Pigeon", pigeon.transform, "AnimalModel", false);
                data.FindProperty("leftWing").objectReferenceValue = null;
                data.FindProperty("rightWing").objectReferenceValue = null;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            if (root.GetComponent<BoxerCatHazard>() != null) ActorModelInstaller.ConfigureBoxer(root);
        }
        private static void ConfigureBirds(Component owner, string species, bool flying)
        {
            if (Visual(species) == null) return;
            var birds = new SerializedObject(owner).FindProperty("birds");
            for (int i = 0; i < birds.arraySize; i++)
            {
                var bird = birds.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                if (bird == null) continue;
                var model = Attach(species, bird, "AnimalModel", flying); model.SetPhase(i * 0.137f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(model);
            }
        }
        public static void ConfigureBoxer(GameObject root)
        {
            if (Visual("Cat") == null) return;
            var cat = Attach("Cat", root.transform, "NormalCatModel", false);
            var data = new SerializedObject(root.GetComponent<BoxerCatHazard>());
            data.FindProperty("restModel").objectReferenceValue = cat;
            data.ApplyModifiedPropertiesWithoutUndo();
            var boxer = data.FindProperty("modelVisual").objectReferenceValue as CharacterModelVisual;
            if (boxer != null)
            {
                boxer.Root.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(boxer.Root);
            }
        }
        private static AnimalModelVisual Attach(string name, Transform parent, string childName, bool flying)
        {
            var old = parent.Find(childName); if (old != null) Object.DestroyImmediate(old.gameObject);
            var food = parent.Find("StolenFood");
            foreach (var renderer in parent.GetComponentsInChildren<MeshRenderer>(true))
                if (food == null || !renderer.transform.IsChildOf(food)) renderer.enabled = false;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Visual(name));
            model.name = childName; model.transform.SetParent(parent, false);
            var scale = parent.lossyScale;
            model.transform.localScale = new Vector3(1f / Mathf.Abs(scale.x), 1f / Mathf.Abs(scale.y), 1f / Mathf.Abs(scale.z));
            var view = model.GetComponent<AnimalModelVisual>();
            view.SetAlwaysMoving(flying);
            PrefabUtility.RecordPrefabInstancePropertyModifications(view);
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            return view;
        }
        private static GameObject Visual(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Visuals + name + "Visual.prefab");
        private static void Edit(string path)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try { ConfigureHazard(root); Save(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        private static void Save(GameObject root, string path)
        { PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved); if (!saved) throw new InvalidOperationException("Could not save " + path); }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int at = path.LastIndexOf('/'); Folder(path.Substring(0, at));
            AssetDatabase.CreateFolder(path.Substring(0, at), path.Substring(at + 1));
        }
    }
}
