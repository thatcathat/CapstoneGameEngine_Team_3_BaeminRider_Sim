// 길 위 사물 사건: 맨홀·소화전·바나나·진흙·타이어·등껍질·전단지·스카이댄서
import { THREE, V, lerp, clamp, smooth, rad, curve, noise1, Actor, Particles, TEX, SIZE_STEAM, texture } from './core.js';

export const C = (r, g, b) => new THREE.Color().setRGB(r, g, b, THREE.SRGBColorSpace);
export const std = (r, g, b, o = {}) => new THREE.MeshStandardMaterial({ color: C(r, g, b), roughness: .75, ...o });
export const SPHERE = new THREE.SphereGeometry(.5, 24, 16), CUBE = new THREE.BoxGeometry(1, 1, 1), CYL = new THREE.CylinderGeometry(.5, .5, 2, 20);
export function prim(parent, geo, mat, p = V(), s = V(1, 1, 1)) { const m = new THREE.Mesh(geo, mat); m.position.copy(p); m.scale.copy(s); m.castShadow = m.receiveShadow = true; parent.add(m); return m; }
export const flat = v => V(v.x, 0, v.z), dist = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);
export const EU = (x, y, z) => new THREE.Euler(rad(x), rad(y), rad(z), 'YXZ');
export const img = (src, css) => { const e = new Image(); e.src = src; e.style.cssText = 'position:absolute;' + css; return e; };
export const radial = (i, n) => V(Math.cos(i / n * Math.PI * 2), 0, Math.sin(i / n * Math.PI * 2));

/* ===== 맨홀 ===== */
export function manholeNow(c) {
  const lid = new Actor(c, 'Manhole'); lid.p.y = .01; c.focus = V();
  const steam = new Particles(c, { map: TEX.steam, size: SIZE_STEAM, gravity: -.1, cap: 32 });
  const dust = new Particles(c, { map: TEX.steam, size: SIZE_STEAM, cap: 48 });
  const seep = new Particles(c, { map: TEX.steam, size: SIZE_STEAM, gravity: -.09, cap: 64 });
  const hole = prim(c.group, new THREE.CircleGeometry(.78, 40), std(.055, .061, .065), V(0, .03, 0)); hole.rotation.x = -Math.PI / 2; hole.visible = false;
  let hit = -1, next = 0, armed = true;
  return (dt, t) => {
    const r = c.rider, near = Math.hypot(r.p.x, r.p.z);
    if (armed && near < .75 && r.p.y < .3) {
      armed = false; hit = t; r.crash(V(0, 24, 13 + 1.25 * 7)); hole.visible = true;
      for (let i = 0; i < 8; i++) { const d = radial(i, 8), k = (i * 3 % 8) / 7; steam.emit(d.clone().multiplyScalar(.16).add(V(0, .14, 0)), d.clone().multiplyScalar(lerp(.38, 1.05, k)).add(V(0, lerp(3.3, 5.5, k), 0)), lerp(.3, .56, k), lerp(.52, .86, k), [185, 219, 225, 230]); }
      for (let i = 0; i < 15; i++) { const d = radial(i, 15), k = (i * 7 % 15) / 14; dust.emit(d.clone().multiplyScalar(.68).add(V(0, .14, 0)), d.clone().multiplyScalar(lerp(1.45, 2.3, k)).add(V(0, .21, 0)), lerp(.28, .58, k), lerp(.39, .64, k), [197, 185, 161, 185]); }
    }
    const a = hit < 0 ? 9 : (t - hit) / .6;
    if (a < 1) { const l = 4 * a * (1 - a); lid.p.set(-.18 * a * l, .01 + 1.25 * l, .13 * l); lid.o.rotation.copy(EU(-52 * l, 20 * l, 18 * l)); return; }
    lid.p.set(0, .01, 0); lid.o.rotation.set(0, 0, 0); hole.visible = false;
    if (!armed || near > 12) return;
    const w = Math.max(0, Math.sin(t * 3.4)) * Math.sin(t * 25); lid.p.y = .01 + .014 * Math.abs(w); lid.o.rotation.x = rad(w * 1.4);
    if (t < next) return; next = t + .33;
    const n = V(Math.cos(t * 2.8), 0, Math.sin(t * 2.8)); seep.emit(n.clone().multiplyScalar(.66).add(V(0, .06, 0)), n.clone().multiplyScalar(.21).add(V(0, .63, 0)), .53, .34, [220, 232, 229, 155]);
  };
}

/* ===== 소화전 ===== */
export function hydrantNow(c) {
  const h = new Actor(c, 'Hydrant'); c.focus = V(); const top = h.size.y - .08, secs = .8;
  const ps = new Particles(c, { mode: 'mesh', gravity: 2.15, cap: 112, color: C(.16, .76, .93), roughness: .35, size: curve([[0, .77], [.13, 1], [.57, .76], [1, 0]]) });
  const wave = (pr, n) => {
    for (let i = 0; i < n; i++) {
      const k = ((i * 13 + Math.round(pr * 43)) % 31) / 30, a = i * 2.399963 + pr * 7, d = V(-Math.cos(a), 0, Math.sin(a)), g = i % 3 === 0, w = g ? lerp(.27, .53, k) : lerp(.075, .23, k);
      ps.emit(V(0, top, 0).addScaledVector(d, .11), V(0, lerp(4, 9.2, k), 1.35).addScaledVector(d, lerp(.55, g ? 2.7 : 4.1, 1 - k)), Math.min(lerp(.37, .66, k), secs * (1 - pr)), V(w * .86, w, w * (g ? 1.55 : 1.28)));
    }
  };
  let hit = -1, done = 0;
  return (dt, t) => {
    const r = c.rider; if (hit < 0 && r.p.z > -.75) { hit = t; r.crash(V(0, 30, 7)); wave(0, 31); }
    if (hit >= 0) { const p = (t - hit) / secs; if (p >= done + .09 && p <= .54) { done = p; wave(p, 12); } }
  };
}

/* ===== 바나나 ===== */
export function peel(c, p) {
  const reach = [0, .14, .34, .5], h = [.19, .1, .065, .09], w = [.035, .11, .085, .005], vs = [], ix = [];
  for (let l = 0; l < 3; l++) for (let r = 0; r < 4; r++) for (let x = 0; x < 3; x++) {
    const q = V((x - 1) * w[r], h[r] + (x === 1 ? .025 : 0), reach[r]).applyAxisAngle(V(0, 1, 0), l * Math.PI * 2 / 3); vs.push(q.x, q.y, q.z);
    if (r < 3 && x < 2) { const i = l * 12 + r * 3 + x; ix.push(i, i + 3, i + 4, i, i + 4, i + 1); }
  }
  const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(vs, 3)); g.setIndex(ix); g.computeVertexNormals();
  const o = new THREE.Group(); o.position.copy(p); c.group.add(o); const y = std(.98, .85, .25, { side: THREE.DoubleSide });
  prim(o, g, y); prim(o, CYL, y, V(0, .23, 0), V(.07, .08, .07)); return o;
}
export function bananaNow(c) {
  const o = peel(c, V()); c.focus = V(); let hit = false;
  return () => { const r = c.rider; if (!hit && r.p.z > -.4) { hit = true; o.visible = false; r.crash(V(0, 5.5, 7 * .6)); } };
}

/* ===== 진흙 ===== */
export function mudNow(c) {
  const W = 2.2, HL = 8, rows = 64, across = 8, cap = Math.min(W * .65, HL * .55), vs = [], uv = [], ix = [];
  const es = (z, p) => .86 + .1 * Math.sin(z * 1.6 + p) + .04 * Math.sin(z * 3.9 + p * .7);
  for (let i = 0; i <= rows; i++) {
    const z = lerp(-HL, HL, i / rows), q = clamp((HL - Math.abs(z)) / cap), ro = Math.sqrt(1 - (1 - q) ** 2), l = -W * ro * es(z, 1), r = W * ro * es(z, 3.7);
    for (let j = 0; j <= across; j++) { const x = lerp(l, r, j / across); vs.push(x, 0, z); uv.push(x / (2 * W) + .5, i / rows); if (i < rows && j < across) { const k = i * (across + 1) + j; ix.push(k, k + across + 1, k + 1, k + 1, k + across + 1, k + across + 2); } }
  }
  const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(vs, 3)); g.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2)); g.setIndex(ix); g.computeVertexNormals();
  const m = new THREE.Mesh(g, new THREE.MeshStandardMaterial({ map: texture('Assets/_Game/Art/Roads/WetMud.png'), roughness: .48, side: THREE.DoubleSide })); m.position.y = .03; m.receiveShadow = true; c.group.add(m); c.focus = V();
  const red = std(.9, .25, .12), white = std(.95, .93, .88), dark = std(.12, .12, .13);
  for (const e of [-1, 1]) for (const s of [-1, 1]) {
    const b = new THREE.Group(); b.position.set(s * W * .55, 0, e * (HL + .3)); b.rotation.y = -rad(e * s * 8); c.group.add(b); prim(b, CUBE, red, V(0, .73, 0), V(1.45, .3, .1));
    for (const x of [-.52, .52]) { prim(b, CUBE, red, V(x, .34, 0), V(.09, .62, .085)); prim(b, CUBE, dark, V(x, .025, 0), V(.22, .05, .29)); }
    for (const x of [-.48, -.16, .16, .48]) for (const k of [-1, 1]) { const q = prim(b, CUBE, white, V(x, .73, k * .052), V(.105, .285, .006)); q.rotation.z = k * .576; }
  }
  return () => { const r = c.rider; r.target = V(0, 0, Math.abs(r.p.z) < HL ? 3.5 : 7); };
}

/* ===== 타이어 ===== */
export function tireNow(c) {
  const a = new Actor(c, 'Tire', { centre: true }), thin = Math.min(a.size.x, a.size.y, a.size.z);
    if (a.size.y === thin) a.holder.rotation.z = Math.PI / 2; else if (a.size.z === thin) a.holder.rotation.y = Math.PI / 2;
  a.p.set(-6.6, .585, 5); c.focus = V(-2, 0, 4);
  const lamp = prim(c.group, CUBE, std(1, .65, .08), V(-6.6, 1.6, 5), V(.25, .3, .25)); lamp.visible = false;
  let v = 0, dir = null; a.face(V(1, 0, -.35));
  return (dt, t) => {
    const r = c.rider; if (a.gone || t < .5) return;
    if (t < 1.3) { lamp.visible = Math.floor((t - .5) / .1) % 2 === 0; return; } lamp.visible = false;
    if (!dir) { dir = V(r.p.x, 0, r.p.z + 5).sub(flat(a.p)).normalize(); a.face(dir); }
    v = Math.min(7, v + 5 * dt); a.p.addScaledVector(dir, v * dt); a.body.rotation.x += v / .585 * dt;
    if (r.state === 'run' && dist(a.p, r.p) < .9) { a.gone = true; a.show(false); r.crash(dir.clone().multiplyScalar(20).add(V(0, 13, 0))); }
    if (Math.abs(a.p.x) > 8) { a.gone = true; a.show(false); }
  };
}

/* ===== 등껍질 ===== */
export function shellsNow(c) {
  const list = [], origin = V(0, 0, 16); c.focus = V(0, 0, 8); let on = false;
  for (let i = 0; i < 8; i++) { const a = new Actor(c, 'Shell'); a.show(false); list.push(a); }
  return (dt, t) => {
    const r = c.rider;
    if (!on && t > .6) { on = true; list.forEach((a, i) => { const g = rad(lerp(-22.5, 22.5, i / 7)); a.dir = V(Math.sin(g), 0, -Math.cos(g)); a.p.copy(origin); a.show(true); }); }
    if (on) list.forEach(a => {
      if (!a.o.visible) return; a.p.addScaledVector(a.dir, 12 * dt); if (dist(a.p, origin) > 35) a.show(false);
      if (r.state === 'run' && dist(a.p, r.p) < .95) { a.show(false); r.crash(a.dir.clone().multiplyScalar(7).add(V(0, 6.75, 0))); }
    });
  };
}

/* ===== 전단지 ===== */
export function flyerNow(c) {
  const src = 'Assets/_Game/Art/UI/FlyerPrototype.png', x0 = 1.28, orange = std(.93, .45, .16); c.focus = V(0, .2, 0); const stand = [];
  for (const s of [-1, 1]) { const p = prim(c.group, CUBE, orange, V(x0, .73, s * .22), V(1.02, 1.36, .055)); p.rotation.x = s * -.297; stand.push(p); const q = prim(p, new THREE.PlaneGeometry(.86, .9), new THREE.MeshStandardMaterial({ map: texture(src) }), V(0, 0, s * .56)); if (s < 0) q.rotation.y = Math.PI; }
  const papers = [0, 1, 2].map(i => { const m = prim(c.group, new THREE.PlaneGeometry(.62, .78), new THREE.MeshStandardMaterial({ map: texture(src), side: THREE.DoubleSide, transparent: true })); m.scale.setScalar(1 - .06 * i); m.visible = false; return m; });
  let on = -1, cover = -1, el; c.look = { stand, x: x0, on: () => on, cover: () => cover, el: () => el };
  return (dt, t) => {
    const r = c.rider; if (on < 0 && r.p.z > -5.5) on = t; if (on < 0) return; const e = t - on;
    papers.forEach((m, i) => {
      if (m.done) return; m.visible = true; const rel = .6 + i * .12, start = V(x0 - .035 * i, 1.48 - .045 * i, .13 * (i - 1));
      if (e < rel) { const k = e / rel, s = Math.sin(k * Math.PI); m.position.copy(start).add(V(0, -.13 * (1 - k) + .22 * s, .07 * s * Math.sin(k * 12 + i))); m.rotation.copy(EU(19 * s * Math.sin(k * 14 + i), 35 * (1 - k), 12 * s)); return; }
      const a = (e - rel) / .9, u = a + .13 * Math.sin(Math.min(a, 1) * Math.PI); m.position.set(lerp(start.x, -2.2, u), 1.25 + .35 * Math.sin(Math.min(1, u) * Math.PI) - Math.max(0, u - .7) * .7, start.z + u * lerp(-1.2, 1.2, i / 2));
      if (m.position.y < .03) { m.done = true; m.visible = false; }
      const b = a * (12 + i) + i * 1.6; m.rotation.copy(EU(25 * Math.sin(b), -34 - 29 * Math.sin(b * .63), 16 * Math.sin(b * .89 + .43)));
      if (cover < 0 && i === 1 && a > .45) { cover = t; m.done = true; m.visible = false; el = img('/' + src, 'left:50%;top:50%;'); c.overlay.append(el); }
    });
    if (cover < 0) return;
    const left = 1.2 - (t - cover), W = c.overlay.clientWidth, H = c.overlay.clientHeight, en = smooth(0, 1, (1.2 - left) / .1), pe = smooth(0, 1, 1 - clamp(left / .3)); c.overlay.style.perspective = '900px';
    el.style.width = Math.min(W * .58, H * .81) + 'px'; el.style.opacity = left <= 0 ? 0 : 1 - clamp((pe - .69) / .31);
    el.style.transform = `translate(-50%,-50%) translate(${W * (.54 * (1 - en) - .17 * pe)}px,${-H * (.07 * (1 - en) - .56 * pe)}px) rotateX(${62 * pe}deg) rotateY(${32 * pe}deg) rotateZ(${-(9 + 19 * (1 - en) + 21 * pe)}deg) scale(${1.12 - .12 * en - .14 * pe},${1.1 - .1 * en - .38 * pe})`;
  };
}

/* ===== 스카이댄서 ===== */
export function dancer(c, p, colour, seed) {
  const g = new THREE.Group(); g.position.copy(p); c.group.add(g); const m = std(...colour, { roughness: .6 }), face = std(.06, .06, .08), seg = [], arms = [[], []];
  prim(g, CUBE, std(.22, .24, .27), V(0, .25, 0), V(.7, .5, .7)); let at = g, y = .5;
  for (let i = 0; i < 5; i++) {
    const s = new THREE.Group(); s.position.y = y; at.add(s); const w = [.66, .625, .591, .556, .522][i]; prim(s, CYL, m, V(0, .3, 0), V(w, .3, w)); prim(s, SPHERE, m, V(), V(w, w, w)); seg.push(s);
    if (i === 2) [1, -1].forEach((side, k) => {
      let pa = s, off = V(side * .3, 0, 0);
      for (let j = 0; j < 3; j++) { const q = new THREE.Group(); q.position.copy(off); pa.add(q); const u = [.2, .185, .17][j]; prim(q, CYL, m, V(0, .25, 0), V(u, .25, u)); prim(q, SPHERE, m, V(), V(u, u, u)); if (j === 2) prim(q, SPHERE, m, V(0, .5, 0), V(.22, .22, .22)); arms[k].push(q); pa = q; off = V(0, .5, 0); }
    });
    at = s; y = .6;
  }
  const h = prim(at, SPHERE, m, V(0, .78, 0), V(.6, .6, .6)); prim(h, SPHERE, face, V(-.18, .1, .44), V(.16, .16, .16)); prim(h, SPHERE, face, V(.18, .1, .44), V(.16, .16, .16)); prim(h, CUBE, face, V(0, -.17, .45), V(.38, .08, .06));
  const pose = t => {
    const f = (t + seed) % 5, fold = f < 1.1 ? Math.sin(f / 1.1 * Math.PI) * 40 : 0;
    seg.forEach((s, i) => { const L = 60 * (i + 1) / 5, q = t * 1.5 - i * .22; s.rotation.copy(EU((noise1(seed, q + 50) * 2 - 1) * L + (i === 1 ? fold : 0), 0, (noise1(seed + 9, q + 57.1) * 2 - 1) * L)); });
    arms.forEach((list, k) => list.forEach((s, j) => { const q = t * 3 - j * .22 + 50, a = noise1(seed + 20 + k * 11, q) * 2 - 1, b = noise1(seed + 25 + k * 11, q * .7) * 2 - 1, d = k ? 1 : -1; s.rotation.copy(j ? EU(b * 36, 0, d * a * 60) : EU(b * 60, 0, d * (80 + a * 120))); }));
  };
  return { g, pose, seg, arms, mat: m };
}
export function dancerNow(c) {
  const ds = [dancer(c, V(1.3, 0, 4), [.9, .1, .08], 3), dancer(c, V(-5, 0, 11), [1, .82, .05], 11), dancer(c, V(5, 0, 14), [.1, .35, .95], 17)]; ds.forEach(d => d.g.rotation.y = Math.PI); c.focus = V(1.3, .8, 4); let hit = false; c.look = { ds, hit: () => hit };
  return (dt, t) => { ds.forEach(d => d.pose(t)); const r = c.rider; if (!hit && r.p.z > 3) { hit = true; r.crash(flat(r.p).sub(V(1.3, 0, 4)).normalize().multiplyScalar(8).add(V(0, 6.5, 0))); } };
}
