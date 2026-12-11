// 오프닝에 쓰는 무대: 밖에서 본 빌라, 주인공의 방, 빚 문서, 자명종, 저금통, 배달 가방.
import { THREE, V, lerp, Actor, texture } from './core.js';
import { loadMap } from './start-map.js';

export const DEBT = 100000; // 게임의 시작 빚(EconomySettings.startingDebt). 이식할 때는 설정값을 읽는다.
const mat = (color, o = {}) => new THREE.MeshStandardMaterial({ color, roughness: .9, ...o });
function box(to, w, h, d, x, y, z, m, cast = true) {
  const o = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), m.isMaterial ? m : mat(m));
  o.position.set(x, y, z); o.castShadow = cast; o.receiveShadow = true; to.add(o); return o;
}
function cyl(to, r, h, x, y, z, m, r2 = r, n = 18) {
  const o = new THREE.Mesh(new THREE.CylinderGeometry(r2, r, h, n), m.isMaterial ? m : mat(m));
  o.position.set(x, y, z); o.castShadow = o.receiveShadow = true; to.add(o); return o;
}
function picture(w, h, paint) {
  const c = document.createElement('canvas'); c.width = w; c.height = h; const g = c.getContext('2d'); paint(g, w, h);
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 8; t.g = g; return t;
}
const flat = (map, o = {}) => new THREE.MeshBasicMaterial({ map, side: THREE.DoubleSide, ...o });
const FONT = '"Black Han Sans","Malgun Gothic",sans-serif';

/* ---------- 게임 마을: 주인공의 집과 골목. 시작 연출과 같은 맵 데이터이며 집만 따로 움직일 수 있게 나눈다 ---------- */
const HOME = new THREE.Box3(V(-9.2, .02, -13.35), V(4.8, 12, -3.7)), DOOR = { x: 2.41, z: -5.83, half: .9, floor: .14 };
const PAINT = {}; // 집에 쓰인 게임 재질의 색
export async function town(scene) {
  const map = await loadMap(), g = new THREE.Group(), home = new THREE.Group(), lights = []; scene.add(g); g.add(map, home);
  for (const o of [...map.children]) {
    PAINT[o.material.name] = o.material; const p = o.geometry.attributes.position, idx = o.geometry.index.array, mine = [], rest = [], c = V(), q = V();
    for (let i = 0; i < idx.length; i += 3) { c.set(0, 0, 0); for (let k = 0; k < 3; k++) c.add(q.fromBufferAttribute(p, idx[i + k])); (HOME.containsPoint(c.divideScalar(3)) && o.material.name !== 'KIT_Wall_A9B5A1' ? mine : rest).push(idx[i], idx[i + 1], idx[i + 2]); }
    if (!mine.length) continue;
    const part = new THREE.Mesh(o.geometry.clone(), o.material); part.geometry.setIndex(mine); o.geometry.setIndex(rest); part.castShadow = part.receiveShadow = true; part.frustumCulled = false; home.add(part);
    if (/Evening/.test(o.material.name)) { part.material = o.material.clone(); part.material.emissive = new THREE.Color(0xffc261); lights.push(part.material); }
  }
  // 닫힌 현관문(시작 연출의 그 문)과 그 안쪽
  box(home, .09, 2.1, DOOR.half * 2, DOOR.x, 1.19, DOOR.z, PAINT['KIT_DistrictGlass_445E69']); box(home, .06, .42, .09, DOOR.x + .27, 1.19, DOOR.z + .75, PAINT['KIT_DistrictRoof_747E80']);
  // 바깥: 집 앞면이 카메라를 본다. 안: 방이 실제 현관문 자리에 놓여 문과 창 밖으로 실제 골목이 보인다.
  const set = out => { home.visible = out; g.rotation.y = out ? -Math.PI / 2 : Math.PI; g.position.set(...(out ? [-8.5, 0, -5.68] : [-.64, -DOOR.floor, -6.48])); };
  return { g, home, lights, set };
}

/* ---------- 방: 집의 재질로 된 벽·바닥·문과 게임에 있는 가구 ---------- */
export function room(stage, scene) {
  const g = new THREE.Group(), hop = []; scene.add(g); // hop: 발을 구를 때마다 튀는 물건
  const item = (o, k = 1, late = 0) => { hop.push({ o, y: o.position.y, k, late, r: o.rotation.z }); return o; };
  const inside = (name, color) => mat(PAINT[name]?.color ?? color), wall = inside('KIT_DistrictWall_DDD8C9', 0xddd8c9), trim = inside('KIT_DistrictFrame_DDD9CC', 0xddd9cc), wood = inside('KIT_DoorOchre_BE8B4A', 0xbe8b4a), dark = inside('KIT_DarkTrim_424B49', 0x424b49), glass = inside('KIT_DistrictGlass_445E69', 0x445e69), metal = inside('KIT_DistrictRoof_747E80', 0x747e80);
  box(g, 6.4, .06, 5.4, 0, -.05, .7, dark, false); for (let i = 0; i < 18; i++) box(g, 6.3, .03, .29, 0, -.015, -1.83 + i * .3, wood, false);
  // 뒷벽은 창문 자리를 비운다(밖의 실제 골목이 보인다)
  const W = { x: -.35, y: 1.72, w: 1.6, h: 1.1 }, l = W.x - W.w / 2, r = W.x + W.w / 2;
  box(g, l + 3.2, 4, .1, (l - 3.2) / 2, 2, -2, wall); box(g, 3.2 - r, 4, .1, (r + 3.2) / 2, 2, -2, wall); box(g, W.w, W.y - W.h / 2, .1, W.x, (W.y - W.h / 2) / 2, -2, wall); box(g, W.w, 4 - W.y - W.h / 2, .1, W.x, (4 + W.y + W.h / 2) / 2, -2, wall);
  for (const s of [-1, 1]) { box(g, W.w + .16, .08, .16, W.x, W.y + s * W.h / 2, -1.98, trim); box(g, .08, W.h, .16, W.x + s * W.w / 2, W.y, -1.98, trim); } box(g, .05, W.h, .06, W.x, W.y, -1.98, trim);
  box(g, .1, 4, 5, 3.05, 2, .45, wall); box(g, .1, 4, .75, -3.05, 2, -1.62, wall); box(g, .1, 4, 3, -3.05, 2, 1.45, wall); box(g, .1, 1.8, 1.2, -3.05, 3.1, -.65, wall);
  box(g, 6.3, .14, .04, 0, .07, -1.93, trim); box(g, .04, .14, 4.8, 2.98, .07, .45, trim);
  // 현관문: 시작 연출에서 열리는 그 문(유리와 손잡이)
  const door = new THREE.Group(); door.position.set(-3.05, 0, -1.24); g.add(door); box(door, .07, 2.18, 1.18, 0, 1.1, .59, glass); box(door, .05, .4, .06, .12, 1.1, 1.02, metal); for (const y of [.95, 1.25]) box(door, .12, .05, .05, .06, y, 1.02, metal);
  // 게임 가구
  const put = (name, x, z, yaw, k, y = 0, late = 0) => { const a = new Actor({ group: g, mixers: stage.mixers }, name); a.p.set(x, y, z); a.o.rotation.y = yaw; item(a.o, k, late); return a; };
  const set = { fridge: put('Refriger', -2.35, -1.6, 0, .15), washer: put('Washing', -1.35, -1.6, 0, .3) };
  // 아직 풀지 못한 이삿짐 상자
  for (const [x, y, z, q, k, late] of [[.2, 0, -1.6, .08, .6, 0], [.86, 0, -1.55, -.12, .7, .01], [.5, 1, -1.6, .3, 1.1, .03]]) { const b = put('Box', x, z, q, k, 0, late); if (y) { b.p.y = b.size.y; hop.at(-1).y = b.size.y; } set.box = b; }
  // 벽의 전단지: 게임에서 날아다니는 그 전단지
  for (const [x, y, q] of [[.98, 1.95, .06], [1.5, 1.82, -.09]]) { const p = new THREE.Mesh(new THREE.PlaneGeometry(.4, .56), mat(0xffffff, { map: texture('Assets/_Game/Art/UI/FlyerPrototype.png') })); p.position.set(x, y, -1.94); p.rotation.z = q; g.add(item(p, .2)); }
  // 흔들리는 전등
  const bulb = new THREE.Group(); bulb.position.set(0, 2.95, .1); g.add(bulb); cyl(bulb, .012, 1.9, 0, .25, 0, dark).castShadow = false; cyl(bulb, .2, .13, 0, -.72, 0, metal, .07);
  const b = new THREE.Mesh(new THREE.SphereGeometry(.07, 14, 10), new THREE.MeshBasicMaterial({ color: 0xfff0b8 })); b.position.y = -.8; bulb.add(b);
  return { g, hop, bulb, door, set };
}

/* ---------- 소품 ---------- */
// 빚 영수증: 손에서 아래로 풀리고, 풀리는 동안 숫자가 시작 빚까지 올라간다
export function bill(scene) {
  const W = 1000, H = 1180, N = 60, WID = .82, LEN = WID * H / W; let shown = -1;
  const tex = picture(W, H, () => {});
  const write = won => {
    if (won === shown) return; shown = won; const g = tex.g; g.fillStyle = '#fffaf0'; g.fillRect(0, 0, W, H); g.textAlign = 'center'; g.fillStyle = '#23303a'; g.font = '250px ' + FONT; g.fillText('빚', W / 2, 330);
    for (let x = 60; x < W - 60; x += 46) { g.fillRect(x, 405, 28, 10); g.fillRect(x, 1010, 28, 10); }
    g.fillStyle = '#d8352a'; let s = 260; do g.font = `${s -= 2}px ` + FONT; while (g.measureText(DEBT.toLocaleString('ko-KR')).width > W - 110); g.fillText(won.toLocaleString('ko-KR'), W / 2, 680); g.font = '190px ' + FONT; g.fillText('원', W / 2, 915); tex.needsUpdate = true;
  };
  const geo = new THREE.PlaneGeometry(1, 1, 1, N), m = new THREE.Mesh(geo, mat(0xffffff, { map: tex, side: THREE.DoubleSide, emissive: 0xffffff, emissiveMap: tex, emissiveIntensity: .25 }));
  m.castShadow = true; m.frustumCulled = false; scene.add(m);
  const roll = cyl(scene, .07, WID, 0, 0, 0, 0xf4ecd8); roll.rotation.x = Math.PI / 2;
  // top: 손 위치, len: 풀린 길이
  function set(top, len, t, show, won = 0) {
    m.visible = roll.visible = show; if (!show) return; write(won);
    const p = geo.attributes.position, uv = geo.attributes.uv, drop = top.y - .03, R = .12, bend = drop - R; let x, y;
    for (let i = 0; i <= N; i++) {
      const s = len * i / N, a = (s - bend) / R;
      if (a < 0) { y = top.y - s; x = top.x + Math.sin(s * 5 - t * 9) * .012 * Math.min(1, s * 2); }
      else if (a < 1.57) { x = top.x + R * (1 - Math.cos(a)); y = .03 + R * (1 - Math.sin(a)); }
      else { x = top.x + R + (s - bend - R * 1.57); y = .03; }
      for (const k of [0, 1]) { p.setXYZ(i * 2 + k, x, y, top.z + (k ? -WID / 2 : WID / 2)); uv.setXY(i * 2 + k, k, 1 - s / LEN); }
    }
    p.needsUpdate = uv.needsUpdate = true; geo.computeVertexNormals();
    const r = lerp(.1, .035, len / LEN), floor = len > drop; roll.scale.set(r / .07, 1, r / .07); roll.position.set(x + (floor ? 0 : r), floor ? r + .03 : Math.max(r, y), top.z);
  }
  return { LEN, set };
}

export function alarmClock(scene) {
  const g = new THREE.Group(); scene.add(g);
  const face = picture(256, 256, c => { c.fillStyle = '#fffdf5'; c.fillRect(0, 0, 256, 256); c.fillStyle = '#23303a'; for (let i = 0; i < 12; i++) { const a = i * Math.PI / 6; c.beginPath(); c.arc(128 + Math.sin(a) * 98, 128 - Math.cos(a) * 98, i % 3 ? 6 : 12, 0, 7); c.fill(); } });
  const gold = mat(0xf0c04a, { roughness: .5 }), body = cyl(g, .3, .16, 0, 0, 0, 0xd8452f, .3, 30); body.rotation.z = Math.PI / 2;
  const f = new THREE.Mesh(new THREE.CircleGeometry(.255, 32), mat(0xffffff, { map: face, emissive: 0xffffff, emissiveMap: face, emissiveIntensity: .3 })); f.rotation.y = Math.PI / 2; f.position.x = .085; g.add(f);
  const hand = (l, w) => { const h = new THREE.Group(); h.position.x = .095; box(h, .012, l, w, 0, l / 2, 0, 0x23303a, false); g.add(h); return h; }, long = hand(.2, .025), short = hand(.13, .035);
  const bells = [-1, 1].map(s => { const b = new THREE.Mesh(new THREE.SphereGeometry(.13, 18, 10, 0, 7, 0, 1.6), gold); b.position.set(0, .28, s * .17); b.rotation.x = s * .55; b.castShadow = true; g.add(b); return b; });
  const ham = box(g, .04, .13, .04, 0, .36, 0, 0x555555); for (const s of [-1, 1]) cyl(g, .025, .14, 0, -.3, s * .16, 0x555555).rotation.x = -s * .5;
  return { g, tick(t) { long.rotation.x = -t * 14; short.rotation.x = -t * 1.6; ham.position.z = Math.sin(t * 90) * .06; bells.forEach((b, i) => b.position.y = .28 + Math.abs(Math.sin(t * 60 + i)) * .02); } };
}

export function piggy(scene) {
  const g = new THREE.Group(), pink = mat(0xf2a0b0); scene.add(g);
  const b = new THREE.Mesh(new THREE.SphereGeometry(.17, 20, 14), pink); b.scale.set(1.2, 1, 1); b.castShadow = true; g.add(b); cyl(g, .065, .07, -.2, .01, 0, 0xe68095).rotation.z = Math.PI / 2;
  for (const x of [-.1, .11]) for (const z of [-.08, .08]) cyl(g, .03, .09, x, -.17, z, pink);
  for (const z of [-.07, .07]) { const e = new THREE.Mesh(new THREE.ConeGeometry(.045, .09, 8), pink); e.position.set(-.1, .18, z); g.add(e); const q = new THREE.Mesh(new THREE.SphereGeometry(.018, 8, 6), mat(0x222222)); q.position.set(-.18, .06, z * 1.1); g.add(q); }
  box(g, .1, .012, .02, 0, .168, 0, 0x7a3d4a, false);
  const coin = new THREE.Group(); scene.add(coin); cyl(coin, .085, .022, 0, 0, 0, mat(0xe9a552, { roughness: .4 }), .085, 28).rotation.x = Math.PI / 2; cyl(coin, .06, .028, 0, 0, 0, 0xf6c987, .06, 24).rotation.x = Math.PI / 2;
  return { g, coin };
}

// 게임의 배달 가방(씬의 FoodBag + DeliveryBagReadability)과 같은 크기·색·띠
export const BAG = V(.7, .8, .42);
export function bag(scene) {
  const g = new THREE.Group(), col = (r, g, b) => new THREE.Color().setRGB(r, g, b, THREE.SRGBColorSpace), skin = (c, lift) => new THREE.MeshStandardMaterial({ color: c, roughness: .83, emissive: c, emissiveIntensity: lift }); scene.add(g);
  box(g, BAG.x, BAG.y, BAG.z, 0, 0, 0, skin(col(.91, .38, .10), .19)); box(g, BAG.x * 1.018, BAG.y * .12, BAG.z * 1.018, 0, BAG.y * .11, 0, skin(col(1, .86, .56), .36), false);
  return { g };
}

export function rays(scene) {
  const t = picture(512, 512, (c, w) => { c.translate(w / 2, w / 2); for (let i = 0; i < 14; i++) { const a = i / 14 * Math.PI * 2, q = c.createRadialGradient(0, 0, 10, 0, 0, w / 2); q.addColorStop(0, 'rgba(255,240,170,.95)'); q.addColorStop(1, 'rgba(255,225,120,0)'); c.fillStyle = q; c.beginPath(); c.moveTo(0, 0); c.arc(0, 0, w / 2, a, a + .24); c.fill(); } });
  const m = new THREE.Mesh(new THREE.PlaneGeometry(4.4, 4.4), flat(t, { transparent: true, depthWrite: false })); scene.add(m);
  const beam = new THREE.Mesh(new THREE.CylinderGeometry(.34, .75, 3, 28, 1, true), new THREE.MeshBasicMaterial({ color: 0xfff0b0, transparent: true, depthWrite: false, side: THREE.DoubleSide })); scene.add(beam);
  return { m, beam };
}
