import { BufferAttribute, BufferGeometry, Mesh, Object3D } from 'three';
/** Mondantenne (props/horchposten.glb, `antenne`) zusammenlegen: vier Dipolarme an den Mast, drei Stützen an den Teller. Gelenke als [Abstand vom Mast, Höhe], Drehung ganz geklappt (rad) */
const ARM = { r: 0.07, y: 1.76, a: 0.876, at: [45, 135, 225, 315] }, LEG = { r: 0.03, y: 0.62, a: 0.223, at: [-90, 30, 150] }, dirs = (at: number[]) => at.map((d) => [Math.cos((d * Math.PI) / 180), Math.sin((d * Math.PI) / 180)]), A = dirs(ARM.at), S = dirs(LEG.at);
/** Punkt in Ruhelage → geklappt; arms, legs 0 = offen … 1 = am Mast. Ergebnis in `out`. `n` = Normale im selben Teil mitdrehen */
export function foldAntenna(out: Float32Array | number[], i: number, x: number, y: number, z: number, arms: number, legs: number, n?: Float32Array) {
  out[i] = x; out[i + 1] = y; out[i + 2] = z; const r = Math.hypot(x, z), arm = y > 0.95 && r > 0.088 && (y > 1.42 || r > 0.3); if (!arm && (y > 0.6 || r < 0.04)) return;
  const H = arm ? ARM : LEG; let c = 1, s = 0, u = -9; for (const d of arm ? A : S) { const q = x * d[0] + z * d[1]; if (q > u) { u = q; c = d[0]; s = d[1]; } } const w = z * c - x * s; if (!arm && (Math.abs(w) > 0.055 || Math.abs(u - 0.03 - (0.62 - y) * 0.627) > 0.065)) return; /* Teller und Kabel bleiben */
  const t = H.a * (arm ? arms : legs), C = Math.cos(t), D = Math.sin(t), du = u - H.r, dy = y - H.y, p = H.r + du * C + dy * D; out[i] = p * c - w * s; out[i + 1] = H.y - du * D + dy * C; out[i + 2] = p * s + w * c;
  if (n) { const a = n[i], b = n[i + 1], e = n[i + 2], nu = a * c + e * s, nw = e * c - a * s, m = nu * C + b * D; n[i] = m * c - nw * s; n[i + 1] = b * C - nu * D; n[i + 2] = m * s + nw * c; }
}
/** Eigene Punktdaten für eine getragene Antenne; set(k) klappt sie zusammen */
export function folder(root: Object3D) {
  const L: { rest: Float32Array; nrm: Float32Array; p: BufferAttribute; n: BufferAttribute }[] = []; root.traverse((o) => { const m = o as Mesh; if (!m.isMesh) return; const g = m.geometry, q = g.getAttribute('position'), v = g.getAttribute('normal'), rest = new Float32Array(q.count * 3), nrm = new Float32Array(q.count * 3); for (let i = 0; i < q.count; i++) { rest[i * 3] = q.getX(i); rest[i * 3 + 1] = q.getY(i); rest[i * 3 + 2] = q.getZ(i); nrm[i * 3] = v.getX(i); nrm[i * 3 + 1] = v.getY(i); nrm[i * 3 + 2] = v.getZ(i); }
    const p = new BufferAttribute(rest.slice(), 3), n = new BufferAttribute(nrm.slice(), 3), geo = new BufferGeometry(); for (const k in g.attributes) if (k !== 'tangent') geo.setAttribute(k, k === 'position' ? p : k === 'normal' ? n : g.attributes[k]); geo.setIndex(g.index); geo.boundingSphere = g.boundingSphere; m.geometry = geo; L.push({ rest, nrm, p, n }); });
  return { set(k: number) { for (const e of L) { const P = e.p.array as Float32Array, N = e.n.array as Float32Array; N.set(e.nrm); for (let i = 0; i < P.length; i += 3) foldAntenna(P, i, e.rest[i], e.rest[i + 1], e.rest[i + 2], k, k, N); e.p.needsUpdate = e.n.needsUpdate = true; } } };
}
