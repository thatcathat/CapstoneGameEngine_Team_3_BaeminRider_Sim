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
        private const string Model = "Assets/_Game/Art/Modeling/Character/Rider_Default.fbx";
        private const string ControllerPath = "Assets/_Game/Art/Modeling/Animations/RiderDefault.controller";
        private const string PrefabPath = "Assets/_Game/Prefabs/Characters/RiderDefaultVisual.prefab";
        private const string LegacyVisual = "Assets/_Game/Prefabs/Characters/RiderVisual.prefab";
        private const string ExpandedScene = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string PunchMaskPath = "Assets/_Game/Art/Modeling/Animations/RiderPunchUpperBody.mask";

        public static string InstallExpanded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var active = SceneManager.GetActiveScene();
            var target = SceneManager.GetSceneByPath(ExpandedScene);
            bool close = !target.IsValid() || !target.isLoaded;
            if (close) target = EditorSceneManager.OpenScene(ExpandedScene, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(target);
                return Install();
            }
            finally
            {
                if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
                // Preserve unsaved work on failure rather than silently discarding it.
                if (close && !target.isDirty) EditorSceneManager.CloseScene(target, true);
            }
        }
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
            GameObject instance;
            if (old != null && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old.gameObject) == PrefabPath)
                instance = old.gameObject;
            else
            {
                if (bag != null) bag.transform.SetParent(visualRoot, true);
                if (old != null) Object.DestroyImmediate(old.gameObject);
                instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
                instance.transform.SetParent(visualRoot, false); instance.name = "RiderVisual";
            }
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
            data.FindProperty("punchContactPhase").floatValue = MeasurePunchContact(instance);
            var alignment = instance.transform.Find("Alignment");
            Ref("inlineAlignment", alignment);
            data.FindProperty("inlineRestPosition").vector3Value = alignment.localPosition;
            var skateLifts = MeasureInlineLifts(instance);
            data.FindProperty("inlineStandLift").animationCurveValue = skateLifts[0];
            data.FindProperty("inlineGlideLift").animationCurveValue = skateLifts[1];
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
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed");
            return "New rider model, foot/inline states, skates and punch connected. Existing player, bag and phone preserved.";
        }
        private static void PrepareImport()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = c.name.Contains("Idle") || c.name.Contains("Walk") || c.name.Contains("Run");
                c.loopPose = c.loopTime;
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
            var names = new[] { "Idle", "Walk", "Run", "Inline", "Jump", "GetUpFront", "GetUpBack", "InlineJump" };
            var clips = new[] { Clip("Rider_Default", "Idle"), Clip("Rider_Default", "Walk"), Clip("Rider_Default", "Run"),
                Clip("Rider", "Inline"), Clip("Rider_Default", "Jump"), Clip("Rider", "Getup_Front"), Clip("Rider", "Getup_Back"),
                Clip("Rider", "Jump") };
            var layers = controller.layers; layers[0].iKPass = true; controller.layers = layers;
            var machine = controller.layers[0].stateMachine;
            for (int i = 0; i < names.Length; i++)
            {
                var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == names[i]) ?? machine.AddState(names[i]);
                state.motion = clips[i]; state.writeDefaultValues = true;
                if (i == 0) machine.defaultState = state;
            }
            const string punchLayer = "Punch Upper Body";
            if (controller.layers.All(l => l.name != punchLayer)) controller.AddLayer(punchLayer);
            layers = controller.layers;
            int index = Array.FindIndex(layers, l => l.name == punchLayer);
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(PunchMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, PunchMaskPath);
            }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            EditorUtility.SetDirty(mask);
            var upper = layers[index];
            upper.avatarMask = mask;
            upper.defaultWeight = 0f;
            upper.iKPass = false;
            var punch = upper.stateMachine.states.Select(x => x.state).FirstOrDefault(x => x.name == "Punch")
                ?? upper.stateMachine.AddState("Punch");
            punch.motion = Clip("Rider_Default", "Punch");
            punch.writeDefaultValues = false;
            punch.speed = 0f; // Runtime samples contact/recovery independently of locomotion playback rate.
            upper.stateMachine.defaultState = punch;
            layers[index] = upper;
            controller.layers = layers;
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
                AddInlineSkates(animator);
                // The bicycle, scooter, jetpack and umbrella (RiderVehicleInstaller) are part of the rider visual.
                RiderVehicleInstaller.Attach(root);
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r.sharedMaterials.Any(m => m == null)) throw new InvalidOperationException("Missing rider material");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Visual prefab save failed");
            }
            finally { if (preview != null) Object.DestroyImmediate(preview); Object.DestroyImmediate(root); }
        }
        private static AnimationCurve[] MeasureInlineLifts(GameObject instance)
        {
            var preview = Object.Instantiate(instance);
            preview.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = preview.GetComponentInChildren<Animator>();
                var wheels = preview.GetComponentsInChildren<MeshFilter>(true).Where(x => x.name == "Wheel").ToArray();
                var points = wheels.Select(x => x.sharedMesh.vertices).ToArray();
                animator.Rebind();
                AnimationCurve LiftFor(string state, int samples)
                {
                    var keys = new Keyframe[samples + 1];
                    if (wheels.Length != 2) throw new InvalidOperationException("Expected two skate meshes.");
                    for (int i = 0; i < samples; i++)
                    {
                        float phase = (float)i / samples;
                        animator.Play("Base Layer." + state, 0, phase);
                        animator.Update(0f);
                        float low = float.PositiveInfinity;
                        for (int j = 0; j < wheels.Length; j++)
                        {
                            var toGround = preview.transform.worldToLocalMatrix * wheels[j].transform.localToWorldMatrix;
                            foreach (var point in points[j])
                                low = Mathf.Min(low, toGround.MultiplyPoint3x4(point).y);
                        }
                        float lift = Mathf.Max(0f, .004f - low);
                        if (lift > .4f) throw new InvalidOperationException("Unexpected skate placement for " + state);
                        keys[i] = new Keyframe(phase, lift);
                    }
                    keys[samples] = new Keyframe(1f, keys[0].value);
                    var curve = new AnimationCurve(keys);
                    for (int i = 0; i < keys.Length; i++)
                    {
                        AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                        AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    }
                    return curve;
                }
                return new[] { LiftFor("Idle", 32), LiftFor("Inline", 48) };
            }
            finally { Object.DestroyImmediate(preview); }
        }

        private static float MeasurePunchContact(GameObject instance)
        {
            // Sample a disposable copy: the scene object must keep its authored transforms.
            var preview = Object.Instantiate(instance);
            preview.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = preview.GetComponentInChildren<Animator>();
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                int layer = animator.GetLayerIndex("Punch Upper Body");
                animator.Rebind();
                animator.Play("Base Layer.Idle", 0, 0f);
                animator.SetLayerWeight(layer, 1f);
                float bestPhase = .35f, bestReach = float.NegativeInfinity;
                for (int i = 3; i <= 23; i++)
                {
                    float phase = i / 30f;
                    animator.Play("Punch Upper Body.Punch", layer, phase);
                    animator.Update(0f);
                    float reach = Vector3.Dot(hand.position - chest.position, preview.transform.forward);
                    if (reach > bestReach) { bestReach = reach; bestPhase = phase; }
                }
                return bestPhase;
            }
            finally { Object.DestroyImmediate(preview); }
        }

        private static void AddInlineSkates(Animator target)
        {
            var sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LegacyVisual);
            var source = Object.Instantiate(sourcePrefab);
            source.hideFlags = HideFlags.HideAndDontSave;
            var baked = new Mesh();
            try
            {
                var oldAnimator = source.GetComponentInChildren<Animator>();
                oldAnimator.Rebind();
                oldAnimator.Play("Base Layer.Idle", 0, 0f);
                oldAnimator.Update(0f);
                var wheel = source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x => x.name == "Wheel");
                wheel.BakeMesh(baked, true);
                var points = baked.vertices;
                var norms = baked.normals;
                var tex = baked.uv;
                var triangles = baked.triangles;
                var feet = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
                var oldFeet = feet.Select(oldAnimator.GetBoneTransform).ToArray();
                if (points.Length == 0 || wheel.sharedMaterials.Length != 1)
                    throw new InvalidOperationException("Expected the original two-skate mesh with one material.");
                for (int i = 0; i < points.Length; i++) points[i] = wheel.transform.TransformPoint(points[i]);

                for (int side = 0; side < feet.Length; side++)
                {
                    var foot = oldFeet[side];
                    var v = new System.Collections.Generic.List<Vector3>();
                    var n = new System.Collections.Generic.List<Vector3>();
                    var uv = new System.Collections.Generic.List<Vector2>();
                    var t = new System.Collections.Generic.List<int>();
                    var indices = new System.Collections.Generic.Dictionary<int, int>();
                    var toFoot = Quaternion.Inverse(foot.rotation);
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        var centre = (points[triangles[i]] + points[triangles[i+1]] + points[triangles[i+2]]) / 3f;
                        if ((centre - foot.position).sqrMagnitude > (centre - oldFeet[1 - side].position).sqrMagnitude) continue;
                        for (int j = i; j < i+3; j++)
                        {
                            int index = triangles[j];
                            if (!indices.TryGetValue(index, out int vertex))
                            {
                                indices.Add(index, vertex = v.Count);
                                v.Add(toFoot * (points[index] - foot.position));
                                if (norms.Length == points.Length) n.Add(toFoot * wheel.transform.TransformDirection(norms[index]));
                                if (tex.Length == points.Length) uv.Add(tex[index]);
                            }
                            t.Add(vertex);
                        }
                    }
                    if (t.Count == 0) throw new InvalidOperationException("Cannot separate the original skate geometry.");
                    var mesh = new Mesh { name = side == 0 ? "RiderSkateLeft" : "RiderSkateRight" };
                    mesh.SetVertices(v); mesh.SetTriangles(t, 0);
                    if (n.Count == v.Count) mesh.SetNormals(n); else mesh.RecalculateNormals();
                    if (uv.Count == v.Count) mesh.SetUVs(0, uv);
                    mesh.RecalculateBounds();
                    var path = "Assets/_Game/Art/Modeling/Objects/" + mesh.name + ".asset";
                    var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
                    else { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); }
                    var bone = target.GetBoneTransform(feet[side]);
                    var child = new GameObject("Wheel");
                    child.transform.SetParent(bone, false);
                    var scale = bone.lossyScale;
                    child.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
                    child.AddComponent<MeshFilter>().sharedMesh = saved;
                    var renderer = child.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = wheel.sharedMaterial;
                    renderer.enabled = false;
                }
            }
            finally { Object.DestroyImmediate(baked); Object.DestroyImmediate(source); }
        }

        private static void Sample(GameObject root)
        {
            var a = root.GetComponentInChildren<Animator>(); a.Rebind(); a.Play("Base Layer.Idle", 0, 0); a.Update(0);
        }
    }
}
