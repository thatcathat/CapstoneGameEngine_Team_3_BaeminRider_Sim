// 로딩 화면의 로우폴리 영수증 기계. 게임 소품(냉장고·세탁기·타이어)처럼 면마다 단색이고 모서리를 크게 깎았다.
// 색은 게임 모델 텍스처의 색이다. 조명은 무채색이 누렇게 뜨지 않게 흰빛으로 두고, 면마다 밝기가 갈리게 왼쪽 위에서 비춘다. 한 번만 그려 그림으로 쓰고, 종이는 뒤·앞 그림 사이로 나온다.
// 좌표: 1 = 화면 100px(높이 1080 기준), 원점 = 종이가 나오는 곳, +Z = 보는 쪽. 위에서 30도 내려다본다.
import * as THREE from 'three';
import { ConvexGeometry } from 'three/addons/geometries/ConvexGeometry.js';

export const ART = { width: 1024, height: 256, x: 512, y: 118 }; // 그림 크기와 그 안의 원점. 두 배로 그리면 게임 텍스처에 맞는 2048x512
const BODY = 0xcfcfcf, DARK = 0x474747, HOLE = 0x262626, BLADE = 0x8f9699, WHITE = 0xfafafa, RED = 0xff1b1b, RED_OFF = 0x7d2b2b, SCALE = 2;
const mat = (color, o) => new THREE.MeshStandardMaterial({ color, roughness: 1, flatShading: true, ...o });
const P = (x, y, z) => new THREE.Vector3(x, y, z);
// 좌우 대칭 덩어리: [반너비, y, z] 점들을 감싼다.
const hull = (points, material) => new THREE.Mesh(new ConvexGeometry(points.flatMap(([x, y, z]) => [P(-x, y, z), P(x, y, z)])), material);

function back() {
  const g = new THREE.Group();
  // 두루마리를 덮는 뚜껑: 여섯 면으로 꺾인다.
  g.add(hull([[4.05, -2, -.16], [4.05, .06, -.16], [3.86, .36, -.34], [3.5, .5, -.78], [3.5, .42, -1.2], [4.05, -2, -1.4]], mat(DARK)));
  const hole = new THREE.Mesh(new THREE.BoxGeometry(7.1, .1, .34), mat(HOLE)); hole.position.set(0, .0, 0); g.add(hole);
  return g;
}
// 앞으로 기운 윗면(조작면)에 붙는 부품의 자리
const PANEL = { y: -.23, z: .79, tilt: Math.atan2(.46, .5) };
function onPanel(mesh, x, lift = 0) { const n = P(0, Math.cos(PANEL.tilt), Math.sin(PANEL.tilt)); mesh.position.set(x, PANEL.y, PANEL.z).addScaledVector(n, lift); mesh.rotation.x = PANEL.tilt; return mesh; }
const block = (w, h, d, cut, material) => hull([[w / 2 - cut, h, -d / 2 + cut], [w / 2 - cut, h, d / 2 - cut], [w / 2, 0, -d / 2], [w / 2, 0, d / 2]], material);

function front(lit) {
  const g = new THREE.Group();
  // 몸통: 윗면, 앞으로 기운 조작면, 앞면. 양쪽 어깨를 깎았다.
  g.add(hull([[4.12, 0, .14], [4.12, 0, .54], [4.5, -.34, .14], [4.5, -.46, 1.04], [4.5, -3, .14], [4.5, -3, 1.04]], mat(BODY)));
  // 종이를 끊는 톱니
  const teeth = 20, w = 6.9, s = new THREE.Shape(); s.moveTo(-w / 2, -.05); s.lineTo(-w / 2, .05); for (let i = 0; i < teeth; i++) { s.lineTo(-w / 2 + w * (i + .5) / teeth, .2); s.lineTo(-w / 2 + w * (i + 1) / teeth, .05); } s.lineTo(w / 2, -.05);
  const blade = new THREE.Mesh(new THREE.ShapeGeometry(s), new THREE.MeshBasicMaterial({ color: BLADE })); blade.position.set(0, 0, .17); g.add(blade);
  // 용지 단추와 빨간 LED
  g.add(onPanel(block(.86, .13, .46, .07, mat(DARK)), 3.5));
  const arrow = new THREE.Mesh(new THREE.CylinderGeometry(.13, .13, .03, 3), mat(WHITE)); arrow.rotation.y = Math.PI; const a = new THREE.Group(); a.add(arrow); g.add(onPanel(a, 3.5, .14));
  const ring = new THREE.Mesh(new THREE.CylinderGeometry(.17, .2, .07, 8), mat(DARK)); ring.rotation.y = Math.PI / 8; const r = new THREE.Group(); r.add(ring); g.add(onPanel(r, 2.72, .03));
  const bulb = new THREE.Mesh(new THREE.CylinderGeometry(.07, .125, .12, 8), mat(lit ? RED : RED_OFF, lit ? { emissive: RED, emissiveIntensity: .55 } : {})); bulb.rotation.y = Math.PI / 8; const b = new THREE.Group(); b.add(bulb); g.add(onPanel(b, 2.72, .11));
  return g;
}

export function makePrinter() {
  const { width, height, x, y } = ART, renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true }); renderer.setSize(width * SCALE, height * SCALE, false); renderer.toneMapping = THREE.NoToneMapping;
  const scene = new THREE.Scene(), sun = new THREE.DirectionalLight(0xfff6ea, 2.1); sun.position.set(-5, 9, 1.5); scene.add(new THREE.HemisphereLight(0xe6ecf2, 0x8f8f8f, 1.25), sun);
  const lens = new THREE.OrthographicCamera(-x / 100, (width - x) / 100, y / 100, (y - height) / 100, .1, 40), down = Math.PI / 6; lens.position.set(0, Math.sin(down) * 15, Math.cos(down) * 15); lens.lookAt(0, 0, 0);
  const shoot = group => { scene.add(group); renderer.render(scene, lens); scene.remove(group); const c = document.createElement('canvas'); c.width = width * SCALE; c.height = height * SCALE; c.getContext('2d').drawImage(renderer.domElement, 0, 0); return c; };
  const art = { back: shoot(back()), front: shoot(front(false)), lit: shoot(front(true)) }; renderer.dispose(); return art;
}
