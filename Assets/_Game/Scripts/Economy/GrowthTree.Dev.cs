using System;
using System.Text;
using UnityEngine;

namespace DeliveryRider
{
    // Measurement hooks for bots and testers: a build string, a star count, and the same two from the command line.
    public static partial class GrowthTree
    {
        public const string PresetArgument = "-growthPreset", StarsArgument = "-growthStars";
        private static RunProgress devRun;
        private static GrowthSettings devSettings;

        // The live day scene registers its run so the static hooks below have something to act on.
        public static void BindForDevelopment(RunProgress run, GrowthSettings settings) { devRun = run; devSettings = settings; }
        public static void UnbindForDevelopment(RunProgress run) { if (ReferenceEquals(devRun, run)) { devRun = null; devSettings = null; } }

        // e.g. "phone=3,food=3,getup=2,reach=3,landing=1,escape=1,unstoppable=1" replaces the current run's build, by the
        // node keys of the tree (',' or ';' between entries). Ranks are clamped to each node's maximum; unknown keys are
        // refused. A build that breaks the point, row or link rules is still applied, so a measurement can force it, but
        // logged and reported as false.
        public static bool DevApply(string preset)
        {
            if (devRun == null) { Debug.LogWarning("[Growth] DevApply: no day scene is running."); return false; }
            bool ok = DevApply(devRun, devSettings, preset, out string report);
            Debug.Log("[Growth] " + report);
            return ok;
        }

        public static bool DevApply(RunProgress run, GrowthSettings settings, string preset, out string report)
        {
            var ranks = new int[Nodes.Length];
            var errors = new StringBuilder();
            Parse(preset ?? "", ranks, errors);
            run.ReplaceGrowth(ranks);
            string problems = RuleProblems(run, settings);
            report = $"특성 적용 \"{preset}\" → {Summary(run)} · 포인트 {SpentPoints(run)}/{TotalPoints(run.Stars, settings)}"
                + (errors.Length + problems.Length > 0 ? " · 문제: " + errors + problems : "");
            return errors.Length == 0 && problems.Length == 0;
        }

        // Accumulated stars, never spent; the vehicle follows them from the next day (or at once from the command line).
        public static bool DevSetStars(long stars)
        {
            if (devRun == null) { Debug.LogWarning("[Growth] DevSetStars: no day scene is running."); return false; }
            devRun.SetStarsForDevelopment(stars);
            Debug.Log($"[Growth] 별 {devRun.Stars}개 · 포인트 {TotalPoints(devRun.Stars, devSettings)}");
            return true;
        }

        // -growthStars <n> and -growthPreset <text> apply once to each run, at its first day scene, before the
        // vehicle for that day is chosen.
        public static void ApplyCommandLine(RunProgress run, GrowthSettings settings) => ApplyArguments(run, settings, Environment.GetCommandLineArgs());

        public static void ApplyArguments(RunProgress run, GrowthSettings settings, string[] args)
        {
            if (run == null || settings == null || run.DevArgumentsApplied) return;
            run.DevArgumentsApplied = true;
            string stars = Argument(args, StarsArgument), preset = Argument(args, PresetArgument);
            if (stars != null)
            {
                if (long.TryParse(stars, out long count)) run.SetStarsForDevelopment(count);
                Debug.Log($"[Growth] {StarsArgument} {stars} → 별 {run.Stars}개");
            }
            if (preset == null) return;
            DevApply(run, settings, preset, out string report);
            Debug.Log("[Growth] " + PresetArgument + ": " + report);
        }

        // "phone=3,food=2 …" in tree order, for logs and the F1 panel.
        public static string Summary(RunProgress run)
        {
            var text = new StringBuilder();
            for (int i = 0; i < Nodes.Length; i++)
            {
                int rank = run.GrowthRank((GrowthNode)i);
                if (rank == 0) continue;
                text.Append(text.Length == 0 ? "" : ",").Append(Nodes[i].Key).Append('=').Append(rank);
            }
            return text.Length == 0 ? "(없음)" : text.ToString();
        }

        private static void Parse(string preset, int[] ranks, StringBuilder errors)
        {
            foreach (string entry in preset.Split(',', ';'))
            {
                string part = entry.Trim();
                if (part.Length == 0 || part.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
                string[] pair = part.Split('=');
                if (pair.Length != 2 || !int.TryParse(pair[1].Trim(), out int rank)) { errors.Append($"'{part}' 형식 틀림; "); continue; }
                int node = Array.FindIndex(Nodes, n => n.Key == pair[0].Trim().ToLowerInvariant());
                if (node < 0) { errors.Append($"칸 '{pair[0].Trim()}' 모름; "); continue; }
                var info = Nodes[node];
                if (rank > info.MaxRank) errors.Append($"{info.Name}: 최대 {info.MaxRank}; ");
                ranks[node] = Mathf.Clamp(rank, 0, info.MaxRank);
            }
        }

        private static string Argument(string[] args, string name)
        {
            for (int i = 0; args != null && i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
