using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryRider.Editor
{
    // Play part: a run from day 3. Each day checks the vehicle chosen from the stars at its start, sets the stars for the
    // next rung, forces the day to close and works the tree window (clicks, presets, real values read back), then
    // presses 「다음 날 시작」. Day 6 starts with 빠른 발 1 and 시간 연장 3 (the calls' time limits) and throws the rider to
    // see the safe landing and the landing boost happen, then runs the move and skill checks (GrowthCheck.Phase2Play.cs)
    // on the same day.
    public static partial class GrowthCheck
    {
        private const string PresetA = "phone=3,food=3,getup=3,strap=1";
        private const string PresetB = "feet=3,jump=3,reach=3,power=3,air=3,redirect=3,animal=2,car=2";
        private const string PresetC = "phone=3,food=3,getup=3,feet=3,air=3,landing=1,redirect=3,time=3,boost=3";
        private static readonly long[] StarsAtStart = { 0, 12, 35, 55 };
        private static readonly float[] SpeedAtStart = { 9f, 15f, 18f, 22f }; // 뚜벅이 9 m/s (user 12/11)
        private static readonly string[] VehicleAtStart = { "뚜벅이", "인라인", "자전거", "오토바이" };
        private static int phase, expectDay;
        private static bool restored, sawAirborne, sawRoll;
        private static double due, deadline, finishBy;
        private static DeliverySession session;
        private static RiderMotor rider;
        private static readonly List<RiderReactionState> states = new List<RiderReactionState>();

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            try
            {
                if (!restored)
                {
                    restored = true;
                    passed = SessionState.GetInt(PassKey, 0);
                    failed = SessionState.GetInt(FailKey, 0);
                    finishBy = now + 900d;
                    Log("Play 확인 시작");
                }
                if (!EditorApplication.isPlaying || now < due) return;
                if (now > finishBy) throw new Exception("전체 시간 초과");
                if (deadline > 0d && now > deadline) throw new Exception($"단계 {phase} 시간 초과 ({expectDay}일차 기다리는 중)");
                QuietParody();
                switch (phase)
                {
                    case 0: StartRun(); break;
                    case 1: WaitForDay(); break;
                    case 2: CheckDayStart(); break;
                    case 3: WorkTreeWindow(); break;
                    case 4: ThrowRider(); break;
                    case 5: WatchLanding(); break;
                    case 6: PhaseTwoTick(); break;
                    case 7: WatchBoost(); break;
                    case 8: WorkInsideTreeWindow(); break;
                }
            }
            catch (Exception error)
            {
                Check(false, "Play 확인 중단: " + error.Message);
                Finish();
            }
        }

        private static void StartRun()
        {
            var controller = SceneController.Instance;
            var current = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            if (controller == null || SceneController.IsLoading || current == null) { Wait(0.5, 180); return; }
            Application.runInBackground = true;
            // The game caps play at 144 fps (FrameRateCap); these checks step by frames, so they run uncapped like the bots.
            Application.targetFrameRate = -1;
            RunProgress.SaveFileName = TestSave;
            bool phaseTwoOnly = SessionState.GetBool(PhaseTwoOnlyKey, false);
            controller.Progress = new RunProgress(phaseTwoOnly ? 6 : 3, current.Economy != null ? current.Economy.StartingDebt : 0);
            if (phaseTwoOnly) controller.Progress.SetStarsForDevelopment(StarsAtStart[3]);
            controller.NextScene(ESceneType.GameScene);
            Next(1, 1.0, 240);
            expectDay = phaseTwoOnly ? 6 : 3;
        }

        private static void WaitForDay()
        {
            session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            if (SceneController.IsLoading || session == null || session.Progress == null || session.Progress.Day != expectDay || !session.isActiveAndEnabled)
            { due = EditorApplication.timeSinceStartup + 0.5; return; }
            rider = session.Player.GetComponent<RiderMotor>();
            // The police crackdown (from day 1) would stop, hold or throw the rider in the middle of these measurements.
            var police = UnityEngine.Object.FindFirstObjectByType<PoliceCrackdownEvent>();
            if (police != null) police.enabled = false;
            Next(2, 1.0, 60);
        }

        private static void CheckDayStart()
        {
            if (SessionState.GetBool(PhaseTwoOnlyKey, false)) { BeginPhaseTwo(); return; }
            int index = expectDay - 3;
            var run = session.Progress;
            float feet = session.Growth.RunSpeedScale;
            Check(run.Stars == StarsAtStart[index] && rider.VehicleTier == index && rider.VehicleName == VehicleAtStart[index]
                && Near(rider.Speed, SpeedAtStart[index] * feet, 0.001f) && Near(feet, index == 3 ? 1.09f : 1f),
                $"{expectDay}일차 시작: 누적 별 {run.Stars} → {rider.VehicleName} {rider.Speed:0.##} m/s (기대 {VehicleAtStart[index]} {SpeedAtStart[index]} × 빠른 발 {feet:0.##})");
            if (index == 1)
            {
                var saved = RunProgress.Load();
                Check(saved != null && saved.Day == 4 && saved.Stars == StarsAtStart[1], $"「다음 날 시작」이 저장: {saved?.Day}일차, 별 {saved?.Stars}");
            }
            if (index >= 2)
            {
                string expected = index == 2 ? PresetA : PresetC;
                Check(GrowthTree.Summary(run) == expected, $"전날 찍은 특성이 다음 날에도 남음: {GrowthTree.Summary(run)}");
            }
            if (index == 3)
            {
                var hud = UnityEngine.Object.FindFirstObjectByType<DeliveryDayHud>();
                Check(hud != null && !hud.IsGrowthWindowOpen, "하루 중에는 특성 창이 닫혀 있음");
                bool longer = session.Candidates.Count > 0 && session.Economy != null;
                foreach (var offer in session.Candidates) longer &= Near(offer.TimeLimitSeconds, session.Economy.TimeLimit(offer.Distance) + 15f, 0.01f);
                var first = session.Candidates.Count > 0 ? session.Candidates[0] : null;
                Check(longer, $"시간 연장 3: 오늘 콜 {session.Candidates.Count}개의 제한 시간이 모두 +15초"
                    + (first != null ? $" (첫 콜 {session.Economy.TimeLimit(first.Distance):0}초 → {first.TimeLimitSeconds:0}초)" : ""));
                Next(4, 0.5, 30);
                return;
            }
            Check(GrowthTree.DevSetStars(StarsAtStart[index + 1]) && run.Stars == StarsAtStart[index + 1] && rider.VehicleTier == index,
                $"DevSetStars({StarsAtStart[index + 1]}): 별은 바로, 탈것은 오늘 그대로({rider.VehicleName})");
            Check(session.DevCloseDayNow(), $"{expectDay}일차를 강제로 끝냄");
            Next(3, 0.6, 30);
        }

        private static void WorkTreeWindow()
        {
            int index = expectDay - 3;
            var run = session.Progress;
            var settings = session.GrowthSettings;
            var hud = UnityEngine.Object.FindFirstObjectByType<DeliveryDayHud>();
            bool settled = session.IsSettled, closed = hud != null && !hud.IsGrowthWindowOpen;
            bool clicked = settled && closed && Click("BuyInline");
            Check(clicked, $"{expectDay}일차 정산 영수증 → 「특성 트리 · 탈것」 클릭"
                + (clicked ? "" : $" (정산 {settled}, 특성 창 닫힘 {closed}, 버튼 {(GameObject.Find("BuyInline") != null ? "있음" : "없음")})"));
            var window = GameObject.Find("GrowthTreeWindow");
            Check(hud != null && hud.IsGrowthWindowOpen && window != null, "특성 창이 열림");
            string status = window != null ? AllText(window) : "";
            int points = GrowthTree.RemainingPoints(run, settings);
            Check(status.Contains($"남은 특성 포인트 {points}개") && !status.Contains("내일 출발"),
                "특성 창 위쪽: " + status);
            // The window's buttons take the pointer once it has been drawn (Graphic.depth is -1 before): a step later.
            Next(8, 0.2, 30);
        }

        private static void WorkInsideTreeWindow()
        {
            int index = expectDay - 3;
            var run = session.Progress;
            var settings = session.GrowthSettings;
            var window = GameObject.Find("GrowthTreeWindow");
            int points = GrowthTree.RemainingPoints(run, settings);
            if (index == 0)
            {
                Check(Click("GrowthNode_PhoneGuard") && run.GrowthRank(GrowthNode.PhoneGuard) == 1 && GrowthTree.RemainingPoints(run, settings) == points - 1,
                    $"칸 버튼 클릭(UI 레이캐스트) → 폰 지킴 1/3, 포인트 {points - 1} 남음");
                Click("GrowthNode_QuickGetUp");
                Click("GrowthNode_SafeLanding");
                Check(run.GrowthRank(GrowthNode.SafeLanding) == 0, "잠긴 2줄(안전 착지) 버튼은 눌러도 안 찍힘 (1줄 2포인트)");
                var detail = window.transform.Find("PreparationBody/GrowthTraitPage/TraitDetail/Effects/Description")?.GetComponent<TMP_Text>();
                ExecuteEvents.Execute(GameObject.Find("GrowthNode_PhoneGuard"), new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
                Check(detail != null && detail.text.Contains("10%") && detail.text.Contains("2%"), "마우스를 올리면 단계별 효과: " + (detail != null ? StripTags(detail.text) : "설명 창 없음"));
                Check(Click("GrowthReset") && GrowthTree.SpentPoints(run) == 0, "「초기화(무료)」 클릭 → 쓴 포인트 0");
            }
            else if (index == 1)
            {
                Check(GrowthTree.DevApply(PresetA) && GrowthTree.SpentPoints(run) == 10, $"DevApply(\"{PresetA}\") (10포인트, {GrowthTree.RemainingPoints(run, settings)} 남음)");
                ReadFallValues();
            }
            else
            {
                Check(Click("GrowthReset") && GrowthTree.SpentPoints(run) == 0, "다음 날 창에서도 초기화 가능");
                Check(GrowthTree.DevApply(PresetB), $"DevApply(\"{PresetB}\") ({GrowthTree.SpentPoints(run)}포인트)");
                ReadFightAndUseValues();
                Check(GrowthTree.DevApply(PresetC), $"DevApply(\"{PresetC}\") ({GrowthTree.SpentPoints(run)}포인트)");
                ReadLandingValues();
            }
            Check(Click("GrowthNextDay"), "「다음 날 시작」 클릭");
            expectDay++;
            Next(1, 1.0, 240);
        }

        private static void ReadFallValues()
        {
            var phone = rider.GetComponent<RiderPhoneRecovery>();
            float getUp = Serialized(rider, "getUpSeconds");
            Check(phone != null && Near(phone.BaseDropChance, 0.1f) && Near(phone.DropChance, 0f),
                $"폰 지킴 3 + 폰 끈: 사고 폰 떨굼 기본 {phone?.BaseDropChance:P0} → {phone?.DropChance:P0}");
            Check(Near(session.GrowthBases.FoodDrop, 0.1f) && Near(session.FoodDropChance, 0.02f),
                $"음식 지킴 3: 사고 음식 떨굼 기본 {session.GrowthBases.FoodDrop:P0} → {session.FoodDropChance:P0}");
            Check(Near(rider.GetUpDuration, getUp * 0.55f), $"빠른 기상 3: 일어나는 시간 {getUp:0.###}초 → {rider.GetUpDuration:0.###}초");
        }

        private static void ReadFightAndUseValues()
        {
            float airSteering = Serialized(rider, "airSteering"), jump = Serialized(rider, "jumpSpeed");
            Check(Near(rider.Speed, 18f * 1.09f, 0.001f), $"빠른 발 3: 오늘 탈것({rider.VehicleName}) 최고 속도 18 → {rider.Speed:0.##} m/s (×1.09)");
            Check(Near(rider.JumpLift, jump * Mathf.Sqrt(1.3f), 0.001f), $"점프력 3: 뛰는 속도 {jump:0.##} → {rider.JumpLift:0.##} m/s (높이 ×1.3)");
            Check(Near(rider.PunchRadius, 1.5f) && Near(rider.BasePunchRadius, 0.9f), $"긴 팔 3: 주먹 반경 {rider.BasePunchRadius:0.##} → {rider.PunchRadius:0.##}m");
            Check(Near(session.Growth.PunchPower, 2f), $"강펀치 3: 날리는 힘 ×{session.Growth.PunchPower:0.##} (행인·받는 사람 발사 속도에 곱함)");
            Check(Near(rider.AirSteering, airSteering * 2.5f), $"공중 조종 3: 방향키 힘 {airSteering:0.##} → {rider.AirSteering:0.##}");
            var pigeons = UnityEngine.Object.FindObjectsByType<PigeonSnatchHazard>(FindObjectsSortMode.None);
            bool pigeonOk = Near(session.Growth.AnimalKnockWindowScale, 2f);
            foreach (var pigeon in pigeons) pigeonOk &= Near(pigeon.SwoopSpeed, pigeon.FlightSpeed / 2f, 0.001f);
            Check(pigeonOk && session.Growth.AnimalKnockRank == 2,
                $"동물 쳐내기 2: 쳐내는 틈 ×{session.Growth.AnimalKnockWindowScale:0.#} (오늘 비둘기 {pigeons.Length}마리 급강하 속도 ½), 개·원숭이·닭 쳐내기 켜짐");
            Check(session.Growth.CarKnockRank == 2 && Near(rider.CarFistRadius, rider.PunchRadius * 1.6f, 0.001f),
                $"차 쳐내기 2: 차에 닿는 주먹 반경 {rider.PunchRadius:0.##} → {rider.CarFistRadius:0.##}m (×1.6, 차에만; 행인·동물은 {rider.PunchRadius:0.##}m 그대로)");
            var grounds = UnityEngine.Object.FindObjectsByType<GroundContactHazard>(FindObjectsSortMode.None);
            bool aimOk = Near(session.Growth.RedirectDegrees, 60f);
            foreach (var ground in grounds) aimOk &= Near(ground.AimLimitDegrees, 60f);
            Check(aimOk, $"방향 꺾기 3: 최대 {session.Growth.RedirectDegrees:0}° (오늘 맨홀·소화전·수박 {grounds.Length}개)");
        }

        private static void ReadLandingValues()
        {
            var anger = session.Recipient != null ? session.Recipient.Anger : null;
            float own = anger != null ? Serialized(anger, "angerChance") : 0f;
            Check(anger != null && Near(anger.AngerChance, Mathf.Clamp01(own)), $"욕먹어도 괜찮아는 지움: 받는 사람 분노 확률 {own:P0} 그대로 {anger?.AngerChance:P0}");
            Check(session.Growth.SafeLandingRank == 1 && Near(session.Growth.LandingBoostScale, 1.45f) && Near(session.Growth.CallTimeBonusSeconds, 15f),
                "안전 착지 1, 착지 가속 3(×1.45), 시간 연장 3(+15초) 켜짐");
        }

        private static void ThrowRider()
        {
            states.Clear();
            sawAirborne = sawRoll = false;
            rider.ReactionChanged += Record;
            var forward = Vector3.ProjectOnPlane(rider.transform.forward, Vector3.up).normalized;
            Check(rider.TryContactCrash(Vector3.up * 9f + forward * 2f, 0.6f), "6일차: 라이더를 위로 날림 (안전 착지·착지 가속 확인)");
            Next(5, 0.05, 10);
        }

        private static void WatchLanding()
        {
            if (!(sawAirborne && rider.ReactionState == RiderReactionState.Normal)) { due = EditorApplication.timeSinceStartup + 0.02; return; }
            rider.ReactionChanged -= Record;
            Check(!sawRoll, "안전 착지: 구르기·일어나기 없이 " + string.Join(" → ", states));
            float stagger = session.Growth.SafeLandingStaggerSeconds, slow = session.GrowthSettings.SafeLandingStaggerScale;
            Check(Near(rider.LandingStagger, slow) && Near(rider.LandingBoost, 1f) && Near(rider.Speed, 22f * 1.09f * slow, 0.01f),
                $"안전 착지 1: 착지 직후 {stagger:0.#}초 비틀, 최고 속도 ×{rider.LandingStagger:0.##} = {rider.Speed:0.#} m/s (착지 가속은 아직, 빠른 발 ×1.09)");
            Next(7, stagger + 0.1, stagger + 2);
        }

        private static void WatchBoost()
        {
            // The day's own hazards still run here: a UFO pull or clinging chickens slow the rider on top of the boost.
            bool slowed = rider.IsUfoPulling || rider.IsChickenClinging;
            Check(Near(rider.LandingStagger, 1f) && Near(rider.LandingBoost, 1.45f) && (slowed || Near(rider.Speed, 22f * 1.09f * 1.45f, 0.01f)),
                $"착지 가속 3: 비틀이 끝나면 최고 속도 ×{rider.LandingBoost:0.##} = {rider.Speed:0.#} m/s (빠른 발 ×1.09)"
                + (slowed ? $" [UFO 끌림 {rider.IsUfoPulling}·닭 {rider.IsChickenClinging}로 느려짐, 배율만 확인]" : ""));
            Log($"트리 창·하루 넘김 확인 끝: 통과 {passed}, 실패 {failed}");
            BeginPhaseTwo();
        }

        private static void Record(RiderReactionState state)
        {
            states.Add(state);
            if (state == RiderReactionState.Airborne) sawAirborne = true;
            if (state == RiderReactionState.Rolling || state == RiderReactionState.GettingUp) sawRoll = true;
        }

        // A real pointer click, after checking the button is the top UI element under its centre.
        private static bool Click(string name)
        {
            var target = GameObject.Find(name);
            var button = target != null ? target.GetComponent<Button>() : null;
            if (button == null) { Log(name + " 버튼 없음"); return false; }
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left,
            };
            var hits = new List<RaycastResult>();
            if (EventSystem.current != null) EventSystem.current.RaycastAll(pointer, hits);
            bool reachable = hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button;
            if (!reachable) Log($"{name}: UI 레이캐스트로 닿지 않음 ({(hits.Count > 0 ? hits[0].gameObject.name : "없음")})");
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            return reachable;
        }

        private static float Serialized(UnityEngine.Object owner, string field) => new SerializedObject(owner).FindProperty(field).floatValue;
        private static string StripTags(string text) => System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");

        private static void Next(int nextPhase, double delay, double limit)
        {
            phase = nextPhase;
            due = EditorApplication.timeSinceStartup + delay;
            deadline = EditorApplication.timeSinceStartup + limit;
        }

        private static void Wait(double delay, double limit)
        {
            due = EditorApplication.timeSinceStartup + delay;
            if (deadline <= 0d) deadline = EditorApplication.timeSinceStartup + limit;
        }

        private static void Finish()
        {
            CleanUpPhaseTwo();
            EditorApplication.update -= Tick;
            if (rider != null) rider.ReactionChanged -= Record;
            // Only the check's own file: before StartRun the name is still the player's save.
            if (RunProgress.SaveFileName == TestSave) RunProgress.DeleteSave();
            RunProgress.SaveFileName = PlayerSave;
            SessionState.EraseBool(RunningKey);
            SessionState.EraseBool(PhaseTwoOnlyKey);
            Log($"결과: 통과 {passed}, 실패 {failed}");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }
    }
}
