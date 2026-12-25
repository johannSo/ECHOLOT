import { dec, L, LOCALE } from './i18n';
import { Quaternion, Vector3 } from 'three';
export const DEG = Math.PI / 180;
export const clamp = (x: number, a: number, b: number) => (x < a ? a : x > b ? b : x);
export const lerp = (a: number, b: number, t: number) => a + (b - a) * t;
export const saturate = (x: number) => clamp(x, 0, 1);
export const smoothstep = (a: number, b: number, x: number) => { const t = saturate((x - a) / (b - a)); return t * t * (3 - 2 * t); };
/** Bildratenunabhängiges Annähern: rate = 1/Zeitkonstante. */
export const damp = (a: number, b: number, rate: number, dt: number) => lerp(a, b, 1 - Math.exp(-rate * dt));
export const dampVec = (a: Vector3, b: Vector3, rate: number, dt: number) => a.lerp(b, 1 - Math.exp(-rate * dt));
export const wrapPi = (a: number) => { a = (a + Math.PI) % (2 * Math.PI); return (a < 0 ? a + 2 * Math.PI : a) - Math.PI; };

/** Länge/Breite (Grad, Ost positiv) → Einheitsvektor in körperfesten Achsen (Y Nord, X = 0°/0°, Z = −90°E). */
export function latLonToDir(lat: number, lon: number, out = new Vector3()): Vector3 {
  const f = lat * DEG, l = lon * DEG, c = Math.cos(f);
  return out.set(c * Math.cos(l), Math.sin(f), -c * Math.sin(l));
}
export function dirToLatLon(d: Vector3): { lat: number; lon: number } {
  const r = d.length();
  return { lat: Math.asin(clamp(d.y / r, -1, 1)) / DEG, lon: Math.atan2(-d.z, d.x) / DEG };
}
/** Lokale Ost/Nord-Richtungen zu einem Up-Vektor. */
export function eastNorth(up: Vector3, east = new Vector3(), north = new Vector3()) {
  east.set(up.z, 0, -up.x);
  if (east.lengthSq() < 1e-12) east.set(1, 0, 0);
  east.normalize();
  north.crossVectors(up, east).normalize();
  return { east, north };
}
/** Quaternion: Blick (−Z) entlang fwd, Y möglichst up. */
export function lookQuat(fwd: Vector3, up: Vector3, out = new Quaternion()): Quaternion {
  const z = _a.copy(fwd).negate().normalize();
  const x = _b.crossVectors(up, z);
  if (x.lengthSq() < 1e-10) x.crossVectors(Math.abs(z.y) < 0.9 ? _y : _x, z);
  x.normalize();
  const y = _c.crossVectors(z, x);
  const m00 = x.x, m10 = x.y, m20 = x.z, m01 = y.x, m11 = y.y, m21 = y.z, m02 = z.x, m12 = z.y, m22 = z.z;
  const t = m00 + m11 + m22;
  if (t > 0) { const s = 0.5 / Math.sqrt(t + 1); out.set((m21 - m12) * s, (m02 - m20) * s, (m10 - m01) * s, 0.25 / s); }
  else if (m00 > m11 && m00 > m22) { const s = 2 * Math.sqrt(1 + m00 - m11 - m22); out.set(0.25 * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s); }
  else if (m11 > m22) { const s = 2 * Math.sqrt(1 + m11 - m00 - m22); out.set((m01 + m10) / s, 0.25 * s, (m12 + m21) / s, (m02 - m20) / s); }
  else { const s = 2 * Math.sqrt(1 + m22 - m00 - m11); out.set((m02 + m20) / s, (m12 + m21) / s, 0.25 * s, (m10 - m01) / s); }
  return out.normalize();
}
const _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _y = new Vector3(0, 1, 0), _x = new Vector3(1, 0, 0);

export function fmtDist(m: number): string {
  const a = Math.abs(m);
  if (a < 1000) return `${dec(m, a < 10 ? 1 : 0)} m`;
  if (a < 1e6) return `${dec(m / 1e3, a < 1e5 ? 1 : 0)} km`;
  if (a < 1e9) return `${Math.round(m / 1e3).toLocaleString(LOCALE)} km`;
  if (a < 7.5e9) return `${dec(m / 1e9, 2)} ${L('Mio. km', 'M km')}`;
  if (a > 1e15) return `${dec(m / 9.4607e15, a < 9.4607e16 ? 1 : 0)} ${L('Lichtjahre', 'light years')}`;
  return `${dec(m / 1.495978707e11, 2)} ${L('AE', 'AU')}`;
}
export function fmtSpeed(v: number): string {
  const a = Math.abs(v);
  if (a < 1000) return `${dec(v, a < 10 ? 1 : 0)} m/s`;
  return `${dec(v / 1000, a < 1e5 ? 2 : 0)} km/s`;
}
