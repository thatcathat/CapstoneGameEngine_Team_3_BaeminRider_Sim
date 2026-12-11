// 오프닝 시안에 소리를 붙여 들어 보는 부분. 시각은 DebtPrologue.cs 와 같다.
import { SceneSound } from './scene-sound.js';
// 파일, 시작(초), 화면에 쓰는 설명
export const NEW_SOUNDS = [
  ['opening_boom', 4.95, '쾅'], ['opening_alarm_clock_ring', 8.65, '자명종'], ['opening_piggy_bank_shake', 11.1, '저금통 흔들기'], ['opening_coin_drop_roll', 12.3, '동전'],
  ['opening_bag_shine', 14.15, '가방 빛남'], ['opening_door_open', 19.2, '문 열림'], ['opening_run_steps_leave', 19.34, '뛰는 발소리'],
];
// 이미 있던 소리와 그것을 조금 바꾼 소리: 파일, 시작, 크기
const OLD_SOUNDS = [
  ['opening_yell_far', .45, 1], ['opening_yell_far2', 1.15, 1], ['opening_yell_far', 1.85, 1], ['opening_pigeons', .45, 1],
  ['land_hard', 3.15, .7], ['land_hard', 3.6, .7], ['land_hard', 4.05, .7],
  ...[5.8, 5.95, 6.1, 6.25, 6.4, 6.55].map(t => ['loading_feed', t, .07]), ...[5.98, 6.14, 6.3, 6.46, 6.62, 6.78, 6.94, 7.08].map(t => ['opening_count_tick', t, 1]),
  ['angry_owner', 13.45, 1], ['opening_bag_lift', 16.55, 1], ['opening_bag_on', 17.6, 1], ['combo_4', 18.5, .6],
];

export class IntroSound extends SceneSound { constructor() { super(NEW_SOUNDS, OLD_SOUNDS); } }
