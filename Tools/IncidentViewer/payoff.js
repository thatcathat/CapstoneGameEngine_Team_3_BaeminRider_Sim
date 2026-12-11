// 엔딩: 기다리는 할아버지 → 노을을 등지고 등장 → 선글라스 → 머니건 → 돈벼락 → 넋이 나감 → 마지막 동전 → 완납 → 퇴장.
// 오프닝과 같은 골목·인물·자명종·동전을 쓰고, 시각 t 로 장면 전체를 다시 계산한다.
import { THREE, V, Actor, clamp, smooth, lerp, CURVATURE, PIVOT } from './core.js';
import { at } from './fx-medium.js';
import { puffs } from './fx.js';
import { A } from './emotes-art.js';
import { Intro } from './intro.js';
import { Rig, turnOf } from './intro-rig.js';
import { town, alarmClock, piggy, rays } from './intro-set.js';
import { SUN, sunset, shades, moneyGun, MUZZLE, Money, note, daze, soul } from './payoff-set.js';

const Q = THREE.Quaternion, mix = (a, b, k) => a.clone().lerp(b, k), win = (a, b, c, d, t) => smooth(a, b, t) * (1 - smooth(c, d, t));
const back = k => k <= 0 ? 0 : k >= 1 ? 1 : 1 + 2.7 * (k - 1) ** 3 + 1.7 * (k - 1) ** 2, hit = (q, t, k) => t >= q ? Math.exp(-(t - q) * k) : 0;

/* 장면이 바뀌는 때(초) */
export const CUT = { feet: 2.7, come: 4.2, shades: 6.1, gun: 8.2, fire: 10, blast: 11.9, face: 13.2, daze: 15, coin: 18.6, paid: 21, leave: 23, end: 27.6 };
export const DURATION = CUT.end + 10; // 끝난 뒤는 엔딩 카드 뒤의 풍경
export const CHAPTERS = [['기다리는 할아버지', 0], ['노을 속 등장', CUT.feet], ['선글라스', CUT.shades], ['머니건', CUT.gun], ['돈벼락', CUT.fire], ['넋이 나감', CUT.daze], ['마지막 동전', CUT.coin], ['완납', CUT.paid], ['퇴장', CUT.leave]];
const FLIP = 19.75, LAND = 20.5; // 동전을 튕기는 때, 머리에 맞는 때
export const WORDS = [[7.3, '번쩍!', .46, .5, .95, -6], [9.35, '철컥!', -.1, .52, .95, -6], [10.15, '촤르르르!', -.02, .6, 1.1, -5], [18.95, '틱, 틱', -.02, .42, .75, -5], [20.55, '딱!', .02, .52, .8, -6], [LAND + .46, '땡그랑!', .66, -.36, .7, -8]];
const FIRST = CUT.fire + .15, LAST = CUT.daze - .15, FALL = 25;
const ME = V(-1.75, 0, 5.6), OLD = V(1.75, 0, 5.6), PALE = new THREE.Color(0xcfd6e2), RED = new THREE.Color(0xff3a22);
// 남은 빚: 쏘는 동안 줄어 10원이 남고, 마지막 동전이 0원을 만든다
export const owed = (t, debt) => t < FIRST ? debt : t >= LAND ? 0 : Math.max(10, Math.round(debt * (1 - clamp((t - FIRST) / (LAST - FIRST + .5))) / 10) * 10);
export const STAMP = CUT.paid + .75;

// 엔딩 카드 뒤의 풍경이 열리는 크기: 화면 한가운데서는 .55 에 이미 모서리까지 다 보인다
export const opening = s => s >= 1.4 ? 1 : .55 * smooth(.2, 1.4, s);

export class Payoff extends Intro {
  constructor(canvas) { super(canvas); const s = this.scene; s.background = null; s.fog = new THREE.Fog(0xe88d62, 22, 105); s.remove(this.lamp); s.children.filter(o => o.isHemisphereLight).forEach(h => { h.color.set(0xffd3bd); h.groundColor.set(0x8d6d78); h.intensity = 1.75; }); this.sun.color.set(0xff9d57); }
  async build() {
    const g = this.group; CURVATURE.value = 0; sunset(this.scene); this.town = await town(g); this.town.set(true); this.town.g.traverse(o => { if (/Evening/.test(o.material?.name) && !this.town.lights.includes(o.material)) this.town.lights.push(o.material); }); for (const m of this.town.lights) { m.emissive = new THREE.Color(0xffb54d); m.emissiveIntensity = .75; }
    this.clock = alarmClock(g); const p = piggy(g); p.g.visible = false; this.coin = p.coin; this.rays = rays(g); this.rays.beam.visible = false;
    this.old = new Rig(new Actor(this, 'Npc3', { clip: 'Idle' })); this.me = new Rig(new Actor(this, 'Rider_Default', { clip: 'Idle' }));
    this.eyes = []; this.old.a.eachMaterial(m => { if (m.name === 'Eyes') this.eyes.push(m); }); this.old.a.mesh.traverse(o => { if (o.name === 'Beard') this.beard = o; });
    this.shades = shades(g); this.gun = moneyGun(g); this.daze = daze(g); this.soul = soul(g); this.stuck = note(g);
    this.money = new Money(g, { from: FIRST, till: LAST, muzzle: V(-.62, 1.2, 5.83), target: OLD }); this.dust = puffs(this, { cap: 260 }); this.icons = []; this.spark = sparkle();
    const c = this.sun.shadow.camera; Object.assign(c, { left: -14, right: 14, top: 9, bottom: -9, near: 1, far: 70 }); c.updateProjectionMatrix(); this.sun.shadow.mapSize.set(4096, 2048); this.sun.intensity = 3.1; this.sun.position.set(SUN.x - 2, SUN.y, SUN.z + 5.6); this.sun.target.position.set(-2, 0, 5.6);
  }
  // 머리에 붙는 물건: 머리뼈의 자리·방향·크기를 따라간다
  wear(o, rig, x = 0, y = 0, z = 0, tilt = 0) { o.position.copy(rig.onHead(x, y, z)); o.quaternion.copy(turnOf(rig.head)).multiply(new Q().setFromAxisAngle(V(1, 0, 0), tilt)); o.scale.setScalar(rig.head.scale.x); }
  pose() {
    const t = this.t; this.n = 0; this.dust.clear(); this.money.draw(t, 12.2, this.camera.position, this.old.onHead(0, .12, .2), t >= CUT.face && t < CUT.coin ? lerp(.3, .62, smooth(14, 15.2, t)) : 0); this.hero(t); this.grandpa(t); this.lastCoin(t); this.shine(t); this.icons.slice(this.n).forEach(m => m.visible = false);
    if (this.still) { this.n = 0; this.dust.clear(); this.money.mesh.count = 0; this.icons.forEach(m => m.visible = false); for (const o of [this.money.pile, this.shades, this.gun.g, this.daze.g, this.soul.g, this.stuck, this.clock.g, this.coin]) o.visible = false; }
    this.old.a.show(!this.still); this.me.a.show(!this.still); if (!this.still) this.shades.visible = true;
  }

  /* ===== 주인공 ===== */
  hero(t) {
    const me = this.me, S = CUT; let p = ME.clone(), yaw = Math.PI / 2, clip = 'Idle', time = t, stand = 1, gone = 0;
    const stride = (from, d) => { p.x = from + d; clip = 'Walk'; time = Math.abs(d) / 1.45 * 1.03; stand = 0; };
    if (t < S.feet) stride(-11, t * 1.25); else if (t < S.come) stride(-5.1, (t - S.feet) * .95); else if (t < 5.75) { const k = (t - S.come) / 1.55; stride(-3.75, (ME.x + 3.75) * (1 - (1 - k) ** 1.5)); stand = smooth(5.25, 5.75, t); }
    const turn = smooth(22.95, 23.5, t); if (t > S.leave) { gone = Math.max(0, t - 23.2); yaw -= Math.PI * turn; if (gone > 0) { stride(ME.x, -1.25 * (gone < .5 ? gone * gone : gone - .25)); stand = 1 - smooth(0, .4, gone); } }
    const firing = t > FIRST && t < LAST, kick = firing ? .5 + .5 * Math.sin(t * 62) : 0, flip = win(FLIP - .28, FLIP - .12, FLIP - .06, FLIP + .05, t);
    me.begin(clip, time, p, yaw, { pitch: firing ? -.05 - .02 * kick : 0, lift: -.05 * win(FLIP - .3, FLIP - .15, FLIP - .06, FLIP + .05, t) });
    if (clip === 'Walk') me.mixIn('Idle', t, stand);
    if (stand > 0) { const wide = firing || t > S.gun && t < S.coin ? .26 : .17; for (const i of [0, 1]) { const m = me.legs[i]; me.foot(i, p.clone().addScaledVector(me.side, m.s * wide * .75).addScaledVector(me.f, i ? -.24 : -.1).setY(.2), stand); me.aim(m.end, m.toe, me.f.clone().addScaledVector(me.side, m.s * .35).add(V(0, -.6, 0)), stand); } }
    const hip = (i, w = 1) => me.arm(i, .42, -.62, .06, w);
    // 선글라스: 멈춰 서면서 살짝 흘러내린 것을 손가락으로 밀어 올린다
    const settle = smooth(5.6, 6.3, t), push = win(6.4, 6.9, 7.4, 7.9, t), up = smooth(6.95, 7.3, t), low = smooth(5.5, 6.05, t) * (1 - up);
    if (t >= 5.5 && t < S.gun) { me.bow(-.04 * settle).nod(lerp(.2, -.1, up) * settle, 0, 0); hip(0, settle); hip(1, settle * (1 - push)); if (push > 0) me.hand(1, me.onHead(-.2, .02 + .05 * up, .33), push); }
    this.wear(this.shades, me, 0, .145 - .052 * low, .006 + .022 * low, .13 * low);
    // 머니건: 등 뒤에서 꺼내 빙글 돌리고 겨눈다
    const g = this.gun.g, draw = smooth(8.45, 8.85, t), aim = t >= S.gun && t < S.coin, rest = smooth(S.coin + .9, S.coin + 1.15, t), hold = draw * (1 - rest); g.visible = t > 8.4;
    if (t >= S.gun) {
      if (t < S.coin) hip(0); me.nod(-.1 + .06 * kick);
      if (gone <= 0 || t > 1) { me.arm(1, lerp(.35, .16, draw), lerp(-.6, -.3, draw) + .02 * kick, lerp(-.5, .82, draw) - .05 * kick, 1 - rest); me.arm(1, .36, .02, .3, rest); }
      const h = at(me.arms[1].end), spin = smooth(8.8, 9.3, t), forward = me.f; g.position.copy(h).addScaledVector(forward, .07).add(V(0, .03, 0)); g.rotation.set((1 - spin) * -12.57 - .03 * kick - 1.95 * rest, yaw, 0, 'YXZ'); g.scale.setScalar(lerp(.3, 1.12, draw));
      this.gun.wheel.rotation.x = firing ? t * 40 : 0; this.gun.load(clamp(1 - (t - FIRST) / (LAST - FIRST)));
      if (firing) for (let i = 0; i < 2; i++) this.icon(this.spark, this.mouthOfGun().add(V(.04, 0, 0)), .34 + .2 * Math.sin(t * 71 + i * 2), t * 13 + i, .85);
      for (const q of [LAST + .1, S.coin + .25, S.coin + .6]) { const s = (t - q) / .7; if (s > 0 && s < 1) for (let i = 0; i < 3; i++) this.puff(this.mouthOfGun().add(V(.1 * i * s, s * .4 + i * .05, 0)), .13 * (1 - s * .4), s); }
    }
    // 마지막 동전: 왼손으로 튕긴다
    if (t >= S.coin && t < S.leave) { const ready = smooth(S.coin + .8, S.coin + 1.1, t), done = smooth(20.6, 20.9, t); me.nod(.1 * win(S.coin + .1, S.coin + .3, S.coin + .7, S.coin + .9, t) - .25 * win(FLIP, FLIP + .25, 20.35, 20.6, t)); hip(0, 1 - ready * (1 - done)); me.arm(0, .1, lerp(-.18, .38, flip) , .62, ready * (1 - done)); }
    // 돌아보지 않고 손만 흔든다
    if (gone > 0) { const w = smooth(.35, .7, gone) * (1 - smooth(3.4, 3.8, gone)); me.arm(0, .42 + .16 * Math.sin(t * 8.5), .92, .05, w); }
    for (let q = S.feet + .35; q < 5.8; q += .55) this.smoke(q, V(q < S.come ? -5.1 + (q - S.feet) * .95 : lerp(-3.6, ME.x, (q - S.come) / 1.5), 0, 5.6), 5, .3, .16, .7, V(-.2, .05, 0)); this.smoke(5.72, ME, 12, .95, .24, .9);
  }
  mouthOfGun() { const g = this.gun.g; return MUZZLE.clone().multiplyScalar(g.scale.x).applyQuaternion(new Q().setFromEuler(g.rotation)).add(g.position); }

  /* ===== 할아버지 ===== */
  grandpa(t) {
    const old = this.old, S = CUT, beat = t % .42, see = smooth(2.0, 2.3, t), shot = t > FIRST + .2 ? 1 - smooth(LAST, LAST + .4, t) : 0, limp = smooth(13.1, 13.9, t), gape = smooth(12.6, 13.3, t), lost = smooth(14.4, 15.4, t), fall = smooth(FALL, FALL + .55, t) ** 1.6;
    const calm = smooth(8.6, 8.85, t), bang = shot, jolt = bang * Math.sin(t * 58) * .03, startled = win(8.75, 8.95, 9.9, 10.2, t); let yaw = -Math.PI / 2 + .95 * (1 - see), pitch = -.12 * bang + jolt - .1 * startled - 1.32 * fall, sway = lost * Math.sin(t * 1.9) * .035;
    const p = OLD.clone().add(V(.1 * bang + .35 * fall + .05 * startled, 0, 0)); old.begin('Idle', t < S.daze ? t * 1.2 : S.daze * 1.2 + (t - S.daze) * .4, p, yaw, { pitch, roll: sway, lift: .42 * fall });
    const angry = 1 - calm, red = angry * (.15 + .3 * smooth(2.6, 3, t)); for (const [m, c] of old.skins) m.color.copy(c).lerp(RED, red).lerp(PALE, lost * .8);
    const swell = angry * .04 * Math.sin(t * 15) * see; old.head.scale.setScalar(1 + swell + .08 * gape);
    if (t < S.feet + .1) { // 자명종을 보며 발을 까딱인다
      const tap = Math.max(0, Math.sin(beat / .42 * Math.PI)) * (1 - see); old.foot(0, at(old.legs[0].end).addScaledVector(old.f, .04).add(V(0, .09 * tap, 0))); old.bow(.06 * (1 - see)).nod(lerp(.24, -.02, see), -.15 * (1 - see)); old.arm(1, lerp(.12, .35, see), lerp(-.12, -.35, see), .62); old.arm(0, .42, -.6, .06);
    } else if (t < FIRST + .2) { // 화내다가 총을 보고 놀란다
      old.nod(lerp(-.06, -.05, calm), 0, .03 * Math.sin(t * 43) * angry + .12 * startled); if (angry) { old.arm(0, .3, .28 + .16 * Math.sin(t * 17), .55); old.arm(1, .34, -.35, .5); } for (const i of [0, 1]) old.arm(i, .42, .12 * startled - .2, .5, calm); }
    else { const f = bang * (1 - limp); old.nod(lerp(-.18, -.3, lost) - .05 * bang + jolt * 2, .25 * jolt, .1 * Math.sin(t * 1.3) * lost); for (const i of [0, 1]) { old.arm(i, .3, .45 + .25 * Math.sin(t * 29 + i * 2), .6, f); old.arm(i, .2 + .05 * Math.sin(t * 1.9 + i), -.96, .02, limp * (1 - fall)); old.arm(i, .85, .15, -.1, fall); } }
    // 얼굴
    const f = gape; for (const m of this.eyes) m.visible = f < .02; if (this.beard) this.beard.visible = f < .02; this.wear(this.daze.g, old); this.daze.set(Math.max(0, f * (.55 + .45 * lost)), t);
    if (t > 2.05 && t < 2.7) this.icon(A.bang, old.onHead(0, .82, 0), .42 * back((t - 2.05) / .25), .1 * Math.sin(t * 34) * (1 - smooth(2.1, 2.5, t)));
    if (angry > .5 && t > S.come) this.icon(A.vein, old.onHead(.17, .42, .22), .24 + .05 * Math.exp(-(t % .4) * 12), .1);
    if (startled > .02) this.icon(A.question, old.onHead(0, .85, 0), .44 * startled, .15 * Math.sin(t * 4)); if (startled > .02) for (let i = 0; i < 3; i++) { const k = (t * 1.5 + i / 3) % 1; this.icon(A.drop, old.onHead((i - 1) * .24, .42 - k * .36, .2), .12 * smooth(0, .2, k), -.1, 1 - smooth(.75, 1, k)); }
    // 이마에 붙은 지폐 한 장
    const n = this.stuck, stick = clamp((t - 13.6) / .12); n.visible = t > 13.6; if (n.visible) { const q = old.onHead(.1, .395, .205); n.position.copy(mix(V(-.5, 1.6, 5.8), q, stick)); n.quaternion.copy(turnOf(old.head)).multiply(new Q().setFromEuler(new THREE.Euler(-.62, .42, .35 + .04 * Math.sin(t * 7)))); n.scale.setScalar(.82); }
    // 자명종: 들고 있다가 손에서 떨어진다
    const c = this.clock.g, drop = t - 15.65; c.visible = true; c.scale.setScalar(.62);
    if (drop < 0) { c.position.copy(at(old.arms[1].end)).addScaledVector(old.f, .1).add(V(0, .05, 0)); c.rotation.set(0, yaw + Math.PI / 2 - .1 + (t < S.feet ? .9 - 1.5 * (1 - see) : 1.2), jolt * 2); this.clock.tick(t < S.daze ? t * .25 : 0); this.dropFrom = null; }
    else { const k = clamp(drop / .38), b = clamp((drop - .38) / .4); c.position.set(lerp(1.5, 1.05, k) - .35 * b, lerp(.75, .62, k * k) + .22 * 4 * b * (1 - b) - .28 * b, lerp(5.2, 6.15, k) + .3 * b); c.rotation.set(.3 * k, -.9 - 1.1 * b, 1.1 * b); }
    // 혼
    const s = t - 16.05, so = this.soul.g; so.visible = s > 0; if (so.visible) { const k = smooth(0, 1.5, s), m = old.onHead(0, -.05, .34), hover = old.onHead(.05, .98, .2).add(V(0, .06 * Math.sin(t * 2.1), 0)); hover.lerp(V(OLD.x + .35, 1.95 + .06 * Math.sin(t * 2.1), t > CUT.end ? 4.35 : 5.6), fall); so.position.copy(m).lerp(hover, k).add(V(-.22 * Math.sin(k * Math.PI), 0, .1 * Math.sin(k * Math.PI))); so.scale.set(lerp(.2, .78, k), lerp(.35, .78, k), lerp(.2, .78, k)); so.rotation.y = (t > CUT.leave ? 1.05 : lerp(-Math.PI / 2, -.75, smooth(.3, 1.6, s))) + .12 * Math.sin(t * 1.4); so.rotation.z = .07 * Math.sin(t * 1.7); this.soul.sway(t, smooth(FALL + .7, FALL + 1, t)); }
    this.smoke(FALL + .5, V(2.6, .4, 5.6), 16, 1.2, .3, .8);
  }
  lastCoin(t) {
    const c = this.coin, hand = at(this.me.arms[0].end).add(V(.09, .08, 0)), bald = this.old.onHead(0, .55, -.02); c.visible = t > CUT.coin + .95; if (!c.visible) return; c.scale.setScalar(1.15);
    if (t < FLIP) { c.position.copy(hand); c.rotation.set(Math.PI / 2, 0, 0); return; }
    const k = clamp((t - FLIP) / (LAND - FLIP)); if (!this.tossFrom || k < .05) this.tossFrom = V(-.95, 1.35, 5.4); c.position.copy(this.tossFrom).lerp(bald, k).add(V(0, 1.45 * 4 * k * (1 - k), 0)); c.rotation.set((t - FLIP) * 24, .4, 0);
    const b = clamp((t - LAND) / .5); if (t > LAND) { c.position.copy(V(1.7, 1.78, 5.6)).lerp(V(1.25, .55, 6.25), b).add(V(0, .9 * 4 * b * (1 - b) * .5, 0)); c.rotation.set(b < 1 ? b * 14 : 1.2, .4, 0); }
    if (t < LAND) this.icon(this.spark, c.position.clone().add(V(.03, .05, .08)), .3 + .12 * Math.sin(t * 40), t * 5, .9);
  }
  shine(t) {
    const { m } = this.rays, k = win(7.0, 7.3, 7.9, 8.2, t); m.visible = k > .01; if (m.visible) { m.position.copy(this.me.onHead(0, .1, -.7)); m.quaternion.copy(this.camera.quaternion).multiply(new Q().setFromAxisAngle(V(0, 0, 1), t * .4)); m.material.opacity = .8 * k; m.material.fog = false; m.scale.setScalar(.75 + .25 * k); }
    const s = clamp((t - 7.25) / .6); if (s > 0 && s < 1) { const p = this.me.onHead(.15, .19, .33); this.icon(this.spark, p, .62 * Math.sin(s * Math.PI), s * 1.6); this.icon(this.spark, p, .3 * Math.sin(s * Math.PI), -s * 2 + .4); }
  }

  /* ===== 카메라 ===== */
  shot(t) {
    const C = CUT; let pos, look, fov = 42, shake = 0;
    if (t < C.feet) { const k = smooth(0, 2.6, t); pos = mix(V(-1.5, 1.7, 10.6), V(-.9, 1.5, 9.7), k); look = mix(V(.7, 1.15, 5.6), V(.75, 1.05, 5.6), k); }
    else if (t < C.come) { const k = (t - C.feet) / (C.come - C.feet); pos = V(-2.35, .2, 6.25); look = mix(V(-5, .42, 5.55), V(-5, .62, 5.5), k); fov = 34; }
    else if (t < C.gun) { const k = smooth(C.come, 5.9, t), j = smooth(5.7, 6.9, t), z = smooth(6.9, C.gun, t); pos = mix(V(1.1, .42, 6.2), V(.85, .7, 6.15), k).lerp(V(-.12, 1.24, 6.22), j).lerp(V(-.2, 1.26, 6.2), z); look = mix(V(-2.4, 1.15, 5.6), V(-1.75, 1.02, 5.6), k).lerp(V(-1.75, 1.4, 5.6), j); fov = lerp(40, 34, j); }
    else if (t < C.fire) { const k = smooth(8.8, 9.35, t); pos = mix(V(-.5, 1.2, 9.6), V(-.1, 1.25, 8.9), k); look = mix(V(-.7, 1.05, 5.6), V(-.05, 1.1, 5.6), k); shake = .05 * hit(9.35, t, 9); }
    else if (t < C.blast) { const k = smooth(C.fire, C.blast, t); pos = mix(V(0, 1.35, 10.3), V(.25, 1.6, 9.7), k); look = V(.1, 1.2, 5.6); shake = .028; }
    else if (t < C.face) { const k = smooth(C.blast, C.face, t); pos = mix(V(3.3, 1.85, 6.75), V(2.95, 1.75, 6.65), k); look = V(-1.6, 1.1, 5.55); fov = 44; shake = .03; }
    else if (t < C.daze) { const k = smooth(C.face, C.daze, t); pos = mix(V(-.35, 1.35, 7.1), V(-.1, 1.35, 6.9), k); look = V(1.75, 1.32, 5.6); fov = 36; shake = .022 * (1 - smooth(LAST, C.daze, t)); }
    else if (t < C.coin) { const k = smooth(15, 16, t), j = smooth(16.2, 17.7, t); pos = mix(V(-.1, 1.4, 6.35), V(.1, 1.4, 6.3), k).lerp(V(-.75, 1.5, 6.75), j); look = mix(V(1.75, 1.42, 5.6), V(1.75, 1.84, 5.6), j); fov = 36; }
    else if (t < FLIP + .05) { const k = smooth(C.coin, FLIP, t); pos = mix(V(.35, 1.25, 7.5), V(.2, 1.3, 7.3), k); look = V(-1.5, 1.15, 5.55); fov = 38; }
    else if (t < C.leave) { const k = smooth(FLIP + .05, LAND - .1, t), j = smooth(LAND + .2, C.paid + .4, t); pos = mix(V(-.5, 1.1, 10.2), V(.35, 1.25, 9.9), k).lerp(V(.1, 1.4, 9.2), j); look = mix(V(-.5, 1.7, 5.6), V(1.1, 1.45, 5.6), k).lerp(V(.45, 1.3, 5.6), j); shake = .03 * hit(LAND, t, 9) + .09 * hit(STAMP, t, 8); }
    else if (t < C.end) { const k = smooth(C.leave, C.end, t); pos = mix(V(5.3, 1.05, 7.3), V(5.7, 1.25, 7.5), k); look = mix(V(-1.2, 1.15, 5.5), V(-1.6, 1.3, 5.5), k); fov = 40; shake = .05 * hit(FALL + .5, t, 7); }
    else { const k = t - C.end; pos = V(5.6 + k * .03, 2.1 + k * .02, 6.9); look = V(-6, 1.5, 2.9); fov = 44; }
    pos.x += Math.sin(t * 113) * shake; pos.y += Math.sin(t * 157 + 1) * shake; return { pos, look, fov };
  }
  get iris() { const t = this.t; return t >= CUT.end ? opening(t - CUT.end) : smooth(0, .45, t) * lerp(.07, 1, 1 - smooth(26, 26.85, t)) * (1 - smooth(27.05, 27.4, t)); }
  get irisAt() { if (this.t < CUT.leave || this.t >= CUT.end) return [.5, .5]; const p = at(this.me.spine).project(this.camera); return [p.x * .5 + .5, .5 - p.y * .5]; }
}

function sparkle() {
  const c = document.createElement('canvas'); c.width = c.height = 64; const g = c.getContext('2d'); g.fillStyle = '#fffbe0'; g.beginPath();
  for (let i = 0; i < 8; i++) { const a = i * Math.PI / 4, r = i % 2 ? 7 : 31; g.lineTo(32 + Math.sin(a) * r, 32 - Math.cos(a) * r); } g.fill();
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
}
