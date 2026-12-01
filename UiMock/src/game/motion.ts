// Damped springs for the hand-held phone. Each axis is pulled toward a target and overshoots a little, so the
// phone lags behind the camera and settles with a soft bounce; kicks (a landing, a crash) add velocity directly.

export class Spring {
  value: number;
  velocity = 0;

  constructor(value: number, private stiffness: number, private damping: number) {
    this.value = value;
  }

  step(target: number, dt: number) {
    const acceleration = -this.stiffness * (this.value - target) - this.damping * this.velocity;
    this.velocity += acceleration * dt;
    this.value += this.velocity * dt;
  }

  kick(amount: number) {
    this.velocity += amount;
  }
}

export type Axis = 'x' | 'y' | 'rx' | 'ry' | 'rz' | 's';
export type Pose = Record<Axis, number>;

// Position in stage pixels, rotations in degrees, s = scale.
export class Body {
  readonly springs: Record<Axis, Spring>;

  constructor(start: Pose, stiffness: number, damping: number) {
    this.springs = {
      x: new Spring(start.x, stiffness, damping),
      y: new Spring(start.y, stiffness, damping),
      rx: new Spring(start.rx, stiffness, damping),
      ry: new Spring(start.ry, stiffness, damping),
      rz: new Spring(start.rz, stiffness, damping),
      s: new Spring(start.s, stiffness, damping),
    };
  }

  step(target: Pose, dt: number) {
    for (const axis of Object.keys(this.springs) as Axis[]) this.springs[axis].step(target[axis], dt);
  }

  kick(axis: Axis, amount: number) {
    this.springs[axis].kick(amount);
  }

  get pose(): Pose {
    const s = this.springs;
    return {x: s.x.value, y: s.y.value, rx: s.rx.value, ry: s.ry.value, rz: s.rz.value, s: s.s.value};
  }
}

export const clamp = (value: number, min: number, max: number) => Math.min(max, Math.max(min, value));
