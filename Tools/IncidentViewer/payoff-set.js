// 엔딩에 쓰는 소품: 노을 하늘, 선글라스, 머니건, 지폐, 돈더미, 넋 나간 얼굴과 빠져나온 혼.
import { THREE, V, clamp, lerp, rng } from './core.js';

const FONT = '"Black Han Sans","Malgun Gothic",sans-serif', INK = '#23303a';
const mat = (color, o = {}) => new THREE.MeshStandardMaterial({ color, roughness: .6, ...o });
const add = (to, geo, m, x = 0, y = 0, z = 0) => { const o = new THREE.Mesh(geo, m.isMaterial ? m : mat(m)); o.position.set(x, y, z); o.castShadow = true; to.add(o); return o; };
const box = (to, w, h, d, x, y, z, m) => add(to, new THREE.BoxGeometry(w, h, d), m, x, y, z);
const group = to => { const g = new THREE.Group(); to.add(g); return g; };
function picture(w, h, paint) { const c = document.createElement('canvas'); c.width = w; c.height = h; paint(c.getContext('2d'), w, h); const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8; return t; }

/* ---------- 노을 ---------- */
export const SUN = V(-26, 5.4, 4.5);
export function sunset(scene) {
  const m = new THREE.ShaderMaterial({
    side: THREE.BackSide, depthWrite: false, depthTest: false, uniforms: { sun: { value: V(-1, .1, .03).normalize() } },
    vertexShader: 'varying vec3 d; void main(){ d=position; vec4 p=projectionMatrix*vec4(mat3(modelViewMatrix)*position,1.); gl_Position=p.xyww; }',
    fragmentShader: `uniform vec3 sun; varying vec3 d; void main(){ vec3 n=normalize(d); float h=max(n.y,0.), s=max(dot(n,sun),0.);
      vec3 c=mix(vec3(1.,.50,.22),vec3(.93,.42,.36),smoothstep(0.,.22,h)); c=mix(c,vec3(.36,.28,.50),smoothstep(.15,.75,h)); c=mix(c*vec3(.86,.78,.95),c,smoothstep(-.4,.7,dot(n,sun)));
      c+=vec3(1.,.55,.2)*pow(s,14.)*.55; c=mix(c,vec3(1.,.93,.68),smoothstep(.9925,.994,s)); gl_FragColor=vec4(c,1.);
      #include <colorspace_fragment>
    }`,
  });
  const o = new THREE.Mesh(new THREE.SphereGeometry(10, 32, 24), m); o.renderOrder = -10; o.frustumCulled = false; scene.add(o); return o;
}

/* ---------- 선글라스: 머리 중심을 감싸는 띠. 얼굴이 보는 쪽이 +Z ---------- */
export function shades(to) {
  const g = group(to), R = .292, black = mat(0x0b0e14, { roughness: .12, metalness: .35, side: THREE.DoubleSide }), gold = mat(0xf2b92e, { roughness: .3, metalness: .4, side: THREE.DoubleSide });
  const band = (a, b, h, y, m, r = R) => add(g, new THREE.CylinderGeometry(r, r, h, 18, 1, true, a, b - a), m, 0, y, 0);
  for (const s of [-1, 1]) {
    const [a, b] = s > 0 ? [.07, .64] : [-.64, -.07]; band(a, b, .1, -.004, black); band(a + .04, b - .04, .022, -.062, black);
    const [c, d] = s > 0 ? [.62, 1.75] : [-1.75, -.62]; band(c, d, .024, .036, gold);
    // 렌즈에 비친 하늘 한 줄
    const shine = add(g, new THREE.PlaneGeometry(.018, .075), new THREE.MeshBasicMaterial({ color: 0xffd9a8, transparent: true, opacity: .75 }), Math.sin(s * .27) * (R + .004), 0, Math.cos(s * .27) * (R + .004)); shine.rotation.set(0, s * .27, -.45); shine.castShadow = false;
  }
  band(-.64, .64, .02, .052, gold, R + .003); return g;
}

/* ---------- 지폐 ---------- */
export const NOTE = picture(512, 256, (g, w, h) => {
  g.fillStyle = '#8fd08c'; g.fillRect(0, 0, w, h); g.strokeStyle = '#2f7d4f'; g.lineWidth = 14; g.strokeRect(16, 16, w - 32, h - 32); g.lineWidth = 4; g.strokeRect(34, 34, w - 68, h - 68);
  g.fillStyle = '#e9f7d8'; g.beginPath(); g.ellipse(w / 2, h / 2, 92, 82, 0, 0, 7); g.fill(); g.lineWidth = 6; g.stroke();
  // 가운데 그림은 게임 속 라이더의 모자 쓴 얼굴
  g.fillStyle = '#f2c79a'; g.beginPath(); g.arc(w / 2, h / 2 + 14, 46, 0, 7); g.fill(); g.fillStyle = '#1fb294'; g.beginPath(); g.arc(w / 2, h / 2 + 2, 50, Math.PI, 0); g.fill(); g.fillRect(w / 2 - 12, h / 2 - 6, 74, 12);
  g.fillStyle = INK; for (const x of [-16, 16]) { g.beginPath(); g.ellipse(w / 2 + x, h / 2 + 22, 5, 8, 0, 0, 7); g.fill(); }
  g.fillStyle = '#1f6440'; g.font = '46px ' + FONT; g.textAlign = 'center'; g.fillText('1000', 92, 88); g.fillText('1000', w - 92, h - 54);
});
const noteGeo = (w, h, bend) => { const g = new THREE.PlaneGeometry(w, h, 6, 1), p = g.attributes.position; for (let i = 0; i < p.count; i++) p.setZ(i, bend * Math.cos(p.getX(i) / w * 5)); g.computeVertexNormals(); return g; };
const noteMat = () => new THREE.MeshStandardMaterial({ map: NOTE, roughness: .85, side: THREE.DoubleSide, emissive: 0xffffff, emissiveMap: NOTE, emissiveIntensity: .16 });
export const note = to => add(to, noteGeo(.3, .15, .012), noteMat());

/* ---------- 머니건: 손잡이가 원점, +Z 로 쏜다 ---------- */
export const MUZZLE = V(0, .2, .5);
export function moneyGun(to) {
  const g = group(to), red = mat(0xe0362c, { roughness: .35 }), gold = mat(0xf5bd35, { roughness: .3, metalness: .35 }), dark = mat(0x28323a);
  const grip = box(g, .085, .24, .11, 0, -.02, 0, dark); grip.rotation.x = .25; box(g, .02, .02, .13, 0, .015, .11, gold); box(g, .02, .09, .02, 0, .05, .17, gold);
  box(g, .2, .15, .5, 0, .17, .14, red); box(g, .212, .03, .51, 0, .1, .14, gold); box(g, .23, .17, .05, 0, .17, .4, gold); box(g, .17, .06, .05, 0, .2, .412, dark);
  const wheel = add(g, new THREE.CylinderGeometry(.062, .062, .21, 18), dark, 0, .235, .3); wheel.rotation.z = Math.PI / 2;
  // 위에 꽂힌 지폐 뭉치
  const stack = box(g, .15, .13, .32, 0, .31, .06, mat(0xbfe6b3)); const top = note(g); top.position.set(0, .378, .06); top.rotation.set(-Math.PI / 2, 0, Math.PI / 2); top.scale.setScalar(1.02);
  for (const s of [-1, 1]) { const badge = add(g, new THREE.CircleGeometry(.062, 24), mat(0xffffff, { map: picture(128, 128, c => { c.fillStyle = '#f5bd35'; c.fillRect(0, 0, 128, 128); c.fillStyle = '#7a2a12'; c.font = '104px ' + FONT; c.textAlign = 'center'; c.fillText('₩', 64, 100); }) }), s * .102, .175, .1); badge.rotation.y = s * Math.PI / 2; }
  return { g, wheel, load: k => { stack.scale.y = Math.max(.02, k); stack.position.y = .245 + .065 * k; top.position.y = .248 + .13 * k; top.visible = stack.visible = k > .02; } };
}

/* ---------- 뿌려지는 지폐: 발사 → 부딪혀 튐 → 팔랑이며 쌓임. 시각만으로 자리가 정해진다 ---------- */
export class Money {
  constructor(to, { from, till, muzzle, target, count = 820, rain = 130 }) {
    Object.assign(this, { from, till, muzzle, target, count, rain }); const R = rng(41), q = () => R() * 2 - 1;
    this.mesh = new THREE.InstancedMesh(noteGeo(.3, .15, .014), noteMat(), count + rain); this.mesh.castShadow = this.mesh.receiveShadow = true; this.mesh.frustumCulled = false; to.add(this.mesh);
    this.list = Array.from({ length: count }, (_, i) => {
      const k = i / count, a = R() * 6.283, r = Math.abs(q() + q() + q()) / 3 * 3.1 + R() * .25, land = V(target.x + .05 + Math.cos(a) * r * 1.15, 0, target.z + Math.sin(a) * r);
      land.y = .015 + R() * .03 + this.heap(r) * k; const hit = V(target.x - .2 + q() * .16, 1.22 + q() * .5, target.z + q() * .42);
      return { at: lerp(from, till, k), fly: .26 + R() * .12, fall: 1.1 + R() * 1.5, hit, land, up: .25 + R() * 1.5, side: q() * .9, kick: q() * .8 - .25, sway: R() * 6.3, spin: [q() * 9, q() * 7, q() * 8], yaw: R() * 6.283, tilt: [q() * .22, q() * .22], flip: R() < .5 ? 0 : Math.PI };
    });
    this.drops = Array.from({ length: rain }, () => ({ x: q() * 6.5 + .3, z: target.z + q() * 4.4 + .6, o: R(), d: 4.5 + R() * 2.5, s: R() * 6.3, r: [q() * 3, q() * 2.4, q() * 3] }));
    // 속이 빈 곳이 보이지 않게 받쳐 주는 더미
    const pts = []; for (let i = 0; i <= 16; i++) { const r = 2.3 * (1 - i / 16); pts.push(new THREE.Vector2(r, this.heap(r) - this.heap(2.3))); } this.pile = add(to, new THREE.LatheGeometry(pts, 36), mat(0x6fae70, { roughness: 1, side: THREE.DoubleSide }), target.x + .05, 0, target.z); this.pile.receiveShadow = true;
    this.o = new THREE.Object3D();
  }
  heap(r) { return .82 * Math.exp(-((r / .95) ** 2)); }
  draw(t, rainAt, eye, face, open = 0) {
    const { o, mesh } = this, way = face.clone().sub(eye), far = way.length(), q = V(); way.divideScalar(far); let n = 0;
    // 카메라 바로 앞과, 얼굴을 보여 줄 때 그 앞을 가리는 지폐는 작아지며 비켜난다
    const put = (s, rest = false) => { if (!rest) { q.copy(o.position).sub(eye); const d = q.length(), k = q.dot(way); s *= clamp((d - .75) / .6); if (open && k > 0 && k < far) s *= clamp((q.addScaledVector(way, -k).length() - open * .6) / (open * .4)); } o.scale.setScalar(s); o.updateMatrix(); mesh.setMatrixAt(n++, o.matrix); };
    const full = clamp((t - this.from - 1.8) / (this.till - this.from)); this.pile.visible = full > .01; const wide = .25 + .75 * Math.sqrt(full); this.pile.scale.set(wide, Math.max(.01, full * .93), wide);
    for (const b of this.list) {
      const s = t - b.at; if (s <= 0) continue; const f = s / b.fly;
      if (f < 1) { o.position.copy(this.muzzle).lerp(b.hit, f); o.position.y += .1 * Math.sin(f * Math.PI); o.rotation.set(Math.PI / 2 + f * b.spin[0] * .25, f * b.spin[1] * .12, f * b.spin[2] * .1); put(clamp(f * 6 + .25)); continue; }
      const k = clamp((s - b.fly) / b.fall), e = 1 - (1 - k) ** 2, rest = clamp((1 - k) * 3), w = Math.sin(s * 6 + b.sway) * .16 * Math.min(1, k * 3) * rest;
      o.position.set(lerp(b.hit.x, b.land.x, e) + b.kick * Math.sin(k * Math.PI) + w, (1 - k) ** 1.15 * b.hit.y + b.land.y * k + b.up * 4 * k * (1 - k) * (1 - k * .45), lerp(b.hit.z, b.land.z, e) + b.side * Math.sin(k * Math.PI) + w * .6);
      o.rotation.set(-Math.PI / 2 + b.flip + b.tilt[0] + b.spin[0] * (1 - k) * .8 * rest, b.tilt[1] + b.spin[1] * (1 - k) * .6 * rest, b.yaw + b.spin[2] * (1 - k) * .3); put(1, k >= 1);
    }
    for (const b of this.drops) {
      const s = t - rainAt - b.o * b.d; if (s < 0) continue; const k = (s / b.d) % 1; o.position.set(b.x + Math.sin(s * 2.6 + b.s) * .3, 6.4 * (1 - k) + .02, b.z + Math.cos(s * 2.1 + b.s) * .22);
      o.rotation.set(-Math.PI / 2 + Math.sin(s * 2.6 + b.s) * .7, Math.cos(s * 3.1 + b.s) * .6, b.s + s * b.r[2] * .5); put(Math.min(1, k * 9, (1 - k) * 14));
    }
    mesh.count = n; mesh.instanceMatrix.needsUpdate = true;
  }
}

/* ---------- 넋 나간 얼굴: 머리 중심 기준. 흰자만 남은 눈과 벌어진 입 ---------- */
export function daze(to) {
  const g = group(to), white = mat(0xfffdf6, { roughness: .5, emissive: 0xfffdf6, emissiveIntensity: .35 }), ink = new THREE.MeshBasicMaterial({ color: 0x1c1416 }), hair = mat(0xb9b6b0, { roughness: .9 }), ball = new THREE.SphereGeometry(1, 24, 18);
  const eyes = [-1, 1].map(s => { const e = group(g); e.position.set(s * .088, .165, .225); e.rotation.y = s * .33; add(e, ball, ink).scale.set(.078, .092, .014); const w = add(e, ball, white, 0, 0, .004); w.scale.set(.068, .082, .02); const p = add(e, ball, ink, 0, 0, .026); p.scale.set(.011, .011, .004); return { e, p }; });
  const mouth = add(g, ball, ink, 0, .01, .262), tongue = add(g, ball, mat(0xd9596a), 0, -.03, .275), ring = add(g, new THREE.TorusGeometry(1, .24, 10, 28), hair, 0, .01, .262);
  return { g, set(k, t) { // k 0 평소 크기 → 1 턱이 빠짐
    g.visible = k > .001; const h = lerp(.045, .135, k), w = lerp(.038, .072, k), y = lerp(.02, -.055, k), z = .258;
    mouth.position.set(0, y, z); mouth.scale.set(w, h, .02); tongue.position.set(0, y - h * .55, z + .012); tongue.scale.set(w * .6, h * .3, .014); ring.position.set(0, y, z); ring.scale.set(w * 1.12, h * 1.1, .06);
    eyes.forEach(({ e, p }, i) => { const s = lerp(.55, 1, k); e.scale.set(s, s, 1); p.position.x = (i ? 1 : -1) * .012 * k + Math.sin(t * 1.7 + i * 2) * .008; p.position.y = -.012 + Math.cos(t * 1.3 + i) * .008; });
  } };
}

/* ---------- 입에서 빠져나온 혼 ---------- */
export function soul(to) {
  const g = group(to), ghost = new THREE.MeshStandardMaterial({ color: 0xf6fbff, emissive: 0xdcefff, emissiveIntensity: .75, transparent: true, opacity: .86, roughness: 1 }), ink = new THREE.MeshBasicMaterial({ color: 0x46566a, transparent: true });
  const pts = [[.004, -.62], [.03, -.5], [.07, -.36], [.13, -.2], [.185, -.02], [.205, .13], [.18, .27], [.11, .36], [.001, .39]].map(p => new THREE.Vector2(...p)), geo = new THREE.LatheGeometry(new THREE.SplineCurve(pts).getPoints(36), 28), base = geo.attributes.position.clone(); add(g, geo, ghost).castShadow = false;
  const face = group(g); for (const s of [-1, 1]) { const e = add(face, new THREE.TorusGeometry(.028, .008, 8, 14, Math.PI), ink, s * .068, .15, .185); e.rotation.y = s * .3; e.castShadow = false; } const m = add(face, new THREE.SphereGeometry(1, 14, 10), ink, 0, .08, .2); m.scale.set(.018, .026, .008); m.castShadow = false;
  const brow = mat(0xc9d2dc, { transparent: true, opacity: .95 }); for (const s of [-1, 1]) { const b = box(g, .1, .05, .16, s * .185, .2, -.03, brow); b.castShadow = false; } // 할아버지의 옆머리
  const halo = add(g, new THREE.TorusGeometry(.12, .016, 10, 32), new THREE.MeshBasicMaterial({ color: 0xffe06a }), 0, .49, 0); halo.rotation.x = 1.35; halo.castShadow = false;
  const arms = [-1, 1].map(s => { const a = add(g, new THREE.SphereGeometry(1, 12, 10), ghost, s * .23, .05, .05); a.scale.set(.085, .035, .04); a.castShadow = false; return a; });
  return { g, sway(t, wave) { const p = geo.attributes.position; for (let i = 0; i < p.count; i++) { const y = base.getY(i), k = clamp((.1 - y) / .72); p.setX(i, base.getX(i) + Math.sin(t * 4 - y * 6) * .13 * k * k); } p.needsUpdate = true; halo.position.y = .49 + Math.sin(t * 3) * .012; arms.forEach((a, i) => { a.rotation.z = (i ? 1 : -1) * (.2 + .15 * Math.sin(t * 3 + i)) + (i ? wave * (.7 + .5 * Math.sin(t * 9)) : 0); a.position.y = .05 + (i ? wave * .08 : 0); }); } };
}

/* ---------- 의성어: 게임의 만화 글자와 같은 모양 ---------- */
export function word(text) {
  const c = document.createElement('canvas'), g = c.getContext('2d'); g.font = '120px ' + FONT; const w = g.measureText(text).width; c.width = w + 180; c.height = 292; g.font = '120px ' + FONT; g.textAlign = 'center'; g.textBaseline = 'middle'; g.lineJoin = 'round'; const x = c.width / 2, y = 146;
  g.lineWidth = 30; g.strokeStyle = '#fff'; g.strokeText(text, x + 3, y + 4); g.lineWidth = 16; g.strokeStyle = INK; for (let i = 8; i >= 0; i--) g.strokeText(text, x + i, y + i); g.fillStyle = '#fcedbf'; g.fillText(text, x, y);
  g.lineCap = 'round'; g.lineWidth = 6; for (const [a, b, d, e] of [[-.42, -.6, -.03, -.22], [-.2, -.72, -.01, -.2], [.4, -.62, .04, -.22], [-.42, .62, -.03, .18], [.4, .64, .04, .2]]) { g.beginPath(); g.moveTo(x + a * c.width, y + b * 146); g.lineTo(x + (a + d) * c.width, y + (b + e) * 146); g.stroke(); }
  return c.toDataURL();
}
