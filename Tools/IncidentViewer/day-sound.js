// 하루 시작·하루 끝·엔딩의 소리. 파일, 시작(초, 여러 번이면 배열), 하나씩 듣기 단추 이름(없으면 단추 없음), 크기.
// 발소리의 시각은 시안에서 모델의 발이 땅에 닿는 때를 잰 것이다.
export const START = [[
  ['day_morning_birds', 0, '아침 새소리', .5], ['day_door_open', .45, '문 열림'], ['day_door_close', 3.1, '문 닫힘'],
  ['step_floor', [1.48, 1.9, 2.3, 2.72], '실내 발소리'], ['step_street_1', [3.14, 3.96, 4.78, 5.62, 6.44], '거리 발소리'], ['step_street_2', [3.56, 4.38, 5.2, 6.04]],
], []];

export const FINISH = [[
  ['day_paper_fly', 3.5, '영수증 펄럭임'], ['day_paper_slap', 6.15, '화면에 철썩'],
], []];

export const PAYOFF = [[
  ['step_street_1', [.64, 1.8], '', .35], ['step_street_2', [1.2, 2.36], '', .35], ['step_street_1', [2.8, 4.24, 5.18], '발소리', 1], ['step_street_2', [3.54, 4.66, 5.72], '', 1],
  ['ending_glint', 7.25, '선글라스 번쩍'], ['ending_gun_spin', 8.45, '머니건 돌리기'], ['ending_gun_cock', 9.35, '철컥'], ['ending_money', 10.15, '돈 난사'],
  ['ending_clock_fall', 16.03, '시계 떨어짐'], ['ending_soul', 16.05, '영혼'], ['ending_gun_empty', 18.85, '틱, 틱'], ['ending_coin_flick', 19.75, '동전 튕기기'], ['ending_coin_head', 20.5, '머리에 딱'], ['ending_coin_heap', 20.96, '땡그랑'],
  ['ending_stamp', 21.75, '완납 도장'], ['ending_fall', 25.45, '뒤로 넘어감'],
  ...[23.46, 24.1, 24.66, 25.24, 25.84, 26.42, 26.96].map((t, i) => [i % 2 ? 'step_street_2' : 'step_street_1', t, '', i < 4 ? .65 : .35]),
], [
  // 할아버지가 발을 까딱이고, 시계가 째깍이다가, 주인공을 알아본다. 끝에는 카드와 함께 축하 소리.
  ...[.36, .78, 1.2, 1.62].map(t => ['land_soft', t, .5]), ...[.2, .7, 1.2, 1.7].map(t => ['opening_count_tick', t, .8]), ['muscleman_notice', 2.05, .6], ['tip_fanfare', 28.85, 1], ['loading_tear', -99, .12],
]];
