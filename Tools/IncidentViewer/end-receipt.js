// 정산 영수증: 내용은 게임의 정산 화면(DeliveryDayHud)과 같은 항목이고, 생김새는 일시정지 영수증을 따른다.
import { THREE } from './core.js';

export const PAPER = { w: 760, h: 990 }; // 1080 높이 화면 기준
const INK = '#263531', SHEET = '#fffbed', MUTED = '#637169', MINT = '#78dfc8', YELLOW = '#ffda65', SCALE = 2, SIDE = 46;
export const DAY = {
  day: 3, cash: 41500, debt: 182000, living: 12000, stars: 23, active: '08:42',
  results: [['분식나라', '김하늘', 0, '01:12', 6200, 2], ['버거하우스', '이도윤', 0, '00:58', 5400, 2], ['명지반점', '박서연', 1, '02:21', 4300, 1], ['치킨마을', '최준호', 0, '01:07', 7100, 2], ['초밥한입', '정유나', 0, '01:33', 6800, 2], ['커피공방', '한지우', 0, '00:49', 4900, 2], ['떡볶이집', '오민재', 0, '01:18', 6100, 2]],
};
export const won = n => n.toLocaleString('ko-KR') + '원';
// 버튼 자리: [이름, 글, x, y, 너비, 높이, 글자 크기, 바탕]
export const BUTTONS = [
  ['prev', '이전', 250, 424, 72, 34, 16, SHEET], ['next', '다음', 438, 424, 72, 34, 16, SHEET],
  ['tree', '특성 트리 · 탈것', SIDE, 756, 326, 54, 20, SHEET], ['repay', '', 388, 756, 326, 54, 20, SHEET],
  ['nextday', '', SIDE, 826, 668, 66, 28, MINT], ['title', '저장하고 타이틀로', 220, 910, 320, 40, 18, SHEET],
];
export function label(name) {
  const b = BUTTONS.find(b => b[0] === name)[1]; if (b) return b;
  return name === 'repay' ? `빚 갚기 (${won(DAY.debt - DAY.cash)} 부족)` : `다음 날 (${DAY.day + 1}일차)`;
}

export class Receipt {
  constructor() {
    this.canvas = document.createElement('canvas'); this.canvas.width = PAPER.w * SCALE; this.canvas.height = PAPER.h * SCALE; this.page = 0;
    this.texture = new THREE.CanvasTexture(this.canvas); this.texture.anisotropy = 8; this.texture.colorSpace = THREE.NoColorSpace; this.draw();
  }
  get pages() { return Math.ceil(DAY.results.length / 5); }
  draw() {
    const g = this.canvas.getContext('2d'), { w, h } = PAPER; g.setTransform(SCALE, 0, 0, SCALE, 0, 0); g.clearRect(0, 0, w, h);
    // 위아래가 뜯긴 종이
    const n = Math.round((w - 8) / 16), step = (w - 8) / n; g.beginPath(); g.moveTo(4, 14);
    for (let i = 0; i < n; i++) { g.lineTo(4 + (i + .5) * step, 4); g.lineTo(4 + (i + 1) * step, 14); }
    for (let i = n; i > 0; i--) { g.lineTo(4 + i * step, h - 14); g.lineTo(4 + (i - .5) * step, h - 4); }
    g.lineTo(4, h - 14); g.closePath(); g.fillStyle = SHEET; g.fill(); g.lineWidth = 2.5; g.strokeStyle = INK; g.lineJoin = 'round'; g.stroke();
    const text = (s, x, y, size, { bold = 0, color = INK, align = 'left', max } = {}) => { g.font = bold ? `${size}px "Black Han Sans"` : `${size}px "Noto KR"`; g.fillStyle = color; g.textAlign = align; g.textBaseline = 'middle'; g.fillText(s, x, y, max); };
    const rule = y => { g.setLineDash([8, 5]); g.beginPath(); g.moveTo(SIDE, y); g.lineTo(w - SIDE, y); g.strokeStyle = 'rgba(38,53,49,.35)'; g.lineWidth = 2; g.stroke(); g.setLineDash([]); };
    const card = (x, y, cw, ch, fill) => { g.beginPath(); g.roundRect(x, y, cw, ch, 12); g.fillStyle = fill; g.fill(); g.strokeStyle = INK; g.lineWidth = 2.5; g.stroke(); };
    const R = DAY.results, late = R.filter(r => r[2]).length, income = R.reduce((a, r) => a + r[4], 0), got = R.reduce((a, r) => a + r[5], 0);
    text('오늘도 수고했어!', w / 2, 44, 19, { bold: 1, color: MUTED, align: 'center' }); text(`${DAY.day}일차 배달 정산`, w / 2, 84, 42, { bold: 1, align: 'center' });
    text(`총 ${R.length}건 · 정시 ${R.length - late}건 · 지각 ${late}건 · 활동 ${DAY.active}`, w / 2, 124, 18, { color: MUTED, align: 'center' }); rule(150);
    R.slice(this.page * 5, this.page * 5 + 5).forEach((r, i) => {
      const y = 178 + i * 50, k = this.page * 5 + i + 1;
      text(String(k).padStart(2, '0'), SIDE, y, 19, { bold: 1 }); text(`${r[0]} → ${r[1]}`, SIDE + 46, y - 10, 19);
      text(`#${String(k).padStart(3, '0')} · ${r[2] ? '지각' : '정시'} · 소요 ${r[3]} · 별 +${r[5]}`, SIDE + 46, y + 13, 14, { color: r[2] ? '#aa2828' : MUTED });
      text('+' + won(r[4]), w - SIDE, y, 24, { bold: 1, align: 'right' });
    });
    text(`${this.page + 1} / ${this.pages}`, w / 2, 441, 17, { align: 'center' }); rule(476);
    card(SIDE, 494, w - SIDE * 2, 82, YELLOW); text('오늘 번 돈', SIDE + 22, 536, 22); text('+' + won(income), w - SIDE - 22, 536, 46, { bold: 1, align: 'right' });
    [['생활비', '-' + won(DAY.living)], ['별', `${DAY.stars}개 (오늘 +${got})`], ['보유 현금', won(DAY.cash)], ['남은 빚', won(DAY.debt)]].forEach(([a, b], i) => { const y = 604 + i * 33; text(a, SIDE + 4, y, 20, { color: MUTED }); text(b, w - SIDE - 4, y, 20, { align: 'right' }); });
    rule(732);
    for (const [name, , x, y, bw, bh, size, fill] of BUTTONS) {
      card(x + 3, y + 4, bw, bh, INK); card(x, y, bw, bh, fill);
      g.globalAlpha = name === 'repay' ? .45 : 1; text(label(name), x + bw / 2, y + bh / 2 + 1, size, { bold: 1, align: 'center', max: bw - 16 }); g.globalAlpha = 1;
    }
    this.texture.needsUpdate = true;
  }
}

/* ---------- 종이 ---------- */
// 길이가 늘어나지 않게, 세로로 각도를 쌓아 휘는 종이. 높이 1, 가로 w/h. +Z 가 카메라 쪽.
const NX = 18, NY = 60, ASPECT = PAPER.w / PAPER.h;
export class Sheet {
  constructor(texture) {
    const g = this.geometry = new THREE.PlaneGeometry(ASPECT, 1, NX, NY);
    this.material = new THREE.ShaderMaterial({
      side: THREE.DoubleSide, transparent: true,
      uniforms: { map: { value: texture }, calm: { value: 0 }, light: { value: new THREE.Vector3(-.55, .35, .76).normalize() }, warm: { value: new THREE.Color(1, .86, .74) } },
      vertexShader: 'varying vec2 vU; varying vec3 vN; void main(){ vU=uv; vN=normalMatrix*normal; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }',
      fragmentShader: `uniform sampler2D map; uniform float calm; uniform vec3 light, warm; varying vec2 vU; varying vec3 vN;
        void main(){ vec4 c=texture2D(map,vU); if(c.a<.5) discard; bool front=gl_FrontFacing; vec3 n=normalize(vN);
          vec3 ink=front?c.rgb:mix(vec3(.93,.91,.83),c.rgb,.07), lit=mix(warm*vec3(.74,.75,.86),warm*1.14,smoothstep(-.35,.8,front?dot(n,light):abs(dot(n,light))));
          if(!front) lit*=.94; gl_FragColor=vec4(ink*mix(lit,vec3(1.),calm),1.); }`,
    });
    this.mesh = new THREE.Mesh(g, this.material); this.mesh.frustumCulled = false;
  }
  // wave: 펄럭임의 세기(라디안), bow: 가장자리가 뒤로 젖혀진 정도, side: 가로로 말린 정도, held: 렌즈에 붙은 범위(0 = 가운데만, .5 = 끝까지)
  bend(t, wave, bow, side, held = 0) {
    const p = this.geometry.attributes.position, half = NY / 2;
    const loose = s => held ? Math.min(1, Math.max(0, Math.abs(s) - held) / .12) : 1, angle = (s, u) => 2 * bow * Math.sign(s) * Math.max(0, Math.abs(s) - held) + loose(s) * wave * (Math.sin(s * 6.4 - t * 12.5 + u * 1.5) * (.75 + s * .5) + .38 * Math.sin(s * 11 + t * 8.3 - u * 2.2));
    for (let i = 0; i <= NX; i++) {
      const u = (i / NX - .5) * ASPECT;
      for (const dir of [1, -1]) {
        let y = 0, z = -side * u * u * 2;
        for (let k = 0; k <= half; k++) {
          if (k) { const a = angle(dir * (k - .5) / NY, u); y += dir * Math.cos(a) / NY; z -= dir * Math.sin(a) / NY; }
          p.setXYZ((half - dir * k) * (NX + 1) + i, u * (1 - .25 * side * side * u * u), y, z);
        }
      }
    }
    p.needsUpdate = true; this.geometry.computeVertexNormals();
  }
}
