using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace DeliveryRider
{
    // Keys the new-game guide lets through while it holds the day (DeliverySession.SetGuideHold).
    [System.Flags] internal enum GuideKeys { None = 0, Call = 1, Map = 2, Punch = 4 }

    // A new game's step guide (12/11, user request). After ojs96's 「오늘도 배달 가이드!」 paper the day waits: Tab → take a
    // call → the day clock, the route bar, the keys → M for the map. Then it lets go, and holds once more where one punch
    // would deliver. Later in the same run: the first settlement's growth tree and the first dropped phone or food.
    // Only a run begun with 「새 게임」 (not 이어하기) and only on the player's own save.json: the editor checks and the
    // measuring bot play on their own save files, as the opening and the paper do. Drawn here (FirstRunGuide.View.cs).
    public sealed partial class FirstRunGuide : MonoBehaviour
    {
        // GuideCheck plays on its own save file and turns this on.
        public static bool ForChecks;
        public static bool Allowed => RunProgress.SaveFileName == "save.json" || ForChecks;
        // What the guide shows now ("" when nothing), for GuideCheck.
        public static string Step { get; private set; } = "";
        public static string Shown { get; private set; } = "";
        // RiderPhone.Notes fades its notices out while this is on.
        internal static bool HidesNotes { get; private set; }

        // The run the guide belongs to and what it has shown in it. A continued game loads a new RunProgress.
        private static RunProgress run;
        private static bool treeShown, phoneShown, foodShown;

        private DeliverySession session;
        private RiderMotor rider;
        private InputAction next;
        private Coroutine busy;
        private bool inMainSteps;
        private float noHoldUntil;

        // OpeningCinematic's fade back on day 1: the paper first, then the steps if this is a new game.
        public static IEnumerator AfterPaper(DeliverySession session, bool newGame)
        {
            yield return DeliveryTutorial.Show(session);
            if (!newGame || !Allowed || session == null || session.Progress == null || session.IsSettled) yield break;
            run = session.Progress;
            treeShown = phoneShown = foodShown = false;
            var guide = Attach(session);
            guide.busy = guide.StartCoroutine(guide.MainSteps());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // The next days of a guided run: only the first settlement and the first drops are left to show.
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (run == null || !Allowed || treeShown && phoneShown && foodShown) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                var session = root.GetComponentInChildren<DeliverySession>();
                if (session == null) continue;
                if (session.Progress == run) Attach(session);
                return;
            }
        }

        private static FirstRunGuide Attach(DeliverySession session)
        {
            var guide = Build(session);
            guide.session = session;
            guide.rider = session.Player != null ? session.Player.GetComponent<RiderMotor>() : null;
            guide.next = new InputAction("GuideNext", InputActionType.Button);
            guide.next.AddBinding("<Keyboard>/space");
            guide.next.AddBinding("<Keyboard>/enter");
            guide.next.AddBinding("<Keyboard>/numpadEnter");
            guide.next.AddBinding("<Mouse>/leftButton");
            guide.next.Enable();
            return guide;
        }

        private bool Gone => session == null || SceneController.IsLoading;

        private IEnumerator MainSteps()
        {
            inMainSteps = true;
            // 1. Tab, then a call: nothing else moves until one is taken.
            session.SetGuideHold(true, GuideKeys.Call);
            while (session.ActiveOrder == null)
            {
                if (Gone || session.IsSettled) { Finish(); yield break; }
                session.SetGuideHold(true, GuideKeys.Call);
                if (session.IsCallOpen)
                    Card("Call", "콜을 골라 받으세요", "마음에 드는 콜을 눌러 받아요. 콜을 받아야 출발할 수 있어요.", null, Where.Auto);
                else
                {
                    Card("Tab", "Tab을 눌러 콜을 보세요", "가게에서 들어온 배달 콜이 폰에 떠요.", null, Where.Auto, key: "Tab");
                    // The phone's own 「Tab 을 눌러 콜 확인」 bubble comes a moment later: marked once it is there.
                    if (aimRect == null || !aimRect.gameObject.activeInHierarchy) aimRect = TabNote();
                }
                yield return null;
            }
            // The call screen folds away after the order is taken.
            for (float waited = 0f; session.IsCallOpen && waited < 2f; waited += Time.unscaledDeltaTime) yield return null;

            // 2. Still held: the screen, one page at a time.
            session.SetGuideHold(true);
            yield return Page("Clock", $"하루는 {DayLength()}", "표시한 칸이 오늘 남은 시간이에요. 집을 나서면 줄어들기 시작해요.", HudPart("DayCue"));
            yield return Page("Route", "위쪽 띠는 배달 길잡이예요", "갈 곳의 방향·거리와 배달 제한 시간을 보여 줘요.", HudPart("Objective"));
            yield return Page("Keys", "조작 키", null, null, keys: true);

            // 3. The map, opened and closed by the player.
            session.SetGuideHold(true, GuideKeys.Map);
            while (!MapShown || Step != "MapOpen")
            {
                if (Gone || session.IsSettled) { Finish(); yield break; }
                if (MapShown) Card("MapOpen", "지도에서 가게와 손님을 찾아요", "다 봤으면 M을 눌러 닫으세요.", null, Where.Bottom, key: "M");
                else Card("Map", "M을 눌러 지도를 보세요", "길을 모르겠으면 언제든 M으로 열어요.", null, Where.Auto, key: "M");
                yield return null;
            }
            while (MapShown) { if (Gone) { Finish(); yield break; } yield return null; }

            // 4. Let go. One more hold where a single punch delivers.
            session.SetGuideHold(false);
            HideCard();
            int delivered = session.CompletedCount;
            while (session.CompletedCount == delivered)
            {
                if (Gone || session.IsSettled) { Finish(); yield break; }
                if (DropDue) { HideBand(); yield return DropCard(); continue; }
                if (ReadyToDeliver())
                {
                    HideBand();
                    session.SetGuideHold(true, GuideKeys.Punch);
                    var recipient = session.ActiveOrder.Recipient;
                    Card("Deliver", "왼클릭으로 때려 배달하세요", "F 키로도 때릴 수 있어요.", null, Where.Auto, key: "클릭", world: recipient.transform);
                    // RiderMotor lets go on the punch itself (GuideKeys.Punch).
                    while (session.IsGuideHold) { if (Gone) { Finish(); yield break; } yield return null; }
                    HideCard();
                    noHoldUntil = Time.unscaledTime + 1.5f;
                    yield return null;
                    continue;
                }
                Band(GoLine());
                yield return null;
            }
            HideCard();
            Band("배달 완료! 이제 혼자서도 할 수 있어요", "Done");
            for (float shown = 0f; shown < 3f && !Gone; shown += Time.unscaledDeltaTime) yield return null;
            HideBand();
            inMainSteps = false;
            busy = null;
        }

        private string GoLine()
        {
            if (session.ActiveOrder == null) return "Tab으로 다음 콜을 받으세요";
            switch (session.Stage)
            {
                case DeliveryStage.Carrying: return "손님에게 가서 때려 전달하세요";
                case DeliveryStage.FoodDropped: return "떨어진 음식을 주우세요";
                case DeliveryStage.FoodLost: return session.IsChasingFood ? "도둑을 때려 음식을 되찾으세요" : "가게로 가서 음식을 다시 받으세요";
                default: return "가게로 가서 음식을 받으세요";
            }
        }

        private bool MapShown => session.IsMapOpen && !session.IsCallOpen;

        private bool ReadyToDeliver() => Time.unscaledTime >= noHoldUntil && rider != null && session.ActiveOrder != null
            && session.Stage == DeliveryStage.Carrying && session.CanMove && !rider.IsCarried
            && rider.ReactionState == RiderReactionState.Normal && rider.PunchReaches(session.ActiveOrder.Recipient);

        private void Update()
        {
            if (busy != null || Gone || session.IsPaused) return;
            if (!treeShown && session.IsSettled && !session.IsEnding) busy = StartCoroutine(TreeSteps());
            else if (!inMainSteps && DropDue) busy = StartCoroutine(DropAlone());
        }

        // 6. The first settlement of the run: open the growth tree, then how points are spent.
        private IEnumerator TreeSteps()
        {
            treeShown = true;
            var hud = FindFirstObjectByType<DeliveryDayHud>();
            for (float waited = 0f; hud != null && hud.GrowthButton == null && waited < 8f; waited += Time.unscaledDeltaTime) yield return null;
            // The settlement receipt lands first.
            for (float waited = 0f; waited < 0.9f; waited += Time.unscaledDeltaTime) yield return null;
            if (hud == null || hud.GrowthButton == null) { busy = null; yield break; }
            while (!hud.IsGrowthWindowOpen)
            {
                if (Gone || !session.IsSettled || hud.GrowthButton == null) { HideCard(); busy = null; yield break; }
                Card("Tree", "이 단추를 눌러 보세요", "「특성 트리 · 탈것」에서\n오늘 모은 별로 라이더를 키워요.", hud.GrowthButton, Where.Side,
                    spotOnly: true, side: Holder(hud.GrowthButton));
                yield return null;
            }
            HideCard();
            for (float waited = 0f; waited < 0.35f; waited += Time.unscaledDeltaTime) yield return null;
            int stars = session.GrowthSettings != null ? session.GrowthSettings.StarsPerPoint : 1;
            yield return Page("TreeRules", "특성 트리 찍는 법",
                $"별 {stars}개 = 1포인트예요.\n왼클릭으로 찍고, 우클릭으로 되돌려요.\n선으로 이어진 윗칸을 끝까지 찍어야 다음 칸이 열려요.", null, last: true, place: Where.Bottom);
            busy = null;
        }

        // 7. The first dropped phone and the first dropped food of the run, once each.
        private bool PhoneDown => !session.HasPhone;
        private bool FoodDown => session.Stage == DeliveryStage.FoodDropped && session.DroppedFood != null;
        private bool DropDue => !session.IsSettled && (!phoneShown && PhoneDown || !foodShown && FoodDown);

        private IEnumerator DropAlone()
        {
            yield return DropCard();
            busy = null;
        }

        private IEnumerator DropCard()
        {
            // A knock-down drops them: wait until the rider is up again.
            for (float waited = 0f; waited < 4f && rider != null && (rider.ReactionState != RiderReactionState.Normal || rider.IsCarried || session.IsPaused);
                 waited += Time.unscaledDeltaTime)
            {
                if (Gone) yield break;
                yield return null;
            }
            bool phone = !phoneShown && PhoneDown, food = !foodShown && FoodDown;
            if (!phone && !food || session.IsSettled) yield break;
            phoneShown |= phone;
            foodShown |= food;
            session.SetGuideHold(true);
            string what = phone && food ? "폰과 음식을" : phone ? "폰을" : "음식을";
            yield return Page("Drop", $"{what} 떨어뜨렸어요!", "떨어진 곳에 가서 주우세요.\n못 주우면 Esc → 긴급 탈출", null, last: true);
            if (session != null) session.SetGuideHold(false);
        }

        // A page the player reads and closes with Space, Enter or a click, while the day is held.
        private IEnumerator Page(string step, string title, string body, RectTransform target, bool keys = false, bool last = false,
            Where place = Where.Auto)
        {
            Card(step, title, body, target, place, keys: keys, page: true, last: last);
            // The press that opened this page does not also close it.
            yield return null;
            while (true)
            {
                if (Gone) yield break;
                if (!session.IsPaused && next.WasPressedThisFrame()) break;
                yield return null;
            }
            // Let go on the next frame, so the same click does not also punch.
            yield return null;
            HideCard();
        }

        private string DayLength()
        {
            int seconds = Mathf.RoundToInt((float)session.DayLengthSeconds);
            int minutes = seconds / 60, rest = seconds % 60;
            if (rest == 0) return $"{minutes}분이에요";
            return minutes == 0 ? $"{rest}초예요" : $"{minutes}분 {rest}초예요";
        }

        // What a step points at: a part of the phone's situation HUD (RiderPhone.SituationHud: "Objective" is the route bar
        // at the top, "DayCue" the day's time at the top left). Found by name at the time; null just leaves it unmarked.
        private static RectTransform HudPart(string name)
        {
            var phone = FindFirstObjectByType<RiderPhone>();
            if (phone == null) return null;
            foreach (var part in phone.GetComponentsInChildren<RectTransform>())
                if (part.name == name && part.parent != null && part.parent.name == "SituationHUD") return part;
            return null;
        }

        private static RectTransform TabNote()
        {
            var phone = FindFirstObjectByType<RiderPhone>();
            if (phone == null) return null;
            foreach (var text in phone.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                // Labels the call list builds while it is open carry no text yet (12/11: Tab, Tab, Tab, then a call
                // stopped the guide here).
                if (text.text == null || !text.text.Contains("Tab")) continue;
                for (var up = text.transform; up != null && up.parent != null; up = up.parent)
                    if (up.parent.name == "Notes") return up as RectTransform;
            }
            return null;
        }

        private void Finish()
        {
            HideCard();
            HideBand();
            if (session != null) session.SetGuideHold(false);
            inMainSteps = false;
            busy = null;
        }

        private void OnDestroy()
        {
            if (session != null && session.IsGuideHold) session.SetGuideHold(false);
            next?.Dispose();
            Step = Shown = "";
            HidesNotes = false;
        }
    }
}
