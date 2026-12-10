// 동물·사람 사건
import { THREE, V, lerp, clamp, smooth, rad, Actor } from './core.js';
import { C, std, SPHERE, CUBE, CYL, prim, flat, dist, EU, img, radial } from './events-street.js';

const fadeActor = (a, k) => a.eachMaterial(m => { m.transparent = k < 1; m.opacity = k; });

/* ===== 오리 떼 ===== */
export function ducksNow(c) {
  const list = []; c.focus = V(0, 0, 0);
  for (let i = 0; i < 10; i++) { const a = new Actor(c, 'Duck', { clip: 'Run' }); a.p.set(8 + i * 1.1, 0, 0); a.face(V(-1, 0, 0)); a.show(false); list.push(a); }
  return dt => {
    const r = c.rider;
    list.forEach(a => {
      a.p.x -= 2.6 * dt; a.show(a.p.x < 9.6 && a.p.x > -9.6);
      if (r.state === 'run' && a.o.visible && !c.bumped && dist(a.p, r.p) < .75) { c.bumped = true; r.crash(V(0, 15.6, -18.8)); } // 게임: 부딪힌 오리는 사라지지 않는다
    });
  };
}

/* ===== 닭 떼 ===== */
export function chickensNow(c) {
  const list = [], R = c.random; let t0 = -1;
  for (let i = 0; i < 4; i++) { const a = new Actor(c, 'Chicken', { clip: 'Run_Flap' }); a.show(false); list.push(a); }
  return (dt, t) => {
    const r = c.rider; if (t0 < 0 && t > .5) { t0 = t; list.forEach((a, i) => { const d = radial(i, 4); a.p.set(d.x * .7 + 2.5, 0, r.p.z + 20 + d.z * .7); a.show(true); }); }
    if (t0 < 0) return; let n = 0;
    list.forEach((a, i) => {
      if (a.gone) return;
      if (a.at === undefined) {
        const d = flat(r.p).sub(flat(a.p)), l = d.length(); d.normalize(); if (R() < dt * 2.5) a.zig = (R() - .5) * 1.1; d.applyAxisAngle(V(0, 1, 0), l > 2 ? a.zig || 0 : 0);
        a.face(d); a.p.addScaledVector(d, 6.5 * dt); if (l < .6) a.at = t;
      } else { const d = radial(i, 4); a.p.set(r.p.x + d.x * .25, r.p.y + 1.72, r.p.z + d.z * .25); a.face(d); n++; if (t - a.at > 2.5 + i * 1.5) { a.gone = true; a.show(false); } }
    });
    if (r.state === 'run') { r.target = V(0, 0, n ? 7 * .3 : 7); r.p.y = n ? Math.abs(Math.sin(t * Math.PI / 1.4)) * .35 : 0; }
  };
}

/* ===== 비둘기 음식 도둑 ===== */
export function theftNow(c) {
  prim(c.group, CYL, std(.3, .3, .32), V(2, 1.25, 0), V(.12, 1.25, .12));
  const b = new Actor(c, 'Pigeon', { clip: 'Fly' }); b.p.set(2, 2.55, 0); b.face(V(0, 0, -1)); c.focus = V(1, .6, 0);
  const warn = prim(c.group, SPHERE, std(1, .65, .08), V(2, 3.3, 0), V(.35, .35, .35)); warn.visible = false;
  const food = prim(b.o, CUBE, std(.95, .6, .2), V(0, -.1, 0), V(.3, .22, .3)); food.visible = false; let phase = 0, t0 = 0;
  return (dt, t) => {
    const r = c.rider;
    if (phase === 0 && r.p.z > -4) { phase = 1; t0 = t; }
    if (phase === 1) { warn.visible = Math.floor((t - t0) / .1) % 2 === 0; if (t - t0 > .6) { warn.visible = false; phase = 2; } }
    if (phase === 2) { const d = V(r.p.x, 1.6, r.p.z).sub(b.p), l = d.length(); d.normalize(); b.face(d); b.p.addScaledVector(d, 14 * dt); if (l < .4) { phase = 3; food.visible = true; } }
    if (phase === 3) { const d = V(.25, 0, 1).normalize(); b.face(d); b.p.addScaledVector(d, 7.7 * dt); }
  };
}

/* ===== 비둘기 떼 ===== */
export function flockNow(c) {
  const birds = []; for (let i = 0; i < 8; i++) birds.push(new Actor(c, 'Pigeon', { clip: 'Fly', speed: 1.3 })); c.focus = V(0, .6, 0);
  let hit = -1; const icons = [];
  return (dt, t) => {
    const cx = Math.sin((t - 1.2) * .8) * 2.5, r = c.rider;
    birds.forEach((b, i) => {
      const ph = t * 1.4 * (.8 + i * .07) + i * Math.PI * .25, e = EU(25 + i * 23, i * 47, i * 31), ra = 1.45 * (.65 + .35 * (i % 3) / 2);
      const p = V(Math.cos(ph), Math.sin(ph), 0).applyEuler(e).multiplyScalar(ra), g = V(-Math.sin(ph), Math.cos(ph), 0).applyEuler(e); b.p.set(cx + p.x, 1.5 + p.y, p.z); b.face(g);
    });
    if (hit < 0 && Math.hypot(r.p.x - cx, r.p.z) < 1.8) {
      hit = t; const R = c.random;
      for (let i = 0; i < 48; i++) { const e = img('/Assets/_Game/Art/UI/PigeonFlockIcon.png', 'object-fit:contain;'); c.overlay.append(e); icons.push({ e, x: (i % 9 + lerp(.1, .9, R())) / 9, y: (Math.floor(i / 9) + lerp(.1, .9, R())) / 6, d: i % 2 ? -1 : 1, v: lerp(.245, .49, R()), s: lerp(.45, .65, R()), ph: R() * 6.28, a: lerp(-15, 15, R()) }); }
    }
    if (hit < 0) return;
    const left = 3 - (t - hit); c.overlay.style.opacity = clamp(left / .15); if (left <= 0) { c.overlay.replaceChildren(); icons.length = 0; }
    const W = c.overlay.clientWidth || 1, H = c.overlay.clientHeight || 1;
    icons.forEach(q => {
      const s = H * q.s, pad = s / W * .6; q.x += q.d * q.v * dt; if (q.x > 1 + pad) q.x = -pad; else if (q.x < -pad) q.x = 1 + pad;
      q.e.style.width = q.e.style.height = s + 'px'; q.e.style.left = q.x * W - s / 2 + 'px'; q.e.style.top = (1 - q.y - Math.sin(t * 5 + q.ph) * .025) * H - s / 2 + 'px'; q.e.style.transform = `rotate(${-q.a}deg) scaleX(${q.d})`;
    });
  };
}

/* ===== 개 ===== */
export function dogNow(c) {
  const a = new Actor(c, 'Dog', { clip: 'Run', speed: .35 }); a.p.set(-2, 0, 13); let ph = 0, t0 = 0, s = 0, dir;
  return (dt, t) => {
    const r = c.rider;
    if (ph === 0) { a.p.x += Math.cos(t) * dt; a.face(V(Math.cos(t), 0, .2)); if (dist(a.p, r.p) < 17) { ph = 1; t0 = t; } }
    if (ph === 1) { a.face(flat(r.p).sub(a.p)); if (t - t0 > 1) { ph = 2; a.play('Run', 1.4, .1); } }
    if (ph === 2) { dir = flat(r.p).sub(flat(a.p)).normalize(); a.face(dir); a.p.addScaledVector(dir, 15 * dt); if (dist(a.p, r.p) < 1) { ph = 3; s = 0; r.hold(); } }
    if (ph === 3) { a.p.addScaledVector(dir, 15 * dt); s += 15 * dt; r.p.copy(a.p).addScaledVector(dir, .7).add(V(0, .75, 0)); r.a.o.rotation.y = a.o.rotation.y; r.a.body.rotation.set(rad(-70), 0, 0); if (s > 15) { ph = 4; t0 = t; a.play('Run', .1, .1); r.crash(dir.clone().multiplyScalar(8).add(V(0, 5, 0))); } }
    if (ph === 4) { a.body.rotation.z = Math.sin(t * 8) * .08; if (t - t0 > 2) { ph = 5; a.body.rotation.z = 0; a.play('Run', .6, .1); t0 = t; } }
    if (ph === 5) { const d = V(-1, 0, .6).normalize(); a.turn(d, 5 * dt); a.p.addScaledVector(d, 3 * dt); const k = (t - t0 - 1.5) / 2; if (k > 0) fadeActor(a, clamp(1 - k)); }
  };
}

/* ===== 원숭이 ===== */
export function monkeyNow(c) {
  const a = new Actor(c, 'Monkey', { clip: 'Monkey_Idle' }); a.p.set(-3, 0, 4); let ph = 0, t0 = 0, from; c.focus = V(-1, 0, 2);
  return (dt, t) => {
    const r = c.rider;
    if (ph === 0) { a.face(flat(r.p).sub(a.p)); if (dist(a.p, r.p) < 8) { ph = 1; t0 = t; from = a.p.clone(); a.play('Monkey_Jump', 1, .05); } }
    if (ph === 1) { const k = clamp((t - t0) / .7); a.p.lerpVectors(from, V(r.p.x, r.p.y + .3, r.p.z), k); a.p.y += 4 * k * (1 - k) * .8; a.face(flat(r.p).sub(from)); if (k >= 1) { ph = 2; t0 = t; r.hold(); a.play('Monkey_Carry', 1, .08); c.focus = null; } }
    if (ph === 2) {
      const n = Math.floor((t - t0) / .55), d = V(Math.sin(n * 2.4) * .9, 0, 1).normalize(); a.turn(d, 9 * dt); const f = V(Math.sin(a.o.rotation.y), 0, Math.cos(a.o.rotation.y)); a.p.addScaledVector(f, 7 * dt); a.p.x = clamp(a.p.x, -4.5, 4.5); a.p.y = 0;
      r.p.copy(a.p).addScaledVector(f, -.15).add(V(0, 1.15, 0)); r.a.o.rotation.y = a.o.rotation.y; r.a.body.rotation.set(0, 0, rad(65));
      if (t - t0 > 4) { ph = 3; t0 = t; r.crash(f.multiplyScalar(18.8 * .6).add(V(0, 15.6 * .6, 0))); a.play('Monkey_Idle'); }
    }
    if (ph === 3 && t - t0 > 1) { a.show(false); ph = 4; }
  };
}

/* ===== 복서 고양이 ===== */
export function boxerNow(c) {
  const home = V(-2.4, 0, 2.5), cat = new Actor(c, 'Cat', { clip: 'Walk', speed: .6 }), box = new Actor(c, 'CatBoxer_Anim', { clip: 'Idle' }); box.show(false); c.focus = V(0, 0, 1); cat.p.copy(home);
  const full = box.holder.scale.x; let rise = -1, next = 0, wind = -1, hits = 0, over = false;
  return (dt, t) => {
    const r = c.rider; if (r.state === 'run') r.target = r.p.z > 0 || rise > 0 ? V() : V(0, 0, 7);
    if (rise < 0) { cat.p.x = home.x + Math.sin(t) * .6; cat.face(V(Math.cos(t), 0, 0)); if (dist(cat.p, r.p) < 5) rise = t; return; }
    if (over) return; const k = (t - rise) / .8;
    if (k < 1) { const up = k >= .5; cat.show(!up); box.show(up); box.p.copy(cat.p); box.holder.scale.setScalar(full * (up ? lerp(.65, 1, (k - .5) * 2) : 1)); box.face(flat(r.p).sub(box.p)); next = t + .6; return; }
    const d = flat(r.p).sub(flat(box.p)), l = d.length(); d.normalize(); box.turn(d, 10 * dt);
    if (wind < 0) {
      if (r.state === 'run') box.p.addScaledVector(d, (l > 1.3 ? 1 : -.2) * 3 * dt); box.p.y = Math.abs(Math.sin(t * Math.PI * 2.2)) * .12; box.play(l > 2 ? 'Dash' : 'Walk', 1, .1);
      if (t > next && l < 1.4 && r.state === 'run') { wind = t; box.struck = false; box.play('Punch_Boxer', 1.6, .05); }
      return;
    }
    const a = t - wind; box.p.y = 0; if (a > .3 && !box.struck) { box.struck = true; if (l < 1.7) { r.crash(d.clone().multiplyScalar(11).add(V(0, 5.5, 0))); hits++; } }
    if (a > 1.1) { wind = -1; next = t + 1; if (hits >= 3) { over = true; box.show(false); cat.show(true); cat.p.copy(home); } }
  };
}

/* ===== 근육맨 ===== */
export function muscleNow(c) {
  let a, shoved = false, turnAt;
  return (dt, t) => {
    const r = c.rider; if (!a && t > .7) { a = new Actor(c, 'Muscle', { clip: 'Dash_Muscle', speed: 1.2 }); a.p.set(0, 0, r.p.z - 10); a.face(V(0, 0, 1)); }
    if (!a || a.gone) return; let d = V(0, 0, 1); if (a.p.z > 26) { d = V(-1, 0, 0); turnAt ??= t; }
    a.turn(d, 10 * dt); a.p.addScaledVector(d, 17.5 * dt);
    if (!shoved && dist(a.p, r.p) < 1.15) { shoved = true; r.crash(V(-8, 6.5, 4 + 7 * .3)); }
    if (turnAt && t - turnAt > 1) { a.gone = true; a.show(false); }
  };
}

/* ===== 러닝크루 ===== */
export function crewNow(c) {
  const list = []; let on = false, o = -9;
  return (dt, t) => {
    const r = c.rider;
    if (!on && t > .7) { on = true; for (let i = 0; i < 21; i++) { const n = i % 5 + 1, a = new Actor(c, 'Npc' + n); a.play('Walk_Npc' + n, 2.4, 0); a.mixer.update(c.random() * 2); a.p.set((i % 7 - 3) * 1.35, 0, r.p.z + 15 + Math.floor(i / 7) * 2.4); a.face(V(0, 0, -1)); list.push(a); } }
    let push = false; list.forEach(a => { a.p.z -= 8.4 * dt; const dz = a.p.z - r.p.z; if (Math.abs(a.p.x - r.p.x) < .8 && dz < .8 && dz > -.3) push = true; });
    if (push) { r.v.z = -8.4; r.target = V(2, 0, -8.4); o = t; } else if (t - o > .2) r.target = V(0, 0, 7);
    if (t > 5) list.forEach(a => a.show(false));
  };
}

/* ===== 연예인 ===== */
export function celebrityNow(c) {
  const R = c.random, ctr = V(-1.5, 0, 6), glow = std(.2, 1, .45, { emissive: C(.2, 1, .45), emissiveIntensity: 1.2 }), fans = []; c.focus = ctr;
  const exits = [[-9.6, -2], [-9.6, 13], [9.6, 3], [9.6, 16], [-9.6, 22]].map(e => V(e[0], 0, e[1]));
  const fan = (p, from) => {
    const a = new Actor(c, 'Npc' + (1 + Math.floor(R() * 5))); a.goal = p; a.p.copy(from || p); a.idle = 'Idle_' + a.name; a.walk = 'Walk_' + a.name; a.play(from ? a.walk : a.idle, from ? 1.8 : 1, 0); a.mixer.update(R() * 3); a.arrived = !from; a.face(flat(ctr).sub(a.p));
    a.mesh.traverse(o => { if (o.isBone && /hand/i.test(o.name) && /(right|[._]?r$)/i.test(o.name)) a.hand ??= o; });
    a.stick = prim(c.group, CYL, glow, V(), V(.065, .3, .065)); fans.push(a); return a;
  };
  for (let i = 0; i < 4; i++) fan(ctr.clone().add(radial(i + .5, 4).multiplyScalar(2.6)));
  const spots = [];
  for (let k = 0; k < 6; k++) { const ra = 3.2 + k * 1.25, n = Math.floor(ra * 6.28 / 1.75); for (let i = 0; i < n; i++) { const p = ctr.clone().add(radial(i + k * .4, n).multiplyScalar(ra)).add(V((R() - .5) * .4, 0, (R() - .5) * .4)); if (Math.abs(p.x) < 9.2) spots.push(p); } }
  spots.sort((a, b) => dist(a, ctr) - dist(b, ctr)); spots.length = Math.min(spots.length, 40);
  let star, on = -1;
  return (dt, t) => {
    const r = c.rider; r.target = r.p.z > -2.5 ? V() : V(0, 0, 7);
    if (on < 0 && dist(r.p, ctr) < 10) {
      on = t; star = new Actor(c, 'Npc1', { clip: 'Walk_Npc1' }); star.eachMaterial(m => { if (m.name === 'Body') { m.map = null; m.color = C(1, .85, .04); } }); star.p.set(-9.4, 0, 6);
      for (let i = 0; i < 34; i++) { const a = fan(spots[i % spots.length], exits[i % 5]); a.delay = Math.floor(i / 5) * .22; a.show(false); a.stick.visible = false; }
    }
    const age = on < 0 ? 0 : t - on;
    if (star) {
      const d = flat(age < 10 ? ctr : V(-9.6, 0, 6)).sub(star.p), l = d.length();
      if (l > .12) { star.play('Walk_Npc1', age < 10 ? 1.4 : 1, .2); star.turn(d, 9 * dt); star.p.addScaledVector(d.normalize(), Math.min(l, (age < 10 ? 3.4 : 2.2) * dt)); }
      else if (age < 10) { star.play('Idle_Npc1', 1, .2); star.turn(flat(r.p).sub(star.p), 6 * dt); } else star.show(false);
    }
    fans.forEach(a => {
      if (a.delay !== undefined && age > a.delay && !a.o.visible && !a.out) { a.show(true); a.stick.visible = true; }
      if (age > 10) {
        if (!a.end) { a.end = exits.reduce((p, q) => dist(p, a.p) < dist(q, a.p) ? p : q); a.play(a.walk, 1.2, .2); }
        const d = flat(a.end).sub(a.p), l = d.length(); a.turn(d, 8 * dt); a.p.addScaledVector(d.normalize(), Math.min(l, 2.2 * dt));
        if (l < .5) { a.k = (a.k ?? 1) - dt / .28; a.o.scale.setScalar(Math.max(.01, a.k)); if (a.k <= 0) { a.out = true; a.show(false); a.stick.visible = false; } }
      } else if (!a.arrived && a.o.visible) {
        const d = flat(a.goal).sub(a.p), l = d.length(); if (l < .19) { a.arrived = true; a.play(a.idle, 1, .25); } else { a.turn(d, 10 * dt); a.p.addScaledVector(d.normalize(), Math.min(l, Math.min(5, l * 5) * dt)); }
      } else if (a.arrived) a.turn(flat(star ? star.p : ctr).sub(a.p), 6 * dt);
      if (!a.o.visible) return; a.o.updateMatrixWorld(true);
      if (a.hand) { a.hand.getWorldPosition(a.stick.position); a.stick.position.y += .12; } else a.stick.position.copy(a.p).add(V(.4, 1.1, 0));
      a.stick.rotation.set(0, a.o.rotation.y, rad(22));
    });
  };
}
