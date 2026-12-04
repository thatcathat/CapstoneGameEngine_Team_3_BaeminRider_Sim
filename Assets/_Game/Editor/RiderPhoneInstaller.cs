using System;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Puts the rider's phone (RiderPhone, built at runtime) into the Myeongji scenes and switches off the HUD cards it
    // replaces: the objective card at the top left and the wallet card at the top right (user decision 2026-11-29).
    // The call screen moves onto the phone (GameHud.callsOnPhone), so the big order card opens only for the map (M).
    // The sundial (DayClocks) hangs from the top edge at the top left, without the order clock under it (the phone's
    // timer chip has that), and the compass bar at the top middle shows the way to the target and the moving truck
    // (user decision 2026-12-04, replacing the pocket watch and the arrow bubble). The key prompt at the bottom is
    // switched off. Safe to run again: a phone or compass already in the scene keeps its tuned values.
    public static class RiderPhoneInstaller
    {
        private const string FontPath = "Assets/_Game/Art/Fonts/PrototypeKoreanRegular.asset";
        private const string RoundedPath = "Assets/_Game/Art/UI/RoundedCard.png";
        private static readonly string[] Scenes = { GameScenes.Paths[2], GameScenes.Paths[1] };
        // The key prompt at the bottom (Controls) goes too, and is not moved onto the phone (user decision 2026-11-30);
        // the pause menu still lists the keys.
        private static readonly string[] ReplacedHud = { "ObjectiveBarShadow", "ObjectiveBar", "WalletShadow", "Wallet", "Controls" };
        // The hanging sundial at the top left, as in the web mock (UiMock HangingSundial.tsx): 36 px in, on the top edge.
        private static readonly Vector2 SundialSpot = new Vector2(36f, 0f), SundialSize = new Vector2(260f, 112f);
        // Parts the scripts on UI switch on when needed in play (the map card: GameHud; the destination marker:
        // DestinationGuide). Saved off, so the Game view before Play shows no empty cards (user request 2026-11-30).
        private static readonly string[] ShownAtRuntime = { "OrderCard", "DestinationIndicator" };

        [MenuItem("Delivery Rider/Apply Rider Phone")]
        public static void Apply()
        {
            var scene = SceneManager.GetActiveScene();
            if (Array.IndexOf(Scenes, scene.path) < 0) throw new InvalidOperationException("Open a Myeongji scene: " + string.Join(", ", Scenes));
            Debug.Log(Install(scene));
        }

        // Both Myeongji scenes, then back to the scene that was open. An open scene with unsaved changes (the user's
        // tuning) is installed without saving and no other scene is opened, so nothing of it is lost.
        public static string InstallBoth()
        {
            if (EditorApplication.isPlaying || EditorApplication.isCompiling) throw new InvalidOperationException("Use edit mode after compilation.");
            var active = SceneManager.GetActiveScene();
            if (active.isDirty)
            {
                if (Array.IndexOf(Scenes, active.path) < 0) throw new InvalidOperationException("Save or discard the open scene first: " + active.path);
                return Install(active, false) + "\n(Unsaved changes in the open scene: installed there without saving. Save it, then run again for the other scene.)";
            }
            string previous = active.path;
            var report = new StringBuilder();
            foreach (string path in Scenes) report.AppendLine(Install(EditorSceneManager.OpenScene(path, OpenSceneMode.Single)));
            if (!string.IsNullOrEmpty(previous) && previous != SceneManager.GetActiveScene().path) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            return report.ToString();
        }

        public static string Install(Scene scene) => Install(scene, true);

        public static string Install(Scene scene, bool save)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath) ?? throw new InvalidOperationException("Missing " + FontPath);
            var rounded = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedPath) ?? throw new InvalidOperationException("Missing " + RoundedPath);
            T Find<T>() where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).FirstOrDefault()
                ?? throw new InvalidOperationException($"No {typeof(T).Name} in {scene.path}");
            var session = Find<DeliverySession>();
            var rider = Find<RiderMotor>();

            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "RiderPhone");
            bool created = root == null;
            if (created)
            {
                root = new GameObject("RiderPhone");
                SceneManager.MoveGameObjectToScene(root, scene);
            }
            // An existing phone keeps its tuned values (the user tunes them in the scene); only its links are set again.
            var phone = root.GetComponent<RiderPhone>();
            if (phone == null) phone = root.AddComponent<RiderPhone>();
            var data = new SerializedObject(phone);
            data.FindProperty("session").objectReferenceValue = session;
            data.FindProperty("rider").objectReferenceValue = rider;
            data.FindProperty("font").objectReferenceValue = font;
            data.FindProperty("rounded").objectReferenceValue = rounded;
            // The call screen's map: the same picture and world area as the scene's map view.
            var mapView = new SerializedObject(Find<DeliveryMapView>());
            data.FindProperty("mapMinimum").vector2Value = mapView.FindProperty("worldMinimum").vector2Value;
            data.FindProperty("mapSize").vector2Value = mapView.FindProperty("worldSize").vector2Value;
            var mapArea = mapView.FindProperty("mapArea").objectReferenceValue as RectTransform;
            var picture = mapArea != null ? mapArea.Find("MapGeometryBackground")?.GetComponent<UnityEngine.UI.RawImage>() : null;
            if (picture == null || picture.texture == null) throw new InvalidOperationException("The map view has no MapGeometryBackground picture.");
            data.FindProperty("mapPicture").objectReferenceValue = picture.texture;
            // The big map (M) turns the phone on its side and shows this map view on it (2026-11-30).
            data.FindProperty("mapView").objectReferenceValue = Find<DeliveryMapView>();
            data.ApplyModifiedPropertiesWithoutUndo();
            var hud = new SerializedObject(Find<GameHud>());
            hud.FindProperty("callsOnPhone").boolValue = true;
            hud.FindProperty("mapOnPhone").boolValue = true;
            // The pause screen is the receipt (2026-11-30); the old pause card stays closed.
            hud.FindProperty("pauseOnReceipt").boolValue = true;
            hud.ApplyModifiedPropertiesWithoutUndo();
            // The moving truck's messages become phone notifications; its own card under the sundial stays hidden.
            var truck = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MovingTruckEvent>(true)).FirstOrDefault();
            if (truck != null)
            {
                var truckData = new SerializedObject(truck);
                truckData.FindProperty("announceOnPhone").boolValue = true;
                truckData.ApplyModifiedPropertiesWithoutUndo();
            }

            // The compass bar, built at runtime like the phone; its root only carries the links and tuned values.
            var compassRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "CompassBar");
            bool compassCreated = compassRoot == null;
            if (compassCreated)
            {
                compassRoot = new GameObject("CompassBar");
                SceneManager.MoveGameObjectToScene(compassRoot, scene);
            }
            var compass = compassRoot.GetComponent<CompassBar>();
            if (compass == null) compass = compassRoot.AddComponent<CompassBar>();
            var compassData = new SerializedObject(compass);
            compassData.FindProperty("session").objectReferenceValue = session;
            compassData.FindProperty("truckEvent").objectReferenceValue = truck;
            compassData.FindProperty("font").objectReferenceValue = font;
            compassData.FindProperty("rounded").objectReferenceValue = rounded;
            compassData.ApplyModifiedPropertiesWithoutUndo();

            var ui = scene.GetRootGameObjects().First(g => g.name == "UI").transform;
            var off = new StringBuilder();
            foreach (string name in ReplacedHud.Concat(ShownAtRuntime))
            {
                var part = ui.Find(name);
                if (part == null) { off.Append($" {name}(none)"); continue; }
                if (part.gameObject.activeSelf) { part.gameObject.SetActive(false); off.Append(" " + name); }
            }
            string dial = PlaceSundial(ui);

            var receiptRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "PauseReceipt");
            if (receiptRoot == null)
            {
                receiptRoot = new GameObject("PauseReceipt");
                SceneManager.MoveGameObjectToScene(receiptRoot, scene);
            }
            var receipt = receiptRoot.GetComponent<PauseReceipt>();
            if (receipt == null) receipt = receiptRoot.AddComponent<PauseReceipt>();
            var receiptData = new SerializedObject(receipt);
            receiptData.FindProperty("session").objectReferenceValue = session;
            receiptData.FindProperty("font").objectReferenceValue = font;
            receiptData.FindProperty("rounded").objectReferenceValue = rounded;
            receiptData.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (save && !EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.path);
            return $"[RiderPhone] {scene.name}: phone {(created ? "added" : "updated")}, compass {(compassCreated ? "added" : "updated")}, {dial}, "
                + $"map {AssetDatabase.GetAssetPath(picture.texture)}, calls on the phone; "
                + $"HUD switched off:{(off.Length == 0 ? " (already off)" : off.ToString())}{(save ? "" : " (not saved)")}.";
        }

        // The sundial (DayClocks, styled and given the hanging dial by Apply HUD Style) back on, at the top left; the
        // order clock's pill under it stays off.
        private static string PlaceSundial(Transform ui)
        {
            var clocks = ui.Find("DayClocks") as RectTransform;
            if (clocks == null) return "sundial (none)";
            clocks.gameObject.SetActive(true);
            clocks.anchorMin = clocks.anchorMax = clocks.pivot = new Vector2(0f, 1f);
            clocks.anchoredPosition = SundialSpot;
            clocks.sizeDelta = SundialSize;
            foreach (string name in new[] { "OrderPill", "OrderPillShadow" })
            {
                var part = clocks.Find(name);
                if (part != null) part.gameObject.SetActive(false);
            }
            var dial = clocks.GetComponentInChildren<SundialView>(true);
            return dial != null ? "sundial at the top left" : "sundial (no dial in DayClocks)";
        }
    }
}
