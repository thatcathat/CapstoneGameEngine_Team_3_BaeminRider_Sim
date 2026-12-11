// 연출 시안에 소리를 붙여 들어 보는 공용 부분.
const FOLDER = '../../Assets/_Game/Sound/SoundEffect/';
const BOOST = 7; // 원본이 아주 작게 저장돼 있어 듣기 좋게 키운다. 새 소리와 기존 소리에 똑같이 곱한다.

export class SceneSound {
  constructor(fresh, old) { this.fresh = fresh; this.before = old; this.on = false; this.old = true; this.level = 1; this.playing = []; this.t = -1; }
  async start() {
    if (!this.context) {
      const c = this.context = new AudioContext(); this.out = c.createGain(); this.out.gain.value = BOOST * this.level; this.out.connect(c.destination);
      const load = async url => c.decodeAudioData(await (await fetch(url, { cache: 'no-store' })).arrayBuffer());
      const files = new Map(); for (const [n] of [...this.fresh, ...this.before]) if (!files.has(n)) files.set(n, load(`${FOLDER}${n}.wav`));
      this.files = new Map(); for (const [n, p] of files) this.files.set(n, await p);
      this.cues = [...this.fresh.flatMap(([n, at, , gain = 1]) => [at].flat().map(t => ({ n, t, gain }))), ...this.before.map(([n, t, gain]) => ({ n, t, gain, old: true }))];
    }
    await this.context.resume(); this.on = true; this.t = -1;
  }
  setLevel(v) { this.level = v; if (this.out) this.out.gain.value = BOOST * v; }
  play(cue, offset, speed = 1) {
    const c = this.context, s = c.createBufferSource(), g = c.createGain(); s.buffer = this.files.get(cue.n); if (offset >= s.buffer.duration) return; s.playbackRate.value = speed; g.gain.value = cue.gain;
    s.connect(g).connect(this.out); s.start(0, offset); this.playing.push(s); s.onended = () => this.playing = this.playing.filter(x => x !== s);
  }
  stop() { this.playing.forEach(s => s.stop()); this.playing = []; this.t = -1; }
  solo(n, gain = 1) { this.stop(); this.play({ n, gain }, 0); }
  // 매 프레임: 지나간 소리를 튼다. 건너뛴 자리에서는 이미 울리고 있을 소리를 중간부터 튼다.
  step(t, playing, speed) {
    if (!this.on) return; if (!playing) { if (this.t >= 0) this.stop(); return; }
    // 화면이 잠깐 멈춰도 소리는 계속 흐르므로, 0.1초 넘게 어긋나면 그 자리부터 다시 튼다.
    const now = this.context.currentTime, off = Math.abs((now - this.from) * speed - (t - this.fromT));
    const jumped = this.t < 0 || t < this.t || off > .1; if (jumped) { this.stop(); this.from = now; this.fromT = t; }
    for (const cue of this.cues) if (!(cue.old && !this.old) && cue.t <= t && (jumped || cue.t > this.t)) this.play(cue, t - cue.t, speed);
    this.t = t;
  }
}

// 조작 줄 아래에 소리 켜기, 기존 소리 함께 듣기, 크기, 새 소리 하나씩 듣기를 붙인다.
export function soundBar(bar, sound, { restart, pause }) {
  const row = document.createElement('div'); Object.assign(row.style, { display: 'flex', flexWrap: 'wrap', gap: '6px 12px', alignItems: 'center', flexBasis: '100%' }); bar.append(row);
  const make = (tag, text, parent = row) => { const e = document.createElement(tag); e.textContent = text; parent.append(e); return e; };
  const main = make('button', '소리 켜고 처음부터'), on = async () => { if (!sound.on) { main.textContent = '소리 불러오는 중'; await sound.start(); } main.textContent = '소리 끄기'; };
  main.id = 'sound-on'; main.onclick = async () => { if (sound.on) { sound.stop(); sound.on = false; main.textContent = '소리 켜고 처음부터'; } else { await on(); restart(); } };
  const label = text => { const l = make('label', text); Object.assign(l.style, { display: 'flex', gap: '6px', alignItems: 'center' }); const i = document.createElement('input'); return [l, i]; };
  const [a, check] = label('기존 효과음도 같이'); check.type = 'checkbox'; check.checked = true; a.prepend(check); check.onchange = () => { sound.old = check.checked; sound.stop(); };
  const [b, level] = label('크기'); Object.assign(level, { type: 'range', min: 0, max: 2, step: .05, value: 1 }); b.append(level); level.oninput = () => sound.setLevel(+level.value);
  make('span', '새 소리 하나씩'); for (const [name, , text, gain] of sound.fresh) if (text) make('button', text).onclick = async () => { await on(); pause(); sound.stop(); sound.solo(name, gain); };
}
