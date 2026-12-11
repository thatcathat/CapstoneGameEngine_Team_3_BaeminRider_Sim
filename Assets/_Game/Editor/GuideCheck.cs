using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    // New-game step guide check (FirstRunGuide, 12/11). Play mode with a virtual keyboard and mouse (never the real
    // ones): 이어하기 shows only the paper; a new game holds the day until Tab and a call, pages through the clock, the
    // route bar, the keys and the map, lets go, holds where one punch delivers and a left click delivers; the first
    // dropped phone and food each get one card; the first settlement points at the growth tree. Screenshots go to
    // C:\UnityWork\ucheck-logs\shots\<copy>\guide_*.png. Lines start with [GuideCheck].
    //   ucheck3.sh method DeliveryRider.Editor.GuideCheck.Run   (with graphics: UNITY_GRAPHICS=1)
    [InitializeOnLoad]
    public static class GuideCheck
    {
        private const string Key = "DeliveryRider.GuideCheck", StartKey = Key + ".Start";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private static readonly string TestSave = "guide_check_save_" + new DirectoryInfo(Application.dataPath).Parent.Name + ".json";
        private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Stack<IEnumerator> routine = new Stack<IEnumerator>();
        private static int passed, failed;
        private static bool started;
        private static double due, untilEnds;
        private static Func<bool> until;
        private static Keyboard keyboard;
        private static Mouse mouse;
        private static DeliverySession session;
        private static RiderMotor rider;

        // Entering Play reloads the domain before the scene starts: the own save file is set again here, before the scene's
        // SceneController asks OpeningCinematic.Prepare (which plays only on save.json, then shows the paper).
        static GuideCheck()
        {
            if (!SessionState.GetBool(Key, false)) return;
            RunProgress.SaveFileName = TestSave;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            SessionState.SetBool(Key, true);
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0f) > 900) { Finish("시간 초과"); return; }
            if (!EditorApplication.isPlaying || SceneController.IsLoading) return;
            if (!started)
            {
                session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
                if (session == null || session.Player == null || session.IsOpening) return;
                started = true;
                rider = session.Player.GetComponent<RiderMotor>();
                RunProgress.SaveFileName = TestSave;
                FirstRunGuide.ForChecks = true;
                // Like the other checks: play uncapped (FrameRateCap) and without focus.
                Application.runInBackground = true;
                Application.targetFrameRate = -1;
                var settings = InputSystem.settings;
                // Batch mode has no focused game view: let the virtual devices reach the game.
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                keyboard = InputSystem.AddDevice<Keyboard>("GuideCheckKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("GuideCheckMouse");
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
            yield return 3.0;
            Check(UnityEngine.Object.FindFirstObjectByType<OpeningCinematic>() == null && GameObject.Find("DeliveryTutorial") == null,
                "점검 저장 파일에선 오프닝·종이가 저절로 안 나옴(봇과 같은 길)");
            FirstRunGuide.ForChecks = false;
            Check(!FirstRunGuide.Allowed, $"봇·점검 저장 파일({RunProgress.SaveFileName})에선 가이드가 꺼짐");
            FirstRunGuide.ForChecks = true;

            // 이어하기 (OpeningCinematic passes newGame = false): the paper only.
            session.StartCoroutine(FirstRunGuide.AfterPaper(session, false));
            yield return ClickPaper("guide_00_paper.png");
            yield return 1.5;
            Check(FirstRunGuide.Step == "" && !session.IsGuideHold && UnityEngine.Object.FindFirstObjectByType<FirstRunGuide>() == null,
                "이어하기: 종이만 나오고 단계 가이드는 안 나옴");

            // 새 게임.
            session.StartCoroutine(FirstRunGuide.AfterPaper(session, true));
            yield return ClickPaper(null);
            yield return For(() => FirstRunGuide.Step == "Tab", 5);
            Check(FirstRunGuide.Step == "Tab" && session.IsGuideHold, $"새 게임: 종이 다음 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_01_tab.png");
            yield return Frozen("Tab 전");
            Tap(UnityEngine.InputSystem.Key.M);
            yield return 0.3;
            Check(!session.IsMapOpen, "Tab 단계에서 M(지도)은 안 먹힘");
            Tap(UnityEngine.InputSystem.Key.Tab);
            yield return For(() => FirstRunGuide.Step == "Call", 3);
            Check(session.IsCallOpen && FirstRunGuide.Step == "Call", $"Tab → 콜 목록 + 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_02_call.png");
            yield return Frozen("콜 받기 전");
            // 12/11 사용자 재현: 받기 전에 Tab으로 닫았다가 다시 Tab으로 열고, 콜 목록의 「수락하기」를 눌러 받음.
            Tap(UnityEngine.InputSystem.Key.Tab);
            yield return For(() => !session.IsCallOpen && FirstRunGuide.Step == "Tab", 3);
            Check(!session.IsCallOpen && FirstRunGuide.Step == "Tab", $"받기 전 Tab → 콜 목록 닫힘 + 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_02b_call_closed.png");
            Tap(UnityEngine.InputSystem.Key.Tab);
            yield return For(() => session.IsCallOpen && FirstRunGuide.Step == "Call", 3);
            Check(session.IsCallOpen && FirstRunGuide.Step == "Call", $"다시 Tab → 콜 목록 + 「{FirstRunGuide.Shown}」");
            yield return 1.0;
            yield return ClickAccept();

            yield return For(() => FirstRunGuide.Step == "Clock", 4);
            string length = Mathf.RoundToInt((float)session.DayLengthSeconds) % 60 == 0 ? $"{Mathf.RoundToInt((float)session.DayLengthSeconds) / 60}분" : "초";
            Check(FirstRunGuide.Step == "Clock" && FirstRunGuide.Shown.Contains(length),
                $"하루 시간 안내 「{FirstRunGuide.Shown}」 (설정 {session.DayLengthSeconds:0}초)");
            yield return Shot("guide_03_clock.png");
            yield return Frozen("콜 받은 뒤 안내 중");
            yield return Next("Route", "guide_04_route.png");
            yield return Next("Keys", "guide_05_keys.png");
            yield return Next("Map", "guide_06_map.png");
            Tap(UnityEngine.InputSystem.Key.Tab);
            yield return 0.3;
            Check(!session.IsOrderViewOpen && !session.IsCallOpen, "지도 단계에서 Tab은 안 먹힘");
            Tap(UnityEngine.InputSystem.Key.M);
            yield return For(() => FirstRunGuide.Step == "MapOpen", 3);
            Check(session.IsMapOpen && FirstRunGuide.Step == "MapOpen", $"M → 지도 열림 + 「{FirstRunGuide.Shown}」");
            yield return 1.2;
            yield return Shot("guide_07_map_open.png");
            Tap(UnityEngine.InputSystem.Key.M);
            yield return For(() => !session.IsGuideHold, 3);
            yield return 0.2;
            Check(!session.IsGuideHold && Time.timeScale > 0.5f && FirstRunGuide.Step == "Go",
                $"지도 닫으면 풀림 + 띠 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_08_go.png");
            var before = rider.transform.position;
            Hold(UnityEngine.InputSystem.Key.W);
            yield return For(() => Flat(rider.transform.position - before).magnitude > 0.3f, 2);
            Hold();
            Check(Flat(rider.transform.position - before).magnitude > 0.3f, $"풀린 뒤 W로 걸어짐 ({Flat(rider.transform.position - before).magnitude:0.00}m"
                + $", 움직임 {session.CanMove}, 반응 {rider.ReactionState}, 멈춤 {session.IsGuideHold}, 배율 {Time.timeScale})");

            // To the store, then behind the customer: the guide holds where one punch delivers.
            Teleport(session.ActiveOrder.PickupPoint.position, Vector3.forward);
            yield return For(() => session.Stage == DeliveryStage.Carrying, 5);
            Check(session.Stage == DeliveryStage.Carrying, "가게에서 음식 받음");
            yield return 0.3;
            Check(FirstRunGuide.Step == "Go" && FirstRunGuide.Shown.Contains("손님"), $"띠가 바뀜 「{FirstRunGuide.Shown}」");
            int delivered = session.CompletedCount;
            // A few steps behind the customer, then walked in with W (the camera follows as in play).
            for (int attempt = 0; attempt < 4 && FirstRunGuide.Step != "Deliver"; attempt++)
            {
                BehindCustomer(attempt);
                yield return 1.2;
                Hold(UnityEngine.InputSystem.Key.W);
                yield return For(() => FirstRunGuide.Step == "Deliver", 5);
                Hold();
                Log($"걸어간 뒤 손님까지 {Flat(session.ActiveOrder.Recipient.transform.position - rider.transform.position).magnitude:0.00}m, 단계 「{FirstRunGuide.Step}」");
            }
            Check(FirstRunGuide.Step == "Deliver" && session.IsGuideHold && session.CompletedCount == delivered,
                $"칠 수 있는 거리에서 멈춤 + 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_09_deliver.png");
            yield return Frozen("배달 단계");
            Tap(UnityEngine.InputSystem.Key.Tab);
            yield return 0.3;
            Check(!session.IsOrderViewOpen && session.IsGuideHold, "배달 단계에서 Tab은 안 먹힘");
            Click();
            yield return For(() => session.CompletedCount > delivered, 3);
            yield return 0.2;
            Check(session.CompletedCount > delivered && !session.IsGuideHold && FirstRunGuide.Step == "Done",
                $"왼클릭 → 배달 완료 + 풀림 + 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_10_done.png");
            yield return For(() => FirstRunGuide.Step == "", 6);
            Check(FirstRunGuide.Step == "", $"마무리 글은 잠깐 뒤 사라짐 (지금 「{FirstRunGuide.Step}」 {FirstRunGuide.Shown})");

            // The first dropped phone, then the first dropped food, once each.
            var phone = rider.GetComponent<RiderPhoneRecovery>();
            DropPhone(phone);
            yield return For(() => FirstRunGuide.Step == "Drop", 6);
            Check(FirstRunGuide.Step == "Drop" && session.IsGuideHold && FirstRunGuide.Shown.Contains("폰"), $"첫 폰 떨굼 → 멈추고 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_11_phone_drop.png");
            Tap(UnityEngine.InputSystem.Key.Space);
            yield return For(() => !session.IsGuideHold, 2);
            Check(!session.IsGuideHold && Time.timeScale > 0.5f, "확인하면 풀림");
            phone.ReturnToRider();
            yield return 0.5;

            if (session.OpenCall()) session.AcceptOrder();
            yield return For(() => session.ActiveOrder != null && !session.IsCallOpen, 3);
            Teleport(session.ActiveOrder.PickupPoint.position, Vector3.forward);
            yield return For(() => session.Stage == DeliveryStage.Carrying, 5);
            yield return 1.5;
            var dropFood = typeof(DeliverySession).GetMethod("TryPlaceDroppedFood", Any);
            bool placed = (bool)dropFood.Invoke(session, new object[] { rider.transform.position + rider.transform.right * 2f, (LayerMask)~0 });
            yield return For(() => FirstRunGuide.Step == "Drop", 6);
            Check(placed && FirstRunGuide.Step == "Drop" && FirstRunGuide.Shown.Contains("음식"), $"첫 음식 떨굼 → 멈추고 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_12_food_drop.png");
            Tap(UnityEngine.InputSystem.Key.Space);
            yield return For(() => !session.IsGuideHold, 2);
            Check(!session.IsGuideHold, "확인하면 풀림");
            DropPhone(phone);
            yield return 2.5;
            Check(FirstRunGuide.Step != "Drop" && !session.IsGuideHold, "두 번째 폰 떨굼엔 안내 없음(그 판에 한 번)");
            phone.ReturnToRider();

            // The first settlement: the open order ends first (the day waits for it).
            if (session.DroppedFood != null)
            {
                var food = session.DroppedFood.position;
                Teleport(food + Vector3.right * 4f, Vector3.forward);
                yield return 0.3;
                Teleport(food, Vector3.forward);
                yield return For(() => session.Stage == DeliveryStage.Carrying, 3);
            }
            if (session.Stage == DeliveryStage.Carrying && session.ActiveOrder != null) session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
            yield return 0.3;
            Check(session.ActiveOrder == null, $"두 번째 배달도 끝냄 (단계 {session.Stage}, 움직임 {session.CanMove}, 음식 {(session.DroppedFood != null)})");
            Check(session.DevCloseDayNow(), "하루를 강제로 끝냄");
            yield return For(() => session.IsSettled && !session.IsEnding, 25);
            yield return For(() => FirstRunGuide.Step == "Tree", 12);
            Check(FirstRunGuide.Step == "Tree", $"첫 정산 → 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_13_tree_button.png");
            var hud = UnityEngine.Object.FindFirstObjectByType<DeliveryDayHud>();
            var button = (Button)typeof(DeliveryDayHud).GetField("buyInline", Any).GetValue(hud);
            button.onClick.Invoke();
            yield return For(() => FirstRunGuide.Step == "TreeRules", 4);
            Check(hud.IsGrowthWindowOpen && FirstRunGuide.Step == "TreeRules", $"특성 트리 열림 → 「{FirstRunGuide.Shown}」");
            yield return Shot("guide_14_tree_rules.png");
            Tap(UnityEngine.InputSystem.Key.Space);
            yield return For(() => FirstRunGuide.Step == "", 2);
            Check(FirstRunGuide.Step == "" && hud.IsGrowthWindowOpen, "안내 닫힘, 트리 창은 그대로");
        }

        // A click of the virtual mouse on the call list's first 「수락하기」, where it is on the screen (the phone's camera).
        private static IEnumerator ClickAccept()
        {
            Button accept = null;
            var phone = UnityEngine.Object.FindFirstObjectByType<RiderPhone>();
            if (phone != null)
                foreach (var button in phone.GetComponentsInChildren<Button>())
                    if (button.name == "Accept" && button.IsInteractable()) { accept = button; break; }
            if (accept == null) { Check(false, "콜 목록에 「수락하기」 단추가 없음"); yield break; }
            var canvas = accept.GetComponentInParent<Canvas>().rootCanvas;
            var eye = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var rect = (RectTransform)accept.transform;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(eye, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            if (EventSystem.current != null) EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            Log($"「수락하기」 화면 위치 ({point.x:0},{point.y:0}) / 화면 {Screen.width}×{Screen.height}, 맨 위에 맞는 것: "
                + (hits.Count > 0 ? string.Join(", ", hits.GetRange(0, Mathf.Min(3, hits.Count)).ConvertAll(h => h.gameObject.name)) : "없음"));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left, true));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left, false));
            yield return For(() => session.ActiveOrder != null, 3);
            Check(session.ActiveOrder != null, "콜 목록의 「수락하기」를 마우스로 눌러 콜 받음");
            if (session.ActiveOrder == null)
            {
                accept.onClick.Invoke();
                Log("마우스 클릭이 안 닿아 단추를 직접 눌러 이어 감");
            }
        }

        private static IEnumerator ClickPaper(string shot)
        {
            Button start = null;
            yield return For(() => (start = PaperButton()) != null && start.interactable, 10);
            Check(start != null && start.interactable, "「오늘도 배달 가이드!」 종이가 뜸");
            if (start == null) yield break;
            if (shot != null) yield return Shot(shot);
            // A capture switches the canvases for two frames: click once they are back.
            yield return 0.5;
            start.onClick.Invoke();
            yield return For(() => GameObject.Find("DeliveryTutorial") == null, 20);
            Check(GameObject.Find("DeliveryTutorial") == null, "「배달 시작!」으로 종이가 닫힘");
        }

        private static Button PaperButton()
        {
            var paper = GameObject.Find("DeliveryTutorial");
            if (paper == null) return null;
            foreach (var button in paper.GetComponentsInChildren<Button>())
                if (button.name == "StartDelivery") return button;
            return null;
        }

        private static IEnumerator Next(string step, string shot)
        {
            Tap(UnityEngine.InputSystem.Key.Space);
            yield return For(() => FirstRunGuide.Step == step, 2);
            Check(FirstRunGuide.Step == step && session.IsGuideHold, $"Space → 「{FirstRunGuide.Shown}」");
            yield return Shot(shot);
        }

        // W held for a while: the rider stays put and the day's clock does not run.
        private static IEnumerator Frozen(string label)
        {
            var before = rider.transform.position;
            double clock = session.DayRemainingSeconds;
            Hold(UnityEngine.InputSystem.Key.W);
            yield return 0.6;
            Hold();
            yield return 0.1;
            float moved = Flat(rider.transform.position - before).magnitude;
            Check(moved < 0.05f && Time.timeScale == 0f && Math.Abs(session.DayRemainingSeconds - clock) < 0.01,
                $"{label}: W를 눌러도 안 움직이고 시간도 멈춤 (이동 {moved:0.000}m, 시간 배율 {Time.timeScale})");
        }

        // The rider a few metres behind the customer along the camera's look (a punch goes that way, RiderMotor.TryPunch).
        // From an open side (level ground, nothing between, room for the camera behind), with the camera turned to look
        // at the customer, so W walks straight at them as a player would.
        private static void BehindCustomer(int attempt)
        {
            var customer = session.ActiveOrder.Recipient.transform;
            var at = customer.position;
            if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var under, 4f, ~0, QueryTriggerInteraction.Ignore)) at.y = under.point.y;
            for (int i = 0; i < 12; i++)
            {
                float angle = (i * 30f + attempt * 15f) * Mathf.Deg2Rad;
                var forward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var spot = at - forward * 4f;
                if (!Physics.Raycast(spot + Vector3.up * 1.5f, Vector3.down, out var ground, 4f, ~0, QueryTriggerInteraction.Ignore)
                    || ground.rigidbody != null || Mathf.Abs(ground.point.y - at.y) > 0.8f) continue;
                // Nothing in the way until close to the customer (their own body and the rider's do not count).
                if (Blocked(spot + Vector3.up, forward, 3.2f, customer)) continue;
                if (Blocked(spot + Vector3.up * 1.5f, (-forward + Vector3.up * 0.25f).normalized, 3f, customer)) continue;
                Teleport(ground.point, forward);
                var follow = main != null ? main.GetComponent<ThirdPersonCamera>() : null;
                if (follow != null) typeof(ThirdPersonCamera).GetField("yaw", Any).SetValue(follow, Quaternion.LookRotation(forward).eulerAngles.y);
                Log($"손님 4m 앞 빈자리({i * 30 + attempt * 15}°)로 옮기고 W로 걸어감 (시도 {attempt + 1})");
                return;
            }
            Log("손님 둘레에 빈자리가 없음");
        }
        private static Camera main => Camera.main;

        private static bool Blocked(Vector3 from, Vector3 direction, float distance, Transform customer)
        {
            foreach (var hit in Physics.RaycastAll(from, direction, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(customer) && !hit.transform.IsChildOf(rider.transform)
                    && (hit.rigidbody == null || !hit.rigidbody.transform.IsChildOf(customer))) return true;
            return false;
        }

        private static void DropPhone(RiderPhoneRecovery phone)
        {
            var near = rider.transform.position + rider.transform.right * 3f;
            typeof(RiderPhoneRecovery).GetField("launchPoint", Any).SetValue(phone, near + Vector3.up);
            typeof(RiderPhoneRecovery).GetField("dropPoint", Any).SetValue(phone, near);
            typeof(RiderPhoneRecovery).GetField("launchRotation", Any).SetValue(phone, Quaternion.identity);
            typeof(RiderPhoneRecovery).GetProperty("IsAvailable", Any).SetValue(phone, false);
            typeof(RiderPhoneRecovery).GetMethod("SpawnDroppedPhone", Any).Invoke(phone, null);
        }

        private static void Teleport(Vector3 feet, Vector3 forward)
        {
            var body = rider.GetComponent<Rigidbody>();
            if (Physics.Raycast(feet + Vector3.up * 1.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null)
                feet = hit.point;
            float lift = rider.transform.position.y - rider.GetComponent<CapsuleCollider>().bounds.min.y;
            var rotation = Quaternion.LookRotation(Flat(forward).sqrMagnitude > 0.0001f ? Flat(forward) : Vector3.forward);
            var position = feet + Vector3.up * (lift + 0.05f);
            rider.transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        // GrowthCheck.Capture renders the main camera only; the phone draws with its own overlay camera. For the picture
        // only, the phone's canvas becomes a screen overlay too (flat, under the guide's higher sorting order).
        private static IEnumerator Shot(string fileName)
        {
            // Let the step's own fades settle (they run on unscaled time, also while the guide holds the day).
            yield return 0.8;
            var main = Camera.main;
            var moved = new List<(Canvas canvas, Camera camera, float plane)>();
            if (main != null)
                foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceCamera || canvas.worldCamera == null || canvas.worldCamera == main) continue;
                    moved.Add((canvas, canvas.worldCamera, canvas.planeDistance));
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                }
            Canvas.ForceUpdateCanvases();
            try { yield return GrowthCheck.Capture(fileName); }
            finally
            {
                foreach (var (canvas, camera, plane) in moved)
                {
                    if (canvas == null) continue;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = plane;
                }
            }
            Check(GrowthCheck.shotSaved, "캡처 " + (GrowthCheck.shotSaved ? GrowthCheck.shotPath : fileName + " 실패"));
            FontCheck(fileName);
        }

        // Every character of the guide's labels is in that label's own font: none drawn from a fallback font, which
        // would mix two typefaces in one line.
        private static void FontCheck(string fileName)
        {
            var guide = UnityEngine.Object.FindFirstObjectByType<FirstRunGuide>();
            if (guide == null) return;
            var missing = new System.Text.StringBuilder();
            var fonts = new SortedSet<string>();
            int labels = 0;
            var display = CartoonUiStyle.DisplayFont;
            foreach (var text in guide.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                labels++;
                // Titles in the paper guide's title font (DeliveryTutorial: CartoonUiStyle.DisplayFont).
                if (text.name == "Title" && text.font != display) missing.Append($"[제목 글꼴 {(text.font != null ? text.font.name : "-")}] ");
                fonts.Add(text.font != null ? text.font.name : "없음");
                foreach (char c in text.text)
                    if (!char.IsWhiteSpace(c) && !char.IsControl(c) && (text.font == null || !text.font.HasCharacter(c, false, false)))
                        missing.Append($"{c}({(text.font != null ? text.font.name : "-")}) ");
            }
            if (labels == 0) return;
            Check(missing.Length == 0, $"{fileName}: 가이드 글 {labels}개의 모든 글자가 제 글꼴에 있음(대체 글꼴 0) · 글꼴 {string.Join("/", fonts)}"
                + (missing.Length > 0 ? " — 빠짐: " + missing : ""));
        }

        private static void Hold(params UnityEngine.InputSystem.Key[] keys) { if (keyboard != null) InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); }
        private static void Tap(UnityEngine.InputSystem.Key key) { Hold(key); Hold(); }

        private static void Click()
        {
            if (mouse == null) return;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, true));
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, false));
        }

        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private static void Log(string line) => Debug.Log("[GuideCheck] " + line);

        private static void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[GuideCheck] {(ok ? "통과" : "실패")} · {what}");
        }

        private static void Finish(string result)
        {
            Debug.Log("[GuideCheck] 결과: " + result);
            SessionState.SetBool(Key, false);
            EditorApplication.update -= Tick;
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
            FirstRunGuide.ForChecks = false;
            string save = Path.Combine(Application.persistentDataPath, TestSave);
            if (File.Exists(save)) File.Delete(save);
            RunProgress.SaveFileName = "save.json";
            EditorApplication.Exit(failed == 0 && result.StartsWith("통과") ? 0 : 1);
        }
    }
}
