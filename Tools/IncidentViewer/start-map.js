// 게임 맵에서 내보낸 시작 지점 주변(반경 75 m). 원점 = 플레이어 시작 위치.
import { THREE } from './core.js';

export async function loadMap(part = 'map') {
  const [list, data] = await Promise.all([fetch(`start/${part}.json`).then(r => r.json()), fetch(`start/${part}.bin`).then(r => r.arrayBuffer())]);
  const group = new THREE.Group();
  for (const d of list) {
    const g = new THREE.BufferGeometry(), v = d.v, t = d.t;
    g.setAttribute('position', new THREE.BufferAttribute(new Float32Array(data, d.at, v * 3), 3));
    g.setIndex(new THREE.BufferAttribute(new Uint32Array(data, d.at + v * 12, t * 3), 1));
    const n = new Int8Array(data, d.at + v * 12 + t * 12, v * 4), q = new THREE.InterleavedBuffer(n, 4);
    g.setAttribute('normal', new THREE.InterleavedBufferAttribute(q, 3, 0, true));
    const glass = /Glass|Window/.test(d.name), m = new THREE.MeshStandardMaterial({ name: d.name, color: new THREE.Color().setRGB(...d.col, THREE.SRGBColorSpace), roughness: glass ? .35 : .95, side: THREE.DoubleSide });
    m.userData.evening = d.shader === 'EveningWindows.shader';
    if (/Paint/.test(d.name)) { m.polygonOffset = true; m.polygonOffsetFactor = -2; m.polygonOffsetUnits = -2; }
    const o = new THREE.Mesh(g, m); o.receiveShadow = true; o.castShadow = !/ST_/.test(d.name); o.frustumCulled = false; group.add(o);
  }
  return group;
}
