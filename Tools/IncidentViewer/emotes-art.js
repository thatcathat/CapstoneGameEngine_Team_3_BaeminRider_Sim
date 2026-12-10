// NPC 감정 이모티콘: 그림과 움직임. 기존 느낌표(노란 바탕 + 짙은 갈색 테두리)와 같은 그림체로 맞춘다.
// 움직임은 나이(초)만으로 정해지는 스프라이트 목록이라 유니티 IncidentFx.Emit(한 프레임 파티클)으로 그대로 옮길 수 있다.
import { THREE, V, lerp, clamp, smooth } from './core.js';

const INK = '#461c18', YELLOW = '#ffce30', SKY = '#6cc4f5', RED = '#f0443c', PINK = '#ff7d9c', WHITE = '#fffdf5';
const N = 256, TAU = Math.PI * 2, RIM = .17;
const pop = k => k <= 0 ? .001 : k >= 1 ? 1 : 1 + 2.7 * (k - 1) ** 3 + 1.7 * (k - 1) ** 2;

/* ---------- 그림 ---------- */
function paint(fn) {
  const c = document.createElement('canvas'); c.width = c.height = N; const g = c.getContext('2d');
  g.translate(N / 2, N / 2); g.scale(N / 2, N / 2); g.lineJoin = g.lineCap = 'round'; fn(g);
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 4; return t;
}
const solid = (g, path, fill, rim = RIM) => { g.beginPath(); path(g); g.strokeStyle = INK; g.lineWidth = rim; g.stroke(); g.fillStyle = fill; g.fill(); };
const line = (g, path, col, w, rim = .15, ink = INK) => { g.beginPath(); path(g); g.strokeStyle = ink; g.lineWidth = w + rim; g.stroke(); g.strokeStyle = col; g.lineWidth = w; g.stroke(); };
const plain = (g, path, col, w) => { g.beginPath(); path(g); g.strokeStyle = col; g.lineWidth = w; g.stroke(); };
const blob = (g, x, y, rx, ry, col, r = 0) => { g.beginPath(); g.ellipse(x, y, rx, ry, r, 0, TAU); g.fillStyle = col; g.fill(); };
const circle = (x, y, r) => g => g.arc(x, y, r, 0, TAU);
const heartPath = g => { g.moveTo(0, .74); g.bezierCurveTo(-1.1, .02, -.78, -.74, -.36, -.66); g.bezierCurveTo(-.14, -.64, -.04, -.48, 0, -.34); g.bezierCurveTo(.04, -.48, .14, -.64, .36, -.66); g.bezierCurveTo(.78, -.74, 1.1, .02, 0, .74); g.closePath(); };
const dropPath = g => { g.moveTo(0, -.78); g.bezierCurveTo(.14, -.4, .52, -.06, .52, .28); g.arc(0, .28, .52, 0, Math.PI); g.bezierCurveTo(-.52, -.06, -.14, -.4, 0, -.78); g.closePath(); };
const cloudPath = g => { g.moveTo(-.5, .42); g.arc(-.52, .12, .3, Math.PI * .5, Math.PI * 1.35); g.arc(-.2, -.2, .38, Math.PI * 1.02, Math.PI * 1.75); g.arc(.3, -.14, .34, Math.PI * 1.3, Math.PI * 2.02); g.arc(.56, .14, .28, -Math.PI * .45, Math.PI * .5); g.closePath(); };
const starPath = (n, inner, outer) => g => { for (let i = 0; i < n * 2; i++) { const a = i / (n * 2) * TAU - Math.PI / 2, r = i % 2 ? inner : outer; g[i ? 'lineTo' : 'moveTo'](Math.cos(a) * r, Math.sin(a) * r); } g.closePath(); };

export const A = {
  bang: paint(g => { solid(g, g => { g.moveTo(-.2, -.7); g.quadraticCurveTo(0, -.92, .2, -.7); g.lineTo(.1, .14); g.quadraticCurveTo(0, .24, -.1, .14); g.closePath(); }, YELLOW, .22); solid(g, circle(0, .6, .17), YELLOW, .22); }),
  question: paint(g => { line(g, g => { g.arc(0, -.34, .34, Math.PI * 1.05, Math.PI * 2.28); g.quadraticCurveTo(0, .06, 0, .22); }, SKY, .24, .2); solid(g, circle(0, .64, .15), SKY, .2); }),
  note: paint(g => { line(g, g => { g.moveTo(.1, .46); g.lineTo(.1, -.66); g.quadraticCurveTo(.16, -.36, .5, -.22); }, '#35c9a5', .17); solid(g, g => g.ellipse(-.12, .5, .28, .21, -.35, 0, TAU), '#35c9a5'); }),
  notes: paint(g => { line(g, g => { g.moveTo(-.28, .5); g.lineTo(-.28, -.48); g.lineTo(.52, -.64); g.lineTo(.52, .34); }, PINK, .17); line(g, g => { g.moveTo(-.28, -.44); g.lineTo(.52, -.6); }, PINK, .24, .1); solid(g, g => g.ellipse(-.46, .52, .25, .19, -.35, 0, TAU), PINK); solid(g, g => g.ellipse(.34, .36, .25, .19, -.35, 0, TAU), PINK); }),
  heart: paint(g => { solid(g, heartPath, PINK); blob(g, -.42, -.3, .13, .19, 'rgba(255,255,255,.75)', .6); }),
  spark: paint(g => solid(g, g => { const k = .17; g.moveTo(0, -.82); g.quadraticCurveTo(k, -k, .62, 0); g.quadraticCurveTo(k, k, 0, .82); g.quadraticCurveTo(-k, k, -.62, 0); g.quadraticCurveTo(-k, -k, 0, -.82); g.closePath(); }, '#ffe469', .15)),
  star: paint(g => solid(g, starPath(5, .4, .8), '#ffde4a')),
  zed: paint(g => line(g, g => { g.moveTo(-.46, -.5); g.lineTo(.46, -.5); g.lineTo(-.46, .5); g.lineTo(.46, .5); }, '#a98bf0', .22, .2)),
  vein: paint(g => { for (const [x, y] of [[1, 1], [1, -1], [-1, 1], [-1, -1]]) line(g, g => { g.moveTo(x * .16, y * .74); g.quadraticCurveTo(x * .17, y * .17, x * .74, y * .16); }, RED, .17, .17); for (const [x, y] of [[1, 1], [1, -1], [-1, 1], [-1, -1]]) plain(g, g => { g.moveTo(x * .16, y * .74); g.quadraticCurveTo(x * .17, y * .17, x * .74, y * .16); }, RED, .17); }),
  steam: paint(g => solid(g, g => { g.arc(-.26, .12, .36, Math.PI * .5, Math.PI * 1.4); g.arc(.04, -.18, .38, Math.PI * 1.1, Math.PI * 1.9); g.arc(.34, .14, .34, Math.PI * 1.5, Math.PI * .5); g.closePath(); }, WHITE, .15)),
  drop: paint(g => { solid(g, dropPath, SKY); blob(g, -.2, .3, .1, .19, 'rgba(255,255,255,.85)', .25); }),
  mess: paint(g => line(g, g => { for (let i = 0; i <= 90; i++) { const t = i / 90, a = t * TAU * 4.3, r = .2 + .38 * Math.abs(Math.sin(t * 7.1 + .5)); g[i ? 'lineTo' : 'moveTo'](Math.cos(a) * r * 1.25 + Math.sin(t * 9) * .1, Math.sin(a) * r * .95 + Math.cos(t * 12) * .08); } }, '#4a3f52', .085, .12, WHITE)),
  gloom: paint(g => [[-.6, .5], [-.2, .72], [.2, .56], [.6, .76]].forEach(([x, y]) => line(g, g => { g.moveTo(x, -.72); g.lineTo(x, y); }, '#7f86d8', .12, .13))),
};

/* 얼굴 이모지 */
const eye = (g, x, y = -.12, r = .1) => blob(g, x, y, r * .85, r * 1.25, INK);
const arc = (g, x, y, r, a, b, w = .085) => plain(g, g => g.arc(x, y, r, a, b), INK, w);
const brow = (g, s, y0, y1) => plain(g, g => { g.moveTo(s * .48, y0); g.lineTo(s * .17, y1); }, INK, .095);
const smile = g => arc(g, 0, .08, .34, .2 * Math.PI, .8 * Math.PI), frown = (g, r = .24, y = .56) => arc(g, 0, y, r, 1.18 * Math.PI, 1.82 * Math.PI);
const happyEyes = g => { arc(g, -.3, -.04, .15, 1.1 * Math.PI, 1.9 * Math.PI); arc(g, .3, -.04, .15, 1.1 * Math.PI, 1.9 * Math.PI); };
const open = (g, rx, ry, y = .34) => { blob(g, 0, y, rx, ry, INK); blob(g, 0, y + ry * .45, rx * .6, ry * .4, '#f2687a'); };
const grin = g => { g.beginPath(); g.moveTo(-.42, .12); g.quadraticCurveTo(0, .2, .42, .12); g.bezierCurveTo(.4, .72, -.4, .72, -.42, .12); g.closePath(); g.fillStyle = INK; g.fill(); blob(g, 0, .48, .2, .1, '#f2687a'); };
const blush = g => { blob(g, -.52, .14, .13, .08, 'rgba(255,110,90,.5)'); blob(g, .52, .14, .13, .08, 'rgba(255,110,90,.5)'); };
const face = (fn, skin = '#ffd544') => paint(g => { solid(g, circle(0, 0, .8), skin, .15); g.save(); g.beginPath(); g.arc(0, 0, .8, 0, TAU); g.clip(); g.beginPath(); g.arc(-.1, -.12, .84, 0, TAU); g.rect(1, -1, -2, 2); g.fillStyle = 'rgba(190,90,10,.2)'; g.fill('evenodd'); g.restore(); fn(g); });
const FACE = {
  surprise: face(g => { blob(g, -.28, -.14, .15, .19, WHITE); blob(g, .28, -.14, .15, .19, WHITE); eye(g, -.28, -.13, .075); eye(g, .28, -.13, .075); arc(g, -.28, -.36, .16, 1.2 * Math.PI, 1.8 * Math.PI, .07); arc(g, .28, -.36, .16, 1.2 * Math.PI, 1.8 * Math.PI, .07); open(g, .15, .21, .4); }),
  question: face(g => { eye(g, -.28); eye(g, .28); brow(g, -1, -.34, -.36); plain(g, g => { g.moveTo(.14, -.42); g.quadraticCurveTo(.3, -.56, .48, -.42); }, INK, .095); plain(g, g => { g.moveTo(-.14, .36); g.quadraticCurveTo(.06, .24, .22, .34); }, INK, .085); }),
  hum: face(g => { happyEyes(g); blush(g); blob(g, .06, .34, .1, .12, INK); }),
  love: face(g => { for (const s of [-1, 1]) { g.save(); g.translate(s * .3, -.1); g.scale(.3, .3); g.beginPath(); heartPath(g); g.fillStyle = '#ee3f5e'; g.fill(); g.restore(); } grin(g); }),
  joy: face(g => { happyEyes(g); blush(g); grin(g); }),
  sleepy: face(g => { arc(g, -.3, -.12, .14, .1 * Math.PI, .9 * Math.PI); arc(g, .3, -.12, .14, .1 * Math.PI, .9 * Math.PI); blob(g, 0, .34, .11, .09, INK); }),
  angry: face(g => { brow(g, -1, -.46, -.26); brow(g, 1, -.46, -.26); eye(g, -.28, -.08); eye(g, .28, -.08); g.beginPath(); g.roundRect(-.32, .24, .64, .26, .1); g.fillStyle = WHITE; g.fill(); g.strokeStyle = INK; g.lineWidth = .07; g.stroke(); plain(g, g => { for (const x of [-.11, .11]) { g.moveTo(x, .25); g.lineTo(x, .49); } }, INK, .045); }, '#f4604a'),
  cry: face(g => { brow(g, -1, -.3, -.44); brow(g, 1, -.3, -.44); arc(g, -.3, -.14, .14, .1 * Math.PI, .9 * Math.PI); arc(g, .3, -.14, .14, .1 * Math.PI, .9 * Math.PI); for (const s of [-1, 1]) { g.fillStyle = SKY; g.beginPath(); g.roundRect(s * .34 - .085, .02, .17, .68, .07); g.fill(); } open(g, .16, .13, .38); }),
  dizzy: face(g => { for (const s of [-1, 1]) plain(g, g => { for (let i = 0; i <= 40; i++) { const a = i / 40 * TAU * 2.1, r = .02 + i / 40 * .17; g[i ? 'lineTo' : 'moveTo'](s * .3 + Math.cos(a) * r, -.12 + Math.sin(a) * r); } }, INK, .055); plain(g, g => { for (let i = 0; i <= 20; i++) { const x = -.3 + i * .03; g[i ? 'lineTo' : 'moveTo'](x, .38 + Math.sin(i * .95) * .055); } }, INK, .08); }),
  sweat: face(g => { eye(g, -.28, -.14); eye(g, .28, -.14); brow(g, -1, -.34, -.42); brow(g, 1, -.34, -.42); g.beginPath(); g.roundRect(-.3, .2, .6, .2, .09); g.fillStyle = WHITE; g.fill(); g.strokeStyle = INK; g.lineWidth = .065; g.stroke(); }),
  grumble: face(g => { for (const s of [-1, 1]) { plain(g, g => { g.moveTo(s * .45, -.16); g.lineTo(s * .13, -.16); }, INK, .085); blob(g, s * .24, -.07, .075, .075, INK); } brow(g, -1, -.36, -.32); brow(g, 1, -.36, -.32); plain(g, g => { g.moveTo(-.18, .4); g.quadraticCurveTo(0, .24, .18, .4); }, INK, .085); blob(g, .5, .22, .14, .13, 'rgba(240,90,60,.45)'); blob(g, -.5, .22, .14, .13, 'rgba(240,90,60,.45)'); }, '#ffb63d'),
  fear: face(g => { blob(g, -.28, -.08, .17, .2, WHITE); blob(g, .28, -.08, .17, .2, WHITE); blob(g, -.28, -.08, .05, .06, INK); blob(g, .28, -.08, .05, .06, INK); plain(g, g => { for (let i = 0; i <= 6; i++) g[i ? 'lineTo' : 'moveTo'](-.3 + i * .1, i % 2 ? .3 : .42); }, INK, .08); }, '#a9c8f2'),
};

/* ---------- 움직임: [그림, x, y, 크기, 기울기, 투명도] (m, 머리 위 기준점이 0) ---------- */
const loop = (t, d) => ((t % d) + d) % d / d, wave = (t, f, a = 1) => Math.sin(t * f) * a;
// 솟아올라 사라지는 조각: 주기 d 안에서 커졌다 흐려진다
const drift = (t, d, at = 0) => { const u = t - d * at, k = loop(u, d); return { k, a: u < 0 ? 0 : smooth(0, .12, k) * (1 - smooth(.7, 1, k)) }; };
const tears = (t, spread = .3, size = .26) => [-1, 1].flatMap(s => [0, .5].map(o => { const k = loop(t + o * .8 + (s > 0 ? .2 : 0), .8); return [A.drop, s * (spread + k * .34), .1 + .3 * Math.sin(k * Math.PI) - k * .42, size * (1 - k * .35), s * -.5 * k, smooth(0, .1, k) * (1 - smooth(.8, 1, k))]; }));
const puffsOut = t => [-1, 1].map(s => { const k = loop(t + (s > 0 ? .18 : 0), .62); return [A.steam, s * (.42 + k * .42), .12 + k * .3, .2 + k * .24, s * k * .5, 1 - smooth(.55, 1, k)]; });
const beat = (t, f, sharp = 6) => Math.exp(-loop(t, f) * sharp);

const SYMBOL = {
  surprise: t => [[A.bang, 0, .12, .95, wave(t, 34, .13) * clamp(1 - t / .5), 1]],
  question: t => [[A.question, 0, .1 + Math.abs(wave(t, 4)) * .05, .82, wave(t, 3.4, .22), 1]],
  hum: t => [0, .5].map((o, i) => { const { k, a } = drift(t, 1.5, o); return [i ? A.notes : A.note, (i ? .3 : -.3) + Math.sin(k * 7 + i) * .12, -.15 + k * .75, .6, Math.sin(k * 9) * .28, a]; }),
  love: t => [[A.heart, 0, .05, .68 + beat(t, .7) * .16, 0, 1], ...[0, .5].map((o, i) => { const { k, a } = drift(t, 1.3, o); return [A.heart, (i ? .5 : -.5) + Math.sin(k * 6) * .06, .05 + k * .55, .26, (i ? -.3 : .3), a]; })],
  joy: t => [[0, .18, .56, 0], [-.46, -.06, .36, .33], [.46, .02, .42, .66]].map(([x, y, s, o]) => { const k = loop(t + o, 1); return [A.spark, x, y, s * (.55 + .45 * Math.sin(k * Math.PI) ** .6), wave(k, 6, .12), 1]; }),
  sleepy: t => [0, .34, .67].map(o => { const { k, a } = drift(t, 2.1, o); return [A.zed, -.2 + k * .62 + Math.sin(k * 8) * .05, -.2 + k * .82, .24 + k * .34, -.15 + Math.sin(k * 5) * .15, a]; }),
  dizzy: t => [0, 1, 2, 3].map(i => { const a = t * 5 + i * TAU / 4, d = Math.sin(a); return [A.star, Math.cos(a) * .5, -.12 - d * .13, .36 - d * .07, wave(t + i, 3, .4), 1, d]; }),
  grumble: t => [[A.mess, 0, .1, .82 + wave(t, 9, .04), Math.floor(t * 8) * 1.9, 1]],
  fear: t => [[A.gloom, wave(t, 46, .025), .02, .86, 0, 1], [A.drop, .56, .04 - loop(t, .9) * .2, .28, -.2, 1 - smooth(.7, 1, loop(t, .9))]],
};
const solo = (id, y = t => 0, r = t => 0, s = t => .86) => t => [FACE[id], 0, .14 + y(t), s(t), r(t), 1];
const small = (list, k = .62, dx = 0, dy = .12) => list.map(([m, x, y, s, r, a]) => [m, x * 1.15 + dx, y + dy, s * k, r, a]);
const FACED = {
  surprise: t => [solo('surprise', t => Math.exp(-t * 5) * .25, t => wave(t, 34, .1) * clamp(1 - t / .5))(t)],
  question: t => [solo('question', undefined, t => wave(t, 3.4, .2))(t), [A.question, .58, .42, .38, .2, 1]],
  hum: t => [solo('hum', t => Math.abs(wave(t, 5)) * .05, t => wave(t, 5, .16))(t), ...small(SYMBOL.hum(t), .6, .5, .1).filter((s, i) => i === 1), ...small(SYMBOL.hum(t), .6, -.4, .1).slice(0, 1)],
  love: t => [solo('love', undefined, undefined, t => .86 + beat(t, .7) * .1)(t), ...small(SYMBOL.love(t).slice(1), 1.05)],
  joy: t => [solo('joy', t => Math.abs(wave(t, 7)) * .12)(t), ...SYMBOL.joy(t).slice(1).map(([m, x, y, s, r, a]) => [m, x * 1.3, y + .4, s * .75, r, a])],
  sleepy: t => [solo('sleepy', t => wave(t, 2.2, .03), t => .12 + wave(t, 2.2, .05))(t), ...small(SYMBOL.sleepy(t), .72, .4, .25)],
  angry: t => [solo('angry', undefined, t => wave(t, 40, .05), t => .88 + beat(t, .42) * .12)(t), [A.vein, .4, .5, .34 + beat(t, .42) * .1, 0, 1], ...puffsOut(t).map(s => (s[1] *= 1.1, s))],
  cry: t => [solo('cry', t => wave(t, 13, .02), undefined)(t), ...tears(t, .4, .24)],
  dizzy: t => [solo('dizzy', undefined, t => wave(t, 4, .25))(t), ...SYMBOL.dizzy(t).map(([m, x, y, s, r, a, d]) => [m, x * 1.1, y + .62, s * .68, r, a, d])],
  sweat: t => [solo('sweat', undefined, t => wave(t, 24, .04))(t), [A.drop, .46, .42 - loop(t, 1.1) * .28, .28, -.15, 1 - smooth(.75, 1, loop(t, 1.1))]],
  grumble: t => [solo('grumble', undefined, t => wave(t, 6, .06))(t), [A.mess, .5, .52, .42, Math.floor(t * 8) * 1.9, 1]],
  fear: t => [[FACE.fear, wave(t, 50, .035), .14, .86, 0, 1], [A.drop, .5, .34 - loop(t, .9) * .2, .24, -.2, 1 - smooth(.7, 1, loop(t, .9))]],
};

export const EMOTES = [
  { id: 'hum', name: '콧노래', group: '평소' }, { id: 'joy', name: '기분 좋음', group: '평소' }, { id: 'love', name: '설렘', group: '평소' }, 
  { id: 'question', name: '궁금', group: '평소' }, { id: 'sleepy', name: '졸림', group: '평소' },
  { id: 'angry', name: '화남 (추격)', group: '맞거나 치였을 때' }, { id: 'cry', name: '슬픔', group: '맞거나 치였을 때' }, 
  { id: 'grumble', name: '투덜', group: '맞거나 치였을 때' }, { id: 'sweat', name: '당황', group: '맞거나 치였을 때' }, { id: 'dizzy', name: '어질어질', group: '맞거나 치였을 때' },
  { id: 'surprise', name: '깜짝', group: '옆에서 봤을 때' }, { id: 'fear', name: '겁먹음', group: '옆에서 봤을 때' }, 
];
/* 지금 보일 스프라이트. 튀어나오고(0.16초) 들어간다(0.12초). */
export function sprites(id, style, age, life) {
  if (age < 0 || age >= life) return [];
  const e = pop(age / .16) * clamp((life - age) / .12);
  return (style !== 'face' && SYMBOL[id] || FACED[id])(age).filter(s => s[5] > .01 && s[3] > .01).sort((a, b) => (b[6] ?? -9) - (a[6] ?? -9)).map(([m, x, y, s, r, a]) => ({ m, x: x * e, y: y * e, s: s * e, r, a }));
}
/* 목록의 작은 그림 */
export function thumb(g, size, id, style, t) {
  g.clearRect(0, 0, size, size); const u = size / 1.75;
  for (const q of sprites(id, style, t, 99)) { g.save(); g.globalAlpha = q.a; g.translate(size / 2 + q.x * u, size * .6 - q.y * u); g.rotate(-q.r); g.drawImage(q.m.image, -q.s * u / 2, -q.s * u / 2, q.s * u, q.s * u); g.restore(); }
}

/* 장면에서 머리 위에 그리는 쪽. 멀리 있는 NPC 는 조금 크게 그려 게임 카메라에서도 읽힌다. */
const GEO = new THREE.PlaneGeometry(1, 1), Z = V(0, 0, 1);
export function board(c) {
  const pool = []; let n = 0;
  const mesh = () => { let m = pool[n]; if (!m) { m = new THREE.Mesh(GEO, new THREE.MeshBasicMaterial({ map: A.drop, transparent: true, depthWrite: false, side: THREE.DoubleSide })); c.group.add(m); pool.push(m); } n++; m.visible = true; m.renderOrder = 10 + n; return m; };
  return {
    begin() { n = 0; },
    draw(p, id, style, age, life, size = 1) {
      const cam = c.camera, k = size * clamp(cam.position.distanceTo(p) / 9, 1, 1.55), right = V(1, 0, 0).applyQuaternion(cam.quaternion), up = V(0, 1, 0).applyQuaternion(cam.quaternion), front = V(0, 0, 1).applyQuaternion(cam.quaternion);
      sprites(id, style, age, life).forEach((q, i) => {
const m = mesh(); m.material.map = q.m; m.material.opacity = q.a;
        m.position.copy(p).addScaledVector(right, q.x * k).addScaledVector(up, (q.y + .32) * k).addScaledVector(front, .002 * i);
        m.quaternion.copy(cam.quaternion).multiply(new THREE.Quaternion().setFromAxisAngle(Z, q.r)); m.scale.setScalar(q.s * k);
      });
    },
    // 월드의 한 점에 놓는 조각(눈물·땀·핏대). push 만큼 카메라 쪽으로 띄우고, 멀면 조금 크게 그린다
    put(p, map, size, rot = 0, alpha = 1, push = 0) {
      if (size < .004 || alpha < .02) return; const cam = c.camera, to = cam.position.clone().sub(p), m = mesh(); m.material.map = map; m.material.opacity = alpha;
      m.position.copy(p).addScaledVector(to.normalize(), push); m.quaternion.copy(cam.quaternion).multiply(new THREE.Quaternion().setFromAxisAngle(Z, rot)); m.scale.setScalar(size * this.far(p));
    },
    far(p) { return clamp(c.camera.position.distanceTo(p) / 4.5, 1, 2.2); },
    trail(v) { const q = c.camera.quaternion; return Math.atan2(v.dot(V(1, 0, 0).applyQuaternion(q)), -v.dot(V(0, 1, 0).applyQuaternion(q))); },
    end() { for (let i = n; i < pool.length; i++) pool[i].visible = false; },
  };
}
