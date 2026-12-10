// 개선안(우선순위 중간, 타이어·트럭·차량). 발동 조건·타격 시점·날아가는 속도·이동 경로는 현재 연출과 같고 보이는 것만 다르다.
import { THREE, V, lerp, clamp, smooth, curve, canvasTexture, Actor, Particles } from './core.js';
import { CUBE, flat, dist } from './events-street.js';
import { puffs, chunks, decal, pop, PIC } from './fx.js';
import { DUST, forward, sideOf, alarm, kit } from './fx-medium.js';
const Q = THREE.Quaternion;

/* ===== 타이어: 덜컹거리는 예고, 바퀴 자국과 흙먼지, 맞고 튕겨 나감 ===== */
const tread = canvasTexture(64, (u, v) => { const z = Math.abs((((v * 5 + Math.abs(u) * 1.4) % 1) + 1) % 1 - .5) * 2; return [22, 20, 20, 255 * smooth(.35, .6, z) * (1 - smooth(.82, 1, Math.abs(u)))]; }); tread.wrapT = THREE.RepeatWrapping;
export function tireAfter(c) {
  const a = new Actor(c, 'Tire', { centre: true }), thin = Math.min(a.size.x, a.size.y, a.size.z), k = kit(c), mark = alarm(c, .85);
  if (a.size.y === thin) a.holder.rotation.z = Math.PI / 2; else if (a.size.z === thin) a.holder.rotation.y = Math.PI / 2;
  a.p.set(-6.6, .585, 5); c.focus = V(-2, 0, 4); const start = a.p.clone();
  const tg = new THREE.PlaneGeometry(1, 1, 1, 10); tg.rotateX(-Math.PI / 2); tg.translate(0, 0, .5); const z = tg.attributes.position, col = new Float32Array(z.count * 4); for (let i = 0; i < z.count; i++) col.set([1, 1, 1, 1 - z.getZ(i)], i * 4); tg.setAttribute('color', new THREE.BufferAttribute(col, 4));
  const track = new THREE.Mesh(tg, new THREE.MeshBasicMaterial({ map: tread, vertexColors: true, transparent: true, opacity: .9, depthWrite: false, side: THREE.DoubleSide })); track.visible = false; c.group.add(track);
  let v = 0, dir = null, nd = 0, fly = -1, vel, ended = -1; a.face(V(1, 0, -.35));
  return (dt, t) => {
    const r = c.rider; mark(start.clone().setY(1.95), t < 1.3 ? t - .5 : -1, .8);
    if (ended >= 0) track.material.opacity = .9 * clamp(1 - (t - ended) / .9);
    if (fly >= 0) { // 맞은 뒤: 판정은 끝났고 바퀴만 튕겨 올랐다가 사라진다
      if (!a.o.visible) return; vel.y -= 22 * dt; a.p.addScaledVector(vel, dt); a.body.rotation.x += 13 * dt; a.body.rotation.z += 7 * dt;
      if (a.p.y < .4 && vel.y < 0) { a.p.y = .4; vel.y *= -.42; vel.x *= .6; vel.z *= .6; k.step(a.p.clone().setY(0), 1, 4); }
      if (t - fly > 1.25) { a.show(false); k.poof(a.p.clone().setY(Math.max(0, a.p.y - .5)), .8, .8); } return;
    }
    if (a.gone || t < .5) return;
    if (t < 1.3) { const q = (t - .5) / .8, w = Math.sin(q * 40) * (.04 + .1 * q); a.body.rotation.x = w * 1.6; a.body.rotation.z = w; a.body.position.y = Math.abs(Math.sin(q * 20)) * .07 * (.4 + q); if (t > nd) { nd = t + .1; k.step(a.p.clone().setY(0), .7, 2); } return; }
    if (!dir) { dir = V(r.p.x, 0, r.p.z + 5).sub(flat(a.p)).normalize(); a.face(dir); a.body.rotation.set(0, 0, 0); k.burst(a.p.clone().setY(0).addScaledVector(dir, -.4), 10, 1); k.ring2(a.p, 1.5, .28); }
    v = Math.min(7, v + 5 * dt); a.p.addScaledVector(dir, v * dt); a.body.rotation.x += v / .585 * dt; a.body.position.y = Math.abs(Math.sin(t * 8)) * .08 * v / 7;
    const gone = dist(a.p, start), len = Math.min(4.5, gone); track.visible = true; track.position.copy(a.p).setY(.085); track.rotation.y = Math.atan2(-dir.x, -dir.z); track.scale.set(.42, 1, len); tread.repeat.y = len * .45; tread.offset.y = gone * .45 % 1;
    if (t > nd) { nd = t + .05; k.step(a.p.clone().setY(0).addScaledVector(dir, -.5), .8, 1, dir.clone().multiplyScalar(-1.2).setY(.6)); k.gust(a.p.clone().setY(0), dir, 1.1, .35, 4, 120); }
    if (r.state === 'run' && dist(a.p, r.p) < .9) { a.gone = true; ended = fly = t; vel = dir.clone().multiplyScalar(-3.2).addScaledVector(sideOf(dir), 1.8).setY(9); k.impact(a.p.clone().lerp(r.p, .5).setY(.9), 3); r.crash(dir.clone().multiplyScalar(20).add(V(0, 13, 0))); }
    if (Math.abs(a.p.x) > 8) { a.gone = true; ended = t; a.show(false); k.poof(a.p.clone().setY(.1), .9, .85); }
  };
}

/* ===== 이사 트럭: 덜컹거림·매연, 짐이 떨어지는 충격, 펑 하고 정리 ===== */
export function truckAfter(c) {
  const tr = new Actor(c, 'Car_Truck'); tr.p.set(0, 0, 3); if (tr.size.x > tr.size.z) tr.holder.rotation.y = Math.PI / 2;
  const R = c.random, k = kit(c), F = k.R, cargo = [], bits = chunks(c, { geo: CUBE, gravity: 1.2, cap: 60 }); let next = .8, n = 0, ne = 0, jolt = -9;
  const land = (a, speed) => {
    const s = clamp(speed / 6, .45, 1) * a.big; a.sq = c.t; k.burst(a.p.clone().setY(0), a.hits ? 5 : 9, s * .85); if (a.hits++) return;
    for (let i = 0; i < 5; i++) bits.emit(a.p.clone().setY(.3), V(F() - .5, 0, F() - .5).multiplyScalar(5).setY(lerp(2, 4.5, F())), .9, V(.16, .02, .12).multiplyScalar(lerp(.7, 1.3, F())), [196, 152, 98], { spin: 9, floor: .03, quat: new Q() });
  };
  return (dt, t) => {
    const r = c.rider; tr.p.z += 9 * dt; if (r.state === 'run') r.target = V(0, 0, 8.5);
    const j = t - jolt, kick = j < .35 ? Math.sin(j / .35 * Math.PI) : 0; tr.body.position.y = Math.abs(Math.sin(t * 11)) * .035 + kick * .12; tr.body.rotation.z = Math.sin(t * 6.3) * .014; tr.body.rotation.x = -kick * .025;
    if (t > ne && tr.o.visible) { ne = t + .05; const b = tr.p.z - tr.size.z / 2 - .1; k.dust.puff(V(1.2, .45, b), V(.5, .8, 2), .7, lerp(.4, .65, F()), [132, 130, 134], { c2: [196, 194, 194], drag: 1.6 }); for (const s of [-1, 1]) k.dust.puff(V(s * 1.15, .15, b + .6), V(s * .8, .6, 1.5), .5, lerp(.4, .65, F()), DUST, { drag: 2 }); }
    if (t > next && t < 10) {
      next = t + .55; const a = new Actor(c, n < 8 ? 'Box' : ['Refriger', 'Sofa', 'Washing'][n % 3], { centre: true }); n++;
      a.p.set((R() - .5) * 1.6, 1.8, tr.p.z - 4); a.v = V((R() - .5) * 3, 2.5, -2); a.born = jolt = t; a.w = V(R() * 5, R() * 4, R() * 5); a.h = a.size.y / 2; a.hits = 0; a.sq = -9; a.big = clamp(Math.max(a.size.x, a.size.y, a.size.z), .7, 1.9); cargo.push(a); k.step(a.p.clone().add(V(0, -.2, .4)), .8, 3);
    }
    cargo.forEach(a => {
      if (a.gone) return; const age = t - a.born;
      if (age < 4) {
        a.v.y -= 9.81 * dt; a.p.addScaledVector(a.v, dt); if (a.p.y < a.h) { const hit = -a.v.y; a.p.y = a.h; a.v.y *= -.3; a.v.x *= .7; a.v.z *= .7; a.w.multiplyScalar(.5); if (hit > 1.2) land(a, hit); }
        a.body.rotation.x += a.w.x * dt; a.body.rotation.z += a.w.z * dt; const q = (t - a.sq) / .2, e = q < 1 ? 1 - .2 * Math.sin(q * Math.PI) : 1; a.o.scale.set(2 - e, e, 2 - e).multiplyScalar(Math.max(.2, pop(age / .2)));
      } else { // 땅으로 꺼지는 대신 부르르 떨다가 펑
        const q = (age - 4) / .4; if (q < 1) { a.body.position.x = Math.sin(t * 70) * .03; a.o.scale.setScalar(q < .6 ? 1 + .16 * q / .6 : lerp(1.16, .05, (q - .6) / .4)); } else if (a.o.visible) { a.show(false); k.poof(a.p.clone().setY(0), a.size.y, a.big * .8); }
        if (age > 6) a.gone = true;
      }
      if (r.state === 'run' && age > .3 && a.p.y < 1.4 && dist(a.p, r.p) < .8) { const d = V(a.v.x * .3, 0, -4); k.impact(a.p.clone().lerp(r.p, .5).setY(1), 2.8); r.crash(d.add(V(0, 9, 0))); a.v.add(V(0, 2, 3)); }
    });
    if (t > 11) tr.show(false);
  };
}

/* ===== 차량 정면충돌: 번쩍임·불꽃·파편·검은 연기 ===== */
const REST = 5; // 게임: 멈춘 뒤 5초
export function wreckAfter(c) {
  const mk = (n, z, d) => { const a = new Actor(c, n); a.long = Math.max(a.size.x, a.size.z); if (a.size.x > a.size.z) a.holder.rotation.y = Math.PI / 2; a.p.set(0, 0, z); a.face(V(0, 0, d)); a.v = V(0, 0, d * 9); a.sq = -9; return a; };
  const cars = [mk('Car_Npc1', 2, 1), mk('Car_Npc2', 24, -1)], k = kit(c), R = k.R; c.focus = V(0, .5, 13); let hit = -1, np = 0;
  const deb = chunks(c, { geo: CUBE, gravity: 1.3, cap: 40 }), spark = new Particles(c, { mode: 'stretch', gravity: 1.1, cap: 90, curved: true }), fire = puffs(c, { cap: 90 }), smoke = puffs(c, { cap: 260 }), scorch = decal(c, PIC.soft, 0x17130f, .75); fire.mesh.material = new THREE.MeshBasicMaterial({ color: 0xffffff });
  const light = new THREE.PointLight(0xffb45e, 0, 16, 1.4), ball = up => V(R() - .5, R() * up, R() - .5).normalize(); c.group.add(light);
  const bang = o => {
    light.position.copy(o).setY(1.6); k.star(o.clone().setY(1.2), 7, .16, [255, 252, 236, 255]); k.star(o.clone().setY(1.2), 4.6, .26); k.ring(o, 5.5, .42); scorch.visible = true; scorch.position.set(0, .03, o.z); scorch.scale.setScalar(5); k.burst(o.clone().setY(0), 18, 1.9);
    for (let i = 0; i < 18; i++) { const q = ball(.7); fire.puff(o.clone().addScaledVector(q, .4), q.multiplyScalar(lerp(4, 9, R())), lerp(.3, .5, R()), lerp(.8, 1.6, R()), [255, 240, 180], { c2: [255, 106, 30], c2at: .5, drag: 6 }); }
    for (let i = 0; i < 18; i++) { const q = ball(.8); smoke.puff(o.clone().addScaledVector(q, .6), q.multiplyScalar(lerp(3, 6.5, R())), lerp(1, 1.8, R()), lerp(1.1, 2, R()), [120, 116, 116], { c2: [176, 174, 176], drag: 3.6, g: -.08 }); }
    for (let i = 0; i < 30; i++) deb.emit(o, ball(.9).multiplyScalar(lerp(5, 11, R())), lerp(1.6, 3, R()), V(lerp(.12, .4, R()), lerp(.05, .14, R()), lerp(.12, .34, R())), [[205, 70, 60], [70, 120, 200], [56, 56, 61], [190, 192, 198]][i % 4], { spin: 9, floor: .06, quat: new Q() });
    for (let i = 0; i < 44; i++) spark.emit(o.clone().setY(1.1), ball(.8).multiplyScalar(lerp(6, 13, R())), lerp(.35, .75, R()), .07, i % 2 ? [255, 206, 104, 255] : [206, 236, 250, 235]);
  };
  const land = (a, i, down) => {
    const s = clamp(down / 9, .4, 1); k[i ? 'ring' : 'ring2'](a.p, 4 * s, .4); k.burst(a.p.clone(), Math.round(16 * s), 1.7 * s); a.sq = c.t;
    for (let j = 0; j < 16 * s; j++) spark.emit(a.p.clone().setY(.2), ball(.6).multiplyScalar(lerp(4, 8, R())), .4, .07, [255, 206, 104, 255]);
  };
  return (dt, t) => {
    if (hit < 0 && cars[1].p.z - cars[0].p.z < (cars[0].long + cars[1].long) / 2) { hit = t; c.kick(20); cars[0].v.set(-3, 9, -7); cars[1].v.set(3, 10, 7); bang(V(0, .8, (cars[0].p.z + cars[1].p.z) / 2)); }
    cars.forEach((a, i) => {
      if (hit >= 0) { a.v.y -= 9.81 * dt; if (a.p.y > 0) a.body.rotation.x += 2.6 * (i ? 1 : -1) * dt; } a.p.addScaledVector(a.v, dt);
      if (a.p.y < 0) { const down = -a.v.y; a.p.y = 0; a.v.set(a.v.x * .4, -a.v.y * .25, a.v.z * .4); a.body.rotation.x = Math.round(a.body.rotation.x / Math.PI) * Math.PI; a.body.position.y = Math.cos(a.body.rotation.x) < -.9 ? a.size.y : 0; if (hit >= 0 && down > 1) land(a, i, down); }
      const q = (t - a.sq) / .22; a.o.scale.y = q < 1 ? 1 - .1 * Math.sin(q * Math.PI) : 1;
    });
    if (hit < 0) return; const age = t - hit; light.intensity = 130 * Math.max(0, 1 - age / .35); scorch.material.opacity = .75 * (1 - smooth(REST, REST + 1, age));
    if (t > np && age < REST) {
      np = t + .05; const early = age < 1.6;
      cars.forEach(a => {
        if (!early && R() > .4) return; const nose = a.p.clone().addScaledVector(forward(a), a.long * .25);
        smoke.puff(nose.clone().add(V((R() - .5) * .9, 1, (R() - .5) * .9)), V((R() - .5) * .7, lerp(1.3, 2.4, R()), (R() - .5) * .7), lerp(1, 1.7, R()), lerp(.6, 1.15, R()), [74, 72, 76], { c2: [168, 166, 170], drag: .7 });
        if (R() < (early ? .8 : .35)) fire.puff(nose.add(V((R() - .5) * .6, .9, (R() - .5) * .6)), V(0, 1.6, 0), .35, lerp(.3, .6, R()), [255, 226, 130], { c2: [255, 96, 26], c2at: .6 });
      });
    }
    if (age > REST) cars.forEach(a => { // 땅으로 꺼지는 대신 연기에 싸여 사라진다
      if (!a.o.visible) return; const q = (age - REST) / .35;
      if (!a.out) { a.out = true; for (let i = 0; i < 22; i++) { const d = ball(.8); smoke.puff(a.p.clone().add(V(d.x * 1.2, .8 + d.y, d.z * 1.8)), d.multiplyScalar(lerp(1, 3, R())), lerp(.9, 1.6, R()), lerp(1.5, 2.5, R()), [222, 220, 220], { drag: 3 }); } }
      a.o.scale.setScalar(Math.max(.01, 1 - smooth(.35, 1, q))); if (q > 1) a.show(false);
    });
  };
}
