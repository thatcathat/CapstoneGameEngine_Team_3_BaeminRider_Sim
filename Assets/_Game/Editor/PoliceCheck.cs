using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // 경찰 단속 (패러디: 수배 별 + WASTED). Play on the wide Myeongji map, day 1: the crackdown comes once, 10~30 s into the
    // day, two officers and a siren car near the rider with the phone notice; passing by or punching a walker gives no
    // star; a punch or the bulldozer on an officer gives one; three stars send the car ramming; being caught throws the
    // rider at least 1.8 times as far as an ordinary car accident with the grey slow WASTED, then time and stars are back;
    // 무적 질주 ignores the catch; keeping away clears the stars; day 2 brings one crackdown again.
    // Every line starts with [PoliceCheck]. Run with graphics: ucheck3.sh method DeliveryRider.Editor.PoliceCheck.Batch
    // The run saves to its own file, never the player's save.json.
    [InitializeOnLoad]
    public static class PoliceCheck
    {
        private const string RunningKey = "PoliceCheck.Running", PassKey = "PoliceCheck.Passed", FailKey = "PoliceCheck.Failed";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string SettingsPath = "Assets/_Game/Settings/PoliceCrackdownSettings.asset";
        private const string ShotFolder = @"C:\UnityWork\ucheck-logs\shots";
        private const string TestSave = "police_check_save.json", PlayerSave = "save.json";
        // The tree v2 builds GrowthCheck uses (GrowthCheck.Phase2.cs): 무적 질주 is skill 1, 불도저 skill 2.
        private const string UnstoppableBuild = "phone=3,food=3,getup=3,reach=3,landing=2,escape=3,unstoppable=1";
        private const string BulldozerBuild = "phone=3,food=3,getup=3,reach=3,power=3,air=3,landing=2,escape=3,unstoppable=1,unstoppable-long=2,"
            + "unstoppable-2=1,tough=2,bulldozer=1";
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private sealed class Wait { public Func<bool> Done; public double Seconds; public string What; }

        private static int passed, failed;
        private static bool restored, finished;
        private static double due, waitEnds, finishBy;
        private static Wait waiting;
        private static readonly Stack<IEnumerator> routine = new Stack<IEnumerator>();
        private static DeliverySession session;
        private static RiderMotor rider;
        private static PoliceCrackdownEvent police;
        private static float flight;

        static PoliceCheck()
        {
            if (SessionState.GetBool(RunningKey, false)) EditorApplication.update += Tick;
        }

        public static void Batch()
        {
            passed = failed = 0;
            try { LogicChecks(); }
            catch (Exception error) { Check(false, "논리 확인 중 예외: " + error); }
            Log($"논리 확인 끝: 통과 {passed}, 실패 {failed}");
            SessionState.SetInt(PassKey, passed);
            SessionState.SetInt(FailKey, failed);
            SessionState.SetBool(RunningKey, true);
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }

        private static void LogicChecks()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PoliceCrackdownSettings>(SettingsPath);
            Check(settings != null && settings.UnlockDay == 1 && settings.OfficerCount == 2 && settings.ReportChance > 0f && settings.ReportStars == 1
                && settings.CheckpointChance == 0f && settings.ReportDistance.y < settings.EscapeRadius,
                $"설정: 1일차부터, 행인·차를 때리면 {settings?.ReportChance * 100f:0}% 확률로 ★{settings?.ReportStars} 출동, 매일 검문소 확률 {settings?.CheckpointChance}, "
                + $"경찰 {settings?.OfficerCount}명, 도착 거리 {settings?.ReportDistance} < 도망 반경 {settings?.EscapeRadius} (시험값은 PoliceCrackdownSettings)");
            var officer = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Hazards/PoliceOfficer.prefab");
            var car = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Hazards/PoliceCar.prefab");
            Check(officer != null && officer.GetComponent<PoliceOfficer>() != null && officer.GetComponent<NpcAnger>() == null
                && car != null && car.GetComponent<PoliceCruiser>() != null && car.GetComponents<AudioSource>().Any(s => s.clip != null && s.clip.name == "police_siren"),
                "프리팹: 경찰(Police.fbx, 화내기 없음)과 경찰차(Car_Police.fbx, police_siren.wav)");
        }

        private static void Tick()
        {
            try
            {
                if (!restored)
                {
                    restored = true;
                    passed = SessionState.GetInt(PassKey, 0);
                    failed = SessionState.GetInt(FailKey, 0);
                    finishBy = Now + 900d;
                    routine.Clear();
                    routine.Push(Run());
                    Log("Play 확인 시작");
                }
                if (finished || !EditorApplication.isPlaying) return;
                if (Now > finishBy) throw new Exception("전체 시간 초과");
                if (waiting != null)
                {
                    if (!waiting.Done() && Now <= waitEnds) return;
                    if (Now > waitEnds) Log($"기다림 끝(시간 초과 {waiting.Seconds:0.#}초): {waiting.What}");
                    waiting = null;
                }
                if (Now < due) return;
                while (routine.Count > 0)
                {
                    var top = routine.Peek();
                    if (!top.MoveNext()) { routine.Pop(); continue; }
                    switch (top.Current)
                    {
                        case IEnumerator nested: routine.Push(nested); continue;
                        case double seconds: due = Now + seconds; return;
                        case Wait wait: waiting = wait; waitEnds = Now + wait.Seconds; return;
                        default: return;
                    }
                }
                Finish();
            }
            catch (Exception error)
            {
                Check(false, "Play 확인 중단: " + error.GetType().Name + ": " + error.Message);
                Debug.LogException(error);
                Finish();
            }
        }

        private static IEnumerator Run()
        {
            yield return LoadRun(1);
            yield return Stage();
            StartDayNow();
            // User 12/11: no longer a random event. The day's one roll for the old checkpoint (chance 0) brings nobody.
            yield return 3.0;
            Check(!police.IsActive && police.StartAt >= 0f && !police.CheckpointToday,
                $"NoRandomCrackdown: 1일차 하루 시작 뒤 저절로 안 나옴 (검문소 확률 {police.Settings.CheckpointChance}, 오늘 검문소 {police.CheckpointToday}, 상태 {police.Status})");
            yield return ReportOnMisdeed();
            Vector3 center;
            // On a delivery: a lane 60~110 m from the pickup whose way on gets closer to it; the checkpoint is called there.
            if (session.OpenCall()) session.AcceptOrder();
            bool delivering = session.ActiveOrder != null;
            var target = session.Target != null ? session.Target.position : Vector3.zero;
            yield return OnWayTo(target);
            center = rider.transform.position;
            bool called = police.SummonForDevelopment();
            var line = police.CheckpointCenter;
            float ahead = Flat(line - center).magnitude, gain = Flat(center - target).magnitude - Flat(line - target).magnitude;
            Check(delivering && called && ahead >= 24f && ahead <= 41f && gain > 10f && police.LineLength >= 6f && police.Cruiser != null && police.Cruiser.Parked
                && police.Officers.All(o => o.Posted && Flat(o.transform.position - line).magnitude < 14f),
                $"CheckpointOnRoute: 배달 중 {delivering}, 검문선이 라이더 앞 {ahead:0.0}m, 목적지에 {gain:0.0}m 가까운 곳, 길 폭 {police.LineLength:0.0}m를 막음, 경찰차 가로 주차 {police.Cruiser?.Parked}, 경찰 자리 섬");
            int appearances = police.AppearancesToday;
            yield return Capture("police_checkpoint.png", line, line + police.Officers[0].Facing * 14f + Vector3.up * 5f);
            yield return CheckpointBendsWithStreet(line);
            yield return OppositeLaneStopsAtCheckpoint();
            yield return SlowPassIsInspectionNoStar();
            yield return RamRaisesStar();
            yield return LaunchedIntoPoliceRaisesStar();
            yield return NoStarsWithoutHittingPolice();
            yield return PunchPoliceRaisesStar();
            yield return BulldozerOnPoliceRaisesStar();
            yield return ThreeStarsCarChases();
            yield return CaughtLaunchesFarAndShowsWasted();
            yield return UnstoppableIgnoresCatch();
            yield return EscapeClearsStars();
            yield return LaunchedCruiserNotRespawnedAsCivilian();
            appearances = police.AppearancesToday;
            // Once a day: ended early, it does not come back today; tomorrow it comes once again.
            typeof(PoliceCrackdownEvent).GetMethod("Finish", Hidden).Invoke(police, null);
            yield return 3.0;
            Check(launchedCruiser == null, $"LaunchedCruiserNotRespawnedAsCivilian: 단속이 끝나면 날아간 경찰차도 사라짐 (남음 {launchedCruiser != null})");
            Check(!police.IsActive && police.AppearancesToday == appearances,
                $"NoRandomCrackdown: 끝난 뒤 저절로 다시 안 나옴 (오늘 신고 출동 {police.ReportsToday}번, 전체 {police.AppearancesToday}번)");
            // (Today has an open delivery, which keeps the day from closing: tomorrow is loaded directly.)
            yield return LoadRun(2);
            StartDayNow();
            yield return 3.0;
            Check(!police.IsActive && police.AppearancesToday == 0 && police.MisdeedsToday == 0 && !police.CheckpointToday,
                $"NoRandomCrackdown: 2일차도 저절로 안 나옴 (등장 {police.AppearancesToday}, 때린 횟수 {police.MisdeedsToday}, 오늘 검문소 {police.CheckpointToday})");
        }

        // 신고 출동 (user 12/11 "걸릴만한짓 (시민때리기 등)하면 몇퍼확률로 등장하게. (등장부터 별1개)"): a walker knocked over is a
        // misdeed. A roll over the chance brings nobody; under it the police car stops nearby and both officers run at the
        // rider at ★1. Escaped, they leave; for the cooldown after, another misdeed brings nobody.
        private static IEnumerator ReportOnMisdeed()
        {
            yield return Ready();
            police.ForcedRoll = 1f;
            int before = police.MisdeedsToday;
            var first = NearestWalker();
            yield return Punch(first);
            bool flew = first != null && first.IsFlying;
            yield return 1.1;
            Check(!police.IsActive && flew && police.MisdeedsToday == before + 1,
                $"ReportOnMisdeed: 확률을 넘는 판정이면 행인을 쳐도 안 옴 (날아감 {flew}, 때린 횟수 {before}→{police.MisdeedsToday}, 등장 {police.IsActive})");
            police.ForcedRoll = 0f;
            yield return Ready();
            yield return Punch(NearestWalker());
            yield return 0.3;
            float nearest = Nearest();
            bool allChase = police.Officers.Count == 2 && police.Officers.All(o => o != null && o.Chasing);
            var hud = police.GetComponent<PoliceWantedHud>();
            Check(police.IsReported && police.Stars == 1 && allChase && police.Cruiser != null && police.Cruiser.SirenOn && nearest >= 10f && nearest <= 36f
                && hud.IsShown && hud.StarText.StartsWith("★☆"),
                $"ReportOnMisdeed: 행인을 침 → 신고 출동 {police.IsReported}, ★{police.Stars}, 경찰 {police.Officers.Count}명 모두 쫓음 {allChase}, "
                + $"사이렌 {police.Cruiser?.SirenOn}, 가장 가까운 경찰 {nearest:0.0}m, 화면 「{hud.StarText}」");
            var note = UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.isActiveAndEnabled && t.text != null && t.text.EndsWith("경찰 출동"));
            Check(note != null && PhoneShows(PoliceCrackdownEvent.ReportWalkerBody),
                $"폰 알림 「{PoliceCrackdownEvent.ReportHead}」/「{PoliceCrackdownEvent.ReportWalkerBody}」: 행인을 쳐서 왔다는 이유 (제목 「{note?.text}」, 폰 있음 {session.HasPhone})");
            yield return 1.5;
            yield return Capture("police_report.png");
            float since = Time.time;
            for (int i = 0; i < 30 && police.Stars > 0; i++)
            {
                if (Nearest() < 50f) yield return Away();
                yield return 0.5;
            }
            yield return 0.3;
            Check(police.Stars == 0 && (police.IsLeaving || !police.IsActive),
                $"ReportLeavesAfterEscape: {police.Settings.EscapeRadius:0}m 넘게 도망 {Time.time - since:0.0}초 → ★{police.Stars}, 떠남 {police.IsLeaving || !police.IsActive} ({police.Status})");
            yield return Until(() => !police.IsActive, police.Settings.LeaveMaxSeconds + 5f, "신고 출동 경찰 떠남");
            yield return Ready();
            yield return Punch(NearestWalker());
            yield return 1.2;
            Check(!police.IsActive, $"ReportCooldown: 떠난 뒤 {police.Settings.ReportCooldown:0}초 안에는 행인을 쳐도 안 옴 ({police.Status})");
            yield return LeavingPoliceVanishOffScreen();
            // 불도저 without 도미노 (its flight starts at the chain limit): the walker it throws is a misdeed as well.
            int counted = police.MisdeedsToday;
            GrowthTree.DevApply(BulldozerBuild);
            yield return 0.2;
            rider.DevFillSkills();
            // The rider goes to the walker, not the walker to the rider: a walker moved off its path steps back onto it at
            // its next physics step, and some runs that came before the bulldozer's reach was tested (12/11, about half the runs).
            var thrown = NearestWalker(openZoneOnly: true);
            if (thrown != null)
            {
                var toward = Flat(thrown.transform.position - rider.transform.position).normalized;
                Teleport(thrown.transform.position - toward * 1.2f, toward);
                yield return 0.1;
            }
            bool used = rider.TryUseSkill(GrowthNode.Bulldozer);
            yield return Until(() => thrown == null || thrown.IsFlying, 1.5, "불도저에 행인이 날아감");
            Check(used && thrown != null && thrown.IsFlying && police.MisdeedsToday == counted + 1 && !police.IsActive,
                $"ReportOnMisdeed: 도미노 없는 불도저로 행인을 날려도 걸릴 짓 (날아감 {thrown?.IsFlying}, 때린 횟수 {counted}→{police.MisdeedsToday}, 쉬는 시간이라 안 옴 {!police.IsActive})");
            GrowthTree.DevApply("");
            yield return Until(() => !rider.IsBulldozing, 15, "불도저 끝");
            police.ForcedRoll = null;
        }

        // User 12/11: leaving police no longer vanish in front of the player. Looked at, an officer past leaveSeconds stays;
        // with the camera turned away it goes, and the reported crackdown's car drives off its lane instead of staying parked.
        private static readonly FieldInfo CameraYaw = typeof(ThirdPersonCamera).GetField("yaw", Hidden);
        private static IEnumerator LeavingPoliceVanishOffScreen()
        {
            typeof(PoliceCrackdownEvent).GetField("reportReadyAt", Hidden).SetValue(police, 0f);
            yield return Ready();
            bool came = police.ReportForDevelopment();
            yield return 0.3;
            var view = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
            var watched = police.Officers.Count > 0 ? police.Officers[0] : null;
            if (!came || view == null || watched == null) { Check(false, $"LeavingPoliceVanishOffScreen: 준비 안 됨 (출동 {came}, 카메라 {view != null})"); yield break; }
            var toward = Flat(watched.transform.position - rider.transform.position);
            CameraYaw.SetValue(view, Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg);
            yield return 0.3;
            bool inView = PoliceCrackdownEvent.OnScreen(watched.transform.position);
            typeof(PoliceCrackdownEvent).GetMethod("BeginLeave", Hidden).Invoke(police, null);
            typeof(PoliceCrackdownEvent).GetField("leaveStartedAt", Hidden).SetValue(police, Time.time - police.Settings.LeaveSeconds - 1f);
            bool driving = police.Cruiser != null && !police.Cruiser.Parked;
            yield return 0.5;
            bool stayed = watched != null && police.Officers.Contains(watched);
            toward = watched != null ? Flat(watched.transform.position - rider.transform.position) : toward;
            CameraYaw.SetValue(view, Mathf.Atan2(-toward.x, -toward.z) * Mathf.Rad2Deg);
            yield return 1.0;
            bool gone = watched == null;
            Check(inView && stayed && gone && driving,
                $"LeavingPoliceVanishOffScreen: 떠날 시간이 지나도 화면에 보이는 경찰은 남음 {stayed}(보임 {inView}), 카메라를 돌리면 사라짐 {gone}, 경찰차는 서 있지 않고 차로로 떠남 {driving}");
            typeof(PoliceCrackdownEvent).GetMethod("Finish", Hidden).Invoke(police, null);
            yield return Away();
        }

        private static TrafficPedestrian NearestWalker(bool openZoneOnly = false)
        {
            TrafficPedestrian walker = null;
            foreach (var person in UnityEngine.Object.FindObjectsByType<TrafficPedestrian>(FindObjectsSortMode.None))
                if (person.Police == null && !person.IsFlying && !person.IsCelebrity && person.isActiveAndEnabled
                    && (!openZoneOnly || session.ZoneMap == null || session.IsZoneOpen(session.ZoneMap.ZoneAt(person.transform.position))) && (walker == null
                    || (person.transform.position - rider.transform.position).sqrMagnitude < (walker.transform.position - rider.transform.position).sqrMagnitude))
                    walker = person;
            return walker;
        }

        // 팀 메모 12/10 "폴리스라인 지면과 같도록 - 현재 지형 곡면이 적용안되어 공중에 떠 보임": every mesh of the checkpoint
        // (barriers, officers with their batons, the car) is drawn with Curved Lit, so it drops with the street like the
        // other street props; seen from behind the rider (the bend's centre) the line further off stands on the bent road
        // (capture police_checkpoint_far.png). 3D text has its own shader and is left out.
        private static IEnumerator CheckpointBendsWithStreet(Vector3 line)
        {
            var meshes = new List<Renderer>();
            meshes.AddRange(UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(m => m.name == "PoliceBarrier"));
            foreach (var officer in police.Officers) if (officer != null) meshes.AddRange(officer.GetComponentsInChildren<Renderer>());
            if (police.Cruiser != null) meshes.AddRange(police.Cruiser.GetComponentsInChildren<Renderer>());
            int barriers = 0, batons = 0, drawn = 0;
            var flat = new List<string>();
            foreach (var mesh in meshes)
            {
                if (!(mesh is MeshRenderer || mesh is SkinnedMeshRenderer) || !mesh.enabled || !mesh.gameObject.activeInHierarchy
                    || mesh.GetComponent<TMPro.TMP_Text>() != null) continue;
                drawn++;
                if (mesh.name == "PoliceBarrier") barriers++;
                if (mesh.name == "Baton") batons++;
                foreach (var material in mesh.sharedMaterials)
                    if (material != null && material.shader.name != "DeliveryRider/Curved Lit") flat.Add($"{mesh.name}({material.shader.name})");
            }
            Check(barriers >= 2 && batons == police.Officers.Count && flat.Count == 0,
                $"CheckpointBendsWithStreet: 검문소 메시 {drawn}개(바리케이드 {barriers}·경찰봉 {batons}·경찰·경찰차)가 모두 Curved Lit, 안 휘는 것 {flat.Count}개"
                + (flat.Count > 0 ? ": " + string.Join(", ", flat.Distinct()) : ""));
            var toLine = Flat(line - rider.transform.position);
            string path = Path.Combine(ShotFolder, new DirectoryInfo(Application.dataPath).Parent.Name, "police_checkpoint_far.png");
            if (File.Exists(path)) File.Delete(path);
            yield return Capture("police_checkpoint_far.png", line, rider.transform.position - toLine.normalized * 4f + Vector3.up * 2.2f);
            Check(File.Exists(path), $"CheckpointBendsWithStreet: 라이더 뒤에서 {toLine.magnitude + 4f:0}m 앞 검문소 캡처 {path}");
        }

        private static IEnumerator Stage()
        {
            var planner = UnityEngine.Object.FindFirstObjectByType<HazardPlanner>();
            if (planner != null) planner.gameObject.SetActive(false);
            SetSerialized(rider.GetComponent<RiderPhoneRecovery>(), "phoneDropChance", 0f);
            SetSerialized(session, "accidentFoodDropChance", 0f);
            yield return 0.3;
        }

        // In front of an officer's post, standing: held 2.5 s with the notice, no star, then the officer steps back.
        private static IEnumerator SlowPassIsInspectionNoStar()
        {
            yield return Ready();
            var officer = police.Officers[0];
            Teleport(officer.Post + officer.Facing * 1.1f, -officer.Facing);
            yield return Until(() => police.IsInspecting, 2, "검문 시작");
            bool held = police.IsInspecting;
            yield return 0.3;
            bool notice = PhoneShows(PoliceCrackdownEvent.InspectBody) && police.GetComponent<PoliceWantedHud>().BannerText.StartsWith(PoliceCrackdownEvent.InspectHead);
            float started = Time.time;
            yield return Until(() => !police.IsInspecting, 4, "검문 끝");
            float seconds = Time.time - started + 0.3f;
            yield return 0.6;
            float aside = Flat(officer.transform.position - officer.Post).magnitude;
            Check(held && notice && police.Stars == 0 && seconds >= 2.2f && seconds <= 3.2f && aside > 0.8f,
                $"SlowPassIsInspectionNoStar: 경찰 앞에 멈춤 → 검문 {held} {seconds:0.0}초, 「{PoliceCrackdownEvent.InspectBody}」 {notice}, ★{police.Stars}, 끝나고 경찰이 {aside:0.0}m 비켜섬");
        }

        // Running into an officer fast (body knock) is a star.
        private static IEnumerator RamRaisesStar()
        {
            ResetWanted();
            yield return Ready();
            var officer = police.Officers[1];
            yield return Until(() => Flat(officer.transform.position - officer.Stand).magnitude < 0.2f, 4, "경찰 제자리");
            var way = officer.Facing;
            Teleport(officer.transform.position + way * 0.95f, -way);
            rider.GetComponent<Rigidbody>().linearVelocity = -way * 9f;
            yield return Until(() => police.Stars > 0, 1, "들이받음");
            Check(police.Stars == 1 && officer.Walker.IsFlying && Time.time - police.UnfairAt > 3f && police.Inspections == 1,
                $"RamRaisesStar: 9m/s로 경찰을 들이받음 → ★{police.Stars}, 경찰 날아감 {officer.Walker.IsFlying}, 검문 없음 (검문 {police.Inspections}번)");
            ResetWanted();
            yield return Away();
        }

        // Thrown by a car into an officer: a star all the same, and 「억울한 수배!」.
        private static IEnumerator LaunchedIntoPoliceRaisesStar()
        {
            yield return Ready();
            var officer = police.Officers[0];
            yield return Until(() => !officer.Walker.IsFlying && Flat(officer.transform.position - officer.Stand).magnitude < 0.3f, 8, "경찰 제자리");
            var way = officer.Facing;
            // Thrown at the officer until it lands on them (a throw can roll short or past); each try starts at no stars.
            for (int attempt = 0; attempt < 3 && Time.time - police.UnfairAt > 2f; attempt++)
            {
                yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 8, "일어나기");
                yield return 1.1;
                ResetWanted();
                Teleport(officer.transform.position + way * 3f, -way);
                yield return 0.1;
                rider.TryTrafficCrash(-way * 6f + Vector3.up * 1.5f, 1.1f);
                yield return Until(() => Time.time - police.UnfairAt < 1f, 3, "날려져 경찰에 부딪힘");
            }
            yield return Until(() => police.Stars > 0, 3, "날려져 경찰에 부딪힘");
            yield return 0.1;
            string banner = police.GetComponent<PoliceWantedHud>().BannerText;
            Check(police.Stars == 1 && Time.time - police.UnfairAt < 2f && banner == PoliceCrackdownEvent.UnfairText,
                $"LaunchedIntoPoliceRaisesStar: 차에 날려져 경찰에 닿음 → ★{police.Stars}, 화면 「{banner}」 (상태 {police.Status}, 경찰까지 {Flat(officer.transform.position - rider.transform.position).magnitude:0.0}m, 라이더 {rider.ReactionState})");
            yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 10, "일어나기");
            ResetWanted();
            yield return Away();
        }

        private static IEnumerator NoStarsWithoutHittingPolice()
        {
            yield return Ready();
            var officer = police.Officers[0];
            var side = Vector3.Cross(Vector3.up, Flat(officer.transform.forward).normalized);
            Teleport(officer.transform.position + officer.Facing * 1.8f, officer.transform.forward);
            yield return 1.0;
            int passing = police.Stars;
            yield return Away();
            TrafficPedestrian walker = null;
            foreach (var person in UnityEngine.Object.FindObjectsByType<TrafficPedestrian>(FindObjectsSortMode.None))
                if (person.Police == null && !person.IsFlying && person.isActiveAndEnabled && (walker == null
                    || (person.transform.position - rider.transform.position).sqrMagnitude < (walker.transform.position - rider.transform.position).sqrMagnitude))
                    walker = person;
            yield return Ready();
            yield return Punch(walker);
            Check(passing == 0 && police.Stars == 0 && walker != null && walker.IsFlying,
                $"NoStarsWithoutHittingPolice: 경찰 옆 1.6m를 지나감 ★{passing}, 다른 행인을 침(날아감 {walker?.IsFlying}) ★{police.Stars}");
        }

        private static IEnumerator PunchPoliceRaisesStar()
        {
            ResetWanted();
            yield return Ready();
            var officer = police.Officers[0];
            yield return Punch(officer.Walker);
            yield return 0.1;
            var hud = police.GetComponent<PoliceWantedHud>();
            Check(police.Stars == 1 && officer.Walker.IsFlying && officer.Chasing && !police.Officers[1].Chasing && hud.IsShown && hud.IsBlinking && hud.StarText.StartsWith("★☆"),
                $"PunchPoliceRaisesStar: 경찰을 주먹으로 침 → ★{police.Stars}, 맞은 경찰만 쫓음 {officer.Chasing}/{police.Officers[1].Chasing}, 화면 「{hud.StarText}」 깜빡임 {hud.IsBlinking}");
            ResetWanted();
            yield return Away();
        }

        private static IEnumerator BulldozerOnPoliceRaisesStar()
        {
            yield return Ready();
            GrowthTree.DevApply(BulldozerBuild);
            yield return 0.2;
            rider.DevFillSkills();
            bool used = rider.TryUseSkill(GrowthNode.Bulldozer);
            var officer = police.Officers[1];
            var ahead = Flat(Camera.main.transform.forward).normalized;
            Place(officer.Walker, rider.transform.position + ahead * 0.9f);
            yield return Until(() => police.Stars > 0, 1.5, "불도저에 경찰이 날아감");
            Check(used && rider.IsBulldozing && police.Stars == 1 && officer.Walker.IsFlying,
                $"BulldozerOnPoliceRaisesStar: 불도저 켜짐 {rider.IsBulldozing}, 닿은 경찰 날아감 {officer.Walker.IsFlying} → ★{police.Stars}");
            GrowthTree.DevApply("");
            yield return 0.3;
            ResetWanted();
            yield return Away();
        }

        private static IEnumerator ThreeStarsCarChases()
        {
            yield return Ready();
            yield return Punch(police.Officers[0].Walker);
            yield return 0.5;
            // 8 m to the side, so the second one's flight cannot knock into the first (that would be a star of its own).
            var camAhead = Flat(Camera.main.transform.forward).normalized;
            Teleport(rider.transform.position + Vector3.Cross(Vector3.up, camAhead) * 8f, camAhead);
            yield return 0.5;
            yield return Punch(police.Officers[1].Walker);
            yield return 0.5;
            bool carIdle = !police.Cruiser.Chasing;
            // No long wait here: both officers are running at the rider now.
            yield return 0.4;
            int catches = police.CatchCount, stars = police.Stars;
            // The car stands across the street; a fist that lands on a gap between its parts is tried again.
            for (int attempt = 0; attempt < 3 && police.Stars == stars; attempt++) { yield return PunchCar(); yield return 0.4; }
            if (police.Stars == stars)
            {
                // Running into its side fast counts the same (PoliceCruiser: the rider ran into it).
                var side = police.Cruiser.transform.forward;
                Teleport(police.Cruiser.transform.position + side * 3.2f, -side);
                rider.GetComponent<Rigidbody>().linearVelocity = -side * 9f;
                yield return Until(() => police.Stars > stars, 1, "경찰차에 몸으로 부딪힘");
            }
            // Step back at once along the street (the parked car stands across it), so the car has a run-up.
            var street = police.Cruiser.transform.right;
            Teleport(police.Cruiser.transform.position + street * 15f, -street);
            yield return 0.2;
            var car = police.Cruiser.transform;
            float before = Flat(car.position - rider.transform.position).magnitude;
            int reached = Mathf.Max(police.Stars, police.CatchCount > catches ? police.Settings.CarChaseStars : 0);
            bool left = police.CatchCount > catches || police.Cruiser.Chasing && police.Cruiser.Car.PathIndex < 0;
            yield return 0.6;
            yield return Capture("police_stars.png", police.Cruiser.transform.position, rider.transform.position + street * 5f + Vector3.up * 3f);
            yield return Until(() => police.CatchCount > catches || Flat(car.position - rider.transform.position).magnitude < before - 3f, 3, "경찰차가 다가옴");
            float after = Flat(car.position - rider.transform.position).magnitude;
            Check(carIdle && reached >= 3 && left && police.Cruiser.SirenOn && (after < before - 3f || police.CatchCount > catches),
                $"ThreeStarsCarChases: ★2까지 경찰차 순찰 {carIdle}, 경찰차를 침 → ★{reached}, 차로를 벗어나 들이받으러 옴 {before:0.0}m → {after:0.0}m (잡힘 {police.CatchCount - catches}번, 상태 {police.Status})");
            yield return Until(() => !police.Caught, 6, "WASTED 끝");
            ResetWanted();
            yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 10, "일어나기");
        }

        private static IEnumerator CaughtLaunchesFarAndShowsWasted()
        {
            ResetWanted();
            yield return Away();
            yield return Ready();
            var start = rider.transform.position;
            var way = police.ClearestDirection(start, Flat(Camera.main.transform.forward));
            // An ordinary car accident: a car at cruise speed meets the rider bonnet-first (TrafficCar.Bounce, 30°, cap 11).
            rider.TryTrafficCrash((way * Mathf.Cos(30f * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(30f * Mathf.Deg2Rad)) * 11f, 1.1f);
            yield return Flight(start);
            float car = flight;
            yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 10, "일어나기");
            Teleport(start, way);
            yield return Ready();
            var officer = police.Officers[0];
            yield return Punch(officer.Walker);
            Teleport(start, way);
            yield return Until(() => officer.Chasing && !officer.Walker.IsFlying, 6, "경찰이 일어나 쫓음");
            yield return 0.8;
            Teleport(start, way);
            Place(officer.Walker, start - way * 1f);
            yield return Until(() => police.Caught, 2, "잡힘");
            var wasted = police.Wasted;
            yield return 0.5;
            bool shown = police.Caught && wasted.IsShowing && wasted.WordShown && wasted.GreyWeight > 0.5f && wasted.IsSlowing && Mathf.Approximately(Time.timeScale, police.Settings.SlowTimeScale);
            string during = $"회색 {wasted.GreyWeight:0.00}, WASTED {wasted.WordShown}, 시간 {Time.timeScale:0.00}";
            yield return Capture("police_wasted.png");
            yield return Flight(start);
            float caught = flight;
            yield return Until(() => !police.Caught, 4, "WASTED 끝");
            Check(shown && car > 1f && caught >= car * 1.8f && !wasted.IsShowing && wasted.GreyWeight == 0f && !wasted.WordShown
                && Mathf.Approximately(Time.timeScale, 1f) && police.Stars == 0,
                $"CaughtLaunchesFarAndShowsWasted: 잡혀 날아간 거리 {caught:0.0}m = 보통 차 사고 {car:0.0}m의 {(car > 0f ? caught / car : 0f):0.00}배, 날아가는 중 {during}; "
                + $"끝난 뒤 회색 {wasted.GreyWeight:0.00}·글자 {wasted.WordShown}·시간 {Time.timeScale:0.00}·★{police.Stars}");
            yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering, 12, "일어나기");
        }

        private static IEnumerator UnstoppableIgnoresCatch()
        {
            ResetWanted();
            yield return Away();
            yield return Ready();
            GrowthTree.DevApply(UnstoppableBuild);
            yield return 0.2;
            var officer = police.Officers[1];
            yield return Punch(officer.Walker);
            yield return Until(() => officer.Chasing && !officer.Walker.IsFlying, 6, "경찰이 일어나 쫓음");
            rider.DevFillSkills();
            bool used = rider.TryUseSkill(GrowthNode.Unstoppable);
            int catches = police.CatchCount;
            Place(officer.Walker, rider.transform.position - Flat(Camera.main.transform.forward).normalized * 1f);
            yield return 0.6;
            Check(used && rider.IsUnstoppable && police.Stars >= 1 && police.CatchCount == catches && !police.Wasted.IsShowing && rider.ReactionState == RiderReactionState.Normal,
                $"UnstoppableIgnoresCatch: 무적 질주 {rider.IsUnstoppable}, 경찰이 붙어도 잡힘 {police.CatchCount - catches}번, 라이더 {rider.ReactionState}, WASTED {police.Wasted.IsShowing}");
            ResetWanted();
            GrowthTree.DevApply("");
            yield return 0.3;
        }

        private static IEnumerator EscapeClearsStars()
        {
            yield return Ready();
            yield return Punch(police.Officers[0].Walker);
            int stars = police.Stars;
            float since = Time.time;
            var hud = police.GetComponent<PoliceWantedHud>();
            string shown = "";
            for (int i = 0; i < 30 && police.Stars > 0; i++)
            {
                if (Nearest() < 50f) yield return Away();
                yield return 0.5;
            }
            yield return 0.1;
            shown = hud.StarText;
            Check(stars >= 1 && police.Stars == 0 && shown == "수배 해제" && Time.time - since >= police.Settings.EscapeSeconds,
                $"EscapeClearsStars: ★{stars}에서 경찰과 {police.Settings.EscapeRadius:0}m 넘게 떨어져 {Time.time - since:0.0}초 → ★{police.Stars}, 화면 「{shown}」");
        }

        // The barriers and the parked car are not on the lanes' books: an ordinary car on the oncoming lane, and one behind
        // the police car, stop short of the line instead of driving through them.
        private static IEnumerator OppositeLaneStopsAtCheckpoint()
        {
            var traffic = UnityEngine.Object.FindFirstObjectByType<TrafficNetwork>();
            var line = police.CheckpointCenter;
            int lane = police.Cruiser != null ? police.Cruiser.Car.PathIndex : -1;
            int pair = traffic != null ? traffic.Pair(lane) : -1;
            var prefab = traffic != null ? traffic.Kinds.Select(k => k.prefab).FirstOrDefault(p => p != null) : null;
            var cars = new List<(TrafficCar car, int path, float lineAt)>();
            foreach (int path in new[] { pair, lane })
            {
                if (path < 0 || prefab == null) continue;
                float lineAt = NearestOn(traffic, path, line);
                // 8~14 m before the line and clear of the rider (a car started on the rider would throw it into the police).
                float start = Mathf.Max(0.5f, lineAt - 14f);
                for (float back = 14f; back >= 8f; back -= 3f)
                {
                    start = Mathf.Max(0.5f, lineAt - back);
                    traffic.Sample(path, start, out var spot, out _);
                    if (Flat(spot - rider.transform.position).magnitude > 8f) break;
                }
                var car = UnityEngine.Object.Instantiate(prefab);
                car.name = "PoliceCheckCar" + cars.Count;
                car.Initialize(traffic, path, start, 4242 + path);
                cars.Add((car, path, lineAt));
            }
            yield return 7.0;
            var view = police.Officers.Count > 0 ? police.Officers[0].Facing : Vector3.forward;
            yield return Capture("final_police.png", line, line + view * 15f + Vector3.up * 8f);
            var report = new List<string>();
            bool allShort = cars.Count == 2;
            foreach (var (car, path, lineAt) in cars)
            {
                bool there = car != null && !car.IsWrecked && car.PathIndex == path;
                float front = there ? car.Distance + car.Length * 0.5f : float.NaN;
                bool stopped = there && front <= lineAt - 1f && car.Speed < 0.5f;
                allShort &= stopped;
                report.Add($"{(path == pair ? "반대 차로" : "같은 차로")} 앞머리 {front:0.0}m / 검문선 {lineAt:0.0}m, 속도 {(there ? car.Speed : -1f):0.0}");
            }
            Check(pair >= 0 && allShort && police.Stars == 0,
                $"OppositeLaneStopsAtCheckpoint: 반대 차로 {pair}, {string.Join("; ", report)}, 그동안 수배 ★{police.Stars}");
            foreach (var (car, _, _) in cars) if (car != null) UnityEngine.Object.Destroy(car.gameObject);
            yield return 0.2;
        }

        // The police car flown off by anything is not on the fleet's books: no ordinary car comes back in its place.
        private static TrafficCar launchedCruiser;

        private static IEnumerator LaunchedCruiserNotRespawnedAsCivilian()
        {
            ResetWanted();
            yield return Ready();
            for (int i = 0; i < 6 && (!police.IsActive || police.IsLeaving || police.Cruiser == null || police.Cruiser.Car.IsWrecked); i++)
            {
                police.SummonForDevelopment();
                yield return 0.5;
            }
            var traffic = UnityEngine.Object.FindFirstObjectByType<TrafficNetwork>();
            var car = police.Cruiser != null ? police.Cruiser.Car : null;
            if (traffic == null || car == null) { Check(false, $"LaunchedCruiserNotRespawnedAsCivilian: 경찰차 없음 ({police.Status})"); yield break; }
            launchedCruiser = car;
            int before = FleetBooks(traffic);
            // TryThrow only throws within 70 m of the rider: stand 25 m from the car first.
            var toCar = Flat(car.transform.position - rider.transform.position).normalized;
            Teleport(car.transform.position - toCar * 25f, toCar);
            yield return 0.1;
            var away = Flat(car.transform.position - rider.transform.position).normalized;
            bool thrown = car.TryThrow(away * 6f + Vector3.up * 8f, UnityEngine.Random.onUnitSphere * 3f);
            yield return 0.3;
            int flying = FleetBooks(traffic);
            // Sunk at once (otherwise it waits to come to rest), then longer than the network's 2 s replacement retry.
            if (car != null) typeof(TrafficCar).GetMethod("Sink", Hidden).Invoke(car, null);
            yield return 3.0;
            int after = FleetBooks(traffic);
            Check(thrown && flying == before && after == before,
                $"LaunchedCruiserNotRespawnedAsCivilian: 경찰차 날아감 {thrown}, 차 장부(달리는 차+잔해+채울 차) {before} → 나는 중 {flying} → 가라앉은 뒤 {after}");
        }

        private static int FleetBooks(TrafficNetwork traffic)
        {
            int Count(string field) => ((System.Collections.ICollection)typeof(TrafficNetwork).GetField(field, Hidden).GetValue(traffic)).Count;
            return traffic.Cars.Count + Count("wrecks") + Count("pendingKinds");
        }

        private static float NearestOn(TrafficNetwork traffic, int path, Vector3 point)
        {
            float best = float.PositiveInfinity, at = 0f, length = traffic.Path(path).length;
            for (float d = 0f; d <= length; d += 0.25f)
            {
                traffic.Sample(path, d, out var sample, out _);
                float gap = Flat(sample - point).sqrMagnitude;
                if (gap < best) { best = gap; at = d; }
            }
            return at;
        }

        // ---- helpers ----

        private static IEnumerator LoadRun(int day)
        {
            yield return Until(() => SceneController.Instance != null && !SceneController.IsLoading
                && UnityEngine.Object.FindFirstObjectByType<DeliverySession>() != null, 180, "장면 준비");
            var current = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            Application.runInBackground = true;
            // The game caps play at 144 fps (FrameRateCap); these checks step by frames, so they run uncapped like the bots.
            Application.targetFrameRate = -1;
            RunProgress.SaveFileName = TestSave;
            SceneController.Instance.Progress = new RunProgress(day, current.Economy != null ? current.Economy.StartingDebt : 0);
            SceneController.Instance.NextScene(ESceneType.GameScene);
            yield return 1.0;
            yield return WaitForDay(day);
        }

        private static IEnumerator WaitForDay(int day)
        {
            yield return Until(() =>
            {
                session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
                return !SceneController.IsLoading && session != null && session.isActiveAndEnabled && session.Progress != null && session.Progress.Day == day;
            }, 240, day + "일차 장면");
            rider = session.Player.GetComponent<RiderMotor>();
            police = UnityEngine.Object.FindFirstObjectByType<PoliceCrackdownEvent>();
            if (police == null) throw new Exception("장면에 PoliceCrackdownEvent 없음 (PoliceCrackdownInstaller 먼저)");
            police.StarsChanged -= NoteStarRise;
            police.StarsChanged += NoteStarRise;
            yield return 1.0;
        }

        private static IEnumerator NextDay()
        {
            int next = session.Progress.Day + 1;
            Check(session.DevCloseDayNow(), $"{session.Progress.Day}일차를 강제로 끝냄");
            yield return Until(() => session.IsSettled, 10, "정산");
            session.ContinueToNextDay();
            yield return 1.0;
            yield return WaitForDay(next);
        }

        private static void StartDayNow()
        {
            if (session.HasDayStarted) return;
            typeof(DeliverySession).GetMethod("StartDay", Hidden).Invoke(session, null);
        }

        private static void ResetWanted() => typeof(PoliceCrackdownEvent).GetMethod("ResetWanted", Hidden).Invoke(police, null);

        // Evidence only, no pass or fail: every star with where the rider and the police were and the call path that raised it
        // (officer hit by a punch or knock, a flight ending at an officer, the police car), so a star that shows up where a
        // check expects none (SlowPassIsInspectionNoStar ★2, 12/10) can be traced instead of guessed.
        private static void NoteStarRise(int stars)
        {
            if (stars <= 0 || police == null || rider == null) return;
            var at = rider.transform.position;
            var officers = string.Join(" ", police.Officers.Where(o => o != null)
                .Select(o => $"{Flat(o.transform.position - at).magnitude:0.0}m{(o.Walker.IsFlying ? "(날아감)" : "")}{(o.Chasing ? "(쫓음)" : "")}"));
            string car = police.Cruiser != null ? $"{Flat(police.Cruiser.transform.position - at).magnitude:0.0}m" : "없음";
            var trace = new System.Diagnostics.StackTrace(1, false).GetFrames()?.Take(7).Select(f => f.GetMethod()?.DeclaringType?.Name + "." + f.GetMethod()?.Name);
            Log($"수배 기록 · ★{stars} {Time.time:0.00}초 · 라이더 {rider.ReactionState} 회복 {rider.IsRecovering} 속도 {rider.GetComponent<Rigidbody>().linearVelocity.magnitude:0.0} · 경찰 {officers} · 경찰차 {car} · 검문 {police.IsInspecting} · 경로 {string.Join(" ← ", trace ?? Enumerable.Empty<string>())}");
        }

        // On the feet, free, and past the short guard after getting up, so a hit or catch is accepted.
        private static IEnumerator Ready()
        {
            // The checks take longer than one 45 s patrol: the clock is restarted so the same police stay for all of them.
            if (police.IsActive && !police.IsLeaving) typeof(PoliceCrackdownEvent).GetField("startedAt", Hidden).SetValue(police, Time.time);
            yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering && !rider.IsCarried, 12, "라이더 준비");
            yield return 1.1;
        }

        // The real punch (RiderMotor.TryPunch aims where the camera looks) with the target stood at the fist.
        private static IEnumerator Punch(TrafficPedestrian target)
        {
            if (target == null) yield break;
            var ahead = Flat(Camera.main.transform.forward).normalized;
            var fist = rider.FistCenter(ahead);
            Place(target, new Vector3(fist.x, rider.GetComponent<CapsuleCollider>().bounds.min.y, fist.z));
            yield return 0.05; // a target left far away has its collision off until the next physics tick (DistanceSimulation)
            typeof(RiderMotor).GetMethod("TryPunch", Hidden).Invoke(rider, null);
            yield return 0.1;
        }

        // The rider stands so the fist lands on the police car's near side.
        private static IEnumerator PunchCar()
        {
            var ahead = Flat(Camera.main.transform.forward).normalized;
            var shape = police.Cruiser.GetComponent<BoxCollider>();
            var edge = shape.ClosestPoint(shape.bounds.center - ahead * 6f);
            Teleport(new Vector3(edge.x, police.Cruiser.transform.position.y, edge.z) - ahead * 0.75f, ahead);
            Physics.SyncTransforms();
            typeof(RiderMotor).GetMethod("TryPunch", Hidden).Invoke(rider, null);
            yield return 0.1;
        }

        private static void Place(TrafficPedestrian person, Vector3 feet)
        {
            var body = person.GetComponent<Rigidbody>();
            person.transform.position = feet;
            body.position = feet;
            Physics.SyncTransforms();
        }

        // Rises, then comes back down to the height it left from: the flat distance there.
        private static IEnumerator Flight(Vector3 start)
        {
            flight = 0f;
            float peak = start.y;
            double until = Now + 8d;
            while (Now < until)
            {
                var at = rider.transform.position;
                peak = Mathf.Max(peak, at.y);
                if (peak > start.y + 1f && at.y <= start.y + 0.25f) { flight = Flat(at - start).magnitude; yield break; }
                yield return 0.0;
            }
            flight = Flat(rider.transform.position - start).magnitude;
        }

        private static float Nearest()
        {
            float best = float.PositiveInfinity;
            foreach (var officer in police.Officers) if (officer != null) best = Mathf.Min(best, Flat(officer.transform.position - rider.transform.position).magnitude);
            if (police.Cruiser != null) best = Mathf.Min(best, Flat(police.Cruiser.transform.position - rider.transform.position).magnitude);
            return best;
        }

        // On a lane 60~110 m from the point, where 30 m further along the same lane is at least 15 m closer to it.
        private static IEnumerator OnWayTo(Vector3 point)
        {
            var traffic = UnityEngine.Object.FindFirstObjectByType<TrafficNetwork>();
            for (int p = 0; p < traffic.PathCount; p++)
            {
                var lane = traffic.Path(p);
                if (lane.IsConnector || lane.length < 40f) continue;
                for (float d = 2f; d + 32f < lane.length; d += 4f)
                {
                    traffic.Sample(p, d, out var here, out var forward);
                    traffic.Sample(p, d + 30f, out var there, out _);
                    float from = Flat(here - point).magnitude;
                    if (from < 60f || from > 110f || Flat(there - point).magnitude > from - 15f
                        || session.ZoneMap != null && (!session.IsZoneOpen(session.ZoneMap.ZoneAt(here)) || !session.IsZoneOpen(session.ZoneMap.ZoneAt(there)))) continue;
                    Teleport(here, forward);
                    yield return 0.3;
                    yield break;
                }
            }
            Log("배달 길 위 자리를 못 찾음");
        }

        // A sidewalk spot in an open zone between near and far from a point.
        private static IEnumerator Away(Vector3 from, float near, float far)
        {
            var walks = UnityEngine.Object.FindFirstObjectByType<PedestrianNetwork>();
            for (int p = 0; p < walks.PathCount; p++)
            {
                var lane = walks.Path(p);
                if (lane.connector || lane.length < 6f) continue;
                walks.Sample(p, lane.length * 0.5f, out var feet, out var ahead);
                float distance = Flat(feet - from).magnitude;
                if (distance < near || distance > far || session.ZoneMap != null && !session.IsZoneOpen(session.ZoneMap.ZoneAt(feet))) continue;
                Teleport(feet, Flat(from - feet));
                break;
            }
            yield return 0.5;
        }

        // A sidewalk spot in an open zone at least 70 m from every officer and the car.
        private static IEnumerator Away()
        {
            var walks = UnityEngine.Object.FindFirstObjectByType<PedestrianNetwork>();
            for (int p = 0; p < walks.PathCount; p++)
            {
                var lane = walks.Path(p);
                if (lane.connector || lane.length < 6f) continue;
                walks.Sample(p, lane.length * 0.5f, out var feet, out var ahead);
                if (session.ZoneMap != null && !session.IsZoneOpen(session.ZoneMap.ZoneAt(feet))) continue;
                bool far = police.Officers.All(o => o == null || Flat(o.transform.position - feet).magnitude >= 70f)
                    && (police.Cruiser == null || Flat(police.Cruiser.transform.position - feet).magnitude >= 70f);
                if (!far) continue;
                Teleport(feet, ahead);
                break;
            }
            yield return 0.5;
        }

        private static void Teleport(Vector3 feet, Vector3 forward)
        {
            var body = rider.GetComponent<Rigidbody>();
            float lift = rider.transform.position.y - rider.GetComponent<CapsuleCollider>().bounds.min.y;
            var rotation = Quaternion.LookRotation(Flat(forward));
            var position = feet + Vector3.up * (lift + 0.05f);
            rider.transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        private static TMPro.TMP_Text PhoneTitle(string text) => UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(t => t.isActiveAndEnabled && t.text == text);
        private static bool PhoneShows(string text) => PhoneTitle(text) != null;

        // The main camera at 1920×1080 with the overlay canvases drawn by it for this one render (GrowthCheck.Stage).
        // look: from behind and above the rider toward that point, for this one render.
        private static IEnumerator Capture(string fileName, Vector3? look = null, Vector3? from = null)
        {
            string path = Path.Combine(ShotFolder, fileName);
            var camera = Camera.main;
            if (camera == null) yield break;
            var (eyeWas, turnWas) = (camera.transform.position, camera.transform.rotation);
            Directory.CreateDirectory(ShotFolder);
            if (File.Exists(path)) File.Delete(path);
            var target = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var changed = new List<(Canvas canvas, Camera camera, float plane)>();
            var scalers = new List<(UnityEngine.UI.CanvasScaler scaler, UnityEngine.UI.CanvasScaler.ScaleMode mode, float factor)>();
            var previousTarget = camera.targetTexture;
            int previousMask = camera.cullingMask;
            int uiMask = 0;
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas) continue;
                var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
                if (scaler != null && scaler.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize)
                {
                    scalers.Add((scaler, scaler.uiScaleMode, scaler.scaleFactor));
                    var reference = scaler.referenceResolution;
                    float logWidth = Mathf.Log(1920f / reference.x, 2f), logHeight = Mathf.Log(1080f / reference.y, 2f);
                    scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize;
                    scaler.scaleFactor = Mathf.Pow(2f, Mathf.Lerp(logWidth, logHeight, scaler.matchWidthOrHeight));
                }
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                changed.Add((canvas, canvas.worldCamera, canvas.planeDistance));
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + 0.2f - canvas.sortingOrder * 0.0005f;
                uiMask |= 1 << canvas.gameObject.layer;
            }
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            yield return 0.0;
            yield return 0.0;
            try
            {
                // The world with its post-processing (the WASTED grey), then the screen canvases alone without it, laid
                // over on the CPU: on screen the canvases are overlays that no post-processing touches.
                Canvas.ForceUpdateCanvases();
                // Placed just before rendering: the follow camera moves it back every frame.
                if (look.HasValue)
                {
                    var toward = Flat(look.Value - rider.transform.position).normalized;
                    var eye = from ?? rider.transform.position - toward * 5f + Vector3.up * 3.2f;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look.Value + Vector3.up - eye));
                }
                camera.cullingMask = previousMask | uiMask;
                var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
                bool post = data.renderPostProcessing;
                // The volumes (the WASTED grey) are brought up to date for this render too.
                UnityEngine.Rendering.VolumeManager.instance.Update(camera.transform, data.volumeLayerMask);
                var world = Grab(camera, target);
                var (flags, background) = (camera.clearFlags, camera.backgroundColor);
                data.renderPostProcessing = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.cullingMask = uiMask;
                var overlay = Grab(camera, target);
                (camera.clearFlags, camera.backgroundColor) = (flags, background);
                data.renderPostProcessing = post;
                var pixels = world.GetPixels();
                var over = overlay.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                {
                    float a = Mathf.Sqrt(Mathf.Clamp01(over[i].a));
                    pixels[i] = new Color(over[i].r + pixels[i].r * (1f - a), over[i].g + pixels[i].g * (1f - a), over[i].b + pixels[i].b * (1f - a), 1f);
                }
                var image = world;
                image.SetPixels(pixels);
                image.Apply();
                UnityEngine.Object.DestroyImmediate(overlay);
                File.WriteAllBytes(path, image.EncodeToPNG());
                GrowthCheck.OwnShotCopy(path);
                UnityEngine.Object.DestroyImmediate(image);
            }
            finally
            {
                camera.transform.SetPositionAndRotation(eyeWas, turnWas);
                camera.targetTexture = previousTarget;
                camera.cullingMask = previousMask;
                foreach (var (scaler, mode, factor) in scalers) if (scaler != null) { scaler.uiScaleMode = mode; scaler.scaleFactor = factor; }
                foreach (var (canvas, worldCamera, plane) in changed)
                    if (canvas != null) { canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = worldCamera; canvas.planeDistance = plane; }
                RenderTexture.ReleaseTemporary(target);
            }
            Check(File.Exists(path) && new FileInfo(path).Length > 10000, "캡처: " + path);
        }

        private static Texture2D Grab(Camera camera, RenderTexture target)
        {
            // Twice: the first render after a settings change brings the volume stack (the WASTED grey) up to date.
            camera.Render();
            camera.Render();
            var active = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(1920, 1080, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            RenderTexture.active = active;
            return image;
        }

        private static void SetSerialized(UnityEngine.Object owner, string field, float value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Wait Until(Func<bool> done, double seconds, string what) => new Wait { Done = done, Seconds = seconds, What = what };
        private static double Now => EditorApplication.timeSinceStartup;
        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private static void Log(string line) => Debug.Log("[PoliceCheck] " + line);

        private static bool Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[PoliceCheck] {(ok ? "통과" : "실패")} · {what}");
            return ok;
        }

        private static void Finish()
        {
            if (finished) return;
            finished = true;
            EditorApplication.update -= Tick;
            if (RunProgress.SaveFileName == TestSave) RunProgress.DeleteSave();
            RunProgress.SaveFileName = PlayerSave;
            SessionState.EraseBool(RunningKey);
            Log($"결과: 통과 {passed}, 실패 {failed}");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }
    }
}
