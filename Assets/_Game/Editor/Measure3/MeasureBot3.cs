using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryRider.Editor
{
    // Plays whole days like a simple player: open the call screen, take one of the two calls (seeded), run to the shop,
    // run to the door and punch the recipient, again until the day closes, finish the carried order in overtime, stop at
    // settlement. Movement goes through RiderMotor's private input field (no OS input; the input map is blocked).
    // Unity 6 refuses AddComponent for a MonoBehaviour from an Editor folder, so the bot is a plain object called from
    // the player loop (MeasureLoop3): its fixed step runs before every script's FixedUpdate, its frame before Update.
    // This file: the run loop (load a start day, play it, write it). Drive and Track partials hold the rest.
    public sealed partial class MeasureBot3
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo MovementField = Field(typeof(RiderMotor), "movement");
        private static readonly FieldInfo AirMovementField = Field(typeof(RiderMotor), "airMovement");
        private static readonly FieldInfo ViewField = Field(typeof(RiderMotor), "view");
        // Optional (null when a later build renames them): only for labels, the camera and the dog variant.
        private static readonly FieldInfo ZoneHopField = typeof(RiderMotor).GetField("zoneHopping", Any);
        private static readonly FieldInfo MonkeyOwnerField = typeof(RiderMotor).GetField("monkeyOwner", Any);
        private static readonly MethodInfo PunchMethod = typeof(RiderMotor).GetMethod("TryPunch", Any) ?? throw new MissingMethodException("RiderMotor.TryPunch");
        private static readonly MethodInfo RestoreMethod = typeof(RiderMotor).GetMethod("RestoreSafePosition", Any) ?? throw new MissingMethodException("RiderMotor.RestoreSafePosition");
        private static readonly FieldInfo CameraYawField = typeof(ThirdPersonCamera).GetField("yaw", Any);
        private static readonly FieldInfo PlannerRandomField = typeof(HazardPlanner).GetField("randomEachRun", Any);
        private static readonly FieldInfo PlannerSeedField = typeof(HazardPlanner).GetField("seed", Any);
        private static readonly FieldInfo LimitRunSpeedField = typeof(DeliveryEconomySettings).GetField("runSpeed", Any);

        private MeasureConfig3 config;
        private DeliverySession session;
        private RiderMotor rider;
        private Rigidbody body;
        private CapsuleCollider capsule;
        private RiderPhoneRecovery phone;
        private ThirdPersonCamera followCamera;
        private MeteorStrikeEvent meteor;
        private PoliceCrackdownEvent police;
        private MeasureRoute3 route;
        private Transform proxy;
        private MeasureDayRecord3 record;
        private System.Random choice;
        private bool driving;
        private double runStartedReal, runStartedGame;
        private long startStars;
        private int botErrors;

        private static FieldInfo Field(Type type, string name) => type.GetField(name, Any) ?? throw new MissingFieldException(type.Name, name);

        private readonly Stack<IEnumerator> routine = new Stack<IEnumerator>();

        public MeasureBot3() => routine.Push(Body());

        // One player-loop frame: advance the run routine to its next yield, then the per-frame controls. Nested routines
        // run by hand so any failure inside them ends the batch with a non-zero code.
        public void OnFrame()
        {
            if (!Application.isPlaying) return;
            while (routine.Count > 0)
            {
                var top = routine.Peek();
                bool next;
                object value = null;
                try { next = top.MoveNext(); if (next) value = top.Current; }
                catch (Exception failure)
                {
                    Debug.LogError("[Measure3] FAIL " + failure);
                    routine.Clear();
                    MeasureRunner3.Finish(1);
                    return;
                }
                if (!next) { routine.Pop(); continue; }
                if (value is IEnumerator nested) { routine.Push(nested); continue; }
                break;
            }
            FrameControls();
        }

        private IEnumerator Body()
        {
            config = MeasureConfig3.FromArgs();
            // Its own save file, as the editor checks: the player's save.json stays untouched and no opening or day 1
            // guide window (12/11, it waits for a click) holds the bot back.
            RunProgress.SaveFileName = "measure_save.json";
            Application.runInBackground = true;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            // One physics step per rendered frame, independent of wall time: the simulation is the game at 1x,
            // only as fast as the machine allows. -measureTimeScale multiplies on top while the game runs at 1.
            Time.captureDeltaTime = config.Realtime ? 0f : Time.fixedDeltaTime;
            yield return WaitFor(() => SceneController.Instance != null && !SceneController.IsLoading
                && UnityEngine.Object.FindFirstObjectByType<DeliverySession>() != null, 600, "first scene load");
            var first = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            var economy = first.Economy;
            long debt = economy != null ? economy.StartingDebt : 0;
            // Inline skates are optional API (gone in the growth branch): read and set them only if they exist.
            var saleDay = economy != null ? economy.GetType().GetProperty("InlineSaleDay") : null;
            int inlineDay = saleDay != null ? (int)saleDay.GetValue(economy) : int.MaxValue;
            int failures = 0, runs = 0;
            foreach (int day in config.Days)
                for (int seed = config.SeedStart; seed < config.SeedStart + config.Seeds; seed++)
                {
                    bool inline = config.Inline == "on" || config.Inline == "auto" && day >= inlineDay;
                    yield return Load(day, seed, debt, inline);
                    yield return Play();
                    Write();
                    runs++;
                    if (!record.settled) failures++;
                }
            Debug.Log($"[Measure3] DONE {runs} runs, {failures} not settled, out {config.OutPath}");
            MeasureRunner3.Finish(failures == 0 ? 0 : 5);
        }

        private IEnumerator Load(int day, int seed, long debt, bool inline)
        {
            var controller = SceneController.Instance;
            var progress = new RunProgress(day, debt);
            var inlineSetter = typeof(RunProgress).GetProperty("HasInline")?.GetSetMethod(true);
            bool inlineApplied = inline && inlineSetter != null;
            if (inlineApplied) inlineSetter.Invoke(progress, new object[] { true });
            else if (inline) Debug.LogWarning("[Measure3] -measureInline asked for inline skates, but this build has no RunProgress.HasInline; skipped");
            controller.Progress = progress;
            int hazardSeed = seed * 1009 + day;
            void Seeded(Scene scene, LoadSceneMode mode)
            {
                SceneManager.sceneLoaded -= Seeded;
                foreach (var planner in UnityEngine.Object.FindObjectsByType<HazardPlanner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (PlannerRandomField == null || PlannerSeedField == null) { Debug.LogWarning("[Measure3] HazardPlanner seed fields not found: hazards are not seeded"); continue; }
                    PlannerRandomField.SetValue(planner, false);
                    PlannerSeedField.SetValue(planner, hazardSeed);
                }
            }
            SceneManager.sceneLoaded += Seeded;
            UnityEngine.Random.InitState(seed * 7919 + day * 31);
            Debug.Log($"[Measure3] load day {day} seed {seed} inline {inline} hazardSeed {hazardSeed} plan {config.Plan} jumpDogs {config.JumpDogs}");
            controller.NextScene(ESceneType.GameScene);
            yield return WaitFor(() => !SceneController.IsLoading && SceneController.Instance != null
                && UnityEngine.Object.FindFirstObjectByType<DeliverySession>() is DeliverySession found && found.Progress == progress, 600, $"day {day} load");
            yield return null;
            yield return null;
            Prepare(day, seed, hazardSeed, inline, inlineApplied);
        }

        private void Prepare(int day, int seed, int hazardSeed, bool inline, bool inlineApplied)
        {
            session = UnityEngine.Object.FindFirstObjectByType<DeliverySession>();
            rider = session.Player.GetComponent<RiderMotor>();
            body = rider.GetComponent<Rigidbody>();
            capsule = rider.GetComponent<CapsuleCollider>();
            phone = rider.GetComponent<RiderPhoneRecovery>();
            // No keyboard or mouse reaches the rider; the bot writes the input field instead.
            rider.SetInputBlocked(true);
            proxy = new GameObject("MeasureView3").transform;
            proxy.rotation = rider.transform.rotation;
            ViewField.SetValue(rider, proxy);
            followCamera = UnityEngine.Object.FindFirstObjectByType<ThirdPersonCamera>();
            if (!config.Render)
                foreach (var lens in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) lens.cullingMask = 0;
            meteor = UnityEngine.Object.FindFirstObjectByType<MeteorStrikeEvent>();
            police = UnityEngine.Object.FindFirstObjectByType<PoliceCrackdownEvent>();
            if (police != null && !config.Police) { police.enabled = false; police = null; }
            route = MeasureRoute3.Create(session);
            choice = new System.Random(seed * 104729 + day);
            startStars = session.Progress.Stars;
            var economy = session.Economy;
            record = new MeasureDayRecord3
            {
                day = day, seed = seed, hazardSeed = hazardSeed, inlineRequested = inline, inlineApplied = inlineApplied, riderSpeed = rider.Speed,
                limitRunSpeed = economy != null && LimitRunSpeedField != null ? (float)LimitRunSpeedField.GetValue(economy) : 0f,
                timeScale = config.TimeScale, realtime = config.Realtime, plan = config.Plan, jumpDogs = config.JumpDogs, fight = config.Fight, police = police != null, openZones = session.OpenZones.ToArray(), dayLength = session.DayLengthSeconds,
            };
            ApplyPlan();
            var planner = UnityEngine.Object.FindFirstObjectByType<HazardPlanner>();
            if (planner != null)
                foreach (var slot in planner.Slots)
                    if (slot != null && slot.gameObject.activeSelf) MeasureDayRecord3.Count(record.placed, slot.Type);
            BeginTracking();
            ResetNavigation();
            UnityEngine.Random.InitState(seed * 7919 + day * 31 + 1);
            runStartedReal = Time.realtimeSinceStartupAsDouble;
            runStartedGame = Time.timeAsDouble;
            botErrors = 0;
            driving = true;
        }

        private IEnumerator Play()
        {
            while (true)
            {
                if (session == null) throw new InvalidOperationException("the game session disappeared during a run");
                if (session.IsSettled) { record.settled = true; break; }
                if (session.HasDayStarted && session.DayElapsedSeconds - session.DayLengthSeconds > config.OvertimeLimit) { record.aborted = "overtimeLimit"; break; }
                if (!session.HasDayStarted && Time.timeAsDouble - runStartedGame > 120) { record.aborted = "neverLeftHome"; break; }
                if (Time.realtimeSinceStartupAsDouble - runStartedReal > config.RunLimitSeconds) { record.aborted = "runLimit"; break; }
                if (botErrors > 50) { record.aborted = "botErrors"; break; }
                yield return null;
            }
            driving = false;
            SetInput(Vector2.zero, Vector2.zero);
            EndTracking();
        }

        private void Write()
        {
            File.AppendAllText(config.OutPath, MeasureJson3.Write(record.ToJson()) + "\n");
            Debug.Log(record.Summary());
        }

        private void FrameControls()
        {
            if (!driving || session == null || session.IsSettled) return;
            try
            {
                HandleCalls();
                SteerCamera();
            }
            catch (Exception failure) { BotError(failure); }
            // Multiply only the game's own 1x; pause, call screen, settlement and loading keep their 0.
            if (config.TimeScale != 1f && Time.timeScale == 1f && !SceneController.IsLoading) Time.timeScale = config.TimeScale;
        }

        // The call screen stops time, so opening it and taking a call in the same frame costs no game time.
        private void HandleCalls()
        {
            if (!session.CanOpenCall) return;
            if (!session.IsCallOpen && !session.OpenCall()) { record.noCandidateFrames++; return; }
            record.callOpens++;
            var list = session.Candidates;
            if (list.Count == 0) { session.CloseCall(); return; }
            var pick = list[choice.Next(list.Count)];
            if (!session.TryAcceptOrder(pick))
            {
                session.CloseCall();
                Debug.LogWarning("[Measure3] accepting a call failed");
            }
        }

        private void BotError(Exception failure)
        {
            botErrors++;
            if (botErrors <= 5) Debug.LogError("[Measure3] bot error " + failure);
        }

        private IEnumerator WaitFor(Func<bool> condition, double realSeconds, string what)
        {
            double until = Time.realtimeSinceStartupAsDouble + realSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble > until) throw new TimeoutException($"waited {realSeconds:0}s for {what}");
                yield return null;
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
