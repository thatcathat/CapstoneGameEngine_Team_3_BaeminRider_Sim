// 화면 연출 그림 도구. 게임 UI처럼 단색 면과 잉크 선만 쓴다. 좌표는 높이 1080 기준, (0,0) = 왼쪽 위.
import { lerp, clamp, smooth, rng } from './core.js';
export const INK = '#263531', PAPER = '#fffbed', MINT = '#78dfc8', YELLOW = '#ffda65', CORAL = '#ff9c86', RED = '#e2452f', BRICK = '#9e3e13', AMBER = '#ff9f2e', NAVY = '#2c4a78', BLUE = '#3f7be0', GOLD = '#ffc933', PLUM = '#5a3a6e';
export const H = 1080, pop = k => k <= 0 ? 0 : k >= 1 ? 1 : 1 + 2.7 * (k - 1) ** 3 + 1.7 * (k - 1) ** 2;
const img = p => { const i = new Image(); i.src = '/Assets/_Game/Art/UI/' + p + '.png'; return i; };
export const PIC = Object.fromEntries(['Timer', 'Navigation', 'Sun', 'Check', 'Alert'].map(n => [n, img('DeliveryIcons/' + n)]));
export const COMIC = Object.fromEntries(['collision_1', 'tire_1', 'monkey_1', 'banana_1', 'punch_1'].map(n => [n, img('DeliveryComics/' + n)]));
const hash = n => { const s = Math.sin(n * 127.1) * 43758.5453; return s - Math.floor(s); };

// 가장자리 띠(비네팅). depth: 안으로 들어오는 px, dir: 그쪽 가장자리가 더 두껍다({x: 1} = 오른쪽, {y: 1} = 아래), only: 그쪽에만 그린다.
// 만화풍은 단색 띠를 겹치고 안쪽 선이 초당 8번 꿈틀거린다. spiky 는 뾰족한 충격 모양.
export function rim(g, W, { color, depth, alpha = .8, bands = 3, spiky = 0, dir, only = false, t = 0, soft = false }) {
  if (depth < 2 || alpha <= .01) return;
  g.save();
  if (soft) {
    const cx = W / 2 - (dir?.x || 0) * depth * .9, cy = H / 2 - (dir?.y || 0) * depth * .7, r = H * .74;
    g.translate(cx, cy); g.scale(W / H, 1);
    const s = g.createRadialGradient(0, 0, Math.max(0, r - depth * 2.4), 0, 0, r); s.addColorStop(0, color + '00'); s.addColorStop(1, color + 'ff');
    if (only) { const a = Math.atan2(dir.y || 0, dir.x || 0); g.beginPath(); g.moveTo(0, 0); g.arc(0, 0, 2000, a - .8, a + .8); g.clip(); }
    g.globalAlpha = alpha; g.fillStyle = s; g.fillRect(-3000, -2000, 6000, 4000); g.restore(); return;
  }
  const beat = Math.floor(t * 8), N = 96, round = (W + H) * 2; g.fillStyle = color;
  for (let b = 0; b < bands; b++) {
    const d = depth * (1 - b / bands); g.globalAlpha = 1 - (1 - alpha) ** (1 / bands); g.beginPath(); g.rect(-40, -40, W + 80, H + 80);
    for (let i = 0; i < N; i++) {
      // 화면 둘레를 고르게 돈다. 모서리는 둥글게 안으로 당긴다.
      let o = i / N * round, x, y; if (o < W) { x = o / W * 2 - 1; y = -1; } else if ((o -= W) < H) { x = 1; y = o / H * 2 - 1; } else if ((o -= H) < W) { x = 1 - o / W * 2; y = 1; } else { x = -1; y = 1 - (o - W) / H * 2; }
      const pull = lerp(1, (Math.abs(x) ** 6 + Math.abs(y) ** 6) ** (-1 / 6), clamp(depth / 110)), size = Math.hypot(x, y), c = x / size, s = y / size; x *= pull; y *= pull;
      const toward = dir ? (c * (dir.x || 0) + s * (dir.y || 0)) / Math.hypot(dir.x || 0, dir.y || 0) : 0, side = dir ? only ? smooth(.35, .95, toward) * 1.5 : 1 + .6 * toward : 1;
      const n = hash(i * 3.7 + beat * 17.3 + b * 5.1), w = spiky ? (i % 2 ? .25 : 1 + spiky * n) : .86 + .28 * (.5 + .5 * Math.sin(i * .9 + beat * 2.1 + b)) * (.7 + .3 * n);
      const v = only && side <= 0 ? -30 : Math.max(0, d * side * w), px = W / 2 + x * (W / 2 - v), py = H / 2 + y * (H / 2 - v);
      if (i) g.lineTo(px, py); else g.moveTo(px, py);
    }
    g.closePath(); g.fill('evenodd');
  }
  g.restore();
}

// 가운데로 모이는 속도선. from: 화면 반지름에 대한 시작 비율, dir 을 주면 그쪽에만 나온다.
export function lines(g, W, { color = PAPER, n = 46, from = .62, alpha = .8, width = 13, t = 0, x = W / 2, y = H * .52, dir }) {
  if (alpha <= .01) return;
  const r = rng(Math.floor(t * 14) * 97 + 5), R = Math.hypot(W, H) * .62;
  g.save(); g.globalAlpha = alpha; g.fillStyle = color; g.beginPath();
  for (let i = 0; i < n; i++) {
    const a = (i + r()) / n * Math.PI * 2, c = Math.cos(a), s = Math.sin(a), near = R * (from + r() * .24), w = width * (.4 + r()), far = R * 1.3;
    if (dir && c * (dir.x || 0) + s * (dir.y || 0) < .55) continue;
    g.moveTo(x + c * near, y + s * near); g.lineTo(x + c * far - s * w, y + s * far + c * w); g.lineTo(x + c * far + s * w, y + s * far - c * w); g.closePath();
  }
  g.fill(); g.restore();
}

// 한 곳만 밝게 남기고 어둡게. 안쪽 선도 단색이다.
export function spot(g, W, x, y, r, { color = '#16223a', alpha = .5 } = {}) {
  if (alpha <= .01) return;
  g.save(); g.fillStyle = color;
  for (const [k, a] of [[1, alpha * .62], [1.22, alpha * .5]]) { g.globalAlpha = a; g.beginPath(); g.rect(0, 0, W, H); g.moveTo(x + r * k, y); g.arc(x, y, r * k, 0, 7); g.fill('evenodd'); }
  g.restore();
}

export function box(g, x, y, w, h, r, fill, line = 3.5, shadow = 0) {
  if (shadow) { g.fillStyle = INK; g.beginPath(); g.roundRect(x + shadow * .7, y + shadow, w, h, r); g.fill(); }
  g.beginPath(); g.roundRect(x, y, w, h, r); g.fillStyle = fill; g.fill();
  if (line) { g.lineWidth = line; g.strokeStyle = INK; g.stroke(); }
}
export function word(g, s, x, y, size, color = INK, align = 'center') { g.font = `${size}px "Black Han Sans"`; g.textAlign = align; g.textBaseline = 'middle'; g.fillStyle = color; g.fillText(s, x, y); }
// 잉크 테두리를 두른 세모
export function wedge(g, pts, fill, line = 13) { g.beginPath(); pts.forEach(([x, y], i) => i ? g.lineTo(x, y) : g.moveTo(x, y)); g.closePath(); g.lineJoin = 'round'; g.lineWidth = line; g.strokeStyle = INK; g.stroke(); g.fillStyle = fill; g.fill(); }
export function comic(g, name, x, y, age) {
  const i = COMIC[name]; if (age < 0 || age > 1.05 || !i?.naturalWidth) return;
  const h = 260 * lerp(.4, 1, pop(clamp(age / .16))), w = h * i.naturalWidth / i.naturalHeight;
  g.save(); g.globalAlpha = 1 - smooth(.75, 1.05, age); g.drawImage(i, x - w / 2, y - h / 2, w, h); g.restore();
}
// 양쪽 아래에서 솟는 종잇조각
export function confetti(g, W, age, { n = 46, colors = [MINT, YELLOW, PAPER, CORAL] } = {}) {
  if (age < 0 || age > 2.6) return;
  const r = rng(3);
  for (let i = 0; i < n; i++) {
    const s = i % 2 ? 1 : -1, vx = -s * (180 + r() * 620), vy = -(900 + r() * 900), a = r() * 6 + age * (5 + r() * 7), w = 17 + r() * 17, c = colors[Math.floor(r() * colors.length)];
    const x = (s > 0 ? W + 20 : -20) + vx * age * (1 - age * .13), y = H + 20 + vy * age + 820 * age * age; if (y > H + 40) continue;
    g.save(); g.translate(x, y); g.rotate(a); g.scale(1, Math.abs(Math.cos(a * 1.3)) * .8 + .2); g.fillStyle = c; g.strokeStyle = INK; g.lineWidth = 2.5; g.beginPath(); g.rect(-w / 2, -w * .32, w, w * .64); g.fill(); g.stroke(); g.restore();
  }
}
// 머리 위를 도는 별(어지러움)
export function dizzy(g, x, y, t, alpha, n = 4) {
  if (alpha <= .01) return;
  g.save(); g.globalAlpha = alpha; g.lineJoin = 'round'; g.lineWidth = 3.5; g.strokeStyle = INK; g.fillStyle = YELLOW;
  for (let i = 0; i < n; i++) {
    const a = t * 5 + i / n * 6.283, X = x + Math.cos(a) * 92, Y = y + Math.sin(a) * 24, s = 19 + 5 * Math.sin(a); g.beginPath();
    for (let k = 0; k < 10; k++) { const b = k / 10 * 6.283 - 1.571 + t, q = k % 2 ? s * .46 : s; g[k ? 'lineTo' : 'moveTo'](X + Math.cos(b) * q, Y + Math.sin(b) * q); }
    g.closePath(); g.fill(); g.stroke();
  }
  g.restore();
}

// 아이콘 원본은 흰색이라 게임처럼 잉크색으로 물들인다.
const inked = {};
const pic = (g, name, x, y, s) => {
  const i = PIC[name]; if (!i.naturalWidth) return;
  if (!inked[name]) { const c = inked[name] = document.createElement('canvas'); c.width = c.height = 96; const q = c.getContext('2d'); q.drawImage(i, 0, 0, 96, 96); q.globalCompositeOperation = 'source-in'; q.fillStyle = INK; q.fillRect(0, 0, 96, 96); }
  g.drawImage(inked[name], x, y, s, s);
};
// 게임 HUD의 자리만 잡은 간략판: 위 가운데 목표 카드(560x68)와 왼쪽 위 시간대. bump: 시계 확대, shake: 시계 흔들림.
export function hud(g, W, { title = '전달  502호님', meters = 84, clock = '0:48', plate = '#f8e6bc', bump = 0, shake = 0, icon = 'Navigation', mint = MINT }) {
  g.save(); g.translate(24, 22); box(g, 0, 0, 176, 64, 16, PAPER); pic(g, 'Sun', 14, 10, 26); word(g, '점심', 50, 25, 21, INK, 'left'); box(g, 14, 46, 148, 7, 3, '#dee5e1', 0); box(g, 14, 46, 74, 7, 3, YELLOW, 0); g.restore();
  g.save(); g.translate(W / 2, 16); box(g, -280, 0, 560, 68, 18, PAPER); g.beginPath(); g.arc(-247, 34, 23, 0, 7); g.fillStyle = mint; g.fill(); g.lineWidth = 2.5; g.strokeStyle = INK; g.stroke(); pic(g, icon, -259, 22, 24);
  word(g, title, -208, 36, 24, INK, 'left'); box(g, 31, 16, 76, 36, 18, '#f8e6bc', 0); word(g, meters + 'm', 69, 35, 20);
  g.translate(198 + shake, 34); g.scale(1 + bump, 1 + bump); box(g, -70, -22, 140, 44, 22, plate, bump > .04 ? 3 : 0); pic(g, 'Timer', -60, -10, 20); word(g, clock, 13, 1, clock.length > 5 ? 18 : 23); g.restore();
}
export function reward(g, W, age) {
  if (age < 0) return;
  g.save(); g.translate(W - 24 - 300 * pop(clamp(age / .25)), H - 130); box(g, 0, 0, 300, 96, 20, PAPER); g.beginPath(); g.arc(46, 48, 25, 0, 7); g.fillStyle = MINT; g.fill(); pic(g, 'Check', 32, 34, 28);
  word(g, '+4,200원', 88, 38, 32, INK, 'left'); word(g, '정시 배달!', 88, 70, 18, '#637169', 'left'); g.restore();
}
export { lerp, clamp, smooth };
