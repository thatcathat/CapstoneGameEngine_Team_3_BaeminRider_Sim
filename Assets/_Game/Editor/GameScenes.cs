using System;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // The game scene the installers run on. The game has one map since 2026-12-11 (user decision: the four-district and
    // small Myeongji scenes were removed); installers that loop over Paths keep working with it.
    public static class GameScenes
    {
        public static readonly string[] Paths =
        {
            "Assets/_Game/Scenes/" + SceneController.GameSceneName + ".unity",
        };

        public static Scene RequireActive()
        {
            var scene = SceneManager.GetActiveScene();
            if (Array.IndexOf(Paths, scene.path) < 0) throw new InvalidOperationException("Open a game scene: " + string.Join(", ", Paths));
            return scene;
        }
    }
}
