// NPC 감정 장면. 수치(걷기 1.1~1.65m/s, 펀치 8·5, 추격 = 라이더 속도의 80%, 예고 0.45초, 반격 11·5.5)는 게임 값.
import { THREE, V, lerp, clamp, rng, Actor } from './core.js';
import { kit, bone, at } from './fx-medium.js';
import { board } from './emotes-art.js';
import { Body, BODY } from './emotes-body.js';

export const OPT = { style: 'symbol', rate: 'mid', pick: 'hum' };
const RATE = { low: [14, 2], mid: [8, 4], high: [3.6, 8] };
// 평소 감정이 나올 비율
const DAILY = [['hum', 30], ['joy', 22], ['question', 16], ['love', 16], ['sleepy', 16]];
const draw = (list, r) => { let k = r * list.reduce((a, x) => a + x[1], 0); for (const [id, w] of list) if ((k -= w) < 0) return id; return list[0][0]; };
const WALK = .07, CALM = new THREE.Color(1, 1, 1), FURY = new THREE.Color().setRGB(.95, .3, .24, THREE.SRGBColorSpace);

class Person {
  constructor(c, n, p, dir, speed = 0) {
    this.c = c; this.id = 'Npc' + n; this.a = new Actor(c, this.id, { clip: 'Idle_' + this.id }); this.a.p.copy(p); this.a.face(dir);
    this.dir = dir.clone(); this.speed = speed; this.head = bone(this.a, 'mixamorigHead'); this.mode = 'walk'; this.since = 0; this.floor = p.y; this.base = [];
    if (this.a.action) this.a.action.time = c.random() * 2;
  }
  get p() { return this.a.p; }
  say(id, life = 2.6, wait = 0) { this.mood = { id, at: this.c.t + wait, life }; }
  busy(t) { return this.mood && t < this.mood.at + this.mood.life; }
  go(mode) { this.mode = mode; this.since = this.c.t; }
  // 맞거나 치임: 날아가 누웠다가 일어난 뒤 after 감정. angry 면 게임의 추격·반격으로 이어진다.
  hit(v, after) { this.v = v.clone(); this.after = after; this.mood = null; this.a.face(V(-v.x, 0, -v.z)); this.go('fly'); }
  rage(k) { if (!this.base.length) this.a.eachMaterial(m => this.base.push([m, m.color.clone()])); for (const [m, q] of this.base) m.color.copy(q).multiply(CALM.clone().lerp(FURY, k)); }
  step(dt, t, fx) {
    this.body?.restore(); const a = this.a, q = t - this.since, r = this.c.rider, b = a.body;
    if (this.mode === 'walk') {
      const v = this.speed && !(this.hold > t) ? this.speed : 0; a.play((v ? 'Walk_' : 'Idle_') + this.id, v ? v / 1.35 : 1, .25);
      if (v) { a.turn(this.dir, 5 * dt); a.p.addScaledVector(this.dir, v * dt); }
    } else if (this.mode === 'fly') {
      this.v.y -= 9.81 * dt; a.p.addScaledVector(this.v, dt); b.rotation.x = Math.max(-Math.PI / 2, b.rotation.x - 5 * dt);
      if (a.p.y <= this.floor && this.v.y < 0) { a.p.y = this.floor; if (!this.landed) { this.landed = true; fx.burst(a.p.clone(), 12, 1.1); fx.ring2(a.p, 1.9, .32); this.say('dizzy', 1.7, .25); } this.v.multiplyScalar(.6).setY(0); if (this.v.length() < .4) this.go('down'); }
    } else if (this.mode === 'down') { if (q > 1.5) this.go('up'); }
    else if (this.mode === 'up') {
      const k = clamp(q / .55); b.rotation.x = -Math.PI / 2 * (1 - k * k * (3 - 2 * k));
      if (k === 1) { if (this.after === 'angry') { this.say('angry', 99); this.go('fume'); } else { this.say(this.after, BODY.has(this.after) ? 4 : 3.2, .1); this.go('react'); } }
    } else if (this.mode === 'react') { a.play('Idle_' + this.id, 1, .2); if (q < 2.2) a.turn(r.p.clone().sub(a.p), 6 * dt); if (q > (BODY.has(this.after) ? 4.3 : 3.4)) { this.dir = V(a.p.x > 0 ? .5 : -.5, 0, 1).normalize(); this.speed ||= 1.35; this.go('walk'); } }
    else if (this.mode === 'fume') { a.play('Idle_' + this.id, 1.8, .1); a.turn(r.p.clone().sub(a.p), 8 * dt); this.rage(clamp(q / .4) * .75); a.body.position.x = Math.sin(t * 60) * .012; if (q > 1.5) { a.body.position.x = 0; this.go('chase'); } }
    else if (this.mode === 'chase') {
      const d = r.p.clone().sub(a.p).setY(0), l = d.length(); a.turn(d, 12 * dt);
      if (l > 1.25) { a.play(this.id === 'Npc1' ? 'Run_Npc' : 'Walk_' + this.id, this.id === 'Npc1' ? 1.5 : 2.6, .1); a.p.addScaledVector(d.normalize(), Math.min(5.6, l * 8) * dt); if (t > (this.puff || 0)) { this.puff = t + .16; fx.step(a.p, .8, 2); } }
      else { a.play('Idle_' + this.id, 1, .1); this.punchDir = d.normalize(); this.go('windup'); }
    } else if (this.mode === 'windup') {
      b.rotation.x = -.22 * clamp(q / .45); if (q > .45) { b.rotation.x = .3; const d = this.punchDir; fx.impact(r.p.clone().add(V(0, 1.1, 0)), 2.6, r.p.clone()); r.crash(V(d.x * 11, 5.5, d.z * 11)); this.say('joy', 2.6, .5); this.go('calm'); }
    } else if (this.mode === 'calm') { b.rotation.x = lerp(b.rotation.x, 0, 1 - Math.exp(-9 * dt)); this.rage(.75 * (1 - clamp(q / .6))); }
  }
  show(g, t, dt, fx) {
    const m = this.mood, own = m && BODY.has(m.id); if (own) this.body ||= new Body(this.c, this.a, fx.dust);
    if (this.body) { this.body.running = this.mode === 'chase'; this.body.step(own ? m.id : null, m ? t - m.at : 0, m ? m.life : 0, dt, t, g, this.floor); }
    if (!m || own) return; const p = at(this.head); p.y += this.mode === 'down' || this.mode === 'fly' ? .42 : .56; g.draw(p, m.id, OPT.style, t - m.at, m.life);
  }
}
// 사람·이모티콘을 함께 돌린다
function cast(c, people) {
  const fx = kit(c), g = board(c);
  c.post.push((dt, t) => { g.begin(); for (const q of people) q.show(g, t, dt, fx); g.end(); }); // 애니메이션 갱신 뒤에 자세를 덧입힌다
  return { fx, step(dt, t) { for (const q of people) q.step(dt, t, fx); } };
}

/* 감정 하나를 가까이서 */
function single(c) {
  const id = OPT.pick, angry = id === 'angry', n = new Person(c, { hum: 1, joy: 2, love: 5, question: 3, sleepy: 4, cry: 4, sweat: 5, grumble: 3, surprise: 2 }[id] || 1, V(0, 0, 2), V(0, 0, 1)), s = cast(c, [n]); c.focus = n.p; c.rider.a.show(false);
  n.say(id, BODY.has(id) ? 4.3 : 3.3, .25); return (dt, t) => { if (angry) n.rage(.75 * clamp(t * 3) * clamp((4.5 - t) * 5)); s.step(dt, t); };
}
/* 평소: 길을 걷다 문득문득 */
function street(c) {
  const R = rng(41), [gap, cap] = RATE[OPT.rate], people = []; c.rider.speed = 2.6; c.focus = c.rider.p;
  for (let i = 0; i < 16; i++) { const s = i % 2 ? 1 : -1, z = R() < .4 ? -1 : 1, q = new Person(c, i % 5 + 1, V(s * lerp(7.1, 9.1, R()), WALK, -4 + i * 3.1), V(0, 0, z), lerp(1.1, 1.65, R())); q.next = .5 + R() * gap; people.push(q); }
  const chat = [new Person(c, 2, V(4.9, 0, 13), V(1, 0, .2)), new Person(c, 5, V(6.1, WALK, 13.3), V(-1, 0, -.2))]; chat[0].next = 1; chat[1].next = 2.4;
  const all = [...people, ...chat], s = cast(c, all);
  return (dt, t) => {
    const z = c.rider.p.z;
    for (const q of people) { if (q.p.z < z - 9) q.p.z += 50; if (q.p.z > z + 42) q.p.z -= 50; }
    for (const q of all) {
      if (t < q.next) continue; const d = q.p.z - z;
      if (d < 1 || d > 26 || all.filter(x => x.busy(t)).length >= cap) { q.next = t + .4 + R() * .6; continue; }
      const id = chat.includes(q) ? draw([['joy', 3], ['love', 1], ['question', 1]], R()) : draw(DAILY, R()); q.say(id, 2.8); q.next = t + 2.8 + gap * lerp(.5, 1.5, R());
      if (id === 'question' && q.speed) q.hold = t + 1.5;
    }
    s.step(dt, t);
  };
}
/* 주먹 */
const punch = (after, n) => c => {
  const q = new Person(c, n, V(0, 0, 1), V(0, 0, -1)), s = cast(c, [q]); q.say('hum', 9, .2); c.focus = q.p; let hit = false;
  return (dt, t) => {
    const r = c.rider; if (r.state === 'run') r.target = !hit && r.p.z < -.9 ? V(0, 0, 7) : hit && after !== 'angry' && q.p.z - r.p.z > 5 && t > 2.6 ? V(0, 0, 3) : V();
    if (!hit && r.p.z > -1) { hit = true; const p = V(0, 1.05, .7); s.fx.impact(p, 2.7, V(0, 0, .8)); c.kick(9); q.hit(V(2.2, 5, 7.7), after); }
    s.step(dt, t);
  };
};
/* 달리다 몸으로 들이받음 */
function bump(c) {
  const a = new Person(c, 4, V(.5, 0, 4), V(0, 0, 1), 1.2), b = new Person(c, 2, V(-.7, 0, 6.4), V(0, 0, 1), 1.2), s = cast(c, [a, b]); a.say('sleepy', 9, .2); b.say('hum', 9, .5); c.focus = V(0, 0, 10); let last = -1;
  return (dt, t) => {
    const r = c.rider; r.target = b.mode !== 'walk' || b.landed ? V() : V(0, 0, 8);
    for (const [q, mood, x] of [[a, 'grumble', 1.3], [b, 'sweat', -2.4]]) if (q.mode === 'walk' && !q.landed && q.p.z - r.p.z < .9) { s.fx.impact(q.p.clone().setY(1), 2.2, q.p.clone()); q.hit(V(x, 4.6, 10), mood); c.kick(8); last = t; }
    s.step(dt, t);
  };
}
/* 차에 치임 */
function car(c) {
  const q = new Person(c, 3, V(-5, 0, 7), V(1, 0, 0), 1.5), v = new Actor(c, 'Car_Npc1'), long = Math.max(v.size.x, v.size.z); if (v.size.x > v.size.z) v.holder.rotation.y = Math.PI / 2;
  const s = cast(c, [q]); v.p.set(-1.6, 0, 33); v.face(V(0, 0, -1)); q.say('sleepy', 9, .2); c.focus = q.p; let hit = false;
  return (dt, t) => {
    v.p.z -= 10 * dt; c.rider.target = c.rider.p.z > -3 ? V() : V(0, 0, 3);
    if (!hit && v.p.z - q.p.z < long / 2 + .3) { hit = true; s.fx.impact(V(q.p.x, 1, q.p.z + .3), 3, q.p.clone()); q.hit(V(3.2, 6.5, -2.6), 'cry'); c.kick(8); }
    s.step(dt, t);
  };
}
/* 옆에서 본 사람들 */
function witness(c) {
  const q = new Person(c, 1, V(0, 0, 1), V(0, 0, -1)), spots = [[3, 3.4, 3, 'fear', .15], [2, -3, 4.4, 'sweat', .3], [5, 3.6, 7.6, 'sweat', .45], [4, -3.6, 8.6, 'question', .2]];
  const crowd = spots.map(([n, x, z]) => new Person(c, n, V(x, 0, z), V(-x, 0, -z))), s = cast(c, [q, ...crowd]); q.say('joy', 9, .2); c.focus = V(0, 0, 5); let hit = -1; const told = new Set();
  return (dt, t) => {
    const r = c.rider; r.target = r.p.z < -.9 ? V(0, 0, 7) : V();
    if (hit < 0 && r.p.z > -1) { hit = t; s.fx.impact(V(0, 1.05, .7), 2.7, V(0, 0, .8)); c.kick(9); q.hit(V(1.2, 5, 7.9), 'cry'); }
    if (hit >= 0) crowd.forEach((p, i) => { const w = spots[i][4], a = t - hit; p.a.turn(q.p.clone().sub(p.p), 6 * dt); if (a > w && !told.has(i)) { told.add(i); p.say('surprise', 1); } if (a > w + 1.1 && !told.has(i + 9)) { told.add(i + 9); p.say(spots[i][3], 3); } });
    s.step(dt, t);
  };
}

const near = { yaw: .3, pitch: .06, dist: 4, lift: 1.5 };
export const SCENES = [
  { id: 'street', name: '평소 거리', note: '걷다가 문득문득 감정을 띄웁니다.', dur: 30, now: street, cam: 'game', orbit: { yaw: 2.7, pitch: .3, dist: 9, lift: 1.2 }, rider: { x: 3, z: -6, speed: 2.6 } },
  { id: 'punch-sad', name: '주먹에 맞음 → 슬픔', note: '대부분은 쫓아오지 않고 슬퍼하거나 투덜댑니다.', dur: 9.5, now: punch('cry', 5), cam: 'game', orbit: { yaw: 2.2, pitch: .18, dist: 6, lift: 1.1 } },
  { id: 'punch-angry', name: '주먹에 맞음 → 화나서 추격', note: '쫓아오는 NPC에게만 핏대와 김이 계속 붙습니다.', dur: 11, now: punch('angry', 1), cam: 'game', orbit: { yaw: 2.2, pitch: .18, dist: 7, lift: 1.1 } },
  { id: 'bump', name: '몸으로 들이받음 → 투덜·당황', note: '평소 감정은 맞는 순간 끊깁니다.', dur: 9.5, now: bump, cam: 'game', orbit: { yaw: 2.3, pitch: .22, dist: 8, lift: 1.1 } },
  { id: 'car', name: '차에 치임 → 슬픔', note: '누워 있는 동안은 별이 돕니다.', dur: 9.5, now: car, cam: 'game', orbit: { yaw: 2.4, pitch: .2, dist: 7, lift: 1.1 }, rider: { x: .6, z: -7, speed: 3 } },
  { id: 'witness', name: '옆에서 본 사람들', note: '가까이 있던 사람들이 놀란 뒤 저마다 반응합니다.', dur: 9.5, now: witness, cam: 'game', orbit: { yaw: 2.5, pitch: .3, dist: 10, lift: 1.1 } },
];
export const SINGLE = { id: 'one', dur: 4.9, now: single, cam: 'event', orbit: near, rider: { speed: 0, z: -3 } };
