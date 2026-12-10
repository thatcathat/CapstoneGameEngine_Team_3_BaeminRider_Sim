// 게임 시작 연출: 집에서 걸어 나오고, 카메라가 한 바퀴 돌아 게임 카메라(거리 7 m, 26도, 화각 58도)에 멈춘다.
// 좌표: 원점 = 지금의 시작 위치, 문은 +X 쪽 벽(x 2.4, z -5.83).
import { THREE, V, Actor, clamp, smooth, lerp, rad, PIVOT } from './core.js';
import { loadMap } from './start-map.js';

const DOOR = { x: 2.41, z: -5.83, half: .9, floor: .14, top: 2.24 };
// 걷는 길: 현관 안 → 문 → 보도에서 방향을 틀어 교차로 쪽
const WALK = new THREE.CatmullRomCurve3([[.7, -5.83], [2.1, -5.83], [3.7, -5.8], [5.2, -5.3], [6.15, -4.1], [6.6, -2.6], [6.85, -.8]].map(p => V(p[0], 0, p[1])), false, 'centripetal');
const LENGTH = WALK.getLength(), START = 1, PACE = 1.75, RAMP = .45, ARRIVE = START + LENGTH / PACE + RAMP;
const ROAD = Math.atan2(.15, 1), FINAL = .02; // 도로의 방향, 라이더가 마지막에 보는 방향
const END = FINAL * 180 / Math.PI - 180; // 게임 카메라: 라이더 바로 뒤
// 시간, 방위(라이더에서 본 카메라, 90=문 정면), 올려다보는 각, 거리, 보는 높이, 화각
const ORBIT = {
  front: [[0, 70, 5, 5.7, 1.2, 40], [2.2, 78, 3, 3.3, 1.22, 42], [3.35, 28, 6, 2.8, 1.3, 46], [4.3, -52, 9, 2.45, 1.42, 50], [5.1, -130, 12, 2.4, 1.55, 54], [6.5, END, 26, 7, 2.04, 58]],
  eyes: [[0, 90, 0, 2.9, 1.25, 52], [3.3, 80, 3, 2.9, 1.25, 52], [4.2, 10, 7, 2.8, 1.35, 52], [4.95, -62, 10, 2.5, 1.45, 53], [5.75, -134, 12, 2.45, 1.55, 55], [7.1, END, 26, 7, 2.04, 58]],
};
export const DURATION = { front: 8.4, eyes: 8.9 };

// 꺾이지 않고 지나치지도 않는 보간(단조 3차)
function track(keys) {
  const n = keys.length, w = keys[0].length - 1, tan = keys.map(() => Array(w).fill(0));
  for (let c = 0; c < w; c++) for (let i = 1; i < n - 1; i++) {
    const h0 = keys[i][0] - keys[i - 1][0], h1 = keys[i + 1][0] - keys[i][0], a = (keys[i][c + 1] - keys[i - 1][c + 1]) / h0, b = (keys[i + 1][c + 1] - keys[i][c + 1]) / h1;
    tan[i][c] = a * b <= 0 ? 0 : 3 * (h0 + h1) / ((2 * h1 + h0) / a + (h1 + 2 * h0) / b);
  }
  return t => {
    let i = 0; while (i < n - 2 && t > keys[i + 1][0]) i++;
    const h = keys[i + 1][0] - keys[i][0], u = clamp((t - keys[i][0]) / h), u2 = u * u, u3 = u2 * u;
    return tan[0].map((_, c) => (2 * u3 - 3 * u2 + 1) * keys[i][c + 1] + (u3 - 2 * u2 + u) * h * tan[i][c] + (3 * u2 - 2 * u3) * keys[i + 1][c + 1] + (u3 - u2) * h * tan[i + 1][c]);
  };
}
const orbit = { front: track(ORBIT.front), eyes: track(ORBIT.eyes) };

function walked(t) { // 천천히 출발해 천천히 멈춘다
  const d = clamp(t - START, 0, ARRIVE - START), end = ARRIVE - START, v = PACE;
  if (d < RAMP) return v * d * d / (2 * RAMP);
  if (d > end - RAMP) return LENGTH - v * (end - d) ** 2 / (2 * RAMP);
  return v * (d - RAMP / 2);
}
const ground = x => lerp(DOOR.floor, 0, smooth(3, 3.35, x));

export class Opening {
  constructor(canvas) {
    this.canvas = canvas; const r = this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, preserveDrawingBuffer: true });
    r.setPixelRatio(Math.min(devicePixelRatio, 2)); r.shadowMap.enabled = true; r.shadowMap.type = THREE.PCFSoftShadowMap;
    const s = this.scene = new THREE.Scene(); s.background = new THREE.Color(0x9ccbe8); s.fog = new THREE.Fog(0xb9dcee, 45, 120);
    s.add(new THREE.HemisphereLight(0xcfe3ff, 0xa79d8c, 1.75));
    const sun = new THREE.DirectionalLight(0xffdcb4, 2.5); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048); sun.shadow.bias = -.0006; sun.shadow.normalBias = .03;
    Object.assign(sun.shadow.camera, { left: -26, right: 26, top: 26, bottom: -26, near: 1, far: 130 }); sun.position.set(36, 44, 10); sun.target.position.set(6, 0, -3); s.add(sun, sun.target);
    this.camera = new THREE.PerspectiveCamera(58, 1, .05, 400); this.free = null; this.mode = 'front'; this.t = 0;
    this.group = new THREE.Group(); s.add(this.group); this.mixers = [];
  }
  async build() {
    this.group.add(await loadMap()); this.buildHome();
    this.rider = new Actor(this, 'Rider_Default', { clip: 'Idle_Rider' }); this.head = null;
    this.rider.mesh.traverse(o => { if (o.isBone && /Head$/.test(o.name)) this.head ??= o; });
    const clip = n => { const c = this.rider.clips.find(c => c.name.includes(n)), a = this.rider.mixer.clipAction(c); a.play(); return a; };
    this.rider.mixer.stopAllAction(); this.idle = clip('Idle'); this.walk = clip('Walk');
    // 거리에 생기를 주는 차와 행인(게임에서는 원래 있는 교통과 행인이 보인다)
    this.cars = [[12.5, 38, -8], [9.4, -78, 8]].map(([x, z, v], i) => ({ a: new Actor(this, i ? 'Car_Npc2' : 'Car_Npc1'), x, z, v }));
    this.people = [['Npc2', -4.5, 13.2, 1.25, Math.PI / 2 + .1], ['Npc4', 16.4, -14, 1.2, ROAD]].map(([n, x, z, v, yaw]) => ({ a: new Actor(this, n, { clip: 'Walk' }), x, z, v, yaw }));
  }
  buildHome() {
    const mat = (c, e = 0) => new THREE.MeshStandardMaterial({ color: c, roughness: .9, emissive: c, emissiveIntensity: e, side: THREE.DoubleSide });
    const box = (a, b, m, to = this.group) => { const o = new THREE.Mesh(new THREE.BoxGeometry(b[0] - a[0], b[1] - a[1], b[2] - a[2]), m); o.position.set((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2); o.castShadow = o.receiveShadow = true; to.add(o); return o; };
    const wall = mat(0xe6cfa6, .28), z0 = -6.93, z1 = -4.73;
    box([-1, .04, z0], [2.32, .14, z1], mat(0xa87848, .22)); box([-1, 2.5, z0], [2.32, 2.56, z1], mat(0xf0e2c4, .4));
    box([-1, .14, z0 - .05], [2.32, 2.5, z0], wall); box([-1, .14, z1], [2.32, 2.5, z1 + .05], wall); box([-1.05, .14, z0], [-1, 2.5, z1], mat(0xd9bd92, .25));
    box([2.28, 2.2, z0], [2.36, 2.56, z1], wall);
    // 신발장, 그림, 깔개: 안이 빈 상자로 보이지 않을 만큼만
    box([-.7, .14, z0], [.5, .95, z0 + .28], mat(0x8d6a46, .15)); box([-.5, 1.35, z0], [.2, 1.85, z0 + .03], mat(0x6fa3a0, .25)); box([.4, .14, -6.45], [1.7, .155, -5.2], mat(0x5f8f86, .2));
    const lamp = new THREE.PointLight(0xffd08a, 5, 5, 1.6); lamp.position.set(.7, 2.2, -5.83); this.group.add(lamp);
    this.leaf = new THREE.Group(); this.leaf.position.set(DOOR.x, 0, DOOR.z - DOOR.half); this.group.add(this.leaf);
    const glass = new THREE.MeshStandardMaterial({ color: 0x445e69, roughness: .35 }), metal = mat(0x747e80);
    box([-.045, .15, .005], [.045, 2.235, DOOR.half * 2 - .005], glass, this.leaf); box([.24, .98, 1.44], [.3, 1.4, 1.53], metal, this.leaf); for (const y of [1.02, 1.32]) box([.04, y, 1.45], [.26, y + .05, 1.52], metal, this.leaf);
  }
  restart() { this.t = 0; }
  // 시각 t 의 장면 전체를 다시 계산하므로 되감아도 같은 그림이 나온다.
  pose(t) {
    const d = walked(t), u = clamp(d / LENGTH), p = WALK.getPointAt(u), q = WALK.getTangentAt(u), speed = (walked(t + .01) - walked(t - .01)) / .02, r = this.rider;
    r.p.set(p.x, ground(p.x), p.z); r.o.rotation.y = lerp(Math.atan2(q.x, q.z), FINAL, smooth(.9, 1, u));
    const w = smooth(0, .9, speed); this.walk.setEffectiveWeight(w); this.idle.setEffectiveWeight(1 - w);
    if (this.neck) this.head.quaternion.copy(this.neck); // 지난 프레임에 돌린 고개를 되돌린 뒤 걷기 동작을 입힌다
    this.walk.time = d / 1.4 % this.walk.getClip().duration; this.idle.time = t % this.idle.getClip().duration; r.mixer.update(0);
    if (this.head) { this.neck = this.head.quaternion.clone(); // 돌기 직전에 갈 쪽을 먼저 본다
      const look = .5 * smooth(2.1, 2.9, t) * (1 - smooth(3.4, 4.3, t)), right = new THREE.Quaternion().setFromAxisAngle(V(0, 1, 0), -look);
      r.o.updateMatrixWorld(true); const world = this.head.getWorldQuaternion(new THREE.Quaternion()), up = this.head.parent.getWorldQuaternion(new THREE.Quaternion()).invert(); this.head.quaternion.copy(up.multiply(right.multiply(world)));
    }
    const open = smooth(.45, 1.35, t) * (1 - smooth(3.1, 4.2, t)); this.leaf.rotation.y = open * rad(88);
    for (const c of this.cars) { const z = c.z + c.v * t, yaw = c.v > 0 ? ROAD : ROAD + Math.PI; c.a.p.set(c.x + .15 * z, -.14, z); c.a.o.rotation.y = yaw; }
    for (const n of this.people) { n.a.p.set(n.x + Math.sin(n.yaw) * n.v * t, 0, n.z + Math.cos(n.yaw) * n.v * t); n.a.o.rotation.y = n.yaw; n.a.mixer.setTime(t * .9); }
  }
  shot(t, out) {
    const k = orbit[this.mode](t), body = this.rider.p, az = rad(k[0]), pitch = rad(k[1]), focus = V(body.x, body.y + k[3], body.z), back = V(Math.sin(az) * Math.cos(pitch), Math.sin(pitch), Math.cos(az) * Math.cos(pitch));
    out.pos = focus.clone().addScaledVector(back, k[2]); out.yaw = az + Math.PI; out.pitch = -pitch; out.fov = k[4];
    this.rider.show(true);
    if (this.mode === 'eyes' && t < 3.4) { // 눈에서 출발: 문을 나서며 앞으로 빠져나가 뒤를 돌아본다
      const heading = this.rider.o.rotation.y, bob = Math.sin(walked(t) / .7 * Math.PI) * .018, eye = V(body.x + Math.sin(heading) * .16, body.y + 1.5 + bob, body.z + Math.cos(heading) * .16);
      const s = smooth(1.75, 3.4, t), move = s * s * (3 - 2 * s) * .35 + s * .65;
      out.pos = eye.lerp(out.pos, move); out.pos.z += Math.sin(move * Math.PI) * .75; // 라이더 옆으로 비켜 지나간다
      out.yaw = lerp(Math.PI / 2, az - Math.PI, smooth(1.8, 3.4, t)); out.pitch = lerp(0, -pitch, s); out.fov = lerp(62, k[4], s);
      this.rider.show(t > 1.95);
    }
    return out;
  }
  draw() {
    const w = this.canvas.clientWidth, h = this.canvas.clientHeight, c = this.camera; if (!w || !h) return;
    if (this.w !== w || this.h !== h) { this.renderer.setSize(w, h, false); this.w = w; this.h = h; }
    this.pose(this.t); const s = this.shot(this.t, {});
    if (this.free) { const f = this.free, p = this.rider.p; this.rider.show(true); s.yaw = f.yaw; s.pitch = -f.pitch; s.fov = 58; s.pos = V(p.x - Math.sin(f.yaw) * Math.cos(f.pitch) * f.dist, p.y + 1.6 + Math.sin(f.pitch) * f.dist, p.z - Math.cos(f.yaw) * Math.cos(f.pitch) * f.dist); }
    c.position.copy(s.pos); c.rotation.set(s.pitch, s.yaw + Math.PI, 0, 'YXZ'); c.fov = s.fov; c.aspect = w / h; c.updateProjectionMatrix();
    this.last = s; PIVOT.value.copy(this.rider.p); this.renderer.render(this.scene, c);
  }
  get bars() { const e = DURATION[this.mode] - 1.7; return 1 - smooth(e - .7, e, this.t); }
  get cover() { return 1 - smooth(0, .5, this.t); }
}
