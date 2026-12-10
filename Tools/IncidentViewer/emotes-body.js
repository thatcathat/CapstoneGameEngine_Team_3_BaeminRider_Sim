// 슬픔·화남·당황: 머리 위 기호 대신 자세(고개·허리·팔)와 몸에서 나오는 것(눈물·땀·김)으로 보여 준다. 얼굴은 바꾸지 않는다.
// 좌표는 머리뼈 기준(m). NPC 5종의 얼굴 크기가 거의 같아 값 하나를 같이 쓴다.
import { THREE, V, lerp, clamp, smooth } from './core.js';
import { bone, at } from './fx-medium.js';
import { A } from './emotes-art.js';

export const BODY = new Set(['cry', 'angry', 'sweat']);
const Q = THREE.Quaternion;
const PUDDLE = new THREE.CircleGeometry(1, 28).rotateX(-Math.PI / 2);
const wq = b => b.getWorldQuaternion(new Q());

// 애니메이션이 끝난 뒤 뼈를 월드 축으로 돌린다 / 방향을 맞춘다
function tilt(b, axis, angle) { const p = wq(b.parent); b.quaternion.premultiply(p.clone().invert().multiply(new Q().setFromAxisAngle(axis, angle)).multiply(p)); b.updateWorldMatrix(false, true); }
function aim(b, child, dir, w) {
  const a = at(b), d = at(child).sub(a).normalize(), q = new Q().slerp(new Q().setFromUnitVectors(d, dir.clone().normalize()), w), p = wq(b.parent);
  b.quaternion.premultiply(p.clone().invert().multiply(q).multiply(p)); b.updateWorldMatrix(false, true);
}

export class Body {
  constructor(c, a, dust) {
    this.c = c; this.a = a; this.dust = dust; this.R = c.random; this.drops = []; this.base = []; this.next = 0; this.k = 0;
    const b = n => bone(a, 'mixamorig' + n); this.head = b('Head'); this.spine = b('Spine1') || b('Spine');
    this.arms = [1, -1].map(s => { const n = s > 0 ? 'Left' : 'Right'; return { s, up: b(n + 'Arm'), low: b(n + 'ForeArm'), hand: b(n + 'Hand') }; });
    this.bones = [this.head, this.spine, ...this.arms.flatMap(m => [m.up, m.low])].filter(Boolean);
  }
  // 애니메이션이 같은 값을 다시 쓰지 않을 수 있어, 다음 갱신 전에 원래 자세로 돌려놓는다
  restore() { this.bones.forEach((b, i) => { if (this.base[i]) b.quaternion.copy(this.base[i]); }); this.base = []; }
  make() {
    this.puddle = new THREE.Mesh(PUDDLE, new THREE.MeshBasicMaterial({ color: 0x6cc4f5, transparent: true, opacity: .55, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -2 })); this.c.group.add(this.puddle);
  }
  local(x, y, z) { return V(x, y, z).applyQuaternion(this.hq).add(this.hp); }
  // 머리를 감싸는 겉면. turn 0 이 이마 쪽, 높이 y
  skin(turn, y, out = .015) { const r = Math.sqrt(Math.max(.02, 1 - ((y - .17) / .34) ** 2)); return this.local((.255 * r + out) * Math.sin(turn), y, (.235 * r + out) * Math.cos(turn)); }
  reach(m, target, pole, w) {
    const s = at(m.up), e = at(m.low), h = at(m.hand), l1 = e.distanceTo(s), l2 = h.distanceTo(e), d = target.clone().sub(s), len = clamp(d.length(), .05, (l1 + l2) * .98); d.normalize();
    const k = (l1 * l1 - l2 * l2 + len * len) / (2 * len), out = pole.clone().addScaledVector(d, -pole.dot(d)).normalize(), elbow = s.clone().addScaledVector(d, k).addScaledVector(out, Math.sqrt(Math.max(0, l1 * l1 - k * k)));
    aim(m.up, m.low, elbow.sub(s), w); aim(m.low, m.hand, s.addScaledVector(d, len).sub(at(m.low)), w);
  }
  drop(p, v, size, life = 1.2) { this.drops.push({ p, v, size, life, age: 0 }); }

  /* 매 프레임, 애니메이션 갱신 뒤 */
  step(id, age, life, dt, t, g, floor) {
    const on = id && age >= 0 && age < life, w = on ? smooth(0, id === 'cry' ? .55 : .3, age) * (1 - smooth(life - .4, life, age)) : 0;
    if (on && !this.puddle) this.make();
    if (w > 0) {
      this.base = this.bones.map(b => b.quaternion.clone()); this.a.o.updateWorldMatrix(true, true);
      const f = V(0, 0, 1).applyQuaternion(wq(this.a.body)), up = V(0, 1, 0), side = V().crossVectors(up, f).normalize(); this[id + 'Pose'](w, age, t, f, side, up);
    }
    this.hp = at(this.head); this.hq = wq(this.head);
    if (id !== 'cry' || !on) this.k = Math.max(0, this.k - dt * .6);
    if (w > 0) this[id](w, age, dt, t, g);
    if (this.puddle) { this.puddle.visible = this.k > .01; if (this.k > .01) { this.puddle.scale.set(.42 * Math.sqrt(this.k), 1, .34 * Math.sqrt(this.k)); this.puddle.material.opacity = .55 * clamp(this.k * 3); if (on && id === 'cry') this.puddle.position.copy(this.a.p).add(V(0, .025, 0)).addScaledVector(V(0, 0, 1).applyQuaternion(wq(this.a.o)), .3); } }
    // 떨어지는 방울: 바닥에 닿으면 작게 튄다
    const born = [];
    this.drops = this.drops.filter(d => {
      d.age += dt; d.v.y -= 7.5 * dt; d.p.addScaledVector(d.v, dt);
      if (d.p.y < floor + .03) { if (d.size > .06) for (const s of [-1, 1]) born.push({ p: d.p.clone().setY(floor + .05), v: V(s * (.4 + this.R() * .5), 1 + this.R() * .4, (this.R() - .5) * .6), size: d.size * .42, life: .3, age: 0 }); return false; }
      if (d.age > d.life) return false; g.put(d.p, A.drop, d.size * Math.min(1, .4 + d.age * 6), g.trail(d.v), 1 - smooth(d.life * .75, d.life, d.age), .03); return true;
    });
    this.drops.push(...born);
  }

  /* 슬픔: 고개가 떨궈지고 어깨를 들썩이며 두 손으로 눈을 비빈다. 눈물은 눈에서 솟아 바닥에 고인다 */
  sob(age) { return Math.max(0, Math.sin(age * 7.5)) ** 2; }
  cryPose(w, age, t, f, side, up) {
    const s = this.sob(age); tilt(this.spine, side, w * (.2 - .07 * s)); tilt(this.head, side, w * (.12 - .16 * s)); tilt(this.head, f, w * Math.sin(age * 2.3) * .07);
    this.hp = at(this.head); this.hq = wq(this.head); const lift = smooth(.35, .85, age) * w;
    for (const m of this.arms) if (m.hand) this.reach(m, this.local(m.s * (.135 + .018 * Math.sin(age * 15)), .1 + .016 * Math.cos(age * 15), .3), side.clone().multiplyScalar(m.s * .8).addScaledVector(up, -1).addScaledVector(f, .15), lift);
  }
  cry(w, age, dt, t, g) {
    const s = this.sob(age), R = this.R;
    if (age < .35) return; this.k = Math.min(1, this.k + dt * .34);
    // 울컥할 때마다 양옆으로 솟는 눈물
    if (t >= this.next && w > .6) { this.next = t + lerp(.13, .045, s); const q = this.flip = -(this.flip || 1), out = V(q, 0, 0).applyQuaternion(this.hq).setY(0).normalize(), f = V(0, 0, 1).applyQuaternion(this.hq).setY(0); this.drop(this.local(q * .17, .16, .18), out.multiplyScalar(lerp(.7, 1.25, R())).addScaledVector(f, .25).add(V(0, lerp(1.2, 2, R()) * (.65 + .45 * s), 0)), lerp(.1, .145, R())); }
  }

  /* 화남: 부들부들 떨다가 양쪽 귀로 김을 뿜는다. 핏대는 관자놀이에 붙어 맥박처럼 뛴다 */
  beat(age) { return Math.exp(-(age % .42) / .42 * 5); }
  angryPose(w, age, t, f, side, up) {
    const shake = Math.sin(t * 62) * .022 * w, vent = this.vent(age); tilt(this.spine, side, w * (.16 - .1 * vent)); tilt(this.head, side, w * (.14 - .2 * vent)); tilt(this.head, f, shake * 1.6); tilt(this.spine, up, shake);
    for (const m of this.arms) if (m.hand) { const s0 = at(m.up), l = at(m.low).distanceTo(s0) + at(m.hand).distanceTo(at(m.low)); this.reach(m, s0.clone().addScaledVector(side, m.s * l * .42).addScaledVector(up, -l * (.68 - .05 * vent)).addScaledVector(f, l * .22), side.clone().multiplyScalar(m.s).addScaledVector(f, -.8), w * (this.running ? .45 : 1)); }
  }
  vent(age) { const k = (age - .45) % .95; return age < .45 ? 0 : smooth(0, .08, k) * (1 - smooth(.3, .5, k)); }
  angry(w, age, dt, t, g) {
    const v = this.vent(age), R = this.R;
    const grow = smooth(.2, .55, age) * w; if (grow > .02) g.put(this.local(.19, .37, .17), A.vein, (.25 + .07 * this.beat(age)) * grow, .12, 1, .16, true);
    if (v > .3 && t >= this.next) { this.next = t + .03; for (const q of [1, -1]) { const out = V(q, 0, 0).applyQuaternion(this.hq); this.dust.puff(this.local(q * .29, .16, -.01), out.multiplyScalar(lerp(2.2, 3.4, R())).add(V((R() - .5) * .3, lerp(.5, 1, R()), (R() - .5) * .3)), lerp(.34, .52, R()), lerp(.2, .32, R()) * g.far(this.hp) ** .7, [255, 255, 255], { c2: [236, 238, 242], drag: 4 }); } }
    else if (age > .25 && t >= this.next) { this.next = t + .16; this.dust.puff(this.local((R() - .5) * .25, .5, (R() - .5) * .2), V((R() - .5) * .2, .7, 0), .5, .14 * g.far(this.hp) ** .7, [250, 250, 250], { c2: [235, 236, 240], drag: 1 }); }
  }

  /* 당황: 두리번거리는 동안 이마에 땀이 맺혀 흘러내리고, 팔로 닦은 뒤 털어 낸다 */
  wipe(age) { return smooth(1.15, 1.45, age) * (1 - smooth(2.05, 2.3, age)); }
  look(age) { return Math.sin(age * 5.2) * (.3 + .7 * Math.abs(Math.sin(age * 2.6))) * (1 - this.wipe(age)); }
  sweatPose(w, age, t, f, side, up) {
    const k = this.wipe(age), s = clamp((age - 1.4) / .65); tilt(this.spine, side, -w * .1); tilt(this.head, up, w * this.look(age) * .5); tilt(this.head, side, w * (.1 - .12 * k)); tilt(this.spine, f, Math.sin(t * 34) * .008 * w);
    this.hp = at(this.head); this.hq = wq(this.head);
    for (const m of this.arms) if (m.hand) {
      if (m.s < 0) this.reach(m, this.local(lerp(.16, -.2, s), .33, .31), side.clone().multiplyScalar(-1).addScaledVector(up, .15).addScaledVector(f, .5), k * w);
      else this.reach(m, at(m.up).addScaledVector(side, .14).addScaledVector(f, .3).addScaledVector(up, -.2 + .02 * Math.sin(t * 22)), side.clone().addScaledVector(up, -.7), w * .85);
    }
    if (age > 2.02 && !this.flicked) { this.flicked = true; for (let i = 0; i < 2; i++) this.drop(this.local(-.26, .32, .22), side.clone().multiplyScalar(-lerp(.9, 2.2, this.R())).addScaledVector(f, this.R() * .6).add(V(0, lerp(.6, 1.9, this.R()), 0)), lerp(.07, .12, this.R()), .9); } else if (age < 1) this.flicked = false;
  }
  sweat(w, age, dt, t, g) {
    // 맺힘 → 망설임 → 주르륵. 머리를 빙 둘러 나 뒤에서도 보인다
    const spots = [[.6, .1, .36], [-.75, 1, .34], [2.6, .6, .33]];
    spots.forEach(([turn, wait, y0], i) => {
      const a = age - wait; if (a < 0) return; const D = 1.9, u = a % D / D, n = Math.floor(a / D), grow = smooth(0, .28, u), slide = u < .34 ? 0 : ((u - .34) / .66) ** 1.7, y = lerp(y0, -.1, slide) + (n % 2) * .02 * (1 - slide), size = (i % 2 ? .095 : .12) * grow;
      if (u > .96) { if (this['d' + i] !== n) { this['d' + i] = n; this.drop(this.skin(turn, -.1, .03), V(0, -.2, 0), size * .95); } return; }
      g.put(this.skin(turn + Math.sin(slide * 5 + i) * .05, y, .035), A.drop, size * (1 + slide * .12), 0, w, .05);
    });
  }
}
