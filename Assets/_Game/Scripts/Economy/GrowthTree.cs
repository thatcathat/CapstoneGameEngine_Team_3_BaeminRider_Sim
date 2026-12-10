using System;

namespace DeliveryRider
{
    // Saved by index under RunProgress's growthVersion: a new tree layout raises that version (old ranks are dropped).
    public enum GrowthNode
    {
        // 1줄 — 기본
        PhoneGuard, FoodGuard, QuickGetUp, FastFeet, JumpPower, LongArm, PowerPunch, AirControl,
        // 2줄 — 새 동작
        PhoneStrap, SealedBox, SafeLanding, Redirect, QuickEscape, AnimalKnock, TimeExtension, DoubleJump,
        // 3줄 — 억까를 이득으로 + 스킬 1
        Unstoppable, UnstoppableLonger, UnstoppableDouble, CarKnock, Toughness, LandingBoost, ThiefCatch,
        // 4줄 — 더 큰 이득 + 스킬 2
        Bulldozer, BulldozerLonger, Giant, Rampage, Domino, HumanBowling, Glide, AirDelivery, AngerBoost, KnockPay,
        // 5줄 — 가장 센 것 + 스킬 3
        Jetpack, JetFuel, JetDouble, HumanCannon, AirPay, RiskPay, SpinPunch,
    }

    // The node colour: 맞기 (lose less), 싸우기 (knock away), 이용하기 (ride it), 공통 (delivery, moving), and the skills.
    public enum GrowthTheme { Fall, Fight, Use, Common, Skill }

    // Skill: one of the three keyed skills (무적 질주 1 · 불도저 2 · 제트팩 3). Their upgrades are Plain with the Skill colour.
    public enum GrowthNodeKind { Plain, Skill }

    // Growth tree v2 (기록/작업물/2026-12-10_성장동선/칸목록_시안_v2.md): one connected tree of five rows, 40 nodes and 87
    // ranks. A star is a point. A row opens once the whole tree holds enough points in the rows above it; a node also
    // needs the nodes it hangs from (rank 1, or full rank for 폰 끈·밀폐 용기; 도둑 잡기 takes either of its two). Points are
    // spent and given back one rank at a time on the settlement's tree window; a give-back that would leave a node
    // without its link or its row is refused. Resetting the whole tree stays free.
    public static partial class GrowthTree
    {
        public readonly struct NodeInfo
        {
            public readonly GrowthTheme Theme;
            public readonly int Row, MaxRank;
            public readonly GrowthNodeKind Kind;
            public readonly string Key, Name;
            // The nodes above it, joined by lines on the tree window. All of them are needed, or any one with ParentsAny.
            public readonly GrowthNode[] Parents;
            public readonly bool ParentsNeedFull, ParentsAny;

            public NodeInfo(GrowthTheme theme, int row, int maxRank, string key, string name, GrowthNode[] parents,
                bool parentsNeedFull = false, bool parentsAny = false)
            {
                Theme = theme; Row = row; MaxRank = maxRank; Key = key; Name = name;
                Kind = theme == GrowthTheme.Skill && SkillKeyOf(key) > 0 ? GrowthNodeKind.Skill : GrowthNodeKind.Plain;
                Parents = parents ?? Array.Empty<GrowthNode>();
                ParentsNeedFull = parentsNeedFull; ParentsAny = parentsAny;
            }
        }

        public const int RowCount = 5;
        private static readonly GrowthNode[] Top = Array.Empty<GrowthNode>();
        private static GrowthNode[] Above(params GrowthNode[] nodes) => nodes;

        private static readonly NodeInfo[] Nodes =
        {
            new NodeInfo(GrowthTheme.Fall, 0, 3, "phone", "폰 지킴", Top),
            new NodeInfo(GrowthTheme.Fall, 0, 3, "food", "음식 지킴", Top),
            new NodeInfo(GrowthTheme.Fall, 0, 3, "getup", "빠른 기상", Top),
            new NodeInfo(GrowthTheme.Common, 0, 3, "feet", "빠른 발", Top),
            new NodeInfo(GrowthTheme.Common, 0, 3, "jump", "점프력", Top),
            new NodeInfo(GrowthTheme.Fight, 0, 3, "reach", "긴 팔", Top),
            new NodeInfo(GrowthTheme.Fight, 0, 3, "power", "강펀치", Top),
            new NodeInfo(GrowthTheme.Use, 0, 3, "air", "공중 조종", Top),

            new NodeInfo(GrowthTheme.Fall, 1, 1, "strap", "폰 끈", Above(GrowthNode.PhoneGuard), parentsNeedFull: true),
            new NodeInfo(GrowthTheme.Fall, 1, 1, "sealed", "밀폐 용기", Above(GrowthNode.FoodGuard), parentsNeedFull: true),
            new NodeInfo(GrowthTheme.Fall, 1, 2, "landing", "안전 착지", Above(GrowthNode.QuickGetUp)),
            new NodeInfo(GrowthTheme.Use, 1, 3, "redirect", "방향 꺾기", Above(GrowthNode.AirControl)),
            new NodeInfo(GrowthTheme.Fight, 1, 3, "escape", "빠른 탈출", Above(GrowthNode.LongArm)),
            new NodeInfo(GrowthTheme.Fight, 1, 2, "animal", "동물 쳐내기", Above(GrowthNode.PowerPunch)),
            new NodeInfo(GrowthTheme.Common, 1, 3, "time", "시간 연장", Above(GrowthNode.FastFeet)),
            new NodeInfo(GrowthTheme.Use, 1, 1, "double", "2단 점프", Above(GrowthNode.JumpPower)),

            new NodeInfo(GrowthTheme.Skill, 2, 1, "unstoppable", "무적 질주", Above(GrowthNode.SafeLanding, GrowthNode.QuickEscape)),
            new NodeInfo(GrowthTheme.Skill, 2, 2, "unstoppable-long", "무적 연장", Above(GrowthNode.Unstoppable)),
            new NodeInfo(GrowthTheme.Skill, 2, 1, "unstoppable-2", "무적 2회", Above(GrowthNode.Unstoppable)),
            new NodeInfo(GrowthTheme.Fight, 2, 2, "car", "차 쳐내기", Above(GrowthNode.AnimalKnock)),
            new NodeInfo(GrowthTheme.Fall, 2, 3, "tough", "맷집", Above(GrowthNode.SafeLanding)),
            new NodeInfo(GrowthTheme.Use, 2, 3, "boost", "착지 가속", Above(GrowthNode.Redirect)),
            new NodeInfo(GrowthTheme.Fall, 2, 2, "thief", "도둑 잡기", Above(GrowthNode.SealedBox, GrowthNode.FoodGuard), parentsAny: true),

            new NodeInfo(GrowthTheme.Skill, 3, 1, "bulldozer", "불도저", Above(GrowthNode.Unstoppable)),
            new NodeInfo(GrowthTheme.Skill, 3, 2, "bulldozer-long", "불도저 연장", Above(GrowthNode.Bulldozer)),
            new NodeInfo(GrowthTheme.Skill, 3, 2, "giant", "거대화", Above(GrowthNode.Bulldozer)),
            new NodeInfo(GrowthTheme.Skill, 3, 1, "rampage", "폭주", Above(GrowthNode.Bulldozer)),
            new NodeInfo(GrowthTheme.Skill, 3, 1, "domino", "도미노", Above(GrowthNode.Bulldozer)),
            new NodeInfo(GrowthTheme.Fight, 3, 2, "bowling", "인간 볼링", Above(GrowthNode.CarKnock)),
            new NodeInfo(GrowthTheme.Use, 3, 2, "glide", "활공", Above(GrowthNode.DoubleJump)),
            new NodeInfo(GrowthTheme.Use, 3, 2, "airdrop", "공중 배달", Above(GrowthNode.LandingBoost)),
            new NodeInfo(GrowthTheme.Fall, 3, 3, "anger", "분노 가속", Above(GrowthNode.Toughness)),
            new NodeInfo(GrowthTheme.Fight, 3, 3, "knockpay", "퇴치 수당", Above(GrowthNode.CarKnock)),

            new NodeInfo(GrowthTheme.Skill, 4, 1, "jetpack", "제트팩", Above(GrowthNode.Bulldozer)),
            new NodeInfo(GrowthTheme.Skill, 4, 3, "fuel", "제트팩 연료", Above(GrowthNode.Jetpack)),
            new NodeInfo(GrowthTheme.Skill, 4, 1, "jet-2", "제트팩 2회", Above(GrowthNode.Jetpack)),
            new NodeInfo(GrowthTheme.Use, 4, 2, "cannon", "인간 대포", Above(GrowthNode.Glide, GrowthNode.AirDelivery)),
            new NodeInfo(GrowthTheme.Use, 4, 3, "airpay", "체공 수당", Above(GrowthNode.Glide)),
            new NodeInfo(GrowthTheme.Fall, 4, 3, "riskpay", "위험 수당", Above(GrowthNode.AngerBoost)),
            new NodeInfo(GrowthTheme.Fight, 4, 1, "spin", "회전 주먹", Above(GrowthNode.HumanBowling, GrowthNode.KnockPay)),
        };

        public static int NodeCount => Nodes.Length;
        public static NodeInfo Info(GrowthNode node) => Nodes[(int)node];

        // The skill key: 무적 질주 1, 불도저 2, 제트팩 3; every other node 0.
        public static int SkillKey(GrowthNode node) => SkillKeyOf(Info(node).Key);
        private static int SkillKeyOf(string key) => key == "unstoppable" ? 1 : key == "bulldozer" ? 2 : key == "jetpack" ? 3 : 0;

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

        // Points spent anywhere in the tree on the rows above this one.
        public static int PointsAbove(RunProgress run, int row) => PointsAbove(Ranks(run), row);

        public static bool RowUnlocked(RunProgress run, GrowthSettings settings, int row) => PointsAbove(run, row) >= settings.RowUnlockPoints(row);

        // Points the rows above still need before this row opens (0 once open).
        public static int PointsToUnlock(RunProgress run, GrowthSettings settings, int row) => Math.Max(0, settings.RowUnlockPoints(row) - PointsAbove(run, row));

        public static bool ParentsSatisfied(RunProgress run, GrowthNode node) => ParentsSatisfied(Ranks(run), node);

        // The tree rules alone (row, links, points, max rank).
        public static bool RulesAllow(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            var info = Info(node);
            return run.GrowthRank(node) < info.MaxRank && RemainingPoints(run, settings) > 0
                && RowUnlocked(run, settings, info.Row) && ParentsSatisfied(run, node);
        }

        // Points are spent and given back only on the settlement's tree window.
        public static bool CanSpend(RunProgress run, GrowthSettings settings, GrowthNode node)
            => OnTreeWindow(run, settings) && RulesAllow(run, settings, node);

        public static bool TrySpend(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            if (!CanSpend(run, settings, node)) return false;
            run.SetGrowthRank(node, run.GrowthRank(node) + 1);
            return true;
        }

        // One rank back (right click): refused when a node below would lose its link or a row its points.
        public static bool CanRefund(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            if (!OnTreeWindow(run, settings) || run.GrowthRank(node) <= 0) return false;
            var ranks = Ranks(run);
            ranks[(int)node]--;
            return Holds(ranks, settings);
        }

        public static bool TryRefund(RunProgress run, GrowthSettings settings, GrowthNode node)
        {
            if (!CanRefund(run, settings, node)) return false;
            run.SetGrowthRank(node, run.GrowthRank(node) - 1);
            return true;
        }

        // What a forced (developer) build breaks: too many points, a node in a locked row or without its link.
        public static string RuleProblems(RunProgress run, GrowthSettings settings)
        {
            var problems = new System.Text.StringBuilder();
            int over = SpentPoints(run) - TotalPoints(run.Stars, settings);
            if (over > 0) problems.Append($"포인트 {over}개 초과; ");
            var ranks = Ranks(run);
            for (int i = 0; i < Nodes.Length; i++)
            {
                if (ranks[i] == 0) continue;
                if (PointsAbove(ranks, Nodes[i].Row) < settings.RowUnlockPoints(Nodes[i].Row))
                    problems.Append($"{Nodes[i].Name}: 윗줄 {settings.RowUnlockPoints(Nodes[i].Row)}포인트 필요; ");
                if (!ParentsSatisfied(ranks, (GrowthNode)i)) problems.Append($"{Nodes[i].Name}: 이어진 윗칸 필요; ");
            }
            return problems.ToString();
        }

        private static bool OnTreeWindow(RunProgress run, GrowthSettings settings)
            => run != null && settings != null && run.DayClosed && !run.IsEnded;

        private static int[] Ranks(RunProgress run)
        {
            var ranks = new int[Nodes.Length];
            for (int i = 0; i < ranks.Length; i++) ranks[i] = run.GrowthRank((GrowthNode)i);
            return ranks;
        }

        private static int PointsAbove(int[] ranks, int row)
        {
            int points = 0;
            for (int i = 0; i < Nodes.Length; i++) if (Nodes[i].Row < row) points += ranks[i];
            return points;
        }

        private static bool ParentsSatisfied(int[] ranks, GrowthNode node)
        {
            var info = Info(node);
            if (info.Parents.Length == 0) return true;
            foreach (var parent in info.Parents)
            {
                bool linked = ranks[(int)parent] >= (info.ParentsNeedFull ? Info(parent).MaxRank : 1);
                if (linked && info.ParentsAny) return true;
                if (!linked && !info.ParentsAny) return false;
            }
            return !info.ParentsAny;
        }

        // Every taken node still has its row and its link.
        private static bool Holds(int[] ranks, GrowthSettings settings)
        {
            for (int i = 0; i < Nodes.Length; i++)
                if (ranks[i] > 0 && (PointsAbove(ranks, Nodes[i].Row) < settings.RowUnlockPoints(Nodes[i].Row) || !ParentsSatisfied(ranks, (GrowthNode)i)))
                    return false;
            return true;
        }
    }
}
