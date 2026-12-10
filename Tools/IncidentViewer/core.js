// 게임 환경의 간략판. 카메라·중력·월드 굽음·라이더 사고 반응은 게임 설정값을 그대로 쓴다.
// 좌표: +Z = 라이더 진행 방향, +Y = 위, 라이더의 오른쪽 = -X.
import * as THREE from 'three';
import { FBXLoader } from 'three/addons/loaders/FBXLoader.js';
import * as SkeletonUtils from 'three/addons/utils/SkeletonUtils.js';

export const CURVATURE = { value: 0.002 }, PIVOT = { value: new THREE.Vector3() };
const plainProject = THREE.ShaderChunk.project_vertex;
THREE.ShaderChunk.common += '\nuniform vec3 uPivot; uniform float uCurve;\n';
THREE.ShaderChunk.project_vertex = plainProject.replace('gl_Position = projectionMatrix * mvPosition;', `
  #ifndef FLAT_WORLD
  { vec4 wp = vec4(transformed, 1.0);
    #ifdef USE_BATCHING
      wp = batchingMatrix * wp;
    #endif
    #ifdef USE_INSTANCING
      wp = instanceMatrix * wp;
    #endif
    wp = modelMatrix * wp; vec2 d = wp.xz - uPivot.xz;
    mvPosition.xyz -= (viewMatrix * vec4(0.0, dot(d, d) * uCurve, 0.0, 0.0)).xyz; }
  #endif
  gl_Position = projectionMatrix * mvPosition;`);
THREE.Material.prototype.onBeforeCompile = function (shader) {
  shader.uniforms.uPivot = PIVOT; shader.uniforms.uCurve = CURVATURE;
  if (this.isMeshDepthMaterial) shader.vertexShader = '#define FLAT_WORLD\n' + shader.vertexShader;
};

export const V = (x = 0, y = 0, z = 0) => new THREE.Vector3(x, y, z);
export const lerp = (a, b, t) => a + (b - a) * t;
export const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
export const smooth = (a, b, x) => { const t = clamp((x - a) / (b - a)); return t * t * (3 - 2 * t); };
export const rad = d => d * Math.PI / 180;
export function rng(seed) { return () => { seed |= 0; seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
// AnimationCurve(직선 키프레임) 근사
export const curve = keys => t => { for (let i = 1; i < keys.length; i++) if (t <= keys[i][0]) return lerp(keys[i - 1][1], keys[i][1], smooth(keys[i - 1][0], keys[i][0], t)); return keys[keys.length - 1][1]; };
export function noise1(seed, t) { const h = n => { const s = Math.sin(n * 127.1 + seed * 311.7) * 43758.5453; return s - Math.floor(s); }; const i = Math.floor(t), f = t - i; return lerp(h(i), h(i + 1), f * f * f * (f * (f * 6 - 15) + 10)); }

/* ---------- 모델 ---------- */
const manager = new THREE.LoadingManager();
const BLANK = 'data:image/gif;base64,R0lGODlhAQABAIAAAP///wAAACH5BAAAAAAALAAAAAABAAEAAAICRAEAOw==';
manager.setURLModifier(u => /\.(png|jpe?g|tga|psd)$/i.test(u) && !u.startsWith('/Assets/') ? BLANK : u);
const texLoader = new THREE.TextureLoader(), texCache = {};
export function texture(path) {
  if (texCache[path]) return texCache[path];
  const t = texLoader.load('/' + path); t.colorSpace = THREE.SRGBColorSpace; t.wrapS = t.wrapT = THREE.RepeatWrapping; t.anisotropy = 4;
  return texCache[path] = t;
}
// 게임 프리팹의 Alignment 배율(원본 cm × 배율). 배열이면 [x, y, z].
const SCALE = {
  Rider: 1.91, Rider_Default: 1.986, Npc1: 1.93, Npc2: 1.83, Npc3: 2.11, Npc4: 1.97, Npc5: 1.96, Muscle: 3.25, CatBoxer_Anim: 1.6, Cat: .86, Chicken: .749, Dino: 13.1, Dog: 1.36,
  Duck: .623, Monkey: 1.45, Pigeon: 1.22, creeper: 6.54, Box: .6, Car_Npc1: [3.108, 3.363, 4.254], Car_Npc2: [3.108, 3.363, 4.254], Car_Truck: 6.5,
  Hydrant: 1, Manhole: 2.241, Refriger: 1, Shell: [.568, .746, .574], Sofa: 1, Tire: .966, Washing: 1,
};
const YAW = { Cat: 60, Dog: 83.7 }; // 프리팹 Alignment 회전(좌우 반전 좌표라 부호 반대)
const LIB = {};
export async function loadModels(names, progress) {
  const map = await (await fetch('models.json')).json();
  let done = 0;
  const pictures = ['Art/Roads/WetMud.png', 'Art/UI/FlyerPrototype.png'].map(x => texture('Assets/_Game/' + x)); new Image().src = '/Assets/_Game/Art/UI/PigeonFlockIcon.png';
  await Promise.all(names.map(async name => {
    const info = map[name], loader = new FBXLoader(manager);
    loader.setResourcePath('/none/');
    const root = await loader.loadAsync('/' + info.path);
    root.traverse(o => {
      if (!o.isMesh) return;
      const make = m => {
        const d = info.mats[m.name] || info.mats['*'] || { col: [.8, .8, .8], sm: .3 };
        return new THREE.MeshStandardMaterial({ name: m.name, map: d.tex ? texture(d.tex) : null, color: new THREE.Color().setRGB(...d.col, THREE.SRGBColorSpace), roughness: 1 - d.sm * .6, side: THREE.DoubleSide });
      };
      o.material = Array.isArray(o.material) ? o.material.map(make) : make(o.material);
      o.castShadow = o.receiveShadow = true; o.frustumCulled = false;
      if (o.geometry.attributes.color) o.geometry.deleteAttribute('color');
    });
    const lights = []; root.traverse(o => { if (o.isLight || o.isCamera) lights.push(o); }); lights.forEach(l => l.removeFromParent());
    root.updateMatrixWorld(true);
    const box = new THREE.Box3(); root.traverse(o => { if (o.isMesh) { if (o.isSkinnedMesh) { o.computeBoundingBox(); box.union(o.boundingBox.clone().applyMatrix4(o.matrixWorld)); } else box.expandByObject(o, true); } });
    LIB[name] = { root, box, clips: root.animations }; progress?.(++done, names.length, name);
  }));
  while ([...pictures, ...Object.values(texCache)].some(t => !t.image?.complete)) await new Promise(r => setTimeout(r, 50));
  return LIB;
}
export const library = LIB;

export class Actor {
  constructor(stage, name, { height, clip, yaw = 0, speed = 1, centre = false } = {}) {
    const lib = LIB[name]; this.name = name; this.stage = stage;
    this.o = new THREE.Group(); this.body = new THREE.Group(); this.o.add(this.body);
    const m = SkeletonUtils.clone(lib.root), s = lib.box.getSize(V()), c = lib.box.getCenter(V());
    const q = SCALE[name], k = height ? V(1, 1, 1).multiplyScalar(height / s.y) : Array.isArray(q) ? V(...q).multiplyScalar(.01) : V(1, 1, 1).multiplyScalar(q * .01);
    const holder = new THREE.Group(); holder.scale.copy(k); holder.rotation.y = yaw + rad(YAW[name] || 0);
    m.position.sub(V(c.x, centre ? c.y : lib.box.min.y, c.z)); holder.add(m); this.body.add(holder); this.holder = holder; this.mesh = m;
    this.size = s.multiply(k);
    this.clips = lib.clips; if (lib.clips.length) { this.mixer = new THREE.AnimationMixer(m); stage.mixers.push(this.mixer); }
    if (clip) this.play(clip, speed, 0);
    stage.group.add(this.o);
  }
  get p() { return this.o.position; }
  play(clip, speed = 1, fade = .12, once = false) {
    const c = this.clips.find(x => x.name.split('|').pop() === clip) || this.clips.find(x => x.name.includes(clip));
    if (!c || !this.mixer) return this; if (this.clipName === clip) { this.action.timeScale = speed; return this; }
    const a = this.mixer.clipAction(c); a.reset(); a.timeScale = speed; a.setLoop(once ? THREE.LoopOnce : THREE.LoopRepeat, Infinity); a.clampWhenFinished = once;
    a.play(); if (this.action && fade) a.crossFadeFrom(this.action, fade, false); else this.action?.stop();
    this.action = a; this.clipName = clip; return this;
  }
  face(dir) { if (dir.x || dir.z) this.o.rotation.y = Math.atan2(dir.x, dir.z); return this; }
  turn(dir, rate) { const d = Math.atan2(dir.x, dir.z); let a = d - this.o.rotation.y; a = Math.atan2(Math.sin(a), Math.cos(a)); this.o.rotation.y += clamp(a, -rate, rate); }
  show(v) { this.o.visible = v; return this; }
  eachMaterial(fn) { this.mesh.traverse(o => { if (o.isMesh) { if (!o.userData.own) { o.material = Array.isArray(o.material) ? o.material.map(m => m.clone()) : o.material.clone(); o.userData.own = true; } [].concat(o.material).forEach(fn); } }); }
}

/* ---------- 파티클(유니티 ParticleSystem 의 Emit 방식) ---------- */
const FADE = t => t < .35 ? lerp(1, .8, t / .35) : lerp(.8, 0, (t - .35) / .65);
export const SIZE_DEFAULT = curve([[0, .8], [.17, 1], [1, 0]]), SIZE_STEAM = curve([[0, .38], [1, 1.35]]);
const quad = new THREE.PlaneGeometry(1, 1), ball = new THREE.SphereGeometry(.5, 16, 12);
export function canvasTexture(size, fn) {
  const c = document.createElement('canvas'); c.width = c.height = size; const g = c.getContext('2d'), d = g.createImageData(size, size);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) d.data.set(fn((x + .5) / size * 2 - 1, 1 - (y + .5) / size * 2), (y * size + x) * 4);
  g.putImageData(d, 0, 0); const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; return t;
}
const inv = (a, b, x) => clamp((x - a) / (b - a));
export const TEX = {
  steam: canvasTexture(32, (u, v) => { const l = .87 + .08 * Math.cos(Math.atan2(v, u) * 5), d = Math.hypot(u, v), s = inv(.2, l, d); return [255, 255, 255, 240 * (1 - s * s * (3 - 2 * s))]; }),
  ring: punch(true), star: punch(false),
};
function punch(ring) {
  return canvasTexture(64, (a, b) => { const u = Math.abs(a * 1.13), v = Math.abs(b * 1.13);
    const e = ring ? .74 + Math.abs(Math.hypot(u, v) - .83) * 3.7 : Math.min(u + 2.8 * v, v + 2.8 * u), f = 1 - inv(.79, .86, e);
    return [lerp(66, 255, f), lerp(34, 255, f), lerp(33, 255, f), 255 * (1 - inv(.98, 1.045, e))]; });
}
export class Particles {
  // mode: bill | stretch | mesh. 게임의 Sprites/Default 파티클은 월드 굽음을 받지 않는다(curved=false 로 재현).
  constructor(stage, { mode = 'bill', gravity = 0, size = SIZE_DEFAULT, fade = FADE, map = null, cap = 128, curved = mode === 'mesh', geo = ball, color = null, roughness = .3, additive = false } = {}) {
    Object.assign(this, { mode, gravity, sizeCurve: size, fade, list: [], cap });
    if (mode === 'mesh') {
      this.mesh = new THREE.InstancedMesh(geo, new THREE.MeshStandardMaterial({ color: color ?? 0xffffff, roughness }), cap);
      this.mesh.instanceColor = new THREE.InstancedBufferAttribute(new Float32Array(cap * 3).fill(1), 3);
    } else {
      const g = quad.clone(); this.col = new THREE.InstancedBufferAttribute(new Float32Array(cap * 4), 4); g.setAttribute('aCol', this.col);
      this.mesh = new THREE.InstancedMesh(g, new THREE.ShaderMaterial({
        uniforms: { map: { value: map }, useMap: { value: !!map } }, transparent: true, depthWrite: false, side: THREE.DoubleSide,
        blending: additive ? THREE.AdditiveBlending : THREE.NormalBlending, defines: curved ? {} : { FLAT_WORLD: 1 },
        vertexShader: `#include <common>
          attribute vec4 aCol; varying vec4 vC; varying vec2 vU;
          void main(){ vC=aCol; vU=uv; vec3 transformed=position;
          #include <project_vertex>
          }`,
        fragmentShader: `uniform sampler2D map; uniform bool useMap; varying vec4 vC; varying vec2 vU;
          void main(){ vec4 c=vC; if(useMap) c*=texture2D(map,vU); gl_FragColor=c;
          #include <colorspace_fragment>
          }`,
      }), cap);
    }
    this.mesh.frustumCulled = false; this.mesh.count = 0; stage.group.add(this.mesh); stage.particles.push(this);
  }
  emit(p, v, life, size, color = [255, 255, 255, 255], extra = {}) {
    if (this.list.length >= this.cap) return;
    const s = size.isVector3 ? size : V(size, size, size);
    const c = new THREE.Color().setRGB(color[0] / 255, color[1] / 255, color[2] / 255, THREE.SRGBColorSpace);
    this.list.push({ p: p.clone(), v: v.clone(), life, age: 0, s: s.clone(), c, a: (color[3] ?? 255) / 255, rot: 0, spin: 0, ...extra, c2: extra.c2 ? new THREE.Color().setRGB(...extra.c2.slice(0, 3).map(x => x / 255), THREE.SRGBColorSpace) : null });
  }
  clear() { this.list.length = 0; }
  step(dt) {
    for (const q of this.list) { q.age += dt; q.v.y -= 9.81 * (q.g ?? this.gravity) * dt; if (q.drag) q.v.multiplyScalar(Math.max(0, 1 - q.drag * dt)); q.p.addScaledVector(q.v, dt); q.rot += q.spin * dt; if (q.floor !== undefined && q.p.y < q.floor) { q.p.y = q.floor; q.v.y *= -.35; q.v.x *= .6; q.v.z *= .6; } }
    this.list = this.list.filter(q => q.age < q.life);
  }
  draw(camera) {
    const m = new THREE.Matrix4(), cq = camera.quaternion, z = V(0, 0, 1), r = new THREE.Quaternion(), tint = new THREE.Color();
    if (this.mode !== 'mesh') this.list.sort((a, b) => b.p.distanceToSquared(camera.position) - a.p.distanceToSquared(camera.position));
    this.list.forEach((q, i) => {
      const t = q.age / q.life, k = (q.curve || this.sizeCurve)(t), c = q.c2 ? tint.copy(q.c).lerp(q.c2, smooth(0, 1, t / (q.c2at ?? .6))) : q.c;
      if (this.mode === 'mesh') { if (q.quat) r.copy(q.quat); else r.setFromUnitVectors(z, V().copy(q.v).normalize()); if (q.spin) r.multiply(new THREE.Quaternion().setFromAxisAngle(V(1, .4, .2).normalize(), q.rot)); m.compose(q.p, r, q.s.clone().multiplyScalar(k)); this.mesh.setColorAt(i, c); }
      else {
        let sx = q.s.x * k, sy = q.s.y * k;
        if (this.mode === 'stretch') {
          const vv = q.v.clone().applyQuaternion(cq.clone().invert()); r.copy(cq).multiply(new THREE.Quaternion().setFromAxisAngle(z, Math.atan2(vv.y, vv.x)));
          sx = sx * 2.7 + q.v.length() * .09;
        } else r.copy(cq).multiply(new THREE.Quaternion().setFromAxisAngle(z, q.rot));
        if (q.flat) r.setFromAxisAngle(V(1, 0, 0), -Math.PI / 2);
        m.compose(q.p, r, V(sx, sy, 1)); this.col.setXYZW(i, c.r, c.g, c.b, q.a * this.fade(t));
      }
      this.mesh.setMatrixAt(i, m);
    });
    this.mesh.count = this.list.length; this.mesh.instanceMatrix.needsUpdate = true;
    if (this.col) this.col.needsUpdate = true; if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
  }
}

/* ---------- 라이더 ---------- */
const G = 9.81 * 2.24;
class Rider {
  constructor(stage, z0, speed, x = 0) {
    this.stage = stage; this.a = new Actor(stage, 'Rider', { clip: 'Inline_Rider' }); this.p = this.a.p; this.p.set(x, 0, z0);
    this.speed = speed; this.v = V(0, 0, speed); this.state = 'run'; this.yaw = 0; this.spin = 0; this.hit = -9; this.stage.shake = 0;
  }
  // 사고: 게임의 수평/상승 속도와 사고 중력(9.81×2.24)으로 날아간다.
  crash(v) { this.v.copy(v); this.state = 'air'; this.bounces = 0; this.spin = 0; this.hit = this.stage.t; this.stage.kick(v.length()); this.a.play('Jump_Rider', .6, .06); if (Math.hypot(v.x, v.z) > 1) this.yaw = Math.atan2(v.x, v.z); }
  hold() { this.state = 'held'; this.v.set(0, 0, 0); }
  run() { this.state = 'run'; this.a.body.rotation.set(0, 0, 0); this.a.body.position.y = 0; }
  step(dt) {
    const b = this.a.body, st = this.stage;
    if (this.state === 'run') {
      const want = this.target ?? V(0, 0, this.speed); this.v.x = lerp(this.v.x, want.x, 1 - Math.exp(-6 * dt)); this.v.z = lerp(this.v.z, want.z, 1 - Math.exp(-6 * dt)); this.v.y = 0;
      const h = Math.hypot(this.v.x, this.v.z); this.a.play(h > .6 ? 'Inline_Rider' : 'Idle_Rider', h > .6 ? clamp(h / 7, .5, 1.6) : 1, .2);
      if (h > .3) this.yaw = Math.atan2(this.v.x, this.v.z);
      this.p.addScaledVector(this.v, dt); b.rotation.set(0, 0, 0);
    } else if (this.state === 'air') {
      this.v.y -= G * dt; this.p.addScaledVector(this.v, dt);
      this.spin += lerp(180, 540, clamp(this.v.length() / 25)) * dt;
      b.position.y = .9; b.rotation.set(rad(this.spin % 360), 0, rad(Math.sin(st.t * 9) * 18)); this.lift = .9;
      if (this.p.y <= 0 && this.v.y < 0) { this.p.y = 0; st.kick(-this.v.y); this.hit = st.t;
        if (-this.v.y > 5 && this.bounces < 4) { this.v.y *= -.35; this.bounces++; } else { this.v.y = 0; this.state = 'roll'; } }
    } else if (this.state === 'roll') {
      const h = Math.hypot(this.v.x, this.v.z), n = Math.max(0, h - 8 * dt); this.v.multiplyScalar(h ? n / h : 0); this.p.addScaledVector(this.v, dt); this.spin += h * 90 * dt;
      b.position.y = .35; b.rotation.set(rad(h > 1.5 ? this.spin % 360 : 90), 0, rad(10));
      if (n <= 1.5) { this.rest = (this.rest || 0) + dt; if (this.rest > .5) { this.state = 'up'; this.upAt = st.t; this.rest = 0; this.a.play('Getup_Back_Rider', 2, 0, true); b.rotation.set(0, 0, 0); b.position.y = 0; } }
    } else if (this.state === 'up' && st.t - this.upAt > .9) { this.state = 'run'; this.v.set(0, 0, 0); }
    // 게임: 공중제비 중심이 몸통이라 모델을 중심 기준으로 돌린다.
    this.a.holder.position.y = this.state === 'air' || this.state === 'roll' ? -.9 : 0;
    const sq = st.t - this.hit < .12 && this.state !== 'run' ? .85 : 1; b.scale.set(1 / Math.sqrt(sq), sq, 1 / Math.sqrt(sq));
    if (this.state !== 'held') this.a.o.rotation.y = this.yaw;
  }
}

/* ---------- 무대 ---------- */
export class Stage {
  constructor(canvas) {
    this.canvas = canvas; const r = this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, preserveDrawingBuffer: true });
    r.setPixelRatio(Math.min(devicePixelRatio, 2)); r.shadowMap.enabled = true; r.shadowMap.type = THREE.PCFSoftShadowMap; r.toneMapping = THREE.NoToneMapping;
    const s = this.scene = new THREE.Scene(); s.background = new THREE.Color(0x9ccbe8); s.fog = new THREE.Fog(0xb9dcee, 70, 190);
    s.add(new THREE.HemisphereLight(0xcfe3ff, 0xa79d8c, 1.75));
    this.sun = new THREE.DirectionalLight(0xffdcb4, 2.5); this.sun.castShadow = true; this.sun.shadow.mapSize.set(2048, 2048); this.sun.shadow.bias = -.0006; this.sun.shadow.normalBias = .03;
    Object.assign(this.sun.shadow.camera, { left: -32, right: 32, top: 32, bottom: -32, near: 1, far: 130 }); s.add(this.sun, this.sun.target);
    this.camera = new THREE.PerspectiveCamera(58, 1, .1, 400);
    this.camMode = 'game'; this.orbit = { yaw: 2.6, pitch: .25, dist: 8, lift: .9 };
    this.env = new THREE.Group(); s.add(this.env); this.buildStreet();
    this.overlay = document.getElementById('overlay');
    this.reset();
  }
  buildStreet() {
    const mat = (r, g, b, rough = .9) => new THREE.MeshStandardMaterial({ color: new THREE.Color().setRGB(r, g, b, THREE.SRGBColorSpace), roughness: rough });
    const plane = (w, l, x, y, z, m, seg = 1) => { const g = new THREE.PlaneGeometry(w, l, Math.max(1, Math.round(w / 4)), Math.max(1, Math.round(l / 3 * seg))); g.rotateX(-Math.PI / 2); const o = new THREE.Mesh(g, m); o.position.set(x, y, z); o.receiveShadow = true; this.env.add(o); return o; };
    const box = (w, h, d, x, y, z, m, cast = true) => { const o = new THREE.Mesh(new THREE.BoxGeometry(w, h, d, 1, 1, Math.max(1, Math.round(d / 3))), m); o.position.set(x, y, z); o.castShadow = cast; o.receiveShadow = true; this.env.add(o); return o; };
    const asphalt = mat(.27, .29, .33), walk = mat(.79, .77, .72), mark = mat(.95, .93, .85), kerb = mat(.68, .67, .64), grass = mat(.56, .68, .44);
    plane(200, 300, 0, -.06, 40, grass); this.road = plane(11, 300, 0, 0, 40, asphalt);
    for (const s of [-1, 1]) { box(4.6, .14, 300, s * 7.9, .0, 40, walk, false); box(.22, .16, 300, s * 5.62, .0, 40, kerb, false); }
    for (let z = -100; z < 180; z += 6) plane(.16, 2.8, 0, .012, z, mark);
    const walls = [mat(.84, .7, .43), mat(.49, .66, .78), mat(.5, .7, .51), mat(.72, .57, .69)], glass = mat(.3, .42, .5, .25), door = mat(.35, .27, .22), r = rng(7);
    for (const s of [-1, 1]) for (let z = -90, i = 0; z < 170; i++) {
      const d = 9 + r() * 5, h = 6 + Math.floor(r() * 4) * 3, w = 9, x = s * (10.4 + w / 2), face = s * 10.37;
      box(w, h, d - .5, x, h / 2, z + d / 2, walls[(i + (s > 0 ? 2 : 0)) % 4]);
      for (let y = 4.4; y < h - .6; y += 2.8) for (const k of [-.27, .27]) box(.12, 1.3, d * .26, face, y, z + d / 2 + k * d, glass, false);
      box(.1, 2.3, 1.5, face, 1.15, z + d * .28, door, false); box(.1, 1.8, d * .38, face, 1.5, z + d * .68, glass, false);
      box(.9, .16, d * .86, s * 10, 2.95, z + d / 2, walls[(i + 1) % 4]); z += d;
    }
    const trunk = mat(.45, .33, .24), leaf = mat(.38, .62, .33);
    for (const s of [-1, 1]) for (let z = -84; z < 160; z += 17) { box(.25, 2.4, .25, s * 6.5, 1.2, z + (s > 0 ? 8 : 0), trunk); const o = new THREE.Mesh(new THREE.IcosahedronGeometry(1.35, 1), leaf); o.position.set(s * 6.5, 3.1, z + (s > 0 ? 8 : 0)); o.castShadow = true; this.env.add(o); }
  }
  reset() {
    if (this.group) this.scene.remove(this.group);
    this.particles?.forEach(p => { p.mesh.geometry.dispose(); p.mesh.material.dispose(); });
    this.group = new THREE.Group(); this.scene.add(this.group); this.mixers = []; this.post = []; this.particles = []; this.t = 0; this.shakeAt = -9; this.shakeAmp = 0; this.overlay.replaceChildren(); this.overlay.style.opacity = 1;
    this.camPos = null; this.focus = null; this.look = null; this.bumped = false; this.road.visible = true;
  }
  load(event, variant) {
    this.reset(); this.event = event; this.random = rng(event.seed || 1234);
    const r = event.rider || {}; this.rider = new Rider(this, r.z ?? -9, r.speed ?? 7, r.x ?? 0);
    this.tick = (variant === 'after' && event.after ? event.after : event.now)(this) || (() => {});
    this.step(0);
  }
  seek(t) { this.load(this.event, this.variant); for (let k = Math.round(t * 60); k > 0; k--) this.step(1 / 60); }
  kick(impulse) { this.shakeAt = this.t; this.shakeAmp = .12 * clamp(impulse / 25); }
  step(dt) {
    this.t += dt; this.tick(dt, this.t); this.rider.step(dt); for (const m of this.mixers) m.update(dt); for (const f of this.post) f(dt, this.t); for (const p of this.particles) p.step(dt); this.stepCamera(dt);
  }
  stepCamera(dt) {
    const r = this.rider.p, speed = this.rider.v.length(), flying = r.y > 6 ? 5 : 0;
    const dist = 7 + flying, target = V(r.x, r.y + 1, r.z), want = target.clone().add(V(0, Math.sin(rad(26)) * dist, -Math.cos(rad(26)) * dist));
    if (!this.camPos) { this.camPos = want.clone(); this.camTarget = target.clone(); this.fov = 58; }
    const k = 1 - Math.exp(-dt / .1 * 1.6); this.camPos.lerp(want, dt ? k : 1); this.camTarget.lerp(target, dt ? k : 1);
    this.fov = lerp(this.fov, 58 + 12 * clamp((speed - 3) / 17), 1 - Math.exp(-5 * dt));
  }
  draw() {
    const w = this.canvas.clientWidth, h = this.canvas.clientHeight; if (!w || !h) return;
    if (this.w !== w || this.h !== h) { this.renderer.setSize(w, h, false); this.w = w; this.h = h; }
    const c = this.camera; c.aspect = w / h;
    if (this.camMode === 'game') { c.fov = this.fov; c.position.copy(this.camPos); c.lookAt(this.camTarget); const a = this.t - this.shakeAt; if (a >= 0 && a < .18) { const f = this.shakeAmp * (1 - a / .18); c.translateX(Math.sin(a * 113) * f); c.translateY(Math.sin(a * 157) * f); } }
    else { const o = this.orbit, f = this.camMode === 'event' && this.focus ? this.focus : this.rider.p; c.fov = 50; c.position.set(f.x + Math.sin(o.yaw) * Math.cos(o.pitch) * o.dist, f.y + o.lift + Math.sin(o.pitch) * o.dist, f.z + Math.cos(o.yaw) * Math.cos(o.pitch) * o.dist); if (c.position.y < 18) c.position.x = clamp(c.position.x, -9, 9); c.position.y = Math.max(.25, c.position.y); c.lookAt(f.x, f.y + o.lift, f.z); }
    c.updateProjectionMatrix(); c.updateMatrixWorld();
    PIVOT.value.copy(this.rider.p); const t = this.rider.p; this.sun.target.position.set(t.x, 0, t.z + 6); this.sun.position.set(t.x + 24, 48, t.z - 12);
    for (const p of this.particles) p.draw(c);
    this.renderer.render(this.scene, c);
  }
}
export { THREE };
