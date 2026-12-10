namespace DeliveryRider
{
    // Short reasons for the tree window when a click is refused: one rank up (left click) or one rank back (right click).
    public static partial class GrowthTree
    {
        // null when the next rank can be spent.
        public static string SpendRefusal(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            if (CanSpend(run, settings, node)) return null;
            if (!OnTreeWindow(run, settings)) return "정산 때만 찍어요";
            var info = Info(node);
            if (run.GrowthRank(node) >= info.MaxRank) return "끝까지 찍었어요";
            int missing = PointsToUnlock(run, settings, info.Row);
            if (missing > 0) return $"윗줄 {missing}포인트 더";
            if (!ParentsSatisfied(run, node)) return MissingLink(run, info);
            return RemainingPoints(run, settings) <= 0 ? "포인트가 없어요" : "지금은 못 찍어요";
        }

        // null when one rank can be given back.
        public static string RefundRefusal(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            if (CanRefund(run, settings, node)) return null;
            if (!OnTreeWindow(run, settings)) return "정산 때만 돼요";
            if (run.GrowthRank(node) <= 0) return "찍은 단계가 없어요";
            var ranks = Ranks(run);
            ranks[(int)node]--;
            for (int i = 0; i < Nodes.Length; i++)
                if (ranks[i] > 0 && !ParentsSatisfied(ranks, (GrowthNode)i)) return $"「{Nodes[i].Name}」 먼저 내려요";
            for (int i = 0; i < Nodes.Length; i++)
                if (ranks[i] > 0 && PointsAbove(ranks, Nodes[i].Row) < settings.RowUnlockPoints(Nodes[i].Row)) return $"{Nodes[i].Row + 1}줄이 잠겨요";
            return "지금은 못 내려요";
        }

        private static string MissingLink(RunProgress run, NodeInfo info)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var parent in info.Parents)
                if (run.GrowthRank(parent) < (info.ParentsNeedFull ? Info(parent).MaxRank : 1)) names.Add($"「{Info(parent).Name}」");
            string full = info.ParentsNeedFull && info.Parents.Length > 0 ? $" {Info(info.Parents[0]).MaxRank}단계" : "";
            return string.Join(info.ParentsAny ? " 또는 " : "·", names) + full + " 먼저";
        }
    }
}
