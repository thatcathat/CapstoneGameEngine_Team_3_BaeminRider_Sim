using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeliveryRider.EditorTools
{
    public static class PhoneDropInstaller
    {
        public const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        public const string PrefabPath = "Assets/_Game/Prefabs/Props/RecoveryPhone/DroppedPhone.prefab";
        private const string ArtFolder = "Assets/_Game/Art/Props/RecoveryPhone";

        [MenuItem("Delivery Rider/Install Droppable Phone")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Install the phone only in edit mode after compiling.");
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.isDirty) throw new InvalidOperationException("Save the open scene before installing the phone.");
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var session = Find<DeliverySession>(scene);
            var rider = Find<RiderMotor>(scene);
            var phone = Find<RiderPhone>(scene);
            var pause = Find<PauseReceipt>(scene);
            var hud = Find<GameHud>(scene);
            if (session == null || rider == null || phone == null || pause == null || hud == null)
                throw new InvalidOperationException("Expanded scene needs its session, rider, phone and pause receipt.");
            if (!new SerializedObject(hud).FindProperty("pauseOnReceipt").boolValue)
                throw new InvalidOperationException("Enable the independent pause receipt before gating gameplay UI.");
            var visual = rider.transform.Find("VisualRoot");
            var basis = visual != null ? visual.GetComponent<Renderer>()?.sharedMaterial : null;
            if (basis == null) throw new InvalidOperationException("No player material for a matching curved-world phone.");
            var prefab = BuildPrefab(basis);
            var recovery = rider.GetComponent<RiderPhoneRecovery>();
            if (recovery == null) recovery = Undo.AddComponent<RiderPhoneRecovery>(rider.gameObject);
            var recoveryData = new SerializedObject(recovery);
            Set(recoveryData, "session", session); Set(recoveryData, "rider", rider);
            Set(recoveryData, "presentation", phone); Set(recoveryData, "droppedPhonePrefab", prefab);
            recoveryData.FindProperty("groundMask").intValue = new SerializedObject(rider).FindProperty("groundMask").intValue;
            recoveryData.ApplyModifiedPropertiesWithoutUndo();
            var sessionData = new SerializedObject(session);
            Set(sessionData, "phoneRecovery", recovery); sessionData.ApplyModifiedPropertiesWithoutUndo();
            var gate = session.GetComponent<PhoneUiGate>();
            if (gate == null) gate = Undo.AddComponent<PhoneUiGate>(session.gameObject);
            var gateData = new SerializedObject(gate);
            Set(gateData, "session", session); gateData.ApplyModifiedPropertiesWithoutUndo();
            var guideRoot = session.transform.Find("PhoneRecoveryGuide");
            if (guideRoot == null)
            {
                guideRoot = new GameObject("PhoneRecoveryGuide").transform;
                guideRoot.SetParent(session.transform, false);
                Undo.RegisterCreatedObjectUndo(guideRoot.gameObject, "Add phone recovery guide");
            }
            var guide = guideRoot.GetComponent<DroppedPhoneGuide>();
            if (guide == null) guide = Undo.AddComponent<DroppedPhoneGuide>(guideRoot.gameObject);
            var guideData = new SerializedObject(guide);
            Set(guideData, "session", session); Set(guideData, "recovery", recovery); Set(guideData, "view", Camera.main);
            var phoneData = new SerializedObject(phone);
            Set(guideData, "font", phoneData.FindProperty("font").objectReferenceValue);
            Set(guideData, "rounded", phoneData.FindProperty("rounded").objectReferenceValue);
            guideData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the expanded scene.");
            AssetDatabase.SaveAssets();
        }

        private static T Find<T>(Scene scene) where T : Component
            => scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<T>(true)).SingleOrDefault();
        private static void Set(SerializedObject data, string field, Object value)
        {
            var property = data.FindProperty(field);
            if (property == null) throw new InvalidOperationException("Missing serialized field: " + field);
            property.objectReferenceValue = value;
        }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            Folder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
        private static Material Paint(string name, Material basis, Color color, bool luminous = false)
        {
            string path = ArtFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(basis) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", null);
            material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.15f);
            if (luminous)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 0.65f);
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
            }
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(material);
            return material;
        }
        private static GameObject BuildPrefab(Material basis)
        {
            Folder(ArtFolder); Folder("Assets/_Game/Prefabs/Props/RecoveryPhone");
            var yellow = Paint("PhoneCase", basis, CartoonUiStyle.Yellow);
            var ink = Paint("PhoneBezel", basis, CartoonUiStyle.Ink);
            var mint = Paint("PhoneScreen", basis, CartoonUiStyle.Mint, true);
            var preview = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("DroppedPhone");
            SceneManager.MoveGameObjectToScene(root, preview);
            try
            {
                Piece("YellowCase", PrimitiveType.Cube, new Vector3(0.22f, 0.44f, 0.035f), Vector3.zero, yellow);
                Piece("Bezel", PrimitiveType.Cube, new Vector3(0.197f, 0.411f, 0.007f), new Vector3(0f, 0f, -0.020f), ink);
                Piece("Screen", PrimitiveType.Quad, new Vector3(0.174f, 0.347f, 1f), new Vector3(0f, -0.003f, -0.024f), mint);
                Piece("Speaker", PrimitiveType.Quad, new Vector3(0.045f, 0.008f, 1f), new Vector3(0f, 0.186f, -0.024f), yellow);
                Piece("Home", PrimitiveType.Quad, new Vector3(0.040f, 0.007f, 1f), new Vector3(0f, -0.188f, -0.024f), yellow);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (prefab == null) throw new InvalidOperationException("Could not save dropped phone prefab.");
                return prefab;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }

            void Piece(string name, PrimitiveType type, Vector3 scale, Vector3 position, Material material)
            {
                var part = GameObject.CreatePrimitive(type); part.name = name;
                Object.DestroyImmediate(part.GetComponent<Collider>());
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = position; part.transform.localScale = scale;
                var renderer = part.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
                renderer.shadowCastingMode = type == PrimitiveType.Cube ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }
    }
}
