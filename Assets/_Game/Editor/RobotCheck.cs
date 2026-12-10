using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // 배달 로봇 그랩 (패러디, 5일차부터) and the new-hazard phone alert. Edit mode: the robot's day table in the wide map's
    // spawn settings, the alert rule per day, and the prefab's look kept apart from its behaviour (the model under
    // "Visual" can be swapped). Play, wide Myeongji map, days 4 → 5 → 6: no robot on day 4; robots and the alert on day 5;
    // a robot put on a straight sidewalk in front of the rider shows its red line, then pulls the rider to its front,
    // stuns and throws them up; a walker between robot and rider is pulled instead; no robot alert on day 6.
    // Every line starts with [RobotCheck]. Run with graphics: ucheck3.sh method DeliveryRider.Editor.RobotCheck.Batch
    // The run saves to its own file, never the player's save.json.
    [InitializeOnLoad]
    public static class RobotCheck
    {
        private const string RunningKey = "RobotCheck.Running", PassKey = "RobotCheck.Passed", FailKey = "RobotCheck.Failed";
        private const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private const string SettingsPath = "Assets/_Game/Settings/MyeongjiHazardSpawnSettingsExpanded.asset";
        private const string CandidatesPath = "Assets/_Game/Settings/MyeongjiHazardCandidatesExpanded.asset";
        private const string PrefabPath = "Assets/_Game/Prefabs/Hazards/DeliveryRobot.prefab";
        private const string ShotPath = @"C:\UnityWork\ucheck-logs\shots\robot_grab.png";
        private const string TestSave = "robot_check_save.json", PlayerSave = "save.json";
        private const string RobotAlert = "⚠ 경쟁사 배달 로봇이 거리에 합류했습니다";
        // 레퍼런스조사_패러디.md 6절: robots on days 1..13, whole map (the planner scales by the open zones).
        private static readonly int[] RobotsPerDay = { 0, 0, 0, 0, 2, 2, 3, 3, 3, 4, 4, 4, 5 };

        private sealed class Wait
        {
            public Func<bool> Done;
            public double Seconds;
            public string What;
        }

        private static int passed, failed;
        private static bool restored, finished;
        private static double due, waitEnds, finishBy;
        private static Wait waiting;
        private static readonly Stack<IEnumerator> routine = new Stack<IEnumerator>();
        private static readonly List<(int day, string text)> alerts = new List<(int, string)>();
        private static readonly List<GameObject> staged = new List<GameObject>();
        private static readonly HashSet<TrafficPedestrian> triedWalkers = new HashSet<TrafficPedestrian>();
        private static DeliverySession session;
        private static RiderMotor rider;
        private static RoadNetwork roads;
        private static PedestrianNetwork walks;

        static RobotCheck()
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
            var settings = AssetDatabase.LoadAssetAtPath<HazardSpawnSettings>(SettingsPath);
            var kind = settings != null ? settings.Kinds.FirstOrDefault(k => k.type == "robot") : null;
            var days = new int[RobotsPerDay.Length];
            for (int day = 1; day <= days.Length; day++) days[day - 1] = kind == null || day < kind.unlockDay ? 0 : kind.Count(day);
            Check(kind != null && kind.prefab != null && kind.role == HazardRole.Object && kind.unlockDay == 5 && days.SequenceEqual(RobotsPerDay),
                $"RobotUnlocksDay5(표): 넓은 명지 배치 설정에 robot, 1~13일차 {string.Join(",", days)} (기대 {string.Join(",", RobotsPerDay)})");
            var candidates = AssetDatabase.LoadAssetAtPath<HazardCandidates>(CandidatesPath);
            int spots = candidates != null ? candidates.Candidates.Count(c => c.type == "robot") : 0;
            int hydrants = candidates != null ? candidates.Candidates.Count(c => c.type == "hydrant") : 0;
            Check(spots > 0 && spots == hydrants, $"로봇 후보 자리 {spots}곳 (소화전 인도 자리 {hydrants}곳과 같음)");

            var day1 = NewHazardAlert.Messages(settings, 1);
            var day2 = NewHazardAlert.Messages(settings, 2);
            var day4 = NewHazardAlert.Messages(settings, 4);
            var day5 = NewHazardAlert.Messages(settings, 5);
            var day6 = NewHazardAlert.Messages(settings, 6);
            Check(day5.Contains(RobotAlert) && !day4.Contains(RobotAlert) && !day6.Contains(RobotAlert),
                $"AlertOnFirstDayOnly(규칙): 5일차 [{string.Join(" / ", day5)}], 4일차 {day4.Count}개, 6일차 {day6.Count}개");
            Check(day2.Contains("⚠ 오늘부터 타이어 출몰 주의!") && day1.Count == 0,
                $"다른 사건은 「⚠ 오늘부터 이름 출몰 주의!」: 2일차 [{string.Join(" / ", day2)}], 1일차 {day1.Count}개(처음부터 있던 거리)");
            VisualChecks();
        }

        // The look lives under one child, Visual. Swapping the model there must leave the behaviour whole.
        private static void VisualChecks()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var hazard = prefab != null ? prefab.GetComponent<DeliveryRobotHazard>() : null;
            var visual = prefab != null ? prefab.transform.Find("Visual") : null;
            Check(hazard != null && visual != null && visual.GetComponentsInChildren<Renderer>(true).Length > 0,
                "프리팹: DeliveryRobotHazard + 겉모습 자식 「Visual」 아래 내려받은 모델");
            if (hazard == null || visual == null) return;
            var inside = new List<string>();
            var data = new SerializedObject(hazard);
            for (var property = data.GetIterator(); property.NextVisible(true);)
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference || property.name == "m_Script"
                    || property.propertyPath == "visual" || property.propertyPath.StartsWith("wheels")) continue;
                var target = property.objectReferenceValue is Component component ? component.transform
                    : property.objectReferenceValue is GameObject go ? go.transform : null;
                if (target != null && target.IsChildOf(visual)) inside.Add(property.propertyPath);
            }
            Check(inside.Count == 0, "판정 부품(집게팔 출발점·집게·예고선)은 Visual 밖: " + (inside.Count == 0 ? "모두 밖" : "안에 있음 " + string.Join(", ", inside)));
            var copy = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var swapped = copy.transform.Find("Visual");
                for (int i = swapped.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(swapped.GetChild(i).gameObject);
                Check(copy.GetComponent<DeliveryRobotHazard>().HasMechanism, "Visual 아래 모델을 지워도 판정 부품이 그대로 (모델만 갈아 끼울 수 있음)");
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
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
                    finishBy = Now + 600d;
                    NewHazardAlert.Shown += OnAlert;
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
                Finish();
            }
        }

        private static IEnumerator Run()
        {
            yield return LoadRun(4);
            Check(session.Progress.Day == 4 && RobotSlots() == 0, $"RobotUnlocksDay5(실제 배치): 4일차 로봇 {RobotSlots()}대");
            StartDayNow();
            yield return 1.5;
            Check(!AlertSeen(4), $"4일차 시작: 로봇 알림 없음 (이날 새 사건 알림 {AlertsOn(4)}개)");
            yield return NextDay();
            int robots = RobotSlots();
            Check(session.Progress.Day == 5 && robots >= 1, $"RobotUnlocksDay5(실제 배치): 5일차 로봇 {robots}대 (전체 지도 2대를 열린 구역 비율로)");
            StartDayNow();
            yield return Until(() => AlertSeen(5), 3, "5일차 로봇 알림");
            Check(AlertSeen(5), $"AlertOnFirstDayOnly: 5일차 시작에 폰 알림 「{RobotAlert}」 (이날 새 사건 알림 {AlertsOn(5)}개)");
            yield return StageTestScene();
            yield return GrabPullsRider();
            yield return PedestrianInFrontTakesGrab();
            ClearStaged();
            yield return NextDay();
            Check(session.Progress.Day == 6 && RobotSlots() >= 1, $"6일차에도 로봇 {RobotSlots()}대");
            StartDayNow();
            yield return 2.0;
            Check(!AlertSeen(6), $"AlertOnFirstDayOnly: 6일차 시작에는 로봇 알림 없음 (이날 새 사건 알림 {AlertsOn(6)}개)");
        }

        private static IEnumerator LoadRun(int day)
        {
            yield return Until(() => SceneController.Instance != null && !SceneController.IsLoading
                && UnityEngine.Object.FindFirstObjectByType<DeliverySession>() != null, 180, "장면 준비");
            var current = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            Application.runInBackground = true;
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

        // The working day starts when the rider leaves home; the check starts it where the rider stands.
        private static void StartDayNow()
        {
            if (session.HasDayStarted) return;
            typeof(DeliverySession).GetMethod("StartDay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(session, null);
        }

        // Only staged hazards from here on, and no phone or food drop from the staged accidents.
        private static IEnumerator StageTestScene()
        {
            roads = UnityEngine.Object.FindFirstObjectByType<RoadNetwork>();
            walks = UnityEngine.Object.FindFirstObjectByType<PedestrianNetwork>();
            var planner = UnityEngine.Object.FindFirstObjectByType<HazardPlanner>();
            if (planner != null) planner.gameObject.SetActive(false);
            SetSerialized(rider.GetComponent<RiderPhoneRecovery>(), "phoneDropChance", 0f);
            SetSerialized(session, "accidentFoodDropChance", 0f);
            yield return 0.3;
        }

        private static IEnumerator GrabPullsRider()
        {
            if (!FindLane(rider.transform.position, out var robotAt, out var riderAt))
            {
                Check(false, "GrabPullsRider: 열린 구역에 곧고 막힘 없는 인도 10m를 못 찾음");
                yield break;
            }
            var along = Flat(riderAt - robotAt).normalized;
            Teleport(riderAt, -along);
            yield return 1.0; // the follow camera settles behind the rider, facing the robot
            var robot = SpawnRobot(robotAt, along);
            yield return Until(() => robot.Current == DeliveryRobotHazard.State.Aim, 2, "로봇 조준");
            float aimStarted = Time.time;
            Check(robot.Current == DeliveryRobotHazard.State.Aim && robot.WarningShown && robot.WarningLength >= 9.5f,
                $"예고: 로봇이 멈춰 서서 빨간 예고선 {robot.WarningLength:0.0}m (라이더까지 {Vector3.Distance(robotAt, riderAt):0.0}m)");
            yield return 0.3;
            // From above and beside the rider (the open side), looking down the line at the robot.
            var beside = Vector3.Cross(Vector3.up, along);
            var eye = riderAt + along * 1.5f + beside * 2f + Vector3.up * 2.6f;
            if (!Clear(riderAt, eye - Vector3.up)) eye = riderAt + along * 1.5f - beside * 2f + Vector3.up * 2.6f;
            Capture(eye, Vector3.Lerp(riderAt, robotAt, 0.8f) + Vector3.up * 0.3f);
            Check(File.Exists(ShotPath) && new FileInfo(ShotPath).Length > 10000, "예고선과 로봇 캡처: " + ShotPath);
            yield return Until(() => rider.IsMonkeyCarried, 2, "집게에 잡힘");
            Check(rider.IsMonkeyCarried && robot.LastCaught == rider,
                $"GrabPullsRider: 예고 {Time.time - aimStarted:0.00}초 뒤 집게팔이 직선으로 날아가 라이더를 잡음");
            float startGap = Flat(rider.transform.position - robot.FrontPoint).magnitude;
            yield return Until(() => robot.Current == DeliveryRobotHazard.State.Stun || !rider.IsMonkeyCarried, 1.5, "끌려옴");
            float arrived = Flat(rider.transform.position - robot.FrontPoint).magnitude, stunStarted = Time.time;
            // A moment into the stun: the pull's last step has been applied and the rider is held still.
            yield return 0.15;
            float gap = Flat(rider.transform.position - robot.FrontPoint).magnitude;
            Check(robot.Current == DeliveryRobotHazard.State.Stun && rider.IsMonkeyCarried && arrived <= 1f && gap <= 1f && rider.HorizontalSpeed < 1f,
                $"GrabPullsRider: 로봇 앞으로 끌려옴 {startGap:0.0}m → {arrived:0.00}m, 기절 {Time.time - stunStarted:0.00}초째 그 자리 {gap:0.00}m·속도 {rider.HorizontalSpeed:0.0}m/s");
            yield return Until(() => rider.ReactionState == RiderReactionState.Airborne, 1.5, "띄워짐");
            Check(rider.ReactionState == RiderReactionState.Airborne && !rider.IsMonkeyCarried,
                $"기절 {Time.time - stunStarted:0.00}초 뒤 위로 띄워짐 (원본 기절 0.65초)");
        }

        private static IEnumerator PedestrianInFrontTakesGrab()
        {
            ClearStaged();
            yield return Until(() => rider.ReactionState == RiderReactionState.Normal && !rider.IsRecovering && !rider.IsCarried, 8, "일어나기");
            for (int attempt = 1; attempt <= 8; attempt++)
            {
                var person = NearestWalker(rider.transform.position);
                if (person == null) { yield return 0.5; continue; }
                triedWalkers.Add(person);
                var before = person.transform.position;
                yield return 0.25;
                var step = Flat(person.transform.position - before);
                if (person.IsFlying || step.magnitude < 0.1f) continue;
                var along = step.normalized;
                var at = person.transform.position;
                if (!Ground(at - along * 3f, out var robotAt) || !Ground(at + along * 7f, out var riderAt) || !Clear(robotAt, riderAt)) continue;
                Teleport(riderAt, -along);
                var robot = SpawnRobot(robotAt, along);
                yield return Until(() => robot.LastCaught != null, 3, "집게가 사람을 잡음");
                var toward = Flat(robot.transform.position - person.transform.position);
                Check(robot.LastCaught == person && person.IsFlying && Vector3.Dot(person.FlightVelocity, toward) > 0f && !rider.IsCarried,
                    $"PedestrianInFrontTakesGrab: 사이의 행인이 대신 끌려감 (잡힌 것 {(robot.LastCaught != null ? robot.LastCaught.name : "없음")}, "
                    + $"행인 날아가는 속도 {person.FlightVelocity.magnitude:0.0}m/s 로봇 쪽 {Vector3.Dot(person.FlightVelocity.normalized, toward.normalized):0.00}, 라이더 잡힘 {rider.IsCarried})");
                yield break;
            }
            Check(false, "PedestrianInFrontTakesGrab: 앞뒤로 땅이 이어진 걷는 행인을 못 찾음");
        }

        // A straight, open 10 m of sidewalk near the rider with nothing standing in it and no walker close by.
        private static bool FindLane(Vector3 near, out Vector3 robotAt, out Vector3 riderAt)
        {
            robotAt = riderAt = Vector3.zero;
            float best = float.PositiveInfinity;
            for (int p = 0; p < walks.PathCount; p++)
            {
                var lane = walks.Path(p);
                if (lane.connector || lane.length < 16f) continue;
                for (float d = 2f; d + 12f < lane.length; d += 4f)
                {
                    walks.Sample(p, d, out var a, out var ahead);
                    walks.Sample(p, d + 10f, out var b, out var ahead2);
                    float distance = (a - near).sqrMagnitude;
                    if (distance >= best || Vector3.Angle(ahead, ahead2) > 8f || Vector3.Angle(Flat(b - a), ahead) > 8f
                        || !OpenZone(a) || !OpenZone(b) || !Ground(a, out var ga) || !Ground(b, out var gb) || !Clear(ga, gb) || WalkerNear(ga, gb)) continue;
                    best = distance;
                    robotAt = ga;
                    riderAt = gb;
                }
            }
            return best < float.PositiveInfinity;
        }

        private static TrafficPedestrian NearestWalker(Vector3 origin)
        {
            TrafficPedestrian best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var person in walks.Pedestrians)
            {
                if (person == null || triedWalkers.Contains(person) || !person.isActiveAndEnabled || person.IsFlying || person.BodyResistance > 1.01f
                    || person.Anger != null && person.Anger.IsAngry || !OpenZone(person.transform.position)) continue;
                float distance = (person.transform.position - origin).sqrMagnitude;
                if (distance < bestDistance) { bestDistance = distance; best = person; }
            }
            return best;
        }

        private static bool WalkerNear(Vector3 a, Vector3 b)
        {
            foreach (var person in walks.Pedestrians)
            {
                if (person == null || !person.isActiveAndEnabled) continue;
                var p = Flat(person.transform.position - a);
                var line = Flat(b - a);
                float t = Mathf.Clamp01(Vector3.Dot(p, line) / Mathf.Max(0.0001f, line.sqrMagnitude));
                if ((p - line * t).sqrMagnitude < 9f) return true;
            }
            return false;
        }

        // Nothing fixed between the two points at chest height (moving bodies are not walls).
        private static bool Clear(Vector3 a, Vector3 b)
        {
            var from = a + Vector3.up;
            var delta = b + Vector3.up - from;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody == null) return false;
            return true;
        }

        private static bool Ground(Vector3 near, out Vector3 point)
        {
            point = near;
            if (!Physics.Raycast(near + Vector3.up * 1.5f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)
                || hit.rigidbody != null || hit.normal.y < 0.8f) return false;
            point = hit.point;
            return true;
        }

        private static bool OpenZone(Vector3 point) => session.ZoneMap == null || session.IsZoneOpen(session.ZoneMap.ZoneAt(point));

        // The real prefab, set up the way the hazard planner does it (Place before it wakes), without a slot.
        private static DeliveryRobotHazard SpawnRobot(Vector3 feet, Vector3 forward)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ?? throw new Exception("DeliveryRobot 프리팹 없음");
            var holder = new GameObject("RobotCheckStaging");
            holder.SetActive(false);
            var rotation = Quaternion.LookRotation(Flat(forward));
            var made = UnityEngine.Object.Instantiate(prefab, feet, rotation, holder.transform);
            made.name = "Check_DeliveryRobot";
            var spot = new HazardCandidate { type = DeliveryRobotHazard.Type, position = feet, rotation = rotation, halfWidth = 4f, side = 1 };
            foreach (var placed in made.GetComponents<IPlacedHazard>()) placed.Place(session, roads, spot);
            made.transform.SetParent(null, true);
            made.SetActive(true);
            UnityEngine.Object.Destroy(holder);
            staged.Add(made);
            return made.GetComponent<DeliveryRobotHazard>();
        }

        private static void ClearStaged()
        {
            foreach (var made in staged) if (made != null) UnityEngine.Object.Destroy(made);
            staged.Clear();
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
        }

        // The main camera at 1920×1080 from the given eye for this one render (the follow camera keeps its own view), world only.
        private static void Capture(Vector3 eye, Vector3 lookAt)
        {
            var camera = Camera.main;
            if (camera == null) return;
            var view = camera.transform;
            var (savedPosition, savedRotation) = (view.position, view.rotation);
            view.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
            Directory.CreateDirectory(Path.GetDirectoryName(ShotPath));
            if (File.Exists(ShotPath)) File.Delete(ShotPath);
            var target = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                image.Apply();
                File.WriteAllBytes(ShotPath, image.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(image);
            }
            finally
            {
                view.SetPositionAndRotation(savedPosition, savedRotation);
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static int RobotSlots()
        {
            var planner = UnityEngine.Object.FindFirstObjectByType<HazardPlanner>();
            return planner == null ? 0 : planner.Slots.Count(slot => slot != null && slot.Type == DeliveryRobotHazard.Type);
        }

        private static void OnAlert(string text) => alerts.Add((session != null && session.Progress != null ? session.Progress.Day : 0, text));
        private static bool AlertSeen(int day) => alerts.Any(alert => alert.day == day && alert.text == RobotAlert);
        private static int AlertsOn(int day) => alerts.Count(alert => alert.day == day);

        private static void SetSerialized(UnityEngine.Object owner, string field, float value)
        {
            var data = new SerializedObject(owner);
            data.FindProperty(field).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Wait Until(Func<bool> done, double seconds, string what) => new Wait { Done = done, Seconds = seconds, What = what };
        private static double Now => EditorApplication.timeSinceStartup;
        private static Vector3 Flat(Vector3 value) => Vector3.ProjectOnPlane(value, Vector3.up);
        private static void Log(string line) => Debug.Log("[RobotCheck] " + line);

        private static bool Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Debug.Log($"[RobotCheck] {(ok ? "통과" : "실패")} · {what}");
            return ok;
        }

        private static void Finish()
        {
            if (finished) return;
            finished = true;
            EditorApplication.update -= Tick;
            NewHazardAlert.Shown -= OnAlert;
            ClearStaged();
            if (RunProgress.SaveFileName == TestSave) RunProgress.DeleteSave();
            RunProgress.SaveFileName = PlayerSave;
            SessionState.EraseBool(RunningKey);
            Log($"결과: 통과 {passed}, 실패 {failed}");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
            else EditorApplication.isPlaying = false;
        }
    }
}
