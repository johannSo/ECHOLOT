// Hilfen für tests/action_<name>.ts. Eine Testdatei exportiert `tests: Record<string, () => string | void | Promise<string | void>>`; leer = bestanden, Text = Fehler.
import { Quaternion, Vector3 } from 'three';
import { makeGame, init } from './storysim.ts'; import { eastNorth, latLonToDir, lookQuat } from '../src/core/math'; import { PLACE } from '../src/world/places';
export { makeGame, init, Vector3, latLonToDir, eastNorth, PLACE };
const macro = () => new Promise<void>((r) => setImmediate(r));
export const tick = async (g: any, sec: number, dt = 1 / 30, each?: (g: any) => unknown) => { for (let t = 0; t < sec; t += dt) { if (each?.(g)) return true; g.tick(dt); await macro(); } return false; };
/** Spieler zu Fuß an einem Ort: gelandetes Schiff, Figur e/n Meter Ost/Nord daneben. Läuft ohne Handlung */
export async function onFoot(place: string, e = 12, n = 0, o: any = {}) { const g = makeGame(o); await init(g); const P = PLACE[place]; return at(g, P.body, P.lat, P.lon, e, n); }
export async function at(g: any, body: string, lat: number, lon: number, e = 12, n = 0) {
  if (g.world.ref.id !== body) g.setRef(body); const d = latLonToDir(lat, lon), R = g.world.ref.R; g.ship.pos.copy(d).multiplyScalar(R + 3); g.view.pos.copy(g.ship.pos); g.ship.gear = g.ship.gearTarget = 1; g.tick(1 / 30); g.ship.pos.setLength(R + g.terrain.heightAt(d) + 2.95); const { east, north } = eastNorth(d); lookQuat(north, d, g.ship.quat); g.ship.vel.set(0, 0, 0); g.ship.landed = true; g.view.pos.copy(g.ship.pos); await macro();
  const E = g.get('eva'); g.setMode('eva'); E.setPose(off(g, e, n), 0); g.tick(1 / 30); return g; void east;
}
/** Bodenpunkt e/n Meter Ost/Nord vom Schiff */
export function off(g: any, e: number, n: number, h = 0) { const u = g.ship.pos.clone().normalize(), { east, north } = eastNorth(u), R = g.world.ref.R; const d = u.clone().addScaledVector(east, e / R).addScaledVector(north, n / R).normalize(); return d.multiplyScalar(R + g.terrain.heightAt(d) + h); }
/** Blick sofort auf einen wahren Punkt richten (über die Figur, wie mit der Maus) */
export function lookAt(g: any, p: Vector3) { const E = g.get('eva'), d = p.clone().sub(E.eye.lengthSq() ? E.eye : E.pos).normalize(), u = E.pos.clone().normalize(), s = d.dot(u); E.fwd.copy(d).addScaledVector(u, -s).normalize(); E.pitch = Math.asin(Math.max(-1, Math.min(1, s))); }
export const near = (a: number, b: number, eps: number) => Math.abs(a - b) <= eps; void Quaternion;
