using UnityEditor;
using UnityEngine;
namespace DeliveryRider.Editor
{
    public static class GroundFoodThiefInstaller
    {
        public static void Configure(GameObject root)
        {
            var citizen = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Traffic/Pedestrian.prefab");
            if (citizen == null || citizen.transform.Find("Visual") == null) throw new System.InvalidOperationException("Citizen visual missing");
            var thief = root.GetComponentInChildren<FoodThief>(true);
            foreach (string name in new[] { "Body", "Head", "Visual" })
            {
                var child = thief.transform.Find(name);
                if (child != null) Object.DestroyImmediate(child.gameObject);
            }
            var visual = Object.Instantiate(citizen.transform.Find("Visual").gameObject, thief.transform);
            visual.name = "Visual"; visual.transform.localPosition = Vector3.zero; visual.transform.localRotation = Quaternion.identity;
            var coat = visual.transform.Find("Body").GetComponent<Renderer>();
            const string materialPath = "Assets/_Game/Art/Materials/FoodThiefRed.mat";
            var red = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (red == null)
            {
                red = new Material(coat.sharedMaterial);
                AssetDatabase.CreateAsset(red, materialPath);
            }
            red.color = new Color(0.85f, 0.06f, 0.04f);
            EditorUtility.SetDirty(red);
            AssetDatabase.SaveAssetIfDirty(red);
            coat.sharedMaterial = red;
            var pole = root.transform.Find("Pole"); if (pole != null) Object.DestroyImmediate(pole.gameObject);
            var perch = root.transform.Find("Perch"); perch.localPosition = Vector3.zero;
            thief.transform.localPosition = Vector3.zero;
            foreach (var collider in thief.GetComponents<Collider>()) Object.DestroyImmediate(collider);
            var source = citizen.GetComponent<CapsuleCollider>();
            var capsule = thief.gameObject.AddComponent<CapsuleCollider>(); capsule.center = source.center; capsule.radius = source.radius; capsule.height = source.height;
            var body = thief.GetComponent<Rigidbody>(); body.useGravity = true; body.isKinematic = true; body.mass = citizen.GetComponent<Rigidbody>().mass;
            body.constraints = RigidbodyConstraints.FreezeRotation; body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var bag = thief.transform.Find("StolenFood"); if (bag != null) bag.localPosition = new Vector3(0.35f, 0.8f, 0.25f);
            var warning = root.transform.Find("Warning"); if (warning != null) warning.localPosition = Vector3.up * 2.1f;
        }
        [MenuItem("Delivery Rider/Apply Ground Food Thief")]
        public static void Apply()
        {
            const string path = "Assets/_Game/Prefabs/Hazards/PigeonSnatch.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try { Configure(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
