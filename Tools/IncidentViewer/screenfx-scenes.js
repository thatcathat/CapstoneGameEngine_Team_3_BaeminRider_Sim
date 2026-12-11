// 상황별 장면(scene)과 화면 연출(fx). scene 은 기존 사건 장면을 쓰고, 중요한 순간을 m.at 에 적는다.
// fx(f): f.t = 지금 시각, f.on = 제안 연출을 켰는지, f.k = 세기, f.since(이름) = 그 순간부터 지난 초(아직이면 -1).
// 화면 색은 f.look, 기울기·확대는 f.cam 에 쓴다.
import { V, Actor } from './core.js';
import { carNow, punchNow } from './events-disaster.js';
import { monkeyNow } from './events-actors.js';
import { bananaNow, prim, CUBE, std } from './events-street.js';
import * as A from './screenfx-art.js';
const { lerp, clamp, smooth } = A, ease = (x, s) => Math.exp(-x * s);
const crashAt = (c, m, name = 'hit', stop = .09) => { if (!(name in m.at) && c.rider.state === 'air') { m.mark(name); m.stop(stop); } };
const lengthwise = car => { if (car.size.x > car.size.z) car.holder.rotation.y = Math.PI / 2; return car; };
const clock = s => { const n = Math.max(0, Math.ceil(s)); return Math.floor(n / 60) + ':' + String(n % 60).padStart(2, '0'); };

// 세게 맞은 순간: 멈칫 → 색이 빠진 한 컷 → 붉은 뾰족 띠 → 천천히 제 색으로
function impact(f, u, { dir, power = 1 }) {
  if (u < 0) return;
  if (u < .09) { f.look.sat = .12; f.look.contrast = 1.45; A.lines(f.g, f.W, { color: A.INK, n: 60, from: .4, alpha: .85 * f.k, width: 17, t: 1, x: f.rx, y: f.ry }); }
  else f.look.sat = Math.min(f.look.sat, lerp(1 - .5 * f.k * power, 1, smooth(.1, 1.3, u)));
  const q = 1 - smooth(.06, .8, u);
  f.rim({ color: A.RED, depth: 120 * power * (.35 + .65 * q) * q, alpha: .9 * q, spiky: .9, dir });
  f.cam.roll += 3.2 * power * ease(u, 4.5) * Math.cos(u * 17); f.cam.zoom += .05 * power * ease(u, 7);
}
// 넘어뜨린 사람이 날아가 눕는다
const topple = (a, v, dt) => { v.y -= 9.81 * dt; a.p.addScaledVector(v, dt); a.body.rotation.x = Math.max(-Math.PI / 2, a.body.rotation.x - 5 * dt); if (a.p.y < 0) { a.p.y = 0; v.multiplyScalar(.6); v.y = 0; } };
// 받는 사람에게 주먹으로 전달한다. slow: 직전에 느려진다.
const deliver = slow => (c, m) => { const tick = punchNow(c); return (dt, t) => { tick(dt, t); if (slow && t > 1.35 && !('slow' in m.at)) { m.mark('slow'); m.rate(.4, 1.3); } if (t > 1.9 && !('hit' in m.at)) { m.mark('hit'); m.stop(slow ? .12 : .06); c.kick(12); } }; };

export const SCENES = [
  { id: 'hit', name: '세게 맞았을 때', group: '맞았을 때', dur: 4, marks: [['맞는 순간', 'hit', .02], ['날아가는 중', 'hit', .4]],
    now: '카메라 흔들림, 만화 글자',
    add: ['맞는 순간 0.09초 멈칫하고 색이 빠진 한 컷', '맞은 쪽이 더 두꺼운 붉은 비네팅', '화면이 살짝 기울었다 돌아옴', '날아가는 동안 흰 속도선'],
    scene(c, m) { const tick = carNow(c); return (dt, t) => { tick(dt, t); crashAt(c, m); if (c.rider.state === 'roll' && !('land' in m.at)) m.mark('land'); }; },
    fx(f) {
      const u = f.since('hit'), l = f.since('land');
      if (f.on) { if (u > .09 && l < 0) A.lines(f.g, f.W, { alpha: .85 * f.k * (1 - smooth(.6, 1, u)), from: .55, width: 19, t: f.t }); impact(f, u, { dir: { y: -1 } }); if (l >= 0) f.cam.y += 16 * ease(l, 14); }
      A.comic(f.g, 'collision_1', f.W / 2 + 290, 420, u); f.hud({});
    } },

  { id: 'light', name: '가볍게 부딪혔을 때', group: '맞았을 때', dur: 3, rider: { z: -6 }, marks: [['부딪힘', 'hit', .06]],
    now: '약한 카메라 흔들림',
    add: ['부딪힌 쪽 가장자리에만 짧은 주황 자국', '아주 작은 기울기', '세게 맞은 것과 한눈에 구분됨'],
    scene(c, m) {
      const n = new Actor(c, 'Npc1', { clip: 'Idle_Npc1' }); n.p.set(-.75, 0, 1.5); n.face(V(0, 0, -1)); let v;
      return dt => { const r = c.rider; if (!v && r.p.z > .8) { m.mark('hit'); c.kick(7); r.v.set(2.4, 0, 2.5); v = V(-3.4, 2.6, 3.5); } if (v) { topple(n, v, dt); r.target = V(0, 0, 7); } };
    },
    fx(f) { const u = f.since('hit'); if (f.on && u >= 0) { const q = 1 - smooth(.04, .42, u); f.rim({ color: A.AMBER, depth: 120 * q, alpha: .85 * q, dir: { x: 1 }, only: true, bands: 2 }); f.cam.roll += 1.1 * ease(u, 7) * Math.cos(u * 15); } f.hud({}); } },

  { id: 'combo', name: '연달아 맞았을 때', group: '맞았을 때', dur: 7, marks: [['1번째', 'h0', .12], ['2번째', 'h1', .25], ['3번째', 'h2', .25], ['어지러움', 'h2', 1.2]],
    now: '맞을 때마다 같은 흔들림',
    add: ['맞을수록 비네팅이 두꺼워지고 남아 있음', '머리 위로 도는 별', '화면이 천천히 휘청임'], note: '게임이 이미 세고 있는 8초 안 연속 피격에만 나옵니다.',
    scene(c, m) {
      const hits = [1, 2.25, 3.5], from = [1, -1, 1];
      const tires = hits.map(() => { const a = new Actor(c, 'Tire', { centre: true }), thin = Math.min(a.size.x, a.size.y, a.size.z); if (a.size.y === thin) a.holder.rotation.z = Math.PI / 2; else if (a.size.z === thin) a.holder.rotation.y = Math.PI / 2; return a.show(false); });
      return (dt, t) => hits.forEach((h, i) => {
        const a = tires[i], r = c.rider, k = (t - h + .8) / .8; if (`h${i}` in m.at || k < 0) return;
        a.show(true); a.p.set(r.p.x + from[i] * 8 * (1 - k), .585, r.p.z + 2.4 * (1 - k)); a.face(V(-from[i], 0, -.3)); a.body.rotation.x += 14 * dt;
        if (k >= 1) { a.show(false); r.crash(V(-from[i] * 3.2, 7.5, 3)); m.mark('h' + i); m.stop(.07 + i * .02); }
      });
    },
    fx(f) {
      const n = [0, 1, 2].filter(i => f.since('h' + i) >= 0).length, u = n ? f.since('h' + (n - 1)) : -1;
      if (f.on && n) {
        const stay = 1 - smooth(1.6, 2.9, u);
        if (n > 1) { f.rim({ color: A.RED, depth: (n * 34 + 8 * Math.sin(f.t * 5)) * stay, alpha: .62 * stay }); f.look.sat = 1 - .16 * n * stay * f.k; f.cam.roll += Math.sin(f.t * 2.3) * .9 * (n - 1) * stay; f.cam.zoom += .012 * n * stay; A.dizzy(f.g, f.rx, f.ry - 130, f.t, stay * smooth(.5, .8, u)); }
        impact(f, u, { dir: { x: n === 2 ? 1 : -1 }, power: .65 + .17 * n });
      }
      if (n) A.comic(f.g, 'tire_1', f.W / 2 + 290, 430, u); f.hud({});
    } },

  { id: 'held', name: '원숭이에게 잡혔을 때', group: '위험할 때', dur: 8, marks: [['잡힘', 'held', .3], ['버티는 중', 'held', 2], ['탈출', 'free', .1]],
    now: 'A·D 연타 안내',
    add: ['잡힌 동안 보라색 띠가 점점 조여 옴', 'A·D를 누를 때마다 띠가 밀려남', '풀려나는 순간 띠가 밖으로 터짐'],
    scene(c, m) { const tick = monkeyNow(c); return (dt, t) => { tick(dt, t); if (c.rider.state === 'held' && !('held' in m.at)) m.mark('held'); crashAt(c, m, 'free', .06); }; },
    fx(f) {
      const u = f.since('held'), e = f.since('free');
      if (u >= 0 && e < 0) {
        const n = Math.floor(u / .24), s = (u % .24) / .24, push = (1 - s) ** 2;
        if (f.on) { f.rim({ color: A.PLUM, depth: (80 + 34 * Math.min(u, 4) - 46 * push) * smooth(0, .25, u), alpha: .9 }); f.look.sat = 1 - .25 * f.k; f.cam.roll += (n % 2 ? 1 : -1) * 1.1 * push; f.cam.zoom += .03 * smooth(0, .4, u); }
        for (const i of [0, 1]) { const down = n % 2 === i, y = 800 - (down ? 24 * (1 - s) : 0); A.box(f.g, f.W / 2 - 92 + i * 104, y, 80, 76, 16, down ? A.YELLOW : A.PAPER, 4, 6); A.word(f.g, 'AD'[i], f.W / 2 - 52 + i * 104, y + 40, 44); }
      }
      if (f.on && e >= 0) { const q = 1 - smooth(0, .45, e); f.rim({ color: A.PLUM, depth: 170 * q * q, alpha: .9 * q, spiky: .6 }); A.lines(f.g, f.W, { alpha: .85 * f.k * (1 - smooth(.3, .7, e)), from: .55, t: f.t }); }
      A.comic(f.g, 'monkey_1', f.W / 2 + 290, 420, u); f.hud({});
    } },

  { id: 'police', name: '경찰에 쫓길 때', group: '위험할 때', dur: 6, marks: [['수배 시작', 'want', .25], ['쫓기는 중', 'want', 2.2]],
    now: '오른쪽 위 수배 카드',
    add: ['왼쪽은 빨강, 오른쪽은 파랑 띠가 번갈아 번짐', '1초에 한 번꼴로 느리게 바뀌어 눈이 덜 피곤함', '별이 많을수록 두꺼워짐'],
    scene(c, m) {
      const car = lengthwise(new Actor(c, 'Car_Npc2')); car.p.set(-2.7, 0, 4); car.face(V(0, 0, 1));
      const lamps = [A.RED, A.BLUE].map((q, i) => { const s = prim(car.o, CUBE, std(1, 1, 1), V(i ? .28 : -.28, car.size.y + .08, 0), V(.5, .18, .3)); s.material.color.set(q); s.material.emissive.set(q); return s; });
      return (dt, t) => { if (t > .9 && !('want' in m.at)) m.mark('want'); const want = c.rider.p.z + (t < .9 ? 13 : 6 + Math.sin(t * 1.3) * 1.2); car.p.z = lerp(car.p.z, want, 1 - Math.exp(-2 * dt)); lamps.forEach((s, i) => s.material.emissiveIntensity = Math.sin(t * 6 + i * Math.PI) > 0 ? 1.4 : 0); };
    },
    fx(f) {
      const u = f.since('want');
      if (f.on && u >= 0) { const s = Math.sin(u * Math.PI * 1.9), a = smooth(0, .2, u); for (const [x, color] of [[-1, A.RED], [1, A.BLUE]]) { const n = smooth(-.5, .7, -s * x); f.rim({ color, depth: (34 + 76 * n) * a, alpha: (.35 + .5 * n) * a, dir: { x }, only: true, bands: 2 }); } }
      if (u >= 0) { f.g.save(); f.g.translate(f.W - 24 - 330 * A.pop(clamp(u / .25)), 22); A.box(f.g, 0, 0, 330, 72, 18, A.PAPER); A.word(f.g, '★★', 64, 38, 34, A.RED); A.word(f.g, '경찰이 쫓아옵니다', 212, 38, 24); f.g.restore(); }
      f.hud({});
    } },

  { id: 'low', name: '시간이 부족할 때', group: '시간', dur: 13.6, rider: { speed: 8, z: -40 }, marks: [['20초', 0, .12], ['10초', 0, 3.05], ['5초', 0, 8.08], ['2초', 0, 11.08]],
    now: '20초부터 시계 칸이 노랗게',
    add: ['20초: 시계가 한 번 크게 튐', '10초부터: 1초마다 주황 비네팅이 심장처럼 뜀', '5초부터: 붉은색으로 바뀌고 시계가 떨림', '가운데는 늘 비워 길이 보임'], note: '시안에서는 20초에서 10초까지를 3배 빠르게 감습니다.',
    left: t => t < 3 ? 20 - t / 3 * 10 : 13 - t,
    scene(c) { const a = lengthwise(new Actor(c, 'Car_Npc1')); a.p.set(2.8, 0, 0); a.face(V(0, 0, -1)); const n = new Actor(c, 'Npc2', { clip: 'Idle_Npc2' }); n.p.set(-7.6, .08, 24); n.face(V(0, 0, -1)); return dt => { a.p.z -= 9 * dt; if (a.p.z < c.rider.p.z - 14) a.p.z = c.rider.p.z + 60; }; },
    fx(f) {
      const s = Math.max(0, this.left(f.t)), n = Math.ceil(s), b = n - s, hot = s <= 5, near = 1 - s / 10, beat = ease(b, 5) + .45 * ease(Math.abs(b - .26), 16); let bump = 0, shake = 0;
      if (f.on && f.t < 1.2) bump = .34 * ease(f.t, 4);
      if (f.on && s > 0 && s <= 10) {
        f.rim({ color: hot ? A.RED : A.AMBER, depth: lerp(34, 90, near) + beat * lerp(40, 95, near), alpha: lerp(.5, .82, near) + .1 * beat }); bump = beat * lerp(.14, .34, near);
        if (hot) { shake = Math.sin(f.t * 60) * 3 * ease(b, 4); f.cam.zoom += .018 * beat; f.look.sat = 1 - .18 * near * f.k; }
      }
      f.hud({ clock: clock(s), plate: f.on && hot ? A.CORAL : A.YELLOW, bump, shake, meters: Math.max(8, Math.round(118 - f.t * 8)) });
    } },

  { id: 'late', name: '지각한 순간', group: '시간', dur: 5, rider: { speed: 8, z: -20 }, marks: [['지각', 'late', .14], ['지각 뒤', 'late', 2]],
    now: '시계가 “지각 +”로 바뀜',
    add: ['화면이 짧게 멈칫하고 기울었다 돌아옴', '색이 한 번 빠졌다가 돌아옴', '그 뒤에는 얇은 벽돌색 띠만 조용히 남음'],
    scene(c, m) { return (dt, t) => { if (t > 1.5 && !('late' in m.at)) { m.mark('late'); m.stop(.08); c.kick(10); } }; },
    fx(f) {
      const u = f.since('late'), s = 1.5 - f.t, q = smooth(0, .7, u); let bump = 0;
      if (f.on && u < 0) f.rim({ color: A.RED, depth: 100 + 90 * ease(Math.ceil(s) - s, 5), alpha: .85 });
      if (f.on && u >= 0) {
        f.look.sat = lerp(1 - .85 * f.k, 1, smooth(.15, 1.5, u)); f.look.bright = lerp(1 - .18 * f.k, 1, smooth(.1, .9, u)); f.rim({ color: A.BRICK, depth: lerp(230, 30, q), alpha: lerp(.9, .6, q) }); f.cam.roll += 1.8 * ease(u, 6) * Math.cos(u * 16); bump = .4 * ease(u, 5);
      }
      f.hud({ clock: u < 0 ? clock(s) : '지각 +' + clock(u + .01), plate: u < 0 ? A.YELLOW : '#ffd7cf', bump });
    } },

  { id: 'lost', name: '음식을 떨어뜨렸을 때', group: '음식', dur: 8, marks: [['떨어짐', 'hit', .6], ['찾는 중', 'hit', 2.4], ['되찾음', 'got', .15]],
    now: '목표 카드가 “회수”로 바뀜',
    add: ['떨어진 음식만 밝게 남겨 어디 있는지 바로 보임', '되찾을 때까지 차가운 남색 띠가 얇게 남음', '되찾으면 민트색으로 밖으로 사라짐'],
    scene(c, m) {
      const tick = bananaNow(c), b = new Actor(c, 'Box', { height: .5 }).show(false); m.food = b.p; let v;
      return (dt, t) => {
        tick(dt, t); const r = c.rider; crashAt(c, m, 'hit', .06); if ('got' in m.at || !('hit' in m.at)) return;
        if (!v) { v = V(-2, 5, 2.2); b.p.set(r.p.x, 1.1, r.p.z); b.show(true); }
        if (b.p.y > 0 || v.y > 0) { v.y -= 14 * dt; b.p.addScaledVector(v, dt); b.o.rotation.y += 5 * dt; if (b.p.y < 0) { b.p.y = 0; v.y = v.y < -2 ? -v.y * .35 : 0; v.x *= .5; v.z *= .5; } }
        if (r.state !== 'run') return;
        const d = b.p.clone().sub(r.p).setY(0); r.target = d.clone().normalize().multiplyScalar(4.5); if (d.length() < .5) { m.mark('got'); b.show(false); r.target = V(0, 0, 7); }
      };
    },
    fx(f) {
      const u = f.since('hit'), e = f.since('got'), lost = u >= 0 && e < 0;
      if (f.on && lost) {
        const p = f.at(f.m.food, .25), y = p.y - 92 - Math.abs(Math.sin(f.t * 4.5)) * 18; f.look.sat = 1 - .25 * f.k;
        A.spot(f.g, f.W, p.x, p.y, lerp(620, 120, smooth(.1, .45, u)), { alpha: .66 * f.k * smooth(.1, .3, u) * (1 - smooth(1.5, 2.1, u)) }); f.rim({ color: A.NAVY, depth: 44 + 7 * Math.sin(f.t * 3), alpha: .75 * smooth(0, .4, u) }); A.wedge(f.g, [[p.x, y + 42], [p.x - 32, y], [p.x + 32, y]], A.YELLOW);
      }
      if (f.on && e >= 0) { const q = 1 - smooth(0, .55, e); f.rim({ color: A.MINT, depth: 120 * q, alpha: .9 * q }); }
      if (f.on && u >= 0) f.cam.roll += 2 * ease(u, 5) * Math.cos(u * 15);
      A.comic(f.g, 'banana_1', f.W / 2 - 290, 420, u); f.hud(lost ? { title: '회수  떨어진 음식', icon: 'Alert', mint: '#ffd7cf', meters: 3 } : {});
    } },

  { id: 'success', name: '정시 배달 성공', group: '잘했을 때', dur: 4.4, marks: [['전달', 'hit', .15], ['축하', 'hit', .7]],
    now: '보상 카드, 주먹 효과',
    add: ['민트색 띠가 밖으로 퍼지며 사라짐', '양옆에서 종잇조각이 튐', '색이 잠깐 선명해짐'],
    scene: deliver(false),
    fx(f) {
      const u = f.since('hit');
      if (f.on && u >= 0) { const q = 1 - smooth(.05, .7, u); f.rim({ color: A.MINT, depth: 150 * q, alpha: .95 * q }); f.look.sat = 1 + .3 * f.k * (1 - smooth(.2, 1.4, u)); f.cam.zoom += .035 * ease(u, 6); A.confetti(f.g, f.W, u, { n: Math.round(46 * f.k) }); }
      A.comic(f.g, 'punch_1', f.W / 2 + 290, 420, u); A.reward(f.g, f.W, u - .1); f.hud({ meters: u < 0 ? 4 : 1 });
    } },

  { id: 'clutch', name: '아슬아슬하게 성공', group: '잘했을 때', dur: 5.2, marks: [['전달 직전', 'slow', .5], ['전달', 'hit', .2]],
    now: '정시 배달과 똑같음',
    add: ['3초 이내로 남기고 전달하면 순간 느려짐', '붉던 화면이 금색 속도선으로 뒤집힘', '정시 배달보다 많은 종잇조각'],
    scene: deliver(true),
    fx(f) {
      const u = f.since('hit'), w = f.since('slow'), s = u < 0 ? Math.max(1.05, 2.9 - f.t * .75) : 1.05;
      if (f.on && u < 0) { f.rim({ color: A.RED, depth: 125 + 80 * ease(Math.ceil(s) - s, 5), alpha: .85 }); if (w >= 0) { f.cam.zoom += .07 * smooth(0, .5, w); f.look.sat = 1 - .45 * f.k * smooth(0, .4, w); } }
      if (f.on && u >= 0) {
        const q = 1 - smooth(.1, .9, u); A.lines(f.g, f.W, { color: A.GOLD, alpha: .95 * f.k * (1 - smooth(.35, .9, u)), from: .5, width: 20, t: f.t }); f.rim({ color: A.GOLD, depth: 130 * q, alpha: .95 * q, spiky: .6 }); f.look.sat = 1 + .35 * f.k * (1 - smooth(.3, 1.6, u)); f.cam.zoom += .07 * ease(u, 6);
        A.confetti(f.g, f.W, u, { n: Math.round(84 * f.k), colors: [A.GOLD, A.YELLOW, A.PAPER, A.MINT] });
      }
      A.comic(f.g, 'punch_1', f.W / 2 + 290, 480, u); A.reward(f.g, f.W, u - .1); f.hud({ clock: clock(s), plate: A.YELLOW, meters: u < 0 ? 4 : 1 });
    } },

  { id: 'star', name: '무적으로 달릴 때', group: '잘했을 때', dur: 6, rider: { speed: 7, z: -24 }, marks: [['시작', 'star', .12], ['질주', 'star', 1.5], ['끝나기 직전', 'star', 3.4]],
    now: '라이더 주변 반짝이',
    add: ['금색 띠와 속도선', '끝나기 1초 전부터 띠가 깜빡여 남은 시간을 알림'],
    scene(c, m) {
      const crowd = ['Npc1', 'Npc4', 'Npc5'].map((n, i) => { const a = new Actor(c, n, { clip: 'Idle_' + n }); a.p.set([.3, -.4, .2][i], 0, 2 + i * 14); a.face(V(0, 0, -1)); return { a }; });
      return (dt, t) => {
        const r = c.rider; if (t > .6 && !('star' in m.at)) { m.mark('star'); r.target = V(0, 0, 14); } if (t > 4.9) r.target = V(0, 0, 7);
        for (const n of crowd) { if (!n.v && n.a.p.z - r.p.z < .9) { n.v = V(n.a.p.x * 14, 8, 17); c.kick(6); } if (n.v) topple(n.a, n.v, dt); }
      };
    },
    fx(f) {
      const u = f.since('star');
      if (f.on && u >= 0 && u < 4.4) { const a = smooth(0, .2, u), end = u > 3.3; f.rim({ color: A.GOLD, depth: (46 + 100 * ease(u, 5) + 8 * Math.sin(f.t * 8)) * a * (end && Math.sin((u - 3.3) * Math.PI * 5) > 0 ? .25 : 1), alpha: .85 * a }); A.lines(f.g, f.W, { alpha: .7 * f.k * a * (end ? .5 : 1), from: .5, width: 17, t: f.t }); f.look.sat = 1 + .25 * f.k * a; }
      f.hud({});
    } },
];
