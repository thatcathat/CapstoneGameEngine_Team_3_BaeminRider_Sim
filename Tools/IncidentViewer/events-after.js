// 개선안. 발동 조건·타격 시점·날아가는 속도·이동 경로는 현재 연출과 똑같이 두고 보이는 것만 바꾼다.
import { THREE, V, lerp, clamp, smooth, rad, curve, Actor, Particles } from './core.js';
import { C, std, SPHERE, CYL, CUBE, prim, flat, dist, EU, radial } from './events-street.js';
import { puffs, chunks, sprites, decal, shock, flash, aimBone, pop, PIC } from './fx.js';

const WHITE = [250, 252, 255], DUST = [214, 200, 174], UP = V(0, 1, 0);

/* ===== 맨홀: 압력에 튕겨 동전처럼 도는 뚜껑 + 솟구치는 증기 기둥 ===== */
export function manholeAfter(c) {
  const lid = new Actor(c, 'Manhole'), R = c.random; lid.p.y = .01; c.focus = V();
  const hole = prim(c.group, new THREE.CircleGeometry(.78, 40), std(.03, .034, .04), V(0, .03, 0)); hole.rotation.x = -Math.PI / 2;
  const rim = prim(c.group, new THREE.RingGeometry(.76, .9, 40), std(.4, .39, .38), V(0, .034, 0)); rim.rotation.x = -Math.PI / 2; hole.visible = rim.visible = false;
  const steam = puffs(c, { cap: 200, glow: .12 }), dust = puffs(c, { cap: 60 }), rock = chunks(c), ring = shock(c, 0xfff4dc, .85), star = flash(c);
  const FLY = 1.25, G = 22, V0 = FLY * G / 2, WOB = .75; let hit = -1, next = 0, nt = 0, armed = true, landed = false;
  return (dt, t) => {
    const r = c.rider, near = Math.hypot(r.p.x, r.p.z);
    if (armed && near < .75 && r.p.y < .3) {
      armed = false; hit = t; next = t; hole.visible = rim.visible = true; r.crash(V(0, 24, 13 + 1.25 * 7));
      ring(V(), 3.6, .38); star(V(0, .7, 0), 3, .16);
      for (let i = 0; i < 16; i++) { const d = radial(i + R() * .5, 16); dust.puff(d.clone().multiplyScalar(.9).setY(.2), d.multiplyScalar(lerp(4.5, 7, R())).setY(.7), lerp(.55, .95, R()), lerp(.6, 1.05, R()), DUST, { drag: 4.5 }); }
      for (let i = 0; i < 12; i++) { const d = radial(i + R(), 12); rock.emit(d.clone().multiplyScalar(.7).setY(.2), d.multiplyScalar(lerp(1.5, 4.5, R())).setY(lerp(6, 11, R())), lerp(1, 1.5, R()), lerp(.1, .24, R()), [92, 92, 98], { spin: 9, floor: .07, quat: new THREE.Quaternion() }); }
    }
    const a = hit < 0 ? 99 : t - hit;
    // 카메라가 라이더를 따라가므로, 증기가 몸에 묻어 꼬리처럼 이어지게 한다
    if (a < .95 && r.state === 'air' && t >= nt) { nt = t + .022; const k = 1 - a / .95; steam.puff(r.p.clone().add(V((R() - .5) * .5, .5 + R() * .5, (R() - .5) * .5)), r.v.clone().multiplyScalar(.22), lerp(.4, .75, R()), lerp(.35, .95, R()) * (.35 + .65 * k), WHITE, { c2: [214, 224, 232], drag: 3 }); }
    if (a < .55 && t >= next) { // 분출: 아래는 좁고 위로 갈수록 뭉게뭉게 퍼진다
      next = t + .016; const k = a / .55;
      for (let i = 0; i < 2; i++) { const d = radial(R(), 1), v = lerp(17, 7, k) * lerp(.7, 1, R()); steam.puff(d.clone().multiplyScalar(.25 * R()).setY(.2), d.multiplyScalar(lerp(.3, 1.5, R())).setY(v), lerp(.7, 1.35, R()), lerp(.75, 1.5, R()), WHITE, { c2: [214, 224, 232], drag: 2.5 }); }
    } else if (a < FLY + .1 && t >= next) { next = t + .07; const d = radial(R(), 1); steam.puff(d.clone().multiplyScalar(.4).setY(.1), d.multiplyScalar(.3).setY(1.7), .8, lerp(.35, .6, R()), WHITE, { drag: .8 }); }
    if (a < FLY) { lid.p.set(1.7 * Math.sin(a / FLY * Math.PI), .01 + V0 * a - G * a * a / 2, -1.1 * Math.sin(a / FLY * Math.PI)); const s = smooth(-.15, 1, a / FLY); lid.o.rotation.set(-(s - smooth(-.15, 1, 0)) / (1 - smooth(-.15, 1, 0)) * Math.PI * 6, 0, 0); landed = false; return; }
    if (hit >= 0 && !landed) { landed = true; hole.visible = rim.visible = false; ring(V(), 1.9, .25); for (let i = 0; i < 10; i++) { const d = radial(i, 10); dust.puff(d.clone().multiplyScalar(.85).setY(.1), d.multiplyScalar(2.6).setY(.4), .5, .42, DUST, { drag: 4 }); } }
    if (a < FLY + WOB) { // 착지 뒤 테두리로 빙글 흔들리다 멎는다
      const k = (a - FLY) / WOB, tilt = rad(13) * (1 - k) ** 1.6, ph = 9 * k + 16 * k * k, hop = k < .25 ? .16 * Math.sin(k / .25 * Math.PI) : 0; lid.o.rotation.set(tilt * Math.cos(ph), 0, tilt * Math.sin(ph)); lid.p.set(0, .01 + hop + Math.sin(tilt) * .4, 0); return;
    }
    lid.p.set(0, .01, 0); lid.o.rotation.set(0, 0, 0);
    if (!armed || near > 12) return; // 예고: 달그락거리며 틈으로 김이 샌다
    const w = Math.max(0, Math.sin(t * 3.4)) * Math.sin(t * 25); lid.p.y = .01 + .035 * Math.abs(w); lid.o.rotation.x = rad(w * 2.2);
    if (t < next) return; next = t + .12; const n = radial(R(), 1); steam.puff(n.clone().multiplyScalar(.8).setY(.06), n.multiplyScalar(.5).setY(.9), .7, lerp(.2, .36, R()), WHITE);
  };
}

/* ===== 소화전: 실제 물기둥 + 떨어지는 물방울·파문·물웅덩이 ===== */
function waterColumn(c) {
  const g = new THREE.CylinderGeometry(1, 1, 1, 24, 36, true); g.translate(0, .5, 0);
  const m = new THREE.Mesh(g, new THREE.ShaderMaterial({
    uniforms: { t: { value: 0 }, flow: { value: 1 } }, side: THREE.DoubleSide, transparent: true,
    vertexShader: `#include <common>
      uniform float t, flow; varying vec2 u; varying vec3 n;
      void main(){ u=uv; float y=uv.y, a=uv.x*6.28318;
        float w=mix(.19,.38,smoothstep(0.,.85,y))+.25*pow(y,7.); w*=mix(.45,1.,flow);
        w*=1.+.13*sin(a*3.+y*13.-t*17.)+.09*sin(a*5.-y*21.-t*24.);
        vec3 transformed=vec3(position.x*w,position.y,position.z*w); n=normalize((modelViewMatrix*vec4(position.x,0.,position.z,0.)).xyz);
      #include <project_vertex>
      }`,
    fragmentShader: `uniform float t, flow; varying vec2 u; varying vec3 n;
      void main(){ float a=u.x*6.28318;
        float s=sin(a*4.+sin(u.y*9.-t*13.)*1.3+u.y*2.)+.6*sin(a*9.-u.y*16.+t*21.);
        vec3 c=mix(vec3(.30,.70,.93),vec3(.58,.87,.98),smoothstep(-.5,.1,s)); c=mix(c,vec3(1.),smoothstep(.55,.75,s));
        c=mix(c,vec3(1.),.75*smoothstep(.62,1.,u.y)); c=mix(c,vec3(.93,.98,1.),pow(1.-abs(n.z),2.)*.7);
        if(u.y>.86+.07*sin(a*5.+t*15.)+.05*sin(a*11.-t*23.)) discard; gl_FragColor=vec4(c,.92); }`,
  }));
  m.frustumCulled = false; m.visible = false; c.group.add(m); return m;
}
export function hydrantAfter(c) {
  const h = new Actor(c, 'Hydrant'), R = c.random, top = h.size.y; c.focus = V(0, .9, 0);
  const col = waterColumn(c), foam = puffs(c, { cap: 170, glow: .16 }), star = flash(c), ring = shock(c, 0xe8f8ff, .8);
  const drops = new Particles(c, { mode: 'mesh', gravity: 1.5, cap: 420, roughness: .12, size: curve([[0, .6], [.1, 1], [.9, 1], [1, .6]]) }); drops.mesh.material.emissive.setRGB(.1, .2, .26);
  const ripple = sprites(c, PIC.ring, { cap: 120, size: curve([[0, .2], [1, 1]]) });
  const wet = new THREE.Shape(); for (let i = 0; i <= 48; i++) { const a = i / 48 * Math.PI * 2, q = 1 + .1 * Math.sin(a * 3 + 1) + .07 * Math.sin(a * 5) + .04 * Math.sin(a * 8 + 2); wet[i ? 'lineTo' : 'moveTo'](Math.cos(a) * q, Math.sin(a) * q); }
  const pool = new THREE.Mesh(new THREE.ShapeGeometry(wet), new THREE.MeshStandardMaterial({ color: C(.36, .55, .68), roughness: .08, transparent: true, depthWrite: false })); pool.rotation.x = -Math.PI / 2; pool.position.y = .028; pool.visible = false; pool.receiveShadow = true; c.group.add(pool);
  const cap = prim(c.group, CYL, std(.82, .16, .13, { roughness: .4 }), V(), V(.34, .06, .34)); cap.visible = false; const capV = V(); let capLife = 0;
  const HOLD = 1.5, END = 2.15, H = 7.2; let hit = -1, nd = 0, nf = 0, nt = 0;
  return (dt, t) => {
    const r = c.rider;
    if (hit < 0 && r.p.z > -.75) {
      hit = nd = nf = t; r.crash(V(0, 30, 7)); star(V(0, top + .2, 0), 2.6, .16); ring(V(), 2.6, .35);
      cap.visible = true; cap.position.set(0, top, 0); capV.set(2.6, 13, -1.5); capLife = 1.6;
    }
    if (hit < 0) return; const a = t - hit;
    // 소화전이 수압에 움찔하고 떨린다
    const shake = a < END ? Math.exp(-a * 1.2) : 0, sq = a < .3 ? 1 - .22 * Math.sin(a / .3 * Math.PI) * (1 - a / .3) : 1; h.body.scale.set(1 / Math.sqrt(sq), sq, 1 / Math.sqrt(sq)); h.o.rotation.set(Math.sin(a * 47) * .035 * shake, 0, Math.sin(a * 53) * .045 * shake);
    if (capLife > 0) { capLife -= dt; capV.y -= 22 * dt; cap.position.addScaledVector(capV, dt); cap.rotation.x += 14 * dt; cap.rotation.z += 9 * dt; if (cap.position.y < .1) { cap.position.y = .1; capV.y *= -.35; capV.x *= .6; capV.z *= .6; } cap.scale.set(.34, .06, .34).multiplyScalar(clamp(capLife / .25)); cap.visible = capLife > 0; }
    // 젖은 라이더에게서 물줄기와 물방울이 꼬리처럼 떨어진다
    while (a < 1.2 && r.state === 'air' && nt <= t) { nt = Math.max(nt, t - .05) + .012; const k = 1 - a / 1.2, q = V(R() - .5, R() - .5, R() - .5); drops.emit(r.p.clone().add(V(0, .8, 0)).addScaledVector(q, .9), r.v.clone().multiplyScalar(.45).addScaledVector(q, 4), lerp(.6, 1, R()), V(1, 1, 2).multiplyScalar(lerp(.08, .2, R()) * (.5 + .5 * k)), R() < .35 ? [240, 250, 255] : [142, 214, 244]); if (a < .55 && R() < .4) foam.puff(r.p.clone().add(V(0, .3, 0)), r.v.clone().multiplyScalar(.5), .4, lerp(.4, .9, R()) * k, WHITE, { g: 1, c2: [196, 231, 247] }); }
    const rise = 1 - Math.exp(-a * 11), fall = 1 - smooth(HOLD, END, a), tall = Math.max(.01, H * rise * (.25 + .75 * fall) * (fall > 0 ? 1 : 0) + .18 * Math.sin(a * 19) * fall);
    col.visible = a < END; col.position.set(0, top - .06, 0); col.scale.set(1, tall, 1); col.material.uniforms.t.value = t; col.material.uniforms.flow.value = fall;
    const peak = V(0, top + tall * .86, 0);
    while (a < END - .12 && nd <= t) { nd += .007; const d = radial(R(), 1); const big = R() < .25; const v = d.clone().multiplyScalar(lerp(.8, 3.6, R())).setY(lerp(1, 4.6, R()) * fall); drops.emit(peak.clone().addScaledVector(d, .35), v, 3, V(1, 1, 1.5).multiplyScalar(big ? lerp(.13, .2, R()) : lerp(.05, .11, R())), R() < .35 ? [240, 250, 255] : [142, 214, 244]); }
    while (a < END - .1 && nf <= t) { nf += .016; const d = radial(R(), 1); foam.puff(peak.clone().addScaledVector(d, .25), d.clone().multiplyScalar(lerp(.5, 2.6, R())).setY(lerp(.4, 3.2, R()) * fall), lerp(.4, .75, R()), lerp(.55, 1.15, R()), WHITE, { g: 1.1, c2: [196, 231, 247] }); if (R() < .35) foam.puff(d.clone().multiplyScalar(.3).setY(top - .02), d.multiplyScalar(1.5).setY(1.4), .32, lerp(.16, .3, R()), WHITE, { g: .5 }); }
    for (const q of drops.list) if (q.p.y < .06 && q.age < q.life) { q.age = q.life; if (R() < .55) ripple.emit(V(q.p.x, .05 + R() * .01, q.p.z), V(), .42, lerp(.35, .95, R()), [226, 246, 255, 215], { flat: true }); }
    pool.visible = a > .25; const s = 2.6 * smooth(.2, 1.9, a); pool.scale.set(s + .01, s + .01, 1); pool.material.opacity = .78 * smooth(.2, .6, a) * (1 - smooth(3.2, 4.2, a));
  };
}

/* ===== 거북 등껍질: 팡 하고 나와 팽이처럼 돌며 미끄러진다 ===== */
export function shellsAfter(c) {
  const list = [], origin = V(0, 0, 16), R = c.random; c.focus = V(0, 0, 8); let on = -1;
  const dust = puffs(c, { cap: 260 }), ring = shock(c, 0xfff4dc, .8), star = flash(c), bits = new Particles(c, { mode: 'stretch', gravity: 1.2, cap: 120, curved: true });
  const trailGeo = new THREE.PlaneGeometry(1, 1, 1, 8); trailGeo.rotateX(-Math.PI / 2); trailGeo.translate(0, 0, .5); const col = new Float32Array(trailGeo.attributes.position.count * 4); for (let i = 0; i < col.length / 4; i++) col.set([1, 1, 1, 1 - trailGeo.attributes.position.getZ(i)], i * 4); trailGeo.setAttribute('color', new THREE.BufferAttribute(col, 4));
  const trail = () => { const m = new THREE.Mesh(trailGeo, new THREE.MeshBasicMaterial({ color: 0xeafff0, vertexColors: true, transparent: true, opacity: .55, depthWrite: false, side: THREE.DoubleSide })); m.visible = false; c.group.add(m); return m; };
  for (let i = 0; i < 8; i++) { const a = new Actor(c, 'Shell'); a.show(false); a.lines = [trail(), trail()]; a.spin = (i % 2 ? -1 : 1) * lerp(15, 19, R()); a.ph = R() * 6; list.push(a); }
  const burst = (p, n, s) => { for (let i = 0; i < n; i++) { const d = radial(i + R() * .6, n); dust.puff(p.clone().addScaledVector(d, .3).setY(.35), d.multiplyScalar(lerp(2, 4.2, R()) * s).setY(lerp(.5, 2, R())), lerp(.45, .8, R()), lerp(.5, .95, R()) * s, DUST, { drag: 4 }); } };
  return (dt, t) => {
    const r = c.rider;
    if (on < 0 && t > .6) { on = t; list.forEach((a, i) => { const g = rad(lerp(-22.5, 22.5, i / 7)); a.dir = V(Math.sin(g), 0, -Math.cos(g)); a.p.copy(origin); a.show(true); a.next = t + .1 + R() * .06; }); burst(origin, 18, 1.5); ring(origin, 3, .35); star(origin.clone().setY(.9), 3.2, .18); }
    if (on < 0) return; const age = t - on;
    list.forEach(a => {
      if (a.fly) { // 맞은 뒤: 물리 판정은 이미 끝났고, 껍데기만 튕겨 올라 사라진다
        const k = t - a.fly; a.vel.y -= 24 * dt; a.p.addScaledVector(a.vel, dt); a.body.rotation.x += 11 * dt; a.body.rotation.y += 16 * dt; a.body.scale.setScalar(clamp((.8 - k) / .2)); if (k > .8 && a.o.visible) { a.show(false); burst(a.p.clone(), 5, .6); } return;
      }
      if (!a.o.visible) return; a.p.addScaledVector(a.dir, 12 * dt);
      const s = pop(age / .22); a.body.scale.setScalar(s); a.body.rotation.y += a.spin * dt; a.body.rotation.x = Math.sin(t * 13 + a.ph) * .07; a.body.rotation.z = Math.cos(t * 11 + a.ph) * .07; a.body.position.y = .03 + Math.abs(Math.sin(t * 9 + a.ph)) * .05;
      const side = V(a.dir.z, 0, -a.dir.x), len = Math.min(3.2, age * 12 * .8); a.lines.forEach((m, j) => { m.visible = true; m.position.copy(a.p).addScaledVector(side, j ? .42 : -.42).setY(.06); m.rotation.y = Math.atan2(-a.dir.x, -a.dir.z); m.scale.set(.13, 1, len); });
      if (t > a.next) { a.next = t + .075; const d = a.dir.clone(); dust.puff(a.p.clone().addScaledVector(d, -.55).addScaledVector(side, (R() - .5) * .8).setY(.16), d.clone().multiplyScalar(2).addScaledVector(side, (R() - .5) * 2).setY(.6), lerp(.4, .62, R()), lerp(.28, .5, R()), DUST, { drag: 2 }); if (R() < .5) bits.emit(a.p.clone().addScaledVector(side, (R() < .5 ? -1 : 1) * .5).setY(.12), d.multiplyScalar(-3).addScaledVector(side, (R() - .5) * 4).setY(1.5 + R()), .28, .05, [255, 222, 120, 255]); }
      const off = () => a.lines.forEach(m => m.visible = false);
      if (dist(a.p, origin) > 35) { a.show(false); off(); burst(a.p.clone(), 7, .8); }
      if (r.state === 'run' && dist(a.p, r.p) < .95) { const p = a.p.clone().lerp(r.p, .5).setY(.75); star(p, 2.5, .2); ring(p, 2.2, .3); burst(p, 9, 1); a.fly = t; a.vel = a.dir.clone().multiplyScalar(-5).addScaledVector(side, 2.5).setY(9); off(); r.crash(a.dir.clone().multiplyScalar(7).add(V(0, 6.75, 0))); }
    });
  };
}

/* ===== 크리퍼: 조이는 점멸 → 섬광·화염·충격파·블록 파편·버섯구름·그을음 ===== */
export function creeperAfter(c) {
  const a = new Actor(c, 'creeper'), R = c.random; a.p.set(1.5, 0, 12); a.eachMaterial(m => { m.base = m.color.clone(); });
  const fire = puffs(c, { cap: 70 }), smoke = puffs(c, { cap: 180 }), cubes = chunks(c, { cap: 50, gravity: 1.6, geo: CUBE }), star = flash(c), ring = shock(c, 0xfff1c9, .95), sparks = new Particles(c, { mode: 'stretch', gravity: .9, cap: 80, curved: true });
  fire.mesh.material = new THREE.MeshBasicMaterial({ color: 0xffffff });
  const scorch = decal(c, PIC.soft, 0x15120f, .8), warn = decal(c, PIC.ring, 0xff5a36, .7), light = new THREE.PointLight(0xffb45e, 0, 18, 1.4); c.group.add(light);
  let fuse = -1, boom = -1, nx = 0; const at = V();
  return (dt, t) => {
    const r = c.rider;
    if (boom < 0) {
      const d = flat(r.p).sub(flat(a.p)), l = d.length(); a.turn(d, 8 * dt);
      if (fuse < 0) { a.p.addScaledVector(d.normalize(), 5.5 * dt); a.body.rotation.z = Math.sin(t * 14) * .07; a.body.position.y = Math.abs(Math.sin(t * 14)) * .07; if (l < 2.2) { fuse = t; a.body.rotation.z = a.body.position.y = 0; } return; }
      const k = t - fuse; r.target = V(0, 0, 1.5);
      const ph = 2.2 * k + 5 * k * k, w = smooth(.35, .65, .5 - .5 * Math.cos(ph * Math.PI * 2)); // 점점 빨라지는 점멸
      a.eachMaterial(m => { m.color.copy(m.base); m.emissive.setRGB(w * .9, w * .85, w * .72); }); const puffed = 1 + .22 * k * k + .07 * w; a.body.scale.set(puffed, puffed * (1 - .05 * w), puffed); a.body.position.x = Math.sin(t * 60) * .035 * k;
      warn.visible = true; warn.position.set(a.p.x, .045, a.p.z); warn.scale.setScalar(9 * (.86 + .14 * k)); warn.material.opacity = .25 + .55 * w; light.position.copy(a.p).setY(1.2); light.intensity = 14 * w * k;
      if (t > nx) { nx = t + .05; sparks.emit(a.p.clone().setY(1.75 * puffed), V((R() - .5) * 3, 2 + R() * 2, (R() - .5) * 3), .35, .06, [255, 210, 110, 255]); }
      if (k <= 1) return;
      boom = t; nx = t; a.show(false); warn.visible = false; at.copy(a.p); c.focus = at.clone(); r.crash(flat(r.p).sub(at).normalize().multiplyScalar(16).add(V(0, 10, 0)));
      star(at.clone().setY(1.2), 8, .16, [255, 252, 236, 255]); star(at.clone().setY(1.2), 5, .24, [255, 214, 120, 255]); ring(at, 4.5, .4); c.kick(25);
      for (let i = 0; i < 26; i++) { const q = V(R() - .5, R() * .75, R() - .5).normalize(); fire.puff(at.clone().setY(.9).addScaledVector(q, .4), q.multiplyScalar(lerp(5, 12, R())), lerp(.3, .55, R()), lerp(1, 2, R()), [255, 244, 190], { c2: [255, 112, 30], c2at: .5, drag: 6 }); }
      for (let i = 0; i < 22; i++) { const q = V(R() - .5, R() * .8, R() - .5).normalize(); smoke.puff(at.clone().setY(1).addScaledVector(q, .6), q.multiplyScalar(lerp(4, 8.5, R())), lerp(1, 1.7, R()), lerp(1.2, 2.3, R()), [190, 180, 168], { c2: [108, 106, 108], drag: 4, g: -.06 }); }
      for (let i = 0; i < 22; i++) { const q = radial(i + R() * .5, 22); smoke.puff(at.clone().addScaledVector(q, .8).setY(.3), q.multiplyScalar(lerp(9, 13, R())).setY(.5), lerp(.6, 1, R()), lerp(.8, 1.4, R()), DUST, { drag: 3.6 }); }
      for (let i = 0; i < 34; i++) { const q = V(R() - .5, 0, R() - .5).normalize(); cubes.emit(at.clone().setY(.5 + R()), q.multiplyScalar(lerp(2, 7.5, R())).setY(lerp(5, 12, R())), lerp(1.3, 2.2, R()), lerp(.12, .3, R()), [[74, 150, 62], [104, 188, 84], [40, 84, 38], [150, 214, 128]][i % 4], { spin: 8, floor: .1, quat: new THREE.Quaternion() }); }
      for (let i = 0; i < 30; i++) sparks.emit(at.clone().setY(1), V(R() - .5, R() * .8, R() - .5).normalize().multiplyScalar(lerp(8, 15, R())), lerp(.3, .6, R()), .08, [255, 206, 104, 255]);
      scorch.visible = true; scorch.position.set(at.x, .03, at.z); scorch.scale.setScalar(6.5);
      return;
    }
    const k = t - boom; light.intensity = 160 * Math.max(0, 1 - k / .35); scorch.material.opacity = .8 * (1 - smooth(2.2, 3.4, k));
    if (k < .75 && t > nx) { nx = t + .035; const q = radial(R(), 1); smoke.puff(at.clone().addScaledVector(q, .35 * R()).setY(.6 + k * 2), q.multiplyScalar(lerp(.2, .9, R())).setY(lerp(6, 3.5, k / .75)), lerp(1, 1.6, R()), lerp(.9, 1.6, R()), [206, 184, 158], { c2: [116, 114, 118], drag: 1.3 }); } // 버섯구름 기둥
  };
}

/* ===== 연예인: 응원봉 물결·점프·하트·카메라 플래시·색종이 ===== */
export function celebrityAfter(c) {
  const R = c.random, ctr = V(-1.5, 0, 6), fans = []; c.focus = ctr.clone();
  const tube = new THREE.MeshBasicMaterial({ color: C(.62, 1, .78) }), grip = std(.94, .95, .97), halo = sprites(c, PIC.soft, { cap: 60, additive: true, size: () => 1, fade: () => 1 });
  const hearts = sprites(c, PIC.heart, { cap: 60, size: curve([[0, 0], [.18, 1], [.8, .95], [1, .6]]), fade: t => 1 - smooth(.7, 1, t) }), snap = sprites(c, PIC.sparkle, { cap: 24, additive: true, size: curve([[0, .2], [.3, 1], [1, 0]]), fade: () => 1 });
  const confetti = new Particles(c, { mode: 'mesh', geo: new THREE.BoxGeometry(1, .08, .6), cap: 120, gravity: .28, roughness: .8, size: curve([[0, 1], [.85, 1], [1, 0]]) }), dust = puffs(c, { cap: 120 }), glitter = sprites(c, PIC.sparkle, { cap: 40, additive: true, size: curve([[0, 0], [.4, 1], [1, 0]]), fade: () => 1 });
  const spot = decal(c, PIC.soft, 0xffdf8a, .95, true), spotRing = decal(c, PIC.ring, 0xffe28a, .9);
  const coneGeo = new THREE.CylinderGeometry(.35, 1.25, 5.5, 32, 1, true); coneGeo.translate(0, 2.75, 0); const ca = new Float32Array(coneGeo.attributes.position.count * 4); for (let i = 0; i < ca.length / 4; i++) ca.set([1, 1, 1, 1 - coneGeo.attributes.position.getY(i) / 5.5], i * 4); coneGeo.setAttribute('color', new THREE.BufferAttribute(ca, 4));
  const beam = new THREE.Mesh(coneGeo, new THREE.MeshBasicMaterial({ color: 0xffd978, vertexColors: true, transparent: true, opacity: .13, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending })); beam.visible = false; c.group.add(beam);
  const exits = [[-9.6, -2], [-9.6, 13], [9.6, 3], [9.6, 16], [-9.6, 22]].map(e => V(e[0], 0, e[1]));
  const bones = a => { a.b = {}; a.mesh.traverse(o => { if (o.isBone) a.b[o.name.replace('mixamorig', '')] ??= o; }); };
  const fan = (p, from) => {
    const a = new Actor(c, 'Npc' + (1 + Math.floor(R() * 5))); a.goal = p; a.p.copy(from || p); a.idle = 'Idle_' + a.name; a.walk = 'Walk_' + a.name; a.play(from ? a.walk : a.idle, from ? 2.4 : 1, 0); a.mixer.update(R() * 3); a.arrived = !from; a.face(flat(ctr).sub(a.p)); bones(a);
    a.ph = R() * .5; a.both = R() < .3; a.hop = .07 + R() * .13; a.cheer = 0; a.nd = 0;
    a.stick = new THREE.Group(); prim(a.stick, CYL, grip, V(0, .02, 0), V(.06, .08, .06)); const g = prim(a.stick, CYL, tube, V(0, .31, 0), V(.085, .21, .085)); prim(a.stick, SPHERE, tube, V(0, .52, 0), V(.085, .085, .085)); g.castShadow = false; c.group.add(a.stick); fans.push(a); return a;
  };
  for (let i = 0; i < 4; i++) fan(ctr.clone().add(radial(i + .5, 4).multiplyScalar(2.6)));
  const spots = [];
  for (let k = 0; k < 6; k++) { const ra = 3.2 + k * 1.25, n = Math.floor(ra * 6.28 / 1.75); for (let i = 0; i < n; i++) { const p = ctr.clone().add(radial(i + k * .4, n).multiplyScalar(ra)).add(V((R() - .5) * .4, 0, (R() - .5) * .4)); if (Math.abs(p.x) < 9.2) spots.push(p); } }
  spots.sort((a, b) => dist(a, ctr) - dist(b, ctr)); spots.length = Math.min(spots.length, 40);
  let star, on = -1, met = false, nh = 0, ns = 0, ng = 0;
  // 팔 동작은 걷기·대기 애니메이션 위에 덧씌운다(게임에서는 LateUpdate).
  c.post.push((dt, t) => {
    halo.clear(); const age = on < 0 ? 0 : t - on;
    const arm = (a, side, dir) => { const s = side + 'Arm', f = side + 'ForeArm', h = side + 'Hand'; aimBone(a.b[s], a.b[f], dir.clone().add(V(0, -.25, 0))); aimBone(a.b[f], a.b[h], dir); };
    fans.forEach(a => {
      if (!a.o.visible) { a.stick.visible = false; return; } a.stick.visible = true; a.o.updateMatrixWorld(true);
      const f = V(Math.sin(a.o.rotation.y), 0, Math.cos(a.o.rotation.y)), right = V(-f.z, 0, f.x), sway = Math.sin(t * Math.PI * 2 * 1.1 + a.ph), up = V(0, 1, 0).addScaledVector(right, .12 + sway * .5).addScaledVector(f, .18).normalize();
      const want = age > 10 ? 0 : star || a.arrived ? 1 : 0; a.cheer += clamp(want - a.cheer, -3 * dt, 3 * dt); let dir = V(0, 1, 0).addScaledVector(f, .5).normalize();
      if (a.cheer > .01) { const low = V(0, -.5, 0).addScaledVector(f, .9).addScaledVector(right, .2); dir = low.lerp(up, smooth(0, 1, a.cheer)).normalize(); arm(a, 'Right', dir); if (a.both) { const l = V(0, 1, 0).addScaledVector(right, -.2 + sway * .5).addScaledVector(f, .18).normalize(); arm(a, 'Left', V(0, -.5, 0).addScaledVector(f, .9).lerp(l, smooth(0, 1, a.cheer)).normalize()); } }
      a.b.RightHand.updateWorldMatrix(true, false); a.stick.position.setFromMatrixPosition(a.b.RightHand.matrixWorld); a.stick.quaternion.setFromUnitVectors(UP, dir); halo.emit(a.stick.position.clone().addScaledVector(dir, .33), V(), 9, .85, [70, 255, 150, 90]);
    });
    if (star?.o.visible) { // 스타: 손 흔들기
      star.o.updateMatrixWorld(true); const f = V(Math.sin(star.o.rotation.y), 0, Math.cos(star.o.rotation.y)), right = V(-f.z, 0, f.x); arm(star, 'Right', V(0, 1, 0).addScaledVector(right, .75 + Math.sin(t * 9) * .4).addScaledVector(f, .2).normalize());
    }
  });
  return (dt, t) => {
    const r = c.rider; r.target = r.p.z > -2.5 ? V() : V(0, 0, 7);
    if (on < 0 && dist(r.p, ctr) < 10) {
      on = t; star = new Actor(c, 'Npc1', { clip: 'Walk_Npc1' }); bones(star); star.eachMaterial(m => { if (m.name === 'Body') { m.map = null; m.color = C(1, .85, .04); m.emissive = C(.35, .26, 0); } }); star.p.set(-9.4, 0, 6);
      for (let i = 0; i < 34; i++) { const a = fan(spots[i % spots.length], exits[i % 5]); a.delay = Math.floor(i / 5) * .22; a.show(false); a.stick.visible = false; }
    }
    const age = on < 0 ? 0 : t - on;
    if (star) {
      const gone = age > 10, d = flat(gone ? V(-10.9, 0, 6) : ctr).sub(star.p), l = d.length();
      if (l > .12) { star.play('Walk_Npc1', gone ? 1 : 1.4, .2); star.turn(d, 9 * dt); star.p.addScaledVector(d.normalize(), Math.min(l, (gone ? 2.2 : 3.4) * dt)); } else if (!gone) { star.play('Idle_Npc1', 1, .2); star.turn(V(Math.sin(t * .9), 0, Math.cos(t * .9) - .4), 2.4 * dt); } else star.show(false);
      if (!met && l < .2 && !gone) { met = true; for (let i = 0; i < 90; i++) { const q = radial(R(), 1); confetti.emit(star.p.clone().addScaledVector(q, .4).setY(1.6), q.multiplyScalar(lerp(.5, 3.4, R())).setY(lerp(4, 7.5, R())), lerp(2.2, 3.4, R()), lerp(.1, .18, R()), [[255, 210, 60], [255, 120, 160], [110, 225, 180], [120, 180, 255], [255, 255, 255]][i % 5], { quat: new THREE.Quaternion(R(), R(), R(), R()).normalize(), spin: lerp(4, 10, R()), drag: 1.5, floor: .05 }); } }
      spot.visible = star.o.visible; spot.position.set(star.p.x, .04, star.p.z); spot.scale.setScalar(4.4 + Math.sin(t * 4) * .2); spotRing.visible = beam.visible = spot.visible; spotRing.position.set(star.p.x, .045, star.p.z); spotRing.scale.setScalar(2.6 + Math.sin(t * 4) * .08); beam.position.set(star.p.x, .02, star.p.z);
      if (star.o.visible && t > ng) { ng = t + .06; const q = radial(R(), 1); glitter.emit(star.p.clone().addScaledVector(q, lerp(.5, 1, R())).setY(lerp(.4, 2.2, R())), V(0, .4, 0), .55, lerp(.28, .6, R()), [255, 232, 140, 255]); }
    }
    const crowd = fans.filter(a => a.arrived && a.o.visible);
    if (star && age < 10 && crowd.length) {
      if (t > nh) { nh = t + .13; const a = crowd[Math.floor(R() * crowd.length)]; hearts.emit(a.p.clone().add(V((R() - .5) * .4, 2.1, 0)), V((R() - .5) * .5, 1.1, 0), 1.3, lerp(.22, .4, R()), [[255, 105, 140, 255], [255, 150, 175, 255]][R() < .5 ? 0 : 1]); }
      if (t > ns) { ns = t + lerp(.1, .4, R()); const a = crowd[Math.floor(R() * crowd.length)], f = V(Math.sin(a.o.rotation.y), 0, Math.cos(a.o.rotation.y)); snap.emit(a.p.clone().addScaledVector(f, .45).setY(1.35), V(), .16, 1.5, [255, 255, 255, 255]); }
    }
    fans.forEach(a => {
      if (a.delay !== undefined && age > a.delay && !a.o.visible && !a.out) a.show(true);
      if (age > 10) { // 줄어들며 사라지는 대신 건물 안까지 걸어 들어간다
        if (!a.end) { a.end = exits.reduce((p, q) => dist(p, a.p) < dist(q, a.p) ? p : q); a.play(a.walk, 1.2, .2); }
        if (dist(a.p, a.end) < .5) a.door = true; const goal = a.door ? a.end.clone().setX(Math.sign(a.end.x) * 11) : a.end, d = flat(goal).sub(a.p), l = d.length(); a.body.position.y = 0; a.turn(d, 8 * dt); a.p.addScaledVector(d.normalize(), Math.min(l, 2.2 * dt)); if (a.door && l < .15) { a.out = true; a.show(false); }
      } else if (!a.arrived && a.o.visible) {
        const d = flat(a.goal).sub(a.p), l = d.length(); if (l < .19) { a.arrived = true; a.body.rotation.x = 0; a.play(a.idle, 1, .25); } else { a.turn(d, 10 * dt); a.body.rotation.x = .14 * clamp(l); a.p.addScaledVector(d.normalize(), Math.min(l, Math.min(5, l * 5) * dt)); if (t > a.nd && l > 1) { a.nd = t + .28 + R() * .12; dust.puff(a.p.clone().setY(.1), V((R() - .5) * .6, .5, (R() - .5) * .6), .42, .3, DUST); } }
      } else if (a.arrived) { a.turn(flat(star ? star.p : ctr).sub(a.p), 6 * dt); const h = Math.abs(Math.sin(t * Math.PI * 2.2 + a.ph * 2)); a.body.position.y = star ? a.hop * h * a.cheer : 0; }
    });
  };
}
