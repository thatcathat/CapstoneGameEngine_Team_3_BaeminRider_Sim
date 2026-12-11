using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;

namespace DeliveryRider.Editor
{
    // Phase 2 Play helpers: a virtual keyboard, putting the rider and real hazard prefabs in place, finding sidewalks,
    // walkers and cars, and 1920×1080 screenshots that include the overlay canvases.
    public static partial class GrowthCheck
    {
        private const string HazardFolder = "Assets/_Game/Prefabs/Hazards/";
        private const string ShotFolder = @"C:\UnityWork\ucheck-logs\shots";
        private static Keyboard keyboard;
        private static InputSettings.EditorInputBehaviorInPlayMode savedEditorInput;
        private static InputSettings.BackgroundBehavior savedBackground;
        private static readonly List<GameObject> staged = new List<GameObject>();
        private static RoadNetwork roads;
        private static PedestrianNetwork walks;
        private static Vector3 spotFeet, spotForward;

        private static void AddKeyboard()
        {
            var settings = InputSystem.settings;
            savedEditorInput = settings.editorInputBehaviorInPlayMode;
            savedBackground = settings.backgroundBehavior;
            // Batch mode has no focused game view: let the virtual keys reach the game.
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>("GrowthCheckKeyboard");
        }

        private static void RemoveKeyboard()
        {
            if (keyboard == null) return;
            InputSystem.RemoveDevice(keyboard);
            keyboard = null;
            InputSystem.settings.editorInputBehaviorInPlayMode = savedEditorInput;
            InputSystem.settings.backgroundBehavior = savedBackground;
        }

        private static void Hold(params Key[] keys) { if (keyboard != null) InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
        private static void ReleaseKeys() => Hold();
        // Down and up in the same frame: one press, like a quick tap.
        private static void Tap(Key key) { Hold(key); ReleaseKeys(); }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private static Vector3 RiderFeet => new Vector3(rider.transform.position.x, rider.GetComponent<CapsuleCollider>().bounds.min.y, rider.transform.position.z);

        private static void Teleport(Vector3 feet, Vector3 forward)
        {
            var body = rider.GetComponent<Rigidbody>();
            float lift = rider.transform.position.y - rider.GetComponent<CapsuleCollider>().bounds.min.y;
            var rotation = Quaternion.LookRotation(Flat(forward).sqrMagnitude > 0.0001f ? Flat(forward) : Vector3.forward);
            var position = feet + Vector3.up * (lift + 0.05f);
            rider.transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        }

        private static bool Ground(Vector3 near, out Vector3 point)
        {
            point = near;
            // From head height, so awnings, trees and lamps above the spot are not taken for the floor.
            if (!Physics.Raycast(near + Vector3.up * 1.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)
                || hit.rigidbody != null || hit.normal.y < 0.8f) return false;
            point = hit.point;
            return true;
        }

        private static bool OpenZone(Vector3 point) => session.ZoneMap == null || session.IsZoneOpen(session.ZoneMap.ZoneAt(point));

        // A real hazard prefab, placed the way the hazard planner places it (Place before it wakes), without a slot.
        private static T Spawn<T>(string prefabName, Vector3 position, Quaternion rotation, HazardCandidate spot = default) where T : Component
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HazardFolder + prefabName);
            if (prefab == null) throw new System.Exception(prefabName + " 프리팹 없음");
            var holder = new GameObject("GrowthCheckStaging");
            holder.SetActive(false);
            var made = Object.Instantiate(prefab, position, rotation, holder.transform);
            made.name = "Check_" + prefab.name;
            if (spot.type == null) { spot.type = prefab.name; spot.position = position; spot.rotation = rotation; spot.halfWidth = 4f; spot.side = 1; }
            foreach (var placed in made.GetComponents<IPlacedHazard>()) placed.Place(session, roads, spot);
            made.transform.SetParent(null, true);
            // Like the planner: some hazard prefabs are saved switched off.
            made.SetActive(true);
            Object.Destroy(holder);
            staged.Add(made);
            return made.GetComponent<T>();
        }

        private static GameObject StandIn(string name, Vector3 position)
        {
            var made = new GameObject(name);
            made.transform.position = position;
            staged.Add(made);
            return made;
        }

        private static void ClearStaged()
        {
            foreach (var made in staged) if (made != null) Object.Destroy(made);
            staged.Clear();
        }

        // The nearest open sidewalk spot with 10 m of straight walk behind and a corner ahead: where a muscleman rushes.
        private static bool FindSidewalkSpot(Vector3 origin, out Vector3 feet, out Vector3 forward)
        {
            feet = forward = Vector3.zero;
            float best = float.PositiveInfinity;
            for (int p = 0; p < walks.PathCount; p++)
            {
                var lane = walks.Path(p);
                if (lane.connector || lane.halfWidth < 1f || MusclemanHazard.ChooseTurn(walks, p) < 0) continue;
                for (float d = 14f; d < lane.length - 4f; d += 5f)
                {
                    walks.Sample(p, d, out var at, out var ahead);
                    float distance = (at - origin).sqrMagnitude;
                    if (distance >= best || !OpenZone(at)
                        || !MusclemanHazard.TryRoute(walks, at, ahead, 10f, 0.75f, out _, out _, 10f)) continue;
                    best = distance; feet = at; forward = ahead;
                }
            }
            return best < float.PositiveInfinity;
        }

        private static TrafficPedestrian NearestWalker(Vector3 origin, TrafficPedestrian except = null)
        {
            TrafficPedestrian best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var person in walks.Pedestrians)
            {
                if (person == null || person == except || !person.isActiveAndEnabled || person.IsFlying || person.BodyResistance > 1.01f
                    || person.Anger != null && person.Anger.IsAngry || !OpenZone(person.transform.position)) continue;
                float distance = (person.transform.position - origin).sqrMagnitude;
                if (distance < bestDistance) { bestDistance = distance; best = person; }
            }
            return best;
        }

        private static List<TrafficCar> LiveCars()
        {
            var cars = new List<TrafficCar>();
            foreach (var car in Object.FindObjectsByType<TrafficCar>(FindObjectsSortMode.None))
                if (car != null && car.isActiveAndEnabled && !car.IsWrecked && car.PathIndex >= 0) cars.Add(car);
            return cars;
        }

        internal static string shotPath;
        internal static bool shotSaved;

        // A screenshot of the main camera at 1920×1080. Overlay canvases do not reach a camera render, so for the capture
        // only they are drawn by the main camera (camera space): switched one frame ahead so the canvases are rebuilt for
        // the camera by the player loop, rendered, then put back. Result in shotSaved / shotPath.
        // Other sizes (1280×720, 12/11) pin the canvases to that screen instead. With phone, the hand-held phone (its own
        // overlay camera, sized by the 640×480 batch screen otherwise) is drawn alone into a clear picture of the same
        // size and laid over the world shot.
        internal static IEnumerator Capture(string fileName, int width = 1920, int height = 1080, bool phone = false)
        {
            shotSaved = false;
            shotPath = Path.Combine(ShotFolder, fileName);
            var camera = Camera.main;
            if (camera == null) yield break;
            Directory.CreateDirectory(ShotFolder);
            if (File.Exists(shotPath)) File.Delete(shotPath);
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var phoneLayer = phone ? PhoneLayer.Begin(camera, width, height) : null;
            var changed = new List<(Canvas canvas, Camera camera, float plane)>();
            var previousTarget = camera.targetTexture;
            int previousMask = camera.cullingMask;
            var seen = new System.Text.StringBuilder($"화면 {Screen.width}×{Screen.height}; ");
            var scalers = new List<(UnityEngine.UI.CanvasScaler scaler, UnityEngine.UI.CanvasScaler.ScaleMode mode, float factor)>();
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas) continue;
                seen.Append($"{canvas.name}({canvas.renderMode},{canvas.scaleFactor:0.##}) ");
                // Batch mode scales screen-sized canvases by the desktop display, not the capture target: pin each
                // scaler to what a 1920×1080 (width×height) screen would give, for the capture only.
                var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
                if (scaler != null && scaler.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize)
                {
                    scalers.Add((scaler, scaler.uiScaleMode, scaler.scaleFactor));
                    float factor = CanvasFactorAt(canvas, width, height);
                    scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
                    scaler.scaleFactor = factor;
                }
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                changed.Add((canvas, canvas.worldCamera, canvas.planeDistance));
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + 0.2f;
                camera.cullingMask |= 1 << canvas.gameObject.layer;
            }
            Log("캡처 캔버스: " + seen);
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            yield return null;
            yield return null;
            try
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                var active = RenderTexture.active;
                RenderTexture.active = target;
                var image = new Texture2D(width, height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                RenderTexture.active = active;
                phoneLayer?.DrawOver(image);
                File.WriteAllBytes(shotPath, image.EncodeToPNG());
                Object.DestroyImmediate(image);
            }
            finally
            {
                phoneLayer?.End();
                camera.targetTexture = previousTarget;
                camera.cullingMask = previousMask;
                foreach (var (scaler, mode, factor) in scalers)
                {
                    if (scaler == null) continue;
                    scaler.uiScaleMode = mode;
                    scaler.scaleFactor = factor;
                }
                foreach (var (canvas, worldCamera, plane) in changed)
                {
                    if (canvas == null) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = worldCamera;
                    canvas.planeDistance = plane;
                }
                RenderTexture.ReleaseTemporary(target);
            }
            shotSaved = File.Exists(shotPath) && new FileInfo(shotPath).Length > 10000;
            // Several work copies run their checks at once into the same folder: a copy under the project's own folder
            // name keeps this run's picture, and the log names that one.
            if (shotSaved) shotPath = OwnShotCopy(shotPath);
        }

        // The scale a canvas gets on a width×height screen (its scaler matching width or height).
        internal static float CanvasFactorAt(Canvas canvas, int width, int height)
        {
            var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
            if (scaler == null || scaler.uiScaleMode != UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize) return canvas.scaleFactor;
            var reference = scaler.referenceResolution;
            float logWidth = Mathf.Log(width / reference.x, 2f), logHeight = Mathf.Log(height / reference.y, 2f);
            return Mathf.Pow(2f, Mathf.Lerp(logWidth, logHeight, scaler.matchWidthOrHeight));
        }

        // The phone's overlay camera, for one capture: out of the world camera's stack, a base camera clearing to
        // transparent into its own picture of the shot's size (so the phone canvas is laid out for that screen), then
        // laid over the world shot by its alpha. Everything is put back in End.
        private sealed class PhoneLayer
        {
            private Camera phoneCamera;
            private UniversalAdditionalCameraData data, mainData;
            private CameraRenderType type;
            private CameraClearFlags clear;
            private Color background;
            private bool hdr, msaa;
            private int stackIndex;
            private RenderTexture target, previousTarget;

            public static PhoneLayer Begin(Camera main, int width, int height)
            {
                var camera = GameObject.Find("PhoneCamera")?.GetComponent<Camera>();
                if (camera == null) { Log("캡처: 폰 카메라 없음"); return null; }
                var layer = new PhoneLayer
                {
                    phoneCamera = camera, data = camera.GetUniversalAdditionalCameraData(), mainData = main.GetUniversalAdditionalCameraData(),
                    clear = camera.clearFlags, background = camera.backgroundColor, hdr = camera.allowHDR, msaa = camera.allowMSAA,
                    previousTarget = camera.targetTexture,
                };
                layer.type = layer.data.renderType;
                layer.stackIndex = layer.mainData.cameraStack.IndexOf(camera);
                if (layer.stackIndex >= 0) layer.mainData.cameraStack.RemoveAt(layer.stackIndex);
                layer.target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                layer.data.renderType = CameraRenderType.Base;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.targetTexture = layer.target;
                return layer;
            }

            public void DrawOver(Texture2D image)
            {
                var top = Draw(image.width, image.height, new Color(0f, 0f, 0f, 0f));
                bool alpha = false;
                foreach (var p in top) if (p.a < 250) { alpha = true; break; }
                // A target without alpha: drawn again on magenta, which is left out instead.
                if (!alpha) top = Draw(image.width, image.height, new Color(1f, 0f, 1f, 0f));
                var under = image.GetPixels32();
                for (int i = 0; i < under.Length; i++)
                {
                    var p = top[i];
                    if (!alpha) { if (!(p.r > 250 && p.g < 6 && p.b > 250)) under[i] = p; continue; }
                    if (p.a == 0) continue;
                    // UI colours land premultiplied on the clear black: colour + what shows through.
                    float keep = 1f - p.a / 255f;
                    var u = under[i];
                    under[i] = new Color32((byte)Mathf.Min(255f, p.r + u.r * keep), (byte)Mathf.Min(255f, p.g + u.g * keep),
                        (byte)Mathf.Min(255f, p.b + u.b * keep), 255);
                }
                image.SetPixels32(under);
                image.Apply();
                Log($"캡처: 폰 카메라를 따로 그려 얹음 ({image.width}×{image.height}, {(alpha ? "투명 바탕" : "자홍 바탕 빼기")})");
            }

            private Color32[] Draw(int width, int height, Color clearTo)
            {
                phoneCamera.backgroundColor = clearTo;
                phoneCamera.Render();
                var active = RenderTexture.active;
                RenderTexture.active = target;
                var picture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                picture.Apply();
                RenderTexture.active = active;
                var pixels = picture.GetPixels32();
                Object.DestroyImmediate(picture);
                return pixels;
            }

            public void End()
            {
                if (phoneCamera != null)
                {
                    phoneCamera.targetTexture = previousTarget;
                    phoneCamera.clearFlags = clear;
                    phoneCamera.backgroundColor = background;
                    phoneCamera.allowHDR = hdr;
                    phoneCamera.allowMSAA = msaa;
                    data.renderType = type;
                    if (stackIndex >= 0 && mainData != null && !mainData.cameraStack.Contains(phoneCamera))
                        mainData.cameraStack.Insert(Mathf.Min(stackIndex, mainData.cameraStack.Count), phoneCamera);
                }
                if (target != null) RenderTexture.ReleaseTemporary(target);
            }
        }

        internal static string OwnShotCopy(string path)
        {
            string folder = Path.Combine(Path.GetDirectoryName(path), new DirectoryInfo(Application.dataPath).Parent.Name);
            Directory.CreateDirectory(folder);
            string copy = Path.Combine(folder, Path.GetFileName(path));
            File.Copy(path, copy, true);
            return copy;
        }

        // A staged accident can drop the phone (the 폰 지킴 ranks keep their own chance): walk out and back onto it.
        private static IEnumerator EnsurePhone()
        {
            var phone = rider.GetComponent<RiderPhoneRecovery>();
            if (phone == null || phone.IsAvailable) yield break;
            Log("떨어진 폰을 주우러 감");
            yield return WaitFor(() => phone.DroppedPhone != null, 3, "떨어진 폰", soft: true);
            var at = phone.DroppedPosition;
            Ground(at + Vector3.right * 4f, out var away);
            Teleport(away, Vector3.forward);
            yield return 0.3;
            Teleport(at, Vector3.forward);
            yield return WaitFor(() => phone.IsAvailable, 3, "폰 줍기");
        }

        // Likewise the food (음식 지킴 keeps its own chance).
        private static IEnumerator EnsureFood()
        {
            if (session.Stage != DeliveryStage.FoodDropped || session.DroppedFood == null) yield break;
            Log("떨어진 음식을 주우러 감");
            var at = session.DroppedFood.position;
            Ground(at + Vector3.right * 4f, out var away);
            Teleport(away, Vector3.forward);
            yield return 0.3;
            Ground(at, out var floor);
            Teleport(floor, Vector3.forward);
            yield return WaitFor(() => session.Stage == DeliveryStage.Carrying, 3, "음식 줍기");
        }

        private static void SetSerialized(Object owner, string field, float value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
