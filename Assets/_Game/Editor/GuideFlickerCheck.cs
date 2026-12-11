using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    // The settlement and the growth tree window blinking while the new-game guide shows (user 12/11: 「정산창이랑 특성창
    // 막깜빡거리는 버그」, 「특성하고 정산떄 가이드등장할때만 그런듯」). The day closes the way a player's day does: the
    // close-of-day film plays (EndingCinematic, DevOpenSettlementNow), then the guide's first-settlement steps run (its
    // 「이 단추를 눌러 보세요」 spotlight, then 「특성 트리 찍는 법」 over the tree window). Every frame, just before the canvases
    // are drawn (Canvas.willRenderCanvases, the last call of the frame), it notes which canvases are on and which objects
    // under the settlement and the guide are active. A frame where the guide has something to show but its canvas is off
    // is one blink. Lines start with [FlickerCheck].
    //   ucheck3.sh method DeliveryRider.Editor.GuideFlickerCheck.Run            (guide on, as a new game)
    //   ucheck3.sh method DeliveryRider.Editor.GuideFlickerCheck.Run -guideOff  (the same day's end without the guide)
    [InitializeOnLoad]
    public static class GuideFlickerCheck
    {
        private const string Key = "DeliveryRider.GuideFlickerCheck", StartKey = Key + ".Start", OffKey = Key + ".GuideOff";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private static readonly string TestSave = "flicker_check_save_" + new DirectoryInfo(Application.dataPath).Parent.Name + ".json";
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Stack<IEnumerator> routine = new Stack<IEnumerator>();
        private static int passed, failed;
        private static bool started, guideOff;
        private static double due, untilEnds;
        private static Func<bool> until;
        private static Keyboard keyboard;
        private static DeliverySession session;
        private static DeliveryDayHud hud;

        static GuideFlickerCheck()
        {
            if (!SessionState.GetBool(Key, false)) return;
            RunProgress.SaveFileName = TestSave;
            guideOff = SessionState.GetBool(OffKey, false);
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            SessionState.SetBool(Key, true);
            SessionState.SetBool(OffKey, Array.IndexOf(Environment.GetCommandLineArgs(), "-guideOff") >= 0);
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0f) > 600) { Finish("시간 초과"); return; }
            if (!EditorApplication.isPlaying || SceneController.IsLoading) return;
            if (!started)
            {
                session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
                if (session == null || session.Player == null || session.IsOpening) return;
                started = true;
                RunProgress.SaveFileName = TestSave;
                FirstRunGuide.ForChecks = !guideOff;
                Application.runInBackground = true;
                Application.targetFrameRate = -1;
                var settings = InputSystem.settings;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>("FlickerCheckKeyboard");
                routine.Push(Flow());
            }
            Drive();
        }

        private sealed class Wait { public Func<bool> Condition; public double Seconds; }
        private static Wait For(Func<bool> condition, double seconds) => new Wait { Condition = condition, Seconds = seconds };

        private static void Drive()
        {
            double now = EditorApplication.timeSinceStartup;
            if (until != null)
            {
                bool ok;
                try { ok = until(); } catch { ok = false; }
                if (!ok && now < untilEnds) return;
                until = null;
            }
            if (now < due) return;
            for (int guard = 0; guard < 64 && routine.Count > 0; guard++)
            {
                var top = routine.Peek();
                bool more;
                try { more = top.MoveNext(); }
                catch (Exception error) { Check(false, "예외로 중단: " + error); routine.Clear(); break; }
                if (!more) { routine.Pop(); continue; }
                switch (top.Current)
                {
                    case IEnumerator nested: routine.Push(nested); continue;
                    case double seconds: due = now + seconds; return;
                    case Wait wait: until = wait.Condition; untilEnds = now + wait.Seconds; return;
                    default: return;
                }
            }
            if (routine.Count == 0) Finish(failed == 0 ? $"통과 {passed}, 실패 0" : $"통과 {passed}, 실패 {failed}");
        }

        private static IEnumerator Flow()
        {
            yield return 2.0;
            hud = UnityEngine.Object.FindFirstObjectByType<DeliveryDayHud>();
            FirstRunGuide guide = null;
            if (!guideOff)
            {
                // The state a new game is in at its first settlement: the guide belongs to this run, the main steps are done,
                // the drops were already shown. FirstRunGuide.AfterPaper does the same after the paper.
                var type = typeof(FirstRunGuide);
                type.GetField("run", Any).SetValue(null, session.Progress);
                type.GetField("treeShown", Any).SetValue(null, false);
                type.GetField("phoneShown", Any).SetValue(null, true);
                type.GetField("foodShown", Any).SetValue(null, true);
                guide = (FirstRunGuide)type.GetMethod("Attach", Any).Invoke(null, new object[] { session });
            }
            Log($"가이드 {(guideOff ? "끔" : "켬")} · 저장 파일 {RunProgress.SaveFileName} · {session.Progress.Day}일차");

            // The player's close of day: the film, then the receipt.
            Check(session.DevOpenSettlementNow(), "하루를 끝냄(하루 끝 연출과 함께)");
            Check(session.IsEnding, $"하루 끝 연출이 돎 (IsEnding {session.IsEnding})");
            yield return For(() => session.IsSettled && !session.IsEnding, 15);
            Check(session.IsSettled && !session.IsEnding, "연출이 끝나고 정산 영수증이 열림");
            if (guideOff)
            {
                yield return 1.2;
                yield return Watch("정산 영수증(가이드 없음)", null, 3.0);
                Click(hud, "buyInline");
                yield return For(() => hud.IsGrowthWindowOpen, 3);
                Check(hud.IsGrowthWindowOpen, "「특성 트리 · 탈것」 → 특성 창 열림");
                yield return 0.5;
                yield return Watch("특성 창(가이드 없음)", null, 3.0);
                yield break;
            }

            yield return For(() => FirstRunGuide.Step == "Tree", 8);
            Check(FirstRunGuide.Step == "Tree", $"첫 정산 가이드 「{FirstRunGuide.Shown}」");
            yield return Watch("정산 영수증 + 가이드 「이 단추를 눌러 보세요」", guide, 3.0);
            Click(hud, "buyInline");
            yield return For(() => FirstRunGuide.Step == "TreeRules", 4);
            Check(hud.IsGrowthWindowOpen && FirstRunGuide.Step == "TreeRules", $"특성 창 열림 + 가이드 「{FirstRunGuide.Shown}」");
            yield return Watch("특성 창 + 가이드 「특성 트리 찍는 법」", guide, 3.0);
            Tap(UnityEngine.InputSystem.Key.Space);
            yield return For(() => FirstRunGuide.Step == "", 2);
            Check(FirstRunGuide.Step == "" && hud.IsGrowthWindowOpen, "Space → 가이드 닫힘, 특성 창은 그대로");
            yield return Watch("특성 창(가이드 닫은 뒤)", guide, 2.0, shows: false);
        }

        // ---- Frame recording

        private sealed class Track { public string Name; public bool Last, Seen; public int Changes, OffFrames; }
        private static readonly Dictionary<int, Track> tracks = new Dictionary<int, Track>();
        private static FirstRunGuide watchedGuide;
        private static int lastFrame = -1, frames, guideHidden, guideShown, hideTicks, hiddenOnTick;
        private static float lastHideAt = -1f, nowHideAt = -1f;
        private static readonly List<int> hiddenFrames = new List<int>();
        // The four dark shades around the marked button (FirstRunGuide.View: Spot/Shade0~3), as drawn each frame.
        private static readonly Vector4[] shadeRect = new Vector4[4], lastShadeRect = new Vector4[4];
        private static readonly float[] shadeAlpha = new float[4], lastShadeAlpha = new float[4];
        private static readonly HashSet<int> shadeIds = new HashSet<int>();
        private static bool nowShades, lastShades;
        private static int shadeFrames, shadeMoved, shadeFaded, shadeBroken;
        private static Pending pending;
        private struct Pending { public int Frame; public bool Has; }

        // `shows`: the guide has a card or its spotlight up all along (false once its last page is closed).
        private static IEnumerator Watch(string label, FirstRunGuide guide, double seconds, bool shows = true)
        {
            tracks.Clear();
            hiddenFrames.Clear();
            watchedGuide = guide;
            lastFrame = -1;
            frames = guideHidden = guideShown = hideTicks = hiddenOnTick = 0;
            lastHideAt = nowHideAt = -1f;
            // Nothing from the last section's final frame is carried over.
            pending = default;
            now.Clear();
            shadeIds.Clear();
            lastShades = nowShades = false;
            shadeFrames = shadeMoved = shadeFaded = shadeBroken = 0;
            Canvas.willRenderCanvases += Sample;
            yield return seconds;
            Canvas.willRenderCanvases -= Sample;
            var noisy = new List<string>();
            foreach (var track in tracks.Values)
                if (track.Changes > 0) noisy.Add($"{track.Name} 바뀜 {track.Changes}번(꺼진 프레임 {track.OffFrames})");
            noisy.Sort(string.CompareOrdinal);
            Log($"{label}: {frames}프레임 기록, 하루 끝 연출의 HUD 숨기기(HideHud) {hideTicks}번");
            Log($"{label}: 켜짐↔꺼짐이 바뀐 것 {noisy.Count}개" + (noisy.Count > 0 ? " — " + string.Join(" · ", noisy.GetRange(0, Mathf.Min(40, noisy.Count))) : ""));
            if (guide != null)
            {
                Log($"{label}: 가이드가 보일 것이 있는 프레임 {guideShown + guideHidden}, 그중 가이드 캔버스가 꺼진 프레임 {guideHidden}"
                    + $" (HideHud가 돈 프레임과 겹침 {hiddenOnTick}) 프레임 번호 {string.Join(",", hiddenFrames.GetRange(0, Mathf.Min(20, hiddenFrames.Count)))}");
                Check((!shows || guideShown + guideHidden > 0) && guideHidden == 0, $"{label}: 가이드가 한 프레임도 안 꺼짐 (꺼진 프레임 {guideHidden}/{guideShown + guideHidden})");
                if (shadeFrames > 0)
                    Check(shadeMoved == 0 && shadeFaded == 0 && shadeBroken == 0 && shadeIds.Count == 4,
                        $"{label}: 어두운 판 Shade0~3이 {shadeFrames}프레임 동안 그대로 (위치·크기가 바뀐 프레임 {shadeMoved}, 알파가 바뀐 프레임 {shadeFaded},"
                        + $" NaN·크기 0인 프레임 {shadeBroken}, 다시 만들어진 판 {shadeIds.Count - 4}장)");
            }
            Check(frames > 30 && noisy.Count == 0, $"{label}: 정산·특성 창·가이드·HUD 캔버스와 그 안의 것이 켜졌다 꺼졌다 하지 않음 (바뀐 것 {noisy.Count}개, {frames}프레임)");
        }

        // Called on each canvas update; the last call of a frame is what is drawn, so a frame is kept once the next begins.
        private static void Sample()
        {
            int frame = Time.frameCount;
            if (frame == lastFrame) { Collect(false); return; }
            lastFrame = frame;
            Collect(true);
        }

        private static readonly Dictionary<int, bool> now = new Dictionary<int, bool>();
        private static readonly Dictionary<int, string> names = new Dictionary<int, string>();
        private static bool nowGuideHas, nowGuideOn;

        private static void Collect(bool newFrame)
        {
            if (newFrame && pending.Has) Commit();
            now.Clear();
            // Every screen canvas of the scene, root or nested.
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas.renderMode == RenderMode.WorldSpace) continue;
                Note(canvas, "캔버스 " + PathOf(canvas.transform), canvas.enabled && canvas.gameObject.activeInHierarchy);
            }
            // Everything under the settlement canvas and the guide: active or not, and a CanvasGroup hidden (alpha 0) or not.
            if (hud != null && hud.SettlementCanvas != null) NoteTree(hud.SettlementCanvas.transform);
            if (watchedGuide != null) NoteTree(watchedGuide.transform);

            nowGuideHas = nowGuideOn = false;
            if (watchedGuide != null)
            {
                var card = (RectTransform)typeof(FirstRunGuide).GetField("card", Any).GetValue(watchedGuide);
                var spot = (RectTransform)typeof(FirstRunGuide).GetField("spot", Any).GetValue(watchedGuide);
                var canvas = (Canvas)typeof(FirstRunGuide).GetField("canvas", Any).GetValue(watchedGuide);
                nowGuideHas = card != null || spot != null && spot.gameObject.activeSelf;
                nowGuideOn = canvas != null && canvas.enabled;
                nowShades = spot != null && spot.gameObject.activeInHierarchy && spot.childCount == 4;
                for (int i = 0; nowShades && i < 4; i++)
                {
                    var shade = (RectTransform)spot.GetChild(i);
                    shadeRect[i] = new Vector4(shade.offsetMin.x, shade.offsetMin.y, shade.offsetMax.x, shade.offsetMax.y);
                    shadeAlpha[i] = shade.TryGetComponent<Image>(out var image) ? image.color.a : -1f;
                    shadeIds.Add(shade.gameObject.GetInstanceID());
                }
            }
            var ending = UnityEngine.Object.FindFirstObjectByType<EndingCinematic>();
            nowHideAt = ending != null ? (float)typeof(EndingCinematic).GetField("nextHideAt", Any).GetValue(ending) : -1f;
            pending = new Pending { Frame = Time.frameCount, Has = true };
        }

        private static void Commit()
        {
            frames++;
            foreach (var pair in now)
            {
                if (!tracks.TryGetValue(pair.Key, out var track)) tracks[pair.Key] = track = new Track { Name = names[pair.Key] };
                if (track.Seen && track.Last != pair.Value) track.Changes++;
                if (track.Seen && !pair.Value && track.Last) track.OffFrames++;
                track.Last = pair.Value;
                track.Seen = true;
            }
            // HideHud ran this frame when its next time moved on.
            bool nowTick = lastHideAt >= 0f && nowHideAt >= 0f && !Mathf.Approximately(nowHideAt, lastHideAt);
            lastHideAt = nowHideAt;
            if (nowTick) hideTicks++;
            if (nowShades)
            {
                shadeFrames++;
                bool moved = false, faded = false, broken = false;
                for (int i = 0; i < 4; i++)
                {
                    var r = shadeRect[i];
                    broken |= float.IsNaN(r.x + r.y + r.z + r.w) || float.IsInfinity(r.x + r.y + r.z + r.w) || r.z - r.x <= 0f || r.w - r.y <= 0f;
                    if (!lastShades) continue;
                    moved |= (r - lastShadeRect[i]).sqrMagnitude > 0.25f;
                    faded |= Mathf.Abs(shadeAlpha[i] - lastShadeAlpha[i]) > 0.001f;
                }
                if (moved) shadeMoved++;
                if (faded) shadeFaded++;
                if (broken) shadeBroken++;
                Array.Copy(shadeRect, lastShadeRect, 4);
                Array.Copy(shadeAlpha, lastShadeAlpha, 4);
            }
            lastShades = nowShades;
            if (nowGuideHas)
            {
                if (nowGuideOn) guideShown++;
                else
                {
                    guideHidden++;
                    if (nowTick) hiddenOnTick++;
                    hiddenFrames.Add(pending.Frame);
                }
            }
        }

        private static void NoteTree(Transform top)
        {
            foreach (var part in top.GetComponentsInChildren<Transform>(true))
            {
                Note(part, PathOf(part), part.gameObject.activeInHierarchy);
                if (part.TryGetComponent<CanvasGroup>(out var group)) Note(group, "그룹 " + PathOf(part), group.alpha > 0.001f);
            }
        }

        private static void Note(UnityEngine.Object what, string name, bool on)
        {
            int id = what.GetInstanceID();
            if (!names.ContainsKey(id)) names[id] = name;
            now[id] = on;
        }

        private static string PathOf(Transform part)
        {
            string path = part.name;
            for (var up = part.parent; up != null; up = up.parent) path = up.name + "/" + path;
            return path;
        }

        // ---- Input and helpers

        private static void Click(DeliveryDayHud owner, string field)
        {
            var button = (Button)typeof(DeliveryDayHud).GetField(field, Any).GetValue(owner);
            Check(button != null && button.gameObject.activeInHierarchy, $"{field} 단추가 보임");
            if (button != null) button.onClick.Invoke();
        }

        private static void Tap(UnityEngine.InputSystem.Key key)
        {
            if (keyboard == null) return;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        }

        private static void Log(string line) => Debug.Log("[FlickerCheck] " + line);

        private static void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[FlickerCheck] {(ok ? "통과" : "실패")} · {what}");
        }

        private static void Finish(string result)
        {
            Canvas.willRenderCanvases -= Sample;
            Debug.Log("[FlickerCheck] 결과: " + result);
            SessionState.SetBool(Key, false);
            EditorApplication.update -= Tick;
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            FirstRunGuide.ForChecks = false;
            string save = Path.Combine(Application.persistentDataPath, TestSave);
            if (File.Exists(save)) File.Delete(save);
            RunProgress.SaveFileName = "save.json";
            EditorApplication.Exit(failed == 0 && result.StartsWith("통과") ? 0 : 1);
        }
    }
}
