import { Quaternion, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { clamp, damp, lookQuat, saturate, smoothstep } from '../../core/math';
import type { Flight } from '../../game/flight';
/** Verfolgerkamera: Das Schiff eilt der Kamera bei Drehung und Schub etwas voraus; Bildaufbau mit Luft in Blickrichtung; weicht dem Gelände aus.
 *  Alle Nachläufe liegen in Schiffsachsen, deshalb überstehen sie Bezugswechsel und Versetzen ohne Sprung. */
export class ChaseCam {
  private rot = new Vector3(); private off = new Vector3(); private lift = 0; private near = -1; private fresh = 0;
  constructor(private g: Game) { }
  update(dt: number, fl: Flight, sink: number) {
    const g = this.g, s = g.ship, v = g.view, up = _u.copy(s.pos).normalize(); if (g.frameNo - this.fresh > 2) { this.rot.set(0, 0, 0); this.off.set(0, 0, 0); this.lift = 0; this.near = -1; } this.fresh = g.frameNo;
    const k = 1 - Math.exp(-3.2 * dt); this.rot.lerp(_a.copy(s.rate).multiplyScalar(0.3), k); _a.copy(fl.accel).clampLength(0, 26).multiplyScalar(0.13); if (g.mode === 'cruise') _a.set(0, 0, -2.6 * s.thrMain); this.off.lerp(_a, 1 - Math.exp(-2 * dt));
    const landable = g.world.ref.landable, nw = saturate(1 - s.alt / 4000) * (landable ? 1 : 0); this.near = this.near < 0 ? nw : damp(this.near, nw, 2.5, dt); const n = this.near;
    // Lage: im All dem Schiff folgend, nahe am Boden mit waagerechtem Horizont
    const q = _q0.copy(s.quat).multiply(_q.setFromAxisAngle(_y, -this.rot.y)).multiply(_q.setFromAxisAngle(_x, -this.rot.x)).multiply(_q.setFromAxisAngle(_z, -this.rot.z * 1.4)); if (n > 0.01) { const f = _f.set(0, 0, -1).applyQuaternion(q); f.addScaledVector(up, -f.dot(up)); if (f.lengthSq() > 1e-3) q.slerp(lookQuat(f.normalize(), up, _q), n); }
    const { yaw, pitch, dist } = fl.chase, ship = _s.copy(s.pos).addScaledVector(_a.set(0, 1, 0).applyQuaternion(s.quat), -sink); q.multiply(_q.setFromAxisAngle(_y, yaw)).multiply(_q.setFromAxisAngle(_x, -pitch)); const back = _w.set(0, 0, dist).applyQuaternion(q);
    v.pos.copy(ship).add(back).sub(_a.copy(this.off).applyQuaternion(s.quat)).addScaledVector(_a.copy(fl.shakeOff).applyQuaternion(s.quat), 5);
    // Gelände: Kamera und Sichtlinie frei halten, Anheben schnell, Absenken langsam
    let need = 0; if (g.terrain && g.surfaceId === g.world.ref.id && s.alt < 3000) for (const t of [0.35, 0.65, 1]) { _p.copy(ship).lerp(v.pos, t); const h = g.terrain.altitude(_p), c = (t === 1 ? 1.5 : 0.4) - h; if (c > 0) need = Math.max(need, c / t); } this.lift = dt > 0 ? damp(this.lift, need, need > this.lift ? 9 : 1.4, dt) : need; v.pos.addScaledVector(up, Math.max(this.lift, 0)); if (need > this.lift + 1.2) v.pos.addScaledVector(up, need - this.lift - 1.2);
    // Blickziel etwas über dem Schiff und in Flugrichtung versetzt: Schiff steht im unteren Drittel, vorn ist Platz
    const look = _p.copy(ship).addScaledVector(_a.set(0, 1, 0).applyQuaternion(q), dist * 0.085).addScaledVector(_f.set(0, 0, -1).applyQuaternion(s.quat), dist * 0.10 * (1 - smoothstep(0.9, 1, Math.abs(Math.cos(yaw)))) + (s.landed ? 0 : 1.2)); lookQuat(look.sub(v.pos).normalize(), _a.set(0, 1, 0).applyQuaternion(q), v.quat);
    v.near = 0.3; v.fov = g.settings.fov * (1 + 0.05 * clamp(s.thrMain, 0, 1)) * 0.9; v.focus.copy(ship); v.focusOn = true;
  }
}
const _a = new Vector3(), _f = new Vector3(), _p = new Vector3(), _s = new Vector3(), _u = new Vector3(), _w = new Vector3(), _q0 = new Quaternion(), _q = new Quaternion(), _x = new Vector3(1, 0, 0), _y = new Vector3(0, 1, 0), _z = new Vector3(0, 0, 1);
