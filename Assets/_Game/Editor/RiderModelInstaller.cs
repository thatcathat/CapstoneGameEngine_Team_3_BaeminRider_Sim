using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    public static class RiderModelInstaller
    {
        private const string Model = "Assets/_Game/Art/Modeling/Character/Rider.fbx";
        private const string ControllerPath = "Assets/_Game/Art/Modeling/Animations/Rider.controller";
        private const string PrefabPath = "Assets/_Game/Prefabs/Characters/RiderVisual.prefab";
        [MenuItem("Delivery Rider/Apply Rider Model")]
        public static void Apply() => Debug.Log(Install());
        public static string Install()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.isDirty)
                throw new InvalidOperationException("Use saved Edit Mode.");
            var player = scene.GetRootGameObjects().Single(r => r.GetComponent<RiderMotor>() != null);
            var visualRoot = player.transform.Find("VisualRoot");
            var capsule = player.GetComponent<CapsuleCollider>();
            PrepareImport();
            var controller = BuildController();
            BuildVisual(controller, capsule.height * .98f);
            var old = visualRoot.Find("RiderVisual");
            // Keep the session's original bag object and reference on a reinstall.
            var session = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DeliverySession>(true)).Single();
            var sessionData = new SerializedObject(session);
            var bag = sessionData.FindProperty("foodBag").objectReferenceValue as GameObject;
            if (bag != null) bag.transform.SetParent(visualRoot, true);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
            instance.transform.SetParent(visualRoot, false); instance.name = "RiderVisual";
            instance.transform.localPosition = capsule.center - Vector3.up * (capsule.height * .5f) + Vector3.up * .015f;
            var animator = instance.GetComponentInChildren<Animator>();
            foreach (var r in player.GetComponents<Renderer>()) r.enabled = false;
            foreach (var r in visualRoot.GetComponents<Renderer>()) r.enabled = false;
            foreach (string name in new[] { "Head", "Face" })
            {
                var primitive = visualRoot.Find(name);
                if (primitive != null) foreach (var r in primitive.GetComponentsInChildren<Renderer>()) r.enabled = false;
            }
            // Animator IK callbacks are sent to the Animator's own GameObject.
            var view = animator.GetComponent<RiderModelVisual>() ?? animator.gameObject.AddComponent<RiderModelVisual>();
            var data = new SerializedObject(view);
            void Ref(string field, Object value) => data.FindProperty(field).objectReferenceValue = value;
            Ref("motor", player.GetComponent<RiderMotor>()); Ref("session", session); Ref("animator", animator);
            Ref("visualRoot", visualRoot); Ref("phoneGrip", instance.GetComponentsInChildren<Transform>(true).Single(t => t.name == "PhoneGrip"));
            Ref("feetSpace", instance.transform);
            var wheels = instance.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Wheel").ToArray();
            var array = data.FindProperty("skateParts"); array.arraySize = wheels.Length;
            for (int i = 0; i < wheels.Length; i++) { array.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i]; wheels[i].enabled = false; }
            data.ApplyModifiedPropertiesWithoutUndo();
            var reaction = player.GetComponent<RiderReactionVisual>(); var reactionData = new SerializedObject(reaction);
            reactionData.FindProperty("animatedGetUp").boolValue = true; reactionData.ApplyModifiedPropertiesWithoutUndo();
            if (bag != null)
            {
                var anchor = instance.GetComponentsInChildren<Transform>(true).Single(t => t.name == "BackpackAnchor");
                bag.transform.SetParent(anchor, false); bag.transform.localPosition = Vector3.zero;
                bag.transform.localRotation = Quaternion.identity; bag.transform.localScale = new Vector3(.70f, .80f, .42f);
            }
            var phone = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<RiderPhone>(true)).Single();
            var phoneData = new SerializedObject(phone); phoneData.FindProperty("heldSize").floatValue = 1.15f;
            phoneData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed");
            return "Rider model and 7 motion states connected; capsule, motor, bag identity and phone recovery preserved.";
        }
        private static void PrepareImport()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = c.name.Contains("Idle") || c.name.Contains("Inline"); c.loopPose = c.loopTime;
                c.lockRootRotation = true; c.keepOriginalOrientation = true;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                c.lockRootHeightY = true; c.keepOriginalPositionY = false; c.heightFromFeet = true;
            }
            importer.importCameras = false; importer.importLights = false;
            importer.clipAnimations = clips; importer.SaveAndReimport();
        }
        private static AnimationClip Clip(string model, string action) => AssetDatabase.LoadAllAssetsAtPath(
            "Assets/_Game/Art/Modeling/Character/" + model + ".fbx").OfType<AnimationClip>()
            .First(c => !c.name.StartsWith("__") && c.name.Contains("|" + action + "_"));
        private static AnimatorController BuildController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath)
                ?? AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var names = new[] { "Idle", "Walk", "Run", "Inline", "Jump", "GetUpFront", "GetUpBack" };
            var clips = new[] { Clip("Rider", "Idle"), Clip("Npc1", "Walk"), Clip("Npc1", "Run"),
                Clip("Rider", "Inline"), Clip("Rider", "Jump"), Clip("Rider", "Getup_Front"), Clip("Rider", "Getup_Back") };
            var layers = controller.layers; layers[0].iKPass = true; controller.layers = layers;
            var machine = controller.layers[0].stateMachine;
            for (int i = 0; i < names.Length; i++)
            {
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == names[i]) ?? machine.AddState(names[i]);
                state.motion = clips[i]; state.writeDefaultValues = true;
                if (i == 0) machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller); AssetDatabase.SaveAssetIfDirty(controller); return controller;
        }
        private static void BuildVisual(AnimatorController controller, float height)
        {
            var root = new GameObject("RiderVisual"); GameObject preview = null;
            try
            {
                var align = new GameObject("Alignment"); align.transform.SetParent(root.transform, false);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
                model.transform.SetParent(align.transform, false); model.name = "Model";
                var animator = model.GetComponent<Animator>(); animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                preview = Object.Instantiate(root); preview.hideFlags = HideFlags.HideAndDontSave;
                Sample(preview);
                var head = preview.GetComponentsInChildren<Renderer>().Single(r => r.name == "Head");
                var eyes = preview.GetComponentsInChildren<Renderer>().Single(r => r.name == "Eyes");
                if (ActorModelInstaller.BoundsOf(eyes.gameObject).center.z < ActorModelInstaller.BoundsOf(head.gameObject).center.z)
                    align.transform.localRotation = Quaternion.Euler(0, 180, 0);
                Object.DestroyImmediate(preview); preview = null;
                ActorModelInstaller.Fit(align, Vector3.up * height);
                preview = Object.Instantiate(root); preview.hideFlags = HideFlags.HideAndDontSave; Sample(preview);
                var pAnimator = preview.GetComponentInChildren<Animator>();
                void Anchor(string name, HumanBodyBones bone, Vector3 point, Quaternion rotation)
                {
                    var sample = pAnimator.GetBoneTransform(bone); var target = animator.GetBoneTransform(bone);
                    var t = new GameObject(name).transform; t.SetParent(target, false);
                    t.localPosition = sample.InverseTransformPoint(point);
                    t.localRotation = Quaternion.Inverse(sample.rotation) * rotation;
                    var s = sample.lossyScale; t.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
                }
                var hand = pAnimator.GetBoneTransform(HumanBodyBones.RightHand);
                Anchor("PhoneGrip", HumanBodyBones.RightHand, hand.position + Vector3.up * .025f + Vector3.forward * .025f,
                    Quaternion.Euler(45, 0, 0));
                var body = preview.GetComponentsInChildren<Renderer>().Single(r => r.name == "Body");
                float back = ActorModelInstaller.BoundsOf(body.gameObject).min.z - .21f + .02f;
                Anchor("BackpackAnchor", HumanBodyBones.Chest, new Vector3(0, height * .56f, back), Quaternion.identity);
                // The bicycle, scooter, jetpack and umbrella (RiderVehicleInstaller) are part of the rider visual.
                RiderVehicleInstaller.Attach(root);
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                    if (r.sharedMaterials.Any(m => m == null)) throw new InvalidOperationException("Missing rider material");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Visual prefab save failed");
            }
            finally { if (preview != null) Object.DestroyImmediate(preview); Object.DestroyImmediate(root); }
        }
        private static void Sample(GameObject root)
        {
            var a = root.GetComponentInChildren<Animator>(); a.Rebind(); a.Play("Base Layer.Idle", 0, 0); a.Update(0);
        }
    }
}
