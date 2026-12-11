// 게임 오프닝: 빚 독촉 → 저금통엔 동전 하나 → 배달 가방을 멘다.
// 시각 t 로 장면 전체를 다시 계산하므로 되감아도 같은 그림이 나온다.
import { THREE, V, Actor, clamp, smooth, lerp, rng, CURVATURE, PIVOT } from './core.js';
import { at } from './fx-medium.js';
import { puffs } from './fx.js';
import { A } from './emotes-art.js';
import { Rig, turnOf } from './intro-rig.js';
import { street, room, bill, alarmClock, piggy, bag, rays, BAG, DEBT } from './intro-set.js';

const Q = THREE.Quaternion, mix = (a, b, k) => a.clone().lerp(b, k);
const win = (a, b, c, d, t) => smooth(a, b, t) * (1 - smooth(c, d, t)); // a~b 에 올라와 c~d 에 사라진다
const back = k => k <= 0 ? 0 : k >= 1 ? 1 : 1 + 2.7 * (k - 1) ** 3 + 1.7 * (k - 1) ** 2;

/* 장면이 바뀌는 때(초) */
const CUT = { rage: 2.7, bill: 5.5, clock: 8.5, pig: 11, bag: 14.1, wear: 16.1, end: 20.6 };
export const DURATION = 21;
export const CHAPTERS = [['밖에서 들리는 고함', 0], ['할아버지의 호통', CUT.rage], ['빚 영수증', CUT.bill], ['자명종', CUT.clock], ['전 재산', CUT.pig], ['배달 가방', CUT.bag], ['가방을 메고 출발', CUT.wear]];
const YELL = [.45, 1.15, 1.85], STOMP = [3.15, 3.6, 4.05, 4.95]; // 마지막은 펄쩍 뛰었다가 쾅
const pulse = (list, t, k) => list.reduce((s, q) => s + (t >= q ? Math.exp(-(t - q) * k) : 0), 0);
const wobble = (list, t, f, k) => list.reduce((s, q) => s + (t >= q ? Math.exp(-(t - q) * k) * Math.cos((t - q) * f) : 0), 0);
// 만화 글자: 시작, 그림, 화면 위치 x·y(가운데 0, 오른쪽·위 +1), 크기, 기울기
export const WORDS = [[4.95, 'boom', -.1, .38, 1.35, -7], [9.6, 'ring', .34, .5, .95, -6], [12.55, 'coin', .3, .3, .85, -6]];

function sparkle() {
  const c = document.createElement('canvas'); c.width = c.height = 64; const g = c.getContext('2d'); g.fillStyle = '#fffbe0'; g.beginPath();
  for (let i = 0; i < 8; i++) { const a = i * Math.PI / 4, r = i % 2 ? 7 : 31; g.lineTo(32 + Math.sin(a) * r, 32 - Math.cos(a) * r); } g.fill();
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
}

function dash() {
  const c = document.createElement('canvas'); c.width = c.height = 64; const g = c.getContext('2d'); g.lineCap = 'round'; for (const [col, w] of [['#28323a', 15], ['#fff', 9]]) { g.strokeStyle = col; g.lineWidth = w; g.beginPath(); g.moveTo(32, 12); g.lineTo(32, 52); g.stroke(); }
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
}

const WORN = -.03; // 등에 멘 가방 중심(게임: 키의 56% 높이)과 등뼈의 높이 차

export class Intro {
  constructor(canvas) {
    this.canvas = canvas; const r = this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, preserveDrawingBuffer: true });
    r.setPixelRatio(Math.min(devicePixelRatio, 2)); r.shadowMap.enabled = true; r.shadowMap.type = THREE.PCFSoftShadowMap;
    const s = this.scene = new THREE.Scene(); s.background = new THREE.Color(0x9ccbe8); s.add(new THREE.HemisphereLight(0xdfeaff, 0xb59c7c, 1.9));
    const sun = this.sun = new THREE.DirectionalLight(0xffdcb4, 2.3); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048); sun.shadow.bias = -.0006; sun.shadow.normalBias = .025; s.add(sun, sun.target);
    this.lamp = new THREE.PointLight(0xffd79a, 7, 9, 1.5); s.add(this.lamp); this.camera = new THREE.PerspectiveCamera(45, 1, .05, 200);
    this.group = new THREE.Group(); s.add(this.group); this.mixers = []; this.particles = []; this.random = rng(5); this.t = 0; CURVATURE.value = 0;
  }
  build() {
    this.town = street(this.group); const h = this.home = new THREE.Group(); this.group.add(h);
    this.set = room(h); this.paper = bill(h); this.clock = alarmClock(h); this.pig = piggy(h); this.bag = bag(h); this.rays = rays(h); this.spark = sparkle(); this.stroke = dash();
    this.old = new Rig(new Actor(this, 'Npc3', { clip: 'Idle' })); this.me = new Rig(new Actor(this, 'Rider_Default', { clip: 'Idle' })); this.birds = [0, 1, 2].map(() => new Actor(this, 'Pigeon', { clip: 'Fly' }));
    this.dust = puffs(this, { cap: 260 }); this.icons = [];
  }
  icon(map, p, size, roll = 0, alpha = 1) {
    let m = this.icons[this.n]; if (!m) { m = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), new THREE.MeshBasicMaterial({ map, transparent: true, depthWrite: false, side: THREE.DoubleSide })); m.renderOrder = 6; this.group.add(m); this.icons.push(m); }
    this.n++; m.visible = size > .001 && alpha > .01; m.material.map = map; m.material.opacity = alpha; m.position.copy(p); m.scale.setScalar(size); m.quaternion.copy(this.camera.quaternion).multiply(new Q().setFromAxisAngle(V(0, 0, 1), roll));
  }
  puff(p, size, k, color = [236, 228, 210], quat = new Q(.3, .5, .1, .8).normalize()) { this.dust.emit(p, V(), 1, size, color, { quat }); this.dust.list.at(-1).age = k; }
  // t0 에 피어오르는 먼지
  smoke(t0, p, n, spread, size, life = .8, drift = V()) {
    const k = (this.t - t0) / life; if (k < 0 || k >= 1) return; const R = rng(Math.round(t0 * 977) + n);
    for (let i = 0; i < n; i++) { const a = i / n * 6.283 + R(), d = spread * (.5 + R() * .6) * (1 - (1 - k) ** 3); this.puff(p.clone().add(V(Math.cos(a) * d, .06 + R() * .25 * spread * k, Math.sin(a) * d)).addScaledVector(drift, k), size * (.6 + R() * .6), k, undefined, new Q(R() - .5, R() - .5, R() - .5, .5).normalize()); }
  }

  pose() {
    const t = this.t, out = t < CUT.rage; this.n = 0; this.dust.clear(); this.town.g.visible = out; this.home.visible = this.lamp.visible = !out; this.old.a.show(!out); this.me.a.show(!out); this.birds.forEach(b => b.show(out));
    const e = out ? 18 : 5; this.sun.position.set(...(out ? [-14, 24, 18] : [5, 9, 7])); this.sun.intensity = out ? 2.5 : 1.5;
    const c = this.sun.shadow.camera; Object.assign(c, { left: -e, right: e, top: e, bottom: -e, near: 1, far: 70 }); c.updateProjectionMatrix();
    if (out) this.outside(t); else this.inside(t);
    this.icons.slice(this.n).forEach(m => m.visible = false);
  }
  outside(t) {
    const w = wobble(YELL, t, 26, 5.5), town = this.town; town.home.scale.set(1 + .055 * w, 1 - .085 * w, 1 + .055 * w); const loud = clamp(pulse(YELL, t, 5)); town.light.color.set(0xffd06a).lerp(new THREE.Color(0xfffbe0), loud);
    // 고함: 창문에서 뻗어 나오는 선
    for (const q of YELL) { const k = (t - q) / .5; if (k > 0 && k < 1) for (let i = 0; i < 12; i++) { const a = i / 12 * 6.283 + .2, r = 1 + 1.5 * (1 - (1 - k) ** 2); this.icon(this.stroke, V(1.65 + Math.cos(a) * r * 1.45, 4.3 + Math.sin(a) * r, -1.9), .75 * (1 - k * .6), a - Math.PI / 2, 1 - k ** 3); } }
    town.trees.forEach((q, i) => q.rotation.z = (i ? -1 : 1) * .09 * wobble(YELL, t - .05, 20, 4)); town.neighbours.forEach((q, i) => q.rotation.z = (i ? -1 : 1) * .012 * w);
    this.birds.forEach((b, i) => { const s = t - YELL[0] - .04 * i; b.p.set(-2.4 + i * .8, 8.02, -2.2); b.face(V(.3, 0, 1)); if (s > 0) { b.p.add(V(s * (i - 2.6) * 1.8, s * 4.6 - s * s * .4, s * 2.2)); b.face(V(i - 2.6, 0, 1)); } b.mixer.setTime(Math.max(0, s) * 2.4); });
    for (const q of YELL) this.smoke(q, V(0, .2, -1.6), 12, 3.4, .8, .9);
  }
  // 발을 구를 때 방 안 물건이 튀는 높이
  bounce(t, late = 0) {
    let y = t > CUT.clock && t < CUT.pig ? Math.abs(Math.sin(t * 30)) * .02 : 0;
    STOMP.forEach((q, i) => { const k = (t - q - late) / (i === 3 ? .5 : .3); if (k > 0 && k < 1) y += 4 * k * (1 - k) * (i === 3 ? .34 : .12); }); return y;
  }
  inside(t) {
    this.set.hop.forEach((h, i) => { const j = this.bounce(t, h.late) * h.k; h.o.position.y = h.y + j; h.o.rotation.z = h.r + j * Math.sin(i * 9) * .9; });
    const bulb = this.set.bulb; bulb.rotation.z = .3 * wobble(STOMP, t, 9, 1.3) + .1 * Math.sin(t * 5) * win(8.5, 8.8, 10.8, 11.6, t); this.lamp.position.set(Math.sin(bulb.rotation.z) * .8, 2.05, .1);
    for (const q of STOMP) this.smoke(q, V(-.95, 0, .1), q > 4.5 ? 18 : 8, q > 4.5 ? 1.7 : .7, q > 4.5 ? .42 : .26, .7);
    this.set.door.rotation.y = -1.75 * smooth(19.2, 19.6, t);
    this.grandpa(t); this.debtPaper(t); this.hero(t); this.savings(t); this.holyBag(t); this.sweat(t);
  }

  /* ===== 할아버지: 발 구르기 → 문서 → 자명종 → 어이없음 → 가방을 가리킴 ===== */
  grandpa(t) {
    const old = this.old, shout = Math.sin(t * 47), P = pulse(STOMP, t, 5.5), lean = this.lean = win(8.7, 9.1, 10.7, 10.95, t); let p = V(-.95, 0, 0), yaw = Math.PI / 2, lift = 0, pitch = 0, squash = 1, swell = .15, red = .7, calm = 0;
    if (t < CUT.bill) { const k = clamp((t - 4.4) / .55); lift = 1.7 * k * (1 - k); squash = 1 - .13 * wobble(STOMP, t, 26, 7); red = .25 + .4 * P; swell = .16 * P; }
    else if (t < CUT.clock) { red = .45; swell = .05; }
    else if (t < CUT.pig) { p.x += .42 * lean; pitch = .1 * lean; swell = lean * (.16 + .1 * Math.sin(t * 13)) + .2 * smooth(10, 10.6, t); red = .35 + .6 * lean; }
    else if (t < CUT.bag) { calm = smooth(12.5, 12.9, t) * (1 - smooth(13.35, 13.5, t)); const again = smooth(13.4, 13.6, t); red = again ? .9 : lerp(.7, 0, calm); swell = .3 * again + .05 * (1 - calm); }
    else if (t >= CUT.wear) { p = V(-1.5, 0, -.75); yaw += -.2 - 2.1 * smooth(19.15, 19.5, t); red = .55; swell = .08; lift = Math.abs(Math.sin(t * 8.5)) * .09 * (1 - smooth(18.9, 19.2, t)); }
    old.begin('Idle', t * 1.3, p, yaw, { lift, pitch, sx: 1 / Math.sqrt(squash), sy: squash }); old.head.scale.setScalar(1 + swell); old.red(red);
    if (t < CUT.bill) {
      const over = win(4.35, 4.6, 4.88, 4.96, t), jab = .5 + .5 * Math.sin(t * 19); old.bow(.14 - .22 * over).nod(-.08 + .22 * P, 0, shout * .03);
      for (const q of STOMP.slice(0, 3)) { const up = win(q - .33, q - .12, q - .07, q, t); if (up > 0) old.foot(1, at(old.legs[1].end).add(V(.2 * up, .42 * up, 0))); } // 카메라 쪽 발을 들어 구른다
      old.arm(1, lerp(.2, .35, over), lerp(.05 + .3 * jab, 1.1, over), lerp(.85, .1, over)); old.arm(0, .45, lerp(.1 - .25 * jab, 1.1, over), lerp(.5, .1, over));
      if (over > 0) for (const m of old.legs) old.reach(m, at(m.up).add(V(-.05, -old.hip * .62, 0)), V(1, 0, 0), over);
    } else if (t < CUT.clock) {
      const u = smooth(5.5, 5.8, t), jab = Math.max(0, Math.sin(t * 15)); old.bow(-.05).nod(.12 * Math.sin(t * 11) ** 2, 0, shout * .025); old.arm(0, .62, lerp(.1, .5, u), .62); old.arm(1, .42 - .12 * jab, .12, .68 + .16 * jab, u);
    } else if (t < CUT.pig) {
      const pull = smooth(8.55, 8.95, t); old.bow(.16 * lean).nod(-.05, 0, shout * .05); old.arm(1, lerp(.35, .5, pull), lerp(-.7, -.12, pull) + Math.sin(t * 22) * .05, lerp(-.5, .82, pull)); old.arm(0, .25, .05 + .25 * Math.max(0, Math.sin(t * 17)), .45, pull);
    } else if (t < CUT.bag) { // 동전을 내려다보다가 다시 터져서 가방 쪽을 가리킨다
      const again = smooth(13.4, 13.6, t), down = .42 * smooth(12.55, 12.85, t) * (1 - again); old.nod(down - .05 * again, 0, shout * .045 * again); old.arm(0, .3, -.4 + 1.1 * again, .4); old.arm(1, .3 - .2 * again, lerp(-.75, .25, again), lerp(.15, .95, again));
    } else if (t >= CUT.wear) { old.nod(.05, 0, shout * .03); old.arm(1, .6, .2 + .15 * Math.sin(t * 20), .65); old.arm(0, .3, -.1, .35); }
    if (red > .3) this.icon(A.vein, old.onHead(.17, .42, .22), .25 + .07 * Math.exp(-(t % .4) * 12), .1);
    if (red > .55) for (let i = 0; i < 8; i++) { const k = (t * 2.6 + i / 8) % 1, s = i % 2 ? 1 : -1, d = V(s, 0, 0).applyQuaternion(turnOf(old.head)); this.puff(old.onHead(s * .3, .18, 0).addScaledVector(d, k * .5).add(V(0, k * .28, 0)), .22 * (.5 + k), k, [255, 255, 255], new Q(i, 1, 2, 1).normalize()); }
    // 자명종
    const ring = t > 8.65 && t < CUT.pig, g = this.clock.g; g.visible = ring || t >= CUT.wear; if (!g.visible) return;
    const s = ring ? back((t - 8.65) / .35) * (1 + .2 * smooth(9.4, 10.5, t)) : .75; g.position.copy(at(old.arms[1].end)).addScaledVector(old.f, .16).add(V(0, .08, 0)); g.rotation.set(Math.sin(t * 60) * .12, yaw - Math.PI / 2, Math.sin(t * 53) * .05); g.scale.setScalar(Math.max(.01, s)); this.clock.tick(t);
  }
  debtPaper(t) {
    const show = t >= CUT.bill && t < CUT.clock, h = at(this.old.arms[0].end), k = .08 + .92 * smooth(5.8, 6.7, t), up = clamp((t - 5.95) / 1.15);
    this.paper.set(V(h.x + .24, h.y + .02, h.z + .3), this.paper.LEN * k, t, show, Math.round(DEBT * (1 - (1 - up) ** 2) / 1000) * 1000);
  }

  /* ===== 주인공 ===== */
  hero(t) {
    const me = this.me, shake = Math.sin(t * 70) * .008, sit = .2 - me.hip, home = V(1.38, 0, .05); if (t >= CUT.wear) return this.wear(t);
    if (t >= CUT.bag) { me.begin('Idle', t, home, -Math.PI / 2, { lift: sit }); me.kneel(); me.nod(0, -1.2); me.arm(0, 0, -.7, .5); me.arm(1, 0, -.7, .5); return; }
    const lean = this.lean, bump = t > 7.1 ? Math.exp(-(t - 7.1) * 6) * Math.sin((t - 7.1) * 24) : 0, P = pulse(STOMP, t, 5.5);
    me.begin('Idle', t * .5, home.add(V(lean * .22 + bump * .05 + shake, 0, 0)), -Math.PI / 2, { lift: sit + (t < CUT.bill ? this.bounce(t, .03) * .9 : 0), pitch: -.2 * lean - .07 * bump }); me.kneel();
    if (t < CUT.pig) { // 두 손을 무릎에 얹고 쪼그라든다. 자명종 앞에서는 손을 들어 막는다
      me.bow(.2 - .25 * lean + .12 * P).nod(.22 - .35 * lean - .28 * win(5.6, 6, 8.3, 8.5, t) + .2 * P, 0, shake * 3); for (const i of [0, 1]) me.arm(i, lerp(.02, .15, lean), lerp(-.72, .25, lean), lerp(.5, .72, lean));
    } else { // 저금통을 뒤집어 탈탈 턴다
      const look = smooth(12.6, 12.85, t), turn = smooth(13.55, 13.85, t); me.bow(.06).nod(-.05 + .3 * look * (1 - turn), -1.15 * turn); for (const i of [0, 1]) me.arm(i, -.2, .28 + .12 * Math.sin(t * 34) * win(11.15, 11.4, 12.45, 12.6, t) - .5 * look, .72);
    }
  }
  /* 가방을 번쩍 들어 등에 멘다 → 무게에 휘청 → 어깨끈을 당기고 주먹 불끈 → 문으로 */
  wear(t) {
    const me = this.me, g = this.bag.g, a = t - CUT.wear, GRAB = .45, HIGH = 1.05, ON = 1.5, GO = 3.15, start = V(.75, 0, .35);
    const squat = win(.05, .35, .55, .95, a), heavy = a > ON ? Math.exp(-(a - ON) * 4.5) * Math.cos((a - ON) * 13) : 0, dip = Math.max(0, heavy), run = clamp(a - GO), turn = smooth(GO - .2, GO + .12, a), proud = win(2.35, 2.6, 2.95, 3.1, a);
    const p = start.clone().add(V(-run * run * 4.4, 0, -smooth(0, .7, run))), yaw = lerp(.28, -Math.PI / 2 - .1, turn);
    me.begin(a > GO ? 'Run' : 'Idle', a > GO ? (a - GO) * 1.25 : a, p, yaw, { lift: a > GO ? 0 : -.3 * squat - .1 * dip, pitch: .1 * dip + .12 * turn, roll: .07 * heavy });
    if (a <= GO) for (const i of [0, 1]) { const s = me.legs[i].s; me.foot(i, p.clone().addScaledVector(me.side, s * lerp(.12, .24, proud)).addScaledVector(me.f, s * .03).setY(.1)); }
    if (a <= GO) me.bow(.21 * squat - .1 * proud + .16 * dip);
    // 가방의 길: 앞 바닥 → 머리 위 → 등
    const u = smooth(GRAB, HIGH, a), v = smooth(HIGH, ON, a), rear = smooth(0, .5, v), down = smooth(.3, 1, v) ** 1.4, floor = p.clone().addScaledVector(me.f, .52).setY(BAG.y / 2), high = p.clone().addScaledVector(me.f, .04).setY(2.13), worn = at(me.spine).addScaledVector(me.f, -.35).add(V(0, WORN, 0));
    const pos = floor.lerp(high, u).addScaledVector(me.f, .4 * Math.sin(u * Math.PI)); pos.lerp(V(worn.x, pos.y, worn.z), rear).setY(lerp(pos.y, worn.y, down)).addScaledVector(me.f, -.3 * Math.sin(v * Math.PI)); g.position.copy(pos); g.rotation.set(-.5 * Math.sin(v * Math.PI) + .1 * heavy * v, yaw, 0, 'YXZ'); g.scale.setScalar(1);
    if (a <= GO) {
      me.nod(.25 * squat - .22 * u * (1 - v) - .12 * proud); const hold = smooth(.05, .3, a) * (1 - smooth(HIGH + .22, ON, a)), strap = smooth(ON - .1, ON + .15, a), tug = win(1.6, 1.8, 2.15, 2.35, a);
      for (const i of [0, 1]) { me.hand(i, pos.clone().add(V(0, -.3 * u, 0)).addScaledVector(me.side, me.arms[i].s * (BAG.x / 2 + .02)).addScaledVector(me.f, .1 * v), hold); me.arm(i, -.02, -.02 + .1 * Math.sin(a * 26) * tug, .42, strap * (i ? 1 - proud : 1)); }
      if (proud > 0) me.arm(1, .35, .95, .25, proud);
    } else for (const i of [0, 1]) me.arm(i, 0, -.02, .42, .9);
    this.smoke(CUT.wear + ON, start, 10, .8, .26, .6); for (let i = 0; i < 5; i++) { const q = i * .13 + .1; this.smoke(CUT.wear + GO + q, start.clone().add(V(-q * q * 4.4, 0, -.12 * i)), 4, .3, .3, .55, V(.5, .1, 0)); }
  }
  savings(t) {
    const g = this.pig.g, coin = this.pig.coin, me = this.me, broke = t >= CUT.pig && t < CUT.bag; g.visible = t < CUT.bag;
    if (broke) { const flip = win(11.1, 11.3, 12.6, 12.9, t); g.position.copy(at(me.arms[0].end).add(at(me.arms[1].end)).multiplyScalar(.5)).addScaledVector(me.f, .1).add(V(0, .05, 0)); g.rotation.set(0, 0, flip * Math.PI); } else { g.position.set(1.75, .21, -.75); g.rotation.set(0, .9, 0); }
    // 동전 하나: 떨어져 구르다가 팽그르르 돌며 눕는다
    const s = t - 12.3; coin.visible = broke && s > 0; if (!coin.visible) return;
    const k = clamp(s / .25), r = clamp((s - .25) / .6), spin = Math.max(0, s - .85), d = clamp(spin / .55);
    coin.position.set(lerp(.88, .12, 1 - (1 - r) ** 2), k < 1 ? lerp(.75, .06, k * k) : lerp(.06, .012, d) + Math.abs(Math.sin(r * 9)) * .07 * (1 - r), .12); coin.rotation.set(Math.PI / 2 * d + Math.sin(spin * 50) * .25 * (1 - d), spin > 0 ? spin * 18 : s * 6, 0);
  }
  holyBag(t) {
    const g = this.bag.g, glow = t >= CUT.bag; if (t < CUT.wear) { g.position.set(2.35, BAG.y / 2 + .01 + (glow ? .3 * smooth(14.3, 15.1, t) + Math.sin(t * 3) * .02 : 0), -1.4); g.rotation.set(0, -.35 + (glow ? Math.sin(t * 1.4) * .25 : 0), 0, 'YXZ'); }
    const k = win(14.15, 14.6, 16.1, 16.6, t), p = g.position, { m, beam } = this.rays; m.visible = beam.visible = k > .01; if (k <= .01) return;
    m.position.set(p.x, p.y, t < CUT.wear ? -1.72 : p.z - .5); m.rotation.z = t * .5; m.material.opacity = k; m.scale.setScalar(.7 + .3 * k); beam.visible = t < CUT.wear; beam.position.set(p.x, 1.5, p.z); beam.material.opacity = .22 * k;
    for (let i = 0; i < 7; i++) { const q = (t * .9 + i / 7) % 1, a = i * 2.4; this.icon(this.spark, p.clone().add(V(Math.cos(a) * .62, Math.sin(a * 1.7) * .5 + .1, .3)), .22 * Math.sin(q * Math.PI) * k, q); }
  }
  sweat(t) {
    if (t < 13.4) for (let i = 0; i < 3; i++) { const k = (t * 1.5 + i / 3) % 1; this.icon(A.drop, this.me.onHead((i - 1) * .24, .42 - k * .36, .2 - Math.abs(i - 1) * .1), .12 * smooth(0, .2, k), -.1, 1 - smooth(.75, 1, k)); }
  }

  /* ===== 카메라 ===== */
  shot(t) {
    let pos, look, fov = 42, shake = 0;
    if (t < CUT.rage) { const k = smooth(1.5, 2.7, t) ** 1.5; pos = mix(V(-1.2, 2.1, 17.2), V(-.6, 2.5, 15.6), smooth(0, 1.6, t)).lerp(V(1.65, 4.35, 2.1), k); look = mix(V(.2, 4.1, -2.3), V(1.65, 4.3, -2.3), k); shake = .12 * pulse(YELL, t, 7); }
    else if (t < CUT.bill) { const k = smooth(CUT.rage, 4.3, t), j = smooth(4.35, 4.6, t); pos = mix(V(.5, 1.35, 5.1), V(.35, 1.2, 4.3), k).add(V(0, .12 * j, 0)); look = mix(V(.2, .95, 0), V(.12, .95 + .14 * j, 0), k); fov = 40; shake = .07 * pulse(STOMP.slice(0, 3), t, 8) + .2 * pulse([4.95], t, 6); }
    else if (t < CUT.clock) { const k = smooth(5.5, 6.4, t); pos = mix(V(1.35, 1.12, .62), V(1.2, 1.12, .42), k).lerp(V(.95, 1.12, .36), smooth(7, 8.4, t)); look = mix(V(-.9, 1.3, -.12), V(-.75, 1.14, -.05), k); fov = 52; }
    else if (t < CUT.pig) { const k = smooth(8.5, 10.9, t); pos = mix(V(2.6, 1.0, .95), V(2.35, .78, .8), k); look = mix(V(-.4, 1.08, .05), V(-.2, 1.12, .08), k); fov = lerp(46, 52, k); shake = .022 + .05 * pulse([8.95, 10.2], t, 6); }
    else if (t < CUT.bag) { const k = smooth(12.25, 12.75, t), b = smooth(13.3, 13.5, t); pos = mix(V(.75, 1.0, 2.75), V(.2, .34, 1.75), k).lerp(V(.25, 1.05, 3.5), b); look = mix(V(1.05, .86, 0), V(.32, .2, 0), k).lerp(V(.2, .95, 0), b); shake = .05 * pulse([13.45], t, 5); }
    else if (t < CUT.wear) { const k = smooth(14.1, 15.9, t); pos = mix(V(2.05, 1.0, 1.75), V(2.2, .74, .55), k); look = mix(V(1.95, .75, -.9), V(2.34, .66, -1.4), k); fov = lerp(48, 42, k); }
    else { const a = t - CUT.wear, k = smooth(0, 1.4, a), g = smooth(3.1, 3.9, a); pos = mix(V(1.15, 1.05, 3.75), V(1.25, .95, 3.35), k).lerp(V(.1, 1.2, 3.9), g); look = mix(V(.6, .8, .2), V(.62, 1.06, .2), k).add(V(0, .24 * win(.5, .95, 1.25, 1.7, a), 0)).lerp(V(-1.0, .95, -.2), g); fov = 43; shake = .06 * pulse([CUT.wear + 1.5], t, 7); }
    pos.x += Math.sin(t * 113) * shake; pos.y += Math.sin(t * 157 + 1) * shake; return { pos, look, fov };
  }
  draw() {
    const w = this.canvas.clientWidth, h = this.canvas.clientHeight, c = this.camera; if (!w || !h) return; if (this.w !== w || this.h !== h) { this.renderer.setSize(w, h, false); this.w = w; this.h = h; }
    const s = this.shot(this.t); c.aspect = w / h; c.fov = c.aspect < 1.5 ? 2 * Math.atan(Math.tan(s.fov * Math.PI / 360) * 1.5 / c.aspect) * 180 / Math.PI : s.fov; // 좁은 화면에서도 양옆이 잘리지 않게
    c.position.copy(s.pos); c.lookAt(s.look); c.updateProjectionMatrix(); c.updateMatrixWorld(); this.pose(); PIVOT.value.set(0, 0, 0); this.particles.forEach(p => p.draw(c)); this.renderer.render(this.scene, c);
  }
  // 마지막에 동그랗게 닫히는 검은 화면: 1 열림, 0 닫힘
  get iris() { return smooth(0, .35, this.t) * (1 - smooth(CUT.end - .75, CUT.end - .05, this.t)); }
  get irisAt() { if (this.t < CUT.rage) return [.5, .5]; const p = at(this.me.spine).project(this.camera); return [p.x * .5 + .5, .5 - p.y * .5]; }
}
