using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    public static class DeliveryTargetUiInstaller
    {
        [MenuItem("Delivery Rider/Apply Pickup and Handoff UI")]
        public static void Apply() => Debug.Log(InstallActive());

        public static string InstallActive()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use Edit Mode after compilation.");
            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity" || scene.isDirty)
                throw new InvalidOperationException("Open the saved expanded Myeongji game scene.");
            var guide = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DestinationGuide>(true)).Single();
            Undo.RecordObject(guide, "Apply pickup and handoff UI");
            var data = new SerializedObject(guide);
            void Resource<T>(string field, string path) where T : UnityEngine.Object
            {
                data.FindProperty(field).objectReferenceValue = AssetDatabase.LoadAssetAtPath<T>(path)
                    ?? throw new InvalidOperationException("Missing UI resource: " + path);
            }
            Resource<TMP_FontAsset>("font", "Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset");
            Resource<Sprite>("rounded", "Assets/_Game/Art/UI/RoundedCard.png");
            foreach (var pair in new[] { ("storeIcon", "Store"), ("foodIcon", "Package"), ("recoveryIcon", "Recovery"), ("checkIcon", "Check") })
                Resource<Sprite>(pair.Item1, "Assets/_Game/Art/UI/DeliveryIcons/" + pair.Item2 + ".png");
            var session = (DeliverySession)data.FindProperty("session").objectReferenceValue;
            var recipientLabel = session.Recipient.GetComponentsInChildren<TextMeshPro>(true).SingleOrDefault(t => t.name == "CustomerLabel");
            data.FindProperty("legacyRecipientLabel").objectReferenceValue = recipientLabel;
            data.FindProperty("compactDistance").floatValue = 9f;
            data.FindProperty("ringDistance").floatValue = 9f;
            data.FindProperty("deliveryPromptDistance").floatValue = 2.2f;
            data.ApplyModifiedProperties();
            void Hide(Component component)
            {
                if (component == null || !component.gameObject.activeSelf) return;
                Undo.RecordObject(component.gameObject, "Hide old target label");
                component.gameObject.SetActive(false);
            }
            Hide(recipientLabel);
            Hide(data.FindProperty("beaconLabel").objectReferenceValue as Component);
            Hide(data.FindProperty("indicator").objectReferenceValue as Component);
            Hide(data.FindProperty("beacon").objectReferenceValue as Component);
            var ring = data.FindProperty("ring").objectReferenceValue as LineRenderer;
            if (ring == null) throw new InvalidOperationException("Missing ground ring.");
            Undo.RecordObject(ring, "Refine target ground ring");
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = 0.045f;
            ring.numCornerVertices = ring.numCapVertices = 3;
            ring.positionCount = 48;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / ring.positionCount;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.8f);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save target UI.");
            return "Pickup/handoff target cards configured; old floating labels hidden; thin ground ring saved. Gameplay and phone UI unchanged. No Play Mode.";
        }
    }
}
