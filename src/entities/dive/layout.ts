import { Vector3 } from 'three';
import { clamp, smoothstep } from '../../core/math';
/** Der See unter Conamara. Lokale Koordinaten: X Ost, Y oben (0 = mittlere Eisunterkante), Z Süd, Meter.
 *  Wahre Position für Kamera, Anker und `dive.pos` = lokal + (0, RY, 0): dann zeigt `pos.normalize()` überall senkrecht nach oben, wie auf jedem Körper. */
export const RY = 1.5608e6;
/** Eisdicke bis zum See (m), knapp drei Kilometer */ export const ICE = 2790;
export const LAYER = 3;
export const A = { start: new Vector3(0, 0, 0), graze: new Vector3(46, 0, -196), singer: new Vector3(-30, -27, -452), nereus: new Vector3(120, 0, -914) };
/** Blickpunkt am Wrack: lesbare Seite der Sonde zeigt hierher (+Z der Sonde) */ export const STAGE = new Vector3(115.6, -4.4, -906.6);
/** Weg vom Schacht zum Wrack (x, z) */
export const ROUTE: [number, number][] = [[0, 0], [30, -95], [46, -196], [12, -320], [-30, -452], [2, -575], [58, -695], [90, -808], [120, -914]];
const SEG: number[] = [0]; for (let i = 1; i < ROUTE.length; i++) SEG.push(SEG[i - 1] + Math.hypot(ROUTE[i][0] - ROUTE[i - 1][0], ROUTE[i][1] - ROUTE[i - 1][1])); export const ROUTE_LEN = SEG[SEG.length - 1];
/** Abstand zum Weg und Bogenlänge des nächsten Punkts */
export function nearRoute(x: number, z: number, out = _nr) { out.d = 1e9; for (let i = 1; i < ROUTE.length; i++) { const [ax, az] = ROUTE[i - 1], [bx, bz] = ROUTE[i], ux = bx - ax, uz = bz - az, t = clamp(((x - ax) * ux + (z - az) * uz) / (ux * ux + uz * uz), 0, 1), px = ax + ux * t, pz = az + uz * t, d = Math.hypot(x - px, z - pz); if (d < out.d) { out.d = d; out.x = px; out.z = pz; out.s = SEG[i - 1] + (SEG[i] - SEG[i - 1]) * t; } } return out; }
const _nr = { d: 0, s: 0, x: 0, z: 0 };
export function routeAt(s: number, out: Vector3) { s = clamp(s, 0, ROUTE_LEN); let i = 1; while (i < ROUTE.length - 1 && s > SEG[i]) i++; const t = (s - SEG[i - 1]) / (SEG[i] - SEG[i - 1]); return out.set(ROUTE[i - 1][0] + (ROUTE[i][0] - ROUTE[i - 1][0]) * t, 0, ROUTE[i - 1][1] + (ROUTE[i][1] - ROUTE[i - 1][1]) * t); }

// ---------- Rauschen ----------
const h2 = (x: number, y: number) => { let n = Math.imul(x | 0, 374761393) + Math.imul(y | 0, 668265263); n = Math.imul(n ^ (n >>> 13), 1274126177); return ((n ^ (n >>> 16)) >>> 0) / 4294967296; };
export const hash = h2;
export function vn(x: number, y: number) { const i = Math.floor(x), j = Math.floor(y); let f = x - i, g = y - j; f = f * f * f * (f * (f * 6 - 15) + 10); g = g * g * g * (g * (g * 6 - 15) + 10); const a = h2(i, j), b = h2(i + 1, j), c = h2(i, j + 1), d = h2(i + 1, j + 1); return a + (b - a) * f + (c - a) * g + (a - b - c + d) * f * g; }
export function fbm(x: number, y: number, o: number) { let s = 0, a = 0.5; for (let i = 0; i < o; i++) { s += a * (vn(x, y) * 2 - 1); const t = x * 1.62 + y * 1.18 + 5.3; y = -x * 1.18 + y * 1.62 + 1.7; x = t; a *= 0.5; } return s; }

/** Eisdecke im Großen: Wogen und Kiele von Presseisrücken, die bis 11 m tief hängen */
export function ceilLarge(x: number, z: number): number {
  const calm = smoothstep(9, 42, Math.hypot(x, z)) * smoothstep(12, 46, Math.hypot(x - A.nereus.x, z - A.nereus.z)) * (0.25 + 0.75 * smoothstep(8, 30, Math.hypot(x - A.graze.x, z - A.graze.z)));
  const u = 1.7 * Math.sin(x * 0.031 + 1.3 * Math.sin(z * 0.017)) + 1.4 * Math.sin(z * 0.041 + 0.9 * Math.sin(x * 0.023) + 2) + 1.2 * fbm(x * 0.03 + 7, z * 0.03, 2);
  const w = 5 * fbm(x * 0.02, z * 0.02 + 40, 3), a = Math.abs(Math.sin((x * 0.42 + z * 0.91 + w) * 0.0255 + 0.9 * Math.sin((x * 0.91 - z * 0.42) * 0.012) + 0.6)) / 0.0255, b = Math.abs(Math.sin((x * 0.95 - z * 0.3 + w) * 0.021 + 0.7 * Math.sin(z * 0.011) + 1.1)) / 0.021;
  const kA = Math.exp(-Math.pow(a / 5.5, 1.4)) * (0.35 + 0.65 * vn(x * 0.019 + 3, z * 0.019)), kB = Math.exp(-Math.pow(b / 4.5, 1.4)) * vn(x * 0.017, z * 0.017 + 9);
  const rough = 1 + 0.55 * fbm(x * 0.21, z * 0.21, 3); return calm * (u - (11 * kA + 7 * kB) * rough);
}
/** Relief der Kacheln am Wrack abflachen, damit das Riff im Eis sitzt */
export const tileFlat = (x: number, z: number) => 0.18 + 0.82 * smoothstep(3.4, 10, Math.hypot(x - A.nereus.x, z - A.nereus.z));
/** Grund: am Schacht 125 m unter dem Eis, am Wrack steigt er zur Schlotreihe auf */
export function floorY(x: number, z: number): number {
  const n = Math.hypot(x - A.nereus.x, z - A.nereus.z), s = Math.hypot(x - A.singer.x, z - A.singer.z); const rise = 82 * Math.exp(-((n / 190) ** 2)) + 26 * Math.exp(-((s / 150) ** 2));
  const r = fbm(x * 0.011, z * 0.011 + 21, 3), ridge = 1 - Math.abs(fbm(x * 0.024 + 3, z * 0.024, 3)) * 2.2; return -126 + rise + 9 * r + 3.5 * ridge * ridge + 1.1 * fbm(x * 0.13, z * 0.13, 3);
}
export interface Spire { x: number; z: number; y: number; h: number; r: number; v: number; rot: number }
/** Schlote aus Salz und Mineral, handgesetzt um Weg und Blickachse des Wracks */
export const SPIRES: Spire[] = ([ // x, z relativ zum Wrack, Höhe, Radius
  [-17, -23, 34, 5.2], [9, -31, 29, 4.4], [-33, -13, 26, 4.2], [30, -21, 24, 4.6], [-4, -47, 33, 5.4], [-52, -38, 30, 5], [48, -45, 28, 4.8], [24, 16, 19, 3.6], [-41, 21, 23, 3.9], [-22, 48, 20, 3.4], [-74, 30, 27, 4.4], [-60, 72, 22, 3.8], [6, 62, 18, 3.2], [-30, 96, 21, 3.9], [-98, 92, 26, 4.6], [-128, 118, 20, 3.6], [-66, 138, 23, 4.1], [-140, 176, 22, 4],
] as number[][]).map(([x, z, h, r], i) => { const X = A.nereus.x + x, Z = A.nereus.z + z; return { x: X, z: Z, y: floorY(X, Z) - 1.6, h, r, v: i % 3, rot: i * 2.399 }; });
/** Radius eines Schlots in Höhe y (für Kollision) */ export const spireR = (s: Spire, y: number) => { const t = (y - s.y) / s.h; return t > 1.04 || t < 0 ? 0 : s.r * (0.25 + 0.85 * (1 - t) ** 1.2); };
