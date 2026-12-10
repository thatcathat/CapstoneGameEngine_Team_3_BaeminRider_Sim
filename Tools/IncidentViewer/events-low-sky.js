// 개선안(우선순위 낮음, UFO·운석·차량 충돌·펀치). 현재 연출을 그대로 돌리고 c.look 으로 상태를 읽어 효과만 얹는다.
import { THREE, V, lerp, clamp, smooth, curve } from './core.js';
import { CUBE, flat, dist, radial } from './events-street.js';
import { ufoNow, meteorNow, carNow, punchNow } from './events-disaster.js';
import { chunks, sprites, decal, pop, PIC } from './fx.js';
import { DUST, bone, at as place, dizzy, kit } from './fx-medium.js';
const Q = THREE.Quaternion;

/* ===== UFO: 빨려 올라가는 고리와 흙, 납치·방출 순간, 반짝하고 사라짐 ===== */
export function ufoAfter(c) {
  const tick = ufoNow(c), L = c.look, k = kit(c), R = k.R, FAT = 2.3, MINT = [150, 255, 214];
  const motes = sprites(c, PIC.soft, { cap: 260, additive: true, size: curve([[0, .2], [.2, 1], [1, .3]]), fade: t => 1 - smooth(.6, 1, t) }), glint = sprites(c, PIC.sparkle, { size: curve([[0, 0], [.4, 1], [1, 0]]), fade: () => 1 });
  const rocks = chunks(c, { gravity: -.35, cap: 70 }), rings = Array.from({ length: 7 }, () => { const m = decal(c, PIC.ring, 0x8dffd9, 0, true); m.material.side = THREE.DoubleSide; return m; });
  let ph = 0, next = 0, dust = 0, climb = 0, last = V(), bank = V(), gone = false;
  return (dt, t) => {
    tick(dt, t); const p = L.ph(), cap = clamp(L.cap()), f = L.floor, g = L.g, r = c.rider, on = L.beam.visible && p > 0, pull = p >= 2 ? 1 : cap, top = L.pos.y;
    if (dt) { const v = flat(f).sub(last).divideScalar(dt); last.copy(flat(f)); if (v.length() < 40) bank.lerp(v, 1 - Math.exp(-4 * dt)); }
    g.rotation.x += clamp(bank.z * .022, -.28, .28); g.rotation.z -= clamp(bank.x * .022, -.28, .28); // 움직이는 쪽으로 기운다
    L.lamps.forEach((m, i) => m.scale.setScalar(.32 * (1 + .75 * Math.max(0, Math.sin(t * (5 + pull * 9) - i * .628)))));
    for (const m of [L.beam.material, L.foot.material]) m.uniforms.k.value = pull * .4; // 붙잡힌 뒤에도 하얗게 뜨지 않고 민트색을 지킨다
    climb = (climb + dt * lerp(.12, .5, pull)) % 1;
    rings.forEach((m, i) => { const q = (climb + i / rings.length) % 1; m.visible = on; if (!on) return; m.position.set(f.x, .06 + q * (top - .6), f.z); m.scale.setScalar(2 * FAT * lerp(1, .35, q) * 1.02); m.material.opacity = lerp(.25, .95, pull) * smooth(0, .08, q) * (1 - smooth(.8, 1, q)) * (p === 4 ? .5 : 1); });
    if (on) {
      for (let n = 0; next < t && n < 6; n++) { next = Math.max(next, t - .05) + lerp(.03, .012, pull); const d = radial(R(), 1).multiplyScalar(FAT * Math.sqrt(R()) * .95); motes.emit(f.clone().add(d).setY(.1 + R() * .5), d.multiplyScalar(-.18).setY(lerp(2.5, 8, R()) * lerp(.6, 1.25, pull)), lerp(.7, 1.3, R()), lerp(.12, .34, R()), MINT); }
      if (dust < t) { dust = t + .07; const d = radial(R(), 1); k.dust.puff(f.clone().addScaledVector(d, FAT * .95).setY(.1), V(-d.z, 0, d.x).multiplyScalar(2.4).addScaledVector(d, -.8).setY(lerp(.5, 1.8, pull)), lerp(.6, 1, R()), lerp(.24, .42, R()), DUST, { c2: [198, 240, 224], drag: .8 }); if (pull > .25) rocks.emit(f.clone().addScaledVector(radial(R(), 1), FAT * R()).setY(.08), V((R() - .5) * .6, lerp(.8, 2, R()), (R() - .5) * .6), lerp(1, 1.7, R()), lerp(.07, .17, R()), [128, 122, 116], { spin: lerp(2, 6, R()), quat: new Q() }); }
    }
    if (p !== ph) {
      if (p === 1) { k.ring(f, 3.4, .5); k.burst(f.clone().setY(0), 14, 1.2); }
      if (p === 2) { k.star(r.p.clone().setY(r.p.y + 1), 2.6, .22, [190, 255, 232, 255]); k.ring(f, 3.2, .4); k.burst(f.clone(), 12, 1.1); }
      if (p === 5) { for (let i = 0; i < 16; i++) motes.emit(r.p.clone(), V(R() - .5, R() - .5, R() - .5).normalize().multiplyScalar(5), .6, .45, MINT, { drag: 2 }); for (let i = 0; i < 12; i++) k.wind.emit(g.position.clone().add(V((R() - .5) * 5, -1, (R() - .5) * 5)), V(0, -lerp(8, 14, R()), 0), .5, .12, [214, 255, 240, 255]); }
      ph = p;
    }
    if (p === 5 && g.visible && dt) { const q = t - L.t0(); g.scale.set(1 - .45 * q, 1 + .7 * q, 1 - .45 * q); motes.emit(g.position.clone(), V(0, -3, 0), .5, 1.6, MINT); }
    if (p === 5 && !g.visible && !gone) { gone = true; glint.emit(g.position.clone(), V(), .55, 9, [240, 255, 250, 255]); }
  };
}

/* ===== 운석: 떨리는 길, 커지는 그림자와 열기, 밀려오는 바람, 뒤늦게 떨어지는 돌과 불티 ===== */
export function meteorAfter(c) {
  const tick = meteorNow(c), L = c.look, k = kit(c), R = k.R, at = L.at, shadow = decal(c, PIC.soft, 0x1a1210, .5), heat = decal(c, PIC.soft, 0xff6a1e, .8, true), N = 46;
  const grit = new THREE.InstancedMesh(new THREE.DodecahedronGeometry(.5), new THREE.MeshStandardMaterial({ color: 0x8d8880, roughness: .9 }), N), spots = Array.from({ length: N }, () => ({ x: (R() - .5) * 10, z: lerp(-9, 22, R()), s: lerp(.08, .19, R()), f: lerp(13, 21, R()), o: R() * 6 })); grit.frustumCulled = false; c.group.add(grit);
  const stones = chunks(c, { gravity: 1.6, cap: 60 }), embers = sprites(c, PIC.soft, { cap: 160, additive: true, size: curve([[0, .4], [.2, 1], [1, .2]]), fade: t => (1 - smooth(.5, 1, t)) }), trail = k.wind, falls = []; shadow.position.x = heat.position.x = at.x; shadow.position.z = heat.position.z = at.z;
  let boom = -1, nd = 0, ne = 0, blown = false; const m4 = new THREE.Matrix4();
  return (dt, t) => {
    tick(dt, t); const r = c.rider, b = L.boom(), shake = b < 0 ? smooth(2.6, 6, t) : clamp(1 - (t - b) / 1.2);
    grit.visible = t > 2.4 && (b < 0 || t - b < 4); spots.forEach((s, i) => { const inside = b >= 0 && Math.hypot(s.x - at.x, s.z - at.z) < 10, y = s.s * .4 + Math.abs(Math.sin(t * s.f + s.o)) * .26 * shake * shake, z = inside || t < 2.6 + s.o * .1 ? .0001 : s.s; m4.compose(V(s.x, y, s.z), new Q().setFromAxisAngle(V(1, .4, .2).normalize(), t * s.f * .4 * shake + s.o), V(z, z, z)); grit.setMatrixAt(i, m4); }); grit.instanceMatrix.needsUpdate = true;
    if (b < 0) {
      const q = smooth(1.5, 6, t), hot = smooth(4.6, 6, t); shadow.visible = heat.visible = true; shadow.scale.setScalar(lerp(7, 19, q)); shadow.material.opacity = .62 * q; heat.scale.setScalar(lerp(6, 24, hot)); heat.material.opacity = hot * (.55 + .3 * Math.sin(t * 22));
      if (t > 3.4 && t > nd) { nd = t + lerp(.22, .05, q); const s = spots[Math.floor(R() * N)]; k.step(V(s.x, 0, s.z), lerp(.4, .8, q), 1); }
      return;
    }
    if (boom < 0) {
      boom = b; shadow.visible = heat.visible = false; k.ring(at, 14, .5);
      for (let i = 0; i < 60; i++) { const d = radial(i + R(), 60); trail.emit(at.clone().addScaledVector(d, 5 + R() * 3).setY(.4 + R() * 3), d.multiplyScalar(lerp(16, 26, R())), .55, .16, [255, 226, 178, 255], { drag: 1.5 }); }
      for (let i = 0; i < 20; i++) { const d = radial(R(), 1).multiplyScalar(lerp(8, 17, R())), p = at.clone().add(V(clamp(d.x, -6.5, 5.5), 0, d.z)); falls.push({ p, t: t + lerp(.9, 2.6, R()), s: lerp(.14, .42, R()), on: false, d: d.normalize() }); }
    }
    const a = t - boom;
    if (!blown && a > .28) { blown = true; const d = flat(r.p).sub(flat(at)).normalize(); for (let i = 0; i < 26; i++) k.dust.puff(r.p.clone().addScaledVector(d, -2.4 - R() * 2).add(V((R() - .5) * 8, .2 + R() * .5, 0)), d.clone().multiplyScalar(lerp(7, 12, R())).setY(lerp(.4, 1.6, R())), lerp(.6, 1.1, R()), lerp(.5, 1.05, R()), DUST, { drag: 1.8 }); for (let i = 0; i < 16; i++) trail.emit(r.p.clone().addScaledVector(d, -4.5).add(V((R() < .5 ? -1 : 1) * lerp(1, 4.5, R()), .2 + R() * 1.6, 0)), d.clone().multiplyScalar(lerp(9, 13, R())), .42, .05, [255, 246, 226, 150]); }
    falls.forEach(s => { const G = 9.81 * 1.6, T = .75; if (!s.on && t > s.t - T) { s.on = true; const v = s.d.clone().multiplyScalar(3); stones.emit(s.p.clone().addScaledVector(v, -T).setY(7 + .5 * G * T * T), v.setY(-7 / T), T + .9, s.s, [92, 78, 70], { spin: 8, floor: s.s * .4, quat: new Q() }); } if (!s.done && t > s.t) { s.done = true; k.burst(s.p.clone(), 5, .5 + s.s); } });
    if (a < 6 && t > ne) { ne = t + lerp(.02, .12, a / 6); const d = radial(R(), 1).multiplyScalar(9 * Math.sqrt(R())); embers.emit(at.clone().add(d).setY(.3 + R()), V((R() - .5) * 1.2, lerp(1.4, 4, R()), (R() - .5) * 1.2), lerp(1.2, 2.4, R()), lerp(.12, .3, R()), R() < .5 ? [255, 170, 70] : [255, 110, 40], { drag: .25 }); }
  };
}

/* ===== 차량 충돌: 부딪힌 순간, 급정거 연기와 바퀴 자국, 앞으로 쏠리는 차체 ===== */
export function carAfter(c) {
  const tick = carNow(c), L = c.look, k = kit(c), R = k.R, car = L.car, bits = chunks(c, { geo: CUBE, gravity: 1.3, cap: 24 }), W = Math.min(car.size.x, car.size.z) * .36, LONG = Math.max(car.size.x, car.size.z);
  const marks = [-1, 1].map(s => { const g = new THREE.PlaneGeometry(.2, 1, 1, 8); g.rotateX(-Math.PI / 2); g.translate(0, 0, -.5); const m = new THREE.Mesh(g, new THREE.MeshBasicMaterial({ color: 0x17181b, transparent: true, opacity: .62, depthWrite: false })); m.visible = false; m.position.set(s * W, .022, 0); c.group.add(m); return m; });
  let at = -1, from = 0, nd = 0;
  return (dt, t) => {
    tick(dt, t); if (!L.hit()) return; const r = c.rider;
    if (at < 0) { at = t; from = car.p.z - LONG * .3; const p = V(r.p.x, 1, car.p.z - LONG / 2 - .1); k.impact(p, 3.3, p.clone().setY(0), 2.8); c.look.point = p; for (let i = 0; i < 10; i++) bits.emit(p, V((R() - .5) * 7, lerp(2, 5, R()), -lerp(1, 6, R())), 1.1, V(.2, .03, .13).multiplyScalar(lerp(.5, 1.1, R())), [[236, 240, 244], [255, 190, 90], [200, 72, 60]][i % 3], { spin: 10, floor: .03, quat: new Q() }); }
    const a = t - at, v = L.v(), slide = from - (car.p.z - LONG * .3);
    car.body.rotation.x = .085 * Math.exp(-2.2 * a) * Math.cos(a * 9) * (a < .04 ? a / .04 : 1) + .03 * clamp(v / 9); car.body.position.y = Math.abs(Math.sin(a * 16)) * .05 * Math.exp(-4 * a);
    marks.forEach(m => { m.visible = slide > .05; m.position.z = from; m.scale.z = Math.max(.01, slide); m.material.opacity = .62 * (1 - smooth(1.6, 2.8, a)); });
    if (v > .8 && t > nd) { nd = t + .03; for (const s of [-1, 1]) k.dust.puff(V(s * W, .15, car.p.z + LONG * .3), V(s * .8, lerp(.5, 1.2, R()), 2), lerp(.5, .9, R()), lerp(.4, .75, R()), [214, 214, 216], { c2: [240, 240, 240], drag: 2 }); }
  };
}

/* ===== 펀치: 주먹 바람, 맞은 충격, 날아가는 꼬리와 나뒹구는 먼지, 도는 별 ===== */
export function punchAfter(c) {
  const tick = punchNow(c), L = c.look, k = kit(c), R = k.R, n = L.n, stars = dizzy(c, 4, .3), head = bone(n, 'mixamorigHead'); let at = -1, nw = 0, landed = -1;
  return (dt, t) => {
    tick(dt, t); const r = c.rider, v = L.v();
    if (t > 1.68 && t < 1.9 && t > nw) { nw = t + .015; k.wind.emit(r.p.clone().add(V(-.2 + (R() - .5) * .3, 1.05 + (R() - .5) * .3, .35)), V(0, 0, 7), .14, .06, [255, 240, 205, 230]); }
    if (!v) return; c.focus = n.p;
    if (at < 0) { at = t; const p = V(0, 1.05, .7); k.star(p, 2.5, .2); k.ring2(V(0, 0, .8), 1.9, .3); for (let i = 0; i < 12; i++) { const a = i / 12 * Math.PI * 2; k.wind.emit(p, V(Math.cos(a) * 4, Math.sin(a) * 4, lerp(5, 9, R())), .24, .075, [255, 220, 126, 255]); } k.burst(V(0, 0, .9), 8, .8); c.kick(9); }
    const a = t - at, air = landed < 0, s = a < .12 ? Math.sin(a / .12 * Math.PI) : 0; n.body.scale.set(1 + s * .2, 1 + s * .08, 1 - s * .35);
    if (air && t > nw) { nw = t + .02; k.wind.emit(n.p.clone().add(V((R() - .5) * .7, .3 + R() * 1.1, -.3)), V(0, 0, -5), .24, .05, [255, 255, 255, 200]); }
    if (air && a > .2 && n.p.y <= 0) { landed = t; k.burst(n.p.clone(), 14, 1.2); k.ring2(n.p, 2, .32); }
    if (landed >= 0) { if (v.length() > .6 && t > nw) { nw = t + .04; k.step(n.p, .9, 2, V(0, 0, -1)); } const q = t - landed - .25; stars((head ? place(head) : n.p.clone().setZ(n.p.z + 1.4)).add(V(0, .4, 0)), t, q > 0 ? pop(q / .25) : 0, .42); }
  };
}
