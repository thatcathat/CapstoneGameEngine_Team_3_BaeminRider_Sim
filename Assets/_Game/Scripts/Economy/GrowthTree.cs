using System;

namespace DeliveryRider
{
    public enum GrowthBranch { Fall, Fight, Use }

    // Saved by index: add new nodes at the end only.
    public enum GrowthNode
    {
        PhoneGrip, LidGrip, Breakfall, SteelBag, CatLanding, ThickSkin, Unstoppable,
        PunchPower, LongArm, FirstStrike, CarCounter, BreakFree, ChainPunch, Bulldozer,
        ManholeAim, AirControl, MuscleStep, LandingBoost, AirDelivery, Reversal, Jetpack,
    }

    // Plain: a numeric or simple node. Action (◆) needs a new behaviour; Star (★) is the one-per-run Q skill.
    public enum GrowthNodeKind { Plain, Action, Star }

    // The three trees of growth plan v1 (sections 3–6) and their rules. Points come from accumulated stars; a row opens
    // once the rows above it hold enough of that tree's points; only one star per run; resetting is free. Phase 2 built
    // the ◆ and ★ nodes, so every node is Ready; Ready false would show a node as "준비 중" and lock it.
    public static partial class GrowthTree
    {
        public readonly struct NodeInfo
        {
            public readonly GrowthBranch Branch;
            public readonly int Row, MaxRank;
            public readonly GrowthNodeKind Kind;
            public readonly bool Ready;
            public readonly string Key, Name;
            public NodeInfo(GrowthBranch branch, int row, int maxRank, GrowthNodeKind kind, bool ready, string key, string name)
            { Branch = branch; Row = row; MaxRank = maxRank; Kind = kind; Ready = ready; Key = key; Name = name; }
        }

        public const int RowCount = 4;
        public static readonly string[] BranchNames = { "맞기", "싸우기", "이용하기" };
        public static readonly string[] BranchKeys = { "fall", "fight", "use" };

        private static readonly NodeInfo[] Nodes =
        {
            new NodeInfo(GrowthBranch.Fall, 0, 3, GrowthNodeKind.Plain, true, "phone", "폰 꽉 쥐기"),
            new NodeInfo(GrowthBranch.Fall, 0, 2, GrowthNodeKind.Plain, true, "lid", "뚜껑 꽉"),
            new NodeInfo(GrowthBranch.Fall, 1, 2, GrowthNodeKind.Plain, true, "roll", "낙법"),
            new NodeInfo(GrowthBranch.Fall, 1, 2, GrowthNodeKind.Plain, true, "bag", "철가방"),
            new NodeInfo(GrowthBranch.Fall, 2, 1, GrowthNodeKind.Plain, true, "cat", "고양이 착지"),
            new NodeInfo(GrowthBranch.Fall, 2, 2, GrowthNodeKind.Plain, true, "calm", "욕먹어도 괜찮아"),
            new NodeInfo(GrowthBranch.Fall, 3, 1, GrowthNodeKind.Star, true, "star", "무적 질주"),
            new NodeInfo(GrowthBranch.Fight, 0, 3, GrowthNodeKind.Plain, true, "power", "주먹 세기"),
            new NodeInfo(GrowthBranch.Fight, 0, 2, GrowthNodeKind.Plain, true, "reach", "긴 팔"),
            new NodeInfo(GrowthBranch.Fight, 1, 2, GrowthNodeKind.Plain, true, "first", "먼저 치기"),
            new NodeInfo(GrowthBranch.Fight, 1, 2, GrowthNodeKind.Plain, true, "counter", "차 받아치기"),
            new NodeInfo(GrowthBranch.Fight, 2, 1, GrowthNodeKind.Action, true, "breakfree", "뿌리치기"),
            new NodeInfo(GrowthBranch.Fight, 2, 2, GrowthNodeKind.Action, true, "chain", "연쇄 펀치"),
            new NodeInfo(GrowthBranch.Fight, 3, 1, GrowthNodeKind.Star, true, "star", "불도저"),
            new NodeInfo(GrowthBranch.Use, 0, 2, GrowthNodeKind.Plain, true, "manhole", "맨홀 조준"),
            new NodeInfo(GrowthBranch.Use, 0, 3, GrowthNodeKind.Plain, true, "air", "공중 조종"),
            new NodeInfo(GrowthBranch.Use, 1, 1, GrowthNodeKind.Action, true, "step", "근육맨 발판"),
            new NodeInfo(GrowthBranch.Use, 1, 2, GrowthNodeKind.Plain, true, "boost", "착지 가속"),
            new NodeInfo(GrowthBranch.Use, 2, 2, GrowthNodeKind.Action, true, "airdrop", "공중 배달"),
            new NodeInfo(GrowthBranch.Use, 2, 2, GrowthNodeKind.Action, true, "reverse", "역이용"),
            new NodeInfo(GrowthBranch.Use, 3, 1, GrowthNodeKind.Star, true, "star", "제트팩"),
        };

        public static int NodeCount => Nodes.Length;
        public static NodeInfo Info(GrowthNode node) => Nodes[(int)node];

        public static int TotalPoints(long stars, GrowthSettings settings)
            => (int)Math.Min(settings.MaximumPoints, Math.Max(0L, stars) / settings.StarsPerPoint);

        public static int SpentPoints(RunProgress run)
        {
            int spent = 0;
            for (int i = 0; i < Nodes.Length; i++) spent += run.GrowthRank((GrowthNode)i);
            return spent;
        }

        public static int RemainingPoints(RunProgress run, GrowthSettings settings)
            => Math.Max(0, TotalPoints(run.Stars, settings) - SpentPoints(run));

        // Stars still missing for the next point; 0 once the points are capped.
        public static long StarsToNextPoint(long stars, GrowthSettings settings)
            => TotalPoints(stars, settings) >= settings.MaximumPoints ? 0 : settings.StarsPerPoint - Math.Max(0L, stars) % settings.StarsPerPoint;

        public static int BranchPoints(RunProgress run, GrowthBranch branch, int belowRow = RowCount)
        {
            int points = 0;
            for (int i = 0; i < Nodes.Length; i++)
                if (Nodes[i].Branch == branch && Nodes[i].Row < belowRow) points += run.GrowthRank((GrowthNode)i);
            return points;
        }

        public static bool RowUnlocked(RunProgress run, GrowthSettings settings, GrowthBranch branch, int row)
            => BranchPoints(run, branch, row) >= settings.RowUnlockPoints(row);

        // The star this run took, or null.
        public static GrowthNode? ChosenStar(RunProgress run)
        {
            for (int i = 0; i < Nodes.Length; i++)
                if (Nodes[i].Kind == GrowthNodeKind.Star && run.GrowthRank((GrowthNode)i) > 0) return (GrowthNode)i;
            return null;
        }

        // The tree rules alone (row locks, one star, points, max rank), whether or not the node is built yet.
        public static bool RulesAllow(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            var info = Info(node);
            if (run.GrowthRank(node) >= info.MaxRank || RemainingPoints(run, settings) <= 0) return false;
            if (!RowUnlocked(run, settings, info.Branch, info.Row)) return false;
            var star = ChosenStar(run);
            return info.Kind != GrowthNodeKind.Star || star == null || star == node;
        }

        // Points are spent only on the settlement's tree window.
        public static bool CanSpend(RunProgress run, GrowthSettings settings, GrowthNode node)
            => run != null && settings != null && run.DayClosed && !run.IsEnded && Info(node).Ready && RulesAllow(run, settings, node);

        public static bool TrySpend(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            if (!CanSpend(run, settings, node)) return false;
            run.SetGrowthRank(node, run.GrowthRank(node) + 1);
            return true;
        }

        // Rows must be filled from the top and at most one star taken: a forced (developer) build may break this.
        public static string RuleProblems(RunProgress run, GrowthSettings settings)
        {
            var problems = new System.Text.StringBuilder();
            int over = SpentPoints(run) - TotalPoints(run.Stars, settings);
            if (over > 0) problems.Append($"포인트 {over}개 초과; ");
            int stars = 0;
            for (int i = 0; i < Nodes.Length; i++)
            {
                var node = (GrowthNode)i;
                if (run.GrowthRank(node) == 0) continue;
                if (Nodes[i].Kind == GrowthNodeKind.Star) stars++;
                if (!RowUnlocked(run, settings, Nodes[i].Branch, Nodes[i].Row))
                    problems.Append($"{Nodes[i].Name}: {BranchNames[(int)Nodes[i].Branch]} 윗줄 {settings.RowUnlockPoints(Nodes[i].Row)}포인트 필요; ");
            }
            if (stars > 1) problems.Append("★ 두 개 이상; ");
            return problems.ToString();
        }
    }
}
