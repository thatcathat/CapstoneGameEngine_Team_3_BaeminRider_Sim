using System;

namespace DeliveryRider
{
    // The run's tree ranks. GrowthTree owns the rules; this only holds and saves the state.
    public sealed partial class RunProgress
    {
        private readonly int[] growthRanks = new int[GrowthTree.NodeCount];
        // Ranks or stars changed (tree window, reset, developer hooks); the day scene refreshes its screens.
        public event Action GrowthChanged;
        // Command-line growth arguments are applied once per run, at its first day scene.
        public bool DevArgumentsApplied { get; set; }

        public int GrowthRank(GrowthNode node)
        {
            int index = (int)node;
            return index >= 0 && index < growthRanks.Length ? growthRanks[index] : 0;
        }

        public void SetGrowthRank(GrowthNode node, int rank)
        {
            growthRanks[(int)node] = Math.Max(0, rank);
            GrowthChanged?.Invoke();
        }

        // Resetting is free and unlimited on the tree window (growth plan v1, section 3).
        public void ClearGrowth()
        {
            Array.Clear(growthRanks, 0, growthRanks.Length);
            GrowthChanged?.Invoke();
        }

        public void ReplaceGrowth(int[] ranks)
        {
            Array.Clear(growthRanks, 0, growthRanks.Length);
            if (ranks != null)
                for (int i = 0; i < Math.Min(ranks.Length, growthRanks.Length); i++) growthRanks[i] = Math.Max(0, ranks[i]);
            GrowthChanged?.Invoke();
        }

        public void SetStarsForDevelopment(long stars)
        {
            Stars = Math.Max(0, stars);
            GrowthChanged?.Invoke();
        }

        private void LoadGrowth(int[] saved)
        {
            if (saved == null) return;
            for (int i = 0; i < Math.Min(saved.Length, growthRanks.Length); i++)
                growthRanks[i] = Math.Min(Math.Max(0, saved[i]), GrowthTree.Info((GrowthNode)i).MaxRank);
        }
    }
}
