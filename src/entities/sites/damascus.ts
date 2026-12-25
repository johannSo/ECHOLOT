import { AdditiveBlending, BufferAttribute, BufferGeometry, Color, DoubleSide, Euler, InstancedBufferAttribute, InstancedBufferGeometry, Matrix3, Matrix4, Mesh, MeshStandardMaterial, Object3D, Points, Quaternion, ShaderMaterial, Vector3 } from 'three';
import type { Game } from '../../core/game';
import type { Place } from '../../world/places';
import { LAMP_GLSL, NOISE_GLSL, U } from '../../render/shared';
import { clamp, damp } from '../../core/math';
import { EncFan, pulse, type FanPlacement } from '../creatures';
import { merge, pick, SiteBase } from './common';
import { cliffMaterial, fbm, IceMesh, iceMaterial, lump, noise, Sheet, smooth } from './icekit';
import { SURF_GLSL } from '../../render/terrain';

/** Damaskus-Sulcus auf Enceladus, Polarnacht: begehbare Eisspalte (enc_crevice.glb über einer Geländegrube, siehe places.ts), Dampf aus vier Schloten, Fächerkolonie.
 *  Licht: Saturnschein, die von der Sonne getroffene Fontäne hoch oben (fällt gestreut in den Spalt) und das Leben selbst. api: pulse(voices). */
const C = { x: 70, z: -60 }, ROT = -Math.PI / 4; // Eingang im Südwesten (47 O, 39 N), Boden fällt nach Nordosten
const PUFFS = 150;
/** Reifpolster um die Wurzel eines Fächers: flache, unregelmäßige Kuppe auf der Wand */
function polster(p: Vector3, n: Vector3, R: number, sd: number): BufferGeometry {
  const t = new Vector3(0, 1, 0).cross(n).normalize(), b = new Vector3().crossVectors(n, t), P: number[] = [], N: number[] = [], I: number[] = [], A = 9, K = 3, v = new Vector3(); for (let j = 0; j <= K; j++) for (let i = 0; i < A; i++) { const a = (i / A) * 6.283, f = j / K, h = Math.cos(f * 1.65), w = R * Math.sin(f * 1.65) * (1 + 0.35 * Math.sin(a * 2 + sd) + 0.2 * Math.sin(a * 5 + sd * 3)); v.copy(p).addScaledVector(t, Math.cos(a) * w).addScaledVector(b, Math.sin(a) * w * 1.25).addScaledVector(n, R * 0.62 * h - 0.02); P.push(v.x, v.y, v.z); v.set(0, 0, 0).addScaledVector(t, Math.cos(a) * f).addScaledVector(b, Math.sin(a) * f).addScaledVector(n, 1.15 - f).normalize(); N.push(v.x, v.y, v.z); }
  for (let j = 0; j < K; j++) for (let i = 0; i < A; i++) { const x = j * A + i, y = j * A + ((i + 1) % A); I.push(x, x + A, y, y, x + A, y + A); } const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setAttribute('normal', new BufferAttribute(new Float32Array(N), 3)); g.setIndex(I); return g;
}
/** Firnzunge in der Spalte (Achsen der Spalte: z = längs, Eingang bei +31): sanfte Rampe vom Rand zu einer Kanzel vor der Kolonie, dahinter steiler auf den alten Grund.
 *  y(z) Höhe der Mitte, mid(z) Mitte, side(z,y,x0) Wand links/rechts im alten Modell */
class Firn {
  private T: Float32Array; private R: { z: number; l: number; r: number; c: number }[] = [];
  constructor(col: BufferGeometry) {
    const q = col.index ? col.toNonIndexed() : col; this.T = q.getAttribute('position').array as Float32Array; let c = -1.6; for (let z = 34; z >= -28; z -= 0.8) { let l = -99, r = 99; for (const h of [0.25, 1, 1.8]) { const [a, b] = this.side(z, this.y(z) + h, c); l = Math.max(l, a); r = Math.min(r, b); } l = Math.max(l, c - 2.8); r = Math.min(r, c + 2.8); this.R.push({ z, l, r, c: (l + r) / 2 }); c = (l + r) / 2; }
    const R = this.R, m = R.map((_, i) => { let s = 0, n = 0; for (let k = -2; k <= 2; k++) { const q = R[i + k]; if (q) { s += q.c; n++; } } return s / n; }); R.forEach((q, i) => (q.c = m[i])); }
  y(z: number) { const e = 1.2, a = -(31 - z) * 0.335 + 0.15, b = -9.35 - (3 - z) * 0.05, c = -9.6 + (z + 2.2) * 0.62, sm = (u: number, v: number) => (u + v + Math.sqrt((u - v) * (u - v) + e * 0.05)) / 2, mn = (u: number, v: number) => (u + v - Math.sqrt((u - v) * (u - v) + 0.06)) / 2; return mn(mn(0.12, sm(a, b)), c); }
  mid(z: number) { const i = Math.min(this.R.length - 1.001, Math.max(0, (34 - z) / 0.8)), k = Math.floor(i); return this.R[k].c + (this.R[k + 1].c - this.R[k].c) * (i - k); }
  /** nächste Wand links und rechts von x0 auf der Waagerechten (·, y, z) */
  side(z: number, y: number, x0: number, n?: Vector3[]): [number, number] {
    const T = this.T; let L = -99, R = 99; for (let i = 0; i < T.length; i += 9) { const ay = T[i + 1], az = T[i + 2], py = T[i + 4] - ay, pz = T[i + 5] - az, qy = T[i + 7] - ay, qz = T[i + 8] - az, d = py * qz - qy * pz; if (Math.abs(d) < 1e-9) continue; const u = ((y - ay) * qz - qy * (z - az)) / d, v = (py * (z - az) - (y - ay) * pz) / d; if (u < 0 || v < 0 || u + v > 1) continue;
      const x = T[i] + u * (T[i + 3] - T[i]) + v * (T[i + 6] - T[i]), k = x > x0 ? 1 : 0; if (k ? x >= R : x <= L) continue; if (k) R = x; else L = x; if (n) { const px = T[i + 3] - T[i], qx = T[i + 6] - T[i]; n[k].set(py * qz - pz * qy, pz * qx - px * qz, px * qy - py * qx).normalize(); if ((n[k].x > 0) === (k === 1)) n[k].negate(); } } return [L, R];
  }
}
/** Eiswände der Spalte (Achsen wie Firn): die Grundform folgt dem alten Gang (per Strahl abgetastet, stark geglättet), darauf weiche Wellen, senkrechte Rinnen, flache Simse mit Schnee, runde Lippe, die in den Schnee ringsum ausläuft */
const ZE = -30.5;
class Wand {
  private G: Float32Array[] = []; private n = 45; private m = 24; private z0 = 34; private y0 = -28; private dz = 1.45; private dy = 1.25;
  /** Gelände ohne Grube: g(x, z) in Spaltenachsen */
  constructor(private fi: Firn, private g: (x: number, z: number) => number, private vents: Vector3[]) {
    const { n, m } = this; for (const k of [0, 1]) this.G.push(new Float32Array(n * m).fill(NaN)); for (let i = 0; i < n; i++) { const z = Math.max(-28, this.z0 - i * this.dz), c = fi.mid(z); for (let j = 0; j < m; j++) { const s = fi.side(z, this.y0 + j * this.dy, c); for (const k of [0, 1]) { const w = Math.abs(s[k] - c); if (w < 20) this.G[k][i * m + j] = Math.max(1.1, Math.min(5, w)); } } }
    for (let k = 0; k < 2; k++) { let A = this.G[k]; for (let i = 0; i < n; i++) { let l = NaN; const f = (j: number) => { const q = i * m + j; if (A[q] === A[q]) l = A[q]; else A[q] = l; }; for (let j = 0; j < m; j++) f(j); for (let j = m - 1; j >= 0; j--) f(j); for (let j = 0; j < m; j++) if (A[i * m + j] !== A[i * m + j]) A[i * m + j] = 2; }
      for (let r = 0; r < 3; r++) { const B = A.slice(); for (let i = 0; i < n; i++) for (let j = 0; j < m; j++) { let s = 0, w = 0; for (let a = -1; a <= 1; a++) for (let b = -1; b <= 1; b++) { const u = i + a, v = j + b; if (u < 0 || v < 0 || u >= n || v >= m) continue; const q = (2 - Math.abs(a)) * (2 - Math.abs(b)); s += A[u * m + v] * q; w += q; } B[i * m + j] = s / w; } A = B; } this.G[k] = A; }
  }
  private base(k: number, z: number, y: number) { const { n, m } = this, u = clamp((this.z0 - z) / this.dz, 0, n - 1.001), v = clamp((y - this.y0) / this.dy, 0, m - 1.001), a = Math.floor(u), b = Math.floor(v), f = u - a, h = v - b, A = this.G[k]; return (A[a * m + b] * (1 - h) + A[a * m + b + 1] * h) * (1 - f) + (A[a * m + m + b] * (1 - h) + A[a * m + m + b + 1] * h) * f; }
  /** Nähe zum nächsten Schlot 0…1 */
  vent(x: number, y: number, z: number) { let d = 99; for (const v of this.vents) d = Math.min(d, Math.hypot(x - v.x, (z - v.z), Math.max(0, y - v.y - 1) * 0.35)); return smooth(5.5, 1, d); }
  /** halbe Breite des Gangs auf Seite k (0 links, 1 rechts) */
  w(k: number, z: number, y: number) {
    const s = k * 37 + 5, c = this.fi.mid(z), h = y - this.fi.y(z), b = this.base(k, z, y), vt = this.vent(c, y, z), wob = noise(z / 6, y / 9, s);
    let w = b + 0.45 * noise(z / 6.5, y / 4.5, s + 11) + 0.18 * noise(z / 2.3, y / 2.6, s + 3);
    // Simse: der Dampf hat das Eis in unregelmäßigen Bändern ausgehöhlt
    const t = y / 3.4 + 0.55 * noise(z / 8, y / 7, s + 21) + 0.15 * noise(z / 2, s), q = t - Math.floor(t); w += 0.95 * (smooth(0.62, 0.95, q) - q) * smooth(-0.25, 0.45, noise(z / 7, y / 5, s + 31));
    // Rinnen: runde Kehlen zwischen schmalen Graten, nahe den Schloten tiefer
    const ph = z / 1.35 + 1.1 * wob + 1.5 * noise(z / 4.2, y / 15, s + 43) + 0.3 * noise(z / 1.5, y / 3.0, s + 41), r = Math.sqrt(Math.sin(Math.PI * ph) ** 2 + 0.02), fl = Math.max(0.8 * vt, smooth(0.02, 0.5, noise(z / 7, y / 10, s + 51))); w += (0.03 + 0.30 * fl) * (r - 0.6);
    // Näpfe: weite Hohlkehlen mit stumpfen Graten dort, wo keine Rinnen laufen
    w += (1 - fl) * (0.55 * (Math.sqrt(noise(z / 2.6 + 0.3 * wob, y / 1.7, s + 61) ** 2 + 0.004) - 0.25) + 0.22 * (Math.sqrt(noise(z / 1.0, y / 0.8, s + 63) ** 2 + 0.004) - 0.25));
    // Durchgang bleibt frei; am hinteren Ende laufen die Wände zusammen
    const lo = 1.62 * smooth(-1.6, -0.2, h) * smooth(4.2, 2.6, h) * smooth(-26, -20, z) + 0.5; w = lo + (w - lo + Math.sqrt((w - lo) ** 2 + 0.05)) / 2; return Math.min(5.4, w) * Math.sqrt(smooth(ZE, ZE + 7, z)) * (1 + 0.7 * smooth(30, 36, z)); }
  x(k: number, z: number, y: number) { return this.fi.mid(z) + (k ? 1 : -1) * this.w(k, z, y); }
  normal(k: number, z: number, y: number, out: Vector3) { const e = 0.35, a = (this.w(k, z + e, y) - this.w(k, z - e, y)) / (2 * e), b = (this.w(k, z, y + e) - this.w(k, z, y - e)) / (2 * e), s = k ? 1 : -1; return out.set(-s, b, a).normalize(); }
  /** Schnee ringsum: flacher Wulst entlang der Spalte, außen unter das Gelände */
  top(x: number, z: number) { const c = this.fi.mid(z), e = smooth(39, 32, Math.abs(z)), a = Math.abs(x), l = 0.55 * Math.exp(-(((Math.abs(x - c) - 4.2) / 3.2) ** 2)) * smooth(33, 26, z) + 0.14 * fbm(x / 2.4, z / 2.4, 91, 3) + 0.3 * noise(x / 6, z / 6, 93) * smooth(3, 6, Math.abs(x - c)); return this.g(x, z) + (0.12 + l) * smooth(14.4, 10.5, a) * e - 0.45 * Math.max(smooth(12.6, 14.6, a), 1 - e); }
  sheet(k: number): Sheet {
    const s = k ? 1 : -1, Z: number[] = []; for (let z = 39; z > -39; z -= z > 31 ? 0.8 : z > -13 ? 0.23 : z > ZE ? 0.30 : 0.9) Z.push(z); const NT = 26, NW = 74;
    const col = Z.map((z) => { let y = this.g(this.x(k, z, 0), z) + 0.4, x = this.x(k, z, y); for (let r = 0; r < 3; r++) { y = this.top(x + s * 1.1, z) - 1.0; x = this.x(k, z, y); } return { z, x, y, b: Math.min(this.fi.y(z) - 1.1, y - 0.4) }; });
    // runde Lippe mit Halbmesser R: oben Schnee, dann über die Rundung in die Wand
    const q = new Vector3(); return new Sheet(Z.length, NT + NW, (i, j, p) => { const c = col[i], R = 1.0; if (j < NT) { const t = j / (NT - 1), xo = s * 14.8, xi = c.x + s * 0.02, u = 1 - (1 - t) ** 1.9, x = xo + (xi - xo) * u, d = Math.max(0, Math.abs(x - c.x)), h = d < R ? R - Math.sqrt(R * R - (R - d) ** 2) : 0; p.set(x, this.top(x, c.z) - h, c.z); if (j === NT - 1) p.y = c.y + 0.02; }
      else { const t = (j - NT + 1) / NW, y = c.y + (c.b - c.y) * (t * 0.8 + 0.2 * t * t); this.normal(k, c.z, y, q); const f = 0.06 * fbm(c.z * 1.3, y * 1.1, 71 + k, 3) * smooth(c.y, c.y - 1.2, y); p.set(this.x(k, c.z, y) + q.x * f, y + q.y * f, c.z + q.z * f); } }, k === 1);
  }
  /** Firn: von Wand zu Wand, zu den Rändern angeweht, in der Mitte getreten glatt; B = Brocken [x, z, r], um die der Schnee aufläuft */
  boden(B: number[][]): Sheet {
    const Z: number[] = []; for (let z = 34; z > ZE + 0.3; z -= z > -14 ? 0.24 : 0.42) Z.push(z); const NX = 33, fi = this.fi;
    return new Sheet(Z.length, NX, (i, j, p) => { const z = Z[i], c = fi.mid(z), y = fi.y(z), t = (j / (NX - 1)) * 2 - 1, k = t < 0 ? 0 : 1, w = this.w(k, z, y + 0.3) + 0.45, x = c + t * w, a = Math.abs(x - c), open = smooth(27, 32, z), rand = smooth(0.95, w, a), v = 0.4 + 0.6 * smooth(-0.6, 0.6, noise(z / 3.2, k * 9 + 4)); let h = rand * rand * (0.95 * v * (1 - open) - 0.5 * open) + (0.05 + 0.13 * smooth(0.6, 2, a)) * fbm(x / 1.1, z / 1.4, 17, 3) + 0.05 * noise(x / 0.9 + z * 0.3, z / 0.45, 23) * smooth(0.3, 1.2, a);
      for (const b of B) { const d = Math.hypot(x - b[0], z - b[1]) / b[2]; if (d < 2.2) h += 0.30 * b[2] * smooth(2.2, 0.7, d); } for (const q of this.vents) { const d = Math.hypot(x - q.x, z - q.z); if (d < 2.2) h += 0.34 * Math.exp(-(((d - 0.75) / 0.38) ** 2)) * smooth(0.9, 1.5, a) - 0.4 * smooth(0.6, 0.2, d) * smooth(0.9, 1.5, a); }
      p.set(x, y + h - 0.5 * smooth(32.4, 34, z), z); }, false);
  }
}
/** Fächer: [längs, Wand −1 links / 1 rechts, Höhe über der Kanzel (−9,6 m), Größe]. Große Tiere jenseits der Kanzel, abwechselnd links und rechts, dahinter in die Tiefe gestaffelt; an der Kanzel selbst nur mittlere, die Mitte bleibt frei */
const FANS = [[0.2, 1, 0.9, 1.5], [-2.6, -1, 0.5, 2.0], [-4.6, 1, -0.6, 2.5], [-7.2, -1, 0.9, 2.7], [-8.8, 1, -2.0, 2.1], [-11, 1, 1.5, 2.2], [-12.6, -1, -1.9, 2.5], [-15.5, 1, -0.9, 2.5], [-17.5, -1, 0.7, 2.1], [-19.8, -1, -3.0, 2.3], [-21.5, 1, -2.6, 2.2], [-9.6, -1, -3.2, 1.5], [-14.2, 1, -4.2, 1.7], [-18.5, 1, -5.8, 1.5], [3.0, -1, 1.1, 0.8], [4.6, 1, 1.5, 0.55], [7.2, -1, 1.4, 0.4], [1.9, -1, 2.0, 0.6]] as const;
export default class Damascus extends SiteBase {
  private fan: EncFan | null = null; private wall: { value: number }[] = []; private vap: ShaderMaterial | null = null; private jet: ShaderMaterial | null = null; private big: Vector3[] = []; private voices = 0; private boost = 0; private glow = { value: 0 }; private lum = { value: 0 };
  constructor(g: Game, place: Place) { super(g, place); this.api = { /** die Kolonie schlägt sichtbar mit so vielen Stimmen (0 = Ruhe) */ pulse: (voices = 2) => { this.voices = voices; }, /** Mitte des i-ten großen Fächers, von der Kanzel an gezählt: im gemeinsamen Spiel misst jeder seinen */ fan: (i: number): Vector3 | null => { const f = this.big[i]; return f ? this.toWorld(f.x, f.y, f.z, new Vector3()) : null; } }; }

  async build() {
    const g = this.g, m = await this.model('props/enc_crevice.glb'), M = new Matrix4();
    let s = 0, n = 0; for (const [a, b] of [[-15, 0], [15, 0], [0, 38], [-13, -30], [13, 28], [14, -26], [-14, 20]]) { s += this.ground(C.x + a * Math.cos(ROT) + b * Math.sin(ROT), C.z - a * Math.sin(ROT) + b * Math.cos(ROT)); n++; } const base = s / n - 0.12; // Rand auf Geländehöhe
    M.compose(new Vector3(C.x, base, C.z), new Quaternion().setFromEuler(new Euler(0, ROT, 0)), new Vector3(1, 1, 1)); m.applyMatrix4(M); m.updateMatrixWorld(true);
    const at = (o: Object3D) => new Vector3().setFromMatrixPosition(o.matrixWorld), col = m.getObjectByName('collider') as Mesh, cg = pick(col.geometry, ['position']), fi = new Firn(cg), rot = new Vector3(0, 1, 0), loc = (x: number, y: number, z: number) => new Vector3(x, y, z).applyMatrix4(M);
    const inv = new Matrix4().copy(M).invert(), vl = [0, 1, 2, 3].map((i) => at(m.getObjectByName('vent_' + i)!).applyMatrix4(inv)); for (const v of vl) v.y = Math.max(v.y, fi.y(v.z) - 0.1);
    // Gelände in Spaltenachsen; über der Grube zwischen den Rändern überbrückt
    const cr = Math.cos(ROT), sr = Math.sin(ROT), gl = (x: number, z: number) => this.ground(C.x + x * cr + z * sr, C.z - x * sr + z * cr) - base, gb = (x: number, z: number) => { const e = 13.2; if (Math.abs(x) >= e || Math.abs(z) > 35) return gl(x, z); const t = (x + e) / (2 * e); return gl(-e, z) * (1 - t) + gl(e, z) * t; };
    const W = new Wand(fi, gb, vl);
    // Ansatzstellen der Fächer zuerst: Wand dunkelt dort ab, Reifpolster umschließt den Stiel
    const anc = FANS.map(([z, sd, h, size]) => { const k = sd > 0 ? 1 : 0; return { p: loc(W.x(k, z, h - 9.6), h - 9.6, z), n: W.normal(k, z, h - 9.6, new Vector3()).applyAxisAngle(rot, ROT), size }; }), pl = this.placements(anc); this.big = anc.slice(0, 6).map((f) => f.p.clone().addScaledVector(f.n, 0.45 * f.size));
    // Abgestürzte Brocken: Haufen am Fuß der Wände, die Mitte bleibt frei
    const br: { x: number; z: number; r: number; k: number }[] = []; { let sd = 91; const r = () => ((sd = (sd * 48271) % 2147483647) / 2147483647); for (let i = 0; i < 420; i++) { const k = r() < 0.5 ? 0 : 1, z = 27 - 50 * r(), h = noise(z / 3.5, k * 13 + 2); if (h < -0.15 - 0.3 * r()) continue; const rr = 0.035 + 0.42 * r() ** 5, w = W.w(k, z, fi.y(z) + 0.3), u = Math.max((rr < 0.12 ? 0.3 : 1.0) + rr, w - 0.15 - (rr < 0.12 ? 2.2 : 0.9) * r() ** 1.5); if (u > w + 0.15) continue; br.push({ x: fi.mid(z) + (k ? u : -u), z, r: rr, k }); }
      for (const [u, z, r2] of [[-1.75, -2.3, 0.55], [-2.3, -1.4, 0.35], [1.95, -2.5, 0.6], [2.6, -1.5, 0.4], [1.75, -3.4, 0.3], [2.5, -3.6, 0.45], [-1.8, 9.5, 0.4], [1.9, 14, 0.45]]) br.push({ x: fi.mid(z) + u, z, r: r2, k: u > 0 ? 1 : 0 }); }
    const F0 = W.boden(br.filter((b) => b.r > 0.18).map((b) => [b.x, b.z, b.r])), fy = (x: number, z: number) => { let b = -99, d = 9; for (let q = 0; q < F0.nu * F0.nv; q++) { const e = (F0.P[q * 3] - x) ** 2 + (F0.P[q * 3 + 2] - z) ** 2; if (e < d) { d = e; b = F0.P[q * 3 + 1]; } } return b; };
    // Wände: Reif auf allem Flachen, an der Lippe und um die Schlote
    const small = new Vector3(), decke: Sheet[] = [], wall: BufferGeometry[] = [], frost: BufferGeometry[] = [], hitW: BufferGeometry[] = []; for (const k of [0, 1]) { const S = W.sheet(k).settle(2, 0.45, 0.78, 0.35).shade([1, 3, 8], 1.3); for (let q = 0; q < S.D.length; q++) { const x = S.P[q * 3], y = S.P[q * 3 + 1], z = S.P[q * 3 + 2]; S.D[q] = Math.max(S.D[q], W.vent(x, y, z) * smooth(-0.55, 0.35, noise(z / 1.1, y / 1.6, 7 + k) + 0.5 * S.N[q * 3 + 1] - 0.6 * S.C[q]), 0.85 * smooth(0.25, 0.7, noise(z / 3.1, y / 2.2, 15 + k) - 0.5 * S.C[q])); } { const R = S.strip(0, 36, 0.02); for (let q = 0; q < R.D.length; q++) { const i = q % S.nu, y1 = S.P[(25 * S.nu + i) * 3 + 1]; R.D[q] = smooth(1.5, 0.1, y1 + 0.95 - R.P[q * 3 + 1] - (q < 20 * S.nu ? 9 : 0)) * (q < 36 * S.nu ? 1 : 0); } decke.push(R); }
      for (const p of S.parts(75, [['aO', 1, S.A], ['aF', 1, S.D]])) { wall.push(p.applyMatrix4(M)); hitW.push(p); } }
    const L = [1, 2, 3, 4, 5, 6].map((i) => lump(i)), Ls = [7, 8, 9].map((i) => lump(i, 14, 10, 6)), qe = new Quaternion(); br.forEach((b, i) => { const g = (b.r > 0.2 ? L[i % 6] : Ls[i % 3]).clone(), y = fy(b.x, b.z); small.set(b.r * (0.85 + 0.5 * ((i * 0.37) % 1)), b.r * (0.7 + 0.4 * ((i * 0.61) % 1)), b.r * (0.9 + 0.4 * ((i * 0.83) % 1))); g.applyMatrix4(new Matrix4().compose(new Vector3(b.x, y + small.y * 0.12, b.z), qe.setFromEuler(new Euler(0.5 * Math.sin(i * 3.1), i * 2.4, 0.5 * Math.cos(i * 1.7))), small)); const N = g.getAttribute('normal'), P = g.getAttribute('position'), O = new Float32Array(P.count), D = new Float32Array(P.count); for (let q = 0; q < P.count; q++) { O[q] = 0.45 + 0.55 * smooth(y - 0.05, y + b.r * 0.7, P.getY(q)); D[q] = Math.max(smooth(0.35, 0.8, N.getY(q) + 0.35 * noise(P.getX(q) * 4, P.getY(q) * 4, P.getZ(q) * 4)), smooth(y + 0.22 * b.r, y, P.getY(q))); } g.setAttribute('aO', new BufferAttribute(O, 1)); g.setAttribute('aF', new BufferAttribute(D, 1)); wall.push(g.applyMatrix4(M)); if (b.r > 0.28) hitW.push(g); });
    F0.shade([1, 3], 1.2); { const R = F0.strip(0, F0.nv - 1, 0.02); for (let q = 0; q < R.D.length; q++) R.D[q] = smooth(21, 29, R.P[q * 3 + 2]); decke.push(R); } const fg = F0.parts(1e4, [['aO', 1, F0.A]])[0].applyMatrix4(M); frost.push(fg);
    // Schnee ringsum mit dem Geländeshader: Wulst und Eingang gehen ohne Naht in den Boden über und lösen sich zur Wand hin in Flecken auf
    { const T = this.T!, rm = new Matrix3().setFromMatrix4(new Matrix4().makeRotationFromQuaternion(this.quat)), al = (this.ground(0, 0), T.field.alb); for (const S of decke) { for (let q = 0; q < S.P.length; q += 3) { small.set(S.P[q], S.P[q + 1], S.P[q + 2]).applyMatrix4(M).toArray(S.P, q); small.set(S.N[q], S.N[q + 1], S.N[q + 2]).applyAxisAngle(rot, ROT).toArray(S.N, q); } const { face, extra } = S.ground(T, (x, y, z, o) => this.toWorld(x, y, z, o), () => al * 0.6), mat = this.own(cliffMaterial(T, face, rm, { rand: true })); for (const g of S.parts(1e4, extra)) { const m = new Mesh(this.own(g), mat); m.name = 'schneedecke'; m.receiveShadow = true; m.renderOrder = 5; this.root.add(m); } } }
    for (const f of pl) { const p = polster(f.position, f.normal, 0.09 + 0.10 * f.size, f.position.x * 7.1); p.setAttribute('aO', new BufferAttribute(new Float32Array(p.getAttribute('position').count).fill(1), 1)); frost.push(p); }
    for (const [k, list] of [['wall', wall], ['frost', frost]] as const) { const q0 = this.own(merge(list)); if (k === 'wall') { const P = q0.getAttribute('position'), A = q0.getAttribute('aO').array as Float32Array; for (let i = 0; i < P.count; i++) { let w = 1; for (const f of pl) { const e = Math.hypot(P.getX(i) - f.position.x, P.getY(i) - f.position.y, P.getZ(i) - f.position.z) / (0.35 + 0.35 * f.size); if (e < 1) w = Math.min(w, 0.35 + 0.65 * e); } A[i] *= w; } }
      const q = new Mesh(q0, this.wallMat(base, k === 'frost')); q.name = k; q.castShadow = false; q.receiveShadow = false; this.root.add(q); }
    // Begehbar: Wände und Firn; an großen Fächern in Reichweite je eine Platte, damit niemand im Netz steht
    const hit = (geo: BufferGeometry, name: string, sf: 'ice' | 'snow') => { const c = new Mesh(this.own(geo)); c.visible = false; c.name = name; this.root.add(c); this.solid(c, sf); };
    hit(merge(hitW.map((q) => pick(q, ['position']))), 'crevice_collider', 'ice'); hit(pick(fg, ['position']), 'firn', 'snow');
    // ---- Fächer an den Ankern, dazu Jungtiere daneben ----
    const q = new Vector3(); let sd = 5; const r = () => ((sd = (sd * 48271) % 2147483647) / 2147483647);
    const F = await EncFan.load('/assets/creatures/', g.assets.gltf, { placements: pl, flow: new Vector3(-0.62, 0.38, 0.62), seed: 11 }); this.fan = F; this.own(F); hit(merge(F.boxes(0.9)), 'faecher_collider', 'ice'); this.root.add(F.object); this.shadow(F.object, false, true);
    // ---- Dampf: Schwaden aus den Schloten, Funkeln der Eiskristalle ----
    const vents = vl.map((v) => loc(v.x, v.y, v.z)), path = [0, 1, 2].map((i) => at(m.getObjectByName('path_' + i)!)); this.vapour(vents, base);
    // ---- Eisblöcke um den Eingang, nichts im Weg ----
    const B = new IceMesh(5), e = path[0], dir = new Vector3().subVectors(path[0], path[2]).setY(0).normalize();
    for (let i = 0; i < 260; i++) { // längs der Spalte (lz) dicht am Rand, nach außen rasch weniger
      const lz = -470 + 520 * Math.pow(r(), 0.55), sg = r() < 0.5 ? -1 : 1, lx = sg * ((lz < -40 ? 6 : 10.5) + 26 * r() ** 2.6), x = C.x + lx * cr + lz * sr, z = C.z - lx * sr + lz * cr, w = q.set(x - e.x, 0, z - e.z), along = w.dot(dir), off = Math.sqrt(Math.max(0, w.lengthSq() - along * along)); if ((along > -4 && off < 4.5) || Math.hypot(x, z) < 30) continue;
      const z0 = (0.3 + 3.6 * r() ** 2.8) * (Math.abs(lx) < 18 ? 1 : 0.6); B.block(x, this.ground(x, z), z, z0, { sink: 0.36, tilt: 0.8, cuts: z0 > 1 ? 7 : 4, fresh: 0.25 + 0.5 * r() }); }
    const bm = new Mesh(this.own(B.geometry()), this.own(iceMaterial(this.T!, { old: [0.84, 0.88, 0.92], fresh: [0.42, 0.68, 0.86], frost: [0.93, 0.95, 0.97], stain: [0.90, 0.93, 0.96], k: [0.7, 0.1, 1, 0], sss: 0.7, glint: 1, pit: [this.ground(path[0].x, path[0].z), 0.05] }))); bm.name = 'boulders'; bm.castShadow = false; bm.receiveShadow = true; this.root.add(bm); this.solid(bm, 'ice'); this.clearRocks(0, 0, 26); this.clearRocks(C.x, C.z, 46);
    // ---- Anker ----
    this.setAnchor('landing', 0, 0); this.setAnchorAt('crack', path[0].x, path[0].y + 0.2, path[0].z); const f = loc(fi.mid(-2.6), fi.y(-2.6) + 1.6, -2.6); this.setAnchorAt('fans', f.x, f.y, f.z); // Mitte zwischen den ersten großen Fächern; wer 7 m davor hält, steht am Anfang der Kanzel
  }
  clear() { super.clear(); this.fan = null; this.big = []; this.vap = this.jet = null; this.wall = []; }

  /** je Ansatzstelle ein ausgewachsener Fächer, ein bis zwei Jungtiere dicht daneben */
  private placements(anc: { p: Vector3; n: Vector3; size: number }[]): FanPlacement[] {
    let sd = 5; const r = () => ((sd = (sd * 48271) % 2147483647) / 2147483647), out: FanPlacement[] = [], q = new Vector3();
    anc.forEach(({ p, n, size }, i) => { out.push({ position: p, normal: n, size, variant: (i % 2) as 0 | 1 }); if (size < 1) return; for (let k = 0; k < 1 + (i % 2); k++) { q.set(-n.z, 0, n.x).normalize(); out.push({ position: p.clone().addScaledVector(q, (k ? -1 : 1) * (0.45 + 0.4 * r())).addScaledVector(n, -0.06).add(new Vector3(0, 0.9 * (r() - 0.6), 0)), normal: n, size: 0.35 + 0.45 * r() }); } });
    return out;
  }
  /** Eis der Spalte: hohe, glatte Bruchflächen mit eigener Neigung, verheilte Risse und Schleier in Scheintiefe; Licht fällt oben ein, wird im Eis blau und verliert sich, unten leuchtet nur die Kolonie. frost = Schnee und Reif am Boden */
  private wallMat(base: number, frost: boolean): ShaderMaterial {
    const T = this.T!, ax = new Vector3(Math.sin(ROT), 0, Math.cos(ROT)); this.mid.copy(this.colony(base));
    return this.own(new ShaderMaterial({ name: frost ? 'spalte-reif' : 'spalte-eis', side: DoubleSide, defines: frost ? { FROST: '', BODEN: '1.3' } : { BODEN: '1.' }, uniforms: { ...T.mat.uniforms, uPlanet: U.uPlanet, uBase: { value: base }, uLum: this.lum, uPu: this.glow, uCol0: { value: this.colony(base) }, uAx: { value: ax } },
      vertexShader: `in float aO; out vec3 vRel,vN,vL; out float vO; out vec3 vNl;
#ifndef FROST
in float aF; out float vF;
#endif
void main(){
#ifndef FROST
vF=aF;
#endif
 vRel=(modelMatrix*vec4(position,1.)).xyz; vN=mat3(modelMatrix)*normal; vNl=normal; vL=position; vO=aO; gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.); }`,
      fragmentShader: `#include <common>
in vec3 vRel,vN,vL; in float vO; in vec3 vNl;
#ifndef FROST
in float vF;
#endif
 uniform vec4 uPlanet; uniform highp sampler2DArray uDetA,uDetN; uniform vec3 uSizes,uMeans; uniform float uBase,uLum,uPu,uPix; uniform vec3 uCol0,uAx,uSunDir,uSunColor,uAmbSky,uAmbGround;
${LAMP_GLSL}${NOISE_GLSL}${SURF_GLSL}
float fb(vec3 p){ return vn3(p)*.55+vn3(p*2.3+7.)*.3+vn3(p*5.1+3.)*.15; }
/* flache Näpfe, wie sie strömender Dampf ins Eis zehrt: xy = Neigung, z = 0 Mitte … 1 Grat, w = Zufall */
vec4 napf(vec2 p){ vec2 n=floor(p),f=p-n,g=vec2(0.); float s=0.,m=9.,hh=0.; for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){ vec2 q=vec2(i,j),r=f-q-vec2(h12(n+q),h12(n+q+41.7)); float d=dot(r,r),w=exp(-11.*d); g+=r*w; s+=w; hh+=w*h12(n+q+17.7); m=min(m,d); } s+=1e-5; return vec4(g/s,smoothstep(.12,.55,m),hh/s); }
/* Schar gerader, verheilter Risse */
float naht(vec2 p, vec2 d, float L, float w, float sd){ vec2 g=vec2(-d.y,d.x); float al=dot(p,g), t=dot(p,d)/L+.06*sin(al*1.7/L+sd), i=floor(t), h=h12(vec2(i,sd)), x=abs(t-i-.2-.6*h)*L, on=smoothstep(.45,.55,vn2(vec2(al/(L*1.6)+h*31.,i+sd))), f=fwidth(t)*L+1e-5; return on*smoothstep(w+f,w*.2,x)*min(1.,w*2./f); }
void main(){ vec3 V=normalize(-vRel), up=normalize(vRel-uPlanet.xyz), N0=normalize(vN), nl=normalize(vNl); if(dot(N0,V)<0.&&!gl_FrontFacing){ N0=-N0; nl=-nl; } float dist=length(vRel), px=dist*uPix, d=max(0.,uBase-vL.y); vec2 uv=vec2(dot(vL,uAx),vL.y);
 vec3 T=normalize(cross(up,N0)+vec3(1e-4,0.,2e-4)), B=cross(N0,T); float side=sign(dot(nl,vec3(uAx.z,0.,-uAx.x))), n1=fb(vL*.45), n2=fb(vL*2.2);
 vec3 blue=mix(vec3(.62,.82,.95),vec3(.10,.30,.56),smoothstep(0.,13.,d+4.*(n1-.5))); float open=exp(-d*.115), lum=uLum;
 // Korn: gedreht, damit das Gitter des Rauschens nicht mit den Wänden fluchtet; jede Stufe verschwindet, bevor sie unter zwei Bildpunkte fällt
 vec3 kp=mat3(.80,.36,-.48,-.60,.48,-.64,0.,.80,.60)*vL; float s2=smoothstep(.022,.007,px), s3=smoothstep(.0085,.0028,px), korn=.5+(vn3(kp*3.7)-.5)*.5+(vn3(kp*9.3)-.5)*.6*s2+(vn3(kp*27.)-.5)*.7*s3; vec3 kn=(vec3(vn3(kp*9.),vn3(kp*9.+9.),vn3(kp*9.+17.))-.5)*s2, kf=(vec3(vn3(kp*28.),vn3(kp*28.+9.),vn3(kp*28.+17.))-.5)*s3;
 vec3 alb,N; float gloss=0., thin=0., ve=0.;
#ifdef FROST
 vec3 g3=vec3(vn3(vL*3.1),vn3(vL*3.1+9.),vn3(vL*3.1+17.))-.5, g4=vec3(vn3(vL*17.),vn3(vL*17.+9.),vn3(vL*17.+17.))-.5; float rf=sin(dot(vL.xz,uAx.xz)*5.5+6.*vn3(vL*.8)+3.*vn3(vL*2.3)); N=normalize(N0+g3*.42+g4*.55*smoothstep(22.,3.,dist)+uAx*rf*.10*smoothstep(30.,6.,dist)); N=normalize(N+kf*.6+kn*.35); alb=mix(vec3(.70,.82,.91),vec3(.90,.95,.98),smoothstep(.45,.95,nl.y+(n2-.5)*.7+(n1-.5)*.3)); { // dieselbe Schneetextur wie im Gelände, in zwei Maßstäben und gedreht
  vec2 p1=vL.xz/uSizes.x, p2=mat2(.8,.6,-.6,.8)*vL.xz/(uSizes.x*.37)+.31; vec3 t1=texture(uDetA,vec3(p1,0.)).rgb/uMeans.x, t2=texture(uDetA,vec3(p2,0.)).rgb/uMeans.x; vec2 m1=texture(uDetN,vec3(p1,0.)).xy*2.-1., m2=texture(uDetN,vec3(p2,0.)).xy*2.-1.; alb*=pow(max(t1*.6+t2*.4,.05),vec3(1.5))*(.86+.28*korn); N=normalize(N+vec3(m1.x+m2.x*.8,0.,m1.y+m2.y*.8)*.9); } float kr=smoothstep(.70,.80,vn3(kp*5.3))*smoothstep(.45,.7,vn3(vL*.9+4.))*s2; alb=mix(alb,vec3(.93,.96,.98),kr*.5); thin=.25;
#else
 vec2 q=uv+vec2(side*37.,0.)+.30*vec2(vn2(uv*.5),vn2(uv*.5+7.)); float s1=smoothstep(.16,.04,px);
 vec4 c1=napf(q*vec2(1.15,.62)), c2=napf(q*vec2(3.3,2.1)+9.); float mk=smoothstep(.35,.65,n1+.35*(vn3(vL*.8+5.)-.5));
 N=normalize(N0+(T*c1.x*.55+B*c1.y*.40)*s1*(.35+.65*mk)+(T*c2.x+B*c2.y)*.34*s2*(1.-.6*mk)+(vec3(vn3(vL*1.6),vn3(vL*1.6+9.),vn3(vL*1.6+17.))-.5)*.2+kn*.26+kf*.16);
 // Scheintiefe: Schleier, Blasenzüge und Risse liegen hinter der Fläche und wandern mit dem Blick
 vec3 Vt=vec3(dot(V,T),dot(V,B),max(dot(V,N),.28)); vec2 pr=vec2(Vt.x*side,-Vt.y)/Vt.z; vec2 u1=q-pr*.25, u2=q-pr*.8; float cl=smoothstep(.35,.78,fb(vec3(u2*vec2(.55,.32),side*7.)));
 ve=.55*naht(u1+.35*vec2(vn2(q*.9),vn2(q*.9+5.)),normalize(vec2(.94,.34)),2.7,.014,1.)+.5*naht(u2+.5*vec2(vn2(q*.7+3.),vn2(q*.7+8.)),normalize(vec2(.35,.94)),3.6,.022,4.); ve*=smoothstep(.4,.7,vn3(vL*.55+30.));
 float bl=smoothstep(.62,.80,vn2(u1*vec2(7.,2.2)))*smoothstep(.5,.8,vn3(vL*.7+11.))*s2; // Blasenschnüre
 // Lagen verschieden luftreichen Eises, sehr weich und verworfen
 float la=vn2(vec2(uv.x*.05+side*3.,uv.y*.85+1.6*vn2(uv*.16)+.35*vn2(uv*.9)));
 // klares Eis: dunkel und tief; luftreiches: hell
 float milk=clamp(.10+.42*cl+.34*smoothstep(.35,.8,la)+.18*c1.z*s1+.25*bl,0.,1.); alb=mix(blue*.30,mix(blue,vec3(.86,.93,.98),.5),milk)+ve*.30; alb*=.86+.28*korn; gloss=1.-.75*milk; thin=.35+.65*(1.-milk);
 // Reif: wächst auf Graten, Simsen und um die Schlote; löst sich am Rand in Flecken auf
 vec2 w1=uv/uSizes.x+.17*N0.xz, w2=mat2(.8,.6,-.6,.8)*uv/(uSizes.x*.37)+.31; float tk=dot(texture(uDetA,vec3(w1,0.)).rgb*.55+texture(uDetA,vec3(w2,0.)).rgb*.45,vec3(.3333))/uMeans.x; vec2 mt=texture(uDetN,vec3(w1,0.)).xy+texture(uDetN,vec3(w2,0.)).xy-1.; // Schneetextur auf der Wandebene
 float rk=clamp(korn*.45+.55*(.5+(tk-1.)*1.3),0.,1.), rm=smoothstep(.38,.52,vF*1.05+.75*(rk-.5)+.20*(c1.z-.4)*s1);
 N=normalize(mix(N,normalize(N0+kn*.55+kf*.5+(T*mt.x+B*mt.y)*1.1),rm*.9)); alb=mix(alb,mix(vec3(.50,.71,.87),vec3(.84,.92,.97),.25+.75*rk)*(.55+.45*tk),rm*.92); N=normalize(N+(T*mt.x+B*mt.y)*.16*(1.-rm)); alb*=1.+(tk-1.)*.22*(1.-rm); gloss*=1.-rm; thin=mix(thin,.30,rm); thin*=.75+.6*c1.z*s1;
#endif
 // Reif: oben am Rand und auf allem, was nach oben zeigt

#ifdef FROST
 float fro=1.;
#else
 float fro=max(smoothstep(3.6,.4,d+2.2*(n2-.5)),smoothstep(.40,.75,nl.y+(n2-.5)*.6)*.9); alb=mix(alb,vec3(.88,.93,.97)*(.72+.5*korn),fro); gloss*=1.-fro;
#endif

 float drau=smoothstep(5.5,1.6,d); { // außen: gleicher Schnee wie im Gelände ringsum (Korn, Schollen, blaue Streuung)
  float k=.5*vn3(vL*1.7)+.3*vn3(vL*6.3)*smoothstep(60.,15.,dist)+.2*vn3(vL*23.)*smoothstep(16.,4.,dist); alb*=mix(vec3(1.),vec3(.91,.965,1.04)*(.74+.62*k),drau*fro); N=normalize(N+drau*fro*.4*(vec3(vn3(vL*2.6),vn3(vL*2.6+9.),vn3(vL*2.6+17.))-.5)); }
  float ao=vO; if(dot(N,V)<.03) N=normalize(N+V*(.03-dot(N,V)));
 // Himmel und Fontänenschein durch den Spalt
 float hu=.5+.5*dot(N,up); vec3 sky=(uAmbSky*1.0+lum*vec3(.046,.066,.088)*smoothstep(0.,3.,d))*open*open*1.25; // unten im Eis bleibt es dunkel
 float inn=smoothstep(.5,4.,d); vec3 col=alb*RECIPROCAL_PI*sky*mix(.20+1.55*pow(hu,1.7),skyVis(N,up),drau)*ao*BODEN*mix(1.,.55,smoothstep(.5,3.,d));
 col+=surfBRDF(alb,N,V,uSunDir,vec4(0.,.6,.3,.5))*uSunColor*smoothstep(1.5,0.,d)*smoothstep(-.02,.012,dot(up,uSunDir));
 // Licht, das durch das Eis selbst sickert: oben fast weiß, nach unten tiefblau
 vec3 tr=mix(vec3(.60,.84,1.),vec3(.035,.17,.42),1.-exp(-d*.17)); col+=lum*tr*(.008+.040*thin)*exp(-d*.15)*smoothstep(.4,3.5,d)*(.35+.9*n1)*(1.-.8*fro)*ao;
 // Glanz: der helle Spalt oben spiegelt sich in den glatten Flächen
 { vec3 R=reflect(-V,N); float F=.03+.97*pow(1.-max(dot(N,V),0.),5.); float sl=smoothstep(.35,.95,dot(R,up)); col+=gloss*F*lum*vec3(.70,.86,1.)*(.55*sl*exp(-d*.045)+.02); }
 // Widerschein der Kolonie
 { vec3 q3=vL-uCol0; float r2=dot(q3*vec3(1.,1.3,1.),q3), k=1./(1.+r2*.045); col+=lum*uPu*vec3(.46,.80,.78)*k*inn*(alb*(.11-.05*fro)*(.25+.75*max(0.,dot(N,normalize(uCol0-vL))))+.009*thin)*ao; }
 for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L); if(E.r+E.g+E.b>0.) col+=(surfBRDF(alb,N,V,L,vec4(0.,mix(.22,.8,max(fro,1.-gloss)),.9*gloss+.1,.45))+blue*.030*thin)*E*ao; }
 gl_FragColor=vec4(col,1.); }` }));
  }
  private mid = new Vector3(); private see = new Vector3();
  private colony(base: number) { return new Vector3(2.2, -10.2, -8).applyAxisAngle(new Vector3(0, 1, 0), ROT).add(new Vector3(C.x, base, C.z)); }

  private vapour(vents: Vector3[], base: number) {
    // Schwaden: zur Kamera gedrehte Karten, steigen auf und zerfasern; aSeed = Zufall, aV = Schlot
    const q = new InstancedBufferGeometry(); q.setAttribute('position', new BufferAttribute(new Float32Array([-1, -1, 0, 1, -1, 0, -1, 1, 0, 1, 1, 0]), 3)); q.setIndex([0, 1, 2, 2, 1, 3]); const S = new Float32Array(PUFFS * 4), P = new Float32Array(PUFFS * 3); let s = 77; const r = () => ((s = (s * 48271) % 2147483647) / 2147483647);
    for (let i = 0; i < PUFFS; i++) { const v = vents[i % 4]; S.set([r(), r(), r(), i % 4], i * 4); P.set([v.x, v.y, v.z], i * 3); } q.setAttribute('aS', new InstancedBufferAttribute(S, 4)); q.setAttribute('aP', new InstancedBufferAttribute(P, 3)); q.instanceCount = PUFFS; this.own(q);
    const uni = { uTime: U.uTime, uLum: this.lum, uPu: this.glow, uBase: { value: base }, uSky: U.uAmbSky, uLampPos: U.uLampPos, uLampDir: U.uLampDir, uLampCol: U.uLampCol, uLampCos: U.uLampCos, uCol0: { value: this.colony(base) }, uTint: { value: new Color(0.62, 0.82, 1) } };
    this.vap = this.own(new ShaderMaterial({ name: 'vapour', uniforms: uni, transparent: true, depthWrite: false, blending: AdditiveBlending, vertexShader: `attribute vec4 aS; attribute vec3 aP; uniform float uTime,uBase; varying vec2 vU; varying vec4 vA; varying vec3 vR,vL;
void main(){ float life=17.+9.*aS.y, a=fract(uTime/life+aS.x); float up=28.*a*(.55+.45*a)+2.; vec3 p=aP+vec3(sin(aS.z*40.+a*5.+aS.x*9.)*(.5+1.6*a),up,cos(aS.y*50.+a*4.)*(.5+1.6*a)); float R=(.7+3.4*a)*(.7+.6*aS.z); vec4 w=modelMatrix*vec4(p,1.); vec3 z=normalize(-w.xyz), x=normalize(cross(vec3(viewMatrix[0][1],viewMatrix[1][1],viewMatrix[2][1]),z)), y=cross(z,x); float rot=aS.y*6.28+uTime*.03*(aS.z-.5); vec2 c=vec2(position.x*cos(rot)-position.y*sin(rot),position.x*sin(rot)+position.y*cos(rot)); w.xyz+=(x*c.x+y*c.y)*R; vU=position.xy; vR=w.xyz; vL=p; float dn=length(w.xyz); vA=vec4(smoothstep(0.,.10,a)*smoothstep(1.,.45,a)*smoothstep(1.2,5.,dn)/(1.+a*2.2),aS.x,aS.z,a); gl_Position=projectionMatrix*viewMatrix*w; }`,
      fragmentShader: `varying vec2 vU; varying vec4 vA; varying vec3 vR,vL; uniform float uTime,uLum,uPu,uBase; uniform vec3 uCol0,uTint,uSky;${LAMP_GLSL}${NOISE_GLSL}
void main(){ float r=length(vU); if(r>1.) discard; vec2 q=vU*1.6+vA.yz*17.; float n=vn2(q*1.3+uTime*.05)*.6+vn2(q*3.1-uTime*.07)*.4; float d=smoothstep(1.,.15,r+(n-.5)*.9)*n*vA.x; if(d<.002) discard; float h=uBase-vL.y; vec3 V=normalize(vR);
 vec3 L0=uTint*(uLum*(.034*exp(-max(0.,h)*.085)+.004))+uSky*.25; vec3 k=vL-uCol0; L0+=uLum*uPu*vec3(.34,.78,.72)*.09/(1.+dot(k,k)*.035); vec3 c=L0; for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vR,L); float g=dot(L,-V); c+=E*.05*(.5+.5*g*g)*smoothstep(.4,3.,length(vR)); } gl_FragColor=vec4(c*d,1.); }` }));
    const v = new Mesh(q, this.vap); v.frustumCulled = false; v.renderOrder = 12; v.name = 'vapour'; this.root.add(v);
    // Eiskristalle im Strom und darüber: feine Punkte, die die Lampe und das Fontänenlicht fangen
    const N = 2600, pp = new Float32Array(N * 3), ss = new Float32Array(N * 3); for (let i = 0; i < N; i++) { const a = vents[i % 4], rr = Math.sqrt(r()) * 2.6, t = r() * 6.283; pp.set([a.x + Math.cos(t) * rr, a.y, a.z + Math.sin(t) * rr], i * 3); ss.set([r(), r(), r()], i * 3); } const g2 = this.own(new BufferGeometry()); g2.setAttribute('position', new BufferAttribute(pp, 3)); g2.setAttribute('aS', new BufferAttribute(ss, 3));
    this.jet = this.own(new ShaderMaterial({ name: 'kristalle', uniforms: { ...uni, uPx: { value: 1 } }, transparent: true, depthWrite: false, blending: AdditiveBlending, vertexShader: `attribute vec3 aS; uniform float uTime,uPx,uLum,uBase,uPu; uniform vec3 uSky,uCol0; varying vec3 vC;${LAMP_GLSL}
void main(){ float life=9.+8.*aS.y, a=fract(uTime/life+aS.x); vec3 p=position; p.y+=46.*a*(.4+.6*a); float w=.4+2.2*a; p.x+=sin(aS.z*60.+uTime*.35+a*6.)*w; p.z+=cos(aS.x*70.+uTime*.31+a*5.)*w; vec4 v=modelMatrix*vec4(p,1.); float d=length(v.xyz); float tw=pow(.5+.5*sin(uTime*(3.+5.*aS.z)+aS.x*90.),6.); float sz=(.006+.010*aS.z*aS.z); float px=max(sz*uPx/d,1.1); vec3 c=vec3(.75,.88,1.)*uLum*(.10+.05*step(uBase,p.y)); for(int i=0;i<2;i++){ vec3 L; c+=lampIrradiance(i,v.xyz,L)*.28; } vec3 k=p-uCol0; c+=uLum*uPu*vec3(.4,.8,.62)*.35/(1.+dot(k,k)*.05); float cov=min(1.,sz*uPx/d/px); vC=c*(.25+3.*tw)*cov*cov*smoothstep(0.,.05,a)*smoothstep(1.,.7,a)*smoothstep(.35,1.4,d); gl_Position=projectionMatrix*viewMatrix*v; gl_PointSize=min(px,14.); }`,
      fragmentShader: `varying vec3 vC; void main(){ float r=length(gl_PointCoord-.5)*2.; float a=smoothstep(1.,.2,r); gl_FragColor=vec4(vC*a,1.); }` })); const pts = this.points(g2, this.jet); pts.renderOrder = 13; this.root.add(pts);
  }
  private points(g: BufferGeometry, m: ShaderMaterial) { const p = new Points(g, m); p.frustumCulled = false; p.name = 'kristalle'; return p; }

  late(dt: number) {
    // Weißabgleich der Polarnacht: zum gelblichen Saturnschein kommt das blauweiße Licht der besonnten Fontäne, sonst sähe reiner Schnee wie Beton aus
    { const a = U.uAmbSky.value, k = clamp((38000 - this.toLocal(this.g.view.pos, this.see).length()) / 20000, 0, 1), l = a.r * 0.3 + a.g * 0.55 + a.b * 0.15; a.setRGB(a.r + (l * 0.84 - a.r) * k, a.g + (l * 1.05 - a.g) * k, a.b + (l * 1.17 - a.b) * k); }
    const g = this.g, F = this.fan; if (!F) return; const L = g.pipeline.refLum; const c = this.toLocal(g.view.pos, this.see), far = c.distanceToSquared(this.mid), down = clamp((this.mid.y + 10.2 - c.y) / 5, 0, 1); this.lum.value = L * (0.22 + 0.44 * down); /* das Auge gewöhnt sich erst beim Abstieg an das Dunkel im Eis */ this.boost = damp(this.boost, this.voices > 0 ? 1 : 0, 1.2, dt);
    // Grundton leise, bei pulse() deutlich: Widerschein auf Wand und Dampf läuft mit
    const pu = pulse(g.time, Math.max(1, this.voices)); this.glow.value = (0.10 + pu * (0.35 + 1.15 * this.boost)); F.object.visible = far < 2500; /* von draußen nicht zu sehen */ F.intensity = L * (1.6 + 2.2 * this.boost); F.update(dt, this.ctx(F.object, 2)); if (this.jet) this.jet.uniforms.uPx.value = g.pipeline.h / (2 * Math.tan((g.view.fov * Math.PI) / 360));
  }
}
