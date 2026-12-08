using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeliveryRider.Editor
{
    // events-calls batch check: plays the expanded scene and fakes ten calls on day 1 and ten on day 3 through the
    // session's public API (open the call screen, accept the first offer, stand at the shop and pick up, stand at the
    // door and deliver). For each call it logs what HazardPlanner drew: team and pool counts, how many lie within 7 m of
    // the route, the pool types, how many woke, and what was left once the call ended. Day 3 is reached by handing the
    // scene controller a day-3 run and reloading the scene. Nothing runs or logs outside this batch.
    // Batch: Unity -batchmode -executeMethod DeliveryRider.Editor.CallDrawPlayCheck.Batch  (exit 0 = criteria met, no errors)
    [InitializeOnLoad]
    public static class CallDrawPlayCheck
    {
        private const string RunningKey = "CallDrawCheck.Running";
        private const int Calls = 10, MinimumTypes = 25;
        private const float MinimumPoolShare = 0.6f;
        private static readonly int[] Days = { 1, 3 };

        private sealed class CallRecord
        {
            public int Call, Route, Team, TeamNear, Pool, PoolNear, Woke, Waiting, LeftAwake, LeftDrawn;
            public readonly List<string> PoolTypes = new List<string>(), TeamTypes = new List<string>();
            public float PoolShare => Team + Pool > 0 ? Pool / (float)(Team + Pool) : 0f;
            public float NearShare => Team + Pool > 0 ? (TeamNear + PoolNear) / (float)(Team + Pool) : 0f;
        }

        private static readonly List<string> errors = new List<string>();
        private static readonly List<string> failures = new List<string>();
        private static IEnumerator routine;
        private static double resumeAt, startedAt;

        static CallDrawPlayCheck()
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            Application.logMessageReceived += OnLog;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        public static void Batch()
        {
            SessionState.SetBool(RunningKey, true);
            EditorSceneManager.OpenScene(EventPackInstaller.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (message.StartsWith("[CallDraw]")) return;
            // Unity's own search indexer and licensing client fail on a fresh batch editor; not game errors.
            if ((stack ?? "").Contains("UnityEditor.Search") || message.Contains("Licensing")) return;
            errors.Add($"{message} | {stack?.Split('\n').FirstOrDefault()}");
        }

        // Runs the check as a coroutine on the editor loop: a yielded float waits that many seconds, null one tick.
        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - startedAt > 900) { failures.Add("timeout"); Finish(); return; }
            if (!EditorApplication.isPlaying || now < resumeAt) return;
            routine ??= Run();
            bool more;
            try { more = routine.MoveNext(); }
            catch (Exception e) { failures.Add("check crashed: " + e); more = false; }
            if (!more) { Finish(); return; }
            resumeAt = now + (routine.Current is float wait ? wait : 0f);
        }

        private static IEnumerator Run()
        {
            yield return 6f;
            foreach (int day in Days)
            {
                if (day > 1)
                {
                    StartDay(day);
                    yield return 8f;
                }
                var records = new List<CallRecord>();
                var effect = Object.FindFirstObjectByType<DayEffectDirector>()?.Today;
                Debug.Log($"[CallDraw] day {day} start: effect {(effect != null ? $"{effect.id} ({effect.label}) families {Biases(effect.archetypeBias)} types {Biases(effect.typeBias)}" : "none")}; {Places(Object.FindFirstObjectByType<HazardPlanner>())}");
                // Team meteor (KSJ, 운석): its warning starts now so it strikes during this day's calls, beside the call draw.
                var meteor = Object.FindFirstObjectByType<MeteorStrikeEvent>();
                bool warned = meteor != null && meteor.StrikeNow();
                var dayPlanner = Object.FindFirstObjectByType<HazardPlanner>();
                int dancers = dayPlanner == null ? 0 : dayPlanner.Slots.Count(s => s != null && s.Type == SkyDancerHazard.Type);
                Debug.Log($"[CallDraw] day {day} meteor warning {(meteor == null ? "no meteor event" : warned ? "started" : "refused")} ({meteor?.Status}); sky dancers {dancers}");
                if (meteor == null || !warned) failures.Add($"day {day}: meteor warning did not start");
                for (int call = 1; call <= Calls; call++)
                {
                    var record = new CallRecord { Call = call };
                    var steps = OneCall(day, record);
                    while (steps.MoveNext()) yield return steps.Current;
                    records.Add(record);
                }
                Summarize(day, records);
                Debug.Log($"[CallDraw] day {day} meteor after calls: {meteor?.Status}");
                if (warned && !meteor.HasStruckToday) failures.Add($"day {day}: meteor warned but never struck");
            }
        }

        private static IEnumerator OneCall(int day, CallRecord record)
        {
            var session = Object.FindFirstObjectByType<DeliverySession>();
            var planner = Object.FindFirstObjectByType<HazardPlanner>();
            var rider = session.Player;
            for (double until = EditorApplication.timeSinceStartup + 20; !session.CanOpenCall; )
            {
                if (EditorApplication.timeSinceStartup > until) { failures.Add($"day {day} call {record.Call}: call screen never opened (stage {session.Stage}, phone {session.HasPhone})"); yield break; }
                if (!session.HasPhone) Put(rider, rider.GetComponent<RiderPhoneRecovery>().DroppedPosition);
                yield return 0.3f;
            }
            session.OpenCall();
            if (session.Candidates.Count == 0 || !session.TryAcceptOrder(session.Candidates[0])) { failures.Add($"day {day} call {record.Call}: no call accepted"); yield break; }
            var order = session.ActiveOrder;
            record.Route = order.ShopIndex * session.RouteTable.DoorCount + order.DoorIndex;
            // The draw happens as the call is accepted.
            foreach (var slot in planner.Slots)
            {
                if (slot == null || slot.Role != HazardRole.Trigger || !slot.Selected) continue;
                bool near = slot.IsOnRoute(record.Route);
                if (slot.Variety != null) { record.Pool++; if (near) record.PoolNear++; record.PoolTypes.Add(slot.Type); }
                else { record.Team++; if (near) record.TeamNear++; record.TeamTypes.Add(slot.Type); }
            }

            var deliver = Deliver(day, record, session, order);
            while (deliver.MoveNext()) yield return deliver.Current;

            yield return 1f;
            foreach (var slot in planner.Slots)
            {
                if (slot == null || slot.Variety == null) continue;
                if (slot.gameObject.activeSelf) record.LeftAwake++;
                if (slot.Selected) record.LeftDrawn++;
            }
            Debug.Log($"[CallDraw] day {day} call {record.Call:00} route {record.Route}: team {record.Team} (route {record.TeamNear}) + pool {record.Pool} (route {record.PoolNear})"
                + $" -> pool {record.PoolShare:P0}, route {record.NearShare:P0}; woke {record.Woke}, waiting out of sight {record.Waiting};"
                + $" after the call {record.LeftAwake} pool left in view, {record.LeftDrawn} still drawn | pool: {string.Join(", ", record.PoolTypes)} | team: {string.Join(", ", record.TeamTypes)}");
        }

        // Stand at the shop and pick up, give the drawn hazards a moment to wake, then stand at the door and deliver.
        // A knock-down, a dropped phone or stolen food only delays a step; each step gives up after 20 s.
        private static IEnumerator Deliver(int day, CallRecord record, DeliverySession session, DeliveryOrderOffer order)
        {
            var rider = session.Player;
            var planner = Object.FindFirstObjectByType<HazardPlanner>();
            for (double until = EditorApplication.timeSinceStartup + 20; session.Stage != DeliveryStage.Carrying; )
            {
                if (EditorApplication.timeSinceStartup > until) { failures.Add($"day {day} call {record.Call}: never picked up (stage {session.Stage})"); yield break; }
                Put(rider, order.PickupPoint.position);
                yield return 0.25f;
                session.TryPickup();
            }
            yield return 1.5f;
            foreach (var slot in planner.Slots)
            {
                if (slot == null || slot.Variety == null || !slot.Selected) continue;
                if (slot.IsLive) record.Woke++;
                else record.Waiting++;
            }
            if (record.Call == 5) Ignite(day, planner);
            for (double until = EditorApplication.timeSinceStartup + 20; session.ActiveOrder == order; )
            {
                if (EditorApplication.timeSinceStartup > until) { failures.Add($"day {day} call {record.Call}: never delivered (stage {session.Stage})"); yield break; }
                bool carrying = session.Stage == DeliveryStage.Carrying;
                Put(rider, carrying ? order.DestinationPoint.position : order.PickupPoint.position);
                yield return 0.25f;
                if (carrying) session.TryDeliver(order.Recipient);
                else session.TryPickup();
            }
        }

        // The planner's hit handler, as a hit by one of this call's pool events would run it: something new should
        // be drawn within the ignite radius (the ignite chance is 0.8, so a few tries).
        private static void Ignite(int day, HazardPlanner planner)
        {
            var from = planner.Slots.FirstOrDefault(s => s != null && s.Variety != null && s.Selected && s.IsLive)
                ?? planner.Slots.FirstOrDefault(s => s != null && s.Variety != null && s.Selected);
            if (from == null) { failures.Add($"day {day}: no pool event to ignite from"); return; }
            var hit = typeof(HazardPlanner).GetMethod("OnRiderHazardHit", BindingFlags.Instance | BindingFlags.NonPublic);
            var before = new HashSet<HazardSlot>(planner.Slots.Where(s => s != null && s.Selected));
            for (int attempt = 1; attempt <= 6; attempt++)
            {
                hit.Invoke(planner, new object[] { from });
                var lit = planner.Slots.FirstOrDefault(s => s != null && s.Selected && !before.Contains(s));
                if (lit == null) continue;
                float distance = Vector3.ProjectOnPlane(lit.transform.position - from.transform.position, Vector3.up).magnitude;
                Debug.Log($"[CallDraw] day {day} ignite from {from.Type}: {(lit.Variety != null ? "pool" : "team")} {lit.Type} at {distance:0.0} m (try {attempt})");
                return;
            }
            failures.Add($"day {day}: ignite from {from.Type} lit nothing in 6 tries");
        }

        private static void Summarize(int day, List<CallRecord> records)
        {
            int repeats = 0;
            var repeated = new List<string>();
            for (int i = 1; i < records.Count; i++)
                foreach (var type in records[i].PoolTypes.Intersect(records[i - 1].PoolTypes)) { repeats++; repeated.Add($"{type}@{records[i].Call}"); }
            var types = records.SelectMany(r => r.PoolTypes).Distinct().Count();
            int pool = records.Sum(r => r.Pool), team = records.Sum(r => r.Team), near = records.Sum(r => r.PoolNear + r.TeamNear);
            float lowest = records.Count > 0 ? records.Min(r => r.PoolShare) : 0f;
            Debug.Log($"[CallDraw] day {day} summary: {records.Count} calls, pool {pool} / team {team} -> pool {(pool + team > 0 ? pool / (float)(pool + team) : 0f):P0} (lowest call {lowest:P0}),"
                + $" route {(pool + team > 0 ? near / (float)(pool + team) : 0f):P0}, {types} pool types, same type in back-to-back calls {repeats}{(repeats > 0 ? " (" + string.Join(", ", repeated) + ")" : "")},"
                + $" woke {records.Sum(r => r.Woke)} / waiting {records.Sum(r => r.Waiting)}, left drawn after calls {records.Sum(r => r.LeftDrawn)}");
            if (records.Count < Calls) failures.Add($"day {day}: only {records.Count} calls");
            if (lowest < MinimumPoolShare) failures.Add($"day {day}: a call's pool share {lowest:P0} < {MinimumPoolShare:P0}");
            if (types < MinimumTypes) failures.Add($"day {day}: {types} pool types < {MinimumTypes}");
            if (records.Sum(r => r.LeftDrawn) > 0) failures.Add($"day {day}: pool events still drawn after their call");
        }

        // A day-3 run in the scene controller, then the scene again (as the next-day load does).
        private static void StartDay(int day)
        {
            var controller = SceneController.Instance != null ? SceneController.Instance : new GameObject("CallDrawSceneController").AddComponent<SceneController>();
            var session = Object.FindFirstObjectByType<DeliverySession>();
            controller.Progress = new RunProgress(day, session != null && session.Economy != null ? session.Economy.StartingDebt : 0);
            EditorSceneManager.LoadSceneInPlayMode(EventPackInstaller.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        }

        private static void Put(Transform rider, Vector3 at)
        {
            var to = at + Vector3.up * 1.05f;
            var body = rider.GetComponent<Rigidbody>();
            if (body != null) { body.position = to; body.linearVelocity = Vector3.zero; }
            rider.position = to;
        }

        // The day's pool places by type, read from the planner (private: this check only).
        private static string Places(HazardPlanner planner)
        {
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            var pool = typeof(HazardPlanner).GetField("varietyPool", Private)?.GetValue(planner);
            var byType = typeof(HazardPlanner).GetField("varietyPlaces", Private)?.GetValue(planner) as Dictionary<string, List<int>>;
            if (pool == null) return "pool not handed to the planner";
            return byType == null ? "no pool places" : $"pool places {byType.Values.Sum(l => l.Count)} ({string.Join(", ", byType.Select(p => p.Key + " " + p.Value.Count))})";
        }

        private static string Biases(IEnumerable<DayEffectSet.Bias> biases)
        {
            var list = biases?.Where(b => !string.IsNullOrEmpty(b.key)).Select(b => $"{b.key} x{b.factor:0.##}").ToList();
            return list == null || list.Count == 0 ? "-" : string.Join(" ", list);
        }

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(RunningKey, false);
            Debug.Log($"[CallDraw] errors {errors.Count}, failed criteria {failures.Count}");
            foreach (var line in failures) Debug.Log("[CallDraw] FAIL " + line);
            foreach (var line in errors.Take(60)) Debug.Log("[CallDraw] ERROR " + line);
            int code = errors.Count == 0 && failures.Count == 0 ? 0 : 1;
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }
    }
}
