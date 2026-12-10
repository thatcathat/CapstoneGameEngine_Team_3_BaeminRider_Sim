// 개선안(우선순위 낮음, 길 위 사물·동물). 발동 조건·타격 시점·날아가는 속도·이동 경로는 현재 연출과 같고 보이는 것만 다르다.
// 현재 연출을 그대로 돌리고 그 위에 얹는 사건은 c.look 으로 상태를 읽기만 한다.
import { THREE, V, lerp, clamp, smooth, curve, Actor } from './core.js';
import { CUBE, prim, flat, dist, EU, img, radial, peel, flyerNow, dancerNow } from './events-street.js';
import { chunks, sprites, pop, PIC } from './fx.js';
import { alarm, kit } from './fx-medium.js';
const Q = THREE.Quaternion;

const twinkles = c => sprites(c, PIC.sparkle, { size: curve([[0, 0], [.35, 1], [1, 0]]), fade: () => 1 });

/* ===== 바나나: 반짝 예고, 발밑에서 빠져나가 날아가는 껍질 ===== */
export function bananaAfter(c) {
  const o = peel(c, V()), k = kit(c), glint = twinkles(c), base = o.position.y; c.focus = V(); let hit = -1, vel, next = .2, bounced = false;
  return (dt, t) => {
    const r = c.rider;
    if (hit < 0) {
      if (t > next) { next = t + .75; glint.emit(V((k.R() - .5) * .5, .3, (k.R() - .5) * .4), V(0, .2, 0), .5, .42, [255, 250, 200, 255]); }
      if (r.p.z <= -.4) return;
      hit = t; r.crash(V(0, 5.5, 7 * .6)); vel = V(1.6, 6.4, -4.2); k.ring2(V(), 1.7, .3); k.step(V(), 1.1, 6);
      for (let i = 0; i < 9; i++) k.wind.emit(V((k.R() - .5) * .7, .06 + k.R() * .25, -.5), V((k.R() - .5) * 2, .5 + k.R(), lerp(5, 9, k.R())), .3, .07, [255, 226, 92, 255]);
      return;
    }
    const a = t - hit; if (!o.visible) return;
    vel.y -= 22 * dt; o.position.addScaledVector(vel, dt); o.rotation.y += 15 * dt;
    if (!bounced) o.rotation.x -= 11 * dt;
    if (o.position.y < base) { // 철퍼덕
      o.position.y = base; if (!bounced) { bounced = true; o.rotation.x = 0; k.step(o.position.clone().setY(0), .8, 4); } vel.y *= -.3; vel.x *= .5; vel.z *= .5;
    }
    const s = a < .08 ? .35 : 1; o.scale.set(1 + (1 - s) * .5, s, 1 + (1 - s) * .5).multiplyScalar(a > 1.05 ? clamp(1 - (a - 1.05) / .15, .001) : 1);
    if (a > 1.2) { o.visible = false; k.burst(o.position.clone().setY(.05), 6, .6); }
  };
}

/* ===== 전단지: 바람이 먼저 불고 입간판이 덜컹, 얼굴에 찰싹 ===== */
export function flyerAfter(c) {
  const tick = flyerNow(c), L = c.look, k = kit(c), R = k.R, scraps = chunks(c, { geo: new THREE.PlaneGeometry(1, 1.25), gravity: .12, cap: 40 }); scraps.mesh.material.side = THREE.DoubleSide;
  const tilt = L.stand.map(p => p.rotation.x), x0 = L.x; let nw = 0, slapped = false, gust = false;
  return (dt, t) => {
    tick(dt, t); const on = L.on(); if (on < 0) return; const e = t - on, blow = smooth(0, .25, e) * (1 - smooth(1.4, 2, e));
    if (!gust) { gust = true; k.burst(V(x0 + .5, 0, 0), 7, .7); }
    L.stand.forEach((p, i) => { p.rotation.x = tilt[i] + Math.sin(t * 34) * .05 * blow; p.rotation.z = (.1 + Math.sin(t * 21) * .05) * blow; p.position.x = x0 + Math.sin(t * 27) * .025 * blow; });
    for (; blow > .1 && nw < t; nw = Math.max(nw, t - .05) + .022) k.wind.emit(V(x0 + .9, lerp(.15, 2.1, R()), (R() - .5) * 2.6), V(-lerp(8, 12, R()), (R() - .4) * .9, (R() - .5) * 1.4), .34, .05, [255, 255, 255, 190]);
    if (e > .45 && e < .9 && R() < dt * 22) scraps.emit(V(x0, lerp(.8, 1.5, R()), (R() - .5) * .5), V(-lerp(3, 6, R()), lerp(.8, 2.6, R()), (R() - .5) * 3), lerp(.9, 1.5, R()), lerp(.09, .15, R()), [[250, 246, 236], [240, 128, 60], [250, 246, 236]][Math.floor(R() * 3)], { spin: lerp(5, 11, R()), quat: new Q(R(), R(), R(), R()).normalize(), floor: .03, drag: .7 });
    const hit = L.cover(); if (hit < 0) return; const a = t - hit;
    if (!slapped) { slapped = true; const r = c.rider; k.star(r.p.clone().add(V(.15, 1.55, .35)), 1.7, .2); for (let i = 0; i < 8; i++) k.wind.emit(r.p.clone().add(V(0, 1.5, .2)), V(-2 + (R() - .5) * 5, (R() - .3) * 5, (R() - .5) * 4), .22, .06, [255, 238, 190, 255]); }
    const el = L.el(), keep = clamp((1.2 - a) / .3) * smooth(.04, .12, a); // 얼굴에 붙은 동안 바람에 파닥인다
    el.style.filter = 'drop-shadow(0 14px 22px rgba(30,20,10,.38))'; el.style.transform += ` skew(${Math.sin(t * 31) * 2.4 * keep}deg,${Math.sin(t * 23 + 1) * 1.5 * keep}deg) scale(${1 + .012 * Math.sin(t * 38) * keep},${1 - .03 * Math.abs(Math.sin(t * 19)) * keep})`;
  };
}

/* ===== 스카이댄서: 바람이 몸을 타고 오르고, 맞으면 출렁인다 ===== */
export function dancerAfter(c) {
  const tick = dancerNow(c), L = c.look, k = kit(c), R = k.R; let hit = false, at = -9, nw = 0;
  L.ds.forEach(d => {
    d.parts = d.seg.map(s => s.children.slice(0, 2).map(m => ({ m, s: m.scale.clone() })));
    d.hair = [-2, -1, 0, 1, 2].map(i => { const g = new THREE.Group(); g.position.set(i * .07, 1.04, 0); d.seg[4].add(g); prim(g, CUBE, d.mat, V(0, .13, 0), V(.1, .3, .03)); g.i = i; return g; });
    d.ribbon = d.arms.map(list => [-1, 0, 1].map(i => { const g = new THREE.Group(); g.position.set(0, .56, i * .05); list[2].add(g); prim(g, CUBE, d.mat, V(0, .15, 0), V(.03, .32, .045)); g.i = i; return g; }));
  });
  return (dt, t) => {
    tick(dt, t); const r = c.rider, d0 = L.ds[0], a = t - at;
    L.ds.forEach((d, n) => {
      d.parts.forEach((list, i) => list.forEach(q => { const w = 1 + .085 * Math.sin(t * 9 - i * 1.25 + n); q.m.scale.set(q.s.x * w, q.s.y * (q.s.x === q.s.y ? w : 1), q.s.z * w); }));
      d.hair.forEach(g => g.rotation.set(Math.sin(t * 13 + g.i) * .35, 0, g.i * -.34 + Math.sin(t * 17 + g.i * 1.3) * .3));
      d.ribbon.forEach(l => l.forEach(g => g.rotation.set(g.i * .4 + Math.sin(t * 19 + g.i) * .35, 0, Math.sin(t * 15 + g.i * 2) * .5)));
    });
    for (; nw < t; nw = Math.max(nw, t - .05) + .045) { const d = L.ds[Math.floor(R() * 3)], q = radial(R(), 1); k.wind.emit(d.g.position.clone().addScaledVector(q, .42).setY(.5), q.multiplyScalar(.5).setY(lerp(3.5, 6, R())), .26, .045, [255, 255, 255, 170]); }
    if (!hit && L.hit()) { hit = true; at = t; const p = r.p.clone().lerp(V(1.3, 0, 4), .4).setY(1.15); k.impact(p, 2.6); k.burst(d0.g.position.clone(), 6, .8); }
    if (a < 1.6) { const w = Math.exp(-2.6 * a); d0.seg.forEach((s, i) => { s.rotation.x += Math.sin(a * 17 - i * .7) * .3 * w; s.rotation.z += Math.cos(a * 14 - i * .7) * .24 * w; }); } // 맞은 뒤에는 멀어질 때까지 판정이 없어 자세를 바꿔도 된다
  };
}

/* ===== 오리 떼: 뒤뚱거림, 놀라 파닥임, 부딪힐 때 깃털 ===== */
export function ducksAfter(c) {
  const list = [], k = kit(c), R = k.R, mark = alarm(c, .62), WHITE = [[255, 255, 252], [246, 240, 222], [255, 226, 150]]; c.focus = V(); let hit = -9, crashed = false, seen = -1;
  for (let i = 0; i < 10; i++) { const a = new Actor(c, 'Duck', { clip: 'Run' }); a.p.set(8 + i * 1.1, 0, 0); a.face(V(-1, 0, 0)); a.show(false); a.born = -1; a.step = 0; a.flap = 0; list.push(a); }
  const feathers = (p, n, v) => { for (let i = 0; i < n; i++) k.feather.emit(p, V(R() - .5, R() * .7, R() - .5).normalize().multiplyScalar(v * lerp(.6, 1.4, R())), lerp(.9, 1.7, R()), lerp(.12, .2, R()), WHITE[i % 3], { quat: new Q(R(), R(), R(), R()).normalize(), spin: lerp(3, 7, R()), drag: 1.9, floor: .03 }); };
  return (dt, t) => {
    const r = c.rider, lead = list.find(a => a.o.visible);
    if (lead && seen < 0 && Math.abs(r.p.z) < 7) seen = t; if (lead) mark(lead.p.clone().setY(1.15), seen < 0 ? -1 : t - seen, .8);
    list.forEach((a, i) => {
      a.p.x -= 2.6 * dt; const was = a.o.visible; a.show(a.p.x < 9.6 && a.p.x > -9.6); if (!a.o.visible) { if (was) k.step(a.p, .6, 3); return; }
      if (a.born < 0) { a.born = t; k.step(a.p, .6, 3); }
      const near = r.state === 'run' && dist(a.p, r.p) < 2.6 || t - hit < 1.3, w = t * 13 + i * .9; a.flap = lerp(a.flap, near ? 1 : 0, 1 - Math.exp(-10 * dt));
      a.body.scale.setScalar(pop((t - a.born) / .25)); a.body.rotation.z = Math.sin(w) * .13; a.body.rotation.y = Math.sin(w) * .1; a.body.position.y = Math.abs(Math.sin(w)) * .035 + a.flap * Math.abs(Math.sin(t * 11 + i * 1.7)) * .34; a.body.rotation.x = -a.flap * .25; a.play('Run', 1 + a.flap * 1.4, .1);
      const n = Math.floor(w / Math.PI); if (n !== a.step) { a.step = n; if (n % 2) k.step(a.p.clone().add(V(.1, 0, 0)), .34, 1); if (a.flap > .5 && R() < .25) feathers(a.p.clone().setY(.5), 1, 1.4); }
      if (!crashed && r.state === 'run' && dist(a.p, r.p) < .75) { crashed = true; hit = t; k.impact(r.p.clone().setY(.75), 2.4); feathers(a.p.clone().setY(.5), 20, 3.2); r.crash(V(0, 15.6, -18.8)); }
    });
  };
}

/* ===== 닭 떼: 깃털과 함께 등장, 달리는 먼지, 머리에 앉아 파닥이다 흩어짐 ===== */
export function chickensAfter(c) {
  const list = [], E = c.random, k = kit(c), R = k.R, mark = alarm(c, .7), COL = [[255, 255, 255], [250, 236, 214], [226, 120, 70]]; let t0 = -1;
  for (let i = 0; i < 4; i++) { const a = new Actor(c, 'Chicken', { clip: 'Run_Flap' }); a.show(false); list.push(a); }
  const feathers = (p, n, v) => { for (let i = 0; i < n; i++) k.feather.emit(p, V(R() - .5, R() * .8, R() - .5).normalize().multiplyScalar(v * lerp(.6, 1.4, R())), lerp(.9, 1.7, R()), lerp(.12, .21, R()), COL[i % 3], { quat: new Q(R(), R(), R(), R()).normalize(), spin: lerp(3, 7, R()), drag: 1.9, floor: .03 }); };
  return (dt, t) => {
    const r = c.rider; if (t0 < 0 && t > .5) { t0 = t; list.forEach((a, i) => { const d = radial(i, 4); a.p.set(d.x * .7 + 2.5, 0, r.p.z + 20 + d.z * .7); a.show(true); a.nd = 0; a.squash = -9; feathers(a.p.clone().setY(.6), 5, 2.4); }); k.poof(V(2.5, 0, r.p.z + 20), .9, 1.1); }
    if (t0 < 0) return; let n = 0; const first = list.find(a => !a.gone && a.at === undefined); if (first) mark(first.p.clone().setY(1.35), t - t0, 1);
    list.forEach((a, i) => {
      if (a.gone) return;
      if (a.at === undefined) {
        const d = flat(r.p).sub(flat(a.p)), l = d.length(); d.normalize(); if (E() < dt * 2.5) a.zig = (E() - .5) * 1.1; d.applyAxisAngle(V(0, 1, 0), l > 2 ? a.zig || 0 : 0);
        a.face(d); a.p.addScaledVector(d, 6.5 * dt); const w = t * 15 + i * 1.4;
        a.body.scale.setScalar(pop((t - t0) / .25)); a.body.position.y = Math.abs(Math.sin(w)) * .16; a.body.rotation.x = .16 + Math.sin(w * 2) * .06; a.body.rotation.z = Math.sin(w) * .13;
        if (t > a.nd) { a.nd = t + .09; k.step(a.p.clone().addScaledVector(d, -.25), .5, 1, d.clone().multiplyScalar(-1.2)); if (R() < .16) feathers(a.p.clone().setY(.5), 1, 1.2); }
        if (l < .6) { a.at = a.squash = t; a.body.rotation.set(0, 0, 0); a.body.position.y = 0; const p = r.p.clone().setY(1.9); feathers(p, 8, 2.6); k.star(p, 1.25, .18); }
      } else {
        const d = radial(i, 4), q = t - a.at, left = 2.5 + i * 1.5 - q; a.p.set(r.p.x + d.x * .25, r.p.y + 1.72, r.p.z + d.z * .25); a.face(d); n++;
        const land = q < .28 ? Math.sin(q / .28 * Math.PI) * .3 : 0, w = t * 9 + i * 2; a.body.scale.set(1 + land * .6, 1 - land, 1 + land * .6); a.body.position.y = Math.abs(Math.sin(w)) * .07; a.body.rotation.z = Math.sin(w) * .16; a.body.rotation.x = Math.max(0, Math.sin(t * 6 + i * 1.9)) * .42; // 콕콕 쪼기
        if (R() < dt * 1.6) feathers(a.p.clone().setY(a.p.y + .3), 1, 1.3);
        if (left < 0) { a.gone = true; a.show(false); const p = a.p.clone().setY(a.p.y + .25); feathers(p, 12, 3); for (let j = 0; j < 5; j++) k.dust.puff(p, V(R() - .5, R() - .3, R() - .5).normalize().multiplyScalar(2), lerp(.3, .55, R()), lerp(.35, .6, R()), [250, 248, 240], { drag: 4 }); }
      }
    });
    if (r.state === 'run') { r.target = V(0, 0, n ? 7 * .3 : 7); r.p.y = n ? Math.abs(Math.sin(t * Math.PI / 1.4)) * .35 : 0; }
  };
}

/* ===== 비둘기 떼: 깃털 날림, 사방에서 덮쳐 왔다가 흩어진다 ===== */
const plume = 'data:image/svg+xml,' + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 40 100"><path d="M20 2C38 22 36 62 21 84L20 98 18 84C4 60 3 22 20 2Z" fill="#eceff4" stroke="#5d6675" stroke-width="3"/><path d="M20 14V96" stroke="#8c95a5" stroke-width="2.5"/></svg>');
export function flockAfter(c) {
  const birds = []; for (let i = 0; i < 8; i++) birds.push(new Actor(c, 'Pigeon', { clip: 'Fly', speed: 1.3 })); c.focus = V(0, .6, 0);
  const E = c.random, k = kit(c), R = k.R, icons = [], plumes = []; let hit = -1, nf = 0;
  return (dt, t) => {
    const cx = Math.sin((t - 1.2) * .8) * 2.5, r = c.rider, a = t - hit, spread = hit < 0 ? 0 : Math.sin(clamp(a / 1.6) * Math.PI) * 1.3;
    birds.forEach((b, i) => {
      const ph = t * 1.4 * (.8 + i * .07) + i * Math.PI * .25, e = EU(25 + i * 23, i * 47, i * 31), ra = 1.45 * (.65 + .35 * (i % 3) / 2) * (1 + spread);
      const p = V(Math.cos(ph), Math.sin(ph), 0).applyEuler(e).multiplyScalar(ra), g = V(-Math.sin(ph), Math.cos(ph), 0).applyEuler(e); b.p.set(cx + p.x, Math.max(.3, 1.5 + p.y + Math.sin(t * 7 + i) * .06), p.z); b.face(g); b.body.rotation.z = Math.sin(ph * 1.3 + i) * .35; b.body.rotation.x = -g.y * .5;
    });
    if (t > nf) { nf = t + .16; k.feathers(birds[Math.floor(R() * 8)].p.clone(), 1, .8); }
    if (hit < 0 && Math.hypot(r.p.x - cx, r.p.z) < 1.8) {
      hit = t; k.feathers(r.p.clone().setY(1.3), 26, 3.4); k.ring(r.p, 2.4, .35); for (let i = 0; i < 14; i++) k.wind.emit(r.p.clone().setY(1.2), V(R() - .5, R() - .3, R() - .5).normalize().multiplyScalar(lerp(5, 8, R())), .28, .06, [255, 255, 255, 230]);
      for (let i = 0; i < 48; i++) { const e = img('/Assets/_Game/Art/UI/PigeonFlockIcon.png', 'object-fit:contain;'); c.overlay.append(e); icons.push({ e, x: (i % 9 + lerp(.1, .9, E())) / 9, y: (Math.floor(i / 9) + lerp(.1, .9, E())) / 6, d: i % 2 ? -1 : 1, v: lerp(.245, .49, E()), s: lerp(.45, .65, E()), ph: E() * 6.28, a: lerp(-15, 15, E()) }); }
      for (let i = 0; i < 16; i++) { const e = img(plume, ''); c.overlay.append(e); plumes.push({ e, x: R(), y: -R() * .9, s: lerp(.05, .1, R()), v: lerp(.22, .42, R()), ph: R() * 6.28 }); }
    }
    if (hit < 0) return;
    const left = 3 - a, W = c.overlay.clientWidth || 1, H = c.overlay.clientHeight || 1, out = smooth(.28, 0, left); if (left <= 0) { c.overlay.replaceChildren(); icons.length = plumes.length = 0; }
    icons.forEach((q, i) => { // 들어올 때는 화면 밖에서 커지며 덮치고, 나갈 때는 바깥으로 흩어진다(가리는 시간과 양은 같다)
      const s = H * q.s, pad = s / W * .6, k2 = pop(clamp((a - (i % 8) * .012) / .13)); q.x += q.d * q.v * dt; if (q.x > 1 + pad) q.x = -pad; else if (q.x < -pad) q.x = 1 + pad;
      const dx = q.x - .5, dy = q.y - .5, m = 1 + (1 - Math.min(1, k2)) * 1.4 + out * 2.6, flap = Math.sin(t * 24 + q.ph);
      q.e.style.width = q.e.style.height = s + 'px'; q.e.style.left = (.5 + dx * m) * W - s / 2 + 'px'; q.e.style.top = (1 - (.5 + dy * m) - Math.sin(t * 5 + q.ph) * .025) * H - s / 2 + 'px'; q.e.style.transform = `rotate(${-q.a + flap * 4}deg) scale(${q.d * k2 * (1 + flap * .03)},${k2 * (1 - flap * .1)})`;
    });
    plumes.forEach(q => { q.y += q.v * dt; const h = q.s * H * 2; q.e.style.height = h + 'px'; q.e.style.left = (q.x + Math.sin(t * 2.6 + q.ph) * .05) * W + 'px'; q.e.style.top = q.y * H + 'px'; q.e.style.opacity = 1 - out; q.e.style.transform = `rotate(${Math.sin(t * 2.6 + q.ph) * 70 + 40}deg)`; });
  };
}
