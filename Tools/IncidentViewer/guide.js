// 새 게임 가이드 시안. 단계와 순서는 게임의 FirstRunGuide / DeliveryTutorial 그대로이고 보이는 모양만 바꿔 본다.
import { THREE, V, Actor, loadModels, PIVOT } from './core.js';
import { loadMap } from './start-map.js';
const $ = s => document.querySelector(s), INK = '#263531', PAPER = '#fffbed', ART = '/Assets/_Game/Art/UI/';
const ico = (n, s) => `<span class="ico" style="--i:url(${ART}DeliveryIcons/${n}.png);width:${s}px;height:${s}px"></span>`;
const MOUSE = '<svg class="mouse" viewBox="0 0 29 40" stroke="#263531" stroke-width="2.8"><rect x="1.5" y="1.5" width="26" height="37" rx="13" fill="#fff"/><path class="l" d="M14.5 1.5V17H1.5V14.5A13 13 0 0 1 14.5 1.5Z"/><path d="M14.5 2V17M1.5 17h26" fill="none"/></svg>';
const rich = s => s.replace(/\[(.+?)\]/g, (_, k) => k === '왼클릭' ? MOUSE + k : `<span class="cap">${k}</span>`);

// at: 가리키는 곳. go: 이 단계를 끝내는 입력. n: 여섯 할 일 중 몇 번째. old: 지금 게임의 문구(제목, 설명, 키)
const STEPS = [
  { id: 'Paper', name: '첫 종이', go: 'start' },
  { id: 'Tab', name: '콜 보기', n: 0, go: 'Tab', t: '[Tab]을 눌러 콜을 보세요', b: '가게에서 들어온 배달 콜이 폰에 떠요.', at: 'rider', old: ['Tab을 눌러 콜을 보세요', '가게에서 들어온 배달 콜이 폰에 떠요.', 'Tab'] },
  { id: 'Call', name: '콜 고르기', n: 0, go: 'call', phone: 'call', t: '마음에 드는 콜을 받으세요', b: '콜을 받아야 출발할 수 있어요.', at: 'calls', old: ['콜을 골라 받으세요', '마음에 드는 콜을 눌러 받아요. 콜을 받아야 출발할 수 있어요.'] },
  { id: 'Clock', name: '하루 시간', n: 1, go: 'page', t: '하루는 5분이에요', b: '집을 나서면 줄어들기 시작해요.', at: 'clock', old: ['하루는 5분이에요', '표시한 칸이 오늘 남은 시간이에요. 집을 나서면 줄어들기 시작해요.'] },
  { id: 'Route', name: '길잡이', n: 2, go: 'page', t: '갈 곳은 여기에 나와요', b: '방향과 거리, 남은 제한 시간을 알려 줘요.', at: 'route', old: ['위쪽 띠는 배달 길잡이예요', '갈 곳의 방향·거리와 배달 제한 시간을 보여 줘요.'] },
  { id: 'Keys', name: '조작 키', n: 3, go: 'page', t: '조작 키', keys: true, old: ['조작 키'] },
  { id: 'Map', name: '지도 열기', n: 4, go: 'm', t: '[M]을 눌러 지도를 보세요', b: '길을 모르겠으면 언제든 열 수 있어요.', at: 'rider', old: ['M을 눌러 지도를 보세요', '길을 모르겠으면 언제든 M으로 열어요.', 'M'] },
  { id: 'MapOpen', name: '지도 닫기', n: 4, go: 'm', phone: 'map', t: '가게와 손님 위치를 찾아보세요', b: '다 봤으면 [M]으로 닫아요.', at: 'map', old: ['지도에서 가게와 손님을 찾아요', '다 봤으면 M을 눌러 닫으세요.', 'M'] },
  { id: 'Go', name: '이동 중', n: 5, go: 'page', band: '가게로 가서 음식을 받으세요' },
  { id: 'Deliver', name: '첫 전달', n: 5, go: 'click', t: '[왼클릭]으로 때려 배달하세요', b: '[F] 키로도 때릴 수 있어요.', at: 'guest', old: ['왼클릭으로 때려 배달하세요', 'F 키로도 때릴 수 있어요.', '클릭'] },
  { id: 'Done', name: '완료', n: 6, go: 'page', band: '배달 완료! 이제 혼자서도 할 수 있어요' },
  { id: 'Drop', name: '폰 떨굼', go: 'page', t: '폰을 떨어뜨렸어요!', b: '떨어진 곳에 가서 주우세요.\n못 주우면 [Esc]에서 긴급 탈출을 눌러요.', at: 'rider', old: ['폰을 떨어뜨렸어요!', '떨어진 곳에 가서 주우세요.\n못 주우면 Esc → 긴급 탈출'] },
];
const JOBS = ['콜 받기', '하루 시간 보기', '길잡이 보기', '조작 키 보기', '지도 보기', '첫 배달 하기'];
const KEYS = [['WASD', '이동'], ['마우스', '시점'], ['Space', '점프'], ['F / 클릭', '주먹 · 전달'], ['Tab', '콜 · 주문'], ['M', '지도'], ['E', '탈것'], ['Esc', '일시정지 · 긴급 탈출']];
const keyCell = k => k === '마우스' ? MOUSE.replace('class="l"', 'style="fill:#fff"') : k === 'F / 클릭' ? `<span class="cap" style="margin-right:10px">F</span>${MOUSE}` : `<span class="cap">${k}</span>`;
const keyGrid = () => `<div class="keys">${KEYS.map(([k, v]) => `<div><span>${keyCell(k)}</span><span>${v}</span></div>`).join('')}</div>`;
let ver = 'one', step = 0, world = {};
const BOX = { clock: [24, 22, 176, 64, 16], route: [680, 16, 560, 68, 18], calls: [1370, 454, 440, 372, 22], note: [1010, 316, 292, 92, 20] };

/* ---------- 게임 화면(HUD, 폰) ---------- */
function game(s) {
  if (s.id === 'Paper') return '';
  let h = ''; const order = s.id !== 'Tab';
  if (!s.phone) {
    h += `<div class="hud" style="left:24px;top:22px;width:176px;height:64px;border-radius:16px;font-size:20px"><span class="abs" style="left:11px;top:7px">${ico('Sun', 26)}</span><span class="abs" style="left:47px;top:6px">1일차</span><span class="abs" style="left:13px;right:13px;bottom:9px;height:6px;border-radius:3px;background:var(--yellow)"></span></div>`;
    if (order) { const give = s.id === 'Deliver'; h += `<div class="hud" style="left:680px;top:16px;width:560px;height:68px;border-radius:18px;font-size:21px"><span class="abs" style="left:8px;top:8px;width:46px;height:46px;border-radius:23px;background:var(--mint);border:2px solid;display:grid;place-items:center">${ico('Navigation', 24)}</span><span class="abs" style="left:68px">${give ? '손님에게 전달' : '가게에서 음식 받기'}</span><span class="abs" style="right:172px;width:74px;text-align:center;background:#f8e6bc;border-radius:18px;line-height:36px">${give ? '2m' : '84m'}</span><span class="abs" style="right:9px;width:140px;height:44px;border-radius:22px;background:var(--soft);display:flex;align-items:center;justify-content:center;gap:9px">${ico('Timer', 20)}1:42</span></div>`; }
    if (s.id === 'Tab' && ver === 'now') { const [x, y, w, t, r] = BOX.note; h += `<div class="hud" style="left:${x}px;top:${y}px;width:${w}px;height:${t}px;border-radius:${r}px;flex-direction:column;align-items:flex-start;justify-content:center;padding:0 20px;font-size:21px;gap:5px">새 콜을 받을 수 있어요<span style="font:18px Noto">Tab 을 눌러 콜 확인</span></div>`; }
  }
  if (s.phone === 'call') h += `<div class="phone" style="left:1345px;top:40px;width:490px;height:1000px"><div><span class="abs" style="left:24px;top:18px;font-size:26px">들어온 콜 2건</span><span class="map" style="left:18px;right:18px;top:66px;height:310px;border:3px solid;border-radius:20px"></span>${[['국밥', '3,700원', '가게 3 → 정문 앞', 148], ['떡볶이', '4,200원', '가게 1 → 원룸촌', 212]].map(([f, p, r, d], i) => `<div class="call" style="left:5px;right:5px;top:${394 + i * 190}px;height:178px">${f}<span style="float:right;font-size:27px">${p}</span><small>${r}</small><small>거리 ${d}m</small><button data-call>콜 받기</button></div>`).join('')}</div></div>`;
  if (s.phone === 'map') h += `<div class="phone" style="left:200px;top:70px;width:1520px;height:800px"><div><span class="map" style="inset:0"></span>${[['Navigation', 46, 56, '#76b3ee'], ['Store', 31, 69, '#d9e8cd'], ['Flag', 58, 33, '#78dfc8']].map(([n, x, y, c]) => `<span class="abs" style="left:${x}%;top:${y}%;width:54px;height:54px;border:3px solid;border-radius:15px;background:${c};display:grid;place-items:center">${ico(n, 30)}</span>`).join('')}</div></div>`;
  return h;
}

/* ---------- 강조: 나머지를 어둡게 하고 둥근 구멍을 낸다 ---------- */
const target = s => s.at === 'guest' ? [...world.guest, 26] : BOX[s.at];
function shade(s, dark) {
  const b = target(s), P = 10; if (!b) return dark && (s.keys || s.id === 'Drop') ? `<div class="abs" style="inset:0;background:rgba(26,38,36,${dark * .8})"></div>` : '';
  const [x, y, w, h, r0] = b, l = x - P, t = y - P, W = w + 2 * P, H = h + 2 * P, r = r0 + P;
  return `<svg class="abs" width="1920" height="1080" style="left:0;top:0"><path fill="rgba(26,38,36,${dark})" fill-rule="evenodd" d="M0 0H1920V1080H0ZM${l + r} ${t}h${W - 2 * r}a${r} ${r} 0 0 1 ${r} ${r}v${H - 2 * r}a${r} ${r} 0 0 1 ${-r} ${r}h${2 * r - W}a${r} ${r} 0 0 1 ${-r} ${-r}v${2 * r - H}a${r} ${r} 0 0 1 ${r} ${-r}Z"/></svg><div class="ring" style="left:${l}px;top:${t}px;width:${W}px;height:${H}px;border-radius:${r}px;--gx:${1 + 34 / W};--gy:${1 + 34 / H}"></div>`;
}

/* ---------- 지금 게임 ---------- */
function torn(w, h, edge = 2, tooth = 10) {
  const n = Math.round((w - 2 * edge) / 15.7), s = (w - 2 * edge) / n, b = edge + tooth; let d = `M${edge} ${b}`;
  for (let i = 0; i < n; i++) d += `L${edge + (i + .5) * s} ${edge}L${edge + (i + 1) * s} ${b}`;
  for (let i = n; i > 0; i--) d += `L${edge + i * s} ${h - b}L${edge + (i - .5) * s} ${h - edge}`;
  return d + `L${edge} ${h - b}Z`;
}
const sheet = (w, h, shadow = true) => `<svg width="${w}" height="${h}" stroke-linejoin="round">${shadow ? `<path d="${torn(w, h)}" transform="translate(7 9)" fill="${INK}" opacity=".22"/>` : ''}<path d="${torn(w, h)}" fill="${PAPER}" stroke="${INK}" stroke-width="2.5"/></svg>`;
const DIM = '<div class="abs" style="inset:0;background:rgba(26,38,36,.55)"></div>';
const UP = '<svg viewBox="0 0 28 28" width="46" fill="none" stroke="#263531" stroke-width="3.6" stroke-linecap="round" stroke-linejoin="round"><path d="M14 24V4M6 12l8-8 8 8"/></svg>';
function nowPaper() {
  const row = (y, i, t, b) => `<div class="badge" style="left:127px;top:${y + 13}px;width:80px;height:80px">${i}</div><span class="t" style="left:290px;top:${y - 2}px;font-size:28px">${t}</span><span class="b" style="left:290px;top:${y + 52}px;font-size:22px">${b}</span>`;
  return `${DIM}<div class="abs old" style="left:320px;top:180px;width:1280px;height:720px">${sheet(1280, 720, false)}<span class="t" style="left:0;right:0;top:60px;text-align:center;font-size:46px">오늘도 배달 가이드!</span><i class="abs" style="left:102px;right:102px;top:144px;height:4px;background:var(--mint)"></i>
    ${row(158, ico('Package', 44), '배달은 빠르게!', 'Tab으로 콜을 받고, 가게에서 음식을 받은 뒤 손님에게 전달하세요.')}${row(280, ico('Alert', 44), '돌발 상황은 조심!', '배달 도중 예측할 수 없는 일이 생겨요. 위험을 피하고 배달을 이어가세요.')}${row(403, UP, '벌어서 업그레이드!', '배달로 번 별점은 장비에, 수익은 빚을 갚는 데 사용하세요.')}
    <span class="abs" style="left:102px;right:102px;top:522px;height:72px;border-radius:16px;background:#def7ef;display:grid;place-items:center;font:22px Han">하루의 시간은 한정되어 있어요. 배달을 끝내고 빚에서 탈출하세요!</span><button data-start class="start" style="position:absolute;left:102px;top:614px;width:1076px;height:66px;margin:0;justify-content:center;border-radius:16px;box-shadow:0 4px 0 var(--ink)">배달 시작!</button></div>`;
}
function nowView(s) {
  if (s.id === 'Paper') return nowPaper();
  if (s.band) return `<div class="abs old" style="left:550px;top:122px;width:820px;height:70px">${sheet(820, 70, false)}<span class="t" style="left:0;right:0;top:8px;text-align:center;font-size:28px">${s.band}</span></div>`;
  const [t, b, k] = s.old, page = s.go === 'page', body = s.keys ? 232 : b.split('\n').length * 38, h = 114 + body + (page ? 40 : 0), box = s.id === 'Tab' ? BOX.note : ['clock', 'route', 'guest'].includes(s.at) ? target(s) : null;
  const top = 1080 - (s.at === 'map' ? 28 : 190) - h, left = s.id === 'Call' ? 1345 - 32 - 900 : 510, x = k ? 206 : 36; let o = '';
  if (box) { const [X, Y, W, H] = box, p = 12; o = `<div class="abs" style="left:${X - p}px;top:${Y - p}px;width:${W + 2 * p}px;height:${H + 2 * p}px;box-shadow:0 0 0 3000px rgba(26,38,36,.55)"></div><div class="edge" style="left:${X - p - 9}px;top:${Y - p - 9}px;width:${W + 2 * p + 18}px;height:${H + 2 * p + 18}px"></div>`; }
  else if (page) o = '<div class="abs" style="inset:0;background:rgba(26,38,36,.35)"></div>';
  const grid = s.keys ? KEYS.map(([a, v], i) => `<span class="k" style="left:${36 + i % 2 * 419}px;top:${94 + (i >> 1) * 58}px;width:138px;height:44px;font-size:22px;border-radius:14px">${a}</span><span class="b" style="left:${188 + i % 2 * 419}px;top:${97 + (i >> 1) * 58}px;font-size:25px">${v}</span>`).join('') : '';
  return `${o}<div class="abs old" style="left:${left}px;top:${top}px;width:900px;height:${h}px">${sheet(900, h, false)}${k ? `<span class="k" style="left:32px;top:${(h - Math.min(96, h - 52)) / 2}px;width:150px;height:${Math.min(96, h - 52)}px">${k}</span>` : ''}<span class="t" style="left:${x}px;top:26px">${t}</span>${grid}${b ? `<span class="b" style="left:${x}px;top:88px">${b}</span>` : ''}${page ? `<span class="b" style="right:26px;top:${h - 62}px;font:20px/30px Han;color:var(--mut)">Space / 클릭으로 ${s.id === 'Drop' ? '닫기' : '넘기기'}</span>` : ''}</div>`;
}

/* ---------- 제안 ---------- */
const dots = n => n == null ? '<span></span>' : `<span class="dots">${JOBS.map((_, i) => `<i class="${i < n ? 'past' : i === n ? 'cur' : ''}"></i>`).join('')}</span>`;
const nextKey = s => s.go === 'page' ? `<button class="next">${rich('[Space]')}${s.id === 'Drop' ? '닫기' : '다음'}</button>` : '';
const GO = '<svg viewBox="0 0 28 28"><path d="M4 14h19M15 6l8 8-8 8"/></svg>', TICK = '<svg viewBox="0 0 20 20"><path d="M3.5 10.5l4.5 4.5 8.5-10"/></svg>';
function first() {
  const it = (i, t, b) => `<div class="it">${i}<div><b>${t}</b><p>${b}</p></div></div>`, line = '<div class="dashed"></div>';
  return `${DIM}<div class="slip first" data-sheet><div class="in"><h1>오늘도 배달 가이드!</h1>${line}${it(ico('Package', 44), '배달은 빠르게!', '콜을 받고 가게 음식을 손님에게 전달하세요.')}${line}${it(ico('Alert', 44), '돌발 상황은 조심!', '배달 도중 예측할 수 없는 일이 생겨요.')}${line}${it(UP, '벌어서 업그레이드!', '별점은 장비에, 수익은 빚 갚는 데 쓰세요.')}${line}<button class="start" data-start>배달 시작!${GO}</button></div></div>`;
}
// 꼬리: side 는 말풍선의 어느 변에서 나가는지
const TAIL = { top: 'left:X;top:-22px', right: 'top:X;right:-28px;transform:rotate(90deg)', left: 'top:X;left:-28px;transform:rotate(-90deg)' };
const tail = (side, at) => `<svg width="34" height="22" style="${TAIL[side].replace('X', at)}"><path d="M0 22L17 2 34 22V26H0Z" fill="${PAPER}"/><path d="M0 22L17 2 34 22" fill="none" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/></svg>`;
function bubble(s) {
  const [gx, gy, gw, gh] = world.guest, [hx, hy] = world.head;
  // 왼쪽, 위, 꼬리 변, 꼬리 자리, 기준점 옮김
  const put = {
    clock: [24, 126, 'top', '72px', 'none'], route: [960, 124, 'top', 'calc(50% - 17px)', 'translateX(-50%)'], calls: [1316, 640, 'right', 'calc(50% - 11px)', 'translate(-100%,-50%)'],
    rider: [hx + 84, hy + 14, 'left', 'calc(50% - 11px)', 'translateY(-50%)'], map: [960, 894, '', '', 'translateX(-50%)'], guest: [gx + gw + 44, gy + gh * .36, 'left', 'calc(50% - 11px)', 'translateY(-50%)'],
  }[s.at] || [960, 520, '', '', 'translate(-50%,-50%)'];
  const foot = s.n == null && s.go !== 'page' ? '' : `<div class="foot">${dots(s.n)}${nextKey(s)}</div>`;
  return `<div class="abs" style="left:${put[0]}px;top:${put[1]}px;transform:${put[4]}"><div class="bubble ${s.go === 'page' ? '' : 'act'}">${put[2] ? tail(put[2], put[3]) : ''}<h2>${rich(s.t)}</h2>${s.b ? `<p>${rich(s.b)}</p>` : ''}${s.keys ? keyGrid() : ''}${foot}</div></div>`;
}
const tag = s => `<div class="tag">${s.id === 'Done' ? `<span style="color:#158a72;display:flex">${ico('Check', 24)}</span>` : tail('top', 'calc(50% - 17px)')}${s.band}</div>`;
const one = s => s.id === 'Paper' ? first() : s.band ? tag(s) : bubble(s);
const two = s => s.id === 'Paper' ? first() : `<div class="strip ${s.go === 'page' ? '' : 'act'}"><div><h2>${rich(s.t || s.band)}</h2>${s.b ? `<p>${rich(s.b)}</p>` : ''}${s.keys ? keyGrid() : ''}</div><div class="end">${s.n == null ? '' : dots(s.n)}${s.band ? '' : nextKey(s)}</div></div>`;
function three(s) {
  if (s.id === 'Paper') return first();
  const more = `<div class="more ${s.go === 'page' ? '' : 'act'}">${s.keys ? keyGrid() : `<b>${rich(s.t || s.band)}</b>${s.b ? `<p>${rich(s.b)}</p>` : ''}`}${s.band ? '' : nextKey(s)}</div>`;
  if (s.n == null || s.phone === 'map') return `<div class="slip todo small" data-sheet><div class="in"><div class="job" style="display:block;padding:0">${more}</div></div></div>`;
  return `<div class="slip todo" data-sheet><div class="in"><h1>첫 배달 따라하기<small>${s.n} / 6</small></h1><div class="dashed" style="margin-bottom:8px"></div>${JOBS.map((j, i) => `<div class="job ${i < s.n ? 'done' : i === s.n ? 'cur' : 'wait'}"><i>${i < s.n ? TICK : ''}</i><div>${j}${i === s.n ? more : ''}</div></div>`).join('')}${s.id === 'Done' ? '<div class="dashed" style="margin:8px 0 14px"></div><b style="font:400 23px Han">이제 혼자서도 할 수 있어요!</b>' : ''}</div></div>`;
}

/* ---------- 그리기와 진행 ---------- */
const VIEWS = { now: nowView, one, two, three }, DARK = { one: .45, two: 0, three: .34 };
function draw() {
  const s = STEPS[step]; $('#game').innerHTML = game(s);
  guest.o.visible = s.id === 'Deliver'; shoot();
  $('#shade').innerHTML = ver === 'now' || s.id === 'Paper' || s.band ? '' : shade(s, DARK[ver]); $('#guide').innerHTML = VIEWS[ver](s);
  document.querySelectorAll('[data-sheet]').forEach(e => e.insertAdjacentHTML('afterbegin', sheet(e.offsetWidth, e.offsetHeight)));
  document.querySelectorAll('#ver button').forEach(b => b.setAttribute('aria-pressed', b.dataset.v === ver));
  document.querySelectorAll('#steps button').forEach((b, i) => b.setAttribute('aria-pressed', i === step));
}
const pass = how => { if (STEPS[step].go !== how) return false; step = (step + 1) % STEPS.length; draw(); return true; };
$('#steps').insertAdjacentHTML('beforeend', STEPS.map((s, i) => `<button data-i="${i}">${s.name}</button>`).join(''));
$('#bar').onclick = e => { const b = e.target.closest('button'); if (!b) return; if (b.dataset.v) ver = b.dataset.v; else step = +b.dataset.i; if (e.detail) b.blur(); draw(); };
$('#screen').onclick = e => { if (e.target.closest('[data-start]')) pass('start'); else if (e.target.closest('[data-call]')) pass('call'); else pass('page') || pass('click'); };
addEventListener('keydown', e => {
  if (document.activeElement !== document.body || e.repeat) return;
  const how = e.key === 'Tab' ? ['Tab'] : e.code === 'KeyM' ? ['m'] : e.code === 'KeyF' ? ['click'] : e.code === 'Space' || e.key === 'Enter' ? ['page', 'start'] : [];
  if (how.some(pass)) e.preventDefault();
});

/* ---------- 뒤의 동네: 게임 맵과 게임 카메라(거리 7 m, 26도, 화각 58도) ---------- */
const renderer = new THREE.WebGLRenderer({ canvas: $('#c'), antialias: true, preserveDrawingBuffer: true }); renderer.setSize(1920, 1080, false); renderer.shadowMap.enabled = true; renderer.shadowMap.type = THREE.PCFSoftShadowMap;
const scene = new THREE.Scene(); scene.background = new THREE.Color(0x9ccbe8); scene.fog = new THREE.Fog(0xb9dcee, 60, 150); scene.add(new THREE.HemisphereLight(0xcfe3ff, 0xa79d8c, 1.75));
const sun = new THREE.DirectionalLight(0xffdcb4, 2.5); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048); sun.shadow.bias = -.0006; sun.shadow.normalBias = .03; Object.assign(sun.shadow.camera, { left: -30, right: 30, top: 30, bottom: -30, near: 1, far: 130 }); sun.position.set(36, 44, 10); scene.add(sun, sun.target);
const SPOT = V(7, 0, 0), PITCH = 26 * Math.PI / 180, camera = new THREE.PerspectiveCamera(58, 16 / 9, .1, 400); camera.position.set(SPOT.x, 1 + Math.sin(PITCH) * 7, -Math.cos(PITCH) * 7); camera.lookAt(SPOT.x, 1, 0); camera.updateMatrixWorld();
const shoot = () => renderer.render(scene, camera);
const pix = (x, y, z) => { const v = V(x, y, z).project(camera); return [(v.x + 1) * 960, (1 - v.y) * 540]; };
function around(a, tall, half) { let l = 1e9, t = 1e9, r = -1e9, b = -1e9; for (const y of [0, tall]) for (const x of [-half, half]) { const [px, py] = pix(a.p.x + x, y, a.p.z); l = Math.min(l, px); r = Math.max(r, px); t = Math.min(t, py); b = Math.max(b, py); } return [l, t, r - l, b - t]; }
const [map] = await Promise.all([loadMap(), loadModels(['Rider_Default', 'Npc3']), document.fonts.load('40px Han', '배달 가이드'), document.fonts.load('20px Noto', '콜')]);
const stage = { mixers: [], group: new THREE.Group() }; scene.add(map, stage.group); PIVOT.value.copy(SPOT);
const rider = new Actor(stage, 'Rider_Default', { clip: 'Idle_Rider' }), guest = new Actor(stage, 'Npc3', { clip: 'Idle_Npc3' });
rider.p.copy(SPOT); rider.face(V(0, 0, 1)); guest.p.set(SPOT.x - 1.35, 0, 1.5); guest.face(V(.8, 0, -1)); stage.mixers.forEach(m => m.update(.4));
world = { guest: around(guest, 1.9, .5), head: pix(SPOT.x, 1.7, 0) };
const fit = () => { const v = $('#view'), k = Math.min(v.clientWidth / 1920, v.clientHeight / 1080); Object.assign($('#screen').style, { transform: `scale(${k})`, left: (v.clientWidth - 1920 * k) / 2 + 'px', top: (v.clientHeight - 1080 * k) / 2 + 'px' }); };
new ResizeObserver(fit).observe($('#view')); fit(); draw();
window.S = { set(v, i) { ver = v; step = typeof i === 'number' ? i : STEPS.findIndex(s => s.id === i); draw(); }, world, step: () => STEPS[step].id, ready: true };
