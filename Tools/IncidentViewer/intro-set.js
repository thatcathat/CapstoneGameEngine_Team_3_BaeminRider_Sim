// 오프닝에 쓰는 무대: 밖에서 본 빌라, 주인공의 방, 빚 문서, 자명종, 저금통, 배달 가방.
import { THREE, V, lerp } from './core.js';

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

/* ---------- 바깥: 고함에 맞춰 들썩이는 빌라 ---------- */
export function street(scene) {
  const g = new THREE.Group(); scene.add(g);
  const glass = mat(0x4d6b7c, { roughness: .3 });
  box(g, 60, .1, 30, 0, -.05, 13, 0x454a54, false); box(g, 60, .16, 5, 0, 0, .2, 0xcac4b8, false);
  box(g, 60, .18, .25, 0, 0, 2.8, 0xada99f, false); box(g, 60, .1, 20, 0, -.04, -12, 0x8fae70, false);
  for (let x = -18; x < 20; x += 3.2) box(g, 1.5, .02, .14, x, .012, 7, 0xf2edd9, false);
  const house = (x, w, h, color, floors, skip) => {
    const b = new THREE.Group(); b.position.set(x, 0, -2.3); g.add(b);
    box(b, w, h, 6, 0, h / 2, -3, color); box(b, w + .3, .22, 6.3, 0, h + .1, -3, 0x6d665e);
    for (let f = 0; f < floors; f++) for (const s of [-1, 1]) {
      if (skip && f === 1 && s > 0) continue;
      box(b, w * .3 + .16, 1.36, .06, s * w * .25, 1.75 + f * 2.5, .03, 0xf3ead6); box(b, w * .3, 1.2, .08, s * w * .25, 1.75 + f * 2.5, .04, glass);
    }
    return b;
  };
  const left = house(-7.6, 6.4, 5.6, 0x7fa6c4, 2), right = house(7.8, 6.6, 8, 0xc295ac, 3);
  house(15.6, 7, 6, 0x86b285, 2); house(-15, 7, 7.6, 0xd8b36a, 3);
  const home = house(0, 6.8, 7.8, 0xe0b36a, 3, true);
  box(home, 1.3, 2.2, .1, -.1, 1.1, .08, 0x5f4433); box(home, 2, .14, .9, -.1, 2.42, .4, 0x4f8f86);
  cyl(home, .55, 1, 2.1, 8.4, -2.4, 0x3f87c9); box(home, .06, 1.6, .06, -2.2, 8.6, -1, 0x555555); box(home, .9, .05, .05, -2.2, 9.2, -1, 0x555555);
  // 2층 오른쪽: 불 켜진 창문
  const light = new THREE.MeshBasicMaterial({ color: 0xffd977 }), frame = 0xf7efdb; box(home, 2.74, 1.8, .06, 1.65, 4.3, .04, frame); box(home, 2.5, 1.56, .02, 1.65, 4.3, .08, light, false); box(home, .07, 1.56, .04, 1.65, 4.3, .09, frame, false); box(home, 2.5, .07, .04, 1.65, 4.3, .09, frame, false);
  const tree = x => {
    const t = new THREE.Group(); t.position.set(x, 0, 1.3); cyl(t, .13, 2, 0, 1, 0, 0x73543c, .1);
    const o = new THREE.Mesh(new THREE.IcosahedronGeometry(1.1, 1), mat(0x659e54, { flatShading: true })); o.position.y = 2.7; o.castShadow = true; t.add(o); g.add(t); return t;
  };
  return { g, home, trees: [tree(-4.4), tree(5.6)], light, neighbours: [left, right] };
}

/* ---------- 방 ---------- */
export function room(scene) {
  const g = new THREE.Group(), hop = []; scene.add(g); // hop: 발을 구를 때마다 튀는 물건
  const item = (o, k = 1, late = 0) => { hop.push({ o, y: o.position.y, k, late, r: o.rotation.z }); return o; };
  const grp = (x, y, z) => { const o = new THREE.Group(); o.position.set(x, y, z); g.add(o); return o; };
  const wood = picture(512, 512, (c, w) => {
    for (let i = 0; i < 8; i++) { c.fillStyle = ['#c4935b', '#cfa26c', '#bf8d55', '#cb9d66'][i % 4]; c.fillRect(0, i * 64, w, 64); c.fillStyle = '#a8794a'; c.fillRect(0, i * 64 + 62, w, 2); c.fillRect((i * 197) % 512, i * 64, 3, 62); }
  });
  wood.wrapS = wood.wrapT = THREE.RepeatWrapping; wood.repeat.set(1.6, 1.2);
  box(g, 6.4, .1, 5.4, 0, -.05, .7, mat(0xffffff, { map: wood }), false);
  const wall = mat(0xe9d9b4), trim = mat(0xb98d5e);
  box(g, 6.4, 4, .1, 0, 2, -2, wall); box(g, .1, 4, 5, 3.05, 2, .45, wall);
  box(g, .1, 4, .75, -3.05, 2, -1.62, wall); box(g, .1, 4, 3, -3.05, 2, 1.45, wall); box(g, .1, 1.8, 1.2, -3.05, 3.1, -.65, wall);
  box(g, 6.3, .14, .04, 0, .07, -1.93, trim); box(g, .04, .14, 4.8, 2.98, .07, .45, trim);
  // 창문
  box(g, 1.7, 1.2, .05, -.35, 1.7, -1.95, 0xf8f1df); box(g, 1.52, 1.02, .06, -.35, 1.7, -1.94, new THREE.MeshBasicMaterial({ color: 0xa9dcf5 }), false); box(g, .06, 1.05, .08, -.35, 1.7, -1.93, 0xf8f1df);
  // 현관문(왼쪽 벽). 바깥은 환한 빛
  const out = new THREE.Mesh(new THREE.PlaneGeometry(1.5, 2.6), new THREE.MeshBasicMaterial({ color: 0xfff6d8 })); out.position.set(-3.5, 1.2, -.65); out.rotation.y = Math.PI / 2; g.add(out);
  const door = grp(-3.05, 0, -1.24); box(door, .07, 2.18, 1.18, 0, 1.1, .59, 0x5f8f86); box(door, .12, .05, .16, .05, 1.05, 1.02, 0xd9c88a);
  // 벽: 빨간 동그라미투성이 달력과 독촉장
  const cal = picture(200, 250, c => {
    c.fillStyle = '#fffdf5'; c.fillRect(0, 0, 200, 250); c.fillStyle = '#d8452f'; c.fillRect(0, 0, 200, 46); 
    c.strokeStyle = '#d8452f'; c.lineWidth = 4;
    for (let i = 0; i < 20; i++) { const x = 28 + i % 5 * 36, y = 74 + (i / 5 | 0) * 46; c.fillStyle = '#5b5b5b'; c.fillRect(x - 7, y - 7, 14, 14); if (i > 8) { c.beginPath(); c.arc(x, y, 16, 0, 7); c.stroke(); } }
  });
  const calendar = new THREE.Mesh(new THREE.PlaneGeometry(.52, .65), mat(0xffffff, { map: cal })); calendar.position.set(.95, 1.75, -1.94); g.add(item(calendar, .25));
  for (const [x, y, r] of [[1.5, 1.95, .08], [1.82, 1.6, -.12], [1.42, 1.5, -.05]]) {
    const p = box(g, .26, .34, .012, x, y, -1.94, 0xfff3ea); p.rotation.z = r; box(p, .2, .05, .004, 0, .1, .008, 0xd8452f, false);
    for (const q of [.01, -.05]) box(p, .18, .02, .004, 0, q, .008, 0x9a9a9a, false);
  }
  // 밥상과 컵라면
  const table = grp(.35, 0, -1.25); box(table, 1.05, .05, .6, 0, .36, 0, 0x9c6a40); for (const x of [-.42, .42]) for (const z of [-.22, .22]) box(table, .05, .34, .05, x, .17, z, 0x7d5230); item(table, .7);
  for (const [x, z, c] of [[-.2, .05, 0xd8452f], [.12, -.08, 0xf0a63a], [.33, .1, 0xd8452f]]) { const cup = grp(.35 + x, .385, -1.25 + z); cyl(cup, .055, .13, 0, .065, 0, c, .075); cyl(cup, .077, .012, 0, .132, 0, 0xfff8ea); item(cup, 1.6, .02); }
  // 이부자리와 쌓인 고지서, 방석
  const bed = grp(-2.05, 0, -1.45); box(bed, 1.5, .12, .85, 0, .06, 0, 0x9fb7d6); box(bed, .34, .13, .6, -.52, .17, 0, 0xfaf6ea); box(bed, .9, .08, .88, .26, .15, 0, 0x6f8fc0); item(bed, .35);
  for (let i = 0; i < 7; i++) { const p = box(g, .3, .018, .22, -.75 + (i % 2) * .02, .02 + i * .02, -1.5, i % 3 ? 0xfdf7e8 : 0xf3b7a8); p.rotation.y = i * .7; item(p, .5 + i * .28, .01 * i); }
  box(g, .9, .03, .75, 1.35, .015, .05, 0xc9574b);
  // 흔들리는 전구
  const bulb = grp(0, 2.95, .1); cyl(bulb, .012, 1.9, 0, .25, 0, 0x3a3a3a).castShadow = false; cyl(bulb, .2, .13, 0, -.72, 0, 0x4f8f86, .07);
  const b = new THREE.Mesh(new THREE.SphereGeometry(.07, 14, 10), new THREE.MeshBasicMaterial({ color: 0xfff0b8 })); b.position.y = -.8; bulb.add(b);
  return { g, hop, bulb, door };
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
