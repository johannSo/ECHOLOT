/** Eisbaukasten: scharfkantig gebrochenes Eis (Schollen, Blöcke, Bruchwände) aus wenigen ebenen Vielecken samt passendem Material.
 *  Jedes Vieleck kennt den Abstand zu seiner Kante (aE.x, m): daraus macht das Material Fasen, helle durchscheinende Bruchkanten und Reif, ohne ein Dreieck mehr.
 *  aE = (Kantenabstand, Höhe über Boden, Frische 0 verwittert … 1 blauer Neubruch, Zufall je Fläche). */
import { BufferAttribute, BufferGeometry, Color, ShaderMaterial, Side, FrontSide, type Matrix3, type Mesh, Vector2, Vector3, Vector4 } from 'three';
import type { Terrain } from '../../render/terrain';
import { CSM_SEL, FARSH_GLSL, SURF_GLSL } from '../../render/terrain';
import { LAMP_GLSL, NOISE_GLSL, U } from '../../render/shared';
import { dirToCube, FACE_U } from '../../world/height';

export const rnd = (s: number) => () => ((s = (s * 48271) % 2147483647) / 2147483647);
type V = Vector3; const v3 = (x: number, y: number, z: number) => new Vector3(x, y, z);
export interface BlockOpts { rot?: number; tilt?: number; /** Kantenlängen relativ zu size */ box?: [number, number, number]; cuts?: number; fresh?: number; sink?: number }
export interface RaftOpts { x: number; z: number; hx: number; hz: number; /** Grad, im Uhrzeigersinn von Nord */ rot: number; /** Höhe der Oberfläche über y */ h: number; y: number; tilt?: [number, number]; /** Breite der Bruchfacetten */ facet?: number; ridges?: number; deep?: number; corners?: number; /** Bodenhöhe an der Wand: Salzfuß und Kontaktschatten folgen ihr */ ground?: (x: number, z: number) => number; /** größter Ausbruch an der Oberkante (m) und Zahl der Absätze, für hohe Wände */ brk?: number; steps?: number }

export class IceMesh {
  private P: number[] = []; private N: number[] = []; private E: number[] = []; readonly r: () => number; constructor(seed: number) { this.r = rnd(seed); }
  get tris() { return this.P.length / 9; }
  /** ebenes Vieleck; out = Punkt im Inneren (Außenseite zeigt davon weg) oder Richtung mit dir=true */
  poly(p: V[], y0: number | number[], fresh: number, out: V, dir = false) {
    const g = (i: number) => (typeof y0 === 'number' ? y0 : y0[i]); let gc = 0; for (let i = 0; i < p.length; i++) gc += g(i) / p.length; const c = _c.set(0, 0, 0); for (const q of p) c.add(q); c.divideScalar(p.length); const n = _n.set(0, 0, 0); for (let i = 0; i < p.length; i++) { const a = p[i], b = p[(i + 1) % p.length]; n.x += (a.y - b.y) * (a.z + b.z); n.y += (a.z - b.z) * (a.x + b.x); n.z += (a.x - b.x) * (a.y + b.y); } if (n.lengthSq() < 1e-10) return; n.normalize();
    const flip = (dir ? n.dot(out) : _d.copy(c).sub(out).dot(n)) < 0; if (flip) n.negate(); const id = this.r(), f = Math.min(1, Math.max(0, fresh + (this.r() - 0.5) * 0.35));
    for (let i = 0; i < p.length; i++) { const ia = flip ? (i + 1) % p.length : i, ib = flip ? i : (i + 1) % p.length, a = p[ia], b = p[ib], l = _d.copy(b).sub(a).length(); if (l < 1e-4) continue; const e = _e.copy(c).sub(a).cross(_d).length() / l;
      this.P.push(c.x, c.y, c.z, a.x, a.y, a.z, b.x, b.y, b.z); for (let k = 0; k < 3; k++) this.N.push(n.x, n.y, n.z); this.E.push(e, c.y - gc, f, id, 0, a.y - g(ia), f, id, 0, b.y - g(ib), f, id); }
  }
  /** Dreieck mit vorgegebenem Kantenabstand je Ecke: so bleiben gedachte Teilungslinien unsichtbar und nur echte Bruchkanten zeichnen sich ab */
  private tri(p: V[], y0: number[], e: number[], f: number, id: number, out: V) {
    const n = _n.copy(p[1]).sub(p[0]).cross(_d.copy(p[2]).sub(p[0])); if (n.lengthSq() < 1e-10) return; n.normalize(); const o = n.dot(out) < 0 ? [0, 2, 1] : [0, 1, 2]; if (o[1] === 2) n.negate(); for (const i of o) { this.P.push(p[i].x, p[i].y, p[i].z); this.N.push(n.x, n.y, n.z); this.E.push(e[i], p[i].y - y0[i], f, id); }
  }
  /** halbes Viereck a-b-c, dessen Seite a-c nur eine Knicklinie ist */
  private half(a: V, b: V, c: V, ya: number, yb: number, yc: number, f: number, id: number, out: V) {
    const m = a.clone().add(c).multiplyScalar(0.5), da = (q: V, r: V) => { const l = _d.copy(r).sub(q).length(); return l < 1e-4 ? 0 : _e.copy(m).sub(q).cross(_d).length() / l; }, e = Math.min(da(a, b), da(b, c)), ym = (ya + yc) / 2; this.tri([a, b, m], [ya, yb, ym], [0, 0, e], f, id, out); this.tri([b, c, m], [yb, yc, ym], [0, 0, e], f, id, out);
  }
  quad(a: V, b: V, c: V, d: V, y0: number | [number, number], fresh: number, out: V) { // windschief: zwei Bruchflächen mit weichem Knick dazwischen; y0 = Boden an der Seite a/d und b/c
    const [g0, g1] = typeof y0 === 'number' ? [y0, y0] : y0, n = _n.copy(b).sub(a).cross(_d.copy(c).sub(a)).normalize(); if (Math.abs(_e.copy(d).sub(a).dot(n)) < 0.03) { this.poly([a, b, c, d], [g0, g1, g1, g0], fresh, out, true); return; }
    const id = this.r(), f = Math.min(1, Math.max(0, fresh + (this.r() - 0.5) * 0.35)); if (this.r() < 0.5) { this.half(a, b, c, g0, g1, g1, f, id, out); this.half(c, d, a, g1, g0, g0, f, id, out); } else { this.half(b, c, d, g1, g1, g0, f, id, out); this.half(d, a, b, g0, g0, g1, f, id, out); } }
  /** kantiger Block: Quader, von Zufallsebenen beschnitten */
  block(x: number, y: number, z: number, size: number, o: BlockOpts = {}) {
    const r = this.r, B = o.box ?? [1, 0.45 + 0.5 * r(), 0.55 + 0.45 * r()], h = [B[0] / 2, B[1] / 2, B[2] / 2]; let F: V[][] = [];
    for (let a = 0; a < 3; a++) for (const s of [-1, 1]) { const u = (a + 1) % 3, w = (a + 2) % 3, f: V[] = []; for (const [i, j] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) { const q = [0, 0, 0]; q[a] = s * h[a]; q[u] = i * h[u]; q[w] = j * h[w]; f.push(v3(q[0], q[1], q[2])); } F.push(f); }
    for (let k = 0; k < (o.cuts ?? 5); k++) { const t = r() * 6.283, c = r() * 1.7 - 0.7, s = Math.sqrt(1 - Math.min(1, c * c)), n = v3(Math.cos(t) * s, c, Math.sin(t) * s), sup = Math.abs(n.x) * h[0] + Math.abs(n.y) * h[1] + Math.abs(n.z) * h[2], d = sup * (0.52 + 0.36 * r()), cap: V[] = [], G: V[][] = [];
      for (const f of F) { const g: V[] = []; for (let i = 0; i < f.length; i++) { const a = f[i], b = f[(i + 1) % f.length], da = a.dot(n) - d, db = b.dot(n) - d; if (da <= 0) g.push(a); if (da < 0 !== db < 0) { const q = a.clone().lerp(b, da / (da - db)); g.push(q); cap.push(q); } } if (g.length > 2) G.push(g); }
      if (cap.length > 2) { const m = cap.reduce((a, b) => a.add(b), v3(0, 0, 0)).divideScalar(cap.length), e = v3(n.y, -n.x, 0); if (e.lengthSq() < 0.01) e.set(0, n.z, -n.y); e.normalize(); const g = n.clone().cross(e), ang = (q: V) => Math.atan2(_d.copy(q).sub(m).dot(g), _d.dot(e)); const s2 = cap.map((q) => ({ q, a: ang(q) })).sort((a, b) => a.a - b.a).map((q) => q.q); G.push(s2.filter((q, i) => q.distanceToSquared(s2[(i + 1) % s2.length]) > 1e-6)); } F = G; }
    const ty = o.rot ?? r() * 6.283, tl = (o.tilt ?? 0.35) * (r() - 0.5) * 2, tk = r() * 6.283, X = v3(1, 0, 0).applyAxisAngle(_y, ty), ax = v3(Math.cos(tk), 0, Math.sin(tk)); void X; const top = y + size * (h[1] - B[1] * (o.sink ?? 0.25)), C = v3(x, top, z), fr = o.fresh ?? 0.35;
    for (const f of F) { const w = f.map((q) => q.clone().multiplyScalar(size).applyAxisAngle(_y, ty).applyAxisAngle(ax, tl).add(C)); let hi = -1e9; for (const q of w) hi = Math.max(hi, q.y); if (hi < y - 0.05 * size) continue; /* ganz im Boden */ this.poly(w, y, fr, C); }
  }
  /** gebrochene Scholle: vieleckiger Umriss, Bruchwände aus Facetten mit Absätzen, ausgebrochene Oberkante, alte Rücken obenauf. Liefert den Umriss für Schutt am Fuß */
  raft(o: RaftOpts): { x: number; z: number; nx: number; nz: number }[] {
    const r = this.r, n = o.corners ?? 8 + Math.floor(r() * 4), w = (o.rot * Math.PI) / 180, cw = Math.cos(w), sw = Math.sin(w), H = o.h, fw = o.facet ?? 4, deep = o.deep ?? 2.5, ring: { u: number; v: number }[] = [];
    for (let i = 0; i < n; i++) { const a = ((i + (r() - 0.5) * 0.75) / n) * 6.283, c = Math.cos(a), s = Math.sin(a), k = 1 / Math.pow(Math.pow(Math.abs(c), 3) + Math.pow(Math.abs(s), 3), 1 / 3), q = 0.82 + 0.26 * r(); ring.push({ u: c * k * o.hx * q, v: s * k * o.hz * q }); }
    const at = (u: number, v: number) => ({ x: o.x + u * cw + v * sw, z: o.z + u * sw - v * cw }), top = (x: number, z: number) => o.y + H + (x - o.x) * (o.tilt?.[0] ?? 0) + (z - o.z) * (o.tilt?.[1] ?? 0);
    const Q: { x: number; z: number; nx: number; nz: number }[] = []; for (let i = 0; i < n; i++) { const a = at(ring[i].u, ring[i].v), q = ring[(i + 1) % n], b = at(q.u, q.v), l = Math.hypot(b.x - a.x, b.z - a.z), m = Math.max(1, Math.round(l / fw)); let nx = (b.z - a.z) / l, nz = -(b.x - a.x) / l; if (nx * (a.x - o.x) + nz * (a.z - o.z) < 0) { nx = -nx; nz = -nz; }
      for (let k = 0; k < m; k++) { const t = (k + (k ? (r() - 0.5) * 0.8 : 0)) / m, d = k ? (r() - 0.55) * fw * 0.8 : 0; Q.push({ x: a.x + (b.x - a.x) * t + nx * d, z: a.z + (b.z - a.z) * t + nz * d, nx, nz }); } }
    // je Eckpunkt: Oberkante, Ausbruch (Tiefe c, Rücksprung s), Absatz darunter
    const ph = r() * 6, K = Q.map((q, i) => { const y1 = top(q.x, q.z), a = (i / Q.length) * 6.283, sl = Math.max(0, Math.sin(a * 3 + ph) * 0.6 + Math.sin(a * 7 + ph * 2.3) * 0.5 - 0.25), big = r() < 0.22 + 0.4 * sl, e = Math.min(o.brk ?? 1e9, Math.max(0.6, y1 - o.y)), c = e * Math.min(0.85, (big ? 0.18 + 0.4 * r() : 0.03 + 0.12 * r()) + sl * 0.5), s = fw * (big ? 0.5 + 0.8 * r() : 0.12 + 0.3 * r()) + e * sl * 0.5, n1 = o.steps ?? 1, L: V[][] = []; let b = 0; for (let j = 1; j <= n1; j++) { const hm = o.y + (y1 - c - o.y) * (n1 < 2 ? 0.22 + 0.45 * r() : 1 - j / (n1 + 1) + (r() - 0.5) * 0.09), b1 = b + fw * (0.05 + 0.45 * r() * r()) * (n1 < 2 ? 1 : 0.7); L.push([v3(q.x + q.nx * b, hm, q.z + q.nz * b), v3(q.x + q.nx * b1, hm - 0.25 * (b1 - b), q.z + q.nz * b1)]); b = b1; } const tx = q.x - q.nx * s, tz = q.z - q.nz * s; return { q, g: o.ground ? o.ground(q.x + q.nx * 0.8, q.z + q.nz * 0.8) : o.y, t: v3(tx, top(tx, tz), tz), f: v3(q.x, y1 - c, q.z), L, b: v3(q.x + q.nx * (b + 0.12 * e), o.y - deep, q.z + q.nz * (b + 0.12 * e)) }; });
    const C = v3(o.x, o.y + H * 0.5, o.z), up = v3(0, 1, 0), N = K.length; for (let i = 0; i < N; i++) { const a = K[i], b = K[(i + 1) % N], out = v3(a.q.nx + b.q.nx, 0.15, a.q.nz + b.q.nz).normalize(), fr = 0.25 + 0.6 * r(), g: [number, number] = [a.g, b.g]; this.quad(a.f, b.f, b.t, a.t, g, fr + 0.2, _o.copy(out).setY(0.8)); let pa = a.f, pb = b.f; for (let j = 0; j < a.L.length; j++) { const [m, m2] = a.L[j], [q, q2] = b.L[j]; this.quad(m, q, pb, pa, g, fr - 0.1 * j, out); this.quad(m2, q2, q, m, g, 0, up); pa = m2; pb = q2; } this.quad(a.b, b.b, pb, pa, g, fr - 0.2, out); }
    void C; const cen = v3(o.x, top(o.x, o.z), o.z); for (let i = 0; i < N; i++) { const a = K[i].t, b = K[(i + 1) % N].t, l = Math.max(1e-3, _d.copy(b).sub(a).length()), e = _e.copy(cen).sub(a).cross(_d).length() / l; this.tri([cen, a, b], [o.y, o.y, o.y], [e, 0, 0], 0, 0.37, up); }
    // alte Doppelrücken: schmale Dachprofile quer über die Scholle
    const R = o.ridges ?? 0, th = r() * 3.14, dx = Math.cos(th), dz = Math.sin(th); for (let k = 0; k < R; k++) { const off = ((k + 0.5) / R - 0.5) * 2 * Math.min(o.hx, o.hz) * 0.9 + (r() - 0.5) * 2, wd = (0.5 + 0.9 * r()) * Math.min(3, H * 0.22), pts: V[] = []; const tt: number[] = []; const lx = o.x - dz * off, lz = o.z + dx * off;
      for (let i = 0; i < N; i++) { const a = K[i].t, b = K[(i + 1) % N].t, ex = b.x - a.x, ez = b.z - a.z, det = dx * ez - dz * ex; if (Math.abs(det) < 1e-6) continue; const t = ((a.x - lx) * ez - (a.z - lz) * ex) / det, q = ((a.x - lx) * dz - (a.z - lz) * dx) / det; if (q >= 0 && q < 1) tt.push(t); } if (tt.length < 2) continue; tt.sort((a, b) => a - b); const t0 = tt[0] + 1 + 0.12 * H, t1 = tt[tt.length - 1] - 1 - 0.12 * H, m = Math.max(2, Math.round((t1 - t0) / 5)); void pts; if (t1 - t0 < 4) continue;
      let pa: V[] | null = null; for (let i = 0; i <= m; i++) { const t = t0 + ((t1 - t0) * i) / m, x = lx + dx * t, z = lz + dz * t, y = top(x, z), hh = wd * (0.35 + 0.5 * r()), ww = wd * (0.8 + 0.5 * r()), cur = [v3(x - dz * ww, y - 0.1, z + dx * ww), v3(x + (r() - 0.5) * 0.5, y + hh, z + (r() - 0.5) * 0.5), v3(x + dz * ww, y - 0.1, z - dx * ww)]; if (pa) { this.quad(pa[0], cur[0], cur[1], pa[1], o.y, 0.1, _o.set(-dz, 1, dx)); this.quad(pa[1], cur[1], cur[2], pa[2], o.y, 0.1, _o.set(dz, 1, -dx)); } pa = cur; } }
    return Q;
  }
  geometry(): BufferGeometry { const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(this.P), 3)); g.setAttribute('normal', new BufferAttribute(new Float32Array(this.N), 3)); g.setAttribute('aE', new BufferAttribute(new Float32Array(this.E), 4)); g.computeBoundingSphere(); g.computeBoundingBox(); return g; }
}
const _c = new Vector3(), _n = new Vector3(), _d = new Vector3(), _e = new Vector3(), _o = new Vector3(), _y = new Vector3(0, 1, 0);

/** Nur in Kaskaden mit halber Kantenlänge min…max Schatten werfen: Fernes fehlt in den nahen, Kleinkram in der weiten */
export function shadowRange(m: Mesh, min: number, max: number) {
  m.onBeforeShadow = (_r, _o, _c, sc: any) => { if (sc.right < min || sc.right > max) m.geometry.setDrawRange(0, 0); }; m.onAfterShadow = () => { m.geometry.setDrawRange(0, Infinity); };
}
export interface IceLook { /** In einer Spalte: Höhe des Rands (Objektachsen), Abnahme des Himmelslichts je m Tiefe */ pit?: [number, number]; /** Farbe des verwitterten Eises, des frischen Bruchs, des Reifs obenauf */ old?: [number, number, number]; fresh?: [number, number, number]; frost?: [number, number, number]; /** Verfärbung am Fuß und in Adern */ stain?: [number, number, number]; /** Höhe des verfärbten Fußes (m), Stärke der Adern, Reif auf flachen Flächen 0…1, waagerechte Bänderung 0…1 */ k?: [number, number, number, number]; rough?: number; spec?: number; sss?: number; /** Leuchten der Kanten */ edge?: number; glint?: number; side?: Side }
/** Material: ebene Bruchflächen mit Fase, innere Schleier und Risse in Scheintiefe, durchscheinende Kanten, Reif, Salz */
export function iceMaterial(T: Terrain, o: IceLook = {}): ShaderMaterial {
  const c = (a: [number, number, number]) => ({ value: new Color(...a) });
  return new ShaderMaterial({ name: 'bruch-eis', lights: true, side: o.side ?? FrontSide, uniforms: { ...T.mat.uniforms, uPlanet: U.uPlanet, uOld: c(o.old ?? [0.78, 0.82, 0.86]), uFresh: c(o.fresh ?? [0.50, 0.69, 0.84]), uFrost: c(o.frost ?? [0.86, 0.88, 0.9]), uStain: c(o.stain ?? [0.42, 0.25, 0.16]), uK: { value: new Vector4(...(o.k ?? [0.6, 0.4, 0.8, 0.2])) }, uS: { value: new Vector4(o.rough ?? 0.42, o.spec ?? 0.9, o.sss ?? 0.5, o.edge ?? 1) }, uGl: { value: o.glint ?? 0.8 }, /* Rand einer Spalte: darunter verliert sich das Himmelslicht (Höhe, Abnahme je m) */ uPit: { value: new Vector2(...(o.pit ?? [-1e6, 0])) } },
    vertexShader: `#include <common>
#include <shadowmap_pars_vertex>
in vec4 aE; uniform vec4 uPlanet; out vec3 vRel; flat out vec3 vN; out vec4 vE; out vec3 vP; flat out vec3 vNl;
void main(){ vRel=(modelMatrix*vec4(position,1.)).xyz; vN=mat3(modelMatrix)*normal; vNl=normal; vE=aE; vP=position; vec3 NRM=normalize(vRel-uPlanet.xyz); gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.);
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*vec4(vRel+normalize(vN)*directionalLightShadows[i].shadowNormalBias*1.6,1.);
 #endif
}`, fragmentShader: `precision highp sampler2DArray;
#include <common>
#include <packing>
#include <lights_pars_begin>
#include <shadowmap_pars_fragment>
in vec3 vRel; flat in vec3 vN; in vec4 vE; in vec3 vP; flat in vec3 vNl; uniform sampler2DArray uDetA,uDetN; uniform vec3 uSizes,uMeans; uniform vec4 uPlanet,uK,uS; uniform vec2 uPit; uniform float uGl,uPix; uniform vec3 uOld,uFresh,uFrost,uStain,uSunDir,uSunColor,uAmbSky,uAmbGround;
${LAMP_GLSL}${NOISE_GLSL}${SURF_GLSL}${FARSH_GLSL}${CSM_SEL}
float fb(vec3 p){ return vn3(p)*.55+vn3(p*2.3+7.)*.3+vn3(p*5.1+3.)*.15; }
/* gerade, verheilte Bruchflächen: Scharen von Ebenen, je Streifen eine mit zufälliger Lage und Länge */
float seams(vec3 p,float L,float w,float sd){ float s=0.; for(int k=0;k<3;k++){ float fk=float(k)+sd; vec3 d=normalize(vec3(sin(fk*2.4+.6),.55*sin(fk*4.1),cos(fk*2.4+.6))); vec3 g=normalize(cross(d,vec3(.3,1.,.2))); float t=dot(p,d)/L+.05*sin(dot(p,g)*2.1/L+fk), i=floor(t), h=h12(vec2(i,fk*7.)); float x=abs(t-i-.2-.6*h)*L, on=step(.35,h12(vec2(i+31.*floor(dot(p,g)/(L*2.3)+h*9.),fk*3.))); float f=fwidth(t)*L+1e-5; s=max(s,on*smoothstep(w+f,w*.2,x)*min(1.,w*2./f)); } return s; }
/* Bruchmuster auf der Fläche: Zellen mit eigener Neigung. xy = Neigung, z = Abstand zur Zellgrenze, w = Zufall */
vec4 chips(vec2 p){ vec2 n=floor(p),f=p-n, id=vec2(0.),mr=vec2(0.); float d1=9.,d2=9.; for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){ vec2 g=vec2(i,j),r=g+vec2(h12(n+g),h12(n+g+41.7))-f; float d=dot(r,r); if(d<d1){ d2=d1; d1=d; id=n+g; mr=r; } else if(d<d2) d2=d; } return vec4(h12(id+3.3)-.5,h12(id+9.1)-.5,sqrt(d2)-sqrt(d1),h12(id+17.7)); }
void main(){ vec3 V=normalize(-vRel), up=normalize(vRel-uPlanet.xyz), N0=normalize(vN); if(!gl_FrontFacing) N0=-N0; float dist=length(vRel), px=dist*uPix; vec3 nl=normalize(vNl);
 // Ebene der Bruchfläche: u waagerecht, v hangauf
 vec3 tl=abs(nl.y)>.985?vec3(1.,0.,0.):normalize(cross(vec3(0.,1.,0.),nl)), bl=cross(nl,tl); vec2 uv=vec2(dot(vP,tl),dot(vP,bl)); vec3 T=normalize(cross(up,N0)+vec3(1e-4,0.,2e-4)), B=cross(N0,T);
 float e=vE.x, h=vE.y, steep=1.-smoothstep(.45,.8,nl.y); 
 // Fase: Normale kippt an der Kante nach außen
 vec3 qx=dFdx(vRel),qy=dFdy(vRel); float ex=dFdx(e),ey=dFdy(e); vec3 r1=cross(qy,N0),r2=cross(N0,qx); float det=dot(qx,r1); vec3 gr=(r1*ex+r2*ey)*sign(det)/max(abs(det),1e-12); float gl=length(gr); gr=gl>1e-4?gr/gl:vec3(0.);
 float wob=vn2(uv*1.7+vE.w*31.), bt=.018+.10*wob*wob, bw=max(bt,px*.9), bev=exp(-e/bw)*min(1.,bt/bw);
 vec3 w=vP*vec3(1.,.8,1.); float n1=fb(w*.55+vE.w*9.), n2=fb(w*2.6);
 // feine Körnung aus dem Fels- und dem Bodensatz des Geländes
 float s=uSizes.z*1.4, fd=smoothstep(s*50.,s*8.,dist); vec2 q=uv/s+vE.w*7.; vec4 dt=texture(uDetA,vec3(q,2.)); vec3 dn=texture(uDetN,vec3(q,2.)).xyz*2.-1.; vec3 d2=texture(uDetN,vec3(uv/uSizes.x*.5,0.)).xyz*2.-1.;
 // kleinere Bruchflächen in der großen: zwei Maßstäbe, an steilen Wänden senkrecht gestreckt
 vec2 cu=(uv+.35*vec2(vn2(uv*.8),vn2(uv*.8+9.)))*mix(vec2(1.),vec2(1.,.55),steep)+vE.w*37.; float cf1=smoothstep(.9,.25,px), cf2=smoothstep(.25,.06,px); vec4 c1=chips(cu*.62)*cf1, c2=chips(cu*2.3+5.)*cf2; float cs=.35+.65*steep; float ck=(smoothstep(.10+px,.0,c1.z)*cf1+.6*smoothstep(.12+px*3.,.0,c2.z)*cf2*step(.35,c1.w))*cs;
 vec2 md=(c1.xy*.62+c2.xy*.42*step(.3,c1.w))*cs+vec2(n1-.5,vn2(uv*.9+3.)-.5)*.16; // muschelige Wölbung
 vec3 N=normalize(N0-gr*bev*.75+T*(md.x-dn.x*.35*fd-d2.x*.25*fd*steep)+B*(md.y-dn.y*.35*fd-d2.y*.25*fd*steep)); { float k=dot(N,V); if(k<.04) N=normalize(N+V*(.04-k)); }
 // ---- Farbe ----
 float fr=clamp(vE.z+(n1-.5)*.7,0.,1.)*steep; vec3 alb=mix(uOld,uFresh,fr*.85);
 // Schleier und Risse in Scheintiefe: verschieben sich mit dem Blick
 vec3 Vl=vec3(dot(V,T),dot(V,B),max(dot(V,N0),.25)); vec3 deep=vP-(tl*Vl.x+bl*Vl.y)/Vl.z*.35-nl*.35; float ve=seams(deep,2.6,.03,1.)*.8+seams(vP+7.,1.1,.012,4.)*.45; float cloud=smoothstep(.35,.75,fb(deep*.9+4.));
 alb=mix(alb,uOld*1.08,cloud*.45*steep); alb*=.86+.28*mix(.5,c1.w,cf1); alb+=ve*steep*.16*smoothstep(260.,30.,dist); alb=mix(alb,uFrost,ck*.30); alb*=mix(1.,.62+.76*dt.a,.5*fd);
 // ferne Wände: senkrechte Rippen und Schichten, damit große Flächen nicht glatt wirken
 { float ra=vn2(vec2(uv.x*.35+vE.w*9.,uv.y*.06)), rb=vn2(vec2(uv.x*.9+vE.w*23.,uv.y*.16+4.)), k=steep*uS.w*smoothstep(2.4,1.,px); alb*=mix(1.,(.70+.5*ra)*(.80+.4*rb),k); N=normalize(N+T*((ra-.5)*.55+(rb-.5)*.45)*k); }
 // waagerechte Bänder (Lagen aus Salz und klarem Eis)
 if(uK.w>0.){ float y=vP.y+.8*n1+.03*vP.x+.02*vP.z, a=max(vn2(vec2(y*.55,3.)),.92*vn2(vec2(y*.13,17.))), b=vn2(vec2(y*2.3,9.)), c=vn2(vec2(y*7.,1.)); alb*=1.-uK.w*steep*(.55*smoothstep(.45,.75,a)+.3*smoothstep(.5,.8,b)+.15*c); alb=mix(alb,uStain*1.2,uK.w*steep*.5*smoothstep(.66,.8,b)*smoothstep(.4,.6,n2)); }
 // Salz: am Fuß hochgezogen und in Adern
 float zu=vn2(vec2(uv.x*.55+vE.w*17.,3.)); float st=(1.-smoothstep(0.,uK.x*(.25+3.4*zu*zu*zu+1.2*n1),h+(n2-.4)*uK.x))*(.30+.6*n2)+uK.y*steep*(.8*ve*smoothstep(.35,.6,n1)+ck*smoothstep(.5,.72,n1*.7+n2*.3)+.55*smoothstep(.62,.8,n1)*(1.-smoothstep(0.,3.,h))); alb=mix(alb,uStain*(.75+.6*n2),clamp(st,0.,.92));
 // Reif und Schnee auf allem, was nach oben zeigt
 float fro=uK.z*smoothstep(.42,.80,nl.y+(n2-.5)*.5+(dt.a-.5)*.25*fd); alb=mix(alb,uFrost*(.90+.2*n2),fro);
 // Kante: zerstoßenes, helles Eis
 float et=.05+.16*wob, ew=max(et,px*1.2), eg=exp(-e/ew)*min(1.,et/ew); alb=mix(alb,max(uFrost,alb),eg*.55*uS.w*(1.-.6*clamp(st,0.,1.)));
 // ---- Licht ----
 float gn=dot(N0,uSunDir), sh=gn>-.15?sunCsm():0.; if(sh>0.) sh*=farShadow(vRel+N0*2.,up,0.); float hor=smoothstep(-.09,0.,dot(up,uSunDir)+.045); sh*=hor*smoothstep(-.06,.05,gn);
 float rg=mix(uS.x*(.7+.6*n2),.85,max(fro,clamp(st,0.,1.))); vec4 M=vec4(.05,clamp(rg,.12,1.),uS.y*(1.-.85*max(fro,clamp(st,0.,1.))),uS.z*(1.-.5*clamp(st,0.,1.)));
 vec3 L0=uSunColor; vec3 col=surfBRDF(alb,N,V,uSunDir,M)*L0*sh; float ao=mix(.45,1.,smoothstep(-.1,.9,h))*(.75+.25*smoothstep(0.,.5,e)); float pit=exp(-uPit.y*max(0.,uPit.x-vP.y)); vec3 am=(uAmbSky*skyVis(N,up)+uAmbGround*(.09+.60*(.5-.5*dot(N,up))))*pit;
 col+=alb*RECIPROCAL_PI*am*ao*vec3(.94,.99,1.12);
 // Licht im Eis: von der Sonnenseite durchgestreut, stärker an dünnen Kanten; im Gegenlicht glimmen sie
 float th=exp(-e*1.1)*smoothstep(.6,.15,px), bk=pow(max(0.,dot(-V,uSunDir)),3.); col+=uS.w*L0*hor*vec3(.40,.70,1.)*(1.-.8*clamp(st,0.,1.))*(.012+.05*th*(1.-smoothstep(-.2,.5,gn))*(.5+2.*bk)+.030*fr*(1.-sh))*(.35+.65*smoothstep(-.6,.3,gn))*smoothstep(-.1,1.2,h);
 // Glitzern
 if(uGl>0.&&dist<32.&&sh>0.){ float gs=exp2(ceil(log2(max(px*1.6,.004)))); vec2 c=floor(uv/gs); vec3 r=vec3(h12(c),h12(c+71.3),h12(c+153.7)); vec3 g=normalize(N+(T*(r.x-.5)+B*(r.y-.5))*1.5); vec2 f=fract(uv/gs)-.5; col+=L0*sh*uGl*smoothstep(.9993,.9999,dot(g,normalize(uSunDir+V)))*step(.5,r.z)*smoothstep(.25,.02,dot(f,f))*3.*smoothstep(32.,8.,dist); }
 { vec3 R=reflect(-V,N); float f=(.03+.97*pow(1.-max(dot(N,V),0.),5.))*M.z*(1.-M.y*.8); col+=uAmbSky*pit*f*smoothstep(-.1,.3,dot(R,up))*RECIPROCAL_PI; }
 for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L); if(E.r+E.g+E.b>0.) col+=(surfBRDF(alb,N,V,L,M)+vec3(.10,.22,.34)*.10*(.3+th))*E; }
 gl_FragColor=vec4(col,1.); }` });
}

// ================================================================================================================================
// Bruchwände als Relief: ein Netz aus Zeilen und Spalten, in mehreren Maßstäben verschoben, mit geglätteten Staubauflagen.
// Anders als IceMesh gibt es hier keine ebenen Vielecke; das Material ist der Geländeshader selbst, darum bleibt am Übergang zum Regolith keine Naht.
// ================================================================================================================================
const h3 = (x: number, y: number, z: number) => { let n = Math.imul(x, 374761393) ^ Math.imul(y, 668265263) ^ Math.imul(z, 2147483629); n = Math.imul(n ^ (n >>> 13), 1274126177); n = Math.imul(n ^ (n >>> 16), 1911520717); return ((n ^ (n >>> 15)) >>> 0) / 4294967295; };
const fade = (t: number) => t * t * t * (t * (t * 6 - 15) + 10), lerp = (a: number, b: number, t: number) => a + (b - a) * t;
export const smooth = (a: number, b: number, x: number) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
/** glattes Rauschen −1…1 */
export function noise(x: number, y: number, z = 0): number {
  const i = Math.floor(x), j = Math.floor(y), k = Math.floor(z), u = fade(x - i), v = fade(y - j), w = fade(z - k), a = lerp(lerp(h3(i, j, k), h3(i + 1, j, k), u), lerp(h3(i, j + 1, k), h3(i + 1, j + 1, k), u), v), b = lerp(lerp(h3(i, j, k + 1), h3(i + 1, j, k + 1), u), lerp(h3(i, j + 1, k + 1), h3(i + 1, j + 1, k + 1), u), v); return lerp(a, b, w) * 2 - 1; }
export function fbm(x: number, y: number, z = 0, oct = 4): number { let s = 0, a = 0.55; for (let o = 0; o < oct; o++) { s += a * noise(x, y, z); a *= 0.5; const t = x * 1.62 + y * 1.18; y = y * 1.62 - x * 1.18 + 5.3; x = t + 1.7; z = z * 2.02 + 3.1; } return s; }
/** Kluftkörper: jede Zelle steht um einen eigenen Betrag vor und ist leicht gekippt, dazwischen eine Fuge. w = Breite des Übergangs (Zelleinheiten, mindestens gut eine Masche), Ergebnis etwa −1…1 */
export function blocks(x: number, y: number, seed: number, w = 0.2, groove = 0.35): number {
  const i = Math.floor(x), j = Math.floor(y); let d1 = 9, d2 = 9, v1 = 0, v2 = 0; for (let b = -1; b <= 1; b++) for (let a = -1; a <= 1; a++) { const p = i + a, q = j + b, dx = p + 0.12 + 0.76 * h3(p, q, seed) - x, dy = q + 0.12 + 0.76 * h3(p, q, seed + 1) - y, d = dx * dx + dy * dy; if (d >= d2) continue; const v = h3(p, q, seed + 2) * 2 - 1 + dx * (h3(p, q, seed + 3) - 0.5) * 1.5 + dy * (h3(p, q, seed + 4) - 0.5) * 1.1; if (d < d1) { d2 = d1; v2 = v1; d1 = d; v1 = v; } else { d2 = d; v2 = v; } }
  const e = Math.sqrt(d2) - Math.sqrt(d1), t = 0.5 + 0.5 * smooth(0, w * 2, e); return lerp(v2, v1, t) - groove * Math.exp(-(e * e) / (w * w * 0.6)); }

/** Gitterfläche nu × nv. Reihenfolge: Spalten i laufen von außen gesehen nach rechts, Zeilen j nach unten (sonst flip) */
export class Sheet {
  readonly P: Float32Array; readonly N: Float32Array; /** Staubauflage 0…1 */ readonly D: Float32Array; /** Himmelsanteil aus der Hohlform */ readonly A: Float32Array; /** Hohlform −1…1 */ readonly C: Float32Array;
  constructor(readonly nu: number, readonly nv: number, f: (i: number, j: number, out: Vector3) => void, readonly flip = false) { const n = nu * nv; this.P = new Float32Array(n * 3); this.N = new Float32Array(n * 3); this.D = new Float32Array(n); this.A = new Float32Array(n).fill(1); this.C = new Float32Array(n); const p = new Vector3(); for (let j = 0, k = 0; j < nv; j++) for (let i = 0; i < nu; i++, k += 3) { f(i, j, p); this.P[k] = p.x; this.P[k + 1] = p.y; this.P[k + 2] = p.z; } this.normals(); }
  normals() { const { nu, nv, P, N } = this, s = this.flip ? -1 : 1; for (let j = 0; j < nv; j++) for (let i = 0; i < nu; i++) { const a = (j * nu + Math.max(0, i - 1)) * 3, b = (j * nu + Math.min(nu - 1, i + 1)) * 3, c = (Math.max(0, j - 1) * nu + i) * 3, d = (Math.min(nv - 1, j + 1) * nu + i) * 3, ux = P[b] - P[a], uy = P[b + 1] - P[a + 1], uz = P[b + 2] - P[a + 2], vx = P[d] - P[c], vy = P[d + 1] - P[c + 1], vz = P[d + 2] - P[c + 2]; let x = (vy * uz - vz * uy) * s, y = (vz * ux - vx * uz) * s, z = (vx * uy - vy * ux) * s; const l = Math.hypot(x, y, z) || 1, k = (j * nu + i) * 3; x /= l; y /= l; z /= l; N[k] = x; N[k + 1] = y; N[k + 2] = z; } }
  /** Staub legt sich auf alles Flache und in Mulden und rundet es ab; lo…hi = Normalenhöhe, ab der er liegen bleibt */
  settle(rounds: number, lo = 0.62, hi = 0.82, k = 0.5, fest?: (i: number, j: number) => boolean) { const { nu, nv, P, N, D } = this; for (let r = 0; r <= rounds; r++) { for (let q = 0; q < D.length; q++) D[q] = smooth(lo, hi, N[q * 3 + 1] + 0.10 * noise(P[q * 3] * 0.7, P[q * 3 + 1] * 0.7, P[q * 3 + 2] * 0.7) + 0.05 * noise(P[q * 3] * 2.3, P[q * 3 + 1] * 2.3, P[q * 3 + 2] * 2.3)); if (r === rounds) break;
      const O = P.slice(); for (let j = 1; j < nv - 1; j++) for (let i = 1; i < nu - 1; i++) { const q = j * nu + i, w = k * D[q]; if (w < 0.02 || fest?.(i, j)) continue; for (let c = 0; c < 3; c++) P[q * 3 + c] = lerp(O[q * 3 + c], (O[q * 3 - 3 + c] + O[q * 3 + 3 + c] + O[(q - nu) * 3 + c] + O[(q + nu) * 3 + c]) / 4, w); } this.normals(); } return this; }
  /** Ausschnitt der Zeilen j0…j1, um d m angehoben */
  strip(j0: number, j1: number, d: number): Sheet { const { nu, P, N } = this; const S = new Sheet(nu, j1 - j0 + 1, (i, j, p) => { const q = ((j0 + j) * nu + i) * 3; p.set(P[q] + N[q] * d, P[q + 1] + N[q + 1] * d, P[q + 2] + N[q + 2] * d); }, this.flip); S.A.set(this.A.subarray(j0 * nu, (j1 + 1) * nu)); S.C.set(this.C.subarray(j0 * nu, (j1 + 1) * nu)); return S; }
  /** Hohlform in mehreren Umkreisen (Maschen): Fugen und Nischen werden dunkel, Vorsprünge hell */
  shade(radii: number[], k = 1.6) { const { nu, nv, P, N, A, C } = this, n = nu * nv, B = new Float32Array(n * 3), T = new Float32Array(n * 3); A.fill(1); C.fill(0); for (const r of radii) {
      for (let j = 0; j < nv; j++) for (let c = 0; c < 3; c++) { let s = 0, m = 0; for (let i = -r; i < nu; i++) { if (i + r < nu) { s += P[(j * nu + i + r) * 3 + c]; m++; } if (i - r - 1 >= 0) { s -= P[(j * nu + i - r - 1) * 3 + c]; m--; } if (i >= 0) T[(j * nu + i) * 3 + c] = s / m; } }
      for (let i = 0; i < nu; i++) for (let c = 0; c < 3; c++) { let s = 0, m = 0; for (let j = -r; j < nv; j++) { if (j + r < nv) { s += T[((j + r) * nu + i) * 3 + c]; m++; } if (j - r - 1 >= 0) { s -= T[((j - r - 1) * nu + i) * 3 + c]; m--; } if (j >= 0) B[(j * nu + i) * 3 + c] = s / m; } }
      for (let q = 0; q < n; q++) { const o = q * 3, x = q % nu, y = (q / nu) | 0, a = Math.min(nu - 1, x + r) - Math.max(0, x - r), a0 = (y * nu + Math.max(0, x - r)) * 3, a1 = (y * nu + Math.min(nu - 1, x + r)) * 3, L = (Math.hypot(P[a1] - P[a0], P[a1 + 1] - P[a0 + 1], P[a1 + 2] - P[a0 + 2]) / Math.max(1, a)) * r || 1, v = Math.max(-1, Math.min(1, ((B[o] - P[o]) * N[o] + (B[o + 1] - P[o + 1]) * N[o + 1] + (B[o + 2] - P[o + 2]) * N[o + 2]) / L)); A[q] *= 1 / (1 + k * 2.2 * Math.max(0, v)); C[q] = Math.max(-1, Math.min(1, C[q] + v * 1.4)); } } return this; }
  /** Dreiecke; Spalten i0…i1, jede Kachel mit eigenen Punkten */
  private part(i0: number, i1: number, extra: [string, number, Float32Array][]): BufferGeometry { const { nu, nv } = this, m = i1 - i0 + 1, g = new BufferGeometry(), cut = (A: Float32Array, s: number) => { const o = new Float32Array(m * nv * s); for (let j = 0; j < nv; j++) o.set(A.subarray((j * nu + i0) * s, (j * nu + i1 + 1) * s), j * m * s); return new BufferAttribute(o, s); }, I = new Uint32Array((m - 1) * (nv - 1) * 6), P = this.P, d = (a: number, b: number) => (P[a * 3] - P[b * 3]) ** 2 + (P[a * 3 + 1] - P[b * 3 + 1]) ** 2 + (P[a * 3 + 2] - P[b * 3 + 2]) ** 2; let k = 0;
    for (let j = 0; j < nv - 1; j++) for (let i = 0; i < m - 1; i++) { const a = j * m + i, b = a + 1, c = a + m, e = c + 1, A = j * nu + i0 + i, sh = d(A, A + nu + 1) < d(A + 1, A + nu), t = sh ? [a, c, e, a, e, b] : [a, c, b, b, c, e]; for (let q = 0; q < 6; q += 3) { I[k++] = t[q]; I[k++] = t[q + (this.flip ? 2 : 1)]; I[k++] = t[q + (this.flip ? 1 : 2)]; } }
    g.setAttribute('position', cut(this.P, 3)); g.setAttribute('normal', cut(this.N, 3)); for (const [n, s, A] of extra) g.setAttribute(n, cut(A, s)); g.setIndex(new BufferAttribute(I, 1)); g.computeBoundingSphere(); g.computeBoundingBox(); return g; }
  /** in Kacheln zu etwa n Spalten; Zusatzattribute [Name, Breite, Werte] */
  parts(n: number, extra: [string, number, Float32Array][] = []): BufferGeometry[] { const o: BufferGeometry[] = [], m = Math.max(1, Math.round((this.nu - 1) / n)); for (let k = 0; k < m; k++) o.push(this.part(Math.round(((this.nu - 1) * k) / m), Math.round(((this.nu - 1) * (k + 1)) / m), extra)); return o; }
  /** Attribute des Geländeshaders: Bodenkoordinaten, Helligkeitskanal, Himmelsanteil, Staub. true = Punkt in wahren Ref-Achsen */
  ground(T: Terrain, wahr: (x: number, y: number, z: number, out: Vector3) => Vector3, alb: (q: number) => number): { face: number; extra: [string, number, Float32Array][] } { const n = this.nu * this.nv, D = new Float32Array(n * 3), D2 = new Float32Array(n * 2), G = new Float32Array(n * 3), K = new Float32Array(n), p = new Vector3(), k = (Math.PI / 4) * T.R, md = (a: number, m: number) => ((a % m) + m) % m; let bu = 0, bv = 0, cu = 0, cv = 0, face = -1;
    for (let q = 0; q < n; q++) { wahr(this.P[q * 3], this.P[q * 3 + 1], this.P[q * 3 + 2], p); const l = p.length(), c = dirToCube(p.x / l, p.y / l, p.z / l); if (face < 0) { face = c.f; bu = Math.floor((c.u * k) / 1024) * 1024; bv = Math.floor((c.v * k) / 1024) * 1024; cu = md(bu, 2097152) - bu; cv = md(bv, 2097152) - bv; } D[q * 3] = c.u * k - bu; D[q * 3 + 1] = c.v * k - bv; D[q * 3 + 2] = l - T.R; D2[q * 2] = c.u * k + cu; D2[q * 2 + 1] = c.v * k + cv; G[q * 3] = alb(q); G[q * 3 + 1] = this.A[q]; G[q * 3 + 2] = this.C[q]; K[q] = this.D[q]; }
    return { face, extra: [['aDet', 3, D], ['aDet2', 2, D2], ['aG', 3, G], ['aK', 1, K]] }; }
}
export interface CliffLook { /** Farbe des Bruchs relativ zum Regolith */ tint?: [number, number, number]; /** Stärke des Reliefs unterhalb der Maschenweite */ bump?: number; /** Helligkeit der Lagen 0…1, mittlere Lagendicke (m) */ lay?: [number, number]; /** Lichtstreuung im Eis */ sss?: number; /** nur Schnee: die Fläche löst sich mit fallender Staubauflage (aK) in Flecken auf und gibt frei, was darunter liegt */ rand?: boolean }
/** Geländeshader für Bruchwände: flach und bestaubt genau wie der Boden ringsum, an steilen Flächen gebrochenes, schmutziges Eis mit Klüften, Körnung und unregelmäßigen Lagen */
export function cliffMaterial(T: Terrain, face: number, rot: Matrix3, o: CliffLook = {}): ShaderMaterial {
  let f = T.mat.fragmentShader; const rep = (a: string, b: string) => { if (!f.includes(a)) throw new Error('Bruchwand: Geländeshader hat sich geändert: ' + a.slice(0, 50)); f = f.replace(a, b); };
  // Normale aus dem Netz statt aus der Kachel: alles von der Kachelabfrage bis zum Ende der Zeile mit cav, wie immer sie dort verrechnet wird
  const kopf = /vec4 nt=texture\(uNrm[\s\S]*?float cav=nt\.z[^\n]*/; if (!kopf.test(f)) throw new Error('Bruchwand: Geländeshader hat sich geändert: Kachelnormale');
  f = f.replace(kopf, () => `float cav=vPc.z*.6, ch=vPc.x; vec3 Ng=normalize(vPn), Lp=vLp; float kn=vn3(Lp*1.7)*.6+vn3(Lp*5.3)*.4, du=smoothstep(.30,.70,vK+(kn-.5)*.55), st0=1.-dot(Ng,up), cl=(1.-du)*smoothstep(.05,.22,st0+(kn-.5)*.1);`);
  if (o.rand) rep('+(kn-.5)*.55), st0', '+(kn-.5)*.55)*0.+1., st0'), rep('float cav=vPc.z*.6', 'float rd=vK-.04-.92*(.62*vn3(vLp*1.7)+.38*vn3(vLp*6.3)); if(rd<0.) discard; float cav=vPc.z*.6');
  rep('in vec3 vRel;', 'in vec3 vRel; in vec3 vPn; in vec3 vPc; in vec3 vLp; in float vK; uniform mat3 uRotL; uniform vec4 uCl; uniform vec3 uCt;');
  rep('void main(){\n vec3 V=', CLIFF_GLSL + 'void main(){\n vec3 V=');
  rep('rl*=rk; ch+=rl.z*uWet.z;', 'rl*=rk; ch+=rl.z*uWet.z; rl.xy*=1.-smoothstep(.12,.4,st0);');
  rep('wr=smoothstep(uL2.y,uL2.y+.08,slope+(D.h-.5)*.05+cav*.03);', 'wr=smoothstep(.10,.30,slope);'); f = f.split(',2.,uSizes.z,uMeans.z,dist)').join(',1.,uSizes.y*1.9,uMeans.y,dist)');
  rep(' // Farbe: Weltkarte', ' vec4 kl=vec4(0.); float cr=0.; if(cl>.01){ kl=kluft(Lp,transpose(uRotL)*Ng,px,dist,cr); vec3 g=uRotL*kl.xyz; N=normalize(N-(g-N*dot(g,N))*cl*uCl.x); { float q=dot(N,V); if(q<.04) N=normalize(N+V*(.04-q)); } }\n // Farbe: Weltkarte');
  rep(' alb*=uCast;', ` if(cl>.01){ // Lagen: ungleich dick, verworfen, stellenweise verdeckt; helle frische Brüche, dunkle Klüfte
  vec3 lw=Lp*vec3(.045,.02,.045); float wy=Lp.y+5.*vn3(lw)+1.3*vn3(Lp*vec3(.21,.1,.21)+3.), t=wy/uCl.z, l1=vn2(vec2(t,1.5)), l2=vn2(vec2(t*3.7,9.5)), mk=smoothstep(.35,.65,vn3(Lp*vec3(.09,.06,.09)+11.)); float la=((l1-.5)*1.3+(l2-.5)*.6*mk)*uCl.y;
  float fr=smoothstep(.52,.72,vn3(Lp*vec3(.33,.27,.33)+5.)*.6+vn3(Lp*1.3+2.)*.4); vec3 ic=uCt*(1.+la)*(.90+.22*fr)*(1.+kl.w*.22); alb*=mix(vec3(1.),ic*(1.-.55*cr),cl); }
 alb*=uCast;`);
  rep('float ao=clamp(', 'float ao=vPc.y*(1.-.6*cr*cl)*clamp('); rep('float fr=(', 'float fr=vPc.y*('); rep('vec3 Li=uSunColor*sh;', 'sh*=mix(1.,smoothstep(.0,.55,vPc.y),.55)*(1.-.55*cr*cl); vec3 Li=uSunColor*sh;');
  // Aufhellung: der besonnte Boden ringsum strahlt schwach in die Schattenseiten, sonst wären sie formlos
  rep(' for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L);', ' { vec3 hs0=normalize(uSunDir-up*dot(uSunDir,up)+up*.02); float bo=max(0.,.45-.55*dot(N,hs0)-.15*dot(N,up))*smoothstep(-.05,.3,dot(up,uSunDir)); col+=alb*RECIPROCAL_PI*uSunColor*bo*.055*(cl+.35)*vPc.y*(1.-.5*cr); }\n for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L);');
  if (o.rand) rep(' gl_FragColor=vec4(col,1.);', ' col*=mix(vec3(.74,.80,.86),vec3(1.),smoothstep(0.,.45,rd)); /* dünner Rand lässt das Eis durchscheinen */ gl_FragColor=vec4(col,1.);');
  const u = FACE_U[face], m = new ShaderMaterial({ lights: true, side: FrontSide, defines: { ...T.mat.defines }, uniforms: { ...T.mat.uniforms, uStrata: { value: new Vector2(0, 8) }, uRotL: { value: rot }, uCl: { value: new Vector4(o.bump ?? 1, ...(o.lay ?? [0.18, 6]), 0) }, uCt: { value: new Color(...(o.tint ?? [1.12, 1.14, 1.18])) }, ...(o.sss !== undefined ? { uL2: { value: T.mat.uniforms.uL2.value.clone().setZ(o.sss) } } : {}) }, fragmentShader: f, vertexShader: `#include <common>
#include <shadowmap_pars_vertex>
in vec3 aDet; in vec2 aDet2; in vec3 aG; in float aK; uniform vec4 uPlanet; uniform vec3 uSunDir; out vec3 vRel; out vec3 vDir; out vec2 vGrid; flat out ivec2 vLay; flat out vec2 vQuad; out vec3 vDet; out vec2 vDet2; flat out vec3 vAx; out float vH; flat out float vMs; out vec3 vPn; out vec3 vPc; out vec3 vLp; out float vK;
void main(){ vLp=position; vK=aK; vRel=(modelMatrix*vec4(position,1.)).xyz; vDir=(vRel-uPlanet.xyz)/uPlanet.w; vPn=normalize(mat3(modelMatrix)*normal); vPc=aG; vGrid=vec2(0.); vLay=ivec2(0); vQuad=vec2(0.); vDet=aDet; vDet2=aDet2; vH=aDet.z; vMs=1e12; vAx=vec3(${u.map((v) => v.toFixed(1)).join(',')}); gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.);
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*vec4(vRel+vPn*directionalLightShadows[i].shadowNormalBias*2.+uSunDir*(i==0?.03:i==1?.35:4.5),1.); /* grobe Kaskaden kennen das Relief nur ungefähr: ohne Abstand zur Sonne hin flimmert es */
 #endif
}` }); m.name = 'bruchwand'; return m;
}
const CLIFF_GLSL = /* glsl */ `
/* Rauschen mit Ableitung: xyz = Gradient, w = Wert 0…1 */
vec4 nd3(vec3 x){ vec3 i=floor(x),w=x-i,u=w*w*w*(w*(w*6.-15.)+10.),du=30.*w*w*(w*(w-2.)+1.); float a=h13(i),b=h13(i+vec3(1,0,0)),c=h13(i+vec3(0,1,0)),d=h13(i+vec3(1,1,0)),e=h13(i+vec3(0,0,1)),f=h13(i+vec3(1,0,1)),g=h13(i+vec3(0,1,1)),h=h13(i+vec3(1,1,1));
 float k1=b-a,k2=c-a,k3=e-a,k4=a-b-c+d,k5=a-c-e+g,k6=a-b-e+f,k7=-a+b+c-d+e-f-g+h; return vec4(du*vec3(k1+k4*u.y+k6*u.z+k7*u.y*u.z,k2+k5*u.z+k4*u.x+k7*u.z*u.x,k3+k6*u.x+k5*u.y+k7*u.x*u.y),a+k1*u.x+k2*u.y+k3*u.z+k4*u.x*u.y+k5*u.y*u.z+k6*u.z*u.x+k7*u.x*u.y*u.z); }
/* kleine Kluftkörper auf der Wand: Neigung je Zelle, z = Abstand zur Fuge, w = Zufall */
vec4 kz(vec2 p){ vec2 n=floor(p),f=p-n,id=vec2(0.); float d1=9.,d2=9.; for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){ vec2 g=vec2(i,j),r=g+.1+.8*vec2(h12(n+g),h12(n+g+41.7))-f; float d=dot(r,r); if(d<d1){ d2=d1; d1=d; id=n+g; } else if(d<d2) d2=d; } return vec4(h12(id+3.3)-.5,h12(id+9.1)-.5,sqrt(d2)-sqrt(d1),h12(id+17.7)); }
/* Gradient des Feinreliefs in Schauplatzachsen, w = Helligkeit; cr = Tiefe der Klüfte 0…1 */
vec4 kluft(vec3 p, vec3 n, float px, float dist, out float cr){ vec3 g=vec3(0.); float v=0.; cr=0.;
 float L=2.6,A=.95; for(int o=0;o<5;o++){ float vis=smoothstep(L*.32,L*.09,px); if(vis<=0.) break; vec4 q=nd3(p/L*vec3(1.,1.25,1.)+float(o)*17.3); float s=q.w*2.-1., r=sqrt(s*s+.012), k=o<3?-s/r:1.; /* gefaltetes Rauschen: scharfe Grate, flache Mulden */ g+=q.xyz*k*A*vis*(o<3?.60:.42); v+=(o<3?.42-r:q.w-.5)*vis*.4; L*=.47; A*=.86; }
 /* feste Projektionsrichtungen in Schritten von 45°: folgte sie der Normalen, zerrisse das Muster fern vom Ursprung */ float az=floor(atan(n.z,n.x+1e-5)/.785398+.5)*.785398; vec3 T=vec3(-sin(az),0.,cos(az)), B=vec3(0.,1.,0.); vec2 u=abs(n.y)>.8?p.xz:vec2(dot(p,T)+az*7.,p.y); u+=.32*(vec2(vn3(p*1.1),vn3(p*1.1+19.))-.5)+.10*(vec2(vn3(p*4.),vn3(p*4.+19.))-.5);
 for(int o=0;o<2;o++){ float S=o==0?1.3:.42, vis=smoothstep(S*.24,S*.06,px); if(vis<=0.) break; vec4 c=kz(u/S*vec2(1.,.62)+float(o)*31.); float on=smoothstep(.36,.66,vn3(p*(o==0?.45:1.3)+7.+float(o)*5.)); g+=(T*c.x+B*c.y)*vis*on*(o==0?1.:.75); v+=(c.w-.5)*.35*vis*on; cr=max(cr,(1.-smoothstep(.0,.10+px/S,c.z))*min(1.,.12*S/px)*on*vis*smoothstep(.55,.75,vn3(p*vec3(1.3,.5,1.3)+60.))*.7); }
 return vec4(g,clamp(v,-1.,1.)); }
`;
/** Höhenraster der nach oben zeigenden Flächen: Blöcke, Anker und Körner finden darauf ihren Stand. Liefert −Infinity, wo nichts liegt */
export function heights(sheets: Sheet[], x0: number, z0: number, size: number, s = 0.5): (x: number, z: number) => number {
  const n = Math.ceil(size / s), H = new Float32Array(n * n).fill(-Infinity); for (const S of sheets) for (let j = 0; j < S.nv - 1; j++) for (let i = 0; i < S.nu - 1; i++) { const a = j * S.nu + i; if (S.N[a * 3 + 1] < 0.45) continue; for (const t of [[a, a + 1, a + S.nu], [a + 1, a + S.nu + 1, a + S.nu]]) { const [A, B, C] = t.map((q) => [(S.P[q * 3] - x0) / s, (S.P[q * 3 + 2] - z0) / s, S.P[q * 3 + 1]]), det = (B[1] - C[1]) * (A[0] - C[0]) + (C[0] - B[0]) * (A[1] - C[1]); if (Math.abs(det) < 1e-9) continue;
        for (let v = Math.max(0, Math.ceil(Math.min(A[1], B[1], C[1]))); v <= Math.min(n - 1, Math.max(A[1], B[1], C[1])); v++) for (let u = Math.max(0, Math.ceil(Math.min(A[0], B[0], C[0]))); u <= Math.min(n - 1, Math.max(A[0], B[0], C[0])); u++) { const p = ((B[1] - C[1]) * (u - C[0]) + (C[0] - B[0]) * (v - C[1])) / det, q = ((C[1] - A[1]) * (u - C[0]) + (A[0] - C[0]) * (v - C[1])) / det; if (p < -1e-3 || q < -1e-3 || p + q > 1.001) continue; const y = p * A[2] + q * B[2] + (1 - p - q) * C[2]; if (y > H[v * n + u]) H[v * n + u] = y; } } }
  return (x, z) => { const u = (x - x0) / s, v = (z - z0) / s, a = Math.floor(u), b = Math.floor(v); if (a < 0 || b < 0 || a >= n - 1 || b >= n - 1) return -Infinity; let w = 0, y = 0; for (let k = 0; k < 4; k++) { const h = H[(b + (k >> 1)) * n + a + (k & 1)], g = (k & 1 ? u - a : 1 - u + a) * (k >> 1 ? v - b : 1 - v + b); if (h > -1e8) { y += h * g; w += g; } } return w > 0.5 ? y / w : -Infinity; };
}
/** Abgestürzter, angetauter Brocken: Schnitt weniger Ebenen, die weich ineinander übergehen, dazu leichte Wellen. Mitte im Ursprung, Halbmesser etwa 1; k = Kantenschärfe */
export function lump(seed: number, k = 14, nu = 18, nv = 11): BufferGeometry {
  const r = rnd(seed * 7919 + 13); for (let i = 0; i < 3; i++) r(); const E: number[][] = []; for (let i = 0; i < 9; i++) { const y = 1 - (2 * (i + 0.5)) / 9 + 0.25 * (r() - 0.5), a = i * 2.4 + r() * 1.1, c = Math.sqrt(Math.max(0, 1 - y * y)); E.push([c * Math.cos(a), y, c * Math.sin(a), 0.62 + 0.42 * r()]); }
  const P: number[] = [], I: number[] = []; for (let j = 0; j <= nv; j++) for (let i = 0; i < nu; i++) { const t = (j / nv) * Math.PI, a = (i / nu) * 6.28319, x = Math.sin(t) * Math.cos(a), y = Math.cos(t), z = Math.sin(t) * Math.sin(a); let s = 0; for (const e of E) s += (Math.max(0, x * e[0] + y * e[1] + z * e[2]) / e[3]) ** k; const R = s ** (-1 / k) * (1 + 0.07 * noise(x * 1.7 + seed, y * 1.7, z * 1.7) + 0.03 * noise(x * 4.5, y * 4.5 + seed, z * 4.5)); P.push(x * R, y * R, z * R); }
  for (let j = 0; j < nv; j++) for (let i = 0; i < nu; i++) { const a = j * nu + i, b = j * nu + ((i + 1) % nu); if (j) I.push(a, b, a + nu); if (j < nv - 1) I.push(b, b + nu, a + nu); }
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setIndex(I); g.computeVertexNormals(); return g;
}
