// Original procedural score: Lunch Rush / 점심 배달 소동.
// No third-party recordings. Node.js standard library only.
// 128 BPM, C major with A-minor bridge, 64 bars, exactly 120 seconds.
// All tails and sends wrap around the loop rather than being cut or faded out.
const fs = require('node:fs');
const path = require('node:path');
const RATE = 48000, BPM = 128, BEAT = 60 / BPM, BARS = 64;
const N = Math.round(BARS * 4 * BEAT * RATE), TAU = 2 * Math.PI;
const left = new Float32Array(N), right = new Float32Array(N);
const sendL = new Float32Array(N), sendR = new Float32Array(N);
const melodySendL = new Float32Array(N), melodySendR = new Float32Array(N);
let seed = 246813579;
function random() { seed ^= seed << 13; seed ^= seed >>> 17; seed ^= seed << 5; return (seed >>> 0) / 4294967296; }
const hz = midi => 440 * 2 ** ((midi - 69) / 12);
const ease = t => { t = Math.max(0, Math.min(1, t)); return t*t*(3-2*t); };
function add(samples, beat, gain, pan = 0, send = 0, melodic = false) {
  const start = Math.round(beat * BEAT * RATE);
  const gl = Math.cos((pan + 1) * Math.PI / 4) * gain;
  const gr = Math.sin((pan + 1) * Math.PI / 4) * gain;
  for (let i = 0; i < samples.length; i++) {
    const j = (start + i) % N, s = samples[i];
    left[j] += s * gl; right[j] += s * gr;
    (melodic ? melodySendL : sendL)[j] += s * gl * send;
    (melodic ? melodySendR : sendR)[j] += s * gr * send;
  }
}
function note(midi, beat, length, voice, gain, pan = 0) {
  const f = hz(midi), gate = length * BEAT;
  const release = voice === 'bass' ? .045 : voice === 'chord' ? .13 : .22;
  const data = new Float32Array(Math.ceil((gate + release) * RATE));
  for (let i = 0; i < data.length; i++) {
    const t = i / RATE, p = TAU * f * t;
    const envelope = ease(t / .006) * (t < gate ? 1 : 1 - ease((t-gate)/release));
    let s;
    if (voice === 'bass') {
      s = (.82*Math.sin(p) + .13*Math.sin(3*p)/3 + .09*Math.sin(2*p)) * Math.exp(-t*2);
    } else if (voice === 'chord') {
      s = (Math.sin(p) + .22*Math.sin(2*p) + .12*Math.sin(3*p)) * Math.exp(-t*8);
    } else if (voice === 'bell') {
      s = Math.sin(p + .7*Math.exp(-t*15)*Math.sin(p*2)) * Math.exp(-t*6);
    } else if (voice === 'lead') {
      // Soft, rounded pulse with a brief mallet transient, not a shrill square wave.
      s = (.78*Math.sin(p + .42*Math.exp(-t*22)*Math.sin(2*p))
        + .14*Math.sin(3*p) + .05*Math.sin(5*p)) * Math.exp(-t*3.8);
    } else {
      s = (Math.sin(p) - Math.sin(3*p)/9 + Math.sin(5*p)/25) * Math.exp(-t*5);
    }
    data[i] = s * envelope;
  }
  // All pitched parts, including chord stabs, use beat-aligned attacks and echoes.
  const melodic = voice !== 'bass';
  if (Math.abs(beat - Math.round(beat)) > 1e-8) throw Error('Offbeat pitched attack');
  add(data, beat, gain, pan, voice === 'bass' ? 0 : voice === 'chord' ? .10 : .24, melodic);
}
function drum(kind, beat, gain, pan = 0) {
  const duration = {kick:.25,snare:.16,hat:.055,open:.14,rim:.07,tom:.19}[kind];
  const data = new Float32Array(Math.ceil(duration*RATE));
  let low = 0, phase = 0;
  for(let i=0;i<data.length;i++) {
    const t=i/RATE, noise=random()*2-1; low += .16*(noise-low);
    let s;
    if(kind==='kick') {
      phase += TAU*(49+96*Math.exp(-t*45))/RATE;
      s=Math.sin(phase)*Math.exp(-t*20)+.12*(noise-low)*Math.exp(-t*250);
    } else if(kind==='snare') {
      s=.65*(noise-low*.6)*Math.exp(-t*32)+.25*Math.sin(TAU*185*t)*Math.exp(-t*40);
    } else if(kind==='rim') {
      s=(Math.sin(TAU*830*t)+.45*Math.sin(TAU*1260*t))*Math.exp(-t*95);
    } else if(kind==='tom') {
      phase += TAU*(110+80*Math.exp(-t*30))/RATE;
      s=Math.sin(phase)*Math.exp(-t*22);
    } else s=(noise-low)*Math.exp(-t*(kind==='hat'?90:32));
    data[i]=s*ease(t/.002)*(1-ease((t-duration+.012)/.012));
  }
  add(data,beat,gain,pan,kind==='snare'?.08:0);
}
// One chord per bar. Voicings keep the middle register transparent for feedback sounds.
const chords = {
 C:[36,[60,64,67,71]], Am:[33,[60,64,67,69]], F:[29,[60,64,65,69]], G:[31,[59,62,67,69]],
 Dm:[38,[60,62,65,69]], Em:[40,[59,62,64,67]], E:[40,[59,62,64,68]], G7:[31,[59,62,65,67]]
};
const progressionA=['C','Am','F','G','C','Am','Dm','G7','F','Em','Dm','G','Am','F','Dm','G7'];
const progressionB=['Am','Em','F','C','Dm','Am','F','G','Am','E','F','C','Dm','F','Dm','G7'];
// Melody attacks fall on whole beats only; pitch contour and articulation are retained.
const melodyA=[
 [[0,76,0.3],[1,79,0.4],[2,81,0.3],[3,79,0.55]],
 [[0,76,0.45],[1,72,0.3],[2,74,0.3],[3,76,0.45]],
 [[0,77,0.4],[1,76,0.3],[2,72,0.55],[3,69,0.4]],
 [[0,71,0.3],[1,74,0.4],[2,79,0.65]],
 [[0,76,0.3],[1,79,0.35],[2,84,0.45],[3,79,0.3]],
 [[0,76,0.45],[1,72,0.3],[2,69,0.65]],
 [[0,74,0.3],[1,77,0.4],[2,76,0.35],[3,74,0.5]],
 [[0,71,0.45],[1,74,0.35],[2,79,0.35],[3,74,0.3]],
 [[0,81,0.45],[1,79,0.3],[2,77,0.65]],
 [[0,79,0.35],[1,76,0.4],[2,74,0.5]],
 [[0,77,0.3],[1,74,0.4],[2,72,0.3],[3,69,0.5]],
 [[0,71,0.3],[1,74,0.4],[2,79,0.55]],
 [[0,81,0.45],[1,79,0.3],[2,76,0.3],[3,72,0.55]],
 [[0,77,0.4],[1,76,0.3],[2,72,0.65]],
 [[0,74,0.3],[1,77,0.35],[2,81,0.4],[3,77,0.4]],
 [[0,79,0.35],[1,77,0.3],[2,74,0.4],[3,71,0.35]]
];
const melodyB=[
 [[0,72,0.4],[1,76,0.3],[2,81,0.65]],
 [[0,79,0.35],[1,76,0.3],[2,71,0.4]],
 [[0,72,0.35],[1,77,0.3],[2,81,0.65]],
 [[0,79,0.4],[1,76,0.35],[2,72,0.7]],
 [[0,74,0.35],[1,77,0.35],[2,81,0.5]],
 [[0,79,0.35],[1,76,0.45],[2,72,0.45]],
 [[0,77,0.35],[1,76,0.3],[2,72,0.6]],
 [[0,74,0.4],[1,71,0.3],[2,67,0.65]],
 [[0,76,0.35],[1,81,0.3],[2,84,0.55]],
 [[0,83,0.35],[1,80,0.35],[2,76,0.6]],
 [[0,81,0.4],[1,79,0.35],[2,77,0.55]],
 [[0,79,0.45],[1,76,0.3],[2,72,0.4]],
 [[0,74,0.35],[1,77,0.35],[2,81,0.4]],
 [[0,81,0.3],[1,79,0.3],[2,77,0.6]],
 [[0,77,0.3],[1,74,0.3],[2,72,0.35]],
 [[0,71,0.4],[1,74,0.35],[2,79,0.5]]
];
for(let bar=0;bar<BARS;bar++) {
  const section=Math.floor(bar/16), local=bar%16, base=bar*4;
  const bridge=section===2, light=bridge&&local<8;
  const [root,voicing]=chords[(bridge?progressionB:progressionA)[local]];
  // Bass and chord accompaniment now land on the same quarter-note grid as the lead.
  for(const [b,n,d,v] of [[0,root,.65,.22],[1,root+7,.35,.15],[2,root+12,.6,.18],[3,root+7,.35,.14]])
    note(n,base+b,d,'bass',v*(light?.8:1));
  for(const b of (light?[0,2]:[0,1,2,3]))
    voicing.forEach((n,i)=>note(n,base+b,.22,'chord',.043*(b===3?.65:1),i%2?.32:-.32));
  // Stable rhythmic bed; no literal pickup/jump sounds that could imply gameplay events.
  drum('kick',base,.32); drum('kick',base+2,.27);
  if(!light && local%4===2) drum('kick',base+2.75,.16);
  drum(light?'rim':'snare',base+1,light?.13:.18,-.08);
  drum(light?'rim':'snare',base+3,light?.13:.20,.08);
  for(let k=0;k<(light?4:8);k++) {
    const beat=light?k:k*.5+(k%2?.045:0);
    drum('hat',base+beat,(light?.039:.044)*(k%2?.75:1),k%2?.32:-.25);
  }
  if(!light && local%4===3) drum('open',base+3.5,.038,.4);
  const phrase=(bridge?melodyB:melodyA)[local];
  // A-prime alternates lead and lower triangle responses; bridge changes melodic material.
  const voice=light?'soft':section===1&&local%4>=2?'soft':'lead';
  for(const [b,n,d] of phrase)
    note(n,base+b,d,voice,light?.105:.125,-.06);
  // Quiet answer figures are also on the beat, never syncopated pickups.
  if(section!==0 && local%4===1 && !light) {
    note(voicing[1]+12,base+2,.16,'bell',.042,.36);
    note(voicing[2]+12,base+3,.18,'bell',.037,.27);
  }
  if(section===3 && local%4===2) {
    note(voicing[0]+12,base+2,.16,'bell',.04,-.35);
    note(voicing[1]+12,base+3,.16,'bell',.035,.3);
  }
  if(local===7 || local===15) {
    drum('rim',base+3.25,.075,-.22);
    drum('tom',base+3.5,.085,.15);
    // The final bar deliberately leads back to C, with no ending chord or fade-out.
    if(local===15) drum('rim',base+3.75,.055,.25);
  }
}
// Finite circular stereo room/delay. Tail of bar 64 is folded into bar 1.
for(const [seconds,decay,cross] of [[.073,.26,false],[.109,.20,true],[BEAT*.75,.24,true],[BEAT*1.5,.13,false],[BEAT*2.25,.075,true]]) {
  const offset=Math.round(seconds*RATE);
  for(let i=0;i<N;i++) {const j=(i+offset)%N; left[j]+=(cross?sendR[i]:sendL[i])*decay; right[j]+=(cross?sendL[i]:sendR[i])*decay;}
}
// Periodic low-pass, warm it up with the final second before processing the start.
// Melody echoes use whole beats too, so a delayed note cannot recreate the old syncopation.
for(const [beats,decay] of [[1,.20],[2,.09]]) {
  const offset=Math.round(beats*BEAT*RATE);
  for(let i=0;i<N;i++) {
    const j=(i+offset)%N;
    left[j]+=melodySendR[i]*decay; right[j]+=melodySendL[i]*decay;
  }
}
function polish(a) {
  let low=0;const alpha=1-Math.exp(-TAU*10500/RATE);
  for(let i=N-RATE;i<N;i++)low+=alpha*(a[i]-low);
  for(let i=0;i<N;i++){low+=alpha*(a[i]-low);a[i]=Math.tanh(low*1.10)/1.10;}
  let mean=0;for(const v of a)mean+=v;mean/=N;for(let i=0;i<N;i++)a[i]-=mean;
}
polish(left);polish(right);
let peak=0,energy=0;
for(let i=0;i<N;i++){peak=Math.max(peak,Math.abs(left[i]),Math.abs(right[i]));energy+=left[i]**2+right[i]**2;}
const rms=Math.sqrt(energy/(2*N));
// Conservative master for quiet synthesized feedback. No hard clipping/brickwall limiting.
// Retain the first render's master gain so the rhythmic bed keeps its level.
const gain=1.1219469477795156;
if (peak*gain >= 1) throw Error('Output would clip');
const out=path.resolve(__dirname,'../../Assets/_Game/Sound/BGM/Lunch_Rush_Loop.wav');
if(fs.existsSync(out) && !process.argv.includes('--overwrite'))throw Error('Use --overwrite to regenerate '+out);
const pcm=Buffer.alloc(N*4), scale=32767*gain;
let maxStep=0;
for(let i=0;i<N;i++) {
  pcm.writeInt16LE(Math.round(left[i]*scale),i*4);
  pcm.writeInt16LE(Math.round(right[i]*scale),i*4+2);
  if(i)maxStep=Math.max(maxStep,Math.abs(left[i]-left[i-1])*gain,Math.abs(right[i]-right[i-1])*gain);
}
const header=Buffer.alloc(44);header.write('RIFF');header.writeUInt32LE(36+pcm.length,4);header.write('WAVEfmt ',8);
header.writeUInt32LE(16,16);header.writeUInt16LE(1,20);header.writeUInt16LE(2,22);header.writeUInt32LE(RATE,24);
header.writeUInt32LE(RATE*4,28);header.writeUInt16LE(4,32);header.writeUInt16LE(16,34);header.write('data',36);header.writeUInt32LE(pcm.length,40);
fs.writeFileSync(out,Buffer.concat([header,pcm]));
const seam=Math.max(Math.abs(left[N-1]-left[0]),Math.abs(right[N-1]-right[0]))*gain;
const report={title:'Lunch Rush / 점심 배달 소동',file:out,bpm:BPM,bars:BARS,seconds:N/RATE,sampleRate:RATE,channels:2,bits:16,
 peakDbFS:20*Math.log10(peak*gain),rmsDbFS:20*Math.log10(rms*gain),loopBoundaryStep:seam,maxAdjacentStep:maxStep,
 loopStartSample:0,loopEndSampleExclusive:N,notes:'All pitched parts (lead, answers, bass, chords) on whole beats; pitched echoes also on whole beats. Original drum pattern retained, including fills. Circular tails; no intro/outro silence. Not listening-tested.'};
fs.writeFileSync(path.join(__dirname,'Lunch_Rush_Loop.render.json'),JSON.stringify(report,null,2)+'\n');
console.log(JSON.stringify(report,null,2));
