using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // events-trial smoke test: plays the expanded scene, places one of every pool type near the rider in turn,
    // puts the rider on it for a moment, and records errors per type. Not a balance test.
    // Batch: Unity -batchmode -executeMethod DeliveryRider.Editor.EventPackPlayCheck.Batch  (exit 0 = no errors)
    [InitializeOnLoad]
    public static class EventPackPlayCheck
    {
        private const string RunningKey = "EventPlayCheck.Running", OnlyKey = "EventPlayCheck.Only";
        // Entering Play Mode reloads scripts; this re-attaches the check afterwards.
        static EventPackPlayCheck()
        {
            if (!SessionState.GetBool(RunningKey, false)) return;
            only = SessionState.GetString(OnlyKey, "");
            Application.logMessageReceived += OnLog;
            startedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        private static readonly List<string> errors = new List<string>();
        private static readonly Dictionary<string, int> errorsByType = new Dictionary<string, int>();
        private static string current = "(startup)";
        private static int index = -1;
        private static double nextAt;
        private static double startedAt;
        private static List<VarietyEventPool.Entry> entries;
        private static GameObject spawned;
        private static string only;
        private static double settleUntil;
        private const double Window = 4.0, Settle = 1.2, MaxRecoveryWait = 5.0;

        public static void Batch()
        {
            SessionState.SetBool(RunningKey, true);
            SessionState.SetString(OnlyKey, Environment.GetEnvironmentVariable("EVENT_ONLY") ?? "");
            EditorSceneManager.OpenScene(EventPackInstaller.ScenePath, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (message.StartsWith("[EventPlay]")) return;
            // Unity's own search indexer and licensing client fail on a fresh batch editor; not game errors.
            if ((stack ?? "").Contains("UnityEditor.Search") || message.Contains("Licensing")) return;
            errors.Add($"[{current}] {message} | {stack?.Split('\n').FirstOrDefault()}");
            errorsByType[current] = errorsByType.TryGetValue(current, out int n) ? n + 1 : 1;
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - startedAt > 1200) { Finish("timeout"); return; }
            if (!EditorApplication.isPlaying) return;
            var planner = VarietyEventPlanner.Current;
            if (entries == null)
            {
                if (planner == null || now - startedAt < 6) return;
                var pool = AssetDatabase.LoadAssetAtPath<VarietyEventPool>(EventPackInstaller.PoolPath);
                entries = pool.Entries.Where(e => e != null && e.prefab != null && (string.IsNullOrEmpty(only) || e.type == only || e.archetype == only)).ToList();
                Debug.Log($"[EventPlay] planner placed {planner.TodaysTypes.Count} today ({planner.TodaysTypes.Distinct().Count()} types); testing {entries.Count} types");
                nextAt = now;
            }
            if (now < nextAt) return;
            // Between types let the rider get up and clear the 1 s re-hit guard, so the next type is not refused.
            if (spawned != null) { UnityEngine.Object.Destroy(spawned); spawned = null; settleUntil = now + Settle; }
            if (now < settleUntil) return;
            var motor = UnityEngine.Object.FindFirstObjectByType<RiderMotor>();
            if (motor != null && motor.IsRecovering && now < settleUntil + MaxRecoveryWait) return;
            index++;
            if (index >= entries.Count) { Finish("done"); return; }
            var entry = entries[index];
            current = entry.type;
            try { SpawnNearRider(entry); }
            catch (Exception e) { OnLog("spawn failed: " + e.Message, e.StackTrace, LogType.Exception); }
            nextAt = now + Window;
        }

        private static void SpawnNearRider(VarietyEventPool.Entry entry)
        {
            var session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            var hazards = UnityEngine.Object.FindFirstObjectByType<HazardPlanner>();
            var data = new SerializedObject(hazards);
            var candidates = (HazardCandidates)data.FindProperty("candidates").objectReferenceValue;
            var ground = (RoadNetwork)data.FindProperty("ground").objectReferenceValue;
            string from = string.IsNullOrEmpty(entry.candidateType) ? entry.type : entry.candidateType;
            var rider = session.Player;
            var open = new HazardZoneFilter(session.ZoneMap, session.IsZoneOpen);
            var spot = candidates.Candidates.Where(c => c.type == from && open.PointOpen(c.position))
                .OrderBy(c => (c.position - rider.position).sqrMagnitude).Skip(index % 5).FirstOrDefault();
            // Like the planner: instantiate under an inactive parent so Awake/OnEnable run only after Place (else events
            // that check their session in Awake switch themselves off and the check passes without running them).
            var staging = new GameObject("PlayCheckStaging");
            staging.SetActive(false);
            var obj = UnityEngine.Object.Instantiate(entry.prefab, spot.position, spot.rotation, staging.transform);
            foreach (var h in obj.GetComponents<IPlacedHazard>()) h.Place(session, ground, spot);
            var slot = obj.AddComponent<HazardSlot>();
            slot.Configure(entry.type, HazardRole.Object, 1, candidates.Routes(spot.spot));
            obj.SetActive(true);
            obj.transform.SetParent(null, true);
            UnityEngine.Object.Destroy(staging);
            spawned = obj;
            // Put the rider just before the event, then on it, so proximity and contact code both run.
            var body = rider.GetComponent<Rigidbody>();
            var back = spot.rotation * Vector3.back * 3f;
            body.position = spot.position + back + Vector3.up * 1.1f;
            body.linearVelocity = Vector3.zero;
            EditorApplication.delayCall += () => { if (body != null) body.position = spot.position + Vector3.up * 1.05f; };
        }

        private static void Finish(string why)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(RunningKey, false);
            Debug.Log($"[EventPlay] {why}: tested {Math.Max(0, index)} of {entries?.Count ?? 0}, errors {errors.Count}");
            foreach (var pair in errorsByType.OrderByDescending(p => p.Value)) Debug.Log($"[EventPlay] errors {pair.Key}: {pair.Value}");
            foreach (var line in errors.Take(80)) Debug.Log("[EventPlay] " + line);
            int code = errors.Count == 0 && why == "done" ? 0 : 1;
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        }
    }
}
