// The day dial hanging from the top edge at the top left (user decision 2026-12-04: the pocket watch goes and the old
// sundial comes back, moved from the top middle to the top left). A canvas copy of the Unity shader
// Assets/_Game/Art/Shaders/UISundial.shader with _Hanging on (material UISundialHanging): a half disc of sky hanging
// from the top edge with a white rim and a soft shadow, its colours following the day; the sun rides the arc from
// the left end (morning) down through lunch at the bottom to the right end (evening), with slowly turning rays and a
// glow; the travelled arc warms toward evening and pulses in the last quarter; beads mark the quarters; after closing
// the sky turns to dusk, the sun sinks behind the top edge and stars come out. No words, no numbers.

import {useEffect, useRef} from 'react';
import {VStack} from '@astryxdesign/core/Stack';

type Rgb = [number, number, number];

// The hanging material's colours (sRGB, 0..1).
const MORNING_TOP: Rgb = [0.48, 0.77, 0.94], MORNING_LOW: Rgb = [1, 0.88, 0.69];
const NOON_TOP: Rgb = [0.3, 0.67, 0.93], NOON_LOW: Rgb = [0.8, 0.93, 1];
const EVENING_TOP: Rgb = [0.46, 0.4, 0.76], EVENING_LOW: Rgb = [1, 0.56, 0.36];
const DUSK_TOP: Rgb = [0.1, 0.14, 0.31], DUSK_LOW: Rgb = [0.7, 0.35, 0.45];
const ARC_START: Rgb = [1, 0.84, 0.4], ARC_END: Rgb = [1, 0.47, 0.28];
const SUN_CORE: Rgb = [1, 0.97, 0.82], SUN_RIM: Rgb = [1, 0.78, 0.25], SUN_SET: Rgb = [1, 0.46, 0.26];
const TRACK = 'rgb(245 242 232 / 45%)';
const STARS: Rgb[] = [[-0.46, 0.52, 0], [0.1, 0.78, 1.7], [0.48, 0.4, 3.1], [-0.2, 0.3, 4.4], [0.3, 0.64, 5.6]];

// Stage pixels, as the Unity rect (260 x 112); drawn at twice that for a sharp picture.
const W = 260, H = 112, PIXELS = 2;
const R = Math.min(W * 0.37, H * 0.74), SKY = R - 2, SUN = R * 0.17, CX = W / 2;

const mix = (a: Rgb, b: Rgb, t: number): Rgb => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
const css = (c: Rgb, alpha = 1) => `rgb(${c[0] * 255} ${c[1] * 255} ${c[2] * 255} / ${alpha})`;
const smooth = (a: number, b: number, x: number) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };

function halfDisc(ctx: CanvasRenderingContext2D, radius: number) {
  ctx.beginPath();
  ctx.moveTo(CX - radius, 0);
  ctx.arc(CX, 0, radius, Math.PI, 0, true);
  ctx.closePath();
}

function draw(ctx: CanvasRenderingContext2D, t: number, dusk: number, warn: number, time: number) {
  ctx.clearRect(0, 0, W, H);
  const pulse = warn * (0.5 + 0.5 * Math.sin(time * 5));

  // Soft shadow and the white rim.
  ctx.save();
  ctx.shadowColor = 'rgb(0 0 0 / 30%)';
  ctx.shadowBlur = 10;
  ctx.shadowOffsetY = 2;
  halfDisc(ctx, R + 3);
  ctx.fillStyle = '#fff';
  ctx.fill();
  ctx.restore();

  // Sky: the horizon colour along the top edge, the zenith colour at the bottom of the disc.
  const toNoon = smooth(0, 0.4, t), toEvening = smooth(0.6, 1, t);
  const top = mix(mix(mix(MORNING_TOP, NOON_TOP, toNoon), EVENING_TOP, toEvening), DUSK_TOP, dusk);
  const low = mix(mix(mix(MORNING_LOW, NOON_LOW, toNoon), EVENING_LOW, toEvening), DUSK_LOW, dusk);
  const sky = ctx.createLinearGradient(0, 0, 0, SKY);
  sky.addColorStop(0, css(low));
  sky.addColorStop(1, css(top));
  halfDisc(ctx, SKY);
  ctx.fillStyle = sky;
  ctx.fill();
  const shade = ctx.createRadialGradient(CX, 0, SKY * 0.7, CX, 0, SKY);
  shade.addColorStop(0, 'rgb(0 0 0 / 0)');
  shade.addColorStop(1, 'rgb(0 0 0 / 10%)');
  ctx.fillStyle = shade;
  ctx.fill();

  ctx.save();
  halfDisc(ctx, SKY);
  ctx.clip();
  for (const [x, y, phase] of STARS) {
    const twinkle = 0.55 + 0.45 * Math.sin(time * 2.3 + phase);
    ctx.beginPath();
    ctx.arc(CX + x * SKY, y * SKY, 1.2, 0, Math.PI * 2);
    ctx.fillStyle = `rgb(255 247 224 / ${dusk * twinkle})`;
    ctx.fill();
  }
  ctx.restore();

  // The sun on the arc; after hours it sinks behind the top edge.
  const angle = Math.PI * (1 - Math.min(t, 1));
  const sx = CX + R * Math.cos(angle), sy = R * Math.sin(angle) - dusk * SUN * 2.4;
  const rim = mix(SUN_RIM, SUN_SET, Math.max(smooth(0.7, 1, t), dusk));

  ctx.save();
  ctx.beginPath();
  ctx.rect(0, 0, W, H);
  ctx.clip();
  const glow = ctx.createRadialGradient(sx, sy, 0, sx, sy, SUN * 2.4);
  const glowAlpha = (0.45 + 0.25 * pulse) * (1 - 0.5 * dusk);
  glow.addColorStop(0, css(rim, glowAlpha));
  glow.addColorStop(1, css(rim, 0));
  ctx.fillStyle = glow;
  ctx.fillRect(sx - SUN * 2.4, sy - SUN * 2.4, SUN * 4.8, SUN * 4.8);

  // Track, then the travelled arc warming from left to right.
  ctx.lineWidth = 2.2;
  ctx.strokeStyle = TRACK;
  ctx.beginPath();
  ctx.arc(CX, 0, R, Math.PI, 0, true);
  ctx.stroke();
  if (t > 0) {
    const arc = ctx.createLinearGradient(CX - R, 0, CX + R, 0);
    const bright = 1 + 0.3 * pulse;
    arc.addColorStop(0, css(mix(ARC_START, DUSK_LOW, dusk * 0.4).map(v => Math.min(1, v * bright)) as Rgb));
    arc.addColorStop(0.35, css(mix(ARC_START, DUSK_LOW, dusk * 0.4).map(v => Math.min(1, v * bright)) as Rgb));
    arc.addColorStop(1, css(mix(ARC_END, DUSK_LOW, dusk * 0.4).map(v => Math.min(1, v * bright)) as Rgb));
    ctx.lineWidth = 3.4;
    ctx.strokeStyle = arc;
    ctx.beginPath();
    ctx.arc(CX, 0, R, Math.PI, angle, true);
    ctx.stroke();
  }

  // Beads at the quarters: passed ones take the arc colour.
  for (let k = 1; k <= 3; k++) {
    const at = k * 0.25, a = Math.PI * (1 - at);
    ctx.beginPath();
    ctx.arc(CX + R * Math.cos(a), R * Math.sin(a), 2.1, 0, Math.PI * 2);
    ctx.fillStyle = t >= at ? css(mix(ARC_START, ARC_END, smooth(0.35, 1, at))) : 'rgb(245 242 232 / 85%)';
    ctx.fill();
  }

  // Rays turning slowly, then the disc.
  if (dusk < 1) {
    ctx.fillStyle = css(rim, 0.9 * (1 - dusk));
    for (let k = 0; k < 8; k++) {
      const a = (k * Math.PI) / 4 + time * 0.35;
      ctx.beginPath();
      ctx.moveTo(sx + Math.cos(a - 0.13) * SUN * 1.3, sy + Math.sin(a - 0.13) * SUN * 1.3);
      ctx.lineTo(sx + Math.cos(a) * SUN * 1.95, sy + Math.sin(a) * SUN * 1.95);
      ctx.lineTo(sx + Math.cos(a + 0.13) * SUN * 1.3, sy + Math.sin(a + 0.13) * SUN * 1.3);
      ctx.closePath();
      ctx.fill();
    }
  }
  const disc = ctx.createRadialGradient(sx, sy, 0, sx, sy, SUN);
  const discAlpha = 1 - 0.35 * dusk;
  disc.addColorStop(0, css(SUN_CORE, discAlpha));
  disc.addColorStop(1, css(mix(SUN_CORE, rim, 0.85), discAlpha));
  ctx.beginPath();
  ctx.arc(sx, sy, SUN, 0, Math.PI * 2);
  ctx.fillStyle = disc;
  ctx.fill();
  ctx.restore();
}

// dayT: 0 at opening, 1 at closing, a little past 1 in the evening after closing.
export default function HangingSundial({dayT}: {dayT: number}) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const dayRef = useRef(dayT);
  dayRef.current = dayT;

  useEffect(() => {
    const ctx = canvasRef.current?.getContext('2d');
    if (!ctx) return;
    ctx.setTransform(PIXELS, 0, 0, PIXELS, 0, 0);
    let frame = 0, last = performance.now(), dusk = 0;
    const loop = (time: number) => {
      const dt = Math.min(0.05, (time - last) / 1000);
      last = time;
      const t = dayRef.current;
      // Into the dusk over 2 s, as SundialView.
      dusk = Math.min(1, Math.max(0, dusk + (t > 1 ? 1 : -1) * dt / 2));
      draw(ctx, t, dusk, t >= 0.75 && t < 1 ? 1 : 0, time / 1000);
      frame = requestAnimationFrame(loop);
    };
    frame = requestAnimationFrame(loop);
    return () => cancelAnimationFrame(frame);
  }, []);

  return (
    <VStack gap={0} className="stage-layer sundial-hanging">
      <canvas ref={canvasRef} width={W * PIXELS} height={H * PIXELS} />
    </VStack>
  );
}
