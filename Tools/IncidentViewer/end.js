// 하루가 끝나는 연출: 게임 카메라 → 줌아웃하며 하늘로 → 영수증이 펄럭이며 날아와 렌즈에 붙고 정산 화면이 된다.
import { THREE, V, Actor, clamp, smooth, lerp, rad, PIVOT } from './core.js';
import { loadMap } from './start-map.js';
import { Receipt, Sheet, PAPER } from './end-receipt.js';
import { Sky } from './end-sky.js';

export const LAND = 6.15, DURATION = 9.2;
const RIDER = V(6.85, 0, -.8), ROAD = Math.atan2(.15, 1), PRESS = .74, TILT = -.075; // 부딪힌 순간의 거리(1 = 정산 화면 크기)와 비뚤어진 각도
// 시간, 카메라 x·y·z(라이더 기준), 보는 방향(0 = +Z, 노을은 100), 올려보는 각, 화각
const CAMERA = [[0, 0, 5.11, -6.29, 0, -26, 58], [.35, 0, 5.11, -6.29, 0, -26, 58], [1.7, -.6, 13.5, -14.5, 1, -39, 58], [2.8, -2.5, 32, -29, 5, -44, 58], [3.7, -6, 52, -35, 20, -22, 58], [4.6, -10, 66, -32, 48, 9, 58], [5.6, -12, 73, -28, 66, 23, 58], [9.5, -11, 76, -26, 69, 25, 58]];
// 시간, 화면 앞 x·y·거리(종이 높이 = 1), 회전 x·y·z
const FLIGHT = [[3.5, 4.6, -4.7, 5.2, -6.9, 2.5, -1.5], [4.15, 2.3, -1.1, 4.3, -5.2, 1.1, -.5], [4.75, -1.6, .55, 3.3, -2.6, -.7, .5], [5.35, .8, .4, 2.5, -.6, .55, -.32], [5.85, .2, .12, 1.5, .24, -.2, .1], [LAND, 0, 0, 0, 0, 0, TILT]];

// 꺾이지 않고 지나치지 않는 보간. hit > 0 이면 마지막에 속도를 줄이지 않고 부딪힌다.
function track(keys, hit = 0) {
  const n = keys.length, w = keys[0].length - 1, tan = keys.map(() => Array(w).fill(0)), slope = (i, c) => (keys[i + 1][c + 1] - keys[i][c + 1]) / (keys[i + 1][0] - keys[i][0]);
  for (let c = 0; c < w; c++) {
    for (let i = 1; i < n - 1; i++) { const h0 = keys[i][0] - keys[i - 1][0], h1 = keys[i + 1][0] - keys[i][0], a = slope(i - 1, c), b = slope(i, c); tan[i][c] = a * b <= 0 ? 0 : 3 * (h0 + h1) / ((2 * h1 + h0) / a + (h1 + 2 * h0) / b); }
    if (hit) { tan[0][c] = slope(0, c); tan[n - 1][c] = slope(n - 2, c) * hit; }
  }
  return t => {
    let i = 0; while (i < n - 2 && t > keys[i + 1][0]) i++;
    const h = keys[i + 1][0] - keys[i][0], u = clamp((t - keys[i][0]) / h), u2 = u * u, u3 = u2 * u;
    return tan[0].map((_, c) => (2 * u3 - 3 * u2 + 1) * keys[i][c + 1] + (u3 - 2 * u2 + u) * h * tan[i][c] + (3 * u2 - 2 * u3) * keys[i + 1][c + 1] + (u3 - u2) * h * tan[i + 1][c]);
  };
}

export class Ending {
  constructor(canvas) {
    this.canvas = canvas; const r = this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, preserveDrawingBuffer: true });
    r.setPixelRatio(Math.min(devicePixelRatio, 2)); r.autoClear = false; r.shadowMap.enabled = true; r.shadowMap.type = THREE.PCFSoftShadowMap;
    const s = this.scene = new THREE.Scene(); s.fog = new THREE.Fog(0xffffff, 55, 190); this.hemi = new THREE.HemisphereLight(0xffffff, 0xffffff, 1);
    const sun = this.sun = new THREE.DirectionalLight(0xffffff, 1); sun.castShadow = true; sun.shadow.mapSize.set(4096, 4096); sun.shadow.bias = -.0006; sun.shadow.normalBias = .05;
    Object.assign(sun.shadow.camera, { left: -70, right: 70, top: 60, bottom: -40, near: 1, far: 260 }); sun.position.set(119, 38, -20); sun.target.position.copy(RIDER); s.add(this.hemi, sun, sun.target);
    this.camera = new THREE.PerspectiveCamera(58, 1, .1, 700); this.group = new THREE.Group(); s.add(this.group); this.mixers = []; this.t = 0; this.free = null;
    this.eye = track(CAMERA); this.flight = track(FLIGHT, 1.5);
  }
  async build() {
    const [near, far] = await Promise.all([loadMap(), loadMap('far')]); this.group.add(near, far); this.windows = [];
    for (const o of far.children) o.castShadow = false;
    for (const o of [...near.children, ...far.children]) if (o.material.userData.evening) { o.material.emissive = new THREE.Color(0xffc069); this.windows.push(o.material); }
    this.sky = new Sky(this.scene); this.rider = new Actor(this, 'Rider_Default', { clip: 'Idle_Rider' }); this.rider.p.copy(RIDER);
    this.cars = [[12.5, 46, -7], [9.4, -70, 8], [12.5, 96, -7.5]].map(([x, z, v], i) => ({ a: new Actor(this, i % 2 ? 'Car_Npc2' : 'Car_Npc1'), x, z, v }));
    this.people = [['Npc2', -4.5, 13.2, 1.25, Math.PI / 2 + .1], ['Npc4', 16.4, -14, 1.2, ROAD], ['Npc2', 5.6, 24, 1.15, ROAD + Math.PI]].map(([n, x, z, v, yaw]) => ({ a: new Actor(this, n, { clip: 'Walk' }), x, z, v, yaw }));
    // 렌즈 앞 장면: 어두워지는 막, 종이
    this.front = new THREE.Scene(); this.lens = new THREE.PerspectiveCamera(58, 1, .02, 60); this.receipt = new Receipt(); this.sheet = new Sheet(this.receipt.texture);
    const veil = (w, h, frag) => new THREE.Mesh(new THREE.PlaneGeometry(w, h), new THREE.ShaderMaterial({ transparent: true, depthTest: false, depthWrite: false, uniforms: { a: { value: 0 } }, vertexShader: 'varying vec2 vU; void main(){ vU=uv; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }', fragmentShader: `uniform float a; varying vec2 vU; void main(){ ${frag} }` }));
    this.dim = veil(200, 120, 'gl_FragColor=vec4(.11,.13,.17,a);'); this.dim.position.z = -40;
    this.sheet.mesh.renderOrder = 2; this.front.add(this.dim, this.sheet.mesh); this.look('sunset');
  }
  look(name) {
    const k = this.sky.set(name); this.scene.fog.color.copy(k.horizon); this.hemi.color.copy(k.top); this.hemi.groundColor.copy(k.bottom); this.hemi.intensity = k.ambient; this.sun.color.copy(k.lightColor); this.sun.intensity = k.light;
    for (const m of this.windows) m.emissiveIntensity = k.window;
    this.sheet.material.uniforms.warm.value.set(...(k.dusk ? [.86, .88, 1] : [1, .86, .74]));
  }
  // 1080 높이 기준 종이의 화면 배율. 버튼을 같은 자리에 겹치는 데도 쓴다.
  get fit() { return Math.min(this.h / 1080, this.w / 840); }
  pose(t) {
    const r = this.rider; r.action.time = t % r.action.getClip().duration; r.mixer.update(0);
    for (const c of this.cars) { const z = c.z + c.v * t; c.a.p.set(c.x + .15 * z, -.14, z); c.a.o.rotation.y = c.v > 0 ? ROAD : ROAD + Math.PI; }
    for (const n of this.people) { n.a.p.set(n.x + Math.sin(n.yaw) * n.v * t, 0, n.z + Math.cos(n.yaw) * n.v * t); n.a.o.rotation.y = n.yaw; n.a.mixer.setTime(t * .9); }
  }
  paper(t) {
    const m = this.sheet.mesh, after = t - LAND, dist = this.h / (PAPER.h * this.fit) / (2 * Math.tan(rad(29))); m.visible = t > FLIGHT[0][0];
    this.dim.material.uniforms.a.value = .2 * smooth(LAND - .05, LAND + .55, t); if (!m.visible) return;
    const f = this.flight(t), a = Math.max(0, after), flying = after < 0, sway = flying ? 1 - smooth(LAND - .6, LAND - .05, t) : 0, rest = 1 - smooth(.6, .78, a);
    if (flying) {
      m.position.set(f[0] + Math.sin(t * 7.3) * .07 * sway, f[1] + Math.sin(t * 9.1 + 1) * .06 * sway, -(dist * PRESS + f[2]));
      m.rotation.set(f[3] + Math.sin(t * 8.2) * .16 * sway, f[4] + Math.sin(t * 6.1 + 2) * .2 * sway, f[5]);
      this.sheet.bend(t, lerp(.14, .68, sway), lerp(.25, 1.7, smooth(LAND - .5, LAND - .04, t)), .32 * Math.sin(t * 4.1) * sway + .42 * (1 - sway));
    } else {
      // 렌즈를 덮칠 만큼 크게 부딪히고, 비뚤게 붙은 채 살짝 미끄러진 뒤 제자리로 물러난다
      const b = Math.max(0, a - .09), back = 1 - Math.exp(-b * 9) * Math.cos(b * 11) * rest, slip = smooth(.1, .6, a);
      m.position.set(0, .035 * (1 - slip) * smooth(0, .05, a), -dist * lerp(PRESS, 1, back)); m.rotation.set(0, 0, TILT * (1 - slip));
      // 가운데부터 끝까지 찰싹 붙고, 위아래 끝은 바람에 두어 번 들렸다 다시 붙는다
      const held = .5 * smooth(0, .09, a) - .26 * Math.max(0, Math.sin((a - .1) * 19)) * Math.exp(-(a - .1) * 4.5) * smooth(.1, .14, a) * rest;
      this.sheet.bend(t, .5 * Math.exp(-a * 3) * rest, lerp(1.7, 3.2, smooth(0, .12, a)), .42 * Math.exp(-a * 26) * rest, Math.max(.001, held));
    }
    this.sheet.material.uniforms.calm.value = smooth(LAND + .05, LAND + .7, t);
  }
  draw() {
    const w = this.canvas.clientWidth, h = this.canvas.clientHeight, c = this.camera, t = this.t; if (!w || !h) return;
    if (this.w !== w || this.h !== h) { this.renderer.setSize(w, h, false); this.w = w; this.h = h; }
    this.pose(t); const k = this.eye(t), a = Math.max(0, t - LAND), jolt = Math.exp(-a * 6) * Math.sin(a * 38), kick = t < LAND ? 0 : Math.exp(-a * 7) * smooth(0, .04, a), drift = smooth(.1, 1.2, a); // 종이는 렌즈에 붙어 있고 뒤의 하늘만 흔들린다
    let yaw = rad(k[3]) + Math.sin(a * 31) * Math.exp(-a * 6) * .016 + Math.sin(a * 1.3) * .009 * drift, pitch = rad(k[4]) + jolt * .03 + kick * .035 + Math.sin(a * 1.9) * .006 * drift; if (this.free) { yaw = this.free.yaw; pitch = this.free.pitch; }
    c.position.set(RIDER.x + k[0], k[1], RIDER.z + k[2]); c.rotation.set(pitch, yaw + Math.PI, jolt * .016, 'YXZ'); c.fov = k[5] + kick * 7; c.aspect = this.lens.aspect = w / h; c.updateProjectionMatrix(); this.lens.updateProjectionMatrix(); this.last = { yaw, pitch };
    PIVOT.value.copy(this.rider.p); this.sky.update(t, c); this.paper(t);
    this.renderer.clear(); this.renderer.render(this.scene, c); if (!this.free) { this.renderer.clearDepth(); this.renderer.render(this.front, this.lens); }
  }
}
