using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeliveryRider
{
    // The day's end (user-approved HTML 「하루가 끝나는 연출」): the camera draws back from the rider and rises into the
    // evening sky, a receipt flutters in on the wind and slaps onto the lens, and that receipt is the settlement screen.
    // Presentation only: the day is already settled when it starts. DeliverySession.IsEnding keeps the street moving
    // and the settlement panel closed until the paper has landed. Any key or a click skips to the settlement.
    [DefaultExecutionOrder(5)] // Right after ThirdPersonCamera, which stands still from the settlement on.
    public sealed class EndingCinematic : MonoBehaviour
    {
        // Time, then metres from the rider: to the side, up, back; then the share of the turn toward the sunset.
        private static readonly float[][] Rise =
        {
            new[] { 0f, 0f, 5.11f, 6.29f, 0f }, new[] { .35f, 0f, 5.11f, 6.29f, 0f }, new[] { 1.7f, .6f, 13.5f, 14.5f, .01f },
            new[] { 2.8f, 2.5f, 32f, 29f, .07f }, new[] { 3.7f, 6f, 52f, 35f, .29f }, new[] { 4.6f, 10f, 66f, 32f, .7f },
            new[] { 5.6f, 12f, 73f, 28f, .96f }, new[] { 9.5f, 11f, 76f, 26f, 1f }
        };
        private const float Landing = 6.15f, Settled = Landing + .8f;
        // How near the paper is when it hits (1: the settlement's own size), and how crooked.
        private const float Press = .74f, Tilt = -.075f;
        // Time, then in receipt heights before the lens: right, up, distance left; then the turn about x, y and z.
        private static readonly float[][] Flight =
        {
            new[] { 3.5f, 4.6f, -4.7f, 5.2f, -6.9f, 2.5f, -1.5f }, new[] { 4.15f, 2.3f, -1.1f, 4.3f, -5.2f, 1.1f, -.5f },
            new[] { 4.75f, -1.6f, .55f, 3.3f, -2.6f, -.7f, .5f }, new[] { 5.35f, .8f, .4f, 2.5f, -.6f, .55f, -.32f },
            new[] { 5.85f, .2f, .12f, 1.5f, .24f, -.2f, .1f }, new[] { Landing, 0f, 0f, 0f, 0f, 0f, Tilt }
        };
        private const float FocusHeight = 2.04f, SunBeside = 32f, SkipFadeSeconds = .18f;
        private static readonly Color Veil = new Color(.11f, .13f, .17f, .2f);
        private static readonly Color SunsetPaper = new Color(1f, .86f, .74f), DuskPaper = new Color(.86f, .88f, 1f);
        private static readonly float[] Reaches = { 1f, .7f, .45f, .2f, .05f };

        private DeliverySession session;
        private DeliveryDayHud hud;
        private DaySky sky;
        private Camera lens;
        private Canvas canvas;
        private ReceiptSheet sheet;
        private Image veil, cover;
        private RenderTexture page;
        private GameObject printer;
        private int printerFrames;
        private float[][] riseSlopes, flightSlopes;
        private Vector3 startPosition, focus, focusVelocity;
        private Quaternion startRotation;
        private float startFov, startYaw, turn, reach = 1f, time, skipTime = -1f, nextHideAt;
        private bool landed;
        private readonly CinematicSounds sounds = new CinematicSounds((3.5f, "day_paper_fly"), (Landing, "day_paper_slap"));

        // As the day settles. False when there is nothing to play it with: the settlement then opens at once.
        public static bool Begin(DeliverySession session, bool playOnDevelopmentSave = false)
        {
            // Automatic checks still bypass the sequence on their own saves unless the dev shortcut explicitly asks for it.
            if ((!playOnDevelopmentSave && RunProgress.SaveFileName != "save.json") || session.Player == null || Camera.main == null) return false;
            var hud = FindFirstObjectByType<DeliveryDayHud>();
            if (hud == null || hud.SettlementCanvas == null) return false;
            var ending = new GameObject("Ending cinematic").AddComponent<EndingCinematic>();
            ending.session = session;
            ending.hud = hud;
            ending.lens = Camera.main;
            ending.sky = FindFirstObjectByType<DaySky>();
            try { ending.Raise(); }
            catch (Exception exception)
            {
                Debug.LogException(exception, ending);
                Destroy(ending.gameObject);
                return false;
            }
            return true;
        }

        private void Raise()
        {
            riseSlopes = Slopes(Rise, 0f);
            flightSlopes = Slopes(Flight, 1.5f);
            var view = lens.transform;
            startPosition = view.position;
            startRotation = view.rotation;
            startFov = lens.fieldOfView;
            startYaw = view.eulerAngles.y;
            focus = session.Player.position;
            turn = TurnToSun();
            reach = ClearReach();

            var root = new GameObject("Ending canvas", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 96;
            veil = Panel<Image>(root.transform, "Veil");
            sheet = Panel<ReceiptSheet>(root.transform, "Receipt");
            cover = Panel<Image>(root.transform, "Cover");
            veil.color = cover.color = Color.clear;
            sheet.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (session == null || lens == null || SceneController.IsLoading) return;
            // The game's clock stops with the landing; the view keeps swaying behind the settlement.
            float step = Mathf.Min(Time.unscaledDeltaTime, .05f);
            if (page == null && !landed) Print();
            else if (printer != null && ++printerFrames > 3) RemovePrinter();
            time += step;
            if (!landed)
            {
                if (skipTime < 0f && time > .3f && time < Landing && SkipPressed()) skipTime = 0f;
                if (skipTime >= 0f) skipTime += step;
                cover.color = new Color(0f, 0f, 0f, Mathf.Clamp01(skipTime / SkipFadeSeconds));
                if (skipTime < 0f)
                {
                    sounds.Play(time);
                    // The day's music plays on through the rise; the result track comes in as the receipt hits.
                    if (time >= Landing) AudioManager.Instance?.PlayBGM("BGM_result");
                }
                else if (skipTime >= SkipFadeSeconds) sounds.Skip();
                if (time >= Settled || skipTime >= SkipFadeSeconds) Land();
            }
            else if (cover != null)
            {
                float alpha = Mathf.MoveTowards(cover.color.a, 0f, step / .25f);
                cover.color = new Color(0f, 0f, 0f, alpha);
                if (alpha <= 0f) { Destroy(canvas.gameObject); cover = null; }
            }
            // HUD canvases can be made or switched on late, so this keeps looking.
            if (!landed || Time.unscaledTime >= nextHideAt) { nextHideAt = Time.unscaledTime + .25f; HideHud(); }
            if (!landed) PosePaper();
            PoseCamera(step);
        }

        private void Land()
        {
            landed = true;
            time = Mathf.Max(time, Settled);
            hud.ShowLandedReceipt(Veil);
            // Opens the settlement panel, stops the clock and gives the pointer back.
            session.EndEnding();
            veil.gameObject.SetActive(false);
            sheet.gameObject.SetActive(false);
            RemovePrinter();
            ReleasePrint();
        }

        private void OnDestroy()
        {
            RemovePrinter();
            ReleasePrint();
        }

        private void RemovePrinter()
        {
            if (printer == null) return;
            // A camera destroyed with its target still attached empties that texture, and the paper would turn invisible.
            var eye = printer.GetComponentInChildren<Camera>();
            if (eye != null) eye.targetTexture = null;
            Destroy(printer);
            printer = null;
        }

        private void ReleasePrint()
        {
            if (page == null) return;
            page.Release();
            Destroy(page);
            page = null;
        }

        private static bool SkipPressed() => Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame
            || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        // Once the receipt has landed, the new-game guide (FirstRunGuide, drawn over the settlement) keeps its own canvas:
        // it switches it on every frame, so switching it off here every .25 s made its spotlight and cards blink (12/11).
        private void HideHud()
        {
            foreach (var other in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (other.enabled && other.isRootCanvas && other.renderMode != RenderMode.WorldSpace && other != hud.SettlementCanvas
                    && other != canvas && other.gameObject.scene == gameObject.scene
                    && (!landed || !other.TryGetComponent<FirstRunGuide>(out _))) other.enabled = false;
        }

        // ---- The camera
        // The sun ends up beside the receipt, on the side with the shorter turn.
        private float TurnToSun()
        {
            if (sky == null || sky.Sun == null) return 0f;
            var toSun = -sky.Sun.transform.forward;
            float sun = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg;
            float a = Mathf.DeltaAngle(startYaw, sun - SunBeside), b = Mathf.DeltaAngle(startYaw, sun + SunBeside);
            return Mathf.Abs(a) <= Mathf.Abs(b) ? a : b;
        }

        // How far back the camera may draw: between close buildings it rises more steeply instead of passing through them.
        private float ClearReach()
        {
            float best = Reaches[0];
            int fewest = int.MaxValue;
            foreach (float candidate in Reaches)
            {
                int blocked = 0;
                for (float at = .6f; at < 4f; at += .1f)
                    if (Physics.CheckSphere(Place(at, candidate), .8f, 1, QueryTriggerInteraction.Ignore)) blocked++;
                if (blocked >= fewest) continue;
                fewest = blocked;
                best = candidate;
                if (blocked == 0) break;
            }
            return best;
        }

        private Vector3 Place(float at, float distance)
        {
            var offset = new Vector3(-Mathf.Sign(turn) * Value(Rise, riseSlopes, 1, at), Value(Rise, riseSlopes, 2, at), -Value(Rise, riseSlopes, 3, at) * distance);
            // From wherever the game camera stood, into the prepared rise.
            return Vector3.Lerp(startPosition, focus + Quaternion.Euler(0f, startYaw, 0f) * offset, Smooth(.2f, 1.7f, at));
        }

        private void PoseCamera(float step)
        {
            // The rider may still be rolling out or landing.
            if (!landed && time < 3f) focus = Vector3.SmoothDamp(focus, session.Player.position, ref focusVelocity, .3f, Mathf.Infinity, step);
            float at = Mathf.Min(time, Rise[Rise.Length - 1][0]), hit = Mathf.Max(0f, time - Landing);
            var position = Place(at, reach);
            var toFocus = focus + Vector3.up * FocusHeight - position;
            float down = -Mathf.Atan2(-toFocus.y, new Vector2(toFocus.x, toFocus.z).magnitude) * Mathf.Rad2Deg;
            float up = Mathf.Lerp(down, Mathf.Lerp(9f, 21f, Smooth(4.2f, 5.6f, at)), Smooth(2.7f, 4.8f, at));
            float yaw = startYaw + turn * Value(Rise, riseSlopes, 4, at), fov = Mathf.Lerp(startFov, ReceiptSheet.FieldOfView, Smooth(.2f, 2f, at));
            var rotation = Quaternion.Slerp(startRotation, Quaternion.Euler(-up, yaw, 0f), Smooth(.2f, 1.7f, at));
            if (hit > 0f)
            {
                // The paper sticks to the lens, so a hit and the sway after it move only the world behind.
                float shake = GameSettings.ShakeScale, drift = Smooth(.1f, 1.2f, hit), kick = Mathf.Exp(-hit * 7f) * Smooth(0f, .04f, hit) * shake;
                float jolt = Mathf.Exp(-hit * 6f) * Mathf.Sin(hit * 38f) * shake;
                float pitchOff = jolt * .03f + kick * .035f + Mathf.Sin(hit * 1.9f) * .006f * drift;
                float yawOff = Mathf.Sin(hit * 31f) * Mathf.Exp(-hit * 6f) * .016f * shake + Mathf.Sin(hit * 1.3f) * .009f * drift;
                rotation *= Quaternion.Euler(-pitchOff * Mathf.Rad2Deg, yawOff * Mathf.Rad2Deg, jolt * .016f * Mathf.Rad2Deg);
                fov += kick * 7f;
            }
            lens.transform.SetPositionAndRotation(position, rotation);
            lens.fieldOfView = fov;
        }

        // ---- The paper
        // The card is drawn once to a texture, far below the town, by a camera that sees nothing else.
        private void Print()
        {
            const int scale = 2;
            const float unit = .01f;
            page = new RenderTexture((int)DeliveryDayHud.ReceiptWidth * scale, (int)DeliveryDayHud.ReceiptHeight * scale, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { name = "Receipt", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp };
            int layer = hud.SettlementCanvas.gameObject.layer;
            printer = new GameObject("Receipt printer");
            printer.transform.SetParent(transform, false);
            printer.transform.position = new Vector3(0f, -3000f, 0f);
            var sheetRoot = new GameObject("Page", typeof(RectTransform), typeof(Canvas));
            sheetRoot.transform.SetParent(printer.transform, false);
            sheetRoot.transform.localPosition = Vector3.forward * 5f;
            sheetRoot.transform.localScale = Vector3.one * unit;
            var pageCanvas = sheetRoot.GetComponent<Canvas>();
            pageCanvas.renderMode = RenderMode.WorldSpace;
            pageCanvas.additionalShaderChannels = hud.SettlementCanvas.additionalShaderChannels;
            ((RectTransform)sheetRoot.transform).sizeDelta = new Vector2(DeliveryDayHud.ReceiptWidth, DeliveryDayHud.ReceiptHeight);
            if (!hud.CopyReceipt(sheetRoot.transform)) Debug.LogWarning("The settlement receipt could not be copied.", hud);
            foreach (var part in sheetRoot.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = layer;
            var eye = new GameObject("Camera").AddComponent<Camera>();
            eye.transform.SetParent(printer.transform, false);
            eye.orthographic = true;
            eye.orthographicSize = DeliveryDayHud.ReceiptHeight * unit * .5f;
            eye.nearClipPlane = .1f;
            eye.farClipPlane = 10f;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = CartoonUiStyle.Ink;
            eye.cullingMask = 1 << layer;
            eye.allowHDR = false;
            eye.depth = lens.depth - 10f;
            eye.targetTexture = page;
            var data = eye.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.requiresColorOption = data.requiresDepthOption = CameraOverrideOption.Off;
            sheet.SetPrint(page, Color.Lerp(SunsetPaper, DuskPaper, sky != null ? sky.ShownDusk : 0f));
        }

        private void PosePaper()
        {
            float after = time - Landing;
            veil.color = new Color(Veil.r, Veil.g, Veil.b, Veil.a * Smooth(-.05f, .55f, after));
            bool shown = time > Flight[0][0];
            if (sheet.gameObject.activeSelf != shown) sheet.gameObject.SetActive(shown);
            if (!shown) return;
            var area = ((RectTransform)canvas.transform).rect;
            // Where the paper has exactly the settlement card's size on this screen.
            float rest = area.height / (DeliveryDayHud.ReceiptHeight * DeliveryDayHud.ReceiptFit(area.width, area.height))
                / (2f * Mathf.Tan(ReceiptSheet.FieldOfView * .5f * Mathf.Deg2Rad));
            var pose = new ReceiptSheet.Pose { Time = time, Calm = Smooth(.05f, .7f, after) };
            if (after < 0f)
            {
                float loose = 1f - Smooth(-.6f, -.05f, after);
                pose.X = Value(Flight, flightSlopes, 1, time) + Mathf.Sin(time * 7.3f) * .07f * loose;
                pose.Y = Value(Flight, flightSlopes, 2, time) + Mathf.Sin(time * 9.1f + 1f) * .06f * loose;
                pose.Distance = rest * Press + Value(Flight, flightSlopes, 3, time);
                pose.Turn = new Vector3(Value(Flight, flightSlopes, 4, time) + Mathf.Sin(time * 8.2f) * .16f * loose,
                    Value(Flight, flightSlopes, 5, time) + Mathf.Sin(time * 6.1f + 2f) * .2f * loose, Value(Flight, flightSlopes, 6, time));
                pose.Wave = Mathf.Lerp(.14f, .68f, loose);
                pose.Bow = Mathf.Lerp(.25f, 1.7f, Smooth(-.5f, -.04f, after));
                pose.Curl = .32f * Mathf.Sin(time * 4.1f) * loose + .42f * (1f - loose);
            }
            else
            {
                // Hits larger than the settlement, sticks crooked, slides a little and draws back into place.
                float moving = 1f - Smooth(.6f, .78f, after), leave = Mathf.Max(0f, after - .09f);
                float back = 1f - Mathf.Exp(-leave * 9f) * Mathf.Cos(leave * 11f) * moving, slip = Smooth(.1f, .6f, after);
                pose.Y = .035f * (1f - slip) * Smooth(0f, .05f, after);
                pose.Distance = rest * Mathf.LerpUnclamped(Press, 1f, back);
                pose.Turn = new Vector3(0f, 0f, Tilt * (1f - slip));
                // Flattens from the middle out; the wind lifts the two ends once or twice more.
                float lift = Mathf.Max(0f, Mathf.Sin((after - .1f) * 19f)) * Mathf.Exp(-(after - .1f) * 4.5f) * Smooth(.1f, .14f, after) * moving;
                pose.Held = Mathf.Max(.001f, .5f * Smooth(0f, .09f, after) - .26f * lift);
                pose.Wave = .5f * Mathf.Exp(-after * 3f) * moving;
                pose.Bow = Mathf.Lerp(1.7f, 3.2f, Smooth(0f, .12f, after));
                pose.Curl = .42f * Mathf.Exp(-after * 26f) * moving;
            }
            sheet.Show(pose);
        }

        private static T Panel<T>(Transform parent, string name) where T : MaskableGraphic
        {
            var graphic = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(parent, false);
            graphic.raycastTarget = false;
            var area = graphic.rectTransform;
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            return graphic;
        }

        // ---- Monotone cubic between keys: no corners and no overshoot. With an impact the last key is hit at speed.
        private static float[][] Slopes(float[][] keys, float impact)
        {
            int last = keys.Length - 1;
            float Slope(int i, int c) => (keys[i + 1][c] - keys[i][c]) / (keys[i + 1][0] - keys[i][0]);
            var result = new float[keys.Length][];
            for (int i = 0; i <= last; i++)
            {
                result[i] = new float[keys[i].Length];
                for (int c = 1; c < keys[i].Length; c++)
                {
                    if (i == 0 || i == last) { if (impact > 0f) result[i][c] = i == 0 ? Slope(0, c) : Slope(last - 1, c) * impact; continue; }
                    float before = keys[i][0] - keys[i - 1][0], after = keys[i + 1][0] - keys[i][0], a = Slope(i - 1, c), b = Slope(i, c);
                    result[i][c] = a * b <= 0f ? 0f : 3f * (before + after) / ((2f * after + before) / a + (after + 2f * before) / b);
                }
            }
            return result;
        }

        private static float Value(float[][] keys, float[][] slopes, int column, float at)
        {
            int i = 0;
            while (i < keys.Length - 2 && at > keys[i + 1][0]) i++;
            float span = keys[i + 1][0] - keys[i][0], u = Mathf.Clamp01((at - keys[i][0]) / span), u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * keys[i][column] + (u3 - 2f * u2 + u) * span * slopes[i][column]
                + (3f * u2 - 2f * u3) * keys[i + 1][column] + (u3 - u2) * span * slopes[i + 1][column];
        }

        private static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));
    }
}
