// 개선안(우선순위 중간, 동물·사람). 발동 조건·타격 시점·날아가는 속도·이동 경로는 현재 연출과 같고 보이는 것만 다르다.
import { THREE, V, lerp, clamp, smooth, rad, curve, Actor, Particles } from './core.js';
import { std, CYL, CUBE, prim, flat, dist, radial } from './events-street.js';
import { chunks, sprites, decal, shock, pop, PIC } from './fx.js';
import { DUST, CLOUD, HUMAN, forward, sideOf, bone, at, fadeActor, alarm, dizzy, kit, steps } from './fx-medium.js';
const Q = THREE.Quaternion;

/* ===== 개: 짖을 때 튀어 오르고, 돌진하면 흙먼지가 일고, 어지러우면 별이 돈다 ===== */
export function dogAfter(c) {
  const a = new Actor(c, 'Dog', { clip: 'Run', speed: .35 }), k = kit(c), mark = alarm(c, .85), stars = dizzy(c), head = bone(a, 'Head'); a.p.set(-2, 0, 13);
  let ph = 0, t0 = 0, s = 0, dir, bark = -1, nw = 0, nd = 0;
  const rush = t => {
    if (t > nd) { nd = t + .035; k.step(a.p.clone().addScaledVector(dir, -.5), .95, 1, dir.clone().multiplyScalar(1.5)); }
    if (t > nw) { nw = t + .03; k.gust(a.p, dir, .9, .7, 7); }
    a.body.rotation.x = .1 + Math.sin(t * 26) * .09; a.body.position.y = Math.abs(Math.sin(t * 13)) * .1;
  };
  const woof = f => { // 주둥이에서 부챗살처럼 퍼지는 선
    const m = at(head).addScaledVector(f, .5), side = sideOf(f);
    for (let i = -2; i <= 2; i++) for (let j = 0; j < 2; j++) k.wind.emit(m, f.clone().multiplyScalar(5.5).addScaledVector(side, i * 1.7).add(V(0, .6 + (2 - Math.abs(i)) * .8 - j * 1.8, 0)), .2, .075, [255, 246, 214, 255]);
    k.step(a.p, .7, 3);
  };
  return (dt, t) => {
    const r = c.rider; mark(a.p.clone().setY(1.85), ph === 1 ? t - t0 : -1, 1);
    if (ph === 0) { a.p.x += Math.cos(t) * dt; a.face(V(Math.cos(t), 0, .2)); if (dist(a.p, r.p) < 17) { ph = 1; t0 = t; bark = -1; } }
    if (ph === 1) {
      const f = flat(r.p).sub(a.p); a.face(f); f.normalize(); const n = Math.floor((t - t0) / .3), q = ((t - t0) % .3) / .3;
      if (n !== bark && n < 3) { bark = n; woof(f); }
      a.body.position.y = Math.sin(q * Math.PI) * .17; a.body.rotation.x = -.26 * Math.sin(q * Math.PI); a.body.scale.set(1 + .06 * (1 - q), 1 - .08 * (1 - q), 1 + .06 * (1 - q));
      if (t - t0 > 1) { ph = 2; a.play('Run', 1.4, .1); a.body.scale.setScalar(1); k.burst(a.p.clone(), 12, 1.15); k.ring2(a.p, 1.8, .3); }
    }
    if (ph === 2) {
      dir = flat(r.p).sub(flat(a.p)).normalize(); a.face(dir); a.p.addScaledVector(dir, 15 * dt); rush(t);
      if (dist(a.p, r.p) < 1) { ph = 3; s = 0; r.hold(); k.impact(a.p.clone().addScaledVector(dir, .6).setY(.9), 2.7); }
    }
    if (ph === 3) {
      a.p.addScaledVector(dir, 15 * dt); s += 15 * dt; rush(t); r.p.copy(a.p).addScaledVector(dir, .7).add(V(0, .75, 0)); r.a.o.rotation.y = a.o.rotation.y; r.a.body.rotation.set(rad(-70), 0, 0);
      if (s > 15) { ph = 4; t0 = t; a.play('Run', .1, .1); r.crash(dir.clone().multiplyScalar(8).add(V(0, 5, 0))); k.impact(a.p.clone().addScaledVector(dir, .7).setY(.8), 2.2); k.burst(a.p.clone().addScaledVector(dir, .5), 10, 1.1); a.body.position.y = 0; }
    }
    if (ph === 4) {
      const q = t - t0, w = clamp((2 - q) * 3); a.body.rotation.set(0, Math.sin(t * 5) * .2 * w, Math.sin(t * 8) * .12 * w); stars(at(head).add(V(0, .38, 0)), t, pop(q / .25) * clamp((2 - q) / .2));
      if (q > 2) { ph = 5; a.body.rotation.set(0, 0, 0); stars(V(), t, 0); a.play('Run', .6, .1); t0 = t; }
    }
    if (ph === 5) { const d = V(-1, 0, .6).normalize(); a.turn(d, 5 * dt); a.p.addScaledVector(d, 3 * dt); const q = (t - t0 - 1.5) / 2; if (t > nd && q < .4) { nd = t + .2; k.step(a.p.clone().addScaledVector(d, -.4), .55, 1); } if (q > 0) fadeActor(a, clamp(1 - q)); }
  };
}

/* ===== 원숭이: 도약 자국, 붙잡는 순간, 달리는 발걸음, 연막 퇴장 ===== */
export function monkeyAfter(c) {
  const a = new Actor(c, 'Monkey', { clip: 'Monkey_Idle' }), k = kit(c), mark = alarm(c, .85); a.p.set(-3, 0, 4); c.focus = V(-1, 0, 2);
  let ph = 0, t0 = 0, from, nw = 0, turn = -1, seen = 99;
  steps(c, a, HUMAN, .5, p => { if (ph === 2) k.step(p, .75, 2, forward(a).multiplyScalar(-1)); });
  return (dt, t) => {
    const r = c.rider; mark(a.p.clone().setY(a.p.y + 2), t - seen, .55);
    if (ph === 0) { a.face(flat(r.p).sub(a.p)); if (dist(a.p, r.p) < 8) { ph = 1; t0 = seen = t; from = a.p.clone(); a.play('Monkey_Jump', 1, .05); k.burst(a.p.clone(), 10, .95); k.ring2(a.p, 1.5, .28); } }
    if (ph === 1) {
      const q = clamp((t - t0) / .7), st = Math.sin(q * Math.PI) * .16; a.p.lerpVectors(from, V(r.p.x, r.p.y + .3, r.p.z), q); a.p.y += 4 * q * (1 - q) * .8; const d = flat(r.p).sub(from).normalize(); a.face(d);
      a.body.scale.set(1 - st * .5, 1 + st, 1 - st * .5); a.body.rotation.x = lerp(-.25, .5, q); if (t > nw) { nw = t + .025; k.gust(a.p, d, 1.3, .5, 4, 190); }
      if (q >= 1) { ph = 2; t0 = t; r.hold(); a.play('Monkey_Carry', 1, .08); a.body.scale.setScalar(1); a.body.rotation.x = 0; c.focus = null; k.impact(r.p.clone().setY(1.2), 2.5); }
    }
    if (ph === 2) {
      const n = Math.floor((t - t0) / .55), d = V(Math.sin(n * 2.4) * .9, 0, 1).normalize(); a.turn(d, 9 * dt); const f = forward(a); a.p.addScaledVector(f, 7 * dt); a.p.x = clamp(a.p.x, -4.5, 4.5); a.p.y = 0;
      r.p.copy(a.p).addScaledVector(f, -.15).add(V(0, 1.15, 0)); r.a.o.rotation.y = a.o.rotation.y; r.a.body.rotation.set(Math.sin(t * 15) * .12, 0, rad(65) + Math.sin(t * 11) * .16); a.body.rotation.z = Math.sin(t * 11) * .07;
      if (n !== turn) { turn = n; if (n) k.burst(a.p.clone().addScaledVector(f, .3), 5, .7); } if (t > nw) { nw = t + .07; k.gust(a.p, f, 1.6, .6, 4, 120); }
      if (t - t0 > 4) { ph = 3; r.crash(f.multiplyScalar(18.8 * .6).add(V(0, 15.6 * .6, 0))); a.show(false); k.poof(a.p.clone(), 1.5, 1.05); k.ring(a.p, 2.6, .35); } // 게임에서는 던지는 순간 모델이 꺼진다
    }
  };
}

/* ===== 복서 고양이: 펑 하고 변신, 준비 동작의 반짝임, 주먹 궤적 ===== */
export function boxerAfter(c) {
  const home = V(-2.4, 0, 2.5), cat = new Actor(c, 'Cat', { clip: 'Walk', speed: .6 }), box = new Actor(c, 'CatBoxer_Anim', { clip: 'Idle' }); box.show(false); c.focus = V(0, 0, 1); cat.p.copy(home);
  const k = kit(c), R = k.R, glint = sprites(c, PIC.sparkle, { size: curve([[0, 0], [.35, 1], [1, 0]]), fade: () => 1 }), swipe = sprites(c, PIC.soft, { size: curve([[0, 1], [1, .1]]), cap: 160 });
  const mark = alarm(c, .8), stars = dizzy(c, 4, .28), fists = ['Left', 'Right'].map(s => bone(box, `mixamorig${s}Hand`)), full = box.holder.scale.x;
  let rise = -1, next = 0, wind = -1, hits = 0, over = -1, up = false, prev = null, shine = false, hop = 0;
  c.post.push((dt, t) => { // 앞으로 뻗는 주먹이 지나간 자리
    if (wind < 0 || !dt) { prev = null; return; } const now = fists.map(at), q = t - wind;
    if (prev && q > .12 && q < .5) now.forEach((p, j) => { const v = p.clone().sub(prev[j]); if (v.length() / dt < 3.5) return; for (let i = 0; i < 4; i++) swipe.emit(prev[j].clone().lerp(p, i / 4), V(), .17, .36, [255, 236, 190, 200]); });
    prev = now;
  });
  return (dt, t) => {
    const r = c.rider; if (r.state === 'run') r.target = r.p.z > 0 || rise > 0 ? V() : V(0, 0, 7); mark(box.p.clone().setY(box.p.y + 1.85), wind < 0 ? -1 : t - wind, .34);
    if (rise < 0) { cat.p.x = home.x + Math.sin(t) * .6; cat.face(V(Math.cos(t), 0, 0)); if (dist(cat.p, r.p) < 5) rise = t; return; }
    if (over >= 0) { const q = t - over; stars(cat.p.clone().setY(.95), t, q > .15 && q < 1.8 ? pop((q - .15) / .25) * clamp((1.8 - q) / .2) : 0, .4); cat.body.rotation.z = Math.sin(t * 8) * .1 * clamp(1.8 - q); return; }
    const q = (t - rise) / .8;
    if (q < 1) {
      if (q < .5) { // 빙글빙글 돌며 기운을 모은다
        const e = q * 2; cat.body.position.y = .35 * e * e; cat.body.rotation.y = e * e * Math.PI * 4; cat.body.scale.setScalar(1 + .35 * e);
        if (R() < dt * 30) { const d = radial(R(), 1); k.wind.emit(cat.p.clone().addScaledVector(d, 1.3).setY(.3 + R()), d.multiplyScalar(-4.5), .24, .035, [255, 238, 170, 255]); }
      } else if (!up) {
        up = true; cat.show(false); box.show(true); k.poof(cat.p.clone(), 1.3, 1.15); k.ring(cat.p, 2.4, .35);
        for (let i = 0; i < 9; i++) { const d = radial(i, 9); glint.emit(cat.p.clone().addScaledVector(d, .5).setY(.7), d.multiplyScalar(2.6).setY(lerp(.4, 2.4, R())), .6, lerp(.3, .5, R()), [255, 232, 130, 255], { drag: 2 }); }
      }
      box.p.copy(cat.p); box.holder.scale.setScalar(full * (up ? Math.max(.01, pop((q - .5) * 2)) : 1)); box.face(flat(r.p).sub(box.p)); next = t + .6; return;
    }
    const d = flat(r.p).sub(flat(box.p)), l = d.length(); d.normalize(); box.turn(d, 10 * dt);
    if (wind < 0) {
      box.body.rotation.x = 0; if (r.state === 'run') box.p.addScaledVector(d, (l > 1.3 ? 1 : -.2) * 3 * dt); box.p.y = Math.abs(Math.sin(t * Math.PI * 2.2)) * .12; box.play(l > 2 ? 'Dash' : 'Walk', 1, .1);
      const n = Math.floor(t * 2.2); if (n !== hop) { hop = n; k.step(box.p.clone().setY(0), .5, 2); }
      if (t > next && l < 1.4 && r.state === 'run') { wind = t; box.struck = shine = false; box.play('Punch_Boxer', 1.6, .05); }
      return;
    }
    const a = t - wind; box.p.y = 0; box.body.rotation.x = a < .2 ? -.22 * smooth(0, .16, a) : lerp(-.22, .2, smooth(.2, .32, a)) * (1 - smooth(.5, .9, a));
    if (a > .06 && !shine) { shine = true; glint.emit(at(fists[1]).addScaledVector(d, .1), V(), .26, 1.1, [255, 255, 255, 255]); }
    if (a > .3 && !box.struck) { box.struck = true; if (l < 1.7) { r.crash(d.clone().multiplyScalar(11).add(V(0, 5.5, 0))); hits++; k.impact(r.p.clone().addScaledVector(d, -.25).setY(1.1), 2.5); } }
    if (a > 1.1) { wind = -1; next = t + 1; if (hits >= 3) { over = t; box.show(false); cat.show(true); cat.body.rotation.y = cat.body.position.y = 0; cat.body.scale.setScalar(1); cat.p.copy(home); k.poof(box.p.clone(), 1.2, 1); k.poof(home.clone(), .7, .7); } }
  };
}

/* ===== 근육맨: 땅을 울리는 발걸음과 바람, 어깨빵 순간, 연막 퇴장 ===== */
export function muscleAfter(c) {
  const k = kit(c), R = k.R, rock = chunks(c); let a, shoved = false, turnAt, nw = 0, d = V(0, 0, 1), odd = false;
  const stomp = p => {
    k.step(p, 1.35, 4, d.clone().multiplyScalar(-1.5)); (odd = !odd) ? k.ring(p, 1.5, .28) : k.ring2(p, 1.5, .28);
    for (let i = 0; i < 4; i++) rock.emit(p.clone().setY(.1), V(R() - .5, 0, R() - .5).multiplyScalar(5).setY(lerp(2.5, 5, R())), .6, lerp(.07, .15, R()), [112, 110, 112], { spin: 9, floor: .04, quat: new Q() });
  };
  return (dt, t) => {
    const r = c.rider;
    if (!a && t > .7) { a = new Actor(c, 'Muscle', { clip: 'Dash_Muscle', speed: 1.2 }); a.p.set(0, 0, r.p.z - 10); a.face(V(0, 0, 1)); k.poof(a.p.clone(), 2.6, 1.5); steps(c, a, HUMAN, .75, stomp); }
    if (!a || a.gone) return; d = V(0, 0, 1); if (a.p.z > 26) { d = V(-1, 0, 0); turnAt ??= t; }
    a.turn(d, 10 * dt); a.p.addScaledVector(d, 17.5 * dt); a.body.rotation.x = .16; if (t > nw) { nw = t + .022; k.gust(a.p, d, 2.9, 1.15, 8, 170); }
    if (!shoved && dist(a.p, r.p) < 1.15) { shoved = true; k.impact(a.p.clone().lerp(r.p, .6).setY(1.5), 3.6, a.p.clone(), 3); k.burst(r.p.clone(), 14, 1.3); r.crash(V(-8, 6.5, 4 + 7 * .3)); }
    if (turnAt && t - turnAt > 1) { a.gone = true; a.show(false); k.poof(a.p.clone(), 2.6, 1.6); }
  };
}

/* ===== 러닝크루: 먼지를 일으키며 줄지어 나타나 땀 흘리며 달린다 ===== */
export function crewAfter(c) {
  const anim = c.random, k = kit(c), R = k.R, list = [], sweat = new Particles(c, { mode: 'stretch', gravity: 1, cap: 120, curved: true }); let on = -1, o = -9, out = false, nb = 0, ns = 0;
  const footfall = p => { if (R() < .6) k.step(p, .62, 1, V(0, 0, 1.2)); };
  return (dt, t) => {
    const r = c.rider;
    if (on < 0 && t > .7) {
      on = t;
      for (let i = 0; i < 21; i++) { const n = i % 5 + 1, a = new Actor(c, 'Npc' + n), col = i % 7 - 3, row = Math.floor(i / 7); a.play('Walk_Npc' + n, 2.4, 0); a.mixer.update(anim() * 2); a.p.set(col * 1.35, 0, r.p.z + 15 + row * 2.4); a.face(V(0, 0, -1)); a.ph = i * .37; a.late = Math.abs(col) * .03 + row * .05; list.push(a); steps(c, a, HUMAN, .45, footfall); }
      for (let i = 0; i < 12; i++) k.burst(V((i - 5.5) * .85, 0, r.p.z + 14.6), 4, .95);
    }
    let push = null;
    list.forEach(a => { a.p.z -= 8.4 * dt; const dz = a.p.z - r.p.z; if (Math.abs(a.p.x - r.p.x) < .8 && dz < .8 && dz > -.3) push = a; a.body.scale.setScalar(Math.max(.01, pop((t - on - a.late) / .26))); a.body.rotation.x = .13; a.body.position.y = Math.abs(Math.sin(t * 9 + a.ph)) * .07; });
    if (push) { r.v.z = -8.4; r.target = V(2, 0, -8.4); if (t > nb) { nb = t + .3; k.star(push.p.clone().lerp(r.p, .5).setY(1.2), o < 0 ? 2.4 : 1.5, .18); k.burst(r.p.clone(), 7, .9); } o = t; } else if (t - o > .2) r.target = V(0, 0, 7);
    if (list.length && !out && t > ns) { ns = t + .035; const p = list[Math.floor(R() * 21)].p.clone(), g = list[Math.floor(R() * 21)].p; sweat.emit(p.setY(1.85), V((R() - .5) * 2, 1.4 + R(), 1.5), .42, .06, [150, 214, 250, 230]); k.gust(g, V(0, 0, -1), 1.6, .5, 4, 110); }
    if (t > 5 && !out) { out = true; list.forEach(a => { a.show(false); k.smallPoof(a.p); }); }
  };
}

/* ===== 공룡: 걸음마다 땅이 울리고, 포효하고, 덥석 무는 순간이 보인다 ===== */
export function dinoAfter(c) {
  const a = new Actor(c, 'Dino', { clip: 'Run' }), k = kit(c), R = k.R, rock = chunks(c, { cap: 90 }), drool = new Particles(c, { mode: 'stretch', gravity: 1.4, cap: 80, curved: true }), shade = decal(c, PIC.soft, 0x1b1a18, .34), head = bone(a, 'Head');
  a.p.set(0, 0, 42); a.face(V(0, 0, -1)); let ph = 0, t0 = 0, roar = -1, nr = 0, nd = 0, n = 0; const rings = [0, 1, 2].map(() => shock(c, 0xfff4dc, .9));
  steps(c, a, ['LegLFoot', 'LegRFoot'], 2.6, p => {
    rings[n++ % 3](p, 4.2, .45);
    for (let i = 0; i < 14; i++) { const d = radial(i + R() * .6, 14); k.dust.puff(p.clone().addScaledVector(d, .8).setY(.3), d.multiplyScalar(lerp(4, 7.5, R())).setY(lerp(.6, 2, R())), lerp(.6, 1.05, R()), lerp(.9, 1.6, R()), DUST, { drag: 3.6 }); }
    for (let i = 0; i < 7; i++) rock.emit(p.clone().setY(.2), V(R() - .5, 0, R() - .5).normalize().multiplyScalar(lerp(2, 5, R())).setY(lerp(4, 8, R())), 1, lerp(.12, .28, R()), [104, 102, 104], { spin: 8, floor: .08, quat: new Q() });
  });
  return (dt, t) => {
    const r = c.rider; a.p.z -= 13 * dt; shade.visible = a.o.visible; shade.position.set(a.p.x, .03, a.p.z); shade.scale.set(8, 1, 12);
    if (t > nd && a.o.visible) { nd = t + .05; k.dust.puff(V((R() - .5) * 4, .4, a.p.z + 3 + R() * 3), V((R() - .5) * 2, 1.2, -4), lerp(.7, 1.2, R()), lerp(.9, 1.6, R()), DUST, { drag: 1.5 }); }
    if (ph === 0) {
      const l = a.p.z - r.p.z; a.body.rotation.x = rad(18 * smooth(0, 1, (12 - l) / 6)); if (roar < 0 && l < 34) roar = t;
      if (roar >= 0 && t - roar < .7) {
        a.body.rotation.x -= Math.sin((t - roar) / .7 * Math.PI) * .16;
        if (t > nr) { nr = t + .045; const m = at(head).add(V(0, 0, -2.6)); for (let i = 0; i < 5; i++) { const q = R() * 6.28; k.wind.emit(m.clone().add(V(Math.cos(q) * .9, Math.sin(q) * .7, 0)), V(Math.cos(q) * 8, Math.sin(q) * 6, -15), .32, .11, [255, 250, 232, 210]); } }
      }
      if (l < 4.4) { ph = 1; t0 = t; r.hold(); k.impact(r.p.clone().setY(1.6), 4.6, r.p.clone(), 3.4); k.burst(r.p.clone(), 14, 1.5); }
    }
    if (ph === 1) {
      const q = t - t0, e = smooth(0, .4, q), sway = Math.sin(t * 16); a.body.rotation.x = rad(18 * (1 - e)); a.body.rotation.z = sway * .045 * e; r.p.set(sway * .35, lerp(1.2, 5.6, e), a.p.z - 4.1); r.a.o.rotation.y = Math.PI; r.a.body.rotation.set(0, 0, rad(110 + sway * 12));
      if (t > nr) { nr = t + .05; const s = Math.sign(sway); drool.emit(r.p.clone().add(V(s * .5, .1, .3)), V(s * lerp(2, 5, R()), lerp(.5, 3, R()), -2 + R() * 4), .7, lerp(.07, .13, R()), [214, 240, 250, 220]); k.wind.emit(r.p.clone().add(V(-s * .9, (R() - .5) * .8, 0)), V(s * 7, 0, 0), .16, .07, [255, 255, 255, 200]); }
      if (q > 2.5) { ph = 2; a.body.rotation.z = 0; k.star(r.p.clone(), 3.4, .2); for (let i = 0; i < 22; i++) drool.emit(r.p, V((R() - .5) * 8, R() * 6, -4 - R() * 7), .8, lerp(.08, .15, R()), [214, 240, 250, 230]); r.crash(V(4, 9, -14)); }
    }
    if (ph === 2 && a.p.z < r.p.z - 25) a.show(false);
  };
}

/* 포장 음식 봉투 */
function foodBag(parent) {
  const g = new THREE.Group(), paper = std(.82, .62, .39), dark = std(.68, .49, .29), white = std(.97, .96, .92), mint = std(.16, .76, .74); parent.add(g);
  const w = new THREE.CylinderGeometry(.245, .2, .38, 4, 1); w.rotateY(Math.PI / 4); prim(g, w.toNonIndexed(), paper, V(0, -.3, 0), V(1, 1, .78)).geometry.computeVertexNormals();
  prim(g, CUBE, dark, V(0, -.11, 0), V(.36, .035, .28));
  for (const s of [-1, 1]) { prim(g, CUBE, white, V(0, -.3, .13 * s), V(.17, .2, .012)); prim(g, CUBE, mint, V(0, -.25, .138 * s), V(.17, .05, .012)); for (const y of [-.33, -.365]) prim(g, CUBE, dark, V(0, y, .138 * s), V(.11, .014, .01)); prim(g, new THREE.TorusGeometry(.085, .014, 6, 14, Math.PI), dark, V(0, -.1, .08 * s)); }
  return g;
}
/* ===== 비둘기 음식 도둑: 깃털 날리는 예고, 급강하 바람, 배달 봉투 ===== */
export function theftAfter(c) {
  prim(c.group, CYL, std(.3, .3, .32), V(2, 1.25, 0), V(.12, 1.25, .12));
  const b = new Actor(c, 'Pigeon', { clip: 'Fly' }), k = kit(c), R = k.R, mark = alarm(c, .75); b.p.set(2, 2.55, 0); b.face(V(0, 0, -1)); c.focus = V(1, .6, 0);
  const bag = foodBag(b.o), crumbs = chunks(c, { gravity: 1, geo: CUBE, cap: 40 }); bag.visible = false; let phase = 0, t0 = 0, nw = 0, nf = 0;
  return (dt, t) => {
    const r = c.rider; mark(V(2, 3.75, 0), phase === 1 ? t - t0 : -1, .6);
    if (phase === 0 && r.p.z > -4) { phase = 1; t0 = t; k.feathers(b.p.clone().setY(2.8), 5, 1.6); }
    if (phase === 1) {
      const q = clamp((t - t0) / .6); b.body.position.y = Math.abs(Math.sin(q * Math.PI * 3)) * .16; b.body.rotation.x = -.3 * Math.sin(q * Math.PI); b.body.scale.setScalar(1 + .1 * Math.sin(q * Math.PI));
      if (t - t0 > .6) { b.body.position.y = b.body.rotation.x = 0; b.body.scale.setScalar(1); phase = 2; k.feathers(b.p.clone(), 6, 2); k.burst(b.p.clone().setY(2.5), 6, .6, CLOUD); }
    }
    if (phase === 2) {
      const d = V(r.p.x, 1.6, r.p.z).sub(b.p), l = d.length(); d.normalize(); b.face(d); b.body.rotation.x = .5; b.p.addScaledVector(d, 14 * dt);
      if (t > nw) { nw = t + .012; k.wind.emit(b.p.clone().add(V((R() - .5) * .7, (R() - .3) * .5, 0)), d.clone().multiplyScalar(-6), .26, .05, [255, 255, 255, 190]); }
      if (l < .4) { phase = 3; t0 = t; bag.visible = true; k.star(b.p.clone(), 2.2, .2); k.feathers(b.p.clone(), 16, 3.2); k.burst(b.p.clone(), 7, .6, CLOUD); }
    }
    if (phase === 3) {
      const d = V(.25, 0, 1).normalize(), q = t - t0; b.face(d); b.p.addScaledVector(d, 7.7 * dt); b.body.rotation.x = lerp(.5, -.12, smooth(0, .3, q)); b.body.position.y = Math.sin(t * 9) * .06;
      bag.position.y = b.body.position.y - .02; bag.scale.setScalar(Math.max(.01, pop(q / .22)) * 1.25); bag.rotation.set(.35 + Math.sin(t * 7) * .22, 0, Math.sin(t * 5.2) * .26);
      if (t > nf) { nf = t + .16; crumbs.emit(b.p.clone().add(V(0, -.45, 0)), V((R() - .5) * 1.4, .6, 5 + R() * 2), 1.1, lerp(.05, .085, R()), [[246, 196, 84], [236, 150, 60], [140, 196, 92]][Math.floor(R() * 3)], { spin: 9, floor: .04, quat: new Q() }); if (R() < .35) k.feathers(b.p.clone(), 1, 1); }
    }
  };
}
