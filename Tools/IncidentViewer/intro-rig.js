// 게임 모델의 뼈대를 애니메이션 위에서 손발 위치로 움직인다(무릎 꿇기, 손가락질, 가방 들기).
import { THREE, V, clamp } from './core.js';
import { bone, at } from './fx-medium.js';

const Q = THREE.Quaternion, UP = V(0, 1, 0);
export const turnOf = b => b.getWorldQuaternion(new Q());

export class Rig {
  constructor(a) {
    this.a = a; const b = n => bone(a, 'mixamorig' + n), limb = (s, x, u, l, e) => ({ s, up: b(x + u), low: b(x + l), end: b(x + e), toe: b(x + 'ToeBase') });
    this.head = b('Head'); this.spine = b('Spine1') || b('Spine');
    this.arms = [limb(1, 'Left', 'Arm', 'ForeArm', 'Hand'), limb(-1, 'Right', 'Arm', 'ForeArm', 'Hand')];
    this.legs = [limb(1, 'Left', 'UpLeg', 'Leg', 'Foot'), limb(-1, 'Right', 'UpLeg', 'Leg', 'Foot')];
    this.bones = [this.head, this.spine, ...[...this.arms, ...this.legs].flatMap(m => [m.up, m.low, m.end])];
    a.o.updateWorldMatrix(true, true); const arm = this.arms[0];
    this.hip = at(this.legs[0].up).y; this.L = at(arm.low).distanceTo(at(arm.up)) + at(arm.end).distanceTo(at(arm.low));
    this.skins = []; a.eachMaterial(m => { if (m.name === 'Skin') this.skins.push([m, m.color.clone()]); });
  }
  // 애니메이션 자세로 되돌린 뒤 자리를 잡는다. 이 다음에 팔다리를 움직인다
  begin(clip, time, p, yaw, { lift = 0, pitch = 0, roll = 0, sx = 1, sy = 1 } = {}) {
    const a = this.a; if (this.base) this.bones.forEach((b, i) => b.quaternion.copy(this.base[i]));
    if (this.clip !== clip) { a.mixer.stopAllAction(); const c = a.clips.find(c => c.name.includes(clip)); this.len = c.duration; this.act = a.mixer.clipAction(c); this.act.play(); this.clip = clip; }
    this.act.time = ((time % this.len) + this.len) % this.len; a.mixer.update(0); this.base = this.bones.map(b => b.quaternion.clone());
    a.p.copy(p); a.o.rotation.y = yaw; a.body.position.y = lift; a.body.rotation.set(pitch, 0, roll); a.body.scale.set(sx, sy, sx); this.head.scale.setScalar(1); a.o.updateWorldMatrix(true, true);
    this.f = V(Math.sin(yaw), 0, Math.cos(yaw)); this.side = V(this.f.z, 0, -this.f.x); return this;
  }
  // 지금 자세에 다른 동작의 자세를 w 만큼 섞는다(begin 바로 다음)
  mixIn(clip, time, w) {
    if (w <= 0) return this; const a = this.a; if (!this.all) { this.all = []; a.o.traverse(o => { if (o.isBone) this.all.push(o); }); }
    const from = this.all.map(b => [b.quaternion.clone(), b.position.clone()]); a.mixer.stopAllAction(); const c = a.clips.find(c => c.name.includes(clip)); this.len = c.duration; this.act = a.mixer.clipAction(c); this.act.play(); this.clip = clip;
    this.act.time = ((time % this.len) + this.len) % this.len; a.mixer.update(0); this.all.forEach((b, i) => { b.quaternion.copy(from[i][0].slerp(b.quaternion, w)); b.position.lerpVectors(from[i][1], b.position, w); });
    this.base = this.bones.map(b => b.quaternion.clone()); this.clip = null; a.o.updateWorldMatrix(true, true); return this;
  }
  tilt(b, axis, angle) { const p = turnOf(b.parent); b.quaternion.premultiply(p.clone().invert().multiply(new Q().setFromAxisAngle(axis, angle)).multiply(p)); b.updateWorldMatrix(false, true); return this; }
  aim(b, child, dir, w = 1) {
    const d = at(child).sub(at(b)).normalize(), q = new Q().slerp(new Q().setFromUnitVectors(d, dir.clone().normalize()), w), p = turnOf(b.parent);
    b.quaternion.premultiply(p.clone().invert().multiply(q).multiply(p)); b.updateWorldMatrix(false, true);
  }
  reach(m, target, pole, w = 1) {
    if (w <= 0) return;
    const s = at(m.up), e = at(m.low), h = at(m.end), l1 = e.distanceTo(s), l2 = h.distanceTo(e), d = target.clone().sub(s), len = clamp(d.length(), Math.abs(l1 - l2) + .02, (l1 + l2) * .985); d.normalize();
    const k = (l1 * l1 - l2 * l2 + len * len) / (2 * len), out = pole.clone().addScaledVector(d, -pole.dot(d)).normalize(), el = s.clone().addScaledVector(d, k).addScaledVector(out, Math.sqrt(Math.max(0, l1 * l1 - k * k)));
    this.aim(m.up, m.low, el.sub(s), w); this.aim(m.low, m.end, s.addScaledVector(d, len).sub(at(m.low)), w);
  }
  // 팔 i(0 왼쪽, 1 오른쪽): 어깨 기준 (바깥, 위, 앞) × 팔 길이
  arm(i, o, u, f, w = 1) { const m = this.arms[i]; this.hand(i, at(m.up).addScaledVector(this.side, m.s * o * this.L).addScaledVector(UP, u * this.L).addScaledVector(this.f, f * this.L), w); }
  hand(i, p, w = 1) { const m = this.arms[i]; this.reach(m, p, this.side.clone().multiplyScalar(m.s).addScaledVector(UP, -.75), w); }
  nod(a, turn = 0, roll = 0) { this.tilt(this.head, this.side, a); if (turn) this.tilt(this.head, UP, turn); if (roll) this.tilt(this.head, this.f, roll); return this; }
  bow(a) { return this.tilt(this.spine, this.side, a); }
  foot(i, p, w = 1) { this.reach(this.legs[i], p, this.f.clone().addScaledVector(this.side, this.legs[i].s * .15), w); }
  kneel() {
    for (const m of this.legs) {
      const h = at(m.up); this.reach(m, h.addScaledVector(this.f, -.1).addScaledVector(this.side, m.s * .03).setY(.09), this.f.clone().addScaledVector(this.side, m.s * .25));
      if (m.toe) this.aim(m.end, m.toe, this.f.clone().negate().addScaledVector(UP, -.15));
    }
  }
  red(k) { for (const [m, c] of this.skins) m.color.copy(c).lerp(new THREE.Color(0xff3a22), k); }
  onHead(x, y, z) { return V(x, y, z).applyQuaternion(turnOf(this.head)).multiplyScalar(this.head.scale.x).add(at(this.head)); }
}
