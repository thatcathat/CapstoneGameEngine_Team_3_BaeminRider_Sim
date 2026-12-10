using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // 경찰 단속: the team's police model and police car (Police.fbx, Car_Police.fbx, police_siren.wav, police_car_hit.wav)
    // made into a police walker and a police car prefab, the settings asset, and the event in both Myeongji scenes.
    // The baton is a plain dark cylinder in the right hand (team note in ad8689b: "경찰봉은 도형으로").
    public static class PoliceCrackdownInstaller
    {
        private const string Characters = "Assets/_Game/Art/Modeling/Character/";
        private const string Visuals = "Assets/_Game/Prefabs/Characters/";
        private const string SettingsPath = "Assets/_Game/Settings/PoliceCrackdownSettings.asset";
        private const string OfficerPath = "Assets/_Game/Prefabs/Hazards/PoliceOfficer.prefab";
        private const string CarPath = "Assets/_Game/Prefabs/Hazards/PoliceCar.prefab";
        private const string BatonMaterial = "Assets/_Game/Art/Materials/PoliceBaton.mat";
        private const string FacePath = "Assets/_Game/Art/Fonts/DeliveryCartoon/BlackHanSans-Regular.ttf";
        private static readonly string[] Scenes =
            { "Assets/_Game/Scenes/FourDistrictPrototype_Myeongji.unity", "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity" };

        [MenuItem("Delivery Rider/Apply Police Crackdown (Both Myeongji Scenes)")]
        public static void Apply() => Debug.Log(Install());

        // Batch: ucheck3.sh method DeliveryRider.Editor.PoliceCrackdownInstaller.Batch
        public static void Batch()
        {
            int code = 0;
            try { Debug.Log("[PoliceInstall] " + Install()); }
            catch (Exception error) { Debug.LogError("[PoliceInstall] 실패: " + error); code = 1; }
            EditorApplication.Exit(code);
        }

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var report = new StringBuilder();
            var settings = AssetDatabase.LoadAssetAtPath<PoliceCrackdownSettings>(SettingsPath);
            if (settings == null) { settings = ScriptableObject.CreateInstance<PoliceCrackdownSettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            BuildOfficerVisual(report);
            var carVisual = BuildCarVisual(report);
            var officer = BuildOfficer(report);
            var car = BuildCar(carVisual);
            var face = AssetDatabase.LoadAssetAtPath<Font>(FacePath) ?? throw new InvalidOperationException("Missing " + FacePath);
            var previous = SceneManager.GetActiveScene();
            try
            {
                foreach (string path in Scenes)
                {
                    var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
                    if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    try { InstallScene(scene, settings, officer, car, face); }
                    finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
                }
            }
            finally { if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous); }
            AssetDatabase.SaveAssets();
            return report.Append("Police crackdown (day 1) connected in both Myeongji scenes.").ToString();
        }

        private static void BuildOfficerVisual(StringBuilder report)
        {
            ActorModelInstaller.BuildCharacter("Police", 1.8f);
            // The police model has idle, run and a baton smash; it walks with the walkers' own walk (humanoid).
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/_Game/Art/Modeling/Animations/Police.controller");
            foreach (var state in controller.layers[0].stateMachine.states.Select(s => s.state))
            {
                if (state.name == "Walk") state.motion = Clip("Npc1", "|Walk_");
                if (state.name == "Punch") state.motion = Clip("Police", "|Smash_");
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            string path = Visuals + "PoliceVisual.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                CharacterRagdollInstaller.Configure(root);
                var hand = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "mixamorig:RightHand")
                    ?? throw new InvalidOperationException("Police right hand bone missing.");
                var old = hand.Find("Baton"); if (old != null) Object.DestroyImmediate(old.gameObject);
                var baton = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(baton.GetComponent<Collider>());
                baton.name = "Baton";
                baton.GetComponent<Renderer>().sharedMaterial = Baton();
                baton.transform.SetParent(hand, false);
                var scale = hand.lossyScale;
                // A 0.55 m stick, 5 cm thick, held across the fist and pointing forward-down along the hand.
                baton.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                baton.transform.localPosition = new Vector3(0f, 0.08f / scale.y, 0.18f / scale.z);
                baton.transform.localScale = new Vector3(0.05f / scale.x, 0.275f / scale.z, 0.05f / scale.y);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            report.AppendLine("PoliceVisual: Police.fbx, walk from Npc1, smash, ragdoll, baton");
        }

        private static AnimationClip Clip(string model, string marker) => AssetDatabase.LoadAllAssetsAtPath(Characters + model + ".fbx")
            .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__") && c.name.Contains(marker))
            ?? throw new InvalidOperationException(model + " clip " + marker + " missing");

        private static Material Baton()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(BatonMaterial);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.08f, 0.08f, 0.09f) };
            material.SetFloat("_Smoothness", 0.35f);
            AssetDatabase.CreateAsset(material, BatonMaterial);
            return material;
        }

        private static GameObject BuildCarVisual(StringBuilder report)
        {
            string path = Visuals + "Car_PoliceVisual.prefab";
            var importer = (ModelImporter)AssetImporter.GetAtPath("Assets/_Game/Art/Modeling/Objects/Car_Police.fbx");
            if (importer.importAnimation || importer.importCameras || importer.importLights)
            { importer.importAnimation = importer.importCameras = importer.importLights = false; importer.SaveAndReimport(); }
            var wrapper = new GameObject("Car_PoliceVisual");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Art/Modeling/Objects/Car_Police.fbx"));
                model.transform.SetParent(wrapper.transform, false); model.name = "Model";
                var front = model.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "HeadLight");
                if (front != null && front.bounds.center.z < ActorModelInstaller.BoundsOf(model).center.z)
                    model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                ActorModelInstaller.Fit(model, new Vector3(1.8f, 1.7f, 4.2f));
                report.AppendLine("Car_Police parts: " + string.Join(", ", model.GetComponentsInChildren<Renderer>(true)
                    .Select(r => r.name + "[" + string.Join("/", r.sharedMaterials.Select(m => m != null ? m.name : "-")) + "]")));
                PrefabUtility.SaveAsPrefabAsset(wrapper, path, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save " + path);
            }
            finally { Object.DestroyImmediate(wrapper); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        // The team's Smash_Police first; when its baton lands later than 0.6 s the spare Attack_Police (0.8 s, lands at 0.4 s)
        // takes the Punch state instead (coordinator 12/10).
        private const string SpareAttack = @"C:\UnityWork\ucheck-logs\assets\Police_Attack.fbx", AttackPath = Characters + "Police_Attack.fbx";
        private static (AnimationClip clip, float hit) ChooseSwing(StringBuilder report)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/_Game/Art/Modeling/Animations/Police.controller");
            var punch = controller.layers[0].stateMachine.states.Select(s => s.state).First(s => s.name == "Punch");
            var smash = Clip("Police", "|Smash_");
            punch.motion = smash;
            float smashHit = HitMoment(smash);
            report.AppendLine($"Smash_Police {smash.length:0.00}s, baton lands {smashHit:0.00}s");
            if (smashHit <= 0.6f || !System.IO.File.Exists(SpareAttack)) return (smash, smashHit);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(AttackPath) == null)
            {
                System.IO.File.Copy(SpareAttack, System.IO.Path.GetFullPath(AttackPath), true);
                AssetDatabase.ImportAsset(AttackPath);
            }
            var importer = (ModelImporter)AssetImporter.GetAtPath(AttackPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = AssetDatabase.LoadAllAssetsAtPath(Characters + "Police.fbx").OfType<Avatar>().First();
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.importCameras = importer.importLights = false;
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            foreach (var take in clips)
            {
                take.loopTime = take.loopPose = false;
                take.lockRootRotation = take.lockRootHeightY = take.lockRootPositionXZ = true;
                take.keepOriginalOrientation = take.keepOriginalPositionXZ = true; take.keepOriginalPositionY = false; take.heightFromFeet = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            var attack = AssetDatabase.LoadAllAssetsAtPath(AttackPath).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
            punch.motion = attack;
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            float attackHit = HitMoment(attack);
            report.AppendLine($"Attack_Police {attack.length:0.00}s, baton lands {attackHit:0.00}s (Smash too slow)");
            return (attack, attackHit);
        }

        // Where the right hand drops fastest in the Punch state: the moment the baton lands.
        private static float HitMoment(AnimationClip clip)
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Visuals + "PoliceVisual.prefab"));
            try
            {
                var animator = model.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                float last = float.NaN, fastest = 0f, at = clip.length * 0.5f;
                for (int i = 0; i <= 60; i++)
                {
                    float t = i / 60f;
                    animator.Play("Base Layer.Punch", 0, t);
                    animator.Update(0f);
                    float y = hand.position.y;
                    if (!float.IsNaN(last) && last - y > fastest) { fastest = last - y; at = t * clip.length; }
                    last = y;
                }
                return at;
            }
            finally { Object.DestroyImmediate(model); }
        }

        private static PoliceOfficer BuildOfficer(StringBuilder report)
        {
            var (swing, hit) = ChooseSwing(report);
            var root = PrefabUtility.LoadPrefabContents("Assets/_Game/Prefabs/Traffic/Pedestrian.prefab");
            try
            {
                root.name = "PoliceOfficer";
                var walker = root.GetComponent<TrafficPedestrian>();
                walker.ConfigureModels(new[] { AssetDatabase.LoadAssetAtPath<GameObject>(Visuals + "PoliceVisual.prefab") }, null);
                // Police do not take offence the walkers' way: the crackdown runs their chase.
                var anger = root.GetComponent<NpcAnger>();
                walker.SetAnger(null);
                if (anger != null) Object.DestroyImmediate(anger);
                var police = root.GetComponent<PoliceOfficer>() ?? root.AddComponent<PoliceOfficer>();
                police.ConfigureSwing(swing.length, hit);
                PrefabUtility.SaveAsPrefabAsset(root, OfficerPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(OfficerPath).GetComponent<PoliceOfficer>();
        }

        private static PoliceCruiser BuildCar(GameObject visual)
        {
            var root = PrefabUtility.LoadPrefabContents("Assets/_Game/Prefabs/Traffic/Car.prefab");
            try
            {
                root.name = "PoliceCar";
                root.GetComponent<TrafficCar>().ConfigureModels(new[] { visual });
                foreach (var old in root.GetComponents<AudioSource>()) Object.DestroyImmediate(old);
                var mixer = AssetDatabase.LoadAssetAtPath<GameAudioSettings>(AudioManagerSetup.SettingsPath);
                var siren = Source(root, "Assets/_Game/Sound/SoundEffect/police_siren.wav", true, 0.5f, mixer);
                var impact = Source(root, "Assets/_Game/Sound/SoundEffect/police_car_hit.wav", false, 0.9f, mixer);
                var cruiser = root.GetComponent<PoliceCruiser>() ?? root.AddComponent<PoliceCruiser>();
                cruiser.Configure(siren, impact);
                PrefabUtility.SaveAsPrefabAsset(root, CarPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            return AssetDatabase.LoadAssetAtPath<GameObject>(CarPath).GetComponent<PoliceCruiser>();
        }

        private static AudioSource Source(GameObject root, string clip, bool loop, float volume, GameAudioSettings audio)
        {
            var source = root.AddComponent<AudioSource>();
            source.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clip) ?? throw new InvalidOperationException("Missing " + clip);
            source.loop = loop; source.playOnAwake = false; source.volume = volume;
            source.spatialBlend = 1f; source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 6f; source.maxDistance = 90f;
            source.dopplerLevel = 0f;
            if (audio != null) source.outputAudioMixerGroup = audio.SfxOutput;
            return source;
        }

        private static void InstallScene(Scene scene, PoliceCrackdownSettings settings, PoliceOfficer officer, PoliceCruiser car, Font face)
        {
            var session = Find<DeliverySession>(scene); var walks = Find<PedestrianNetwork>(scene); var traffic = Find<TrafficNetwork>(scene);
            if (session == null || walks == null || traffic == null) throw new InvalidOperationException("Missing scene networks in " + scene.path);
            var host = Find<PoliceCrackdownEvent>(scene);
            if (host == null)
            {
                var go = new GameObject("PoliceCrackdownEvent"); SceneManager.MoveGameObjectToScene(go, scene);
                host = go.AddComponent<PoliceCrackdownEvent>();
            }
            var wasted = host.GetComponent<WastedScreen>() ?? host.gameObject.AddComponent<WastedScreen>();
            wasted.Configure(face);
            if (host.GetComponent<PoliceWantedHud>() == null) host.gameObject.AddComponent<PoliceWantedHud>();
            var data = new SerializedObject(host);
            data.FindProperty("session").objectReferenceValue = session;
            data.FindProperty("pedestrians").objectReferenceValue = walks;
            data.FindProperty("traffic").objectReferenceValue = traffic;
            data.FindProperty("settings").objectReferenceValue = settings;
            data.FindProperty("officerPrefab").objectReferenceValue = officer;
            data.FindProperty("carPrefab").objectReferenceValue = car;
            data.FindProperty("wasted").objectReferenceValue = wasted;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(wasted);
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
    }
}
