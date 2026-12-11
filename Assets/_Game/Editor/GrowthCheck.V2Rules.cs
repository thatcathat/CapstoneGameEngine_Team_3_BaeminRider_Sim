using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DeliveryRider.Editor
{
    // Growth tree v2 rules, edit mode (기록/작업물/2026-12-10_성장동선/칸목록_시안_v2.md): the 40-node table written out
    // here again from the spec, row locks counted over the whole tree, the links to the nodes above (every one at full
    // rank, 12/11 rule), one-rank refunds that never orphan a node or break a row lock, the drop chain down to 0%, saves
    // from tree v1 and from the old link rule, the debt, and the short callouts.
    public static partial class GrowthCheck
    {
        private const string EconomyPath = "Assets/_Game/Settings/EconomySettings.asset";

        // Spec section 2, row by row: node, name, key, row (0-based), ranks, colour, the nodes above ("a+b": both;
        // every node above is needed at full rank).
        private static readonly (GrowthNode node, string name, string key, int row, int max, GrowthTheme theme, string above)[] SpecTable =
        {
            (GrowthNode.PhoneGuard, "폰 지킴", "phone", 0, 3, GrowthTheme.Fall, ""),
            (GrowthNode.FoodGuard, "음식 지킴", "food", 0, 3, GrowthTheme.Fall, ""),
            (GrowthNode.QuickGetUp, "빠른 기상", "getup", 0, 3, GrowthTheme.Fall, ""),
            (GrowthNode.FastFeet, "빠른 발", "feet", 0, 3, GrowthTheme.Common, ""),
            (GrowthNode.JumpPower, "점프력", "jump", 0, 3, GrowthTheme.Common, ""),
            (GrowthNode.LongArm, "긴 팔", "reach", 0, 3, GrowthTheme.Fight, ""),
            (GrowthNode.PowerPunch, "강펀치", "power", 0, 3, GrowthTheme.Fight, ""),
            (GrowthNode.AirControl, "공중 조종", "air", 0, 3, GrowthTheme.Use, ""),
            (GrowthNode.PhoneStrap, "폰 끈", "strap", 1, 1, GrowthTheme.Fall, "PhoneGuard"),
            (GrowthNode.SealedBox, "밀폐 용기", "sealed", 1, 1, GrowthTheme.Fall, "FoodGuard"),
            (GrowthNode.SafeLanding, "안전 착지", "landing", 1, 2, GrowthTheme.Fall, "QuickGetUp"),
            (GrowthNode.Redirect, "방향 꺾기", "redirect", 1, 3, GrowthTheme.Use, "AirControl"),
            (GrowthNode.QuickEscape, "빠른 탈출", "escape", 1, 3, GrowthTheme.Fight, "LongArm"),
            (GrowthNode.AnimalKnock, "동물 쳐내기", "animal", 1, 2, GrowthTheme.Fight, "PowerPunch"),
            (GrowthNode.TimeExtension, "시간 연장", "time", 1, 3, GrowthTheme.Common, "FastFeet"),
            (GrowthNode.DoubleJump, "2단 점프", "double", 1, 1, GrowthTheme.Use, "JumpPower"),
            (GrowthNode.Unstoppable, "무적 질주", "unstoppable", 2, 1, GrowthTheme.Skill, "SafeLanding+QuickEscape"),
            (GrowthNode.UnstoppableLonger, "무적 연장", "unstoppable-long", 2, 2, GrowthTheme.Skill, "Unstoppable"),
            (GrowthNode.UnstoppableDouble, "무적 2회", "unstoppable-2", 2, 1, GrowthTheme.Skill, "Unstoppable"),
            (GrowthNode.CarKnock, "차 쳐내기", "car", 2, 2, GrowthTheme.Fight, "AnimalKnock"),
            (GrowthNode.Toughness, "맷집", "tough", 2, 3, GrowthTheme.Fall, "SafeLanding"),
            (GrowthNode.LandingBoost, "착지 가속", "boost", 2, 3, GrowthTheme.Use, "Redirect"),
            (GrowthNode.ThiefCatch, "도둑 잡기", "thief", 2, 2, GrowthTheme.Fall, "SealedBox+FoodGuard"),
            (GrowthNode.Bulldozer, "불도저", "bulldozer", 3, 1, GrowthTheme.Skill, "Unstoppable"),
            (GrowthNode.BulldozerLonger, "불도저 연장", "bulldozer-long", 3, 2, GrowthTheme.Skill, "Bulldozer"),
            (GrowthNode.Giant, "거대화", "giant", 3, 2, GrowthTheme.Skill, "Bulldozer"),
            (GrowthNode.Rampage, "폭주", "rampage", 3, 1, GrowthTheme.Skill, "Bulldozer"),
            (GrowthNode.Domino, "도미노", "domino", 3, 1, GrowthTheme.Skill, "Bulldozer"),
            (GrowthNode.HumanBowling, "인간 볼링", "bowling", 3, 2, GrowthTheme.Fight, "CarKnock"),
            (GrowthNode.Glide, "활공", "glide", 3, 2, GrowthTheme.Use, "DoubleJump"),
            (GrowthNode.AirDelivery, "공중 배달", "airdrop", 3, 2, GrowthTheme.Use, "LandingBoost"),
            (GrowthNode.AngerBoost, "분노 가속", "anger", 3, 3, GrowthTheme.Fall, "Toughness"),
            (GrowthNode.KnockPay, "퇴치 수당", "knockpay", 3, 3, GrowthTheme.Fight, "CarKnock"),
            (GrowthNode.Jetpack, "제트팩", "jetpack", 4, 1, GrowthTheme.Skill, "Bulldozer"),
            (GrowthNode.JetFuel, "제트팩 연료", "fuel", 4, 3, GrowthTheme.Skill, "Jetpack"),
            (GrowthNode.JetDouble, "제트팩 2회", "jet-2", 4, 1, GrowthTheme.Skill, "Jetpack"),
            (GrowthNode.HumanCannon, "인간 대포", "cannon", 4, 2, GrowthTheme.Use, "Glide+AirDelivery"),
            (GrowthNode.AirPay, "체공 수당", "airpay", 4, 3, GrowthTheme.Use, "Glide"),
            (GrowthNode.RiskPay, "위험 수당", "riskpay", 4, 3, GrowthTheme.Fall, "AngerBoost"),
            (GrowthNode.SpinPunch, "회전 주먹", "spin", 4, 1, GrowthTheme.Fight, "HumanBowling+KnockPay"),
        };

        private static void V2Rules(GrowthSettings s)
        {
            Log("성장 v2 규칙 확인");
            NodeTableMatchesSpec();
            RowLocksUseWholeTreePoints(s);
            ParentRuleAndFullChain(s);
            RefundRefusedWhenItOrphansAChild(s);
            RefundRefusedWhenRowLockBreaks(s);
            RefundAllowedOtherwise(s);
            DropChainReachesZero(s);
            SaveFromV1KeepsRunClearsGrowth(s);
            DebtIs100000();
            CalloutsSkipRepeats();
        }

        // A closed day with this many stars, so points can be spent and refunded.
        private static RunProgress Settled(long stars)
        {
            var run = new RunProgress(5, 0);
            run.SetStarsForDevelopment(stars);
            run.CloseDay(0, 0, 0);
            return run;
        }

        private static void NodeTableMatchesSpec()
        {
            var perRow = new int[5];
            int ranks = 0;
            var wrong = new StringBuilder();
            for (int i = 0; i < GrowthTree.NodeCount; i++)
            {
                var info = GrowthTree.Info((GrowthNode)i);
                if (info.Row >= 0 && info.Row < perRow.Length) perRow[info.Row]++;
                ranks += info.MaxRank;
            }
            Check(GrowthTree.NodeCount == 40 && SpecTable.Length == 40 && ranks == 87 && GrowthTree.RowCount == 5
                && perRow[0] == 8 && perRow[1] == 8 && perRow[2] == 7 && perRow[3] == 10 && perRow[4] == 7,
                $"칸 {GrowthTree.NodeCount}개, 단계 합 {ranks}, 줄별 칸 {string.Join("/", perRow)} (기대 40·87·8/8/7/10/7)");
            for (int i = 0; i < SpecTable.Length; i++)
            {
                var spec = SpecTable[i];
                var info = GrowthTree.Info(spec.node);
                bool skill = spec.node == GrowthNode.Unstoppable || spec.node == GrowthNode.Bulldozer || spec.node == GrowthNode.Jetpack;
                var names = new List<string>(spec.above.Split('+'));
                names.RemoveAll(n => n.Length == 0);
                bool parents = info.Parents != null && info.Parents.Length == names.Count;
                for (int p = 0; parents && p < names.Count; p++) parents = info.Parents[p].ToString() == names[p];
                if ((int)spec.node != i || info.Name != spec.name || info.Key != spec.key || info.Row != spec.row || info.MaxRank != spec.max
                    || info.Theme != spec.theme || info.Kind != (skill ? GrowthNodeKind.Skill : GrowthNodeKind.Plain) || !parents)
                    wrong.Append($"{spec.node}({info.Name}/{info.Key}/{info.Row}줄/{info.MaxRank}/{info.Theme}/{info.Kind}/위 {Above(info)}); ");
            }
            Check(wrong.Length == 0, "칸 40개의 이름·키·줄·단계·색·종류·이어진 윗칸이 원본 표와 같음" + (wrong.Length > 0 ? ": 다름 " + wrong : ""));
            Check(GrowthTree.SkillKey(GrowthNode.Unstoppable) == 1 && GrowthTree.SkillKey(GrowthNode.Bulldozer) == 2
                && GrowthTree.SkillKey(GrowthNode.Jetpack) == 3 && GrowthTree.SkillKey(GrowthNode.UnstoppableLonger) == 0
                && GrowthTree.SkillKey(GrowthNode.PhoneGuard) == 0, "스킬 키: 무적 질주 1, 불도저 2, 제트팩 3, 업그레이드·다른 칸 0");
        }

        private static string Above(GrowthTree.NodeInfo info)
        {
            if (info.Parents == null || info.Parents.Length == 0) return "없음";
            return string.Join("+", Array.ConvertAll(info.Parents, p => p.ToString()));
        }

        private static void RowLocksUseWholeTreePoints(GrowthSettings s)
        {
            Check(s.RowUnlockPoints(0) == 0 && s.RowUnlockPoints(1) == 5 && s.RowUnlockPoints(2) == 14 && s.RowUnlockPoints(3) == 26
                && s.RowUnlockPoints(4) == 40 && s.StarsPerPoint == 1 && s.MaximumPoints == 87,
                $"설정: 줄 잠금 {s.RowUnlockPoints(1)}·{s.RowUnlockPoints(2)}·{s.RowUnlockPoints(3)}·{s.RowUnlockPoints(4)}, 별 {s.StarsPerPoint}개 = 1포인트, 최대 {s.MaximumPoints}");
            var run = Settled(87);
            Force(run, (GrowthNode.PhoneGuard, 1), (GrowthNode.AirControl, 3));
            bool lockedAt4 = !GrowthTree.RowUnlocked(run, s, 1) && !GrowthTree.CanSpend(run, s, GrowthNode.Redirect);
            run.SetGrowthRank(GrowthNode.FoodGuard, 1);
            Check(lockedAt4 && GrowthTree.RowUnlocked(run, s, 1) && GrowthTree.CanSpend(run, s, GrowthNode.Redirect) && GrowthTree.PointsAbove(run, 1) == 5,
                "1줄에 4포인트면 2줄 잠김(방향 꺾기 못 찍음), 5포인트면 열림");

            var deep = Settled(87);
            Force(deep, (GrowthNode.PhoneGuard, 3), (GrowthNode.FoodGuard, 3), (GrowthNode.QuickGetUp, 3), (GrowthNode.FastFeet, 3), (GrowthNode.JumpPower, 1));
            bool row3Locked = !GrowthTree.RowUnlocked(deep, s, 2);
            deep.SetGrowthRank(GrowthNode.JumpPower, 2);
            bool row3Open = GrowthTree.RowUnlocked(deep, s, 2);
            Force(deep, (GrowthNode.JumpPower, 3), (GrowthNode.LongArm, 3), (GrowthNode.PowerPunch, 3), (GrowthNode.AirControl, 3), (GrowthNode.PhoneStrap, 1));
            bool row4Locked = !GrowthTree.RowUnlocked(deep, s, 3) && GrowthTree.PointsAbove(deep, 3) == 25;
            deep.SetGrowthRank(GrowthNode.SealedBox, 1);
            bool row4Open = GrowthTree.RowUnlocked(deep, s, 3);
            Force(deep, (GrowthNode.SafeLanding, 2), (GrowthNode.Redirect, 3), (GrowthNode.QuickEscape, 3), (GrowthNode.AnimalKnock, 2), (GrowthNode.TimeExtension, 3));
            bool row5Locked = !GrowthTree.RowUnlocked(deep, s, 4) && GrowthTree.PointsAbove(deep, 4) == 39;
            deep.SetGrowthRank(GrowthNode.Unstoppable, 1);
            bool row5Open = GrowthTree.RowUnlocked(deep, s, 4);
            Check(row3Locked && row3Open && row4Locked && row4Open && row5Locked && row5Open,
                "3·4·5줄은 그 줄보다 위 전체에 쓴 포인트 14·26·40에서 열림(13·25·39는 잠김, 3줄 무적 질주도 5줄 몫으로 셈)");
            Check(GrowthTree.PointsToUnlock(deep, s, 4) == 0 && GrowthTree.PointsToUnlock(Settled(87), s, 2) == 14,
                "잠긴 줄까지 남은 포인트: 빈 트리의 3줄은 14");
        }

        private static void ParentRuleAndFullChain(GrowthSettings s)
        {
            var run = Settled(87);
            Force(run, (GrowthNode.PhoneGuard, 2), (GrowthNode.FoodGuard, 3));
            bool strapRefused = !GrowthTree.ParentsSatisfied(run, GrowthNode.PhoneStrap) && !GrowthTree.CanSpend(run, s, GrowthNode.PhoneStrap);
            bool sealedAllowed = GrowthTree.CanSpend(run, s, GrowthNode.SealedBox);
            bool third = GrowthTree.TrySpend(run, s, GrowthNode.PhoneGuard);
            Check(strapRefused && sealedAllowed && third && GrowthTree.CanSpend(run, s, GrowthNode.PhoneStrap),
                "폰 지킴 2단계면 폰 끈 불가, 3단계에서 가능 (음식 지킴 3단계면 밀폐 용기 가능)");
            Check(!GrowthTree.CanSpend(run, s, GrowthNode.SafeLanding) && !GrowthTree.CanSpend(run, s, GrowthNode.Redirect),
                "이어진 윗칸이 0이면 못 찍음: 빠른 기상 0 → 안전 착지, 공중 조종 0 → 방향 꺾기");
            Force(run, (GrowthNode.QuickGetUp, 2));
            bool landingAt2 = !GrowthTree.CanSpend(run, s, GrowthNode.SafeLanding)
                && GrowthTree.SpendRefusal(run, s, GrowthNode.SafeLanding) == "「빠른 기상」 3단계 먼저";
            Force(run, (GrowthNode.QuickGetUp, 3));
            Check(landingAt2 && GrowthTree.CanSpend(run, s, GrowthNode.SafeLanding),
                "모든 칸이 같은 규칙: 빠른 기상 2/3이면 안전 착지 불가(「빠른 기상」 3단계 먼저), 3/3에서 가능");

            var thief = Settled(87);
            Force(thief, (GrowthNode.FoodGuard, 3), (GrowthNode.PhoneGuard, 3), (GrowthNode.QuickGetUp, 3), (GrowthNode.FastFeet, 3),
                (GrowthNode.JumpPower, 3));
            bool foodOnly = GrowthTree.RowUnlocked(thief, s, 2) && !GrowthTree.CanSpend(thief, s, GrowthNode.ThiefCatch)
                && GrowthTree.SpendRefusal(thief, s, GrowthNode.ThiefCatch) == "「밀폐 용기」 먼저";
            thief.SetGrowthRank(GrowthNode.SealedBox, 1);
            Check(foodOnly && GrowthTree.CanSpend(thief, s, GrowthNode.ThiefCatch),
                "도둑 잡기는 음식 지킴 3/3만으로는 불가, 밀폐 용기까지 찍어야 가능(둘 다 끝까지)");

            var both = Settled(87);
            Force(both, (GrowthNode.PhoneGuard, 3), (GrowthNode.FoodGuard, 3), (GrowthNode.QuickGetUp, 3), (GrowthNode.LongArm, 3), (GrowthNode.SafeLanding, 2));
            bool oneParent = !GrowthTree.CanSpend(both, s, GrowthNode.Unstoppable);
            both.SetGrowthRank(GrowthNode.QuickEscape, 1);
            bool partly = GrowthTree.RowUnlocked(both, s, 2) && !GrowthTree.CanSpend(both, s, GrowthNode.Unstoppable)
                && GrowthTree.SpendRefusal(both, s, GrowthNode.Unstoppable) == "「빠른 탈출」 3단계 먼저";
            both.SetGrowthRank(GrowthNode.QuickEscape, 3);
            Check(oneParent && partly && GrowthTree.CanSpend(both, s, GrowthNode.Unstoppable),
                "무적 질주는 이어진 두 윗칸(안전 착지 2·빠른 탈출 3)을 다 끝까지 찍어야 열림(빠른 탈출 1/3이면 불가)");
            both.SetGrowthRank(GrowthNode.Unstoppable, 1);
            Force(both, (GrowthNode.AirControl, 3), (GrowthNode.PowerPunch, 3), (GrowthNode.Toughness, 3));
            bool bulldozer = GrowthTree.TrySpend(both, s, GrowthNode.Bulldozer);
            Force(both, (GrowthNode.FastFeet, 3), (GrowthNode.JumpPower, 3), (GrowthNode.Redirect, 3), (GrowthNode.TimeExtension, 3), (GrowthNode.DoubleJump, 1));
            Check(bulldozer && GrowthTree.TrySpend(both, s, GrowthNode.Jetpack) && GrowthTree.RuleProblems(both, s).Length == 0,
                "스킬은 셋 다 가질 수 있음: 무적 질주 → 불도저 → 제트팩 (규칙 위반 없음)");
        }

        private static void RefundRefusedWhenItOrphansAChild(GrowthSettings s)
        {
            var run = Settled(87);
            Force(run, (GrowthNode.PhoneGuard, 3), (GrowthNode.FoodGuard, 2), (GrowthNode.PhoneStrap, 1));
            Check(!GrowthTree.CanRefund(run, s, GrowthNode.PhoneGuard) && !GrowthTree.TryRefund(run, s, GrowthNode.PhoneGuard)
                && run.GrowthRank(GrowthNode.PhoneGuard) == 3, "폰 끈이 있으면 폰 지킴 3단계를 2로 못 내림");

            var star = Settled(87);
            Force(star, (GrowthNode.PhoneGuard, 3), (GrowthNode.FoodGuard, 3), (GrowthNode.QuickGetUp, 3), (GrowthNode.LongArm, 3),
                (GrowthNode.SafeLanding, 2), (GrowthNode.QuickEscape, 3), (GrowthNode.Unstoppable, 1));
            Check(!GrowthTree.CanRefund(star, s, GrowthNode.SafeLanding) && !GrowthTree.TryRefund(star, s, GrowthNode.SafeLanding)
                && star.GrowthRank(GrowthNode.SafeLanding) == 2 && !GrowthTree.CanRefund(star, s, GrowthNode.QuickGetUp)
                && GrowthTree.RefundRefusal(star, s, GrowthNode.QuickEscape) == "「무적 질주」 먼저 내려요",
                "무적 질주를 찍은 뒤 안전 착지 2→1·빠른 탈출 3→2를 못 내림(빠른 기상도 그 위라 못 내림)");

            var thief = Settled(87);
            Force(thief, (GrowthNode.PhoneGuard, 3), (GrowthNode.FoodGuard, 3), (GrowthNode.QuickGetUp, 3), (GrowthNode.FastFeet, 3),
                (GrowthNode.JumpPower, 3), (GrowthNode.SealedBox, 1), (GrowthNode.ThiefCatch, 1));
            bool held = !GrowthTree.TryRefund(thief, s, GrowthNode.SealedBox) && !GrowthTree.CanRefund(thief, s, GrowthNode.FoodGuard);
            Check(held && GrowthTree.TryRefund(thief, s, GrowthNode.ThiefCatch) && GrowthTree.TryRefund(thief, s, GrowthNode.SealedBox),
                "도둑 잡기가 있으면 밀폐 용기·음식 지킴을 못 내림, 도둑 잡기를 내린 뒤에는 됨");
        }

        private static void RefundRefusedWhenRowLockBreaks(GrowthSettings s)
        {
            var run = Settled(87);
            Force(run, (GrowthNode.PhoneGuard, 1), (GrowthNode.FoodGuard, 1), (GrowthNode.AirControl, 3), (GrowthNode.Redirect, 1));
            Check(!GrowthTree.CanRefund(run, s, GrowthNode.PhoneGuard) && !GrowthTree.TryRefund(run, s, GrowthNode.FoodGuard)
                && run.GrowthRank(GrowthNode.FoodGuard) == 1 && GrowthTree.RefundRefusal(run, s, GrowthNode.FoodGuard) == "2줄이 잠겨요",
                "1줄이 딱 5포인트이고 2줄에 찍은 칸이 있으면 1줄의 다른 칸도 못 내림(「2줄이 잠겨요」)");

            var deep = Settled(87);
            Force(deep, (GrowthNode.PhoneGuard, 3), (GrowthNode.QuickGetUp, 3), (GrowthNode.LongArm, 3),
                (GrowthNode.SafeLanding, 2), (GrowthNode.QuickEscape, 3), (GrowthNode.Unstoppable, 1));
            Check(GrowthTree.PointsAbove(deep, 2) == 14 && GrowthTree.RuleProblems(deep, s).Length == 0 && !GrowthTree.CanRefund(deep, s, GrowthNode.PhoneGuard),
                "3줄 칸이 있고 윗줄 합이 딱 14면 1줄 칸(폰 지킴)도 못 내림");
        }

        private static void RefundAllowedOtherwise(GrowthSettings s)
        {
            var run = Settled(87);
            Force(run, (GrowthNode.PhoneGuard, 2), (GrowthNode.FoodGuard, 1), (GrowthNode.AirControl, 3), (GrowthNode.Redirect, 1));
            int remaining = GrowthTree.RemainingPoints(run, s);
            bool leaf = GrowthTree.TryRefund(run, s, GrowthNode.Redirect);
            bool row1 = GrowthTree.TryRefund(run, s, GrowthNode.PhoneGuard);
            Check(leaf && row1 && run.GrowthRank(GrowthNode.Redirect) == 0 && run.GrowthRank(GrowthNode.PhoneGuard) == 1
                && GrowthTree.RemainingPoints(run, s) == remaining + 2,
                "기대는 칸이 없고 줄 잠금도 안 깨지면 한 단계씩 내려가고 포인트가 돌아옴 (방향 꺾기 1→0, 폰 지킴 2→1)");
            Check(!GrowthTree.TryRefund(run, s, GrowthNode.Redirect), "0단계 칸은 못 내림");

            var day = new RunProgress(5, 0);
            day.SetStarsForDevelopment(10);
            day.SetGrowthRank(GrowthNode.PhoneGuard, 1);
            Check(!GrowthTree.CanRefund(day, s, GrowthNode.PhoneGuard) && !GrowthTree.TryRefund(day, s, GrowthNode.PhoneGuard),
                "하루 중(정산 전)에는 내릴 수 없음");
        }

        private static void DropChainReachesZero(GrowthSettings s)
        {
            var run = new RunProgress(1, 0);
            var fx = new GrowthEffects(s);
            fx.Bind(run);
            var phone = new float[4];
            var food = new float[4];
            for (int rank = 0; rank <= 3; rank++)
            {
                Force(run, (GrowthNode.PhoneGuard, rank), (GrowthNode.FoodGuard, rank));
                phone[rank] = fx.PhoneDropChance(0.1f);
                food[rank] = fx.FoodDropChance(0.1f);
            }
            Force(run, (GrowthNode.PhoneStrap, 1), (GrowthNode.SealedBox, 1));
            float strap = fx.PhoneDropChance(0.1f), sealedBox = fx.FoodDropChance(0.1f);
            bool ok = Near(strap, 0f) && Near(sealedBox, 0f);
            float[] expected = { 0.1f, 0.07f, 0.04f, 0.02f };
            for (int rank = 0; rank <= 3; rank++) ok &= Near(phone[rank], expected[rank]) && Near(food[rank], expected[rank]);
            Check(ok, $"떨굼 사슬: 폰 {string.Join(" → ", Array.ConvertAll(phone, v => v.ToString("0.##")))} → 폰 끈 {strap:0.##}, "
                + $"음식 {string.Join(" → ", Array.ConvertAll(food, v => v.ToString("0.##")))} → 밀폐 용기 {sealedBox:0.##}");
        }

        private static void SaveFromV1KeepsRunClearsGrowth(GrowthSettings s)
        {
            RunProgress.SaveFileName = TestSave;
            try
            {
                File.WriteAllText(Path.Combine(Application.persistentDataPath, TestSave),
                    "{\"version\":1,\"day\":9,\"cash\":60500,\"debt\":140000,\"stars\":44,\"totalDeliveries\":24,"
                    + "\"growth\":[3,2,2,2,1,0,1,3,2,2,2,1,2,0,2,3,1,2,2,2,1]}");
                var old = RunProgress.Load();
                bool cleared = old != null;
                for (int i = 0; cleared && i < GrowthTree.NodeCount; i++) cleared = old.GrowthRank((GrowthNode)i) == 0;
                Check(old != null && old.Day == 9 && old.Cash == 60500 && old.Debt == 140000 && old.Stars == 44 && old.TotalDeliveries == 24
                    && cleared && GrowthTree.RemainingPoints(old, s) == 44,
                    $"옛 저장 파일(칸 21개, growthVersion 없음): 날짜·돈·빚·별 그대로, 찍은 칸만 비워 포인트 {(old != null ? GrowthTree.RemainingPoints(old, s) : -1)}개를 돌려받음");

                var saved = new RunProgress(6, 90000);
                saved.SetStarsForDevelopment(50);
                Force(saved, (GrowthNode.PhoneGuard, 3), (GrowthNode.PhoneStrap, 1), (GrowthNode.SpinPunch, 1), (GrowthNode.JetFuel, 2));
                saved.Save();
                string json = File.ReadAllText(Path.Combine(Application.persistentDataPath, TestSave));
                var loaded = RunProgress.Load();
                bool same = loaded != null && loaded.Day == 6 && loaded.Stars == 50;
                for (int i = 0; same && i < GrowthTree.NodeCount; i++) same = loaded.GrowthRank((GrowthNode)i) == saved.GrowthRank((GrowthNode)i);
                Check(same && json.Contains("\"growthVersion\":3"), "저장 왕복: growthVersion 3으로 쓰고 40칸 단계 그대로 읽음 (" + (loaded != null ? GrowthTree.Summary(loaded) : "실패") + ")");

                File.WriteAllText(Path.Combine(Application.persistentDataPath, TestSave),
                    "{\"version\":1,\"day\":7,\"cash\":3000,\"debt\":80000,\"stars\":20,\"totalDeliveries\":15,\"growthVersion\":2,"
                    + "\"growth\":[0,0,1,0,0,0,0,0,0,0,1]}");
                var oldRule = RunProgress.Load();
                Check(oldRule != null && oldRule.Day == 7 && oldRule.Stars == 20 && GrowthTree.SpentPoints(oldRule) == 0 && GrowthTree.RemainingPoints(oldRule, s) == 20,
                    "옛 이어짐 규칙의 저장(growthVersion 2, 빠른 기상 1·안전 착지 1): 날짜·별 그대로, 찍은 칸만 비워 포인트 20개를 돌려받음");
            }
            finally
            {
                RunProgress.DeleteSave();
                RunProgress.SaveFileName = PlayerSave;
            }
        }

        private static void DebtIs100000()
        {
            var economy = AssetDatabase.LoadAssetAtPath<DeliveryEconomySettings>(EconomyPath);
            Check(economy != null && economy.StartingDebt == 100000, $"시작 빚 {(economy != null ? economy.StartingDebt.ToString("N0") : "에셋 없음")}원 (기대 100,000)");
        }

        private static void CalloutsSkipRepeats()
        {
            var seen = new List<string>();
            Action<string> record = seen.Add;
            GrowthCallouts.Shown += record;
            try
            {
                GrowthCallouts.Show("확인 글자 A");
                GrowthCallouts.Show("확인 글자 A");
                GrowthCallouts.Show("확인 글자 B");
                GrowthCallouts.Show("확인 글자 A");
                var last = (Dictionary<string, float>)typeof(GrowthCallouts).GetField("lastShown", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                last["확인 글자 A"] -= 0.6f;
                GrowthCallouts.Show("확인 글자 A");
                bool spared = !GrowthCallouts.Drops(1f, 0f, "확인 글자 C");
                bool dropped = GrowthCallouts.Drops(1f, 1f, "확인 글자 D");
                Check(string.Join(",", seen) == "확인 글자 A,확인 글자 B,확인 글자 A,확인 글자 C" && spared && dropped,
                    "글자: 같은 글자는 0.5초 안에 다시 안 보냄, 기본 확률로는 떨궜을 것을 성장이 막으면 글자를 보냄 (" + string.Join(" / ", seen) + ")");
            }
            finally { GrowthCallouts.Shown -= record; }
        }
    }
}
