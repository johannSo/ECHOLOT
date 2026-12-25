/** Höhenfunktion der Himmelskörper: echtes DEM + lokale Ausschnitte + physikalisch motivierte Feinstruktur.
 *  Reines JS ohne three, läuft identisch im Terrain-Worker und im Hauptthread (Kollision). Neben der Höhe liefert sie Begleitkanäle
 *  (alb: hell/dunkel −1…1, rock: Blockreichtum 0…1), damit Farbe, Relief und Geröll zusammenpassen. */
import type { BodyDef } from './bodies';
type Style = NonNullable<BodyDef['style']>;
export interface GridData { w: number; h: number; data: Int16Array; scale: number; offset: number }
export interface SiteData { name: string; lat: number; lon: number; sizeMeters: number; res: number; data: Int16Array; scale: number; offset: number; roughness?: number }
/** Eingeebnete Bereiche (Stationen, Schauplätze). lat/lon in Grad, r0 voll eben, r1 Übergang */
export interface Pad { lat: number; lon: number; r0: number; r1: number; raise?: number; rough?: number;
  /** additiv: hebt/senkt das Gelände um `raise` statt es einzuebnen (Hügel hinter einem Felsen, Grube unter einer Spalte). Grundform: Kreis oder Rechteck mit halben Kanten hx/hz (m, um rot im Uhrzeigersinn gedreht), Rand fällt zwischen r0 und r1 m Abstand ab; off = Versatz [Ost, Nord] in m */ add?: boolean; hx?: number; hz?: number; rot?: number; off?: [number, number]; /** Randbreite auf der „Süd"-Seite (−hz, vor der Drehung), wenn steiler/flacher als r1 */ front?: number; /** Zerfransung des Rands 0…1 */ jag?: number; /** additiv: verschiebt den Helligkeitskanal (−1…1) bis zum albR-fachen Rand; rag = Kante unregelmäßig um so viele Meter versetzt */ alb?: number; albR?: number; rag?: number; /** additiv: statt einer glatten Stufe ein Netz geschlossener Rücken (Kantalupe) mit dieser Maschenweite (m), raise = Rückenhöhe */ cell?: number }
export interface HeightInit { id: string; style: Style; R: number; global: GridData; sites: SiteData[]; pads: Pad[]; seaLevel?: number }

// ---------- Hash & Rauschen ----------
export function hash3(x: number, y: number, z: number, s: number): number {
  let h = Math.imul(x | 0, 0x27d4eb2d) ^ Math.imul(y | 0, 0x165667b1) ^ Math.imul(z | 0, 0x9e3779b1) ^ Math.imul(s | 0, 0x85ebca6b);
  h = Math.imul(h ^ (h >>> 15), 0x2c1b3c6d); h = Math.imul(h ^ (h >>> 12), 0x297a2d39); return (h ^ (h >>> 15)) >>> 0;
}
const GX = new Float64Array(64), GY = new Float64Array(64), GZ = new Float64Array(64);
for (let i = 0; i < 64; i++) { const z = 1 - (2 * i + 1) / 64, r = Math.sqrt(1 - z * z), a = i * 2.399963229728653; GX[i] = r * Math.cos(a); GY[i] = r * Math.sin(a); GZ[i] = z; }
/** Gradientenrauschen ~[-1,1], C2. Merkt sich die acht Gradienten der letzten Zelle: aufeinanderfolgende Proben sind fast geschenkt. */
class Noise {
  private xi = NaN; private yi = NaN; private zi = NaN; private g = new Float64Array(24); private s: number;
  constructor(s: number) { this.s = s; }
  at(x: number, y: number, z: number): number {
    const xi = Math.floor(x), yi = Math.floor(y), zi = Math.floor(z), g = this.g;
    if (xi !== this.xi || yi !== this.yi || zi !== this.zi) { this.xi = xi; this.yi = yi; this.zi = zi; for (let i = 0, o = 0; i < 8; i++, o += 3) { const a = hash3(xi + (i & 1), yi + ((i >> 1) & 1), zi + (i >> 2), this.s) & 63; g[o] = GX[a]; g[o + 1] = GY[a]; g[o + 2] = GZ[a]; } }
    const fx = x - xi, fy = y - yi, fz = z - zi, ex = fx - 1, ey = fy - 1, ez = fz - 1;
    const u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fy * fy * fy * (fy * (fy * 6 - 15) + 10), w = fz * fz * fz * (fz * (fz * 6 - 15) + 10);
    const a = g[0] * fx + g[1] * fy + g[2] * fz, b = g[3] * ex + g[4] * fy + g[5] * fz, c = g[6] * fx + g[7] * ey + g[8] * fz, d = g[9] * ex + g[10] * ey + g[11] * fz;
    const e = g[12] * fx + g[13] * fy + g[14] * ez, f = g[15] * ex + g[16] * fy + g[17] * ez, h = g[18] * fx + g[19] * ey + g[20] * ez, k = g[21] * ex + g[22] * ey + g[23] * ez;
    const p = a + u * (b - a), q = c + u * (d - c), r = e + u * (f - e), t = h + u * (k - h), m = p + v * (q - p), n = r + v * (t - r); return (m + w * (n - m)) * 1.55;
  }
}
const shared = new Map<number, Noise>();
/** bequeme Einzelauswertung (Requisiten, Streuung) */
export function noise3(x: number, y: number, z: number, s = 0): number { let n = shared.get(s); if (!n) shared.set(s, (n = new Noise(s))); return n.at(x, y, z); }
const sstep = (a: number, b: number, x: number) => { let t = (x - a) / (b - a); t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); };
const clamp01 = (x: number) => (x < 0 ? 0 : x > 1 ? 1 : x);
/** weiches Minimum/Maximum: rundet Kraterränder und Böden entsprechend dem Alter */
const smin = (a: number, b: number, k: number) => { const d = k - Math.abs(a - b); return (a < b ? a : b) - (d > 0 ? (d * d) / (4 * k) : 0); };
const smax = (a: number, b: number, k: number) => -smin(-a, -b, k);

// Begleitkanäle der letzten Auswertung (Modulvariablen statt Objekte: heißer Pfad)
let ALB = 0, ROCK = 0; /** Rauigkeitsaufschlag frischer Kraterwände, je Oktave (nur Wellen kleiner als der Krater) */ const WALL = new Float64Array(24);

// ---------- Krater ----------
interface Crater { x: number; y: number; z: number; ax: number; ay: number; az: number; bx: number; by: number; bz: number; r: number; dep: number; rim: number; k: number; fr: number; complex: boolean; ray: number; n1: number; n2: number; a2: number; b2: number; a3: number; b3: number; a5: number; b5: number; ph: number }
type CraterMode = 'crater' | 'ray' | 'secondary' | 'patera' | 'knob' | 'dimple' | 'fahne';
interface LayerOpt { mode: CraterMode; cell: number; prob: number; rmin: number; rmax: number; qm: number; dD: number; fresh: number; seed: number; R: number; /** Durchmesser, ab dem Krater komplex werden (flacher Boden, Terrassen, Zentralberg) */ dc: number; albedo: number; /** feste Ausrichtung (Azimut in rad, wohin die Fahnen wehen) */ az?: number; mask?: { l: number; lo: number; hi: number } }
/** Krater einer Größenklasse in einem 3D-Zellgitter; Mittelpunkte werden auf die Kugel projiziert, dadurch exakt und überall nahtlos */
class CraterLayer {
  o: LayerOpt; private list: Crater[] = []; private kx = NaN; private ky = NaN; private kz = NaN; private ck = new Int32Array(128 * 3).fill(0x7fffffff); private cc: (Crater | null)[] = new Array(128).fill(null); private mask: Noise | null; private q2m: number; /** erste Oktave unterhalb der Kratergröße */ oct = 23;
  constructor(o: LayerOpt) { this.o = o; this.mask = o.mask ? new Noise(o.seed ^ 0x3c3c) : null; this.q2m = o.qm * o.qm; }
  private make(ix: number, iy: number, iz: number): Crater | null {
    const o = this.o, c = o.cell, h = hash3(ix, iy, iz, o.seed); if ((h & 1023) / 1023 > o.prob) return null; const h2 = hash3(iz, ix, iy, o.seed ^ 0x55aa), h3 = hash3(iy, iz, ix, o.seed ^ 0x1234);
    const x = (ix + 0.3 + 0.4 * ((h2 & 1023) / 1023)) * c, y = (iy + 0.3 + 0.4 * (((h2 >>> 10) & 1023) / 1023)) * c, z = (iz + 0.3 + 0.4 * (((h2 >>> 20) & 1023) / 1023)) * c, l = Math.sqrt(x * x + y * y + z * z); if (Math.abs(l - o.R) > c * 0.3) return null;
    if (this.mask) { const m = o.mask!; if ((h3 & 255) / 255 > sstep(m.lo, m.hi, this.mask.at(x / m.l, y / m.l, z / m.l))) return null; }
    // lokales Dreibein (a,b) mit zufälliger Drehung
    const ux = x / l, uy = y / l, uz = z / l; let ex = -uz, ez = ux, n = Math.hypot(ex, ez); if (n < 1e-3) { ex = 1; ez = 0; n = 1; } ex /= n; ez /= n; const fx = uy * ez, fy = uz * ex - ux * ez, fz = -uy * ex, an = o.az !== undefined ? Math.atan2(-Math.cos(o.az), -Math.sin(o.az)) + (((h3 >>> 8) & 1023) / 1023 - 0.5) * 0.35 : ((h3 >>> 8) & 1023) / 1023 * 6.2832, ca = Math.cos(an), sa = Math.sin(an);
    const t = ((h >>> 10) & 1023) / 1023, age = ((h >>> 20) & 1023) / 1023, q = o.rmin / o.rmax, r = (o.rmin / Math.sqrt(1 - t * (1 - q * q))) * c, D = 2 * r, el = o.mode === 'secondary' ? 1.35 : 1 + 0.04 * ca, big = o.mode === 'patera' ? 2.6 : 1;
    const complex = D > o.dc, fr = o.mode === 'ray' ? 0.75 + 0.25 * age : Math.pow(age, o.fresh); let dD = o.dD * (0.16 + 0.84 * fr) * (D < 60 ? 0.6 + (0.4 * D) / 60 : 1); if (complex) dD *= Math.pow(o.dc / D, 0.62) * 0.8;
    const dep = D * dD, rim = dep * (0.1 + 0.14 * fr), soft = 1 - fr, S = (k: number) => (((hash3(ix + k, iy, iz, o.seed ^ 77) & 1023) / 511.5) - 1) * big;
    return { x: ux * o.R, y: uy * o.R, z: uz * o.R, ax: (ex * ca + fx * sa) / (r * el), ay: (fy * sa) / (r * el), az: (ez * ca + fz * sa) / (r * el), bx: ((fx * ca - ex * sa) / r) * el, by: ((fy * ca) / r) * el, bz: ((fz * ca - ez * sa) / r) * el, r, dep, rim, k: (dep + rim) * (0.05 + 0.85 * soft * soft), fr, complex, ray: 0.15 + 0.85 * (((h3 >>> 18) & 255) / 255) ** 2, n1: 2 + (h2 % 5), n2: 6 + ((h2 >>> 4) % 7), a2: S(1) * 0.05, b2: S(2) * 0.05, a3: S(3) * 0.045, b3: S(4) * 0.045, a5: S(5) * 0.028, b5: S(6) * 0.028, ph: an * 7 };
  }
  /** Beitrag in m; amp dämpft (Überblendung/Ausschnitte) */
  eval(px: number, py: number, pz: number, amp: number): number {
    const o = this.o, c = o.cell, qx = Math.floor(px / c - 0.5), qy = Math.floor(py / c - 0.5), qz = Math.floor(pz / c - 0.5), L = this.list;
    if (qx !== this.kx || qy !== this.ky || qz !== this.kz) {
      this.kx = qx; this.ky = qy; this.kz = qz; L.length = 0; const K = this.ck;
      for (let i = 0; i < 8; i++) { const ix = qx + (i & 1), iy = qy + ((i >> 1) & 1), iz = qz + (i >> 2), s = (Math.imul(ix, 73) ^ Math.imul(iy, 149) ^ Math.imul(iz, 37)) & 127, s3 = s * 3; let k: Crater | null;
        if (K[s3] === ix && K[s3 + 1] === iy && K[s3 + 2] === iz) k = this.cc[s]; else { k = this.cc[s] = this.make(ix, iy, iz); K[s3] = ix; K[s3 + 1] = iy; K[s3 + 2] = iz; }
        if (k) L.push(k); }
    }
    let s = 0; const mode = o.mode;
    for (let i = 0; i < L.length; i++) {
      const k = L[i], dx = px - k.x, dy = py - k.y, dz = pz - k.z, X = dx * k.ax + dy * k.ay + dz * k.az, Y = dx * k.bx + dy * k.by + dz * k.bz, q0 = X * X + Y * Y; if (q0 > this.q2m) continue;
      if (mode === 'fahne') { // Fontänenruß: schmal und kräftig am Fuß (X = −0,9), im Wind breiter und blasser. Nur Farbe, keine Höhe
        const u = (X + 0.9) / 1.8; if (u < -0.06 || u > 1) continue; const f = 5 / k.r, n = noise3(px * f, py * f, pz * f, 61) + 0.5 * noise3(px * f * 2.7, py * f * 2.7, pz * f * 2.7, 62), w = 0.05 + 0.2 * Math.max(0, u) * (0.6 + 0.8 * k.fr), v = Math.abs(Y + 0.07 * Math.sin(u * 5 + k.ph) * u + 0.045 * n) / w; if (v < 1.5) ALB -= o.albedo * amp * (0.55 + 0.45 * k.fr) * sstep(1.4, 0.35, v + 0.5 * n) * sstep(-0.06, 0.03, u) * Math.pow(1 - Math.max(0, u), 0.8); continue; }
      let q = Math.sqrt(q0); const iq = 1 / (q + 1e-6), c1 = X * iq, s1 = Y * iq, c2 = c1 * c1 - s1 * s1, s2 = 2 * c1 * s1, c3 = c2 * c1 - s2 * s1, s3 = s2 * c1 + c2 * s1, c5 = c3 * c2 - s3 * s2, s5 = s3 * c2 + c3 * s2;
      const w5 = k.a5 * c5 + k.b5 * s5, irr = k.a2 * c2 + k.b2 * s2 + k.a3 * c3 + k.b3 * s3 + w5; q /= 1 + irr * (q < 1.2 ? 1 : Math.max(0, 1 - (q - 1.2) / (o.qm - 1.2))); if (q >= o.qm) continue; const q2 = q * q, t = (o.qm - q) / (o.qm - 1);
      if (mode === 'knob') { const g = 1 - q2 / (o.qm * o.qm); s += k.dep * g * g * g * (1 + 3 * irr * Math.min(1, q * 1.5)); ALB += o.albedo * amp * g * g * (0.4 + 0.6 * k.fr); ROCK += 0.4 * amp * g; continue; }
      if (mode === 'patera') { const e = sstep(0.8, 1.02, q); s += -k.dep * (1 - e) - k.dep * 0.18 * sstep(0.62, 0.55, q); const g = q > 1 ? t * t : 0; ALB += amp * (q < 1 ? -0.95 * (1 - e) : 0.4 * g); continue; }
      if (mode === 'dimple') { const g = q < 1 ? (1 - q2) * (1 - q2) : 0, e = (q - 1.02) / 0.2; s += -k.dep * g + k.dep * 0.35 * Math.exp(-e * e) * Math.min(1, t * 3); if (o.albedo) ALB += o.albedo * amp * (0.5 * Math.exp(-e * e) * Math.min(1, t * 3) - 0.6 * g); continue; }
      let inner: number;
      if (k.complex) { let u = clamp01((q - 0.42) / 0.58); u += 0.05 * Math.sin(u * 12.57 + 14 * irr) * Math.min(1, u * 4) * (1 - u) * (1 + 12 * w5); inner = -k.dep + (k.dep + k.rim) * u * Math.sqrt(Math.max(0, u)) + (q > 1 ? (q - 1) * k.dep * 3 : 0) + k.dep * 0.4 * Math.exp(-q2 * 55) * (1 + 5 * irr * Math.min(1, q * 4)); }
      else inner = smax(-k.dep + (k.dep + k.rim) * q2, -k.dep * 0.9, k.dep * 0.35);
      let h = inner; if (q > 0.45) { const outer = ((k.rim * t * t) / (q * q2)) * (1 + 9 * w5 * (q > 1 ? 1 : 0)); h = smin(inner, outer, k.k); }
      s += h; const fr = k.fr, wall = q < 1 ? q2 : t * t;
      if (fr > 0.35) { const f = (fr - 0.35) / 0.65 * amp; if (f * wall > WALL[this.oct]) WALL[this.oct] = f * wall; ROCK += f * f * wall * (mode === 'ray' ? 1.1 : 0.7);
        if (mode === 'ray') { const th = Math.atan2(Y, X), a = Math.sin(th * k.n1 + k.ph) + 0.8 * Math.sin(th * k.n2 - k.ph * 1.7) + 0.7 * Math.sin(th * (k.n1 + k.n2 + 3) + k.ph * 3.1), ry = clamp01(0.38 + a * 0.36); ALB += o.albedo * f * k.ray * (q < 1.1 ? 0.95 : t * Math.sqrt(t) * (0.2 + 1.1 * ry * ry)); }
        else ALB += o.albedo * f * f * f * (q < 1 ? 0.55 : 0.5 * t * t) * (1 + 6 * w5); }
      else ALB -= o.albedo * 0.12 * amp * (q < 1 ? 1 - q2 : 0);
    }
    return s * amp;
  }
}
// ---------- Linienscharen (Rücken, Brüche, Furchen) ----------
/** Ebenenschnitte durch die Kugel: lange, leicht geschwungene Linien; je Zelle höchstens eine mit zufälliger Lage */
class Lines {
  private wx: number; private wy: number; private wz: number; private n: Noise; private m: Noise; private S: number; L: number; warp: number; prob: number; /** vorzeichenbehafteter Abstand (m) */ d = 0; /** Stärke 0…1 entlang der Linie */ a = 0; /** Zufallszahl der Linie */ h = 0;
  constructor(S: number, L: number, warp: number, prob: number) { const a = ((hash3(S, 1, 2, 3) & 1023) / 1023) * 6.2832, z = ((hash3(S, 4, 5, 6) & 1023) / 1023) * 1.7 - 0.85, r = Math.sqrt(1 - z * z); this.wx = r * Math.cos(a); this.wz = r * Math.sin(a); this.wy = z; this.S = S; this.L = L; this.warp = warp; this.prob = prob; this.n = new Noise(S + 11); this.m = new Noise(S + 12); }
  at(px: number, py: number, pz: number, R: number): boolean {
    const L = this.L, s0 = px * this.wx + py * this.wy + pz * this.wz, c = s0 / R, t = Math.sqrt(Math.max(0, 1 - c * c)); if (t < 0.45) return false; const q = 1 / (L * 3.4), s = s0 / L + this.warp * this.n.at(px * q, py * q, pz * q), i = Math.floor(s), h = hash3(i, 5, 9, this.S); this.h = ((h >>> 10) & 1023) / 1023;
    if ((h & 1023) / 1023 > this.prob) return false; this.d = ((s - i - (0.3 + 0.4 * ((h >>> 20) / 4095))) * L) / t; const e = 1 / (L * 7), o = i * 3.7; this.a = sstep(-0.35, 0.05, this.m.at(px * e + o, py * e, pz * e - o)) * sstep(0.45, 0.6, t); return this.a > 0;
  }
}
interface StyleCfg { /** Amplitude bei 100 m Wellenlänge */ amp100: number; hurst: number; l0: number; craters: number; dD: number; fresh: number; dc: number; rays: number; secondary: number; /** Albedofleckung */ mot: number; cAlb: number; minCrater: number; /** Faktor der Grundwellen unter ~400 m: eingeschlagene Böden sind zwischen den Kratern glatt */ fine?: number }
const CFG: Record<Style, StyleCfg> = {
  moon: { amp100: 1.6, hurst: 0.9, l0: 5200, craters: 0.62, dD: 0.2, fresh: 2.6, dc: 15000, rays: 0.3, secondary: 0.7, mot: 0.1, cAlb: 1, minCrater: 2.6, fine: 0.45 },
  mercury: { amp100: 1.7, hurst: 0.9, l0: 5200, craters: 0.6, dD: 0.19, fresh: 2.4, dc: 10000, rays: 0.34, secondary: 0.8, mot: 0.12, cAlb: 1, minCrater: 2.6, fine: 0.45 },
  callisto: { amp100: 1.5, hurst: 0.9, l0: 6000, craters: 0.34, dD: 0.15, fresh: 2.6, dc: 3000, rays: 0.12, secondary: 0.3, mot: 0.18, cAlb: 0.9, minCrater: 9, fine: 0.6 },
  ganymede: { amp100: 1.8, hurst: 0.9, l0: 6000, craters: 0.24, dD: 0.17, fresh: 2.2, dc: 3000, rays: 0.24, secondary: 0.4, mot: 0.14, cAlb: 1, minCrater: 5, fine: 0.6 },
  mars: { amp100: 1.5, hurst: 0.92, l0: 5200, craters: 0.2, dD: 0.17, fresh: 2.6, dc: 7000, rays: 0.05, secondary: 0.2, mot: 0.17, cAlb: 0.35, minCrater: 5, fine: 0.5 },
  io: { amp100: 0.8, hurst: 0.85, l0: 6000, craters: 0, dD: 0, fresh: 1, dc: 1e9, rays: 0, secondary: 0, mot: 0.22, cAlb: 0, minCrater: 5 },
  europa: { amp100: 1.0, hurst: 0.8, l0: 5000, craters: 0.02, dD: 0.15, fresh: 1.4, dc: 3000, rays: 0.05, secondary: 0.25, mot: 0.1, cAlb: 0.5, minCrater: 14 },
  titan: { amp100: 0.9, hurst: 0.98, l0: 6000, craters: 0, dD: 0, fresh: 1, dc: 1e9, rays: 0, secondary: 0, mot: 0.16, cAlb: 0, minCrater: 5 },
  enceladus: { amp100: 1.3, hurst: 0.86, l0: 1700, craters: 0.16, dD: 0.17, fresh: 1.8, dc: 1e9, rays: 0, secondary: 0, mot: 0.06, cAlb: 0.15, minCrater: 14 },
  miranda: { amp100: 2.2, hurst: 0.94, l0: 1700, craters: 0.42, dD: 0.18, fresh: 2, dc: 1e9, rays: 0.12, secondary: 0.2, mot: 0.1, cAlb: 0.6, minCrater: 5, fine: 0.6 },
  triton: { amp100: 0.75, hurst: 0.88, l0: 4000, craters: 0.05, dD: 0.15, fresh: 1.6, dc: 4000, rays: 0, secondary: 0, mot: 0.13, cAlb: 0.3, minCrater: 14, fine: 0.55 },
  ice: { amp100: 1.8, hurst: 0.92, l0: 2500, craters: 0.5, dD: 0.18, fresh: 2, dc: 8000, rays: 0.2, secondary: 0.2, mot: 0.1, cAlb: 0.6, minCrater: 5, fine: 0.6 },
};
interface SiteRT extends SiteData { ex: number; ey: number; ez: number; nx: number; ny: number; nz: number; ux: number; uy: number; uz: number; cosMax: number }
interface AddRT { ux: number; uy: number; uz: number; ex: number; ez: number; nx: number; ny: number; nz: number; c: number; s: number; oe: number; on: number; hx: number; hz: number; r0: number; r1: number; raise: number; front: number; jag: number; alb: number; albR: number; rag: number; cell: number; cosMax: number }
interface PadRT { ux: number; uy: number; uz: number; r0: number; r1: number; h: number; rough: number; cosMax: number }

export class HeightField {
  readonly R: number; readonly seaLevel?: number; /** Begleitkanäle der letzten height()-Auswertung */ alb = 0; rock = 0; /** 0…1: in einem eingeebneten Schauplatz */ pad = 0;
  private ini: HeightInit; private layers: CraterLayer[] = []; private cfg: StyleCfg; private sites: SiteRT[] = []; private pads: PadRT[] = []; private adds: AddRT[] = []; private oct: { l: number; a: number; n: Noise; o: number }[] = []; private demL: number; private seed: number; private reg: Noise; private lines: Lines[][] = []; private N: Noise[] = [];
  constructor(ini: HeightInit) {
    this.ini = ini; const R = (this.R = ini.R), cfg = (this.cfg = CFG[ini.style] ?? CFG.ice), st = ini.style; this.seaLevel = ini.seaLevel;
    let s = 7; for (const c of ini.id) s = (s * 31 + c.charCodeAt(0)) | 0; this.seed = s; this.reg = new Noise(s + 5); for (let i = 0; i < 16; i++) this.N.push(new Noise(s + 300 + i));
    const D = Math.PI / 180, frame = (lat: number, lon: number) => { const f = lat * D, l = lon * D, cf = Math.cos(f), ux = cf * Math.cos(l), uy = Math.sin(f), uz = -cf * Math.sin(l); let ex = uz, ez = -ux; const n = Math.hypot(ex, ez) || 1; ex /= n; ez /= n; return { ux, uy, uz, ex, ey: 0, ez, nx: uy * ez, ny: uz * ex - ux * ez, nz: -uy * ex }; };
    for (const t of ini.sites) this.sites.push({ ...t, ...frame(t.lat, t.lon), cosMax: Math.cos(Math.min(1.5, (t.sizeMeters * 0.75) / R)) });
    // Auflösung des DEM bestimmt, ab welcher Wellenlänge ergänzt wird
    const demL = (this.demL = ((2 * Math.PI * R) / ini.global.w) * 2.2); let i = 0;
    for (let l = Math.min(cfg.l0, demL); l > 0.7; l *= 0.47, i++) this.oct.push({ l, a: cfg.amp100 * Math.pow(l / 100, cfg.hurst) * (1 - (1 - (cfg.fine ?? 1)) * sstep(900, 250, l)), n: new Noise(s + i), o: i * 17.13 });
    const base = { R, dD: cfg.dD, fresh: cfg.fresh, dc: cfg.dc, albedo: cfg.cAlb }, add = (o: Partial<LayerOpt> & Pick<LayerOpt, 'mode' | 'cell' | 'prob' | 'rmin' | 'rmax' | 'qm'>) => this.layers.push(new CraterLayer({ ...base, seed: s + 101 * (this.layers.length + 1), ...o }));
    i = 0; if (cfg.craters > 0) for (let c = Math.min(demL * 2, st === 'enceladus' || st === 'triton' ? 6000 : 40000); c > cfg.minCrater; c /= 2.05, i++) add({ mode: 'crater', cell: c, prob: cfg.craters * 1.25, rmin: 0.16, rmax: 0.33, qm: 2.15 });
    if (cfg.rays > 0) for (const c of [5200, 1500, 430, 120, 38]) if (c < demL * 6) add({ mode: 'ray', cell: c, prob: cfg.rays, rmin: 0.05, rmax: 0.11, qm: 6 });
    if (cfg.secondary > 0) for (const c of [520, 170, 56]) add({ mode: 'secondary', cell: c, prob: cfg.secondary, rmin: 0.15, rmax: 0.3, qm: 1.8, dD: cfg.dD * 0.6, fresh: 0.9, albedo: cfg.cAlb * 0.4, mask: { l: 6500, lo: 0.12, hi: 0.5 } });
    if (st === 'io') { add({ mode: 'patera', cell: 21000, prob: 0.5, rmin: 0.09, rmax: 0.24, qm: 2.4, dD: 0.08, fresh: 0.3 }); add({ mode: 'knob', cell: 2600, prob: 0.12, rmin: 0.1, rmax: 0.3, qm: 1.4, dD: 0.12, fresh: 1, albedo: 0.2 }); }
    if (st === 'callisto') for (const c of [900, 260, 75, 24]) add({ mode: 'knob', cell: c, prob: 0.4, rmin: 0.1, rmax: 0.28, qm: 1.5, dD: 0.24, fresh: 0.8, albedo: 0.95 });
    if (st === 'triton') { for (const c of [34000, 15000]) add({ mode: 'dimple', cell: c, prob: 1, rmin: 0.24, rmax: 0.33, qm: 1.6, dD: 0.022, fresh: 0.5, albedo: 0.2 }); for (const c of [70, 26, 10]) add({ mode: 'dimple', cell: c, prob: 0.95, rmin: 0.24, rmax: 0.33, qm: 1.6, dD: 0.035, fresh: 0.6, albedo: 0 }); for (const c of [150000, 64000, 30000]) add({ mode: 'fahne', cell: c, prob: 0.95, rmin: 0.2, rmax: 0.34, qm: 1.05, albedo: 1.3, az: 1.15, mask: { l: 260000, lo: -0.5, hi: 0 } }); }
    if (st === 'europa') for (const c of [120, 36]) add({ mode: 'knob', cell: c, prob: 0.35, rmin: 0.08, rmax: 0.28, qm: 1.3, dD: 0.2, fresh: 1, albedo: 0.35, mask: { l: 2600, lo: -0.1, hi: 0.35 } });
    this.layers.sort((a, b) => b.o.cell - a.o.cell); for (const q of this.layers) { const r = q.o.cell * q.o.rmin * 1.4; q.oct = Math.min(23, this.oct.findIndex((o) => o.l < r)); if (q.oct < 0) q.oct = 23; }
    // Linienscharen: [Abstand, Zahl der Richtungen, Krümmung, Häufigkeit]
    const LS: number[][] = st === 'europa' ? [[70, 3, 0.4, 0.9], [230, 3, 0.35, 0.95], [800, 3, 0.35, 0.95], [2600, 3, 0.4, 0.75], [9000, 3, 0.5, 0.5]] : st === 'enceladus' ? [[34, 2, 0.6, 0.6], [110, 3, 0.55, 0.75], [380, 3, 0.55, 0.7], [1500, 3, 0.6, 0.6]] : st === 'ganymede' ? [[62000, 3, 0.5, 0.42]] : st === 'miranda' ? [[46000, 2, 0.5, 0.45]] : st === 'triton' ? [[90000, 2, 0.5, 0.4], [30, 3, 0.8, 0.5]] : [];
    let q = 0; for (const [L, n, w, p] of LS) { const a: Lines[] = []; for (let k = 0; k < n; k++) a.push(new Lines(s + 900 + 37 * ++q, L * (1 + 0.23 * k), w, p)); this.lines.push(a); }
    for (const p of ini.pads) { const f = frame(p.lat, p.lon); if (p.add) { const [oe, on] = p.off ?? [0, 0], hx = p.hx ?? 0, hz = p.hz ?? 0, a = (p.rot ?? 0) * D; this.adds.push({ ...f, c: Math.cos(a), s: Math.sin(a), oe, on, hx, hz, r0: p.r0, r1: p.r1, raise: p.raise ?? 0, front: p.r1 / (p.front ?? p.r1), jag: p.jag ?? 0, alb: p.alb ?? 0, albR: Math.max(1, p.albR ?? 1), rag: p.rag ?? 0, cell: p.cell ?? 0, cosMax: Math.cos(Math.min(1.5, ((Math.hypot(hx, hz) + p.r1 * Math.max(1, p.albR ?? 1) + (p.rag ?? 0)) * 1.05 + Math.hypot(oe, on)) / R)) }); continue; } const h = this.base(f.ux, f.uy, f.uz) + (p.raise ?? 0); this.pads.push({ ux: f.ux, uy: f.uy, uz: f.uz, r0: p.r0, r1: p.r1, h, rough: p.rough ?? 0.25, cosMax: Math.cos(Math.min(1.5, (p.r1 * 1.05) / R)) }); }
  }
  /** Bikubisch (Catmull-Rom) aus dem globalen Raster */
  private sampleGrid(u: number, v: number): number {
    const g = this.ini.global, w = g.w, h = g.h, x = u * w - 0.5, y = v * h - 0.5, xi = Math.floor(x), yi = Math.floor(y), fx = x - xi, fy = y - yi, d = g.data, wx = xi + 2 * w, half = w >> 1;
    const a0 = fx * (-0.5 + fx * (1 - 0.5 * fx)), a1 = 1 + fx * fx * (-2.5 + 1.5 * fx), a2 = fx * (0.5 + fx * (2 - 1.5 * fx)), a3 = fx * fx * (-0.5 + 0.5 * fx); let r = 0;
    for (let j = -1; j <= 2; j++) { let yy = yi + j, sh = 0; if (yy < 0) { yy = -1 - yy; sh = half; } else if (yy >= h) { yy = 2 * h - 1 - yy; sh = half; } const o = yy * w, x0 = (wx - 1 + sh) % w, x1 = (wx + sh) % w, x2 = (wx + 1 + sh) % w, x3 = (wx + 2 + sh) % w;
      const b = j === -1 ? fy * (-0.5 + fy * (1 - 0.5 * fy)) : j === 0 ? 1 + fy * fy * (-2.5 + 1.5 * fy) : j === 1 ? fy * (0.5 + fy * (2 - 1.5 * fy)) : fy * fy * (-0.5 + 0.5 * fy); r += b * (a0 * d[o + x0] + a1 * d[o + x1] + a2 * d[o + x2] + a3 * d[o + x3]); }
    return r * g.scale + g.offset;
  }
  private sampleSite(t: SiteRT, e: number, n: number): number {
    const r = t.res, x = (e / t.sizeMeters + 0.5) * r - 0.5, y = (0.5 - n / t.sizeMeters) * r - 0.5, xi = Math.floor(x), yi = Math.floor(y), fx = x - xi, fy = y - yi, d = t.data;
    const C = (a: number) => (a < 0 ? 0 : a >= r ? r - 1 : a), cr = (a: number, b: number, c: number, e2: number, q: number) => b + 0.5 * q * (c - a + q * (2 * a - 5 * b + 4 * c - e2 + q * (3 * (b - c) + e2 - a)));
    const row = (j: number) => { const o = C(yi + j) * r; return cr(d[o + C(xi - 1)], d[o + C(xi)], d[o + C(xi + 1)], d[o + C(xi + 2)], fx); };
    return cr(row(-1), row(0), row(1), row(2), fy) * t.scale + t.offset;
  }
  private _siteW = 0; private _siteRes = 0;
  /** DEM + lokale Ausschnitte, ohne Feinstruktur */
  base(x: number, y: number, z: number): number {
    const lon = Math.atan2(-z, x), lat = Math.asin(y < -1 ? -1 : y > 1 ? 1 : y); let h = this.sampleGrid(lon / (2 * Math.PI) + 0.5, 0.5 - lat / Math.PI);
    this._siteW = 0; this._siteRes = 0;
    for (const t of this.sites) { const c = x * t.ux + y * t.uy + z * t.uz; if (c < t.cosMax) continue; const e = ((x * t.ex + z * t.ez) / c) * this.R, n = ((x * t.nx + y * t.ny + z * t.nz) / c) * this.R, m = Math.max(Math.abs(e), Math.abs(n)) / (t.sizeMeters * 0.5); if (m >= 1) continue;
      const w = 1 - sstep(0.7, 0.98, m); if (w > 0) { h += (this.sampleSite(t, e, n) - h) * w; if (w > this._siteW) { this._siteW = w; this._siteRes = (t.sizeMeters / t.res) * 2.2; } } }
    return h;
  }
  /** Höhe in Metern über dem Bezugsradius. spacing = Punktabstand der Kachel (LOD); unter 0,3 m ändert sich nichts mehr, damit Kollision = Bild. */
  height(x: number, y: number, z: number, spacing = 0.3): number {
    if (spacing < 0.3) spacing = 0.3; const R = this.R, cfg = this.cfg; let h = this.base(x, y, z); const siteW = this._siteW, siteRes = this._siteRes;
    const px = x * R, py = y * R, pz = z * R, st = this.ini.style; let flat = 0, rough = 1; ALB = 0; ROCK = 0;
    for (const p of this.pads) { const c = x * p.ux + y * p.uy + z * p.uz; if (c < p.cosMax) continue; const d = Math.sqrt(Math.max(0, 2 - 2 * c)) * R, w = 1 - sstep(p.r0, p.r1, d); if (w > flat) { flat = w; h += (p.h - h) * w; rough = p.rough; } }
    for (const p of this.adds) { if (x * p.ux + y * p.uy + z * p.uz < p.cosMax) continue; const e = (x * p.ex + z * p.ez) * R - p.oe, n = (x * p.nx + y * p.ny + z * p.nz) * R - p.on, m = e * p.s + n * p.c, a = Math.abs(e * p.c - n * p.s) - p.hx, b = (Math.abs(m) - p.hz) * (m < 0 ? p.front : 1), A = a > 0 ? a : 0, B = b > 0 ? b : 0; let d = Math.sqrt(A * A + B * B); if (d < p.r1 && p.jag > 0) d *= 1 + p.jag * (this.N[12].at(px / 27, py / 27, pz / 27) + 0.4 * this.N[13].at(px / 8, py / 8, pz / 8)); if (p.rag && d < p.r1 * p.albR + p.rag) d = Math.max(0, d + p.rag * (this.N[14].at(px / (p.rag * 5), py / (p.rag * 5), pz / (p.rag * 5)) + 0.4 * this.N[15].at(px / (p.rag * 1.4), py / (p.rag * 1.4), pz / (p.rag * 1.4)))); if (d < p.r1) h += p.raise * (1 - sstep(p.r0, p.r1, d)) * (p.cell ? this.netz(px, py, pz, p.cell, spacing) : 1); if (p.alb && d < p.r1 * p.albR) ALB += p.alb * (1 - sstep(p.r0, p.r1 * p.albR, d)); }
    const k = 1 - flat * (1 - rough), lim = spacing * 2.2; // k: Dämpfung der Feinstruktur
    const reg = 0.7 + 0.6 * this.reg.at(px / 9000, py / 9000, pz / 9000); let d = 0, sand = 0;
    // Einschläge
    const L = this.layers; for (let i = 0; i < L.length; i++) { const c = L[i].o.cell, f = (L[i].o.mode === 'ray' ? c * 0.14 : c * 0.34) / lim; if (f < 1) { if (c * 0.34 < lim) break; continue; } let a = f < 2 ? f - 1 : 1; if (siteW > 0 && c * (L[i].o.mode === 'ray' ? 0.2 : 0.6) > siteRes) { a *= 1 - siteW; if (a <= 0) continue; } d += L[i].eval(px, py, pz, a); }
    if (st === 'mars') sand = this.marsSand(px, py, pz); else if (st === 'titan') sand = 0.55; else if (st === 'triton') sand = sstep(0.05, -0.12, y) * 0.75;
    // Grundrauigkeit; Kraterwände sind rauer, Sand glatter
    const sm = 1 - 0.8 * sand; let mot = 0, wl = 0;
    for (let i = 0; i < this.oct.length; i++) { const o = this.oct[i], f = o.l / lim; if (WALL[i] > 0) { if (WALL[i] > wl) wl = WALL[i]; WALL[i] = 0; } if (f < 1) break; let a = f < 2 ? f - 1 : 1; const n = o.n.at(px / o.l + o.o, py / o.l - o.o, pz / o.l + o.o * 0.3); mot += a * (i & 1 ? n : -n) * (o.l > 3000 ? 0.4 : 1); if (siteW > 0 && o.l > siteRes) a *= 1 - siteW; if (a > 0) d += a * o.a * reg * (o.l < 1200 ? sm * (1 + 1.2 * wl) : 1) * n; }
    ALB += mot * cfg.mot * (st === 'mars' ? 1 - sand * 0.8 : 1);
    d = k * d; // Schauplätze eben halten
    switch (st) {
      case 'europa': d = this.europa(px, py, pz, lim, d, siteW, siteRes, k); break;
      case 'enceladus': d = this.enceladus(px, py, pz, lim, y, d, siteW, siteRes, k); break;
      case 'triton': d = this.triton(px, py, pz, lim, y, d, k); break;
      case 'mars': d = this.mars(px, py, pz, lim, h, d, sand, k); break;
      case 'titan': d = this.titan(px, py, pz, lim, y, d, k); break;
      case 'io': d += k * this.io(px, py, pz, lim); break;
      case 'ganymede': d += k * this.grooves(px, py, pz, lim, 1500, 0.05, 11000, 0.35); break;
      case 'miranda': d += k * this.grooves(px, py, pz, lim, 2600, 0.09, 9000, 0.15) * (1 - siteW); break;
    }
    h += d; this.alb = ALB < -1 ? -1 : ALB > 1 ? 1 : ALB; this.rock = ROCK > 1 ? 1 : ROCK; this.pad = flat;
    if (this.seaLevel !== undefined && h < this.seaLevel + 6) { const q = h - this.seaLevel; h = this.seaLevel + (q > 0 ? q * (0.35 + 0.65 * sstep(0, 6, q)) : q); }
    return h;
  }
  /** Kantalupe im Kleinen: geschlossene, rundliche Mulden zwischen schmalen Rücken, 0…~1,3 */
  private netz(px: number, py: number, pz: number, c: number, spacing: number): number {
    if (c * 0.2 < spacing) return 0.45; const a = this.N[12].at(px / c, py / c, pz / c), b = this.N[13].at(px / (c * 0.62) + 5, py / (c * 0.62), pz / (c * 0.62)), w = this.N[14].at(px / (c * 0.21), py / (c * 0.21), pz / (c * 0.21)), u = (a + 0.05 * w) / 0.17, v = (b + 0.05 * w) / 0.15;
    return Math.exp(-u * u) * (0.75 + 0.5 * b) + 0.4 * Math.exp(-v * v) * (1 - 0.6 * Math.exp(-u * u)) + 0.25 * a + 0.05 * w;
  }
  /** Europa: sich kreuzende Doppelrücken (jüngere überprägen ältere) und Chaosgebiete aus Schollen in körniger Matrix */
  private europa(px: number, py: number, pz: number, lim: number, d0: number, siteW: number, siteRes: number, k: number): number {
    const R = this.R; let s = 0;
    for (let i = 0; i < 5; i++) { const g = this.lines[i], L = g[0].L, w0 = L * (i < 2 ? 0.1 : i < 4 ? 0.085 : 0.05), f = (w0 * 1.1) / lim; if (f < 1) continue; let q = f < 2 ? f - 1 : 1; if (siteW > 0 && w0 * 2.5 > siteRes) q *= 1 - siteW; if (q <= 0) continue;
      for (let j = 0; j < 3; j++) { const l = g[j]; if (!l.at(px, py, pz, R)) continue; const w = w0 * (0.55 + 0.7 * l.h); if (Math.abs(l.d) > w * 3.4) continue;
        // Hangrutsche und wechselnde Höhe: Rücken sind ausgefranst, keine glatten Schienen
        const jq = 1 / (w * 3.6), jag = this.N[10].at(px * jq, py * jq, pz * jq) + (w * 1.2 > lim ? 0.5 * this.N[11].at(px * jq * 2.9, py * jq * 2.9, pz * jq * 2.9) : 0), am = 0.8 + 0.55 * this.N[12].at(px * jq * 0.23, py * jq * 0.23, pz * jq * 0.23), u = Math.max(0, (Math.abs(l.d) / w) * (1 + 0.16 * jag) + 0.2 * jag * Math.min(1, Math.abs(l.d) / w)); if (u > 2.6) continue; const e = u - 0.95, crest = Math.exp(-e * e * (e > 0 ? 2.6 : 4.6)), tr = Math.exp(-u * u * 5), cov = Math.exp(-u * u * 0.7) * q * l.a, a = q * l.a;
        s = s * (1 - 0.8 * cov) + a * am * (crest * (1 + 0.22 * jag) - 0.36 * tr) * w * 0.36; ALB += a * (i > 1 ? (0.25 * crest - 0.85 * tr - 0.4 * sstep(2.6, 1.4, u) * l.h) : 0.12 * crest - 0.25 * tr); ROCK += a * 0.35 * (crest * (i > 1 ? 1 : 0.4)); } }
    // Chaos: Schollengitter aus zwei Linienscharen, dazwischen Trümmermatrix
    const m = sstep(0.16, 0.3, this.N[0].at(px / 52000, py / 52000, pz / 52000)) * (1 - siteW); if (m > 0) {
      const a = this.N[1].at(px / 5200, py / 5200, pz / 5200) + 0.35 * this.N[2].at(px / 1300, py / 1300, pz / 1300) + (lim < 150 ? 0.07 * this.N[5].at(px / 330, py / 330, pz / 330) : 0), raft = sstep(0.1, 0.135, a); let c = -14;
      for (let i = 0; i < 3; i++) { const l = i === 0 ? 700 : i === 1 ? 210 : 62; if (l * 0.15 < lim) break; const n = this.N[6 + i].at(px / l, py / l, pz / l) + 0.3 * this.N[9 + i].at((px / l) * 2.7, (py / l) * 2.7, (pz / l) * 2.7); c += l * 0.075 * (sstep(0.08, 0.17, n) * (0.7 + n) + 0.5 * n); }
      s = s * (1 - m * (1 - raft)) + m * (raft * 85 + (1 - raft) * c); ALB += m * (1 - raft) * -0.45; ROCK += m * (1 - raft) * 0.5; }
    // im Schauplatz liefert das Höhenmodell die Schollen; darunter fehlen kantige Trümmer
    const m2 = siteW * 0.8; if (m2 > 0) { const g = sstep(-0.1, 0.25, this.N[1].at(px / 1900, py / 1900, pz / 1900)); for (let i = 0; i < 3; i++) { const l = i === 0 ? 88 : i === 1 ? 31 : 11; if (l * 0.15 < lim) break; const n = this.N[6 + i].at(px / l, py / l, pz / l) + 0.3 * this.N[9 + i].at((px / l) * 2.7, (py / l) * 2.7, (pz / l) * 2.7), b = sstep(0.09, 0.14, n); s += m2 * g * l * 0.085 * (b * (0.6 + 1.2 * n) + 0.35 * n); ROCK += m2 * g * b * 0.25; } }
    return d0 + s * k;
  }
  /** Enceladus: Schneedecke über scharfen Brüchen, am Südpol dichter */
  private enceladus(px: number, py: number, pz: number, lim: number, y: number, d0: number, siteW: number, siteRes: number, k: number): number {
    const sp = sstep(-0.72, -0.86, y), dens = 0.45 + 0.55 * sp; let s = 0;
    for (let i = 0; i < 4; i++) { const g = this.lines[i], L = g[0].L, w0 = L * 0.045, f = (w0 * 2) / lim; if (f < 1) continue; let q = (f < 2 ? f - 1 : 1) * dens; if (siteW > 0 && w0 * 3 > siteRes) q *= 1 - siteW; if (q <= 0) continue;
      for (const l of g) { if (!l.at(px, py, pz, this.R)) continue; const w = w0 * (0.3 + 0.8 * l.h) * (0.4 + 0.6 * l.a); if (Math.abs(l.d) > w * 3.6) continue; const nq = 1 / (w0 * 5), jag = this.N[5 + i].at(px * nq, py * nq, pz * nq) + 0.45 * this.N[4 + i].at(px * nq * 3.1, py * nq * 3.1, pz * nq * 3.1), u = Math.max(0, Math.abs(l.d) / w + 0.8 * jag); if (u > 3) continue; const a = q * l.a, tr = Math.exp(-Math.pow(u, 1.3) * 1.7), sh = Math.exp(-(u - 1.5) * (u - 1.5) * 1.8) * (l.d > 0 ? 0.35 : 1.1); s = s * (1 - 0.6 * a * tr) + a * w * (0.3 * sh - 0.75 * tr); ALB += a * (-0.7 * tr + 0.12 * sh); ROCK += a * sh * 0.4 * (0.4 + 0.6 * sp); } }
    // Hügel und Blockschutt an den Tigerstreifen: unregelmäßig, drei gegeneinander verdrehte Größen
    if (sp > 0) for (let i = 0; i < 3; i++) { const l = i === 0 ? 130 : i === 1 ? 47 : 16, f = (l * 0.22) / lim; if (f < 1) break; const x = (i === 1 ? py + 0.4 * pz : px + 0.3 * py) / l, y1 = (i === 1 ? pz - 0.4 * py : py - 0.3 * px) / l, z = pz / (l * 0.8), n = this.N[1 + i].at(x, y1, z) + 0.45 * this.N[3 + i].at(x * 2.3, y1 * 2.3, z * 2.3) + 0.25 * this.N[5 + i].at(x * 5.1, y1 * 5.1, z * 5.1); s += sp * (f < 2 ? f - 1 : 1) * l * 0.03 * (0.75 * n + 0.45 * sstep(0.22, 0.6, n)); }
    return d0 * (1 - 0.35 * sp) + s * k;
  }
  private triton(px: number, py: number, pz: number, lim: number, y: number, d0: number, k: number): number {
    let s = 0; const cap = sstep(0.05, -0.12, y);
    for (const l of this.lines[0]) if (l.at(px, py, pz, this.R)) { const u = Math.abs(l.d) / 5200; if (u < 2.6) { const e = u - 0.95; s += l.a * 260 * (Math.exp(-e * e * 3.4) - 0.5 * Math.exp(-u * u * 5)) * (1 - 0.6 * cap); } }
    // Polygonrisse im Stickstoffeis
    if (lim < 5) for (const l of this.lines[1]) if (l.at(px, py, pz, this.R)) { const u = Math.abs(l.d) / 0.7; if (u < 3) { const tr = Math.exp(-u * u); s += l.a * (-0.3 * tr + 0.07 * Math.exp(-(u - 1.6) * (u - 1.6) * 2)) * k; ALB += -0.35 * tr * l.a; } }
    // ausgefranste Frostdecke mit Rand
    const f = this.N[2].at(px / 14000, py / 14000, pz / 14000) + 0.4 * this.N[3].at(px / 2900, py / 2900, pz / 2900) + (lim < 300 ? 0.18 * this.N[4].at(px / 610, py / 610, pz / 610) : 0), e = sstep(-0.02, 0.05, f); s += 9 * e * k; ALB += 0.3 * (e - 0.5);
    // große Stickstoffeis-Flächen der Südkappe: gelappter, scharfer Rand mit hellem Saum, dazwischen der dunklere alte Boden (nur Farbe)
    if (cap > 0) { const G = this.N[5].at(px / 70000 + 3.1, py / 70000, pz / 70000) + 0.45 * this.N[6].at(px / 21000, py / 21000, pz / 21000) + 0.2 * this.N[7].at(px / 6500, py / 6500, pz / 6500), e2 = sstep(-0.015, 0.03, G), rm = (G - 0.045) / 0.035; ALB += cap * (e2 * 0.1 - (1 - e2) * 0.42 + 0.35 * Math.exp(-rm * rm)); }
    return d0 + s;
  }
  /** Sandanteil 0…1 (Mars) */
  private marsSand(px: number, py: number, pz: number) { return sstep(0.12, 0.27, this.N[0].at(px / 3400, py / 3400, pz / 3400) + 0.4 * this.N[1].at(px / 700, py / 700, pz / 700) + 0.16 * this.N[14].at(px / 160, py / 160, pz / 160)); }
  private mars(px: number, py: number, pz: number, lim: number, h: number, d0: number, sand: number, k: number): number {
    let d = d0; const rk = (1 - sand) * k;
    // Schichtstufen: harte Bänke treten hervor, weiche verwittern; Helligkeit wechselt je Schicht
    const m = rk * sstep(-0.45, 0.25, this.N[2].at(px / 7000, py / 7000, pz / 7000));
    // Zeugenberge und Rinnen: schaffen das Gefälle, an dem die Schichten ausstreichen
    if (m > 0.01 && lim < 170) { const f = Math.min(1, 170 / lim - 1), a = this.N[12].at(px / 430, py / 430, pz / 430), b = this.N[13].at(px / 140, py / 140, pz / 140); d += m * f * (11 * a + 5 * (0.35 - Math.abs(b))); }
    if (m > 0.01) for (let i = 0; i < 3; i++) { const L = i === 0 ? 30 : i === 1 ? 7.5 : 2; if (L < lim * 0.8) break; const w = L * 24, j = L * 5, t = (h + d) / L + 0.5 * this.N[3 + i].at(px / w, py / w, pz / w) + 0.16 * this.N[6 + i].at(px / j, py / j, pz / j), q = Math.floor(t), f = t - q, w2 = Math.min(0.46, Math.max(i === 0 ? 0.11 : 0.09, (lim * 0.8) / L)), e = sstep(0.5 - w2, 0.5 + w2, f), H = (j: number) => (hash3(q + j, i, 7, this.seed) & 255) / 127.5 - 1, tone = H(0) + (H(1) - H(0)) * e;
      d += (e - f) * L * (i === 2 ? 0.75 : 0.72) * m * (1 - sstep(0.3, 0.8, lim / L)) * (0.6 + 0.4 * tone); ALB += m * tone * (0.34 - 0.06 * i); ROCK += m * 0.3 * (1 - Math.abs(2 * f - 1)); }
    if (sand > 0) { const s = sand * k;
      if (lim < 60) { const l = 185, w = this.N[6].at(px / 520, py / 520, pz / 520) * 0.95 + this.N[7].at(px / 210, py / 210, pz / 210) * 0.22, t = (px * 0.3 + py * 0.95 + pz * 0.1) / l + w, f = t - Math.floor(t), a = f < 0.86 ? Math.pow(f / 0.86, 1.35) : 1 - (f - 0.86) / 0.14, am = sstep(-0.35, 0.35, this.N[8].at(px / 330, py / 330, pz / 330)); d += s * 8.5 * am * a; ALB += s * (-0.72 + 0.15 * a); } else ALB += s * -0.35; // von oben bleiben die dunklen Sandfelder sichtbar
      if (lim < 14) { const fd = Math.min(1, 14 / lim - 1), l = 23, w = this.N[9].at(px / 74, py / 74, pz / 74) * 0.9, t = (px * 0.15 + py * 0.97 - pz * 0.18) / l + w, f = Math.abs(2 * (t - Math.floor(t)) - 1), am = sstep(-0.1, 0.5, this.N[10].at(px / 160, py / 160, pz / 160)); d += s * fd * 1.4 * am * f * f * (1.4 - 0.4 * f); ALB += s * fd * am * 1.05 * f * f; }
      if (lim < 1.5) { const l = 2.7, w = this.N[11].at(px / 11, py / 11, pz / 11) * 0.7, t = (px * 0.35 + py * 0.9 + pz * 0.2) / l + w, f = t - Math.floor(t), a = f < 0.7 ? f / 0.7 : (1 - f) / 0.3; d += s * 0.1 * a * a * (3 - 2 * a); } }
    ROCK += (1 - sand) * 0.12; return d;
  }
  private titan(px: number, py: number, pz: number, lim: number, y: number, d0: number, k: number): number {
    let s = 0; const eq = 1 - sstep(0.42, 0.55, Math.abs(y));
    if (eq > 0 && lim < 1200) { const t = (py + this.N[0].at(px / 15000, py / 4500, pz / 15000) * 2300) / 2900, f = t - Math.floor(t), a = f < 0.55 ? f / 0.55 : (1 - f) / 0.45, b = a * a * (3 - 2 * a); s += eq * 85 * b; ALB += eq * (0.35 - 1.1 * sstep(0.25, 0.6, b)); }
    // Entwässerungstäler (Methan) mit dunklem Talboden
    // jede Ordnung ist nur in der Nähe der nächstgrößeren kräftig: verzweigte Netze statt Maschen
    let par = 1; if (eq < 0.95) for (let i = 0; i < 4; i++) { const L = i === 0 ? 9000 : i === 1 ? 2300 : i === 2 ? 560 : 120, w = L * 0.042, a = i === 0 ? 70 : i === 1 ? 17 : i === 2 ? 3.6 : 0.7, f = (w * 2) / lim; if (f < 1) break; const n = this.N[1 + i].at(px / L, py / L, pz / L) + 0.22 * this.N[5 + i].at((px / L) * 3.1, (py / L) * 3.1, (pz / L) * 3.1), q = (Math.abs(n) * L * 0.5) / w; const g = q > 3 ? 0 : Math.exp(-q * q * 0.9) * (f < 2 ? f - 1 : 1) * (1 - eq) * par; par *= Math.exp(-q * 0.2); s -= a * g * (i < 2 ? 1 : k); ALB -= 0.6 * g * (i === 3 ? 0.5 : 1); }
    ROCK += 0.25 + 0.3 * sstep(0, 0.4, this.N[10].at(px / 60, py / 60, pz / 60)); return d0 + s;
  }
  /** Io: geschichtete Ebenen mit Steilkanten, junge Lavazungen, SO₂-Frost */
  private io(px: number, py: number, pz: number, lim: number): number {
    let s = 0; for (let i = 0; i < 4; i++) { const L = i === 0 ? 14000 : i === 1 ? 2600 : i === 2 ? 420 : 70, a = i === 0 ? 48 : i === 1 ? 9 : i === 2 ? 1.8 : 0.4; if (L * 0.05 < lim) break; const n = this.N[i].at(px / L, py / L, pz / L) + 0.3 * this.N[4 + i].at((px / L) * 3.3, (py / L) * 3.3, (pz / L) * 3.3), e = sstep(0, 0.05, n); s += a * (e + 0.6 * sstep(0.26, 0.31, n)); ALB += (i & 1 ? -0.3 : 0.24) * (e - 0.5); }
    const f = this.N[8].at(px / 30000, py / 30000, pz / 30000) + 0.35 * this.N[9].at(px / 6000, py / 6000, pz / 6000) + (lim < 700 ? 0.16 * this.N[10].at(px / 1500, py / 1500, pz / 1500) : 0) - 0.55 * sstep(0.34, 0.1, this.N[11].at(px / 190000, py / 190000, pz / 190000)), l = sstep(0.4, 0.47, f), hal = sstep(0.15, 0.42, f); ALB -= (0.35 + 0.6 * sstep(-0.25, 0.3, this.N[9].at(px / 41000, py / 41000, pz / 41000))) * l + 0.12 * hal; ROCK += 0.5 * l; s += l * 14; return s;
  }
  /** Furchenbänder (Ganymed: Sulci, Miranda: Coronae): jüngere Bänder überprägen ältere, innen parallele Rücken */
  private grooves(px: number, py: number, pz: number, lim: number, lam: number, amp: number, width: number, bright: number): number {
    let s = 0; if (lam < lim) return 0;
    for (const l of this.lines[0]) { if (!l.at(px, py, pz, this.R)) continue; const w = width * (0.6 + 0.9 * l.h), u = Math.abs(l.d) / w; if (u > 1.15) continue; const c = sstep(1.15, 0.95, u) * l.a; let g = 0; for (let i = 0, L = lam, a = lam * amp; i < 3; i++, L *= 0.31, a *= 0.27) { if (L * 0.5 < lim) break; const v = this.N[i].at(px / (L * 5), py / (L * 5), pz / (L * 5)); g += a * (1 - 2 * Math.abs(Math.sin((l.d / L) * 3.1416 + v * 1.6))) * (0.65 + 0.7 * v); } s = s * (1 - c) + c * (g - lam * 0.04); ALB += c * bright * (0.7 + (g / (lam * amp)) * 0.3); }
    return s;
  }
}

// ---------- Würfelkugel ----------
/** Fläche f, Winkelparameter u,v ∈ [−1,1] → Einheitsvektor. u×v×n rechtshändig nach außen. */
export function cubeDir(f: number, u: number, v: number, out: Float64Array | number[]) {
  const a = Math.tan((u * Math.PI) / 4), b = Math.tan((v * Math.PI) / 4); let x = 0, y = 0, z = 0;
  switch (f) { case 0: x = 1; y = b; z = -a; break; case 1: x = -1; y = b; z = a; break; case 2: x = a; y = 1; z = -b; break; case 3: x = a; y = -1; z = b; break; case 4: x = a; y = b; z = 1; break; default: x = -a; y = b; z = -1; }
  const l = 1 / Math.sqrt(x * x + y * y + z * z); out[0] = x * l; out[1] = y * l; out[2] = z * l;
}
export function dirToCube(x: number, y: number, z: number): { f: number; u: number; v: number } {
  const ax = Math.abs(x), ay = Math.abs(y), az = Math.abs(z), T = (q: number) => (Math.atan(q) * 4) / Math.PI;
  if (ax >= ay && ax >= az) return x > 0 ? { f: 0, u: T(-z / ax), v: T(y / ax) } : { f: 1, u: T(z / ax), v: T(y / ax) };
  if (ay >= az) return y > 0 ? { f: 2, u: T(x / ay), v: T(-z / ay) } : { f: 3, u: T(x / ay), v: T(z / ay) };
  return z > 0 ? { f: 4, u: T(x / az), v: T(y / az) } : { f: 5, u: T(-x / az), v: T(y / az) };
}
/** u-Achse je Würfelfläche: T = normalize(FACE_U − up·(up·FACE_U)) ergibt ein glattes Tangentenfeld für Normalen und Detailtexturen */
export const FACE_U: readonly (readonly [number, number, number])[] = [[0, 0, -1], [0, 0, 1], [1, 0, 0], [1, 0, 0], [1, 0, 0], [-1, 0, 0]];

// ---------- Geröllstreuung ----------
/** Größenklassen: Durchmesser d0..d1 (m), gewünschte Zellgröße, Sichtweite */
export const ROCK_CLASSES = [{ d0: 0.05, d1: 0.16, cell: 7, range: 15 }, { d0: 0.16, d1: 0.6, cell: 28, range: 62 }, { d0: 0.6, d1: 2.2, cell: 110, range: 270 }, { d0: 2.2, d1: 7, cell: 440, range: 1300 }] as const;
export interface RockJob { key: string; f: number; level: number; ix: number; iy: number; cls: number; /** Blöcke > 1 m je m² (Grundmenge) */ k: number; exp: number; /** Gewicht der Blockreichtums-Karte */ clump: number; variants: number; seed: number }
export const ROCK_STRIDE = 12;
/** Steine einer Zelle: [x,y,z (wahr, Ref-Achsen), Durchmesser, nx,ny,nz, Drehwinkel, Variante, Einsinktiefe 0..1, alb, Zufall]*n. Potenzgesetz N(>D) ~ k·D^-exp, gehäuft um frische Krater und Hangfüße. */
export function scatterCell(hf: HeightField, j: RockJob): Float64Array {
  const c = ROCK_CLASSES[j.cls], size = 2 / (1 << j.level), u0 = -1 + j.ix * size, v0 = -1 + j.iy * size, m = (size * Math.PI * hf.R) / 4, dens = j.k * (Math.pow(c.d0, -j.exp) - Math.pow(c.d1, -j.exp)), nmax = Math.min(900, dens * m * m * (0.25 + 3 * j.clump) * 1.05), N = Math.floor(nmax), out: number[] = [], d = [0, 0, 0], S = j.seed ^ (j.cls * 7919) ^ (j.f * 104729);
  for (let i = 0; i < N; i++) { const h1 = hash3(j.ix, j.iy, i, S), h2 = hash3(j.iy, i, j.ix, S ^ 0x77), h3 = hash3(i, j.ix, j.iy, S ^ 0x1357); cubeDir(j.f, u0 + (size * (h1 & 0xffff)) / 65536, v0 + (size * (h1 >>> 16)) / 65536, d); const [x, y, z] = d, h = hf.height(x, y, z, 0.3), rock = hf.rock, alb = hf.alb, pad = hf.pad;
    // Häufung: ein grobes Fleckenmuster zusätzlich zum Blockreichtum des Geländes
    const R = hf.R, pat = clamp01(0.5 + 0.9 * noise3((x * R) / 23, (y * R) / 23, (z * R) / 23, 4711) + 0.4 * noise3((x * R) / 6, (y * R) / 6, (z * R) / 6, 4712)), p = (0.25 * (0.35 + 1.3 * pat) + 3 * j.clump * Math.min(1, rock) * (0.3 + 0.7 * pat)) / (0.25 + 3 * j.clump) * (pad > 0.5 && c.d1 > 0.3 ? 0.35 : 1); if ((h2 & 1023) / 1023 > p) continue;
    if (hf.seaLevel !== undefined && h < hf.seaLevel - 0.3) continue; if (pad > 0.97 && c.d0 > 0.5) continue;
    const t = ((h2 >>> 10) & 0xfff) / 4096, a = Math.pow(c.d0, -j.exp), b = Math.pow(c.d1, -j.exp), D = Math.pow(a - t * (a - b), -1 / j.exp);
    // Hangneigung über Zentraldifferenzen im Maßstab des Steins
    const eps = Math.max(0.3, D * 0.5), l = Math.hypot(x, z) || 1, ex = z / l, ez = -x / l, fx = y * ez, fy = z * ex - x * ez, fz = -y * ex, K = eps / R, H = (p2: number, q: number) => { const X = x + ex * p2 + fx * q, Y = y + fy * q, Z = z + ez * p2 + fz * q, w = 1 / Math.sqrt(X * X + Y * Y + Z * Z); return hf.height(X * w, Y * w, Z * w, 0.3); };
    const gx = (H(K, 0) - H(-K, 0)) / (2 * eps), gy = (H(0, K) - H(0, -K)) / (2 * eps), s = Math.hypot(gx, gy); if (s > 1.1) continue; const n = 1 / Math.sqrt(1 + s * s), r = R + h;
    out.push(x * r, y * r, z * r, D, (x - ex * gx - fx * gy) * n, (y - fy * gy) * n, (z - ez * gx - fz * gy) * n, ((h3 & 1023) / 1023) * 6.2832, (h3 >>> 10) % j.variants, ((h3 >>> 18) & 255) / 255, alb, (h3 >>> 26) / 63); }
  return Float64Array.from(out);
}
