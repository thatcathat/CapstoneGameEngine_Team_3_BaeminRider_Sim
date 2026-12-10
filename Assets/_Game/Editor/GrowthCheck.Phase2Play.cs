using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DeliveryRider.Editor
{
    // Phase 2 Play, on day 6 (motorbike 22 m/s) after the phase 1 checks: each ★ is used with Q from a virtual keyboard
    // and each ◆ is tried against the real hazard prefab put next to the rider; what cannot be staged is checked at
    // the call the hazard makes, with the reason in the line. Sections run one after another; a failed wait fails its
    // section only. Test staging: the hazard planner's own hazards are switched off, the day clock is held open, the
    // phone and food drop chances are 0 (the 폰 꽉 쥐기·뚜껑 꽉 ranks keep theirs, so a dropped phone or bag is picked up
    // again), and the traffic cars are switched off for the running crew, the next-to-last section.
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
            ("근육맨 속도·근육맨 발판", MuscleStepChecks),
            ("★ 무적 질주", UnstoppableChecks),
            ("◆ 공중 배달", AirDeliveryChecks),
            ("★ 불도저", BulldozerChecks),
            ("★ 제트팩", JetpackChecks),
            ("◆ 뿌리치기", BreakFreeChecks),
            ("◆ 역이용", ReversalChecks),
            ("◆ 연쇄 펀치", ChainPunchChecks),
            ("차 받아치기", CarCounterChecks),
            ("먼저 치기: 개·원숭이·닭", FistKnockChecks),
            ("러닝크루 발판", RunningCrewStep),
            ("탈것 모습 캡처", VehicleShot),
            ("특성 창 캡처", TreeWindowShot),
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
            Log("2단계 Play 확인 시작");
        }

        private static void PhaseTwoTick()
        {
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

        private static IEnumerator MuscleStepChecks()
        {
            GrowthTree.DevApply("");
            yield return Settle();
            yield return StageMuscleman();
            var man = stagedMan;
            Check(Near(man.RushSpeed, 30f, 0.01f) && rider.VehicleTier == 3 && Near(rider.Speed, 22f, 0.01f),
                $"근육맨 돌진 속도: {rider.VehicleName} {rider.Speed:0.#} m/s 타는 중에도 {man.RushSpeed:0.#} m/s (= 뚜벅이 {rider.BaseSpeed:0.#} × 2.5, 고치기 전이면 {rider.Speed * 2.5f:0.#})");
            int mark = riderStates.Count;
            yield return WaitFor(() => rider.ReactionState != RiderReactionState.Normal, 2, "근육맨에게 밀림");
            Check(ThrownSince(mark) && rider.MuscleSteps == 0, "발판 없음(대조): 근육맨이 밀치면 날아감");

            GrowthTree.DevApply("use:step=1");
            float lift = jumpLift() * Mathf.Sqrt(2f), stepSpeed = 0f;
            Action<UnityEngine.Object> onStep = _ => stepSpeed = rider.Velocity.y;
            rider.MuscleStepped += onStep;
            try
            {
                yield return Settle();
                ClearStaged();
                yield return StageMuscleman();
                man = stagedMan;
                int steps = rider.MuscleSteps;
                float ground = rider.transform.position.y, peak = ground;
                mark = riderStates.Count;
                yield return WaitFor(() => Flat(man.RunnerPosition - rider.transform.position).magnitude <= 6.5f || rider.ReactionState != RiderReactionState.Normal, 1.5, "근육맨이 다가옴");
                Tap(Key.Space);
                yield return WaitFor(() => rider.MuscleSteps > steps || rider.ReactionState != RiderReactionState.Normal, 1.5, "밟기");
                double until = Now + 1.4;
                while (Now < until) { peak = Mathf.Max(peak, rider.transform.position.y); yield return null; }
                float height = peak - ground, ratio = height / Mathf.Max(0.01f, rider.JumpHeight);
                Check(rider.MuscleSteps == steps + 1 && !ThrownSince(mark) && Near(stepSpeed, lift, 0.05f) && ratio >= 1.95f,
                    $"근육맨 발판(직전): 닿기 직전 Space → 안 밀리고 밟음, 뛰는 속도 {stepSpeed:0.00} = 점프 {jumpLift():0.00}×√2, 높이 {height:0.00}m = 일반 점프 {rider.JumpHeight:0.00}m의 {ratio:0.0}배");

                yield return Settle();
                ClearStaged();
                yield return StageMuscleman();
                man = stagedMan;
                steps = rider.MuscleSteps;
                mark = riderStates.Count;
                yield return WaitFor(() => rider.HasPendingShove || rider.ReactionState != RiderReactionState.Normal, 1.5, "근육맨이 닿음");
                bool held = rider.HasPendingShove;
                Tap(Key.Space);
                yield return WaitFor(() => rider.MuscleSteps > steps || rider.ReactionState != RiderReactionState.Normal, 1.0, "닿은 뒤 밟기");
                yield return 0.4;
                Check(held && rider.MuscleSteps == steps + 1 && !ThrownSince(mark),
                    "근육맨 발판(직후): 닿은 뒤 0.25초 안에 Space → 밀치기 대신 밟고 뛰어오름");
            }
            finally { rider.MuscleStepped -= onStep; }
        }

        private static float jumpLift() => Serialized(rider, "jumpSpeed");

        // The crew needs a main road lane in front of the rider; if none takes it, the call the crew makes is used. The
        // rider stands in the road, so the traffic cars are switched off first (the last section that needs them is done).
        private static IEnumerator RunningCrewStep()
        {
            GrowthTree.DevApply("use:step=1");
            foreach (var car in UnityEngine.Object.FindObjectsByType<TrafficCar>(FindObjectsSortMode.None)) car.gameObject.SetActive(false);
            yield return Settle();
            var traffic = UnityEngine.Object.FindFirstObjectByType<TrafficNetwork>();
            Vector3 feet = Vector3.zero, along = Vector3.zero;
            float best = float.PositiveInfinity;
            for (int p = 0; traffic != null && p < traffic.PathCount; p++)
            {
                var lane = traffic.Path(p);
                if (lane.IsConnector || !traffic.IsPathOpen(p) || lane.length < 40f) continue;
                for (float d = 22f; d < lane.length - 6f; d += 8f)
                {
                    traffic.Sample(p, d, out var at, out var ahead);
                    float distance = (at - spotFeet).sqrMagnitude;
                    if (distance < best && OpenZone(at) && OnMainRoad(at)) { best = distance; feet = at; along = ahead; }
                }
            }
            RunningCrewHazard crew = null;
            if (best < float.PositiveInfinity)
            {
                Teleport(feet, -along);
                yield return 0.3;
                crew = Spawn<RunningCrewHazard>("RunningCrew.prefab", RiderFeet, Quaternion.LookRotation(-along));
                yield return WaitFor(() => crew.IsRunning, 2.5, "러닝크루 출발", soft: true);
                if (!crew.IsRunning)
                {
                    var box = crew.GetComponent<BoxCollider>();
                    var shape = rider.GetComponent<CapsuleCollider>();
                    bool touching = Physics.ComputePenetration(box, crew.transform.position, crew.transform.rotation, shape, shape.transform.position, shape.transform.rotation, out _, out _);
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    Log($"러닝크루 진단: 켜짐 {crew.enabled}, 닿음 {touching}, spent {typeof(RunningCrewHazard).GetField("spent", flags).GetValue(crew)}, "
                        + $"라이더 앞·차선 {Vector3.Dot(Flat(rider.transform.forward).normalized, along):0.00}, 차도 위 {OnMainRoad(rider.transform.position)}, 라이더 상태 {rider.ReactionState}, 거리 {Vector3.Distance(rider.transform.position, feet):0.0}m, "
                        + $"상자 {box.bounds.center}/{box.bounds.size} 켜짐 {box.enabled} 활성 {crew.gameObject.activeInHierarchy}, 라이더 몸 {shape.bounds.center}, 크루 {crew.transform.position}");

                }
            }
            int steps = rider.MuscleSteps, mark = riderStates.Count;
            if (crew != null && crew.IsRunning)
            {
                yield return WaitFor(() => rider.StepWindowOpen || rider.ReactionState != RiderReactionState.Normal, 3, "러닝크루가 밂");
                Tap(Key.Space);
                yield return WaitFor(() => rider.MuscleSteps > steps, 1, "러닝크루 밟기");
                Check(rider.MuscleSteps == steps + 1 && !ThrownSince(mark), "러닝크루 발판: 밀리는 순간 Space → 밟고 뛰어오름 (실제 러닝크루)");
            }
            else
            {
                yield return Settle();
                if (crew == null) crew = Spawn<RunningCrewHazard>("RunningCrew.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
                Tap(Key.Space);
                yield return null;
                yield return null;
                bool stepped = rider.TryMuscleStep(crew);
                Check(stepped && rider.MuscleSteps == steps + 1,
                    "러닝크루 발판(값 수준): 러닝크루가 출발할 차도 자리를 못 찾아, 러닝크루가 밀 때 부르는 TryMuscleStep으로 확인 → 직전 Space면 밟음");
            }
        }

        private static bool OnMainRoad(Vector3 point)
        {
            foreach (var road in roads.Roads)
                if (road != null && road.Kind == RoadKind.Main && road.DistanceToCentre(point) < road.HalfWidth) return true;
            return false;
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
            GrowthTree.DevApply(FallStar);
            yield return Settle();
            yield return 0.1;
            Check(rider.Star == GrowthNode.Unstoppable && !rider.StarCharged && dayHud.IsSkillCardShown && dayHud.SkillCardText.Contains("음식을 받으면 충전"),
                "무적 질주: 충전 전 오른쪽 아래 Q 카드 「" + dayHud.SkillCardText + "」");
            Tap(Key.Q);
            yield return 0.3;
            Check(!rider.IsStarActive, "충전 전에는 Q를 눌러도 안 켜짐");
            yield return TakeOrder();
            yield return null;
            Check(rider.StarCharged && dayHud.SkillCardText.Contains("준비됨"), "콜의 음식을 처음 받으면 1번 충전 → Q 카드 「" + dayHud.SkillCardText + "」");
            yield return Settle();
            Tap(Key.Q);
            yield return WaitFor(() => rider.IsStarActive, 1, "Q로 무적 질주 켜기");
            float startedAt = Time.time;
            Check(rider.IsUnstoppable && !rider.StarCharged && Near(rider.StarSecondsLeft, 3f, 0.3f) && Near(rider.Speed, 22f, 0.01f),
                $"Q(가상 키보드) → 무적 질주 {rider.StarSecondsLeft:0.0}초, 충전 사라짐(쌓이지 않음), 속도 그대로 {rider.Speed:0.#} m/s");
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
            yield return WaitFor(() => !rider.IsStarActive, 6.5, "무적 질주 끝");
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
            GrowthTree.DevApply("use:airdrop=1");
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
            GrowthTree.DevApply("use:airdrop=2");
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
            GrowthTree.DevApply(FightAll);
            yield return Settle();
            yield return null;
            Check(rider.Star == GrowthNode.Bulldozer && !rider.StarCharged, "불도저: 고른 ★를 바꾸면 충전 없이 새로 시작");
            yield return TakeOrder();
            yield return null;
            Check(rider.StarCharged, "새 콜의 음식을 받으면 불도저 충전");
            yield return Settle();
            Tap(Key.Q);
            yield return WaitFor(() => rider.IsStarActive, 1, "Q로 불도저 켜기");
            float startedAt = Time.time;
            Check(rider.IsBulldozing && Near(rider.Speed, 22f * 1.3f, 0.01f), $"Q → 불도저: 최고 속도 22 → {rider.Speed:0.0} m/s (×1.3)");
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
            yield return WaitFor(() => !rider.IsStarActive, 6.5, "불도저 끝");
            Check(Near(Time.time - startedAt, 3f, 0.2f) && Near(rider.Speed, 22f, 0.01f), $"불도저 {Time.time - startedAt:0.00}초 뒤 꺼짐, 속도 22로 돌아옴");
        }

        private static IEnumerator JetpackChecks()
        {
            yield return Settle();
            GrowthTree.DevApply(UseAll);
            yield return null;
            yield return null;
            Check(rider.Star == GrowthNode.Jetpack && Near(rider.JetFuelCells, 1f, 0.001f) && dayHud.SkillCardText.Contains("1.0/3칸"),
                "제트팩: 하루 시작(★를 고른 때) 연료 1칸, Q 카드 「" + dayHud.SkillCardText + "」");
            float y0 = rider.transform.position.y, fuel0 = rider.JetFuelCells, t0 = Time.time;
            Hold(Key.Q);
            bool jetted = false;
            double until = Now + 0.6;
            while (Now < until) { jetted |= rider.IsJetting; yield return null; }
            float held = Time.time - t0, rise = rider.transform.position.y - y0, used = (fuel0 - rider.JetFuelCells) * 1.5f;
            Check(jetted && rise > 1f && Near(used, held, 0.1f),
                $"Q를 누르는 동안 위로 {rise:0.0}m 날아감, 연료 {used:0.00}초 씀(누른 {held:0.00}초)"
                + (jetted ? "" : $" [Q {rider.StarKeyHeld}, 상태 {rider.ReactionState}, 움직임 {session.CanMove}, 잡힘 {rider.IsCarried}, 지도 {session.IsMapOpen}]"));
            yield return WaitFor(() => rider.JetFuelCells <= 0f, 3, "연료 다 씀");
            float climbAtEmpty = rider.Velocity.y;
            yield return 0.3;
            Check(!rider.IsJetting && rider.Velocity.y < climbAtEmpty - 1.5f,
                $"연료 1칸(1.5초)이 떨어지면 Q를 눌러도 추진 멈춤 (오르는 속도 {climbAtEmpty:0.0} → {rider.Velocity.y:0.0} m/s)");
            ReleaseKeys();
            yield return Settle();
            Spawn<GroundContactHazard>("Manhole.prefab", RiderFeet, Quaternion.LookRotation(spotForward));
            yield return WaitFor(() => rider.ReactionState == RiderReactionState.Airborne, 1.5, "맨홀에 날아감");
            Check(Near(rider.JetFuelCells, 1f, 0.001f), $"맨홀에 날려지자 연료 +1칸 → {rider.JetFuelCells:0.0}칸 (실제 맨홀)");
            var source = StandIn("CheckPuncher", rider.transform.position);
            var seen = new List<float>();
            for (int i = 0; i < 3; i++)
            {
                yield return 0.45;
                rider.TryAngryPunch(source, Vector3.up * 4f, 0.6f);
                seen.Add(rider.JetFuelCells);
            }
            Check(Near(seen[0], 2f, 0.001f) && Near(seen[1], 3f, 0.001f) && Near(seen[2], 3f, 0.001f),
                $"날려질 때마다 1칸, 3칸에서 멈춤: {string.Join(" → ", seen.ConvertAll(v => v.ToString("0")))}칸");
            ClearStaged();
            yield return Settle();
            Hold(Key.Q);
            yield return 0.6;
            yield return Capture("growth_hud_q.png");
            Check(shotSaved && dayHud.IsSkillCardShown && rider.IsJetting, $"게임 중 HUD 캡처(제트팩 날아가는 중, 연료 {rider.JetFuelCells:0.0}칸): {shotPath}");
            ReleaseKeys();
        }

        private static IEnumerator BreakFreeChecks()
        {
            GrowthTree.DevApply("fight:breakfree=1");
            yield return Settle();
            yield return StageCarrier("Monkey.prefab", 4f, 4);
            int frees = rider.BreakFrees, mark = riderStates.Count;
            yield return null;
            Check(dayHud.IsBreakFreeShown && dayHud.BreakFreeText.Contains("0/5"), "잡히면 화면 아래 「" + dayHud.BreakFreeText + "」");
            yield return Capture("breakfree_monkey.png");
            Check(shotSaved, "원숭이에게 잡힌 화면 캡처(팀 연타 안내와 뿌리치기 안내가 겹치는지): " + shotPath);
            for (int i = 0; i < 3; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; yield return null; }
            Check(rider.IsMonkeyCarried && rider.BreakFreeCount == 3 && dayHud.BreakFreeText.Contains("3/5"), "A/D 3번: 아직 잡힘, 「" + dayHud.BreakFreeText + "」");
            for (int i = 0; i < 2; i++) { Tap(i % 2 == 0 ? Key.A : Key.D); yield return null; yield return null; }
            yield return WaitFor(() => !rider.IsCarried, 0.5, "빠져나옴");
            yield return 1.0;
            Check(rider.BreakFrees == frees + 1 && !ThrownSince(mark) && !rider.IsCarried, "A/D 5번째에 원숭이에게서 빠져나옴, 던져지지 않음 (실제 원숭이)");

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

            // Chickens: each Space press takes ×2 of the team's 0.25 s off the clinging time.
            yield return Settle();
            var hen = StandIn("CheckChicken", rider.transform.position);
            var untilField = typeof(RiderMotor).GetField("chickenAttachedUntil", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            bool clung = rider.TryAttachChicken(hen, 6f, 1f);
            float before = (float)untilField.GetValue(rider);
            for (int i = 0; i < 2; i++) { Tap(Key.Space); yield return null; yield return null; }
            float cut = before - (float)untilField.GetValue(rider);
            Check(clung && cut > 0.95f && cut < 1.05f, $"닭: Space 2번에 {cut:0.00}초 줄어듦 (팀 0.25초 × 2배 × 2번 = 1초)");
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

        private static IEnumerator ReversalChecks()
        {
            GrowthTree.DevApply("use:manhole=2,air=3,boost=1,reverse=2");
            yield return HeldThrow("Monkey.prefab", 4f, 4, Key.D);
            var flight = Flat(rider.Velocity);
            ReleaseKeys();
            CheckThrow("역이용 2(90°): 원숭이", 90f, flight, true);

            GrowthTree.DevApply("use:manhole=2,air=3,boost=1,reverse=1");
            yield return HeldThrow("Dog.prefab", 7f, 6, Key.A);
            ReleaseKeys();
            CheckThrow("역이용 1(45°): 개", 45f, Vector3.zero, false);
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

        private static IEnumerator ChainPunchChecks()
        {
            yield return Settle();
            GrowthTree.DevApply("");
            var person = NearestWalker(spotFeet);
            var hole = PunchIntoManhole(person);
            yield return null;
            Log($"대조 주먹: 날아감 {person.IsFlying}, 연결 {person.ChainLinksLeft}");
            yield return 1.2;
            Check(hole != null && hole.ChainBursts == 0, "연쇄 펀치 없음(대조): 주먹으로 날린 행인이 맨홀에 닿아도 그대로");

            GrowthTree.DevApply("fight:chain=1");
            person = NearestWalker(spotFeet, person);
            hole = PunchIntoManhole(person);
            float nearest = float.PositiveInfinity;
            var walker = person;
            var manhole = hole;
            yield return null;
            Log($"연쇄 1 주먹: 날아감 {person.IsFlying}, 연결 {person.ChainLinksLeft}, 비행 속도 {person.FlightVelocity.magnitude:0.0}");
            yield return WaitFor(() =>
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(walker.GetComponent<Rigidbody>().position, manhole.transform.position));
                return manhole.ChainBursts > 0;
            }, 1.5, "맨홀 터짐", soft: true);
            if (hole.ChainBursts == 0) Log($"맨홀 안 터짐: 행인과 맨홀 가장 가까운 거리 {nearest:0.00}m, 행인 연결 {person.ChainLinksLeft}, 날아감 {person.IsFlying}");
            yield return null;
            Check(hole.ChainBursts == 1 && person.FlightVelocity.y > 2f && person.ChainLinksLeft == 0,
                $"연쇄 펀치 1: 날린 행인이 맨홀에 닿자 맨홀이 터져 행인을 다시 띄움(위로 {person.FlightVelocity.y:0.0} m/s), 더 이어지지 않음 (실제 행인·맨홀)");

            GrowthTree.DevApply("fight:chain=2");
            // A real walker on a real street can spend a link on something else (another walker, a car) before the
            // manhole (12/10: "남은 연결 0" now and then). Such a try is staged again, up to three times.
            int left = -1;
            for (int attempt = 1; attempt <= 3 && left != 1; attempt++)
            {
                if (attempt > 1) { yield return Settle(); Log($"연쇄 펀치 2 다시 놓음 ({attempt}번째, 앞 시도 남은 연결 {left})"); }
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
                $"연쇄 펀치 2: 터진 맨홀이 띄운 행인이 이어서 떨어진 자리의 맨홀도 터뜨림 (첫 맨홀 뒤 남은 연결 {left}, 두 번째 맨홀 {(second.ChainBursts > 0 ? "터짐" : "안 터짐")})");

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
                $"연쇄 펀치 2: 날린 행인이 달려오는 차에 부딪히자 차가 날아감, 차가 연결 1개를 더 가짐 ({(target != null ? target.ChainLinksLeft.ToString() : "-")}) (실제 차·행인)");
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

        // The team's rider model shows its inline skates for any vehicle tier (HasInline); this run rides tier 3.
        private static IEnumerator VehicleShot()
        {
            yield return Settle();
            Hold(Key.W);
            yield return 0.8;
            yield return Capture("vehicle_rider.png");
            ReleaseKeys();
            Check(shotSaved && rider.HasInline && rider.VehicleTier > 0,
                $"달리는 라이더 캡처(탈것 {rider.VehicleTier}단계 {rider.VehicleName}, 인라인 모델 {rider.HasInline}): {shotPath}");
        }

        private static IEnumerator TreeWindowShot()
        {
            yield return Settle(false);
            if (session.ActiveOrder != null && session.Stage == DeliveryStage.Carrying)
                session.ActiveOrder.Recipient.ReceivePunch(Vector3.forward);
            yield return EnsurePhone();
            keepDayOpen = false;
            Check(session.DevCloseDayNow(), "6일차를 끝냄 (특성 창 캡처)");
            yield return WaitFor(() => dayHud.IsGrowthWindowOpen, 3, "특성 창");
            GrowthTree.DevApply(UseAll);
            yield return null;
            var node = GameObject.Find("GrowthNode_" + GrowthNode.AirDelivery);
            ExecuteEvents.Execute(node, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler);
            yield return null;
            yield return null;
            var detail = GameObject.Find("GrowthTreeWindow").transform.Find("Detail").GetComponent<TMPro.TMP_Text>();
            yield return Capture("growth_tree_window.png");
            Check(shotSaved && StripTags(detail.text).Contains("15m"), $"특성 창 캡처(◆·★ 찍힌 이용하기 13포인트, 공중 배달에 마우스): {shotPath}");
            var card = GameObject.Find("GrowthTreeWindow").transform.parent.Find("Card");
            var cover = card != null ? card.GetComponent<CanvasGroup>() : null;
            Check(cover != null && cover.alpha == 0f && !cover.blocksRaycasts, "특성 창이 열린 동안 뒤의 정산 카드는 숨김(양옆으로 안 비침)");
            Check(Click("GrowthBackToSettlement") && !dayHud.IsGrowthWindowOpen && cover != null && cover.alpha == 1f && cover.blocksRaycasts,
                "「정산 보기」 클릭 → 특성 창 닫힘, 정산 카드 다시 보임");
        }
    }
}
