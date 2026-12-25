import { Quaternion, Vector3 } from 'three';
import type { Game } from '../core/game'; import type { Body, Figure, Member, ShipPacket } from './types'; import { CARRY, CLIPS } from './types'; import { newSample, type Sample, type Track } from './track';
export const newBody = (): Body => ({ pos: new Vector3(), vel: new Vector3(), up: new Vector3(0, 1, 0), fwd: new Vector3(0, 0, -1), face: new Vector3(0, 0, -1), pitch: 0, grounded: true, footH: 0, lamp: false, visor: false, receiver: false, state: 'ground', clip: null, clipT: 0, gait: { phase: 0, right: 0.5, lope: 0, move: 0, speed: 0, stride: 1.6 }, dive: false });
/** Eigene Figur oder Kapsel nach out schreiben; null = an Bord */
export function readBody(g: Game, out: Body, dt = 0): Body | null {
  const e = g.get('eva'), d = g.get('dive'); out.receiver = !!g.get('receiver')?.on;
  if (g.mode === 'dive' && d) { out.dive = true; out.pos.copy(d.pos); out.vel.copy(d.vel); out.up.set(0, 1, 0); out.fwd.set(0, 0, -1).applyQuaternion(d.quat); out.face.copy(out.fwd); out.pitch = Math.asin(Math.max(-1, Math.min(1, out.fwd.y))); out.lamp = !!d.lamp; out.grounded = false; out.footH = 0; out.state = 'air'; out.clip = null; out.clipT = 0; return out; }
  if (!e?.active) return null; out.dive = false; out.pos.copy(e.pos); out.vel.copy(e.vel); out.up.copy(e.up); out.fwd.copy(e.fwd); out.face.copy(e.face); out.pitch = e.pitch; out.grounded = e.grounded; out.footH = e.footH; out.lamp = e.lamp; out.visor = e.visor; out.state = e.state; if (e.clip !== out.clip) out.clipT = 0; else out.clipT += dt; out.clip = e.clip ?? null; const a = out.gait, b = e.gait; a.phase = b.phase; a.right = b.right; a.lope = b.lope; a.move = b.move; a.speed = b.speed; a.stride = b.stride; return out;
}

// ---------- Figur im Netz (`p`) ----------
const ZERO = new Vector3(), STILL = newBody().gait;
/** eigener Stand für das Paket; an Bord tragen fwd und pitch den Blick des Kopfes in Schiffsachsen. joining = steigt erst ein, zählt noch nicht mit */
export function figureOf(g: Game, m: Member, t: number, joining: boolean): Figure {
  const b = m.body, e = g.get('eva'), cy = Math.cos(m.aim.yaw), cp = Math.cos(m.aim.pitch), fwd = b ? b.fwd : _a.set(-Math.sin(m.aim.yaw) * cp, Math.sin(m.aim.pitch), -cy * cp);
  return { ref: b && !b.dive ? g.world.ref.id : null, dive: !!b?.dive, out: !!b, state: b?.state ?? 'ground', lamp: !!b?.lamp, visor: !!b?.visor, receiver: !!g.get('receiver')?.on, scanning: !!g.get('scan')?.active, locked: !!(b ? e?.locked : g.get('flight')?.locked), menu: m.menu, hidden: m.hidden, loading: joining, backward: !!b && !b.dive && b.vel.dot(b.face) < -0.15, third: !!b && e?.view === 'third', hold: g.input.held('interact') > 0.3, cabin: !b && g.get('flight')?.cam === 'cockpit', away: m.away,
    t, pos: b?.pos ?? ZERO, vel: b?.vel ?? ZERO, fwd, face: b?.face ?? fwd, pitch: b?.pitch ?? m.aim.pitch, gait: b?.gait ?? STILL, footH: b?.footH ?? 0, o2: m.o2, gas: e?.gas ?? 1, clip: b?.clip && CLIPS.includes(b.clip) ? b.clip : null, clipT: Math.min(25, b?.clipT ?? 0), carry: m.carry, station: m.station, beam: m.beam, fill: m.fill, noise: m.noise, level: m.level };
}
export const carried = (n: string | null | undefined) => Math.max(0, CARRY.indexOf((n ?? null) as null)) as Member['carry'];
export const figureSample = (f: Figure): Sample<Figure> => ({ t: f.t, ref: f.out ? (f.dive ? 'dive' : f.ref) : null, pos: f.pos, vel: f.vel, quat: _id, data: f }); const _id = new Quaternion();
/** gezeigten Stand eines anderen nach m schreiben; hier = mein Bezugskörper */
export function showFigure(tr: Track<Figure>, now: number, m: Member, b: Body, here: string): Figure | null {
  if (!tr.at(now, _s)) return null; const A = tr.a!.data!, B = tr.b && tr.b.ref === tr.a!.ref ? tr.b.data! : A, k = tr.k, mix = (x: number, y: number) => x + (y - x) * k; m.o2 = mix(A.o2, B.o2); m.level = mix(A.level, B.level); m.noise = A.noise; const N = tr.last!.data!; m.beam = N.beam; m.fill = N.fill; m.carry = N.carry; m.station = N.station; m.menu = N.menu; m.hidden = N.hidden; m.away = N.away;
  if (!A.out) { m.body = null; _a.copy(A.fwd).lerp(B.fwd, k); m.aim.yaw = Math.atan2(-_a.x, -_a.z); m.aim.pitch = mix(A.pitch, B.pitch); return A; } if (!A.dive && A.ref !== here) { m.body = null; return A; }
  b.dive = A.dive; b.pos.copy(_s.pos); b.vel.copy(_s.vel); if (A.dive) b.up.set(0, 1, 0); else b.up.copy(_s.pos).normalize(); b.fwd.copy(A.fwd).lerp(B.fwd, k); if (b.fwd.lengthSq() < 1e-4) b.fwd.copy(B.fwd); b.fwd.normalize(); b.face.copy(A.face).lerp(B.face, k); if (b.face.lengthSq() < 1e-4) b.face.copy(B.face); b.face.normalize(); b.pitch = mix(A.pitch, B.pitch); b.state = A.state; b.grounded = A.state === 'ground' && !A.dive; b.footH = mix(A.footH, B.footH); b.lamp = A.lamp; b.visor = A.visor; b.receiver = A.receiver; b.clip = A.clip; b.clipT = A.clipT + Math.max(0, _s.t - A.t);
  const a = A.gait, c = B.gait, o = b.gait; let d = c.phase - a.phase; d -= Math.round(d); const h = a.phase + d * k; o.phase = h - Math.floor(h); o.right = mix(a.right, c.right); o.lope = mix(a.lope, c.lope); o.move = mix(a.move, c.move); o.speed = mix(a.speed, c.speed); o.stride = mix(a.stride, c.stride); m.body = b; return A;
}

// ---------- Schiff im Netz (`u`) ----------
export function shipOf(g: Game, t: number, seat: number, seq: number): ShipPacket {
  const s = g.ship, F = g.get('flight'), A = F?.auto; return { ref: g.world.ref.id, landed: s.landed, lights: s.lights, decoupled: s.decoupled, auto: !!A, gearDown: s.gearTarget > 0.5, hatch: s.hatchTarget > 0.5, cockpit: F?.cam === 'cockpit', crashed: !!g.get('story')?.recovering, cruise: g.mode === 'cruise', t, seat, seq, pos: s.pos, vel: s.vel, quat: s.quat, rate: g.mode === 'cruise' ? new Vector3(0, 0, g.get('cruise')?.roll ?? 0) /* unterwegs statt der Drehrate: Rollwinkel um die Bahn */ : s.rate, fuel: s.fuel, throttle: s.throttle, gear: s.gear, thrMain: s.thrMain, thrLift: s.thrLift, rcs: s.rcs, rcsRot: s.rcsRot, shake: F?.shake ?? 0, noise: Math.max(s.thrMain, s.thrLift), autoDist: A?.target ? A.target.distanceTo(s.pos) : 0 };
}
export const shipSample = (u: ShipPacket): Sample<ShipPacket> => ({ t: u.t, ref: u.ref, pos: u.pos, vel: u.landed ? ZERO : u.vel, quat: u.quat, data: u });
/** Der Pilot verstummte im Augenblick des Aufsetzens, dicht über dem Boden und langsam: Hier setzt das Schiff von selbst auf, sonst hinge es, bis er wiederkommt. Sein nächster Stand ist neuer und gilt */
function touch(g: Game, tr: Track<ShipPacket>, now: number) {
  const q = tr.last, u = q?.data, T = g.terrain, s = g.ship; if (!q || !u || u.landed || u.cruise || !T || tr.age(now) < 3 || q.ref !== g.world.ref.id || g.surfaceId !== q.ref || u.vel.length() > 4 || u.gear < 0.95) return;
  const h = Math.min(...s.feet.map((f) => T.altitude(_a.copy(f).applyQuaternion(u.quat).add(u.pos)))); if (h > 1.5) return; s.pos.copy(u.pos); s.quat.copy(u.quat); g.get('flight').settle(); tr.push(shipSample({ ...u, t: u.t + 0.01, landed: true, vel: new Vector3(), rate: new Vector3(), pos: s.pos.clone(), quat: s.quat.clone(), throttle: 0, thrMain: 0, thrLift: 0 }));
}
/** gezeigtes Schiff übernehmen; false = noch nichts da, im Reiseflug (rechnet jeder selbst) oder bei einem anderen Körper, während man draußen ist */
export function showShip(g: Game, tr: Track<ShipPacket>, now: number): boolean {
  touch(g, tr, now); if (!tr.at(now, _s)) return false; const A = tr.a!.data!, B = tr.b && tr.b.ref === tr.a!.ref ? tr.b.data! : A, k = tr.k, s = g.ship, mix = (x: number, y: number) => x + (y - x) * k; if (A.cruise) return false; if (A.ref !== g.world.ref.id) { if (g.mode !== 'flight') return false; g.setRef(A.ref); }
  const L = A.landed && tr.last!.data!.landed && tr.last!.ref === A.ref ? tr.last!.data! : null; /* gelandet: genau der letzte Stand */ if (L) { s.pos.copy(L.pos); s.quat.copy(L.quat); s.vel.set(0, 0, 0); } else { s.pos.copy(_s.pos); s.quat.copy(_s.quat).normalize(); s.vel.copy(A.landed ? ZERO : _s.vel); }
  s.landed = A.landed; s.rate.copy(A.rate).lerp(B.rate, k); s.fuel = mix(A.fuel, B.fuel); s.throttle = mix(A.throttle, B.throttle); s.gear = mix(A.gear, B.gear); s.gearTarget = A.gearDown ? 1 : 0; s.lights = A.lights; s.decoupled = A.decoupled; s.thrMain = mix(A.thrMain, B.thrMain); s.thrLift = mix(A.thrLift, B.thrLift); s.rcs.copy(A.rcs); s.rcsRot.copy(A.rcsRot); s.alt = g.altitude(s.pos); return true;
}
/** Platz übernommen: vom neuesten Stand auf jetzt gerechnet weiterfliegen */
export function takeShip(g: Game, tr: Track<ShipPacket>, now: number) { const L = tr.last?.data, s = g.ship; if (!L || L.cruise || L.ref !== g.world.ref.id || g.mode === 'cruise') return; s.pos.copy(L.pos); s.quat.copy(L.quat); s.vel.copy(L.landed ? ZERO : L.vel); if (!L.landed) s.pos.addScaledVector(L.vel, Math.max(0, Math.min(0.5, now - L.t))); s.landed = L.landed; s.rate.copy(L.rate); s.gear = L.gear; s.gearTarget = L.gearDown ? 1 : 0; s.fuel = L.fuel; s.lights = L.lights; s.decoupled = L.decoupled; }
const _s = newSample(), _a = new Vector3();
