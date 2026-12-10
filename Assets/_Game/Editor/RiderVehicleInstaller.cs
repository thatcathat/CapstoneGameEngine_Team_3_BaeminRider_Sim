using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // The team's Blender vehicles and skill props (Art/Modeling/Vehicles, Props; README_vehicles.txt of 12/10) on the
    // rider prefab: import settings, the two riding states on RiderDefault.controller, the models under the rider model's root,
    // the jetpack on Spine2, the umbrella in the right hand and the three presentation components. Running it again
    // gives the same result. RiderModelInstaller calls Attach when it rebuilds the rider prefab. Import settings and the
    // made assets (materials, flame) are in RiderVehicleInstaller.Assets.cs.
    // Batch: ucheck3.sh method DeliveryRider.Editor.RiderVehicleInstaller.Batch
    public static partial class RiderVehicleInstaller
    {
        private const string Root = "Assets/_Game/Art/Modeling/";
        private const string BicyclePath = Root + "Vehicles/Vehicle_Bicycle.fbx", ScooterPath = Root + "Vehicles/Vehicle_Scooter.fbx";
        private const string JetpackPath = Root + "Props/Prop_Jetpack.fbx", UmbrellaPath = Root + "Props/Prop_GlideUmbrella.fbx";
        private const string FlameMeshPath = Root + "Props/JetFlame_Cone.asset";
        private const string MaterialFolder = Root + "Materials/Vehicles";
        // The drawn rider (its avatar reads the riding clips).
        private const string RiderPath = Root + "Character/Rider_Default.fbx";
        // The riding clips are rigged on the inline rider's skeleton (Rider.fbx); the rider drawn in the game is the team's
        // base model (Rider_Default.fbx, RiderDefaultVisual.prefab and RiderDefault.controller since 12/10 d86de49).
        private const string ControllerPath = Root + "Animations/RiderDefault.controller";
        private const string PrefabPath = "Assets/_Game/Prefabs/Characters/RiderDefaultVisual.prefab";
        private static readonly (string path, string take)[] RideClips =
        {
            (Root + "Character/Rider_Bike.fbx", "Bike_Rider"), (Root + "Character/Rider_Scooter.fbx", "Scooter_Rider")
        };
        // README section 4: the socket on Spine2, from the bind pose; the jetpack's Mount sits at its origin.
        private static readonly Vector3 JetSocketPosition = new Vector3(0f, .0022f, -.0823f), JetSocketEuler = new Vector3(5.9f, 0f, 0f);
        private static readonly string[] GearNames = { "Vehicle_Bicycle", "Vehicle_Scooter", "JetpackSocket", "UmbrellaSocket" };

        [MenuItem("Delivery Rider/Apply Vehicle And Skill Models")]
        public static void Apply() => Debug.Log(Install());

        public static void Batch()
        {
            int code = 0;
            try { Debug.Log("[RiderVehicleInstaller] " + Install()); }
            catch (Exception error) { Debug.LogError("[RiderVehicleInstaller] " + error); code = 1; }
            EditorApplication.Exit(code);
        }

        public static string Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Use Edit Mode.");
            var report = new StringBuilder();
            foreach (var (path, take) in RideClips) ImportRideClip(path, take);
            foreach (var path in new[] { BicyclePath, ScooterPath, JetpackPath, UmbrellaPath }) report.Append(ImportModel(path)).Append("; ");
            AddRideStates();
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                report.Append(Attach(contents));
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Rider prefab save failed");
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
            AssetDatabase.SaveAssets();
            return report.ToString();
        }

        // On the rider visual (the prefab's contents or RiderModelInstaller's new root). The sockets are placed relative
        // to their bones, so the pose the model is in does not matter.
        internal static string Attach(GameObject riderVisual)
        {
            var model = riderVisual.GetComponentsInChildren<Animator>(true).Single().transform;
            foreach (var t in riderVisual.GetComponentsInChildren<Transform>(true).Where(t => GearNames.Contains(t.name)).ToArray())
                if (t != null) Object.DestroyImmediate(t.gameObject);
            foreach (var old in model.GetComponents<MonoBehaviour>())
                if (old is RiderVehicleVisual || old is RiderSkillPropVisual || old is RiderBackpackVisibility) Object.DestroyImmediate(old);
            Transform Find(Transform under, string name) => under.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);

            var bicycle = Place(BicyclePath, model);
            var scooter = Place(ScooterPath, model);
            bicycle.SetActive(false);
            scooter.SetActive(false);

            var spine = Find(model, "mixamorig:Spine2");
            var jetSocket = Socket("JetpackSocket", spine, model);
            jetSocket.localPosition = JetSocketPosition;
            jetSocket.localEulerAngles = JetSocketEuler;
            var jetpack = Place(JetpackPath, jetSocket);
            var flames = new[] { Flame(Find(jetpack.transform, "Nozzle.L")), Flame(Find(jetpack.transform, "Nozzle.R")) };
            jetpack.SetActive(false);

            // The fist's middle: between the wrist bone and the index knuckle. The prop script stands it up each frame.
            var hand = Find(model, "mixamorig:RightHand");
            var umbrellaSocket = Socket("UmbrellaSocket", hand, model);
            umbrellaSocket.position = Vector3.Lerp(hand.position, Find(model, "mixamorig:RightHandIndex1").position, .6f);
            umbrellaSocket.rotation = model.rotation;
            var umbrella = Place(UmbrellaPath, umbrellaSocket);
            umbrella.SetActive(false);

            var vehicle = model.gameObject.AddComponent<RiderVehicleVisual>();
            Wire(vehicle, ("animator", model.GetComponent<Animator>()), ("bicycle", bicycle), ("scooter", scooter),
                ("crank", Find(bicycle.transform, "Crank")), ("pedalLeft", Find(bicycle.transform, "Pedal.L")), ("pedalRight", Find(bicycle.transform, "Pedal.R")));
            WireArray(vehicle, "bicycleWheels", Find(bicycle.transform, "Wheel.F"), Find(bicycle.transform, "Wheel.B"));
            WireArray(vehicle, "scooterWheels", Find(scooter.transform, "Wheel.F"), Find(scooter.transform, "Wheel.B"));
            var props = model.gameObject.AddComponent<RiderSkillPropVisual>();
            Wire(props, ("jetpack", jetpack), ("umbrella", umbrella), ("umbrellaSocket", umbrellaSocket));
            WireArray(props, "flames", flames);
            var bag = model.gameObject.AddComponent<RiderBackpackVisibility>();
            Wire(bag, ("backpackAnchor", Find(riderVisual.transform, "BackpackAnchor")), ("vehicle", vehicle), ("props", props),
                ("blinkReference", Find(model, "Body").GetComponent<Renderer>()));

            return "탈것 2개·제트팩·우산 붙임; " + MeasureIdle(riderVisual);
        }

        // The FBX's own default pose lies on its front, so the sockets are measured in the Idle pose of a preview copy.
        private static string MeasureIdle(GameObject riderVisual)
        {
            var preview = Object.Instantiate(riderVisual);
            preview.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var animator = preview.GetComponentInChildren<Animator>(true);
                animator.Rebind();
                animator.Play("Base Layer.Idle", 0, 0f);
                animator.Update(0f);
                var model = animator.transform;
                string At(string name)
                {
                    var p = model.InverseTransformPoint(preview.GetComponentsInChildren<Transform>(true).Single(t => t.name == name).position);
                    return $"({p.x:0.000}, {p.y:0.000}, {p.z:0.000})";
                }
                return $"Idle에서 라이더 기준 제트팩 소켓 {At("JetpackSocket")} (README 바인드 포즈 0, 0.53, -0.065), 우산 소켓 {At("UmbrellaSocket")} "
                    + $"(README 우산 든 손 0.19, 0.75, 0.01), Spine2 {At("mixamorig:Spine2")}";
            }
            finally { Object.DestroyImmediate(preview); }
        }

        private static GameObject Place(string path, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new InvalidOperationException(path + " missing");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            instance.name = asset.name;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            return instance;
        }

        // A socket under a bone whose world scale matches the rider model's, so a prop modelled at the rider's size
        // keeps that size whatever scale the bone carries.
        private static Transform Socket(string name, Transform bone, Transform model)
        {
            var socket = new GameObject(name).transform;
            socket.SetParent(bone, false);
            socket.localScale = Vector3.one * (model.lossyScale.x / bone.lossyScale.x);
            return socket;
        }

        // A short cone along the nozzle's +Z (down), flickered by RiderSkillPropVisual.
        private static Transform Flame(Transform nozzle)
        {
            var flame = new GameObject("Flame", typeof(MeshFilter), typeof(MeshRenderer));
            flame.transform.SetParent(nozzle, false);
            flame.GetComponent<MeshFilter>().sharedMesh = FlameMesh();
            var renderer = flame.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = FlameMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return flame.transform;
        }

        private static void Wire(Object target, params (string field, Object value)[] values)
        {
            var data = new SerializedObject(target);
            foreach (var (field, value) in values) data.FindProperty(field).objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireArray(Object target, string field, params Object[] values)
        {
            var data = new SerializedObject(target);
            var array = data.FindProperty(field);
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
