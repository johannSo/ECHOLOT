import { Quaternion, Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game'; import type { Crew } from '../crew/types';
import { BODIES, BODY, type BodyDef } from '../world/bodies';
import { clamp, damp, eastNorth, lookQuat, saturate, smoothstep } from '../core/math';

/** Tiefste erlaubte Höhe: feste Welten ohne Landung, Wolkenschichten; Gasriesen höchstens zwei Bar */
export const floorAlt = (b: BodyDef) => b.id === 'venus' ? 47000 : b.id === 'earth' ? 160000 : b.kind === 'gas' ? Math.max(-28000, -0.69 * (b.atmo?.hR ?? 27000)) : b.id === 'sun' ? 7e9 : 8000;
/** Flugmodell. Der Bordrechner (Fly-by-wire) regelt eine gewünschte Geschwindigkeit relativ zum Bezugskörper ein; Höchstgeschwindigkeit wächst mit
 *  der Höhe. Überschreitet das Tempo, was ein echter Antrieb hergibt, wird das als Zeitraffer ausgewiesen (ship.warp). Im Modus "entkoppelt" gilt Newton pur. */
export class Flight implements GameSystem {
  name = 'flight'; /** Kameramodus */ cam: 'cockpit' | 'chase' = 'cockpit'; readonly head = { yaw: 0, pitch: 0 }; freeLook = false; readonly chase = { yaw: 0.6, pitch: 0.22, dist: 34 }; /** Augpunkt in Schiffsachsen (aus ship.glb) */ readonly eye = new Vector3(0, 0.95, -5.6);
  /** Landeautomatik */ auto: { target: Vector3 | null; phase: 'align' | 'descend'; searched?: boolean; /** gemeinsames Spiel: Der Pilot sitzt an einem anderen Rechner */ remote?: boolean } | null = null; /** Eingaben der Mission sperren */ locked = false; /** Höchsttempo (m/s), das ein laufendes Gefecht vorgibt; Umschalt hebt es auf */ cap = Infinity; cmd = new Vector3(); shake = 0; readonly shakeOff = new Vector3(); private setSpeed = 0; /** Taste H: Nase zum Horizont */ private leveling = false; private sway = new Vector3(); private lastVel = new Vector3(); readonly accel = new Vector3();
  constructor(private g: Game) { g.events.on('cruiseStart', () => { this.setSpeed = 0; this.leveling = false; if (g.ship.decoupled) { g.ship.decoupled = false; g.events.emit('decouple', false); } }); }
  onRef(_f: string, to: string) { if (this.auto?.target) this.g.world.convert(this.auto.target, null, [], to); }
  addShake(a: number) { this.shake = Math.min(1.6, this.shake + a); }

  update(dt: number) {
    if (this.g.crew && this.crewed(this.g.crew, dt)) return; const g = this.g, s = g.ship; if (g.mode !== 'flight' && g.mode !== 'cruise') return; const inp = g.input;
    if (inp.pressed('view')) { this.cam = this.cam === 'cockpit' ? 'chase' : 'cockpit'; g.events.emit('camera', this.cam); g.pipeline.resetExposure = false; }
    if (g.mode === 'flight' && dt > 0) { const n = Math.max(1, Math.ceil(dt / 0.02)), h = dt / n; this.controls(dt); for (let i = 0; i < n; i++) this.integrate(h); this.autoRef(); this.telemetry(dt); }
    this.camera(dt);
  }
  /** Mannschaft: Wer den Pilotensitz nicht hat, schaut sich nur um; das Schiff kommt aus dem Netz (docs/CREW.md 3.8). true = Bild erledigt */
  private crewed(C: Crew, dt: number): boolean {
    const g = this.g, s = g.ship, e = g.events; if (C.pilot) { if (this.auto?.remote) { this.auto = null; if (!s.landed) this.startAuto(null); } return false; }
    const was = s.landed, lights = s.lights, gear = s.gearTarget, dec = s.decoupled, vn = -s.vel.dot(_u.copy(s.pos).normalize()), on = dt > 0 && g.mode !== 'cruise' && g.mode !== 'dive' && C.ship(s); if (on) { if (s.landed !== was) { if (was) e.emit('liftoff'); else e.emit('touchdown', { v: Math.max(0, vn), hard: vn > 4.5 }); this.addShake(0.4); } if (s.lights !== lights) e.emit('lights', s.lights); if (s.gearTarget !== gear) e.emit('gear', s.gearTarget); if (s.decoupled !== dec) e.emit('decouple', s.decoupled); const u = C.feed('u'); if (u) { this.shake = Math.max(this.shake, u.shake); if (u.auto !== !!this.auto) this.auto = u.auto ? { target: null, phase: 'align', remote: true } : null; } } else if (this.auto && !this.auto.remote) this.auto = null;
    if (g.mode !== 'flight' && g.mode !== 'cruise') return true; const i = g.input, look = i.look(); if (i.pressed('view') && !C.heads.head) { this.cam = this.cam === 'cockpit' ? 'chase' : 'cockpit'; e.emit('camera', this.cam); }
    if (!this.locked && !C.heads.on) { if (this.cam === 'cockpit') { this.head.yaw = clamp(this.head.yaw - look.x * 0.9, -2.7, 2.7); this.head.pitch = clamp(this.head.pitch - look.y * 0.9, -1.2, 1.1); } else { this.chase.yaw -= look.x; this.chase.pitch = clamp(this.chase.pitch + look.y, -1.3, 1.4); this.chase.dist = clamp(this.chase.dist * (1 + i.wheel * 0.1), 18, 120); } }
    this.setSpeed = 0; if (g.mode === 'flight' && dt > 0) { s.alt = g.altitude(s.pos); this.telemetry(dt); } this.camera(dt); return true;
  }
  /** Pilot im Flug verloren: anhalten, dicht über dem Boden landen (docs/CREW.md 5.6) */
  hold() { const g = this.g, s = g.ship; this.setSpeed = 0; this.leveling = false; if (s.decoupled) { s.decoupled = false; g.events.emit('decouple', false); } if (this.auto) this.auto = null; if (!s.landed && g.world.ref.landable && s.radarAlt < 400) this.startAuto(null); }
  private controls(dt: number) {
    const g = this.g, s = g.ship, i = g.input, look = i.look(), free = i.mouseButtons & 2 || this.freeLook || !!g.get('guide')?.auto;
    if (i.pressed('gear') && !s.landed) { s.gearTarget = s.gearTarget > 0.5 ? 0 : 1; g.events.emit('gear', s.gearTarget); } if (i.pressed('lights')) { s.lights = !s.lights; g.events.emit('lights', s.lights); } if (i.pressed('decouple')) { s.decoupled = !s.decoupled; g.events.emit('decouple', s.decoupled); }
    s.gear = clamp(s.gear + Math.sign(s.gearTarget - s.gear) * dt / 3.4, Math.min(s.gear, s.gearTarget), Math.max(s.gear, s.gearTarget)); if (Math.abs(s.gear - s.gearTarget) < 1e-3) s.gear = s.gearTarget;
    if (i.pressed('autoland')) { if (this.auto) this.cancelAuto(); else this.startAuto(null); }
    if (free) { if (this.cam === 'cockpit') { this.head.yaw = clamp(this.head.yaw - look.x * 0.9, -2.7, 2.7); this.head.pitch = clamp(this.head.pitch - look.y * 0.9, -1.2, 1.1); } else { this.chase.yaw -= look.x; this.chase.pitch = clamp(this.chase.pitch + look.y, -1.3, 1.4); } look.x = look.y = 0; } else if (this.cam === 'cockpit') { this.head.yaw = damp(this.head.yaw, 0, 3, dt); this.head.pitch = damp(this.head.pitch, 0, 3, dt); }
    if (this.cam === 'chase') { this.chase.dist = clamp(this.chase.dist * (1 + i.wheel * 0.1), 18, 120); } else if (i.wheel) this.setSpeed = clamp(this.setSpeed - i.wheel * 0.1, 0, 1);
    const lock = this.locked || s.landed; const steer = lock ? 0 : 1; // Drehraten: Mausweg → Rate, gedämpft
    const k = dt > 0 ? 1 / Math.max(dt, 1 / 500) : 0, mx = clamp(look.x * k * 0.42, -1.1, 1.1), my = clamp(look.y * k * 0.42, -1.1, 1.1); const roll = i.axis('rollRight', 'rollLeft') * 0.7;
    const want = _a.set((-my + (i.virtual.pitch ?? 0)) * steer, (-mx + (i.virtual.yaw ?? 0)) * steer, roll * steer); s.rcsRot.copy(want).sub(s.rate).multiplyScalar(2.2); s.rcsRot.set(clamp(s.rcsRot.x, -1, 1), clamp(s.rcsRot.y, -1, 1), clamp(s.rcsRot.z, -1, 1)); s.rate.lerp(want, 1 - Math.exp(-(want.lengthSq() > s.rate.lengthSq() ? 5 : 3.4) * dt));
    if (i.held('brake')) { this.setSpeed = 0; this.cancelAuto(); if (s.decoupled) { s.decoupled = false; g.events.emit('decouple', false); } }
    if (i.pressed('horizon') && !lock) this.leveling = !this.leveling; if (this.leveling && (lock || this.auto || Math.hypot(look.x, look.y) > 0.004 || roll)) this.leveling = false;
    const f = Math.max(i.held('forward'), this.setSpeed); this.cmd.set(i.axis('left', 'right'), i.axis('down', 'up'), -(f - i.held('back'))).multiplyScalar(lock ? 0 : 1); s.throttle = lock ? 0 : f;
    const G = g.get('guide'); if (G?.auto && !lock) { const o = G.steer(_a, this.vlim(false)); s.rate.lerp(_v.set(o.x, o.y, 0), 1 - Math.exp(-5 * dt)); const lo = G.kind === 'alt' && g.world.ref.landable && s.radarAlt < 1500 && s.alt < (g.get('story').goal.min ?? 0); /* dicht am Boden erst senkrecht weg */ this.cmd.set(0, lo ? 1 : 0, lo ? 0 : -o.z); s.throttle = lo ? 0 : o.z; this.leveling = false; if (s.gearTarget > 0.5 && s.radarAlt > 200) { s.gearTarget = 0; g.events.emit('gear', 0); } }
    if (this.auto && this.cmd.lengthSq() > 0.05 && !i.virtual.auto) this.cancelAuto(); if (s.landed && !this.locked && i.held('up') > 0.1) this.liftOff();
  }
  liftOff() { const g = this.g, s = g.ship; if (!s.landed) return; s.landed = false; const up = _a.copy(s.pos).normalize(); s.pos.addScaledVector(up, 0.12); s.vel.copy(up).multiplyScalar(0.8); this.addShake(0.4); g.events.emit('liftoff'); }
  startAuto(target: Vector3 | null) { const g = this.g; if (g.ship.landed || !g.world.ref.landable || !g.terrain) return false; this.auto = { target: (target ?? g.crew?.mark.landing()?.())?.clone() ?? null, phase: 'align' }; this.setSpeed = 0; g.events.emit('autoland', true); return true; }
  cancelAuto() { if (this.auto) { this.auto = null; this.g.events.emit('autoland', false); } }
  /** In Wolkenwelten zählt der Abstand zur Wolkendecke: darunter gemächliche ~190 m/s, damit man etwas sieht */
  effAlt(alt: number) { const b = this.g.world.ref; return b.landable || b.kind === 'star' ? alt : Math.max(0, alt - (b.id === 'venus' ? 62000 : b.kind === 'gas' ? 14000 : 0)) + 380; }
  /** Höchstgeschwindigkeit in Abhängigkeit der Höhe */
  vmax(alt: number, boost: boolean) { return clamp(Math.max(0, alt) * 0.42 + 28, 28, 3e6) * (boost ? 2.4 : 1); }

  /** Tempo, das ein weites Ziel voraus freigibt: ein Sechstel der Reststrecke je Sekunde, über festem Boden nur mit genug Luft darunter. So dauert kein Anflug Minuten, und nah am Ziel ist alles wieder ruhig. */
  private goalV(clear: number, dir: Vector3) { const G = this.g.get('guide'), k = G?.kind; if (k === 'alt' && !this.g.world.ref.landable) { /* Sinkflug in Wolkenwelten */ const s = this.g.ship, d = G.climb, v = dir.dot(_p3.copy(s.pos).normalize()); return d * v > 0 ? Math.min(Math.abs(d) * 0.13, 1100) * smoothstep(0.1, 0.5, Math.abs(v)) : 0; } if (!G?.has || (k !== 'fly' && k !== 'scan' && k !== 'land')) return 0; const land = this.g.world.ref.landable; return G.toward(dir, k === 'land') * Math.min((k === 'land' ? G.flat : G.dist) * 0.17, land ? clear * 2.6 + 24 : 2600); }
  /** Höchstgeschwindigkeit in Blickrichtung, Ziel eingerechnet */ vlim(boost: boolean) { const s = this.g.ship, c = this.clearance(); return Math.max(this.vmax(this.effAlt(c), boost), this.goalV(c, _p2.set(0, 0, -1).applyQuaternion(s.quat)) * (boost ? 1.6 : 1)); }
  /** Weit bis zum Landeplatz: Der Bordrechner hebt das Schiff im Vorwärtsflug auf eine Höhe, in der es schnell und sicher ankommt */
  private lift(clear: number, want: Vector3, up: Vector3) { const G = this.g.get('guide'), t = this.g.terrain, s = this.g.ship; if (G?.kind !== 'land' || !G.has || !t) return; const D = G.flat; if (D < 350) return; const vh = Math.hypot(want.x, want.y, want.z); if (vh < 4) return; const hA = clamp(D * 0.12, 60, 1500); let c = clear; for (const k of [1.2, 2.6]) c = Math.min(c, t.altitude(_p2.copy(s.vel).multiplyScalar(k).add(s.pos))); if (c < hA) { const vn = want.dot(up), v = Math.min((hA - c) * 0.6, vh * 0.5 + 10); if (vn < v) want.addScaledVector(up, v - vn); } }

  private integrate(dt: number) {
    const g = this.g, s = g.ship, b = g.world.ref, r = s.pos.length(), up = _u.copy(s.pos).divideScalar(r), grav = b.mu / (r * r); s.alt = g.altitude(s.pos); const boost = g.input.held('boost') > 0;
    if (s.landed) { s.vel.set(0, 0, 0); s.rate.set(0, 0, 0); s.thrLift = damp(s.thrLift, 0, 2.5, dt); s.thrMain = damp(s.thrMain, 0, 3, dt); s.rcs.set(0, 0, 0); s.rcsRot.set(0, 0, 0); return; }
    const clear = this.clearance(), dens = g.atmos && g.atmos.body.id === b.id ? g.atmos.density(s.alt) * (g.atmos.body.atmo!.p0 / g.atmos.body.atmo!.t0) / 352 : 0;
    // Drehung
    s.quat.multiply(_q.setFromAxisAngle(_x, s.rate.x * dt)).multiply(_q.setFromAxisAngle(_y, s.rate.y * dt)).multiply(_q.setFromAxisAngle(_z, s.rate.z * dt)).normalize();
    // Horizontausgleich in Bodennähe
    const landing = clear < 900 && b.landable, lev = landing ? smoothstep(900, 120, clear) * (s.gearTarget > 0.5 || this.auto ? 1 : 0.35) : dens > 0.02 ? 0.12 : 0;
    if (lev > 0) { const fwd = _f.set(0, 0, -1).applyQuaternion(s.quat), flat = _w.copy(fwd).addScaledVector(up, -fwd.dot(up)); if (flat.lengthSq() > 0.02) { const pitchKeep = s.gearTarget > 0.5 || this.auto ? 0 : fwd.dot(up); flat.normalize().addScaledVector(up, pitchKeep); lookQuat(flat, up, _q2); s.quat.slerp(_q2, 1 - Math.exp(-lev * 1.6 * dt)); } }
    if (this.leveling) { const fwd = _f.set(0, 0, -1).applyQuaternion(s.quat), flat = _w.copy(fwd).addScaledVector(up, -fwd.dot(up)); if (flat.lengthSq() < 0.02) { flat.set(0, 1, 0).applyQuaternion(s.quat).multiplyScalar(fwd.dot(up) > 0 ? -1 : 1); flat.addScaledVector(up, -flat.dot(up)); } lookQuat(flat.normalize(), up, _q2); const off = s.quat.angleTo(_q2); s.quat.slerp(_q2, Math.min(1, Math.max(1 - Math.exp(-1.7 * dt), (0.06 * dt) / Math.max(off, 1e-4)))); s.rate.multiplyScalar(Math.exp(-6 * dt)); if (off < 0.004) this.leveling = false; }
    // Sollgeschwindigkeit
    const free = this.effAlt(clear), vm0 = s.decoupled ? this.vmax(Math.max(free, 0), boost) : Math.max(this.vmax(Math.max(free, 0), boost), this.goalV(clear, _p2.set(0, 0, -1).applyQuaternion(s.quat)) * (boost ? 1.6 : 1)), vm = g.crew ? vm0 * g.crew.heads.boost('speed') /* geschenkte Kraft: höheres Tempo, nicht mehr Schub */ : vm0, want = _v.set(0, 0, 0); let accMax = Math.max(9, vm0 * 0.62, s.vel.length() * 0.62);
    if (this.auto) accMax = this.autoland(want, clear, up, accMax);
    else if (!s.decoupled) {
      const lat = clamp(free * 0.2 + 7, 7, 6e4) * (boost ? 2 : 1), rise = this.cmd.y > 0 && b.landable ? 2 : 1; /* steigen darf es flotter als sinken */
      if (landing && s.gearTarget > 0.5) { const fwd = _f.set(0, 0, -1).applyQuaternion(s.quat); fwd.addScaledVector(up, -fwd.dot(up)).normalize(); const rt = _w.crossVectors(fwd, up); const h = clamp(Math.max(clear * 0.5 + 6, this.goalV(clear, fwd)), 6, vm); want.addScaledVector(fwd, -this.cmd.z * h).addScaledVector(rt, this.cmd.x * h).addScaledVector(up, this.cmd.y > 0 ? this.cmd.y * (clear * 0.42 + 9) : this.cmd.y * (clear * 0.34 + 1.5)); }
      else { want.set(this.cmd.x * lat, this.cmd.y * lat * rise, this.cmd.z * vm).applyQuaternion(s.quat); }
      if (b.landable && this.cmd.z < -0.2 && this.cmd.y > -0.1) this.lift(clear, want, up);
      // Bodenannäherungsschutz des Bordrechners (mit Boost übersteuerbar)
      if (b.landable && !boost) { const vn = want.dot(up), lim = -(clear * 0.55 + 1.9); if (vn < lim) want.addScaledVector(up, lim - vn); }
      if (!boost && want.lengthSq() > this.cap * this.cap) want.setLength(this.cap);
    }
    const a = _acc.set(0, 0, 0); if (s.fuel <= 0.001) accMax = Math.min(accMax, grav + 3);
    if (s.decoupled && !this.auto) { a.copy(this.cmd).multiplyScalar(boost ? 30 : 12).applyQuaternion(s.quat); s.vel.addScaledVector(a, dt).addScaledVector(up, -grav * dt); } else { a.copy(want).sub(s.vel).multiplyScalar(2.4); const l = a.length(); if (l > accMax) a.multiplyScalar(accMax / l); s.vel.addScaledVector(a, dt); }
    if (dens > 0.0005) { const v = s.vel.length(); const drag = Math.min(0.9, dens * v * 0.0006 * dt) * (v > 200 ? 0.15 : 0.02); s.vel.multiplyScalar(1 - drag); }
    s.pos.addScaledVector(s.vel, dt);
    // Triebwerke: realer Schubbedarf inkl. Schwerkraft in Schiffsachsen
    const need = _w.copy(a).multiplyScalar(1 / Math.max(1, accMax / 14)); if (!s.decoupled || this.auto) need.addScaledVector(up, grav * (b.landable || clear < 3e4 ? smoothstep(6e4, 3e4, clear) : 0)) /* höher trägt die Bahnbewegung */; need.applyQuaternion(_q.copy(s.quat).invert());
    s.thrMain = damp(s.thrMain, saturate(-need.z / 13), 7, dt); s.thrLift = damp(s.thrLift, saturate(need.y / 13), 7, dt); s.rcs.set(clamp(need.x / 6, -1, 1), clamp(-need.y / 6, 0, 1), clamp(need.z / 8, 0, 1)); s.fuel = Math.max(0, s.fuel - (s.thrMain * 0.00042 + s.thrLift * 0.00036 + s.rcs.length() * 0.00006) * dt); s.gLoad = need.length() / 9.81;
    this.contact(up);
  }
  /** kleinster Abstand der Füße (oder des Rumpfs) zum Boden */
  clearance(): number { const g = this.g, s = g.ship; if (!g.terrain || g.surfaceId !== g.world.ref.id || s.alt > 3000) return s.alt + s.footY; let m = 1e9; for (const f of s.feet) { const p = _p.copy(f); if (s.gear < 0.5) p.y = s.footY * 0.55; p.applyQuaternion(s.quat).add(s.pos); m = Math.min(m, g.terrain.altitude(p)); } return m; }
  private contact(up: Vector3) {
    const g = this.g, s = g.ship, b = g.world.ref; if (!b.landable) { this.softFloor(up); return; } if (s.alt > 200 || !g.terrain || g.surfaceId !== b.id) { if (s.alt < 30) { s.pos.addScaledVector(up, 30 - s.alt); } return; }
    const c = this.clearance(); if (c > 0) return; const vn = -s.vel.dot(up), vh = _w.copy(s.vel).addScaledVector(up, vn).length(), n = g.terrain.normalAt(s.pos, 3), slope = Math.acos(clamp(n.dot(up), -1, 1)); s.slope = slope;
    if (vn > 14 || vh > 32) { g.events.emit('crash', { v: vn }); s.vel.set(0, 0, 0); return; }
    s.pos.addScaledVector(up, -c + 0.01);
    if (s.gear < 0.95 || slope > 0.36) { s.vel.addScaledVector(up, vn + Math.min(3, vn * 0.3 + 0.8)); s.vel.multiplyScalar(0.8); this.addShake(0.5); g.events.emit('bump', { reason: s.gear < 0.95 ? 'gear' : 'slope', v: vn }); return; }
    this.settle(); g.events.emit('touchdown', { v: vn, hard: vn > 4.5 }); this.addShake(clamp(vn * 0.25, 0.15, 1.2));
  }
  /** Schiff auf vier Beinen ausrichten */
  settle() {
    const g = this.g, s = g.ship, t = g.terrain!; const up = _u.copy(s.pos).normalize(); for (let k = 0; k < 3; k++) { const H = s.feet.map((f) => { const p = f.clone().applyQuaternion(s.quat).add(s.pos); p.multiplyScalar(1 - t.altitude(p) / p.length()); return p; }); const x = H[1].clone().sub(H[0]).add(H[3].clone().sub(H[2])), z = H[2].clone().sub(H[0]).add(H[3].clone().sub(H[1])), n = z.clone().cross(x).normalize(); if (n.dot(up) < 0) n.negate(); const c = H[0].clone().add(H[1]).add(H[2]).add(H[3]).multiplyScalar(0.25), fw = z.clone().negate(); lookQuat(fw.addScaledVector(n, -fw.dot(n)).normalize(), n, s.quat); const fc = s.feet.reduce((a, f) => a.add(f), new Vector3()).multiplyScalar(0.25).applyQuaternion(s.quat); s.pos.copy(c).sub(fc); }
    s.landed = true; s.vel.set(0, 0, 0); s.rate.set(0, 0, 0); this.cancelAuto(); this.setSpeed = 0;
  }
  private softFloor(up: Vector3) {
    const g = this.g, s = g.ship, b = g.world.ref; const min = floorAlt(b); const d = s.alt - min; const vn = s.vel.dot(up);
    if (d < Math.max(400, -vn * 2) && vn < 0) { s.vel.addScaledVector(up, -vn * saturate(1 - d / Math.max(400, -vn * 2)) ); g.events.emit('floor', b.id); } if (d < 0) s.pos.addScaledVector(up, -d);
  }
  private autoland(want: Vector3, clear: number, up: Vector3, accMax: number): number {
    const g = this.g, s = g.ship, A = this.auto!; if (s.gearTarget < 1 && clear < 2500) { s.gearTarget = 1; g.events.emit('gear', 1); }
    if (!A.target && !A.searched && clear < 700) { A.searched = true; A.target = this.levelSpot(up); }
    let lateral = 0; if (A.target) { const t = _p.copy(A.target).normalize(), d = _w.copy(t).addScaledVector(up, -t.dot(up)); const ang = Math.atan2(d.length(), t.dot(up)), dist = ang * g.world.ref.R; lateral = dist; if (d.lengthSq() > 1e-18) d.normalize(); const v = Math.min(Math.max(this.vmax(clear, true) * 1.2, clear * 2.6 + 24), dist * 0.5); want.addScaledVector(d, v); if (dist > 350) { const n = want.dot(up); want.addScaledVector(up, -n); this.lift(clear, want, up); if (want.dot(up) > 0.5) return Math.max(accMax, 12, s.vel.length() * 1.1); } }
    // Trichter: Sinken nur, wenn seitlich nahe genug
    const allowed = clear - Math.min(clear, Math.max(0, lateral - 6) * 0.45 + (lateral > 12 ? 14 : 0)); const sink = clamp(allowed * 0.42 + (lateral < 12 ? 1.0 : 0), 0, 4e5); want.addScaledVector(up, -sink); if (clear < 25 && lateral > 14) want.addScaledVector(up, 4);
    return Math.max(accMax, 12, s.vel.length() * 1.1); // Bremsvermögen für Sinken und Seitwärtsflug zugleich
  }
  /** Freie Landung: ebenste Stelle im Umkreis von 160 m; null, wenn es direkt darunter schon gut ist */
  private levelSpot(up: Vector3): Vector3 | null {
    const g = this.g, s = g.ship, t = g.terrain!, fw = new Vector3(0, 0, -1).applyQuaternion(s.quat); fw.addScaledVector(up, -fw.dot(up)).normalize(); const rt = new Vector3().crossVectors(fw, up), c = new Vector3(), p = new Vector3(), h = [0, 0, 0, 0], R = s.pos.length();
    // Wertung: Resthöhe des vierten Beins, Schräglage und Höhe des Bodens unter dem Rumpf
    const score = (x: number, z: number) => { c.copy(up).multiplyScalar(R).addScaledVector(rt, x).addScaledVector(fw, z); const H = (a: number, b: number) => { p.copy(c).addScaledVector(rt, a).addScaledVector(fw, -b); return p.length() - t.altitude(p); }; s.feet.forEach((f, i) => (h[i] = H(f.x, f.z))); const m = (h[0] + h[1] + h[2] + h[3]) / 4, w = Math.abs(s.feet[1].x - s.feet[0].x) || 6, l = Math.abs(s.feet[2].z - s.feet[0].z) || 9, tilt = Math.hypot((h[1] + h[3] - h[0] - h[2]) / 2 / w, (h[2] + h[3] - h[0] - h[1]) / 2 / l), twist = Math.abs(h[0] - h[1] - h[2] + h[3]) / 4; return twist * 3 + tilt * 2.2 + Math.max(0, H(0, 0) - m, H(0, l / 2) - m, H(0, -l / 2) - m) * 0.8; };
    const here = score(0, 0); if (here < 0.25) return null; let best = here, bx = 0, bz = 0; for (let i = 1; i <= 220; i++) { const r = 160 * Math.sqrt(i / 220), a = i * 2.399963, x = Math.cos(a) * r, z = Math.sin(a) * r, k = score(x, z) + r * 0.0012; if (k < best) { best = k; bx = x; bz = z; } }
    return bx || bz ? c.copy(up).multiplyScalar(R).addScaledVector(rt, bx).addScaledVector(fw, bz).clone() : null;
  }
  private autoRef() {
    // Bezugskörper = innerste Einflusssphäre: erst hinaus zum Elternkörper, dann hinein zu dessen Kindern (sonst gewinnt der Planet immer gegen seine Monde)
    const g = this.g, w = g.world, s = g.ship, r = w.ref; if (r.id !== 'sun' && r.parent && s.pos.length() > soi(r.id) * 1.15) { g.setRef(r.parent); return; }
    for (const b of BODIES) if (b.parent === r.id && _v.copy(w.bodyPos(b.id)).sub(s.pos).length() < soi(b.id) * 0.95) { g.setRef(b.id); return; }
  }
  private telemetry(dt: number) {
    const g = this.g, s = g.ship, b = g.world.ref, up = _u.copy(s.pos).normalize(); s.speed = s.vel.length(); s.vSpeed = s.vel.dot(up); s.hSpeed = Math.sqrt(Math.max(0, s.speed ** 2 - s.vSpeed ** 2)); s.radarAlt = s.landed ? 0 : Math.max(0, this.clearance()); const vref = Math.max(180, 1.3 * Math.sqrt(b.mu / s.pos.length())); s.warp = Math.max(1, s.speed / vref);
    const at = g.atmos; if (at && at.body.id === b.id) { s.pressure = at.pressure(s.alt); s.outsideTemp = at.body.atmo!.t0 * Math.pow(Math.max(0.35, Math.min(1.6, s.pressure / at.body.atmo!.p0)), 0.19); } else { s.pressure = 0; s.outsideTemp = b.tempK; }
    s.warnings.length = 0; if (s.fuel < 0.2) s.warnings.push('TREIBSTOFF'); if (b.landable && s.radarAlt < 400 && s.vSpeed < -(s.radarAlt * 0.6 + 6)) s.warnings.push('SINKRATE'); if (b.landable && s.radarAlt < 120 && s.gear < 0.9 && !s.landed && s.vSpeed < -0.5) s.warnings.push('FAHRWERK');
    this.accel.copy(s.vel).sub(this.lastVel).multiplyScalar(dt > 0 ? 1 / dt / Math.max(1, s.warp) : 0).applyQuaternion(_q.copy(s.quat).invert()); this.lastVel.copy(s.vel); if (at && at.body.id === b.id && !s.landed) { const q = at.density(s.alt) * Math.min(1, s.speed / 1500); s.heatFlux = heating(at.body.id, at.density(s.alt) * (at.body.atmo!.p0 / at.body.atmo!.t0) / 352, at.body.atmo!.hR, s.speed, vref); if (q > 0.02) this.shake = Math.max(this.shake, Math.min(1.1, q * 0.55)); } else s.heatFlux = 0; { const cool = g.crew ? g.crew.heads.boost('cool') : 1, T = saturate((Math.pow(s.heatFlux / 4.8e-8, 0.25) - 650) / 1150); s.hullHeat = damp(s.hullHeat, cool > 1 ? T * 0.8 : T, cool > 1 && T * 0.8 < s.hullHeat ? 1.5 * cool : 1.5, dt); } /* 0..1: Wandtemperatur 650…1800 K */ if (s.thrMain + s.thrLift > 0.05) this.shake = Math.max(this.shake, 0.05 + 0.09 * Math.max(s.thrMain, s.thrLift));
  }
  private camera(dt: number) {
    const g = this.g, s = g.ship, v = g.view; this.shake = damp(this.shake, 0, 3.2, dt); const t = g.time, k = g.crew && g.crew.heads.boost('cool') > 1 ? this.shake * 0.6 : this.shake; this.shakeOff.set(Math.sin(t * 43.1) + Math.sin(t * 71.7 + 1), Math.sin(t * 51.3 + 2) + Math.sin(t * 83.9), Math.sin(t * 47.7 + 4)).multiplyScalar(k * 0.006);
    this.sway.lerp(_a.copy(this.accel).multiplyScalar(-0.0016).clampLength(0, 0.035), 1 - Math.exp(-4 * dt)); v.fov = g.settings.fov;
    if (this.cam === 'cockpit') { v.near = 0.05; v.pos.copy(this.eye).add(this.shakeOff).add(this.sway).applyQuaternion(s.quat).add(s.pos); v.quat.copy(s.quat).multiply(_q.setFromAxisAngle(_y, this.head.yaw)).multiply(_q.setFromAxisAngle(_x, this.head.pitch)).multiply(_q.setFromAxisAngle(_z, k * 0.0025 * Math.sin(t * 37))); v.focusOn = false; }
    else { v.near = 0.3; const up = _u.copy(s.pos).normalize(); const { yaw, pitch, dist } = this.chase; const near = saturate(1 - s.alt / 4000) * (g.world.ref.landable ? 1 : 0); const base = _q2.copy(s.quat); if (near > 0.01) { const f = _f.set(0, 0, -1).applyQuaternion(s.quat); f.addScaledVector(up, -f.dot(up)); if (f.lengthSq() > 1e-3) base.slerp(lookQuat(f.normalize(), up, _q), near); }
      const q = base.multiply(_q.setFromAxisAngle(_y, yaw)).multiply(_q.setFromAxisAngle(_x, -pitch)); const back = _w.set(0, 0, dist).applyQuaternion(q); v.pos.copy(s.pos).add(back).add(_a.copy(this.shakeOff).multiplyScalar(12)); if (g.terrain && g.surfaceId === g.world.ref.id && s.alt < 3000) { const h = g.terrain.altitude(v.pos); if (h < 1.6) v.pos.addScaledVector(up, 1.6 - h); } v.quat.copy(lookQuat(_f.copy(s.pos).sub(v.pos).addScaledVector(up, near * 1.5).normalize(), _a.set(0, 1, 0).applyQuaternion(q), _q2)); v.focus.copy(s.pos); v.focusOn = true; }
  }
  resetHead() { this.head.yaw = this.head.pitch = 0; }
  /** Schiff frei über einem Ort absetzen (Missionen/Tests) */
  place(lat: Vector3, alt: number, heading = 0) { const g = this.g, s = g.ship, up = lat.clone().normalize(), { east, north } = eastNorth(up); const h = g.terrain && g.surfaceId === g.world.ref.id ? g.terrain.heightAt(up) : 0; s.pos.copy(up).multiplyScalar(g.world.ref.R + h + alt); s.vel.set(0, 0, 0); s.rate.set(0, 0, 0); s.landed = s.decoupled = false; this.setSpeed = 0; lookQuat(north.clone().multiplyScalar(Math.cos(heading)).addScaledVector(east, Math.sin(heading)), up, s.quat); s.alt = alt; }
}
/** Staupunkt-Wärmestrom (W/m²) nach Sutton-Graves: q = k·√ρ·v³ (Nasenradius 1 m). v ist das Tempo ohne Zeitraffer, begrenzt durch die ballistische Abbremsung nach Allen-Eggers (β = 500 kg/m², Eintrittswinkel 17°). */
const MOL: Record<string, number> = { mars: 1.5, venus: 1.5, jupiter: 0.077, saturn: 0.073, uranus: 0.09, neptune: 0.09 };
export function heating(id: string, dens: number, H: number, speed: number, vref: number) { const rho = 1.225 * dens * (MOL[id] ?? 1), v = Math.min(speed, vref * Math.exp((-rho * H) / 300)); return 1.8e-4 * Math.sqrt(rho) * v * v * v; }
const SOI: Record<string, number> = {}; function soi(id: string) { return (SOI[id] ??= id === 'sun' ? 1e14 : (() => { const b = BODY[id], p = BODY[b.parent!]; return Math.max(b.R * 6, b.orbit!.a * Math.pow(b.mu / p.mu, 0.4)); })()); }
const _p2 = new Vector3(), _p3 = new Vector3(), _a = new Vector3(), _u = new Vector3(), _v = new Vector3(), _w = new Vector3(), _f = new Vector3(), _p = new Vector3(), _acc = new Vector3(), _q = new Quaternion(), _q2 = new Quaternion(), _x = new Vector3(1, 0, 0), _y = new Vector3(0, 1, 0), _z = new Vector3(0, 0, 1);
