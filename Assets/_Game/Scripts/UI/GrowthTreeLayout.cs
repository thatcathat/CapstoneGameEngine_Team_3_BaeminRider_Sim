using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Where each node sits on the tree window and how the lines run. Tree pixels from the scrolling content's top-left
    // corner, y down. The row comes from the tree, the column (0–12) from here. Column 6 is the skill spine (무적 질주 →
    // 불도저 → 제트팩) with each skill's upgrades right beside it. The side columns keep a node under the node it hangs
    // from where they can, so most lines run straight down; 맞기 sits left, 싸우기·이용하기 right. The legacy margins are equal,
    // so the spine is the tree's middle; the left one holds the row captions, the right one the scroll bar.
    public static class GrowthTreeLayout
    {
        public const int Columns = 13, Spine = 6;
        public const float Width = 1200f, GridLeft = 72f, GridRight = 72f;
        public const float RowTop = 14f, NodeWidth = 66f, NodeHeight = 76f, RowGap = 24f;
        // Lines: thickness, and how far into the gap under a row a skill's bracket (BracketDrop) and a line that changes
        // column on its way down (BusDrop) run. Never the same height, so the two never read as one line.
        public const float LineWidth = 8f, BracketDrop = 8f, BusDrop = 16f, BottomMargin = 28f;

        private static readonly int[] ColumnOf =
        {
            // 1줄: 폰 지킴, 음식 지킴, 빠른 기상, 빠른 발, 점프력, 긴 팔, 강펀치, 공중 조종
            0, 2, 4, 3, 11, 8, 9, 12,
            // 2줄: 폰 끈, 밀폐 용기, 안전 착지, 방향 꺾기, 빠른 탈출, 동물 쳐내기, 시간 연장, 2단 점프
            0, 1, 4, 12, 8, 9, 3, 11,
            // 3줄: 무적 질주, 무적 연장, 무적 2회, 차 쳐내기, 맷집, 착지 가속, 도둑 잡기
            6, 5, 7, 9, 4, 12, 2,
            // 4줄: 불도저, 불도저 연장, 거대화, 폭주, 도미노, 인간 볼링, 활공, 공중 배달, 분노 가속, 퇴치 수당
            6, 4, 5, 7, 8, 9, 11, 12, 3, 10,
            // 5줄: 제트팩, 제트팩 연료, 제트팩 2회, 인간 대포, 체공 수당, 위험 수당, 회전 주먹
            6, 5, 7, 12, 11, 3, 9,
        };

        public static int Column(GrowthNode node) => ColumnOf[(int)node];

        private static float Gap(bool compact) => compact ? RowGap + 8f : RowGap;

        public static float RowY(int row, bool compact) =>
            (compact ? RowTop + 8f : RowTop) + row * (NodeHeight + Gap(compact));

        // The whole tree's height: the last row, the bracket under it and a margin.
        public static float Height(bool compact) => RowY(GrowthTree.RowCount - 1, compact) + NodeHeight + BottomMargin;

        public static Rect NodeBox(GrowthNode node, bool compact)
        {
            float pitch = (Width - GridLeft - GridRight) / Columns;
            float left = GridLeft + (compact ? 32f : 0f) + Column(node) * pitch + (pitch - NodeWidth) * 0.5f;
            return new Rect(left, RowY(GrowthTree.Info(node).Row, compact), NodeWidth, NodeHeight);
        }

        // The line from a parent to a child as corner points, every piece level or upright. A row below: from the
        // parent's bottom middle down to the child's top middle, turning in the gap just above the child's row when the
        // columns differ, so it runs between the cards instead of across them. A skill's upgrade in the same row hangs
        // from a bracket under the row: parent's bottom middle → child's bottom middle.
        public static List<Vector2> Route(GrowthNode parent, GrowthNode child, bool compact)
        {
            Rect from = NodeBox(parent, compact), to = NodeBox(child, compact);
            var start = new Vector2(from.center.x, from.yMax);
            if (GrowthTree.Info(parent).Row >= GrowthTree.Info(child).Row)
            {
                float bracket = from.yMax + BracketDrop;
                return new List<Vector2>
                {
                    start, new Vector2(start.x, bracket), new Vector2(to.center.x, bracket), new Vector2(to.center.x, to.yMax),
                };
            }
            var end = new Vector2(to.center.x, to.yMin);
            if (Mathf.Abs(start.x - end.x) < 0.5f) return new List<Vector2> { start, end };
            float bus = to.yMin - Gap(compact) + (compact ? BusDrop + 6f : BusDrop);
            return new List<Vector2> { start, new Vector2(start.x, bus), new Vector2(end.x, bus), end };
        }
    }
}
