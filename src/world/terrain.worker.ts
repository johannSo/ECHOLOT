import { cubeDir, FACE_U, HeightField, HeightInit, scatterCell } from './height';
export const TILE_Q = 32; // Quads je Kante
export const POS_N = TILE_Q + 3; // Vertices inkl. Schürze
export const NRM_N = TILE_Q * 2 + 1;
let hf: HeightField | null = null;
export interface TileJob { t: 'tile'; key: string; f: number; level: number; ix: number; iy: number }
/** Schattenhöhenkarte: Ebene durch u (Einheitsvektor) mit Achsen e,n; sun in Ref-Achsen */
export interface ShadeJob { t: 'shade'; k: number; id: number; n: number; half: number; u: number[]; e: number[]; nn: number[]; sun: number[] }
const post = (m: any, tr: Transferable[] = []) => (self as any).postMessage(m, tr);
self.onmessage = (ev: MessageEvent) => {
  const m = ev.data;
  if (m.t === 'init') hf = new HeightField(m.init as HeightInit);
  else if (!hf) return;
  else if (m.t === 'tile') build(m as TileJob);
  else if (m.t === 'shade') void shade(m as ShadeJob);
  else if (m.t === 'rocks') { const d = scatterCell(hf, m); post({ t: 'rocks', key: m.key, data: d }, [d.buffer]); }
};
// float → half (Werte klein, keine Sonderfälle nötig)
const f32 = new Float32Array(1), i32 = new Int32Array(f32.buffer);
function half(v: number) { f32[0] = v; const x = i32[0], s = (x >>> 16) & 0x8000, e = ((x >>> 23) & 255) - 112; if (e <= 0) return s; if (e > 30) return s | 0x7bff; return (s | (e << 10) | ((x >>> 13) & 1023)) + ((x >>> 12) & 1); }
const d = new Float64Array(3), G = NRM_N + 2, X = new Float64Array(G * G), Y = new Float64Array(G * G), Z = new Float64Array(G * G), H = new Float64Array(G * G), DX = new Float64Array(G * G), DY = new Float64Array(G * G), DZ = new Float64Array(G * G), AL = new Float32Array(G * G), W = new Float64Array((TILE_Q + 1) ** 2);
function build(j: TileJob) {
  const h = hf!, R = h.R, n = 1 << j.level, size = 2 / n, u0 = -1 + j.ix * size, v0 = -1 + j.iy * size, spacing = ((size * Math.PI) / 4) * R / (TILE_Q * 2);
  cubeDir(j.f, u0 + size / 2, v0 + size / 2, d); const hc = h.height(d[0], d[1], d[2], spacing), cx = d[0] * (R + hc), cy = d[1] * (R + hc), cz = d[2] * (R + hc); let hmin = 1e9, hmax = -1e9;
  for (let b = 0; b < G; b++) for (let a = 0; a < G; a++) {
    cubeDir(j.f, u0 + (size * (a - 1)) / (NRM_N - 1), v0 + (size * (b - 1)) / (NRM_N - 1), d); const hh = h.height(d[0], d[1], d[2], spacing), o = b * G + a, r = R + hh;
    X[o] = d[0] * r - cx; Y[o] = d[1] * r - cy; Z[o] = d[2] * r - cz; H[o] = hh; AL[o] = h.alb; DX[o] = d[0]; DY[o] = d[1]; DZ[o] = d[2]; if (hh < hmin) hmin = hh; if (hh > hmax) hmax = hh;
  }
  // Normalen im glatten Flächen-Dreibein (T aus der u-Achse der Würfelfläche): zwei Komponenten genügen, dazu Hohlraum und Helligkeit
  const nrm = new Uint16Array(NRM_N * NRM_N * 4), A = FACE_U[j.f];
  for (let b = 0; b < NRM_N; b++) for (let a = 0; a < NRM_N; a++) {
    const o = (b + 1) * G + a + 1, x1 = X[o + 1] - X[o - 1], y1 = Y[o + 1] - Y[o - 1], z1 = Z[o + 1] - Z[o - 1], x2 = X[o + G] - X[o - G], y2 = Y[o + G] - Y[o - G], z2 = Z[o + G] - Z[o - G];
    let nx = y1 * z2 - z1 * y2, ny = z1 * x2 - x1 * z2, nz = x1 * y2 - y1 * x2; const l = 1 / Math.hypot(nx, ny, nz); nx *= l; ny *= l; nz *= l;
    const ux = DX[o], uy = DY[o], uz = DZ[o], c = ux * A[0] + uy * A[1] + uz * A[2]; let tx = A[0] - ux * c, ty = A[1] - uy * c, tz = A[2] - uz * c; const m = 1 / Math.hypot(tx, ty, tz); tx *= m; ty *= m; tz *= m; const bx = uy * tz - uz * ty, by = uz * tx - ux * tz, bz = ux * ty - uy * tx;
    const q = (b * NRM_N + a) * 4; nrm[q] = half(nx * tx + ny * ty + nz * tz); nrm[q + 1] = half(nx * bx + ny * by + nz * bz);
    // Krümmung (konkav<0) als Hohlraumterm, skaliert mit dem Punktabstand
    nrm[q + 2] = half(Math.max(-1, Math.min(1, ((H[o] * 4 - H[o + 1] - H[o - 1] - H[o + G] - H[o - G]) / (4 * spacing)) * 3))); nrm[q + 3] = half(AL[o]);
  }
  const pos = new Float32Array(POS_N * POS_N * 4), skirt = spacing * 14 + (hmax - hmin) * 0.12;
  for (let b = 0; b < POS_N; b++) for (let a = 0; a < POS_N; a++) {
    const ai = Math.min(TILE_Q, Math.max(0, a - 1)), bi = Math.min(TILE_Q, Math.max(0, b - 1)), o = (bi * 2 + 1) * G + ai * 2 + 1, q = (b * POS_N + a) * 4, sk = a === 0 || b === 0 || a === POS_N - 1 || b === POS_N - 1;
    let x = X[o], y = Y[o], z = Z[o]; if (sk) { // Schürze leicht nach außen gestellt: senkrecht von oben bliebe sonst ein haarfeiner Spalt zwischen zwei Kacheln
      const p = o + (a === 0 ? 2 : a === POS_N - 1 ? -2 : 0) + (b === 0 ? 2 : b === POS_N - 1 ? -2 : 0) * G, e = 0.3; x += (X[o] - X[p]) * e - DX[o] * skirt; y += (Y[o] - Y[p]) * e - DY[o] * skirt; z += (Z[o] - Z[p]) * e - DZ[o] * skirt; }
    pos[q] = x; pos[q + 1] = y; pos[q + 2] = z; pos[q + 3] = H[o];
  }
  let br = 0; for (let i = 0; i < pos.length; i += 4) br = Math.max(br, pos[i] * pos[i] + pos[i + 1] * pos[i + 1] + pos[i + 2] * pos[i + 2]);
  // Quader in den Achsen der Kachel (u-Achse, quer, hoch) für genaues Aussortieren; Abweichung (m) der Netze mit 2-, 4- und 8facher Maschenweite vom vollen Netz
  cubeDir(j.f, u0 + size / 2, v0 + size / 2, d); const ux = d[0], uy = d[1], uz = d[2], c = ux * A[0] + uy * A[1] + uz * A[2]; let tx = A[0] - ux * c, ty = A[1] - uy * c, tz = A[2] - uz * c; const m = 1 / Math.hypot(tx, ty, tz); tx *= m; ty *= m; tz *= m; const bx = uy * tz - uz * ty, by = uz * tx - ux * tz, bz = ux * ty - uy * tx;
  const box = [1e9, -1e9, 1e9, -1e9, 1e9, -1e9], err = [0, 0, 0], V = TILE_Q + 1; for (let b = 0; b < V; b++) for (let a = 0; a < V; a++) { const o = (b * 2 + 1) * G + a * 2 + 1, x = X[o], y = Y[o], z = Z[o], p = x * tx + y * ty + z * tz, q = x * bx + y * by + z * bz, w = (W[b * V + a] = x * ux + y * uy + z * uz); if (p < box[0]) box[0] = p; if (p > box[1]) box[1] = p; if (q < box[2]) box[2] = q; if (q > box[3]) box[3] = q; if (w < box[4]) box[4] = w; if (w > box[5]) box[5] = w; }
  for (let k = 0, s = 2; k < 3; k++, s *= 2) { let e = 0; for (let b = 0; b < TILE_Q; b += s) for (let a = 0; a < TILE_Q; a += s) { const o = b * V + a, p = W[o], q = W[o + s], r = W[o + s * V], t = W[o + s * V + s]; for (let y = 0; y <= s; y++) for (let x = 0; x <= s; x++) { const f = x / s, g = y / s, w = f >= g ? p + (q - p) * f + (t - q) * g : p + (r - p) * g + (t - r) * f, v = Math.abs(W[o + y * V + x] - w); if (v > e) e = v; } } err[k] = Math.max(e, k ? err[k - 1] : 0); }
  post({ t: 'tile', key: j.key, cx, cy, cz, hc, hmin, hmax, br: Math.sqrt(br), box, err, pos, nrm }, [pos.buffer, nrm.buffer]);
}

// ---------- Fernschatten ----------
/** letzte Ergebnisse je Stufe (gröber → feiner): liefern Verdeckung von außerhalb des feineren Ausschnitts */
const last: (null | { j: ShadeJob; S: Float32Array })[] = [null, null, null]; const chan = new MessageChannel(); let wake: (() => void) | null = null; chan.port1.onmessage = () => { const w = wake; wake = null; w?.(); };
const breathe = () => new Promise<void>((r) => { wake = r; chan.port2.postMessage(0); }); let running: Promise<void> = Promise.resolve();
function shade(j: ShadeJob) { return (running = running.then(() => shadeRun(j)).catch((e) => console.error('Fernschatten', e))); }
/** S(x) = höchste Schattenkante über x in Ebenenkoordinaten; T = Entfernung zum Verursacher. Rekursion spaltenweise von der Sonne weg. */
async function shadeRun(j: ShadeJob) {
  const h = hf!, R = h.R, n = j.n, px = (2 * j.half) / n, Hh = new Float32Array(n * n), { u, e, nn } = j;
  for (let y = 0; y < n; y++) { for (let x = 0; x < n; x++) { const a = (((x + 0.5) * px) - j.half) / R, b = (((y + 0.5) * px) - j.half) / R, c = Math.sqrt(Math.max(0.01, 1 - a * a - b * b)); const hh = h.height(u[0] * c + e[0] * a + nn[0] * b, u[1] * c + e[1] * a + nn[1] * b, u[2] * c + e[2] * a + nn[2] * b, px * 0.45); Hh[y * n + x] = (R + hh) * c - R; } if (y % 12 === 11) await breathe(); }
  const dot = (a: number[], b: number[]) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], sx = dot(j.sun, e), sy = dot(j.sun, nn), sz = dot(j.sun, u), hl = Math.hypot(sx, sy), S = new Float32Array(n * n), T = new Float32Array(n * n);
  if (hl < 0.03) S.fill(-1e6);
  else {
    const tan = sz / hl, ax = sx / hl, ay = sy / hl, mx = Math.abs(ax) >= Math.abs(ay), dm = mx ? Math.sign(ax) : Math.sign(ay), sl = mx ? ay / Math.abs(ax) : ax / Math.abs(ay), step = px * Math.sqrt(1 + sl * sl), drop = step * tan, P = last[j.k + 1];
    const outside = (x: number, y: number, hh: number) => { // Punkt am Rand: gröbere Stufe befragen
      if (P) { const a = ((x + 0.5) * px - j.half) / R, b = ((y + 0.5) * px - j.half) / R, c = Math.sqrt(Math.max(0.01, 1 - a * a - b * b)), q = P.j, D = [u[0] * c + e[0] * a + nn[0] * b, u[1] * c + e[1] * a + nn[1] * b, u[2] * c + e[2] * a + nn[2] * b], X = (dot(D, q.e) * R / q.half * 0.5 + 0.5) * q.n - 0.5, Y = (dot(D, q.nn) * R / q.half * 0.5 + 0.5) * q.n - 0.5, i = Math.floor(X), k = Math.floor(Y);
        if (i >= 0 && k >= 0 && i < q.n - 1 && k < q.n - 1) { const fx = X - i, fy = Y - k, o = k * q.n + i, s = (P.S[o] * (1 - fx) + P.S[o + 1] * fx) * (1 - fy) + (P.S[o + q.n] * (1 - fx) + P.S[o + q.n + 1] * fx) * fy, m = dot(D, q.u); if (s > -1e5) return ((R + s) / m) * c - R; } }
      return hh - Math.abs(drop) * 2 - 5; };
    for (let a = dm > 0 ? n - 1 : 0; a >= 0 && a < n; a -= dm) for (let b = 0; b < n; b++) { const x = mx ? a : b, y = mx ? b : a, o = y * n + x, a2 = a + dm, f = b + sl, i = Math.floor(f), w = f - i;
      if (a2 < 0 || a2 >= n || i < 0 || i + 1 >= n) { S[o] = outside(x, y, Hh[o]); T[o] = px * 8; continue; }
      const p = mx ? i * n + a2 : a2 * n + i, q = mx ? p + n : p + 1, A = Hh[p] * (1 - w) + Hh[q] * w, B = S[p] * (1 - w) + S[q] * w; if (A >= B) { S[o] = A - drop; T[o] = step; } else { S[o] = B - drop; T[o] = T[p] * (1 - w) + T[q] * w + step; } }
  }
  last[j.k] = { j, S }; const out = new Float32Array(n * n * 2); for (let i = 0; i < n * n; i++) { out[i * 2] = S[i]; out[i * 2 + 1] = T[i]; }
  post({ t: 'shade', k: j.k, id: j.id, data: out }, [out.buffer]);
}
