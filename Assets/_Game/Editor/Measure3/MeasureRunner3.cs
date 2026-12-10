using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Day measurement for the balance work (2026-12-10). Plays the Expanded scene in batch mode with a bot and writes one
    // JSON line per (start day, seed). No game file, asset or scene is changed; every tweak lives in memory during play.
    //   -executeMethod DeliveryRider.Editor.MeasureRunner3.Begin -measureDays 1,3,5,7 -measureSeeds 3 -measureOut <file.jsonl>
    //   optional: -measureTimeScale 1  -measureInline off|on|auto  -measureRender 0|1  -measureAppend 0|1
    //             -measureRealtime 0|1 (1: wall-clock play instead of one physics step per frame, for checking)
    //             -measurePlan normal|clean  -measureJumpDogs 0|1  -measureFight 0|1 (see MeasureBot3.Variants, .Skills)
    //             -measureOvertimeLimit 240  -measureRunLimit 1500  -measureWatchdog <seconds>
    [InitializeOnLoad]
    public static class MeasureRunner3
    {
        private const string ActiveKey = "DeliveryRider.Measure3.Active";
        private const string StartedKey = "DeliveryRider.Measure3.StartedAt";
        public const string ScenePath = "Assets/_Game/Scenes/FourDistrictPrototype_MyeongjiExpanded.unity";
        private static bool botAdded, finishing;
        private static MeasureBot3 bot;

        static MeasureRunner3()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void Begin()
        {
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetFloat(StartedKey, (float)EditorApplication.timeSinceStartup);
            MeasureConfig3 config;
            try
            {
                config = MeasureConfig3.FromArgs();
                var folder = Path.GetDirectoryName(Path.GetFullPath(config.OutPath));
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                if (!config.Append) File.WriteAllText(config.OutPath, "");
            }
            catch (Exception failure)
            {
                Debug.LogError("[Measure3] bad arguments: " + failure);
                Finish(2);
                return;
            }
            Debug.Log($"[Measure3] begin days {string.Join(",", config.Days)} seeds {config.Seeds} timeScale {config.TimeScale} realtime {config.Realtime} plan {config.Plan} jumpDogs {config.JumpDogs} inline {config.Inline} out {config.OutPath} watchdog {config.WatchdogSeconds:0}s");
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        // Runs in the editor loop, also when play mode hangs in a long frame loop: the overall watchdog lives here.
        private static void Tick()
        {
            if (finishing) return;
            double elapsed = EditorApplication.timeSinceStartup - SessionState.GetFloat(StartedKey, 0f);
            var config = MeasureConfig3.FromArgs();
            if (elapsed > config.WatchdogSeconds)
            {
                Debug.LogError($"[Measure3] watchdog: {elapsed:0}s passed (limit {config.WatchdogSeconds:0}s), quitting");
                Finish(3);
                return;
            }
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;
            if (!EditorApplication.isPlaying)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && elapsed > 180)
                {
                    Debug.LogError("[Measure3] play mode is not running, quitting");
                    Finish(4);
                }
                return;
            }
            if (botAdded) return;
            botAdded = true;
            bot = new MeasureBot3();
            MeasureLoop3.Install(bot.OnFixedStep, bot.OnFrame);
        }

        public static void Finish(int code)
        {
            if (finishing) return;
            finishing = true;
            SessionState.SetBool(ActiveKey, false);
            EditorApplication.update -= Tick;
            MeasureLoop3.Uninstall();
            Time.captureDeltaTime = 0f;
            Debug.Log($"[Measure3] exit {code}");
            EditorApplication.Exit(code);
        }
    }

    internal sealed class MeasureConfig3
    {
        public int[] Days;
        public int Seeds;
        // First seed (more seeds later without repeating 1..N).
        public int SeedStart = 1;
        public string OutPath;
        public float TimeScale;
        public string Inline;
        public bool Render, Append, Realtime, JumpDogs, Fight;
        // 경찰 단속 on (-measurePolice 1); off by default, as GrowthCheck does, so the runs compare with the ones before it.
        public bool Police;
        public string Plan;
        public float OvertimeLimit;
        public double RunLimitSeconds, WatchdogSeconds;

        public static MeasureConfig3 FromArgs()
        {
            var config = new MeasureConfig3
            {
                Days = Arg("-measureDays", "1,3,5,7").Split(',').Where(s => s.Trim().Length > 0).Select(s => int.Parse(s.Trim(), CultureInfo.InvariantCulture)).ToArray(),
                Seeds = int.Parse(Arg("-measureSeeds", "1"), CultureInfo.InvariantCulture),
                SeedStart = Mathf.Max(1, int.Parse(Arg("-measureSeedStart", "1"), CultureInfo.InvariantCulture)),
                OutPath = Arg("-measureOut", "measure3.jsonl"),
                TimeScale = Mathf.Clamp(float.Parse(Arg("-measureTimeScale", "1"), CultureInfo.InvariantCulture), 0.25f, 8f),
                Inline = Arg("-measureInline", "off").ToLowerInvariant(),
                Render = Arg("-measureRender", "0") == "1",
                Append = Arg("-measureAppend", "0") == "1",
                Realtime = Arg("-measureRealtime", "0") == "1",
                JumpDogs = Arg("-measureJumpDogs", "0") == "1",
                Fight = Arg("-measureFight", "0") == "1",
                Police = Arg("-measurePolice", "0") == "1",
                Plan = Arg("-measurePlan", "normal").ToLowerInvariant(),
                OvertimeLimit = float.Parse(Arg("-measureOvertimeLimit", "240"), CultureInfo.InvariantCulture),
                RunLimitSeconds = double.Parse(Arg("-measureRunLimit", "1500"), CultureInfo.InvariantCulture),
            };
            if (config.Days.Length == 0 || config.Days.Any(d => d < 1) || config.Seeds < 1) throw new ArgumentException("days and seeds must be positive");
            if (config.Plan != "normal" && config.Plan != "clean") throw new ArgumentException("-measurePlan normal|clean");
            if (config.Inline != "off" && config.Inline != "on" && config.Inline != "auto") throw new ArgumentException("-measureInline off|on|auto");
            int runs = config.Days.Length * config.Seeds;
            config.WatchdogSeconds = double.Parse(Arg("-measureWatchdog", (runs * config.RunLimitSeconds + 900).ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            return config;
        }

        private static string Arg(string name, string fallback)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }
    }
}
