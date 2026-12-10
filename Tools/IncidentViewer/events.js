// 발생 사건 목록. now = 현재 게임 연출을 옮긴 것. 개선안은 같은 사건에 after 를 추가해 비교한다.
// 수치 출처: Assets/_Game/Scripts/Events/*, 사건 프리팹, 설정 에셋.
import * as A from './events-street.js';
import * as B from './events-actors.js';
import * as D from './events-disaster.js';
import * as N from './events-after.js';
import * as M from './events-medium-actors.js';
import * as W from './events-medium-vehicles.js';
import * as L from './events-low-street.js';
import * as S from './events-low-sky.js';

export const EVENTS = [
  { id: 'manhole', name: '맨홀 폭발', dur: 5, now: A.manholeNow, after: N.manholeAfter },
  { id: 'hydrant', name: '소화전 물기둥', dur: 5.5, now: A.hydrantNow, after: N.hydrantAfter },
  { id: 'banana', name: '바나나 껍질', dur: 4, now: A.bananaNow, after: L.bananaAfter },
  { id: 'wetmud', name: '젖은 진흙', dur: 7, now: A.mudNow, rider: { z: -14 } },
  { id: 'tire', name: '굴러오는 타이어', dur: 5, now: A.tireNow, after: W.tireAfter, rider: { z: -6, speed: 3.5 } },
  { id: 'melon', name: '거북 등껍질', dur: 5, now: A.shellsNow, after: N.shellsAfter },
  { id: 'flyer', name: '전단지', dur: 5, now: A.flyerNow, after: L.flyerAfter },
  { id: 'skydancer', name: '스카이댄서', dur: 6, now: A.dancerNow, after: L.dancerAfter },
  { id: 'duck', name: '오리 떼 횡단', dur: 8, now: B.ducksNow, after: L.ducksAfter, rider: { z: -16, speed: 4 } },
  { id: 'chicken', name: '닭 떼 추격', dur: 11, now: B.chickensNow, after: L.chickensAfter },
  { id: 'theft', name: '비둘기 음식 도둑', dur: 6, now: B.theftNow, after: M.theftAfter },
  { id: 'pigeonflock', name: '비둘기 떼 시야 가림', dur: 6, now: B.flockNow, after: L.flockAfter },
  { id: 'dog', name: '들이받는 개', dur: 10, now: B.dogNow, after: M.dogAfter, rider: { speed: 5 } },
  { id: 'monkey', name: '원숭이 납치', dur: 9, now: B.monkeyNow, after: M.monkeyAfter },
  { id: 'boxercat', name: '복서 고양이', dur: 13, now: B.boxerNow, after: M.boxerAfter },
  { id: 'muscleman', name: '근육맨', dur: 6, now: B.muscleNow, after: M.muscleAfter },
  { id: 'runningcrew', name: '러닝크루', dur: 7, now: B.crewNow, after: M.crewAfter },
  { id: 'celebrity', name: '연예인 팬 인파', dur: 17, now: B.celebrityNow, after: N.celebrityAfter, rider: { z: -10 } },
  { id: 'creeper', name: '크리퍼 폭발', dur: 6, now: D.creeperNow, after: N.creeperAfter, rider: { speed: 4 } },
  { id: 'ufo', name: 'UFO 납치', dur: 13, now: D.ufoNow, after: S.ufoAfter, rider: { speed: 4 } },
  { id: 'truck', name: '이사 트럭', dur: 12, now: D.truckNow, after: W.truckAfter },
  { id: 'dinosaur', name: '공룡', dur: 8, now: D.dinoNow, after: M.dinoAfter, rider: { speed: 4 } },
  { id: 'meteor', name: '운석', dur: 14, now: D.meteorNow, after: S.meteorAfter, rider: { speed: 5 } },
  { id: 'carhit', name: '차량 충돌', dur: 4.5, now: D.carNow, after: S.carAfter },
  { id: 'wreck', name: '차량 정면충돌', dur: 9, now: D.wreckNow, after: W.wreckAfter, rider: { speed: 0, z: 2, x: -3.5 } },
  { id: 'punch', name: '라이더 펀치', dur: 4, now: D.punchNow, after: S.punchAfter },
];
