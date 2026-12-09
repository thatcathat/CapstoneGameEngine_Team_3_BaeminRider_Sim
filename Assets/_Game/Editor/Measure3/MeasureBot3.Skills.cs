using System;
using System.Reflection;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // The growth tree's actions, when the run's build has them (growth measurement, 2026-12-10). The bot calls what the
    // keys call (no OS input; the input map stays blocked):
    //   ★ 무적 질주 · 불도저   Q (RiderMotor.TryUseStar) as soon as the charge is there; the charge comes with each pickup,
    //                         so this is right after picking up the food. A refused press (in the air, carried) retries.
    //   ★ 제트팩              never pressed.
    //   ◆ 뿌리치기            F (RiderMotor.CountBreakFree, the F key's path while carried) at a human mash rate.
    // The build itself comes from -growthStars / -growthPreset, which the game applies to each run's first day scene.
    public sealed partial class MeasureBot3
    {
        private const double MashInterval = 0.12;
        private static readonly MethodInfo CountBreakFreeMethod = typeof(RiderMotor).GetMethod("CountBreakFree", Any);
        private double nextMashAt;
        private int startBreakFrees;

        private void BeginSkills()
        {
            var run = session.Progress;
            var settings = session.GrowthSettings;
            record.growthPreset = PassedArgument(GrowthTree.PresetArgument) ?? "";
            record.growthBuild = GrowthTree.Summary(run);
            record.growthStars = run.Stars;
            record.growthPointsSpent = GrowthTree.SpentPoints(run);
            record.growthPointsTotal = GrowthTree.TotalPoints(run.Stars, settings);
            record.growthProblems = GrowthTree.RuleProblems(run, settings);
            record.star = rider.Star?.ToString() ?? "";
            if (record.growthProblems.Length > 0) Debug.LogWarning($"[Measure3] growth build breaks the tree rules: {record.growthProblems}");
            if (session.Growth.BreakFree && CountBreakFreeMethod == null) Debug.LogWarning("[Measure3] RiderMotor.CountBreakFree not found: no F mashing");
            startBreakFrees = rider.BreakFrees;
            nextMashAt = 0;
            rider.StarUsed += OnStarUsed;
        }

        private void EndSkills()
        {
            if (rider == null) return;
            rider.StarUsed -= OnStarUsed;
            record.breakFrees = rider.BreakFrees - startBreakFrees;
        }

        private void OnStarUsed(GrowthNode star) { if (driving) record.starUses++; }

        // Every fixed step, before driving (also while carried, when driving waits).
        private void UseSkills()
        {
            var star = rider.Star;
            if ((star == GrowthNode.Unstoppable || star == GrowthNode.Bulldozer) && rider.StarCharged && !rider.IsStarActive)
                rider.TryUseStar();
            if (rider.CanBreakFree && CountBreakFreeMethod != null && Time.timeAsDouble >= nextMashAt)
            {
                nextMashAt = Time.timeAsDouble + MashInterval;
                CountBreakFreeMethod.Invoke(rider, null);
                record.breakFreePresses++;
            }
        }

        private static string PassedArgument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
