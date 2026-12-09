using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // Keeps the existing gameplay prefabs, tuning and collision roots; replaces their presentation.
    public static class ActorModelInstaller
    {
        private const string Characters = "Assets/_Game/Art/Modeling/Character/";
        private const string Objects = "Assets/_Game/Art/Modeling/Objects/";
        private const string Visuals = "Assets/_Game/Prefabs/Characters/";
        private const string Controllers = "Assets/_Game/Art/Modeling/Animations/";
        private const string Imported = "ImportedModel";

        [MenuItem("Delivery Rider/Apply Actor Models")]
        public static void Apply() => Debug.Log(Install());
        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            Folder(Visuals.TrimEnd('/')); Folder(Controllers.TrimEnd('/'));
            var report = new StringBuilder();
            var names = new[] { "Npc1", "Npc2", "Npc3", "Npc4", "Npc5", "Doll_Anim", "CatBoxer_Anim", "Muscle", "Police" };
            foreach (var name in names) PrepareImport(Characters + name + ".fbx", true);
            foreach (var name in names.Where(n => n != "Police"))
            {
                BuildCharacter(name, name == "Muscle" ? 3f : name == "CatBoxer_Anim" ? 1.4f : 1.8f);
                report.AppendLine(name + ": visual and animation controller");
            }
            Edit("Assets/_Game/Prefabs/Traffic/Pedestrian.prefab", ConfigurePedestrian);
            Edit("Assets/_Game/Prefabs/Hazards/BoxerCat.prefab", ConfigureBoxer);
            Edit("Assets/_Game/Prefabs/Hazards/Muscleman.prefab", ConfigureMuscleman);
            for (int i = 1; i <= 3; i++)
            {
                string name = "Car_Npc" + i;
                PrepareImport(Objects + name + ".fbx", false); BuildCar(name);
            }
            Edit("Assets/_Game/Prefabs/Traffic/Car.prefab", ConfigureCar);
            report.AppendLine(RecipientModelInstaller.InstallAll());
            AssetDatabase.SaveAssets();
            return report.Append("Pedestrians, celebrity, boxer, muscleman and 3 car appearances connected. Police reserved for its event.").ToString();
        }

        private static void PrepareImport(string path, bool animated)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter ?? throw new InvalidOperationException("Missing " + path);
            importer.importCameras = false; importer.importLights = false;
            if (animated)
            {
                if (path.Contains("CatBoxer")) importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
                foreach (var clip in clips)
                {
                    clip.loopTime = !clip.name.Contains("Punch") && !clip.name.Contains("Smash");
                    clip.loopPose = clip.loopTime;
                    clip.lockRootRotation = true; clip.keepOriginalOrientation = true;
                    clip.lockRootPositionXZ = true; clip.lockRootHeightY = true;
                    clip.keepOriginalPositionXZ = true; clip.keepOriginalPositionY = false; clip.heightFromFeet = true;
                }
                importer.clipAnimations = clips;
            }
            else importer.importAnimation = false;
            importer.SaveAndReimport();
        }

        private static AnimationClip Clip(string model, string action) => AssetDatabase.LoadAllAssetsAtPath(Characters + model + ".fbx")
            .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__") && c.name.Contains("|" + action + "_"));
        private static AnimatorController Controller(string name)
        {
            string path = Controllers + name + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path) ?? AnimatorController.CreateAnimatorControllerAtPath(path);
            var idle = Clip(name, "Idle") ?? Clip(name, "Dance");
            var walk = Clip(name, "Walk") ?? (name == "Doll_Anim" ? Clip("Npc1", "Walk") : idle);
            var run = Clip(name, "Run") ?? Clip(name, "Dash") ?? Clip("Npc1", "Run");
            var motions = new[] { idle, walk, run, Clip(name, "Dance") ?? idle, Clip(name, "Punch") ?? idle };
            var stateNames = new[] { "Idle", "Walk", "Run", "Dance", "Punch" };
            var layers = controller.layers; layers[0].iKPass = name != "CatBoxer_Anim"; controller.layers = layers;
            var machine = layers[0].stateMachine;
            for (int i = 0; i < stateNames.Length; i++)
            {
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == stateNames[i]) ?? machine.AddState(stateNames[i]);
                state.motion = motions[i] ?? throw new InvalidOperationException(name + " missing " + stateNames[i]);
                state.writeDefaultValues = true;
                state.iKOnFeet = name != "CatBoxer_Anim";
                if (i == 0) machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller); return controller;
        }

        internal static void BuildCharacter(string name, float height)
        {
            var wrapper = new GameObject(name + "Visual");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Characters + name + ".fbx"));
                var alignment = new GameObject("Alignment"); alignment.transform.SetParent(wrapper.transform, false);
                model.transform.SetParent(alignment.transform, false); model.name = "Model";
                var animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
                if (animator.avatar == null) animator.avatar = AssetDatabase.LoadAllAssetsAtPath(Characters + name + ".fbx").OfType<Avatar>().FirstOrDefault();
                animator.runtimeAnimatorController = Controller(name); animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                if (name == "CatBoxer_Anim") Orient(alignment, "Nose", "Head");
                else Orient(alignment, "Eyes");
                Fit(alignment, new Vector3(0f, height, 0f));
                if (name.StartsWith("Npc") || name == "Doll_Anim" || name == "Muscle" || name == "CatBoxer_Anim")
                    CharacterEyesInstaller.Correct(wrapper, name, height);
                var renderers = model.GetComponentsInChildren<Renderer>(true);
                var head = renderers.Where(r => r.name == "Head" || r.name == "Hand").ToArray();
                var body = renderers.Where(r => !head.Contains(r) && r.name != "Eyes" && r.name != "Hair" && r.name != "Beard"
                    && r.name != "Nose" && r.name != "Mouth" && r.name != "Earrings").ToArray();
                var hand = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                model.AddComponent<CharacterModelVisual>().Configure(animator, body, head, hand, height, wrapper.transform);
                if (name.StartsWith("Npc") || name == "Doll_Anim") CharacterRagdollInstaller.Configure(wrapper);
                Save(wrapper, Visuals + name + "Visual.prefab");
            }
            finally { Object.DestroyImmediate(wrapper); }
        }
        private static void BuildCar(string name)
        {
            var wrapper = new GameObject(name + "Visual");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Objects + name + ".fbx"));
                model.transform.SetParent(wrapper.transform, false); model.name = "Model";
                Orient(model, "HeadLight"); Fit(model, new Vector3(1.8f, 1.7f, 4.2f));
                Save(wrapper, Visuals + name + "Visual.prefab");
            }
            finally { Object.DestroyImmediate(wrapper); }
        }

        // A skinned renderer's culling bounds are deliberately loose. Bake its import pose for scale and foot placement.
        internal static Bounds BoundsOf(GameObject root)
        {
            var bounds = new Bounds(); bool found = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh; bool temporary = renderer is SkinnedMeshRenderer;
                // FBX renderers contain a 100x import transform. Compensate it in the baked mesh before TransformPoint.
                if (renderer is SkinnedMeshRenderer skin) { mesh = new Mesh(); skin.BakeMesh(mesh, true); }
                else { var filter = renderer.GetComponent<MeshFilter>(); if (filter == null) continue; mesh = filter.sharedMesh; }
                try
                {
                    var local = mesh.bounds;
                    if (temporary)
                    {
                        foreach (var vertex in mesh.vertices)
                        {
                            var point = renderer.transform.TransformPoint(vertex);
                            if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; } else bounds.Encapsulate(point);
                        }
                    }
                    else for (int mask = 0; mask < 8; mask++)
                    {
                        var point = renderer.transform.TransformPoint(local.center + Vector3.Scale(local.extents,
                            new Vector3((mask & 1) == 0 ? -1f : 1f, (mask & 2) == 0 ? -1f : 1f, (mask & 4) == 0 ? -1f : 1f)));
                        if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; } else bounds.Encapsulate(point);
                    }
                }
                finally { if (temporary) Object.DestroyImmediate(mesh); }
            }
            if (!found || bounds.size.y <= 0.001f) throw new InvalidOperationException("Empty model " + root.name);
            return bounds;
        }
        private static void Orient(GameObject model, string marker, string reference = null)
        {
            if (model.GetComponentInChildren<Animator>() != null)
            {
                var preview = Object.Instantiate(model); preview.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    SampleIdle(preview);
                    var face = preview.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == marker);
                    var head = reference != null ? preview.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == reference) : null;
                    var centre = head != null ? BoundsOf(head.gameObject).center : BoundsOf(preview).center;
                    if (face != null && BoundsOf(face.gameObject).center.z < centre.z)
                        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
                finally { Object.DestroyImmediate(preview); }
                return;
            }
            var front = model.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == marker);
            if (front != null && front.bounds.center.z < BoundsOf(model).center.z)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }
        internal static void Fit(GameObject model, Vector3 size)
        {
            Bounds bounds;
            if (model.GetComponentInChildren<Animator>() != null)
            {
                // The exported bind pose has different foot/mesh bounds from the animated pose.
                // Measure a disposable idle preview; never save sampled bone transforms onto the FBX instance.
                var preview = Object.Instantiate(model);
                preview.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    SampleIdle(preview);
                    bounds = BoundsOf(preview);
                }
                finally { Object.DestroyImmediate(preview); }
            }
            else bounds = BoundsOf(model);
            var scale = size.x > 0f ? new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z)
                : Vector3.one * (size.y / bounds.size.y);
            model.transform.localScale = scale;
            model.transform.localPosition = -Vector3.Scale(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), scale);
        }
        private static void SampleIdle(GameObject root)
        {
            var animator = root.GetComponentInChildren<Animator>(); animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind(); animator.Play("Base Layer.Idle", 0, 0f); animator.Update(0f);
        }

        public static void ConfigurePedestrian(GameObject root)
        {
            var models = Enumerable.Range(1, 5).Select(i => Visual("Npc" + i)).ToArray();
            if (models.Any(m => m == null)) return;
            root.GetComponent<TrafficPedestrian>().ConfigureModels(models, Visual("Doll_Anim"));
            HidePrimitives(root.transform.Find("Visual"));
        }
        public static bool ConfigureRecipient(DeliveryResident resident)
        {
            var models = Enumerable.Range(1, 5).Select(i => Visual("Npc" + i)).ToArray();
            if (models.Any(m => m == null)) return false;
            var root = resident.transform;
            var anchor = root.Find("RecipientModel");
            if (anchor == null) { anchor = new GameObject("RecipientModel").transform; anchor.SetParent(root, false); }
            var capsule = resident.GetComponent<CapsuleCollider>();
            anchor.localPosition = capsule != null ? capsule.center - Vector3.up * (capsule.height * 0.5f) : Vector3.down;
            anchor.localRotation = Quaternion.identity; anchor.localScale = Vector3.one;
            while (anchor.childCount > 0) Object.DestroyImmediate(anchor.GetChild(0).gameObject);
            // Old scenes can have both a head on the root and a full primitive Visual hierarchy.
            // TextMeshPro uses MeshRenderer as well, so keep the recipient's label visible.
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.GetComponentInParent<TMPro.TMP_Text>() == null) renderer.enabled = false;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(models[0]);
            model.transform.SetParent(anchor, false);
            resident.ConfigureModels(models, anchor, model.GetComponentInChildren<CharacterModelVisual>());
            EditorUtility.SetDirty(resident);
            return true;
        }
        public static void ConfigureBoxer(GameObject root)
        {
            if (Visual("CatBoxer_Anim") == null) return;
            RemoveImported(root.transform); HidePrimitives(root.transform);
            var model = Attach("CatBoxer_Anim", root.transform);
            var data = new SerializedObject(root.GetComponent<BoxerCatHazard>());
            data.FindProperty("modelVisual").objectReferenceValue = model.GetComponentInChildren<CharacterModelVisual>(true);
            data.ApplyModifiedPropertiesWithoutUndo();
            AnimalModelInstaller.ConfigureBoxer(root);
        }
        public static void ConfigureMuscleman(GameObject root)
        {
            if (Visual("Muscle") == null) return;
            var data = new SerializedObject(root.GetComponent<MusclemanHazard>());
            var runner = data.FindProperty("runner").objectReferenceValue as Transform;
            if (runner == null) throw new InvalidOperationException("Muscleman runner missing.");
            RemoveImported(runner); HidePrimitives(runner);
            var model = Attach("Muscle", runner); model.transform.localScale = Vector3.one / runner.lossyScale.y;
            data.FindProperty("modelVisual").objectReferenceValue = model.GetComponentInChildren<CharacterModelVisual>(true);
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        public static void ConfigureCar(GameObject root)
        {
            if (root.name != "Car") return;
            var models = Enumerable.Range(1, 3).Select(i => Visual("Car_Npc" + i)).ToArray();
            if (models.Any(m => m == null)) return;
            var car = root.GetComponent<TrafficCar>(); car.ConfigureModels(models);
            var brake = new SerializedObject(car).FindProperty("brakeLights").objectReferenceValue as Renderer;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true)) if (renderer != brake) renderer.enabled = false;
        }
        private static GameObject Visual(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Visuals + name + "Visual.prefab");
        private static GameObject Attach(string name, Transform parent)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Visual(name));
            model.name = Imported; model.transform.SetParent(parent, false); return model;
        }
        private static void RemoveImported(Transform parent)
        { var old = parent.Find(Imported); if (old != null) Object.DestroyImmediate(old.gameObject); }
        private static void HidePrimitives(Transform parent)
        { if (parent != null) foreach (var r in parent.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false; }
        private static void Edit(string path, Action<GameObject> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try { edit(root); Save(root, path); } finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        private static void Save(GameObject root, string path)
        { PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved); if (!saved) throw new InvalidOperationException("Could not save " + path); }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int cut = path.LastIndexOf('/'); Folder(path.Substring(0, cut));
            AssetDatabase.CreateFolder(path.Substring(0, cut), path.Substring(cut + 1));
        }
    }
}
