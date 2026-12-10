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

        // e.g. "fall:phone=3,lid=2,roll=2;fight:power=3;use:air=3" replaces the current run's build. Ranks are clamped
        // to each node's maximum; unknown keys are refused (the old key boxer is read as counter). ◆/★ keys: fall star ·
        // fight breakfree (or escape), chain, star · use step, airdrop, reverse (or redirect), star. A build that breaks
        // the point or row rules is still applied, so a measurement can force it, but logged and reported as false.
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

        // "phone=3, lid=2 …" by tree, for logs and the F1 panel.
        public static string Summary(RunProgress run)
        {
            var text = new StringBuilder();
            for (int b = 0; b < BranchKeys.Length; b++)
            {
                int start = text.Length;
                for (int i = 0; i < Nodes.Length; i++)
                {
                    int rank = run.GrowthRank((GrowthNode)i);
                    if ((int)Nodes[i].Branch != b || rank == 0) continue;
                    text.Append(text.Length == start ? BranchKeys[b] + ":" : ",").Append(Nodes[i].Key).Append('=').Append(rank);
                }
                if (text.Length > start && b < BranchKeys.Length - 1) text.Append(';');
            }
            return text.Length == 0 ? "(없음)" : text.ToString().TrimEnd(';');
        }

        private static void Parse(string preset, int[] ranks, StringBuilder errors)
        {
            foreach (string segment in preset.Split(';'))
            {
                string part = segment.Trim();
                if (part.Length == 0 || part.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
                int branch = -1, colon = part.IndexOf(':');
                if (colon >= 0)
                {
                    branch = Array.IndexOf(BranchKeys, part.Substring(0, colon).Trim().ToLowerInvariant());
                    if (branch < 0) { errors.Append($"갈래 '{part.Substring(0, colon).Trim()}' 모름; "); continue; }
                    part = part.Substring(colon + 1);
                }
                foreach (string entry in part.Split(','))
                {
                    if (entry.Trim().Length == 0) continue;
                    string[] pair = entry.Split('=');
                    if (pair.Length != 2 || !int.TryParse(pair[1].Trim(), out int rank)) { errors.Append($"'{entry.Trim()}' 형식 틀림; "); continue; }
                    int node = FindNode(branch, pair[0].Trim().ToLowerInvariant());
                    if (node < 0) { errors.Append($"칸 '{pair[0].Trim()}' 모름; "); continue; }
                    var info = Nodes[node];
                    if (!info.Ready) { errors.Append($"{info.Name}: 준비 중; "); continue; }
                    if (rank > info.MaxRank) errors.Append($"{info.Name}: 최대 {info.MaxRank}; ");
                    ranks[node] = Mathf.Clamp(rank, 0, info.MaxRank);
                }
            }
        }

        // Other names the phase 2 brief used for two keys, and the old key of the 차 받아치기 slot (복서 사냥꾼 until 12/10).
        private static readonly (string alias, string key)[] KeyAliases = { ("escape", "breakfree"), ("redirect", "reverse"), ("boxer", "counter") };

        // Without a tree prefix a key must name one node ("star" is in every tree).
        private static int FindNode(int branch, string key)
        {
            foreach (var (alias, canonical) in KeyAliases) if (key == alias) key = canonical;
            int found = -1;
            for (int i = 0; i < Nodes.Length; i++)
            {
                if (Nodes[i].Key != key || branch >= 0 && (int)Nodes[i].Branch != branch) continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
        }

        private static string Argument(string[] args, string name)
        {
            for (int i = 0; args != null && i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
