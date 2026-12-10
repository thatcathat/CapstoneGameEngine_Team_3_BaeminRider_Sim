// 개선안 공용 효과. 게임에 이미 있는 구름형 먼지(RiderDust·운석)와 같은 둥근 저폴리 느낌으로 통일한다.
import { THREE, V, lerp, clamp, smooth, curve, Particles, canvasTexture } from './core.js';
import { mergeVertices } from 'three/addons/utils/BufferGeometryUtils.js';

/* 울퉁불퉁한 뭉게구름 한 덩이(지름 약 1) */
const CLOUD = (() => {
  const g = mergeVertices(new THREE.IcosahedronGeometry(.5, 4).deleteAttribute('uv').deleteAttribute('normal')), p = g.attributes.position;
  // 작은 공 여러 개를 붙인 겉면: 방향마다 가장 바깥 공의 표면까지 민다
  const lobes = [[.2, .06, .1, .27], [-.19, .08, .12, .25], [.02, .24, 0, .25], [-.08, .02, -.22, .26], [.2, .04, -.17, .22], [.02, -.02, .25, .23], [-.02, -.14, 0, .28]];
  for (let i = 0; i < p.count; i++) { const n = V().fromBufferAttribute(p, i).normalize(); let m = .2; for (const [x, y, z, q] of lobes) { const dn = x * n.x + y * n.y + z * n.z, h = q * q - (x * x + y * y + z * z) + dn * dn; if (h > 0) m = Math.max(m, dn + Math.sqrt(h)); } n.multiplyScalar(m * 1.05); p.setXYZ(i, n.x, n.y, n.z); }
  g.computeVertexNormals(); return g;
})();
const PUFF = curve([[0, .25], [.22, 1], [.55, .92], [1, 0]]);
export const CHUNK = new THREE.DodecahedronGeometry(.5);

export function puffs(c, { cap = 160, gravity = 0, glow = 0, color } = {}) {
  const ps = new Particles(c, { mode: 'mesh', geo: CLOUD, cap, gravity, roughness: 1, size: PUFF, color });
  if (glow) { ps.mesh.material.emissive.setRGB(glow, glow, glow); }
  const R = c.random;
  return Object.assign(ps, { puff(p, v, life, size, color, extra = {}) { ps.emit(p, v, life, size, color, { quat: new THREE.Quaternion(R() - .5, R() - .5, R() - .5, R() - .5).normalize(), spin: (R() - .5) * 1.6, ...extra }); } });
}
export function chunks(c, { cap = 48, gravity = 1.5, geo = CHUNK } = {}) {
  const ps = new Particles(c, { mode: 'mesh', geo, cap, gravity, roughness: .9, size: curve([[0, 1], [.8, 1], [1, 0]]) });
  ps.mesh.castShadow = true; return ps;
}

const soft = canvasTexture(64, (u, v) => { const d = Math.hypot(u, v); return [255, 255, 255, 255 * Math.pow(clamp(1 - d), 1.8)]; });
const ringTex = canvasTexture(128, (u, v) => { const d = Math.hypot(u, v); return [255, 255, 255, 255 * smooth(.62, .9, d) * (1 - smooth(.93, .99, d))]; });
const heart = canvasTexture(64, (u, v) => { const x = u * 1.25, y = v * 1.25 + .12, f = (x * x + y * y - .55) ** 3 - x * x * y * y * y * 1.25; return [255, 255, 255, 255 * (1 - smooth(-.012, .012, f))]; });
const sparkle = canvasTexture(64, (u, v) => { const a = Math.abs(u), b = Math.abs(v), d = Math.min(a + 7 * b, b + 7 * a); return [255, 255, 255, 255 * clamp((1 - d) * 2.2)]; });
export const PIC = { soft, ring: ringTex, heart, sparkle };
export const sprites = (c, map, o = {}) => new Particles(c, { map, curved: true, cap: 96, size: curve([[0, .5], [.2, 1], [1, .9]]), ...o });

/* 바닥에 깔리는 고리·얼룩 */
export function decal(c, map, color, opacity = 1, additive = false) {
  const g = new THREE.PlaneGeometry(1, 1, 6, 6); g.rotateX(-Math.PI / 2);
  const m = new THREE.Mesh(g, new THREE.MeshBasicMaterial({ map, color, transparent: true, opacity, depthWrite: false, blending: additive ? THREE.AdditiveBlending : THREE.NormalBlending, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 }));
  m.position.y = .035; m.visible = false; m.renderOrder = 1; c.group.add(m); return m;
}
/* 충격 고리: 반지름이 빠르게 커지며 사라진다 */
export function shock(c, color = 0xffffff, opacity = .8) {
  const m = decal(c, ringTex, color, opacity); let t0 = -1, R = 1, D = .4;
  c.post.push((dt, t) => { const k = (t - t0) / D; m.visible = t0 >= 0 && k < 1; if (!m.visible) return; m.scale.setScalar(2 * R * (1 - (1 - k) ** 3)); m.material.opacity = opacity * (1 - k * k); });
  return (p, radius, seconds) => { m.position.set(p.x, .05, p.z); t0 = c.t; R = radius; D = seconds; };
}
/* 만화식 번쩍임(별). 크게 써도 테두리가 매끈하도록 큰 그림을 쓴다 */
const burstTex = canvasTexture(256, (u, v) => { const d = Math.hypot(u, v), a = Math.atan2(v, u), e = d / (.6 + .3 * Math.pow(Math.abs(Math.cos(a * 4)), 1.6) * (.85 + .15 * Math.cos(a * 2 + .6))), f = 1 - smooth(.78, .82, e); return [255, lerp(150, 255, f), lerp(60, 255, f), 255 * (1 - smooth(.97, 1, e))]; });
export function flash(c) {
  const ps = new Particles(c, { map: burstTex, curved: true, cap: 24, size: curve([[0, .5], [.25, 1], [1, 0]]), fade: () => 1 });
  return (p, size, life = .2, color = [255, 239, 195, 255]) => ps.emit(p, V(), life, size, color, { rot: c.random() * 3 });
}
/* 뼈를 원하는 방향으로 향하게 한다(애니메이션 갱신 뒤에 호출) */
export function aimBone(bone, child, dir) {
  bone.updateWorldMatrix(true, false); child.updateWorldMatrix(true, false);
  const a = V().setFromMatrixPosition(bone.matrixWorld), b = V().setFromMatrixPosition(child.matrixWorld).sub(a).normalize();
  const q = new THREE.Quaternion().setFromUnitVectors(b, dir.clone().normalize()).multiply(bone.getWorldQuaternion(new THREE.Quaternion()));
  bone.quaternion.copy(bone.parent.getWorldQuaternion(new THREE.Quaternion()).invert().multiply(q)); bone.updateWorldMatrix(false, false);
}
export const pop = k => k <= 0 ? 0.001 : k >= 1 ? 1 : 1 + 2.7 * (k - 1) ** 3 + 1.7 * (k - 1) ** 2;
export { lerp, clamp, smooth, curve };
