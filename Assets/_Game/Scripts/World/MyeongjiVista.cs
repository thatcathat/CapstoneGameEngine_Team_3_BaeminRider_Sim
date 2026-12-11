using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // The backdrop is shared by all cameras in the expanded map and has no gameplay components.
    internal static class MyeongjiVista
    {
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string PrefabName = "MyeongjiDistantNeighborhood";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= AddBackdrop;
            SceneManager.sceneLoaded += AddBackdrop;
        }

        private static void AddBackdrop(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath) return;
            var prefab = Resources.Load<GameObject>(PrefabName);
            if (prefab == null) return;
            var instance = Object.Instantiate(prefab);
            instance.name = PrefabName;
            SceneManager.MoveGameObjectToScene(instance, scene);
            DistantBackdropMerge.Merge(instance);
        }
    }
}
