// 재난·차량 사건: 크리퍼·UFO·이사 트럭·공룡·운석·차량 충돌·펀치
import { THREE, V, lerp, clamp, smooth, rad, curve, noise1, Actor, Particles, TEX } from './core.js';
import { C, std, SPHERE, CUBE, CYL, prim, flat, dist, radial } from './events-street.js';

/* 공용: 차량 충돌 파편 12개 */
function vehicleFlecks(c) {
  const ps = new Particles(c, { mode: 'stretch', gravity: .2, cap: 48 });
  return (point, dir) => {
    const h = flat(dir).normalize(), side = V(h.z, 0, -h.x);
    for (let i = 0; i < 12; i++) {
      const s = i / 11 * 2 - 1, r = (i * 7 % 12) / 11;
      ps.emit(point.clone().addScaledVector(side, s * .23).add(V(0, .11, 0)), h.clone().multiplyScalar(lerp(3.4, 6.4, r)).addScaledVector(side, s * 3.1).add(V(0, lerp(.4, 1.35, r), 0)), lerp(.3, .46, 1 - r), lerp(.1, .17, r), i % 3 ? [218, 135, 67, 255] : [255, 200, 112, 255]);
    }
  };
}

/* ===== 크리퍼 ===== */
export function creeperNow(c) {
  const a = new Actor(c, 'creeper'); a.p.set(1.5, 0, 12); a.eachMaterial(m => { m.base = m.color.clone(); });
  const spots = [[1, 0, 0], [.764, .33, .555], [.253, .573, .779], [-.309, 0, .951], [-.764, .33, .555], [-.819, .573, 0], [-.809, 0, -.588], [-.292, .33, -.898], [.253, .573, -.779], [.809, 0, -.588]];
  const balls = spots.map((p, i) => { const b = prim(c.group, SPHERE, i % 2 ? std(.35, .35, .34) : std(.93, .93, .9)); b.d = V(...p); b.visible = false; return b; });
  let fuse = -1, boom = -1; const at = V();
  return (dt, t) => {
    const r = c.rider;
    if (boom < 0) {
      const d = flat(r.p).sub(flat(a.p)), l = d.length(); a.turn(d, 8 * dt);
      if (fuse < 0) { a.p.addScaledVector(d.normalize(), 5.5 * dt); if (l < 2.2) fuse = t; return; }
      const k = t - fuse, w = Math.floor(k / .125) % 2; r.target = V(0, 0, 1.5); a.eachMaterial(m => { m.color.copy(m.base).multiplyScalar(w ? 1 : .12); m.emissive.setScalar(w ? .55 : 0); }); a.body.scale.setScalar(1 + .25 * k);
      if (k > 1) { boom = t; a.show(false); at.copy(a.p); c.focus = at.clone(); r.crash(flat(r.p).sub(at).normalize().multiplyScalar(16).add(V(0, 10, 0))); }
      return;
    }
    const k = (t - boom) / .8; balls.forEach(b => { b.visible = k < 1; b.position.copy(b.d).multiplyScalar(4.5 * .75 * k).add(at).add(V(0, .8, 0)); b.scale.setScalar(2.2 * Math.sin(clamp(k * 1.05) * Math.PI)); });
  };
}

/* ===== UFO ===== */
export function ufoNow(c) {
  const g = new THREE.Group(); c.group.add(g); const hull = std(.23, .31, .38, { roughness: .35, metalness: .4 }), dome = std(.17, .8, .66, { emissive: C(.1, .5, .4), roughness: .2 }), lamp = std(.6, 1, .8, { emissive: C(.5, 1, .7), emissiveIntensity: 1.4 });
  prim(g, SPHERE, hull, V(), V(6, .85, 6)); prim(g, SPHERE, dome, V(0, .45, 0), V(2.7, 1.6, 2.7)); prim(g, CYL, dome, V(0, -.45, 0), V(1.1, .1, 1.1));
  const ring = new THREE.Group(), lamps = []; g.add(ring); for (let i = 0; i < 10; i++) lamps[i] = prim(ring, SPHERE, lamp, radial(i, 10).multiplyScalar(2.65).add(V(0, .05, 0)), V(.32, .32, .32));
  const beamMat = foot => new THREE.ShaderMaterial({
    uniforms: { t: { value: 0 }, k: { value: 0 }, s: { value: 0 } }, transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending,
    vertexShader: `#include <common>
      varying vec2 u; void main(){ u=uv; vec3 transformed=position;
      #include <project_vertex>
      }`,
    fragmentShader: `uniform float t,k,s; varying vec2 u; void main(){ float a;
      ${foot ? 'float r=length(u*2.-1.); a=(clamp(1.-r,0.,1.)*.45+exp(-abs(r-.87)*55.))*(1.-smoothstep(.97,1.,r));'
        : 'a=(.82+.18*sin(u.y*30.-t*7.))*(.86+.14*sin(u.x*37.7+t*.8))*smoothstep(0.,.04,u.y)*(1.-smoothstep(.85,1.,u.y));'}
      vec3 c=mix(vec3(.25,1.,.75),vec3(.9,1.65,1.25),k)*(1.+k*.12*sin(t*mix(5.,14.,k))); gl_FragColor=vec4(c,.24*clamp(a*s,0.,1.)); // 유니티는 선형 공간에서 더하므로 sRGB 변환 없이 더해야 밝기가 비슷하다
      }`,
  });
  const bg = new THREE.CylinderGeometry(.35, 1, 1, 40, 12, true); bg.translate(0, .5, 0); const fg = new THREE.PlaneGeometry(2, 2); fg.rotateX(-Math.PI / 2);
  const beam = new THREE.Mesh(bg, beamMat(false)), foot = new THREE.Mesh(fg, beamMat(true)); beam.frustumCulled = foot.frustumCulled = false; c.group.add(beam, foot);
  let ph = 0, t0 = 0, cap = 0; const pos = V(3, 22, 12), floor = V(3, 0, 12); c.focus = floor; const r = c.rider;
  c.look = { g, beam, foot, pos, floor, lamps, ph: () => ph, cap: () => cap, t0: () => t0 };
  return (dt, t) => {
    let light = 1; ring.rotation.y = t * .96;
    if (ph === 0) { const k = clamp(t); pos.y = 22 + 15 * (1 - k); light = k; if (t > 1) ph = 1; }
    if (ph === 1) { const d = flat(r.p).add(V(0, 0, .5)).sub(floor), l = d.length(); floor.addScaledVector(d.normalize(), Math.min(l, 8.5 * dt)); if (dist(floor, r.p) < 2) { cap += dt / 1.3; r.target = V(0, 0, 3.2); if (cap >= 1) { ph = 2; t0 = t; r.hold(); r.from = r.p.clone(); } } }
    if (ph === 2) { const k = smooth(0, 1, (t - t0) / 3); r.p.lerpVectors(r.from, V(floor.x, 11, floor.z), k); r.a.body.rotation.set(Math.sin(t * 2) * .35, t * 1.2, Math.sin(t * 1.4) * .5); if (k >= 1) { ph = 3; t0 = t; r.from = floor.clone(); } }
    if (ph === 3) { floor.z = r.from.z + 22 * smooth(0, 1, (t - t0) / 2); r.p.set(floor.x, 11, floor.z); r.a.body.rotation.y += dt; if (t - t0 > 2) { ph = 4; t0 = t; } }
    if (ph === 4) { light = Math.floor((t - t0) / .05) % 2 ? .2 : 1; if (t - t0 > .4) { ph = 5; t0 = t; r.a.body.rotation.set(0, 0, 0); r.crash(V(0, 0, 1)); } }
    if (ph === 5) { light = 0; pos.y = 22 + 40 * (t - t0) ** 2; if (t - t0 > 1) g.visible = false; }
    pos.x = floor.x; pos.z = floor.z; g.position.copy(pos).add(V(0, Math.sin(t * 2.5) * .18, 0)); g.rotation.set(rad(Math.sin(t * 1.7) * 3), 0, rad(Math.sin(t * 2.1) * 3));
    beam.position.copy(floor); beam.scale.set(2.3, Math.max(.1, pos.y), 2.3); foot.position.copy(floor).add(V(0, .04, 0)); foot.scale.set(2.3, 1, 2.3); beam.visible = foot.visible = light > 0;
    for (const m of [beam.material, foot.material]) { m.uniforms.t.value = t; m.uniforms.k.value = clamp(cap); m.uniforms.s.value = light * (1 + clamp(cap) * .7); }
  };
}

/* ===== 이사 트럭 (실제 110초 → 12초로 압축) ===== */
export function truckNow(c) {
  const tr = new Actor(c, 'Car_Truck'); tr.p.set(0, 0, 3); if (tr.size.x > tr.size.z) tr.holder.rotation.y = Math.PI / 2;
  const R = c.random, cargo = [], flecks = vehicleFlecks(c); let next = .8, n = 0;
  return (dt, t) => {
    const r = c.rider; tr.p.z += 9 * dt; if (r.state === 'run') r.target = V(0, 0, 8.5);
    if (t > next && t < 10) {
      next = t + .55; const a = new Actor(c, n < 8 ? 'Box' : ['Refriger', 'Sofa', 'Washing'][n % 3], { centre: true }); n++;
      a.p.set((R() - .5) * 1.6, 1.8, tr.p.z - 4); a.v = V((R() - .5) * 3, 2.5, -2); a.born = t; a.w = V(R() * 5, R() * 4, R() * 5); a.h = a.size.y / 2; cargo.push(a);
    }
    cargo.forEach(a => {
      if (a.gone) return; const age = t - a.born;
      if (age < 4) { a.v.y -= 9.81 * dt; a.p.addScaledVector(a.v, dt); if (a.p.y < a.h) { a.p.y = a.h; a.v.y *= -.3; a.v.x *= .7; a.v.z *= .7; a.w.multiplyScalar(.5); } a.body.rotation.x += a.w.x * dt; a.body.rotation.z += a.w.z * dt; }
      else { a.p.y -= a.size.y / 2 * dt * 1.2; if (age > 6) { a.gone = true; a.show(false); } }
      if (r.state === 'run' && age > .3 && a.p.y < 1.4 && dist(a.p, r.p) < .8) { const d = V(a.v.x * .3, 0, -4); flecks(a.p.clone().setY(.8), d); r.crash(d.add(V(0, 9, 0))); a.v.add(V(0, 2, 3)); }
    });
    if (t > 11) tr.show(false);
  };
}

/* ===== 공룡 ===== */
export function dinoNow(c) {
  const a = new Actor(c, 'Dino', { clip: 'Run' }); a.p.set(0, 0, 42); a.face(V(0, 0, -1)); let ph = 0, t0 = 0;
  return (dt, t) => {
    const r = c.rider; a.p.z -= 13 * dt;
    if (ph === 0) { const l = a.p.z - r.p.z; a.body.rotation.x = rad(18 * smooth(0, 1, (12 - l) / 6)); if (l < 4.4) { ph = 1; t0 = t; r.hold(); } }
    if (ph === 1) {
      const k = t - t0, e = smooth(0, .4, k); a.body.rotation.x = rad(18 * (1 - e)); r.p.set(Math.sin(t * 16) * .35, lerp(1.2, 5.6, e), a.p.z - 4.1); r.a.o.rotation.y = Math.PI; r.a.body.rotation.set(0, 0, rad(110 + Math.sin(t * 16) * 12));
      if (k > 2.5) { ph = 2; r.crash(V(4, 9, -14)); }
    }
    if (ph === 2 && a.p.z < r.p.z - 25) a.show(false);
  };
}

/* ===== 운석 (간략 재현) ===== */
export function meteorNow(c) {
  const at = V(1, 0, 16), R = c.random, from = at.clone().add(V(24, 55, 34)), col = k => k.map(x => x * 255).concat(255); c.focus = at;
  const big = new THREE.IcosahedronGeometry(1, 4), pa = big.attributes.position;
  for (let i = 0; i < pa.count; i++) { const q = V().fromBufferAttribute(pa, i), k = 1 + (noise1(3, q.x * 3 + 9) + noise1(5, q.y * 3 + 9) + noise1(7, q.z * 3 + 9) - 1.5) * .22; pa.setXYZ(i, q.x * k, q.y * k, q.z * k); } big.computeVertexNormals();
  const rock = prim(c.group, big, std(.19, .16, .14, { emissive: C(.65, .1, .01), emissiveIntensity: .35, flatShading: true }), V(), V(3.2, 3.2, 3.2));
  const flatMesh = (geo, colour, y) => { const m = new THREE.Mesh(geo, new THREE.MeshBasicMaterial({ color: colour, transparent: true, side: THREE.DoubleSide, depthWrite: false })); m.rotation.x = -Math.PI / 2; m.position.copy(at).setY(y); c.group.add(m); return m; };
  const ring = flatMesh(new THREE.RingGeometry(9.7, 10, 72), 0xff3a18, .08), wave = flatMesh(new THREE.RingGeometry(.93, 1, 72), 0xffd9a0, .2); wave.visible = false;
  const puff = new Particles(c, { mode: 'mesh', cap: 260, roughness: 1, size: curve([[0, .3], [.3, 1], [.7, .95], [1, 0]]), geo: new THREE.IcosahedronGeometry(.5, 2) });
  const deb = new Particles(c, { mode: 'mesh', gravity: 1.2, cap: 80, roughness: .9, geo: new THREE.DodecahedronGeometry(.5), size: curve([[0, 1], [.85, 1], [1, 0]]) }), ember = new Particles(c, { mode: 'stretch', gravity: .5, cap: 120 });
  const flash = prim(c.group, SPHERE, new THREE.MeshBasicMaterial({ color: 0xffe2a0, transparent: true })); flash.visible = flash.castShadow = false;
  const crater = new THREE.Group(); crater.visible = false; crater.position.copy(at); c.group.add(crater); const bowl = prim(crater, new THREE.CircleGeometry(10, 48), std(.2, .17, .15)); bowl.rotation.x = -Math.PI / 2; bowl.position.y = .05; const rim = prim(crater, new THREE.TorusGeometry(9.6, .5, 6, 48), std(.36, .31, .27)); rim.rotation.x = -Math.PI / 2; rim.scale.z = .7;
  let boom = -1, nt = 0; c.look = { at, boom: () => boom };
  return (dt, t) => {
    const r = c.rider, k = clamp(t / 6); r.target = r.p.z > 0 ? V() : V(0, 0, 5);
    if (boom < 0) {
      const e = k < 5 / 6 ? k * .42 : lerp(.35, 1, ((k - 5 / 6) * 6) ** 1.6); rock.position.lerpVectors(from, at, e); rock.rotation.set(t * 2, t * 1.3, 0); ring.material.opacity = .45 + .55 * Math.abs(Math.sin(t * Math.PI / (t > 4.2 ? .35 : 1)));
      if (t > nt) { nt = t + .05; puff.emit(rock.position.clone().add(V(R() - .5, R() - .5, R() - .5).multiplyScalar(1.5)), V(.7, .6, .25), .9, 2.65 * lerp(.7, 1.4, R()), col([.37, .34, .3])); ember.emit(rock.position, V(R() * 4, 3 + R() * 3, R() * 4), .5, .25, [255, 170, 60, 255]); }
      if (k < 1) return;
      boom = t; ring.visible = false; crater.visible = true; rock.scale.setScalar(2.2); rock.position.copy(at).setY(.5); c.kick(35);
      for (let i = 0; i < 64; i++) { const d = radial(i, 64); puff.emit(at.clone().addScaledVector(d, 3 + R() * 4).setY(.6), d.multiplyScalar(lerp(5, 13, R())).add(V(0, 1 + R() * 3, 0)), lerp(.8, 1.7, R()), lerp(2, 4.5, R()), col([.66, .57, .46]), { drag: 2.2 }); }
      for (let i = 0; i < 26; i++) { const d = radial(i * 2.4, 6.28); deb.emit(at.clone().setY(.6), d.multiplyScalar(lerp(4, 12, R())).add(V(0, lerp(7, 15, R()), 0)), 1.6, lerp(.25, .8, R()), col([.3, .26, .23]), { spin: 6, floor: .1 }); }
      return;
    }
    const a = t - boom; flash.visible = a < .28; flash.position.copy(at).setY(2); flash.scale.setScalar(10 * (1 + a)); flash.material.opacity = clamp(1 - a / .28); wave.visible = a < .6; wave.scale.setScalar(Math.max(.1, 16 * a / .6)); wave.material.opacity = clamp(1 - a / .6); rock.material.emissiveIntensity = .9 * clamp(1 - a / 10);
    if (t > nt) { nt = t + .45; puff.emit(at.clone().add(V((R() - .5) * 5, .6, (R() - .5) * 5)), V(.4, 1.8, .2), 3.2, lerp(1.6, 2.8, R()), col([.48, .45, .41])); }
  };
}

/* ===== 차량 충돌 ===== */
export function carNow(c) {
  const car = new Actor(c, 'Car_Npc1'), long = Math.max(car.size.x, car.size.z); if (car.size.x > car.size.z) car.holder.rotation.y = Math.PI / 2; car.p.set(0, 0, 22); car.face(V(0, 0, -1)); c.focus = V(0, 0, 2);
  const f = vehicleFlecks(c); let v = 9, hit = false; c.look = { car, hit: () => hit, v: () => v };
  return dt => {
    const r = c.rider; car.p.z -= v * dt; if (hit) { v = Math.max(0, v - 14 * dt); return; }
    if (car.p.z - r.p.z < long / 2 + .4) { hit = true; const d = V(1.5, 0, -9); f(V(r.p.x, .9, r.p.z + .3), d); r.crash(d.add(V(0, 9, 0))); }
  };
}
export function wreckNow(c) {
  const mk = (n, z, d) => { const a = new Actor(c, n); a.long = Math.max(a.size.x, a.size.z); if (a.size.x > a.size.z) a.holder.rotation.y = Math.PI / 2; a.p.set(0, 0, z); a.face(V(0, 0, d)); a.v = V(0, 0, d * 9); return a; };
  const cars = [mk('Car_Npc1', 2, 1), mk('Car_Npc2', 24, -1)], R = c.random, pieces = []; c.focus = V(0, .5, 13); let hit = -1, np = 0;
  const deb = new Particles(c, { mode: 'mesh', gravity: 1, geo: CUBE, size: curve([[0, 1], [.85, 1], [1, 0]]), cap: 20 });
  const ball = (p, puff, t) => pieces.push({ m: prim(c.group, SPHERE, std(.55, .55, .57), p, V(.1, .1, .1)), puff, born: t });
  return (dt, t) => {
    if (hit < 0 && cars[1].p.z - cars[0].p.z < (cars[0].long + cars[1].long) / 2) {
      hit = t; c.kick(20); const o = V(0, .8, (cars[0].p.z + cars[1].p.z) / 2); cars[0].v.set(-3, 9, -7); cars[1].v.set(3, 10, 7);
      for (let i = 0; i < 12; i++) { const d = V(R() - .5, 0, R() - .5).normalize().setY(R() + .3).normalize(); deb.emit(o, d.multiplyScalar(lerp(4, 9, R())), 3.5, lerp(.15, .4, R()), [[205, 70, 60], [70, 120, 200], [56, 56, 61]][i % 3], { spin: 9, floor: .12, quat: new THREE.Quaternion() }); }
      for (let i = 0; i < 6; i++) ball(o.clone().add(V((R() - .5) * 1.6, R() * .6, (R() - .5) * 1.6)), false, t);
    }
    cars.forEach((a, i) => {
      if (hit >= 0) { a.v.y -= 9.81 * dt; if (a.p.y > 0) a.body.rotation.x += 2.6 * (i ? 1 : -1) * dt; } a.p.addScaledVector(a.v, dt);
      if (a.p.y < 0) { a.p.y = 0; a.v.set(a.v.x * .4, -a.v.y * .25, a.v.z * .4); a.body.rotation.x = Math.round(a.body.rotation.x / Math.PI) * Math.PI; a.body.position.y = Math.cos(a.body.rotation.x) < -.9 ? a.size.y : 0; }
    });
    if (hit >= 0) cars.forEach(q => { const k = (t - hit - 5) / 1.5; if (k > 0) { q.v.set(0, 0, 0); q.p.y = -2.5 * k; q.show(k < 1); } }); // 게임: 멈춘 뒤 5초 쉬고 1.5초 동안 가라앉는다
    if (hit >= 0 && t < hit + 1.6 && t > np) { np = t + .12; cars.forEach(a => ball(a.p.clone().add(V(0, .9, 0)), true, t)); }
    pieces.forEach(q => {
      const a = t - q.born; let s; if (q.puff) { const k = clamp(a / 1.2); q.m.position.y += .9 * dt; s = lerp(.4, 1, k) * (1 - k * k); } else { q.m.position.y += 1.5 * dt; s = a < .8 ? lerp(.6, 2.2, a / .8) : 2.2 * (1 - clamp((a - .8) / 2.5)); }
      q.m.scale.setScalar(Math.max(.001, s)); q.m.visible = s > .01;
    });
  };
}

/* ===== 펀치 ===== */
export function punchNow(c) {
  const rings = new Particles(c, { map: TEX.ring, size: curve([[0, .52], [.36, .87], [1, 1]]) }), stars = new Particles(c, { map: TEX.star, size: curve([[0, .89], [.22, 1], [.6, .88], [1, 0]]) });
  const fx = (p, d) => {
    const o = p.clone().add(V(0, .16, 0)).addScaledVector(d, -.09), side = V(d.z, 0, -d.x), cream = [255, 239, 195, 255]; rings.emit(o, V(), .3, 1.55, [255, 191, 103, 225]); stars.emit(o, V(0, .4, 0), .28, 1.02, cream);
    for (let i = 0; i < 5; i++) { const a = i / 5 * Math.PI * 2, q = side.clone().multiplyScalar(Math.cos(a)).add(V(0, Math.sin(a), 0)); stars.emit(o.clone().addScaledVector(q, .32), q.multiplyScalar(i % 2 ? 2.3 : 2.9), i % 2 ? .29 : .23, i % 2 ? .23 : .28, i % 2 ? cream : [255, 176, 78, 255]); }
  };
  const n = new Actor(c, 'Npc3', { clip: 'Idle_Npc3' }); n.p.set(0, 0, 1); n.face(V(0, 0, -1)); c.focus = V(0, .2, .5); let v; c.look = { n, v: () => v };
  return (dt, t) => {
    const r = c.rider; r.target = r.p.z > -.9 ? V() : V(0, 0, 7); if (!v && t > 1.9) { fx(V(0, 1.05, .7), V(0, 0, 1)); v = V(0, 5, 8); }
    if (v) { v.y -= 9.81 * dt; n.p.addScaledVector(v, dt); n.body.rotation.x = Math.max(-Math.PI / 2, n.body.rotation.x - 5 * dt); if (n.p.y < 0) { n.p.y = 0; v.multiplyScalar(.6); v.y = 0; } }
  };
}
