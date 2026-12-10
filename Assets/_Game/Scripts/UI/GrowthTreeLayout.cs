namespace DeliveryRider
{
    // Where each node sits on the tree window: the row comes from the tree, the column (0–12) from here. Column 6 is the
    // skill spine (무적 질주 → 불도저 → 제트팩) with each skill's upgrades right beside it. The side columns keep a node
    // under the node it hangs from where they can, so most lines run straight down; 맞기 sits left, 싸우기·이용하기 right.
    public static class GrowthTreeLayout
    {
        public const int Columns = 13, Spine = 6;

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
    }
}
