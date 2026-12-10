// 우선순위 중간 사건들이 함께 쓰는 효과: 느낌표, 도는 별, 먼지, 바람 줄기, 깃털, 발걸음.
import { THREE, V, lerp, clamp, smooth, curve, rng, canvasTexture, Particles } from './core.js';
import { radial } from './events-street.js';
import { puffs, shock, flash, pop } from './fx.js';

export const DUST = [214, 200, 174], CLOUD = [250, 248, 240], HUMAN = ['mixamorigLeftFoot', 'mixamorigRightFoot'];
const Q = THREE.Quaternion, FEATHER = new THREE.SphereGeometry(.5, 8, 6).scale(.34, .07, 1);
export const forward = a => V(Math.sin(a.o.rotation.y), 0, Math.cos(a.o.rotation.y));
export const sideOf = d => V(d.z, 0, -d.x);
export const bone = (a, name) => { let b; a.mesh.traverse(o => { if (!b && o.isBone && o.name === name) b = o; }); return b; };
export const at = b => b.getWorldPosition(V());
export const fadeActor = (a, k) => a.eachMaterial(m => { m.transparent = k < 1; m.opacity = k; });

/* 만화식 느낌표와 별 */
const bang = canvasTexture(128, (u, v) => {
  const k = clamp((v + .12) / .82), bar = Math.hypot(u, v - lerp(-.12, .7, k)) - lerp(.09, .19, k), d = Math.min(bar, Math.hypot(u, v + .6) - .16);
  const f = 1 - smooth(-.015, .015, d); return [lerp(70, 255, f), lerp(28, 206, f), lerp(24, 48, f), 255 * (1 - smooth(.085, .11, d))];
});
const star5 = canvasTexture(128, (u, v) => {
  const w = Math.PI / 5, a = ((Math.atan2(u, v) % (2 * w)) + 3 * w) % (2 * w) - w, q = 1 - Math.abs(a) / w, e = Math.hypot(u, v) / lerp(.46, .92, Math.pow(q, 1.25));
  const f = 1 - smooth(.7, .76, e); return [lerp(120, 255, f), lerp(62, 222, f), lerp(20, 74, f), 255 * (1 - smooth(.95, 1, e))];
});
function icon(c, map, size) {
  const m = new THREE.Mesh(new THREE.PlaneGeometry(1, 1), new THREE.MeshBasicMaterial({ map, transparent: true, depthWrite: false, side: THREE.DoubleSide })); m.visible = false; m.renderOrder = 5; c.group.add(m);
  return (p, k = 1, tilt = 0) => { m.visible = k > .01; if (!m.visible) return; m.position.copy(p); m.quaternion.copy(c.camera.quaternion).multiply(new Q().setFromAxisAngle(V(0, 0, 1), tilt)); m.scale.setScalar(size * k); };
}
/* 머리 위 느낌표: 통 튀어나와 살짝 떨다가 들어간다 */
export function alarm(c, size = .9) { const show = icon(c, bang, size); return (p, age, life) => show(p, age < 0 || age > life ? 0 : pop(age / .16) * clamp((life - age) / .1), Math.sin(age * 34) * .13 * clamp(1 - age / .5)); }
/* 머리 주위를 도는 별 */
export function dizzy(c, n = 4, size = .34) { const list = Array.from({ length: n }, () => icon(c, star5, size)); return (p, t, k, r = .48) => list.forEach((s, i) => { const a = t * 5 + i / n * Math.PI * 2; s(p.clone().add(V(Math.cos(a) * r, Math.sin(a * 2) * .06, Math.sin(a) * r)), k, Math.sin(t * 3 + i) * .4); }); }

/* 효과의 난수는 따로 뽑아 사건 진행에 영향을 주지 않는다. 사건 자체의 난수가 필요하면 kit 보다 먼저 c.random 을 받아 둔다. */
export function kit(c, color = DUST) {
  c.random = rng(77); const R = c.random, dust = puffs(c, { cap: 420 }), star = flash(c), ring = shock(c, 0xfff4dc, .85), ring2 = shock(c, 0xfff4dc, .7);
  const wind = new Particles(c, { mode: 'stretch', cap: 160, curved: true, size: curve([[0, .3], [.3, 1], [1, .2]]) });
  const feather = new Particles(c, { mode: 'mesh', geo: FEATHER, cap: 70, gravity: .16, roughness: 1, size: curve([[0, 1], [.8, 1], [1, 0]]) });
  const k = {
    R, dust, star, ring, ring2, wind, feather,
    // 사방으로 깔리는 먼지
    burst(p, n, s, col = color) {
      for (let i = 0; i < n; i++) { const d = radial(i + R() * .7, n); dust.puff(p.clone().addScaledVector(d, .25 * s).add(V(0, .12 * s, 0)), d.multiplyScalar(lerp(1.8, 4, R()) * s).setY(lerp(.4, 1.8, R()) * s), lerp(.4, .75, R()), lerp(.45, .85, R()) * s, col, { drag: 4 }); }
    },
    // 나타나거나 사라지는 순간을 가리는 구름
    poof(p, h, s = 1) {
      for (let i = 0; i < 16; i++) { const q = V(R() - .5, R() - .5, R() - .5).normalize(); dust.puff(p.clone().add(V(q.x * .35 * s, h * (.5 + q.y * .5), q.z * .35 * s)), q.multiplyScalar(lerp(1.4, 3.4, R()) * s), lerp(.4, .8, R()), lerp(.7, 1.25, R()) * s, CLOUD, { drag: 4.5 }); }
      star(p.clone().setY(p.y + h * .5), 2.1 * s, .16);
    },
    smallPoof(p) { for (let j = 0; j < 6; j++) { const q = V(R() - .5, R() - .5, R() - .5).normalize(); dust.puff(p.clone().add(V(q.x * .3, .85 + q.y * .7, q.z * .3)), q.multiplyScalar(2), lerp(.4, .75, R()), lerp(.7, 1.05, R()), CLOUD, { drag: 4 }); } },
    // 발을 디딜 때
    step(p, s = 1, n = 3, back = V()) {
      for (let i = 0; i < n; i++) dust.puff(p.clone().add(V((R() - .5) * .3 * s, .08 * s, (R() - .5) * .3 * s)), back.clone().add(V((R() - .5) * 2.2 * s, lerp(.5, 1.3, R()) * s, (R() - .5) * 2.2 * s)), lerp(.35, .6, R()), lerp(.35, .65, R()) * s, color, { drag: 3 });
    },
    // 빠르게 지나갈 때 몸 주위의 바람 줄기
    gust(p, d, h, w, speed, a = 150) {
      wind.emit(p.clone().addScaledVector(sideOf(d), (R() < .5 ? -1 : 1) * lerp(.6, 1, R()) * w).addScaledVector(d, (R() - .3) * w).add(V(0, lerp(.2, 1, R()) * h, 0)), d.clone().multiplyScalar(-speed), .24, .045, [255, 255, 255, a]);
    },
    // 부딪힌 순간
    impact(p, size, ground = null, r = 2.2) {
      star(p, size, .2); ring(ground || p.clone().setY(0), r, .3);
      for (let i = 0; i < 8; i++) wind.emit(p, V(R() - .5, R() * .7 - .1, R() - .5).normalize().multiplyScalar(lerp(5, 9, R())), .24, .07, [255, 224, 130, 255]);
      k.burst(p.clone(), 8, .9);
    },
    feathers(p, n, v = 2.4) {
      for (let i = 0; i < n; i++) feather.emit(p, V(R() - .5, R() * .6, R() - .5).normalize().multiplyScalar(v * lerp(.6, 1.4, R())), lerp(1.1, 2, R()), lerp(.16, .26, R()), [[238, 240, 245], [168, 176, 190], [120, 128, 146]][i % 3], { quat: new Q(R(), R(), R(), R()).normalize(), spin: lerp(3, 7, R()), drag: 1.9, floor: .03 });
    },
  };
  return k;
}
/* 발뼈가 가장 낮아지는 순간마다 부른다 */
export function steps(c, a, names, high, fn) {
  const feet = names.map(n => ({ b: bone(a, n), y: 9, down: false, last: -1 }));
  c.post.push((dt, t) => {
    if (!a.o.visible || !dt) return;
    feet.forEach(f => { const p = at(f.b), y = p.y - a.p.y; if (f.down && y > f.y + 1e-4 && y < high && t - f.last > .12) { f.last = t; fn(p.setY(a.p.y), t); } f.down = y < f.y - 1e-4; f.y = y; });
  });
}
