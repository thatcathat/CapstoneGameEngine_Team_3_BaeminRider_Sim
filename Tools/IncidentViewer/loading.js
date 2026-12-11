// 로딩 화면: 화면 아래에 걸친 영수증 기계가 준비가 끝난 일을 한 줄씩 찍어 내고, 오른쪽 아래 카드가 지금 하는 일을 알려 준다.
// 시각 t 와 '짜인 시간표'만으로 모든 장면을 그린다. 좌표는 높이 1080 화면 기준이고 x 는 화면 가운데가 0 이다.
import { makePrinter, ART } from './loading-printer.js';
const INK = '#263531', PAPER = '#fffbed', IVORY = '#eee8d4', MUTED = '#637169', STAMP = '#9e3e13';
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v)), lerp = (a, b, k) => a + (b - a) * k, smooth = (a, b, v) => { const k = clamp((v - a) / (b - a)); return k * k * (3 - 2 * k); };
const back = k => k >= 1 ? 1 : 1 + 2.2 * (k - 1) ** 3 + 1.2 * (k - 1) ** 2;
const W = 640, H = 820, SLOT = 968; // 영수증 크기, 종이가 나오는 높이

/* ===== 무엇이 언제 찍히나 =====
   at: 게임의 실제 준비 진행(SceneController)이 이 값에 닿으면 찍을 수 있다. end: 그 줄을 찍고 났을 때 나온 종이 길이 */
const GAME = {
  title: '배달 준비표', place: '명지대 확장 구역', shift: '3일차  ·  킥보드', note: '보유 현금  41,500원   /   누적 별  23개', seal: '출발 승인', done: '출발 준비 끝!',
  rows: [[0, 96], [0, 168], [.12, 222], [.28, 302], [.42, 360], [.56, 424, '동네 지도'], [.7, 468, '교통'], [.85, 512, '행인'], [.97, 556, '오늘의 거리'], [1, H]],
  now: [[0, '가게 문 여는 중'], [.3, '동네 지도 펴는 중'], [.56, '차들 내보내는 중'], [.7, '행인 부르는 중'], [.85, '오늘의 거리 살피는 중']],
};
const TITLE = {
  title: '배달 센터', place: '오늘도 배달!', shift: '업무  ·  타이틀로 이동', note: '오늘도 무사 배달!', seal: '준비 완료', done: '준비 끝!',
  rows: [[0, 96], [0, 168], [.12, 222], [.3, 302], [.5, 360], [.6, 424, '배달 가방 정리'], [.75, 468, '메뉴 화면'], [.97, 562], [1, H]],
  now: [[0, '가게로 돌아가는 중'], [.5, '메뉴 화면 펴는 중']],
};
export const SCENES = { game: GAME, title: TITLE };
const FEED = .17, REST = .08, RUSH = .075, IN = .34; // 한 줄 찍는 시간, 줄 사이 쉼, 준비가 끝난 뒤 남은 줄, 기계가 놓이는 시간

// 로딩에 걸린 시간 total 로 시간표를 짠다. freeze 초 동안은 게임이 씬을 켜느라 화면 전체가 멈춘다.
export function plan(kind, total, freeze = 0) {
  const s = SCENES[kind], open = total * .5, marks = []; let t = IN;
  const reach = p => p <= .55 ? IN + p / .55 * (open - IN) : lerp(open, total, (p - .55) / .45), lines = [];
  for (const [p, end, name] of s.rows) {
    const ready = p >= 1 ? total : reach(p), rush = ready >= total || t > total, from = Math.max(t, ready), took = rush ? RUSH * (end === H ? 4 : 1) : FEED;
    lines.push({ from, to: from + took, end, name }); t = from + took + (rush ? 0 : REST);
  }
  const stamp = t + .1, tear = stamp + .5, end = tear + .75; marks.push(['기계 등장', 0], ['인쇄', IN], ['준비 끝', total], ['도장', stamp], ['뜯겨 날아감', tear]);
  return { s, kind, lines, total, stamp, tear, end, marks, freeze, open, progress: t => t < open ? .55 * clamp((t - IN) / (open - IN)) : lerp(.55, 1, clamp((t - open) / (total - open))) };
}
// 화면 시각 → 장면 시각: 멈춘 동안 장면 시각은 서 있다
export const shown = (p, t) => p.freeze && t > p.open ? Math.max(p.open, t - p.freeze) : t;

function out(p, t) { // 지금까지 나온 종이 길이와, 찍는 중인지
  let length = 0, busy = false;
  for (const l of p.lines) { if (t < l.from) break; const k = clamp((t - l.from) / (l.to - l.from)); length = lerp(length, l.end, k); if (k < 1) { busy = true; break; } }
  return { length, busy };
}

/* ===== 그림 ===== */
const F = (g, size, bold) => g.font = `${size}px ${bold ? '"Black Han Sans"' : '"Noto KR"'}`;
function text(g, s, x, y, size, { bold = 0, color = INK, align = 'center' } = {}) { F(g, size, bold); g.fillStyle = color; g.textAlign = align; g.textBaseline = 'middle'; g.fillText(s, x, y); }
function block(g, x, y, w, h, r, fill, line = 5) { g.beginPath(); g.roundRect(x, y, w, h, r); g.fillStyle = fill; g.fill(); if (line) { g.lineWidth = line; g.strokeStyle = INK; g.lineJoin = 'round'; g.stroke(); } }
function shape(g, pts, fill, line = 5) { g.beginPath(); pts.forEach(([x, y], i) => i ? g.lineTo(x, y) : g.moveTo(x, y)); g.closePath(); g.fillStyle = fill; g.fill(); if (line) { g.lineWidth = line; g.strokeStyle = INK; g.lineJoin = 'round'; g.stroke(); } }

// 다 찍힌 영수증 한 장. 왼쪽 위가 (0, 0)
function sheet(g, s) {
  const teeth = 36, step = W / teeth; g.beginPath(); g.moveTo(0, 12);
  for (let i = 0; i < teeth; i++) { g.lineTo((i + .5) * step, 2); g.lineTo((i + 1) * step, 12); }
  for (let i = teeth; i > 0; i--) { g.lineTo(i * step, H - 12); g.lineTo((i - .5) * step, H - 2); }
  g.lineTo(0, H - 12); g.closePath(); g.fillStyle = PAPER; g.fill(); g.lineWidth = 3; g.strokeStyle = INK; g.lineJoin = 'round'; g.stroke();
  const rule = y => { g.setLineDash([10, 7]); g.beginPath(); g.moveTo(54, y); g.lineTo(W - 54, y); g.lineWidth = 2.5; g.strokeStyle = '#26353155'; g.stroke(); g.setLineDash([]); };
  text(g, '오늘도 배달!  /  배차 센터', W / 2, 62, 24, { color: MUTED }); text(g, s.title, W / 2, 129, 64, { bold: 1 }); text(g, s.place, W / 2, 193, 29); rule(226);
  text(g, s.shift, W / 2, 271, 37, { bold: 1 }); text(g, s.note, W / 2, 328, 23); rule(364);
  for (const [, end, name] of s.rows) if (name) {
    const y = end - 32; text(g, name, 62, y, 27, { align: 'left' }); const a = 62 + g.measureText(name).width + 16; text(g, '완료', W - 62, y, 27, { bold: 1, align: 'right', color: '#12806f' });
    g.setLineDash([3, 9]); g.beginPath(); g.moveTo(a, y + 8); g.lineTo(W - 132, y + 8); g.lineWidth = 3; g.strokeStyle = '#26353166'; g.stroke(); g.setLineDash([]);
  }
  rule(562); let x = 160; for (let i = 0; x < W - 160; i++) { const w = [3, 6, 2, 9, 4, 3, 7][i * 5 % 7]; g.fillStyle = INK; g.fillRect(x, 712, w, 58); x += w + [4, 3, 6, 3, 5][i * 3 % 5]; }
}
function seal(g, s, k) {
  g.save(); g.translate(W / 2, 640); g.rotate(-.17); g.scale(lerp(1.7, 1, k * k), lerp(1.7, 1, k * k)); g.globalAlpha = clamp(k * 3);
  g.lineWidth = 6; g.strokeStyle = STAMP; g.beginPath(); g.roundRect(-160, -44, 320, 88, 14); g.fillStyle = '#fffbedcc'; g.fill(); g.stroke(); g.lineWidth = 2.5; g.beginPath(); g.roundRect(-150, -34, 300, 68, 9); g.stroke(); text(g, s.seal, 0, 3, 48, { bold: 1, color: STAMP }); g.restore();
}

// 화면 아래에 걸친 로우폴리 영수증 기계(loading-printer.js). 윗부분만 보인다.
const BODY = 452; let art;
function part(g, picture) { art ??= makePrinter(); g.drawImage(art[picture], -ART.x, SLOT - ART.y, ART.width, ART.height); }

// 오른쪽 아래 로딩 표시. x, y 는 카드의 오른쪽 아래
const BADGE = 280;
function badge(g, t, x, y, { done, now }) {
  g.save(); g.translate(x - BADGE, y - 112); block(g, 5, 7, BADGE, 112, 22, INK, 0); block(g, 0, 0, BADGE, 112, 22, PAPER, 4);
  text(g, done ? '준비 완료' : '로딩 중' + '.'.repeat(1 + Math.floor(t * 2.5) % 3), 30, 43, 36, { bold: 1, align: 'left' }); text(g, now, 30, 80, 21, { color: MUTED, align: 'left' }); g.restore();
}

// 로딩이 끝나고 드러나는 게임 화면의 자리 표시
function street(g, half) {
  const s = g.createLinearGradient(0, 0, 0, 760); s.addColorStop(0, '#7cc4f2'); s.addColorStop(1, '#dff2fb'); g.fillStyle = s; g.fillRect(-half, 0, half * 2, 1080);
  [[-900, 420, 330], [-540, 520, 260], [-260, 380, 300], [80, 500, 330], [430, 400, 280], [730, 520, 360]].forEach(([x, y, w], i) => { g.fillStyle = ['#e8c7a0', '#c9d8c5', '#e6b09a', '#d8d2e4', '#f0d9a4', '#b9cfd8'][i]; g.fillRect(x, y, w, 800 - y); g.fillStyle = '#ffffff88'; for (let a = x + 30; a < x + w - 40; a += 70) for (let b = y + 36; b < 720; b += 84) g.fillRect(a, b, 38, 46); });
  g.fillStyle = '#b9b3a6'; g.fillRect(-half, 790, half * 2, 60); g.fillStyle = '#5c6468'; g.fillRect(-half, 850, half * 2, 230); g.fillStyle = '#f4efdc'; for (let x = -Math.ceil(half / 220) * 220; x < half; x += 220) g.fillRect(x, 950, 120, 14);
}

let print = {}; // 뜯긴 종이는 그림 한 장을 가로 띠로 잘라 휘게 그린다
function page(p, sealed) { const key = p.kind + sealed; if (print[key]) return print[key]; const c = document.createElement('canvas'); c.width = W * 2 + 12; c.height = H * 2 + 12; const g = c.getContext('2d'); g.scale(2, 2); g.translate(3, 3); sheet(g, p.s); if (sealed) seal(g, p.s, 1); return print[key] = c; }
export const forget = () => print = {};
// 게임으로 옮길 그림(Assets/_Game/Art/UI/Resources/Loading). LampLit 은 앞판 위에 겹치는 켜진 LED, Badge 는 오른쪽 아래 카드의 바탕이다.
export function pictures() {
  art ??= makePrinter(); const make = (w, h, paint) => { const c = document.createElement('canvas'); c.width = w; c.height = h; paint(c.getContext('2d')); return c; };
  return { PrinterBack: art.back, PrinterFront: art.front, LampLit: make(128, 128, g => g.drawImage(art.lit, -(ART.x + 272 - 32) * 2, -(ART.y + 50 - 32) * 2)),
    Badge: make(512, 256, g => { g.scale(512 / 292, 256 / 124); g.translate(3, 2); block(g, 5, 7, BADGE, 112, 22, INK, 0); block(g, 0, 0, BADGE, 112, 22, PAPER, 4); }) };
}

/* ===== 한 장면 ===== */
export function draw(canvas, p, clock) {
  const dpr = devicePixelRatio || 1, cw = canvas.clientWidth, ch = canvas.clientHeight; if (canvas.width !== Math.round(cw * dpr) || canvas.height !== Math.round(ch * dpr)) { canvas.width = Math.round(cw * dpr); canvas.height = Math.round(ch * dpr); }
  const g = canvas.getContext('2d'), k = Math.min(ch / 1080, cw / 1360), half = cw / k / 2, top = 1080 - ch / k, badgeY = half - 44 - BADGE < BODY + 24 ? 852 : 1040, t = shown(p, clock); // 좁은 화면에서는 로딩 표시가 기계 위로 올라간다
  g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, canvas.width, canvas.height); g.setTransform(dpr * k, 0, 0, dpr * k, cw * dpr / 2, (ch - 1080 * k) * dpr);
  const away = clamp((t - p.tear) / .62), veil = 1 - smooth(.15, .95, away), { length, busy } = out(p, t), done = t >= p.total, printed = t >= p.lines.at(-1).to;
  if (veil < 1) { g.fillStyle = '#7cc4f2'; g.fillRect(-half, top, half * 2, -top + 1); street(g, half); }
  g.save(); g.globalAlpha = veil; g.fillStyle = IVORY; g.fillRect(-half, top, half * 2, 1080 - top); g.restore();
  // 기계: 아래에서 올라와 아래쪽에 걸치고, 다 끝나면 내려간다. 찍는 동안 떤다
  const rise = (1 - back(clamp(t / IN))) * 210 + smooth(.1, .8, away) * 230, hum = busy ? Math.sin(t * 95) * 1.8 : 0, jolt = t > p.stamp ? 7 * Math.exp(-(t - p.stamp) * 16) : 0;
  g.save(); g.translate((busy ? Math.sin(t * 71) * 1.1 : 0), rise + hum + jolt); part(g, 'back');
  if (away <= 0 && length > 1) {
    g.save(); g.beginPath(); g.rect(-W / 2 - 20, -400, W + 40, 400 + SLOT); g.clip(); g.translate(-W / 2 + (busy ? Math.sin(t * 83) * .9 : 0), SLOT - length); g.drawImage(page(p, false), -3, -3, W + 6, H + 6);
    const s = clamp((t - p.stamp) / .1); if (t > p.stamp) seal(g, p.s, s);
    g.restore(); g.fillStyle = '#2635311c'; g.fillRect(-W / 2 + 1.5, Math.max(SLOT - 16, SLOT - length + 12), W - 3, Math.min(16, Math.max(0, length - 12))); // 구멍 앞의 그늘, 단색
  }
  part(g, printed || (busy ? Math.sin(t * 26) > -.3 : Math.sin(t * 6) > 0) ? 'lit' : 'front'); // 빨간 LED: 찍는 동안 깜빡이고, 다 찍으면 켜져 있다
  g.restore();
  const now = done ? p.s.done : p.s.now.findLast(n => p.progress(t) >= n[0])[1]; g.save(); g.globalAlpha = smooth(.05, .25, t) * (1 - smooth(.1, .5, away)); badge(g, t, half - 44, badgeY, { done, now }); g.restore();
  if (away > 0 && away < 1) fly(g, p, away, half);
  // 이전 화면에서 덮여 들어온다
  const cover = 1 - smooth(0, .16, t); if (cover > 0) { g.fillStyle = `rgba(38,53,49,${cover})`; g.fillRect(-half, top, half * 2, 1080 - top); }
}
// 지금 게임처럼 종이가 살짝 들렸다가 휘며 오른쪽 위로 날아간다
function fly(g, p, a, half) {
  const c = page(p, true), lift = smooth(0, .26, a), go = clamp((a - .08) / .92) ** 2, n = 240, sh = c.height / n; g.save();
  g.translate(half * 1.25 * go - 30 * lift * (1 - go), SLOT - H / 2 - 46 * lift - go * 760); g.rotate(-.1 * lift + .62 * go); const size = (1 + .05 * lift) * (1 - .52 * go); g.scale(size, size);
  for (let i = 0; i < n; i++) { const v = i / (n - 1) - .5, w = Math.sin(v * 6.4 - a * 8), bend = 46 * lift * w * (1 - .3 * go), narrow = 1 - .16 * lift * (w * .5 + .5) - .22 * go; g.drawImage(c, 0, i * sh, c.width, sh + 1, -W / 2 * narrow + bend, v * H * (1 - .1 * lift), (W + 6) * narrow, H / n * (1 - .1 * lift) + 1); const d = Math.cos(v * 6.4 - a * 8) * .13 * lift; g.fillStyle = d > 0 ? `rgba(38,53,49,${d})` : `rgba(255,255,255,${-d})`; g.fillRect(-W / 2 * narrow + bend + 4, v * H * (1 - .1 * lift), W * narrow - 8, H / n * (1 - .1 * lift) + .6); }
  g.restore();
}
