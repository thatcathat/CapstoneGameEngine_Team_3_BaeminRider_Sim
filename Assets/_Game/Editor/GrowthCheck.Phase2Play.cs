using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // Play checks of the moves and skills, on day 6 (motorbike 22 m/s) after the tree window checks: each skill is used
    // with its key (1·2·3) from a virtual keyboard (growth v2 sections in GrowthCheck.V2Play.cs) and each move is tried
    // against the real hazard prefab put next to the rider; what cannot be staged is checked at the call the hazard
    // makes, with the reason in the line. Sections run one after another; a failed wait fails its section only. Test
    // staging: the hazard planner's own hazards are switched off, the day clock is held open, and the phone and food
    // drop chances are 0 (the 폰 지킴·음식 지킴 ranks keep theirs, so a dropped phone or bag is picked up again).
    public static partial class GrowthCheck
    {
        private sealed class Until
        {
            public Func<bool> Done;
            public double Seconds;
            public string What;
            public bool Soft;
        }

        private static readonly Stack<IEnumerator> routine = new Stack<IEnumerator>();
        private static Until waiting;
        private static double waitEnds;
        private static bool keepDayOpen, lastWaitTimedOut;
        private static int sectionIndex;
        private static string sectionName = "";
        private static DeliveryDayHud dayHud;
        private static readonly List<RiderReactionState> riderStates = new List<RiderReactionState>();

        private static readonly (string name, Func<IEnumerator> run)[] Sections =
        {
            ("준비", Prepare),
            ("근육맨 속도", MusclemanChecks),
            ("인간 대포·안전 착지 2", CannonAndLandingChecks),
            ("무적 질주", UnstoppableChecks),
            ("공중 배달", AirDeliveryChecks),
            ("불도저", BulldozerChecks),
            ("스킬 키 1·2·3·충전", SkillChargeChecks),
            ("불도저 쿵·거대화·폭주·도미노", BulldozerStompChecks),
            ("거대화 되돌리기: 잡힘·날려짐", GiantRestoreChecks),
            ("제트팩 충전", JetChargeChecks),
            ("2단 점프·활공", AirMoveChecks),
            ("회전 주먹", SpinPunchChecks),
            ("맷집·분노 가속", ToughAndAngerChecks),
            ("수당", PayChecks),
            ("도둑 잡기", ThiefCatchChecks),
            ("빠른 탈출", BreakFreeChecks),
            ("방향 꺾기", RedirectChecks),
            ("인간 볼링", HumanBowlingChecks),
            ("차 쳐내기", CarKnockChecks),
            ("동물 쳐내기: 개·원숭이·닭", AnimalKnockChecks),
            ("성장 v2 화면: 스킬 HUD·글자", V2UiDuringDay),
            ("무적 질주 효과: 무지개·반짝이", StarEffectChecks),
            ("새 모델: 탈것 단계·사고 숨김·제트팩·우산", V2ModelChecks),
            ("탈것 켜기/끄기(E)", VehicleToggleChecks),
            ("탈것 모습 캡처", VehicleShot),
            ("특성 창 캡처", TreeWindowShot),
            ("성장 v2 화면: 트리 창·탈것 창", V2UiWindows),
            ("탈것 창 장착", VehicleEquipWindowChecks),
        };

        private static double Now => EditorApplication.timeSinceStartup;
        private static Until WaitFor(Func<bool> done, double seconds, string what, bool soft = false)
            => new Until { Done = done, Seconds = seconds, What = what, Soft = soft };

        private static void BeginPhaseTwo()
        {
            phase = 6;
            deadline = 0d;
            finishBy = Now + 1500d;
            sectionIndex = 0;
            routine.Clear();
            waiting = null;
            rider.ReactionChanged += RecordRiderState;
            Log("동작·스킬 Play 확인 시작");
        }

        private static void PhaseTwoTick()
        {
            QuietParody();
            if (keepDayOpen) KeepDayOpen();
            if (waiting != null)
            {
                bool done;
                try { done = waiting.Done(); }
                catch (Exception error) { FailSection(error.Message); return; }
                if (!done)
                {
                    if (Now <= waitEnds) return;
                    lastWaitTimedOut = true;
                    if (!waiting.Soft) { FailSection("시간 초과: " + waiting.What); return; }
                    Log($"{waiting.What}: {waiting.Seconds:0.#}초 안에 안 됨");
                }
                waiting = null;
            }
            if (Now < due) return;
            if (routine.Count == 0)
            {
                ReleaseKeys();
                ClearStaged();
                if (sectionIndex >= Sections.Length) { EndPhaseTwo(); return; }
                sectionName = Sections[sectionIndex].name;
                routine.Push(Sections[sectionIndex++].run());
                Log("── " + sectionName);
            }
            for (int guard = 0; guard < 64 && routine.Count > 0; guard++)
            {
                var top = routine.Peek();
                bool more;
                try { more = top.MoveNext(); }
                catch (Exception error) { FailSection(error.GetType().Name + ": " + error.Message); return; }
                if (!more) { routine.Pop(); continue; }
                switch (top.Current)
                {
                    case IEnumerator nested: routine.Push(nested); continue;
                    case double seconds: due = Now + seconds; return;
                    case Until until: lastWaitTimedOut = false; waiting = until; waitEnds = Now + until.Seconds; return;
                    default: return;
                }
            }
        }

        private static void FailSection(string reason)
        {
            Check(false, sectionName + " 중단: " + reason);
            routine.Clear();
            waiting = null;
            ReleaseKeys();
        }

        private static void EndPhaseTwo()
        {
            CleanUpPhaseTwo();
            Finish();
        }

        private static void CleanUpPhaseTwo()
        {
            ReleaseKeys();
            RemoveKeyboard();
            ClearStaged();
            if (rider != null) rider.ReactionChanged -= RecordRiderState;
            StopCallouts();
            keepDayOpen = false;
        }

        private static void RecordRiderState(RiderReactionState state) => riderStates.Add(state);
        private static bool ThrownSince(int index)
        {
            for (int i = index; i < riderStates.Count; i++) if (riderStates[i] == RiderReactionState.Airborne) return true;
            return false;
        }

        // The checks take longer than a 3-minute day; hold the clock at its start (test staging only).
        private static readonly System.Reflection.FieldInfo DayStartedAt =
            typeof(DeliverySession).GetField("dayStartedAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static void KeepDayOpen()
        {
            if (session != null && !session.IsSettled && session.HasDayStarted) DayStartedAt.SetValue(session, Time.timeAsDouble - 1d);
        }

        // The parody events (police crackdown every day, delivery robots placed from day 1) hold, chase, grab or throw the
        // rider in the middle of these checks; PoliceCheck and RobotCheck cover them. Off in every day scene, looked for
        // twice a second (the planner places the robots when a day loads).
        private static double quietAgain;
        private static void QuietParody()
        {
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < quietAgain) return;
            quietAgain = EditorApplication.timeSinceStartup + 0.5;
            var police = UnityEngine.Object.FindFirstObjectByType<PoliceCrackdownEvent>();
            if (police != null && police.enabled) police.enabled = false;
            foreach (var robot in UnityEngine.Object.FindObjectsByType<DeliveryRobotHazard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                robot.gameObject.SetActive(false);
        }

        private static IEnumerator Prepare()
        {
            keepDayOpen = true;
            dayHud = UnityEngine.Object.FindFirstObjectByType<DeliveryDayHud>();
            roads = UnityEngine.Object.FindFirstObjectByType<RoadNetwork>();
            walks = UnityEngine.Object.FindFirstObjectByType<PedestrianNetwork>();
            var planner = UnityEngine.Object.FindFirstObjectByType<HazardPlanner>();
            if (planner != null) planner.gameObject.SetActive(false);
            SetSerialized(rider.GetComponent<RiderPhoneRecovery>(), "phoneDropChance", 0f);
            SetSerialized(session, "accidentFoodDropChance", 0f);
            AddKeyboard();
            WatchCallouts();
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 10, "6일차 착지 뒤 서 있기");
            bool found = FindSidewalkSpot(rider.transform.position, out spotFeet, out spotForward);
            Check(found && dayHud != null && walks != null && roads != null && keyboard != null,
                $"준비: 가상 키보드, 근처 인도 자리 {(found ? Vector3.Distance(spotFeet, rider.transform.position).ToString("0") + "m" : "없음")}, 계획된 사건 끔(직접 놓는 사건만), 폰·음식 떨굼 0");
            Teleport(spotFeet, spotForward);
            yield return 0.4;
            var before = rider.transform.position;
            Hold(Key.W);
            yield return 0.5;
            ReleaseKeys();
            float moved = Flat(rider.transform.position - before).magnitude;
            Check(moved > 1f, $"가상 키보드가 게임에 닿음: W 0.5초 → {moved:0.0}m 이동");
        }

        // Back on the feet at the sidewalk spot (or where the rider is), still, with no boost left.
        private static IEnumerator Settle(bool toSpot = true)
        {
            ReleaseKeys();
            // Walkers angered by earlier punches would chase the rider and punch it mid-check: calm them first.
            foreach (var anger in UnityEngine.Object.FindObjectsByType<NpcAnger>(FindObjectsSortMode.None))
                if (anger != null && anger.IsAngry) anger.Calm();
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering && !rider.IsCarried, 8, "일어나기", soft: true);
            if (lastWaitTimedOut) { Tap(Key.R); yield return 0.5; }
            yield return EnsurePhone();
            yield return EnsureFood();
            if (toSpot) Teleport(spotFeet, spotForward);
            yield return WaitFor(() => Near(rider.LandingBoost, 1f) && rider.ReactionState == RiderReactionState.Normal, 3, "착지 가속 끝", soft: true);
            yield return 1.15;
        }

        // A muscleman put at the rider's feet until one starts its charge (it needs a sidewalk route behind the rider).
        private static MusclemanHazard stagedMan;
        private static IEnumerator StageMuscleman()
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (attempt > 1) { ClearStaged(); yield return Settle(); Log($"근육맨 다시 놓음 ({attempt}번째)"); }
                stagedMan = Spawn<MusclemanHazard>("Muscleman.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
                var man = stagedMan;
                yield return WaitFor(() => man.IsRushing, 3, "근육맨 출발", soft: true);
                if (man.IsRushing) yield break;
            }
            throw new Exception("근육맨이 세 번 놓아도 출발하지 않음");
        }

        // The muscleman's rush keeps the walking speed on any vehicle, and its shove throws the rider (근육맨 발판 was
        // taken out of the tree, 12/10).
        private static IEnumerator MusclemanChecks()
        {
            GrowthTree.DevApply("");
            yield return Settle();
            // Phase one ends on 착지 가속 3 (×1.45): the speed below is read once that boost from the last landing is over.
            yield return WaitFor(() => rider.LandingBoost == 1f && rider.LandingStagger == 1f, 8, "앞 단계의 착지 가속 끝", soft: true);
            yield return StageMuscleman();
            var man = stagedMan;
            Check(Near(man.RushSpeed, 30f, 0.01f) && rider.VehicleTier == 3 && Near(rider.Speed, 22f, 0.01f),
                $"근육맨 돌진 속도: {rider.VehicleName} {rider.Speed:0.#} m/s 타는 중에도 {man.RushSpeed:0.#} m/s (= 뚜벅이 {rider.BaseSpeed:0.#} × 2.5)");
            int mark = riderStates.Count;
            yield return WaitFor(() => rider.ReactionState != RiderReactionState.Normal, 2, "근육맨에게 밀림");
            Check(ThrownSince(mark), "근육맨이 밀치면 날아감 (근육맨 발판 칸은 지움)");
        }

        // 인간 대포: the same real manhole bursts under a standing rider at rank 0 and rank 2; the throw it gives is read
        // from ContactImpact. 안전 착지 2: thrown up, the rider lands on the feet and runs on at once.
        private static IEnumerator CannonAndLandingChecks()
        {
            float impulse = 0f;
            Action<float> onImpact = value => impulse = value;
            var seen = new float[2];
            rider.ContactImpact += onImpact;
            try
            {
                for (int i = 0; i < seen.Length; i++)
                {
                    GrowthTree.DevApply(i == 0 ? "" : "cannon=2");
                    ClearStaged();
                    yield return Settle();
                    impulse = 0f;
                    Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
                    yield return WaitFor(() => impulse > 0f, 1.5, "맨홀에 날아감");
                    seen[i] = impulse;
                }
            }
            finally { rider.ContactImpact -= onImpact; }
            Check(seen[0] > 1f && Near(seen[1] / seen[0], 1.4f, 0.02f),
                $"인간 대포 2: 같은 맨홀이 {seen[0]:0.0} → {seen[1]:0.0} m/s로 날림 (×{seen[1] / Mathf.Max(0.01f, seen[0]):0.00}, 실제 맨홀)");

            GrowthTree.DevApply("getup=1,landing=2");
            ClearStaged();
            yield return Settle();
            int mark = riderStates.Count;
            yield return LaunchUp();
            yield return WaitFor(() => ThrownSince(mark) && rider.ReactionState == RiderReactionState.Normal, 5, "착지");
            bool rolled = false;
            for (int i = mark; i < riderStates.Count; i++)
                rolled |= riderStates[i] == RiderReactionState.Rolling || riderStates[i] == RiderReactionState.GettingUp;
            Check(launched && !rolled && Near(rider.LandingStagger, 1f) && Near(rider.Speed, 22f, 0.01f),
                $"안전 착지 2: 구르지 않고 발로 착지한 순간부터 비틀 없이 최고 속도 {rider.Speed:0.#} m/s ({string.Join(" → ", riderStates.GetRange(mark, riderStates.Count - mark))})");
        }

        private static IEnumerator TakeOrder()
        {
            if (session.ActiveOrder == null)
            {
                if (!session.IsCallOpen) session.ToggleCall();
                Check(session.Candidates.Count > 0 && session.TryAcceptOrder(session.Candidates[0]),
                    $"콜 받기 (폰 {(session.HasPhone ? "있음" : "없음")}, 단계 {session.Stage}, 콜 {session.Candidates.Count}개, 하루 끝 {session.IsDayClosed})");
            }
            var pickup = session.ActiveOrder.PickupPoint;
            Ground(pickup.position + pickup.right * 0.8f, out var feet);
            Teleport(feet, pickup.forward);
            yield return WaitFor(() => session.HasPickedUp, 4, "음식 받기");
        }

        private static IEnumerator UnstoppableChecks()
        {
            GrowthTree.DevApply(UnstoppableBuild);
            yield return Settle();
            yield return 0.1;
            Check(rider.SkillMaxCharges(GrowthNode.Unstoppable) == 1 && rider.SkillCharges(GrowthNode.Unstoppable) == 0
                && rider.SkillMaxCharges(GrowthNode.Bulldozer) == 0 && rider.SkillMaxCharges(GrowthNode.Jetpack) == 0
                && dayHud.IsSkillCardShown && dayHud.SkillCardText == "1키 무적 질주 충전 0/1",
                "무적 질주: 찍은 직후 충전 0/1, 안 찍은 불도저·제트팩은 최대 0, 오른쪽 아래 스킬 칸 「" + dayHud.SkillCardText + "」");
            Tap(Key.Digit1);
            yield return 0.3;
            Check(!rider.IsUnstoppable, "충전 전에는 1을 눌러도 안 켜짐");
            yield return TakeOrder();
            yield return null;
            Check(rider.SkillCharges(GrowthNode.Unstoppable) == 1 && dayHud.SkillCardText.Contains("1키 무적 질주 충전 1/1"),
                "콜의 음식을 처음 받으면 1번 충전 → 스킬 칸 「" + dayHud.SkillCardText + "」");
            yield return Settle();
            Tap(Key.Digit1);
            yield return WaitFor(() => rider.IsUnstoppable, 1, "1로 무적 질주 켜기");
            float startedAt = Time.time;
            Check(rider.IsUnstoppable && rider.SkillCharges(GrowthNode.Unstoppable) == 0 && Near(rider.SkillSecondsLeft(GrowthNode.Unstoppable), 3f, 0.3f)
                && Near(rider.Speed, 22f, 0.01f),
                $"1(가상 키보드) → 무적 질주 {rider.SkillSecondsLeft(GrowthNode.Unstoppable):0.0}초, 충전 1 → 0, 속도 그대로 {rider.Speed:0.#} m/s");
            int mark = riderStates.Count;
            var hole = Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
            yield return WaitFor(() => hole.IsBursting, 1, "맨홀 터짐");
            yield return 0.4;
            Check(!ThrownSince(mark) && rider.ReactionState == RiderReactionState.Normal, "무적 중 발밑 맨홀이 터져도 날아가지 않음 (실제 맨홀)");
            var source = StandIn("CheckSource", rider.transform.position);
            var forward = Flat(rider.transform.forward);
            bool refused = !rider.TryTrafficCrash(forward * 8f + Vector3.up * 3f, 1f, source) & !rider.TryTrafficRelaunch(forward * 8f, 1f, 0.1f, source)
                & !rider.TryContactCrash(forward * 4f, 1f, source) & !rider.TryAngryPunch(source, forward * 4f, 1f)
                & !rider.TryHazardCrash(source, forward * 4f, 1f) & !rider.TryHazardTumble(source, 1f) & !rider.TryHazardSlip(source, forward, 1f)
                & !rider.TryBeginMonkeyCarry(source, forward, 2f) & !rider.TryBeginDinosaurCarry(source, source.transform, 2f)
                & !rider.TryAttachChicken(source, 2f, 1f);
            yield return 0.2;
            Check(refused && !ThrownSince(mark) && Near(rider.Speed, 22f, 0.01f),
                "무적 중 사고 입구 10개(차·트럭·행인 주먹·사건·수박·미끄럼·원숭이·개·공룡·닭)가 모두 거부, 속도 그대로");
            yield return WaitFor(() => !rider.IsUnstoppable, 6.5, "무적 질주 끝");
            float lasted = Time.time - startedAt;
            Check(Near(lasted, 3f, 0.2f), $"무적 질주 {lasted:0.00}초 뒤 꺼짐");
            ClearStaged();
            yield return Settle();
            mark = riderStates.Count;
            Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
            yield return WaitFor(() => ThrownSince(mark), 1.5, "맨홀에 날아감");
            Check(ThrownSince(mark), "무적이 끝나면 맨홀에 다시 날아감");
        }

        private static IEnumerator AirDeliveryChecks()
        {
            yield return Settle(false);
            if (session.ActiveOrder == null || session.Stage != DeliveryStage.Carrying) yield return TakeOrder();
            var door = session.ActiveOrder.DestinationPoint;
            Vector3 landing = Vector3.zero;
            bool found = false;
            for (int i = 0; i < 16 && !found; i++)
            {
                var direction = Quaternion.AngleAxis(i * 22.5f, Vector3.up) * Flat(door.forward).normalized;
                found = Ground(door.position + direction * 12f, out landing) && Mathf.Abs(landing.y - door.position.y) < 2.5f && OpenZone(landing);
            }
            Check(found, $"배달 집({session.ActiveOrder.CustomerName}) 문에서 12m 떨어진 땅");
            if (!found) yield break;
            GrowthTree.DevApply("airdrop=1");
            Teleport(landing, door.position - landing);
            yield return 0.3;
            int done = session.CompletedCount;
            yield return LaunchUp();
            Check(launched, "라이더를 그 자리에서 위로 날림 (부딪힘 사고)" + launchNote);
            yield return WaitFor(() => rider.ReactionState != RiderReactionState.Airborne, 4, "떨어짐");
            float distance = Flat(rider.transform.position - door.position).magnitude;
            Check(session.CompletedCount == done && session.Stage == DeliveryStage.Carrying,
                $"공중 배달 1(8m): 문에서 {distance:0.0}m에 떨어지면 배달 안 됨 (끝낸 배달 +{session.CompletedCount - done}, 단계 {session.Stage}, 라이더 {rider.ReactionState})");
            yield return Settle(false);
            GrowthTree.DevApply("airdrop=2");
            Teleport(landing, door.position - landing);
            yield return 0.3;
            long stars = session.Progress.Stars;
            var stateAtDelivery = RiderReactionState.Normal;
            Action onChange = () => { if (session.CompletedCount > done) stateAtDelivery = rider.ReactionState; };
            session.Changed += onChange;
            try
            {
                yield return LaunchUp();
                yield return WaitFor(() => session.CompletedCount > done, 4, "공중 배달");
            }
            finally { session.Changed -= onChange; }
            var result = session.LastResult;
            int expected = (result.WasLate ? 1 : 2) + 1;
            Check(session.AirDeliveries == 1 && result.Stars == expected && session.Progress.Stars == stars + expected && stateAtDelivery != RiderReactionState.Normal,
                $"공중 배달 2(15m): 문에서 {distance:0.0}m에 떨어지는 순간({stateAtDelivery}) 배달, 별 {(result.WasLate ? "지각 1" : "정시 2")}+1 = {result.Stars}");
        }

        // A crash straight up where the rider stands. A crash just after another (the traffic-hit cooldown) or while the
        // rider cannot move is refused, so it is tried each frame for up to two seconds.
        private static bool launched;
        private static string launchNote = "";
        private static IEnumerator LaunchUp()
        {
            launched = false;
            double until = Now + 2.0;
            int tries = 0;
            while (Now < until)
            {
                tries++;
                if (rider.TryContactCrash(Vector3.up * 9f, 0.6f)) { launched = true; break; }
                yield return null;
            }
            launchNote = tries > 1 ? $" ({tries}번째 프레임에 받아들여짐)" : "";
            if (!launched) launchNote = $" [움직임 {session.CanMove}, 회복 중 {rider.IsRecovering}, 상태 {rider.ReactionState}]";
            if (launched) yield return null;
        }

        private static IEnumerator BulldozerChecks()
        {
            GrowthTree.DevApply(BulldozerBuild);
            yield return Settle();
            yield return null;
            Check(rider.SkillCharges(GrowthNode.Bulldozer) == 0 && rider.SkillMaxCharges(GrowthNode.Bulldozer) == 1,
                "불도저: 찍기 전에 받은 음식으로는 충전되지 않음 (0/1)");
            yield return TakeOrder();
            yield return null;
            Check(rider.SkillCharges(GrowthNode.Bulldozer) == 1, "새 콜의 음식을 받으면 불도저 충전");
            yield return Settle();
            Tap(Key.Digit2);
            yield return WaitFor(() => rider.IsBulldozing, 1, "2로 불도저 켜기");
            float startedAt = Time.time;
            Check(rider.IsBulldozing && Near(rider.Speed, 22f * 1.5f, 0.01f), $"2 → 불도저: 최고 속도 22 → {rider.Speed:0.0} m/s (×1.5)");
            var person = NearestWalker(rider.transform.position);
            if (person != null)
            {
                var side = Vector3.Cross(Vector3.up, Flat(person.transform.forward)).normalized;
                Ground(person.transform.position + side * 0.75f, out var beside);
                Teleport(beside, -side);
                yield return WaitFor(() => person.IsFlying, 1, "행인 날림", soft: true);
            }
            Check(person != null && person.IsFlying, "불도저에 닿은 행인이 날아감 (실제 행인)");
            TrafficCar thrownCar = null;
            foreach (var car in LiveCars())
            {
                if (!OpenZone(car.transform.position)) continue;
                var at = car.transform.position + car.transform.right * 1.4f;
                Ground(at, out at);
                Teleport(at, car.transform.forward);
                yield return WaitFor(() => car.IsWrecked, 0.6, "차 날림", soft: true);
                if (car.IsWrecked) { thrownCar = car; break; }
            }
            Check(thrownCar != null && rider.ReactionState == RiderReactionState.Normal, "불도저에 닿은 차가 날아가 뒤집힘, 라이더는 그대로 (실제 차)");
            Teleport(spotFeet, spotForward);
            yield return 0.2;
            int mark = riderStates.Count;
            var hole = Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
            yield return WaitFor(() => hole.IsBursting, 1, "맨홀 터짐");
            yield return 0.3;
            Check(!ThrownSince(mark), "불도저 중에도 맨홀에 날아가지 않음");
            yield return WaitFor(() => !rider.IsBulldozing, 6.5, "불도저 끝");
            Check(Near(Time.time - startedAt, 4f, 0.2f) && Near(rider.Speed, 22f, 0.01f), $"불도저 {Time.time - startedAt:0.00}초 뒤 꺼짐(기대 4초), 속도 22로 돌아옴");
        }

        private static IEnumerator BreakFreeChecks()
        {
            GrowthTree.DevApply("escape=1");
            yield return Settle();
            yield return StageCarrier("Monkey.prefab", 4f, 4);
            int frees = rider.BreakFrees, mark = riderStates.Count;
            yield return null;
            Check(dayHud.IsBreakFreeShown && dayHud.BreakFreeText.Contains("0/5"), "잡히면 화면 아래 「" + dayHud.BreakFreeText + "」");
            yield return Capture("breakfree_monkey.png");
            Check(shotSaved, "원숭이에게 잡힌 화면 캡처(팀 연타 안내와 빠른 탈출 안내가 겹치는지): " + shotPath);
            int shoutMark = callouts.Count;
            for (int i = 0; i < 3; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; yield return null; }
            Check(rider.IsMonkeyCarried && rider.BreakFreeCount == 3 && dayHud.BreakFreeText.Contains("3/5"), "A/D 3번: 아직 잡힘, 「" + dayHud.BreakFreeText + "」");
            for (int i = 0; i < 2; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; yield return null; }
            yield return WaitFor(() => !rider.IsCarried, 0.5, "빠져나옴");
            yield return 1.0;
            Check(rider.BreakFrees == frees + 1 && !ThrownSince(mark) && !rider.IsCarried && SawCallout(shoutMark, "뿌리침!"),
                $"A/D 5번째에 원숭이에게서 빠져나옴, 던져지지 않음, 「{CalloutsSince(shoutMark)}」 (실제 원숭이)");

            yield return Settle();
            ClearStaged();
            yield return StageCarrier("Dog.prefab", 7f, 6);
            frees = rider.BreakFrees;
            mark = riderStates.Count;
            for (int i = 0; i < 5 && rider.IsCarried; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; }
            yield return WaitFor(() => !rider.IsCarried, 0.5, "빠져나옴", soft: true);
            yield return 0.6;
            Check(rider.BreakFrees == frees + 1 && !ThrownSince(mark), "A/D 5번 연타로 개에게서 빠져나옴, 던져지지 않음 (실제 개, 끌려가는 1초 안)");

            yield return Settle();
            ClearStaged();
            var standIn = StandIn("CheckDinosaur", rider.transform.position);
            var mouth = StandIn("CheckDinosaurMouth", rider.transform.position + Vector3.up * 3f + Flat(spotForward) * 1.5f);
            mouth.transform.rotation = Quaternion.LookRotation(-spotForward);
            bool grabbed = rider.TryBeginDinosaurCarry(standIn, mouth.transform, 3f);
            yield return 0.2;
            frees = rider.BreakFrees;
            for (int i = 0; i < 5; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; yield return null; }
            yield return WaitFor(() => !rider.IsDinosaurCarried, 0.5, "빠져나옴", soft: true);
            Check(grabbed && rider.BreakFrees == frees + 1 && !rider.IsDinosaurCarried && !rider.GetComponent<Rigidbody>().isKinematic,
                "공룡: A/D 5번에 입에서 빠져나옴 (공룡은 화면 밖 도로 경로를 찾아 달려와야 해서 옆에 놓을 수 없음 → 공룡이 부르는 TryBeginDinosaurCarry에 대역 입으로 확인)");

            // UFO: the same stand-in route (TryBeginUfoCarry is what UfoHazard calls).
            yield return Settle();
            var ufo = StandIn("CheckUfo", rider.transform.position + Vector3.up * 6f);
            bool lifted = rider.TryBeginUfoCarry(ufo, 3f);
            yield return 0.2;
            frees = rider.BreakFrees;
            for (int i = 0; i < 5; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; yield return null; }
            yield return WaitFor(() => !rider.IsUfoCarried, 0.5, "빠져나옴", soft: true);
            Check(lifted && rider.BreakFrees == frees + 1 && !rider.IsUfoCarried && !rider.GetComponent<Rigidbody>().isKinematic,
                "UFO: A/D 5번에 빛줄기에서 빠져나옴 (TryBeginUfoCarry에 대역으로 확인)");

            // Chickens: below rank 3 each Space press takes the team's 0.25 s off the clinging time; rank 3 shakes them
            // off at the first press.
            yield return Settle();
            var hen = StandIn("CheckChicken", rider.transform.position);
            var untilField = typeof(RiderMotor).GetField("chickenAttachedUntil", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            bool clung = rider.TryAttachChicken(hen, 6f, 1f);
            float before = (float)untilField.GetValue(rider);
            for (int i = 0; i < 2; i++) { Tap(Key.Space); yield return null; yield return null; }
            float cut = before - (float)untilField.GetValue(rider);
            Check(clung && cut > 0.45f && cut < 0.55f && rider.IsChickenClinging, $"빠른 탈출 1의 닭: Space 2번에 {cut:0.00}초 줄어듦 (팀 0.25초 × 2번 그대로)");
            rider.EndChickenAttachment(hen);

            GrowthTree.DevApply("escape=3");
            yield return Settle();
            Check(rider.BreakFreeNeeded == 3, $"빠른 탈출 3: 잡혔을 때 A/D {rider.BreakFreeNeeded}번");
            hen = StandIn("CheckChicken3", rider.transform.position);
            clung = rider.TryAttachChicken(hen, 6f, 1f);
            Tap(Key.Space);
            yield return null;
            yield return null;
            Check(clung && !rider.IsChickenClinging, "빠른 탈출 3의 닭: Space 한 번에 떨어짐");
            rider.EndChickenAttachment(hen);
            yield return Settle(false);
        }

        // A monkey or dog put in front of the rider until one actually grabs (an animal can miss or lose sight).
        private static IEnumerator StageCarrier(string prefabName, float ahead, float seconds)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (attempt > 1) { ClearStaged(); yield return Settle(); Log($"{prefabName} 다시 놓음 ({attempt}번째)"); }
                if (prefabName.StartsWith("Dog")) Spawn<DogHazard>(prefabName, GroundAhead(ahead), Quaternion.LookRotation(-spotForward));
                else Spawn<MonkeyHazard>(prefabName, GroundAhead(ahead), Quaternion.LookRotation(-spotForward));
                yield return WaitFor(() => rider.IsMonkeyCarried, seconds, prefabName + "에게 잡힘", soft: true);
                if (rider.IsMonkeyCarried) yield break;
            }
            throw new Exception(prefabName + "가 세 번 놓아도 잡지 않음");
        }

        private static Vector3 GroundAhead(float meters)
        {
            Ground(spotFeet + Flat(spotForward).normalized * meters, out var point);
            return point;
        }

        private static IEnumerator RedirectChecks()
        {
            GrowthTree.DevApply("air=3,redirect=3");
            yield return HeldThrow("Monkey.prefab", 4f, 4, Key.D);
            var flight = Flat(rider.Velocity);
            ReleaseKeys();
            CheckThrow("방향 꺾기 3(60°): 원숭이", 60f, flight, true);

            GrowthTree.DevApply("air=3,redirect=1");
            yield return HeldThrow("Dog.prefab", 7f, 6, Key.A);
            ReleaseKeys();
            CheckThrow("방향 꺾기 1(20°): 개", 20f, Vector3.zero, false);
            yield return null;
            yield return null;
            var given = new Vector3(3f, 6f, 9f);
            Check(rider.HeldSteerDirection.sqrMagnitude < 0.01f && (rider.AimThrow(given) - given).sqrMagnitude < 1e-6f, "방향키를 안 누르면 던지는 방향 그대로");
        }

        // Grabbed by a real monkey or dog with a movement key held until it throws; if something else knocks the rider
        // down first (a car, while the monkey wanders with the rider), the animal is put down again.
        private static IEnumerator HeldThrow(string prefabName, float ahead, float grabSeconds, Key key)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                ClearStaged();
                yield return Settle();
                yield return StageCarrier(prefabName, ahead, grabSeconds);
                int throws = rider.ThrowsAimed;
                Hold(key);
                yield return WaitFor(() => rider.ThrowsAimed > throws || rider.ReactionState != RiderReactionState.Normal, 6, prefabName + "가 던짐");
                yield return null;
                if (rider.ThrowsAimed > throws) yield break;
                ReleaseKeys();
                Log($"{prefabName}: 던지기 전에 다른 것에 넘어짐, 다시 ({attempt}번째)");
            }
            throw new Exception(prefabName + "가 세 번 모두 던지기 전에 끊김");
        }

        private static void CheckThrow(string what, float limit, Vector3 flight, bool checkFlight)
        {
            var given = Flat(rider.LastThrowGiven);
            var aimed = Flat(rider.LastThrowAimed);
            var steer = Flat(rider.LastThrowSteer);
            float before = Vector3.Angle(given, steer), after = Vector3.Angle(aimed, steer), turned = Vector3.Angle(given, aimed);
            float off = checkFlight ? Vector3.Angle(flight, aimed) : 0f;
            Check(steer.sqrMagnitude > 0.5f && Near(turned, Mathf.Min(limit, before), 0.5f) && Near(after, Mathf.Max(0f, before - limit), 0.5f)
                && Near(aimed.magnitude, given.magnitude, 0.01f) && off < 12f,
                $"{what}가 방향키와 {before:0}° 다른 쪽으로 던지려던 것을 {turned:0}° 틀어 던져짐(남은 차이 {after:0}°)"
                + (checkFlight ? $", 실제 날아간 방향 차이 {off:0}°" : ""));
        }

        private static IEnumerator HumanBowlingChecks()
        {
            yield return Settle();
            GrowthTree.DevApply("");
            var person = NearestWalker(spotFeet);
            var hole = PunchIntoManhole(person);
            yield return null;
            Log($"대조 주먹: 날아감 {person.IsFlying}, 연결 {person.ChainLinksLeft}");
            yield return 1.2;
            Check(hole != null && hole.ChainBursts == 0, "인간 볼링 없음(대조): 주먹으로 날린 행인이 맨홀에 닿아도 그대로");

            GrowthTree.DevApply("bowling=1");
            person = NearestWalker(spotFeet, person);
            hole = PunchIntoManhole(person);
            float nearest = float.PositiveInfinity;
            var walker = person;
            var manhole = hole;
            yield return null;
            Log($"인간 볼링 1 주먹: 날아감 {person.IsFlying}, 연결 {person.ChainLinksLeft}, 비행 속도 {person.FlightVelocity.magnitude:0.0}");
            yield return WaitFor(() =>
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(walker.GetComponent<Rigidbody>().position, manhole.transform.position));
                return manhole.ChainBursts > 0;
            }, 1.5, "맨홀 터짐", soft: true);
            if (hole.ChainBursts == 0) Log($"맨홀 안 터짐: 행인과 맨홀 가장 가까운 거리 {nearest:0.00}m, 행인 연결 {person.ChainLinksLeft}, 날아감 {person.IsFlying}");
            yield return null;
            Check(hole.ChainBursts == 1 && person.FlightVelocity.y > 2f && person.ChainLinksLeft == 0,
                $"인간 볼링 1: 날린 행인이 맨홀에 닿자 맨홀이 터져 행인을 다시 띄움(위로 {person.FlightVelocity.y:0.0} m/s), 더 이어지지 않음 (실제 행인·맨홀)");

            GrowthTree.DevApply("bowling=2");
            // A real walker on a real street can spend a link on something else (another walker, a car) before the
            // manhole (12/10: "남은 연결 0" now and then). Such a try is staged again, up to three times.
            int left = -1;
            for (int attempt = 1; attempt <= 3 && left != 1; attempt++)
            {
                if (attempt > 1) { yield return Settle(); Log($"인간 볼링 2 다시 놓음 ({attempt}번째, 앞 시도 남은 연결 {left})"); }
                person = NearestWalker(spotFeet, person);
                hole = PunchIntoManhole(person);
                yield return WaitFor(() => hole.ChainBursts > 0, 1.5, "첫 맨홀 터짐", soft: attempt < 3);
                yield return null;
                left = hole.ChainBursts > 0 ? person.ChainLinksLeft : -1;
            }
            var flier = person.GetComponent<Rigidbody>();
            float floorY = hole.transform.position.y;
            // Put the next manhole right under the falling walker just before it lands: the thrown ragdoll's limbs drag
            // and tumble, so a landing guessed from the throw speed missed by a metre or more.
            yield return WaitFor(() => person.FlightVelocity.y < -0.5f && flier.position.y - floorY < 1.2f || !person.IsFlying, 3, "행인이 내려옴");
            var velocity = person.FlightVelocity;
            Ground(flier.position + Flat(velocity) * Time.fixedDeltaTime, out var landing);
            Log($"두 번째 맨홀: 첫 맨홀에서 {Flat(landing - hole.transform.position).magnitude:0.0}m, 행인 높이 {flier.position.y - floorY:0.00}m");
            var second = Spawn<GroundContactHazard>("Manhole.prefab", landing, Quaternion.LookRotation(Flat(velocity).sqrMagnitude > 0.01f ? Flat(velocity) : spotForward));
            Physics.SyncTransforms();
            // Keep the manhole under the tumbling walker until they touch (12/10: a single guess still missed now and
            // then, so the check failed on placement, not on the chain). What is checked is the chain on contact.
            for (float waited = 0f; waited < 3f && second.ChainBursts == 0 && person.IsFlying; waited += Time.deltaTime)
            {
                Ground(flier.position + Flat(person.FlightVelocity) * Time.fixedDeltaTime, out var under);
                second.transform.position = under;
                Physics.SyncTransforms();
                yield return null;
            }
            yield return WaitFor(() => second.ChainBursts > 0, 1, "두 번째 맨홀 터짐", soft: true);
            Check(left == 1 && second.ChainBursts == 1,
                $"인간 볼링 2: 터진 맨홀이 띄운 행인이 이어서 떨어진 자리의 맨홀도 터뜨림 (첫 맨홀 뒤 남은 연결 {left}, 두 번째 맨홀 {(second.ChainBursts > 0 ? "터짐" : "안 터짐")})");

            // A car: the walker is thrown at a moving car's bonnet.
            TrafficCar target = null;
            person = NearestWalker(spotFeet, person);
            foreach (var car in LiveCars())
            {
                if (person == null) break;
                var start = car.transform.position;
                yield return 0.15;
                if (car == null || car.IsWrecked || Flat(car.transform.position - start).magnitude < 0.5f) continue;
                var ahead = Flat(car.transform.forward).normalized;
                Ground(car.transform.position + ahead * 4.5f, out var front);
                var body = person.GetComponent<Rigidbody>();
                body.position = front;
                person.transform.position = front;
                person.ReceivePunch(-ahead);
                target = car;
                yield return WaitFor(() => car.IsWrecked, 1.5, "차 날아감", soft: true);
                break;
            }
            Check(target != null && target.IsWrecked && target.ChainLinksLeft == 1,
                $"인간 볼링 2: 날린 행인이 달려오는 차에 부딪히자 차가 날아감, 차가 연결 1개를 더 가짐 ({(target != null ? target.ChainLinksLeft.ToString() : "-")}) (실제 차·행인)");
        }

        // The walker is punched (the call the rider's punch makes) along its walk, at a real manhole 1.7 m ahead.
        private static GroundContactHazard PunchIntoManhole(TrafficPedestrian person)
        {
            if (person == null) throw new Exception("걷는 행인이 없음");
            var along = Flat(person.transform.forward).normalized;
            Ground(person.transform.position + along * 1.7f, out var spot);
            var hole = Spawn<GroundContactHazard>("Manhole.prefab", spot, Quaternion.LookRotation(along));
            Ground(person.transform.position - along * 1.3f, out var riderAt);
            Teleport(riderAt, along);
            bool punched = person.ReceivePunch(along);
            Log($"행인 주먹: {punched}, 맨홀까지 {Flat(hole.transform.position - person.transform.position).magnitude:0.0}m, 높이 차 {hole.transform.position.y - person.transform.position.y:0.00}m");
            return hole;
        }

        // This run rides tier 3: the scooter model (RiderVehicleVisual; the inline skates are tier 1's).
        private static IEnumerator VehicleShot()
        {
            yield return Settle();
            Hold(Key.W);
            yield return 0.8;
            yield return Capture("vehicle_rider.png");
            ReleaseKeys();
            var shown = rider.GetComponentInChildren<RiderVehicleVisual>(true);
            Check(shotSaved && rider.VehicleTier == 3 && shown != null && shown.Shown == RiderVehicleVisual.Scooter && !rider.HasInline,
                $"달리는 라이더 캡처(탈것 {rider.VehicleTier}단계 {rider.VehicleName}, 보이는 탈것 {(shown != null ? shown.Shown : -1)}): {shotPath}");
        }

        private static IEnumerator TreeWindowShot()
        {
            yield return Settle(false);
            if (session.ActiveOrder != null && session.Stage == DeliveryStage.Carrying)
                session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
            yield return EnsurePhone();
            yield return GiantAtDayEnd();
            keepDayOpen = false;
            Check(session.DevCloseDayNow(), "6일차를 끝냄 (거대화한 채, 특성 창 캡처)");
            yield return null;
            yield return null;
            Check(Click("BuyInline"), "정산 영수증 → 「특성 트리 · 탈것」 클릭");
            yield return WaitFor(() => dayHud.IsGrowthWindowOpen, 3, "특성 창");
            CheckGiantAfterDayEnd();
            GrowthTree.DevApply(JetBuild);
            yield return null;
            var node = GameObject.Find("GrowthNode_" + GrowthNode.AirDelivery);
            ExecuteEvents.Execute(node, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
            yield return null;
            yield return null;
            var detail = GameObject.Find("GrowthTreeWindow").transform.Find("PreparationBody/GrowthTraitPage/TraitDetail/Effects/Description")?.GetComponent<TMPro.TMP_Text>();
            yield return Capture("growth_tree_window.png");
            Check(shotSaved && detail != null && StripTags(detail.text).Contains("15m"), $"특성 창 캡처(스킬 셋 빌드 {GrowthTree.SpentPoints(session.Progress)}포인트, 공중 배달에 마우스): {shotPath}");
            var card = GameObject.Find("GrowthTreeWindow").transform.parent.Find("Card");
            var cover = card != null ? card.GetComponent<CanvasGroup>() : null;
            Check(cover != null && cover.alpha == 0f && !cover.blocksRaycasts, "특성 창이 열린 동안 뒤의 정산 카드는 숨김(양옆으로 안 비침)");
            Check(Click("GrowthBackToSettlement") && !dayHud.IsGrowthWindowOpen && cover != null && cover.alpha == 1f && cover.blocksRaycasts,
                "「정산 보기」 클릭 → 특성 창 닫힘, 정산 카드 다시 보임");
        }
    }
}
