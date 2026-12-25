import * as THREE from 'three';
import { fleshMaterial, GeoBuilder, loadTex, makeMedium, Medium, NOISE_GLSL, setBounds } from './flesh';
import { bindResolution, HAIR_GLSL } from './hair';
import { pulseGLSL } from './rhythm';
import { Creature, CreatureCtx, rng } from './types';

/** Body length in metres at scale 1. */
export const SINGER_LENGTH = 14;
const L = SINGER_LENGTH;
const SN = 32;

/** monotone-ish cubic through key points */
function curve(keys: [number, number][]): (s: number) => number {
  return (s) => {
    if (s <= keys[0][0]) return keys[0][1];
    for (let i = 0; i < keys.length - 1; i++) {
      const [a, va] = keys[i], [b, vb] = keys[i + 1];
      if (s <= b) {
        const t = (s - a) / (b - a);
        const ma = i > 0 ? (vb - keys[i - 1][1]) / (b - keys[i - 1][0]) : (vb - va) / (b - a);
        const mb = i < keys.length - 2 ? (keys[i + 2][1] - va) / (keys[i + 2][0] - a) : (vb - va) / (b - a);
        const h = b - a, t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * va + (t3 - 2 * t2 + t) * h * ma + (-2 * t3 + 3 * t2) * vb + (t3 - t2) * h * mb;
      }
    }
    return keys[keys.length - 1][1];
  };
}
const RH = curve([[0, 0.02], [0.008, 0.2], [0.03, 0.37], [0.07, 0.46], [0.14, 0.55], [0.27, 0.62], [0.42, 0.57], [0.6, 0.42], [0.78, 0.25], [0.9, 0.13], [0.97, 0.06], [1, 0.02]]);
const ASP = curve([[0, 1], [0.1, 0.98], [0.3, 0.86], [0.6, 0.7], [1, 0.5]]);
const FINW = curve([[0.085, 0.02], [0.13, 0.34], [0.24, 0.82], [0.42, 1.02], [0.6, 0.93], [0.78, 0.66], [0.92, 0.34], [0.995, 0.05]]);

function shellGeo(ns: number, nt: number): THREE.BufferGeometry {
  const b = new GeoBuilder({ position: 3, normal: 3, uv: 2 });
  const pt = (th: number, s: number): [number, number] => {
    const h = RH(s), w = h * ASP(s);
    // soft longitudinal pleats, stronger at the nape, plus slow irregularity
    const pl = 1 + 0.012 * Math.cos(9 * th + 2 * Math.sin(s * 9)) * Math.min(1, s * 12) + (0.03 * Math.sin(s * 23 + 2 * Math.cos(th)) + 0.022 * Math.sin(s * 47 + 1.3 * Math.sin(th)) + 0.014 * Math.sin(s * 97 + th * 2)) * Math.min(1, s * 8);
    const x = Math.sin(th) * w * pl; let y = Math.cos(th) * h * pl;
    if (y < 0) y *= 0.88; // flatter belly
    return [x, y];
  };
  b.grid(nt, ns, (u, v) => {
    const s = Math.pow(v, 1.25), th = u * Math.PI * 2, e = 1e-3;
    const [x, y] = pt(th, s), [xa, ya] = pt(th + e, s), [xb, yb] = pt(th - e, s);
    const s1 = Math.min(1, s + 1e-3), s0 = Math.max(0, s - 1e-3), [xc, yc] = pt(th, s1), [xd, yd] = pt(th, s0);
    const tx = xa - xb, ty = ya - yb, sx = xc - xd, sy = yc - yd, sz = -(s1 - s0) * L; // z = forward, body runs backwards
    let nx = ty * sz, ny = -tx * sz, nz = tx * sy - ty * sx; // cross(dTheta,dS)
    const l = Math.hypot(nx, ny, nz) || 1; nx /= l; ny /= l; nz /= l;
    if (nx * x + ny * y + (s < 0.004 ? nz : 0) < 0) { nx = -nx; ny = -ny; nz = -nz; }
    return { position: [x, y, s], normal: [nx, ny, nz], uv: [u, s] };
  });
  return b.build();
}

function finGeo(side: number, ns: number, nu: number): THREE.BufferGeometry {
  const b = new GeoBuilder({ position: 3, aFin: 3 });
  b.grid(nu, ns, (u, v) => {
    const s = 0.085 + 0.91 * v, h = RH(s);
    return { position: [side * h * ASP(s) * 0.86, h * 0.02, s], aFin: [u, FINW(s), side] };
  });
  return b.build();
}

function softGeo(seed: number, veilT: number, veilU: number, hairs: number, hairSeg: number): THREE.BufferGeometry {
  // aA: x kind (0 veil,1 hair) y,z,w params; aB more
  const b = new GeoBuilder({ position: 3, aA: 4, aB: 4 });
  const s0 = 0.031, h0 = RH(s0) * 0.985, w0 = h0 * ASP(s0);
  b.grid(veilT, veilU, (u, v) => {
    const th = u * Math.PI * 2;
    return { position: [Math.sin(th) * w0, Math.cos(th) * h0 * (Math.cos(th) < 0 ? 0.88 : 1), s0], aA: [0, th, v, 0], aB: [0, 0, 0, 0] };
  });
  const r = rng(seed);
  for (let i = 0; i < hairs; i++) {
    const tail = i < hairs * 0.3;
    const s = tail ? 0.94 + 0.055 * r() : 0.1 + 0.8 * Math.pow(r(), 0.8);
    const th = tail ? r() * 6.283 : Math.PI + (r() - 0.5) * 1.9;
    const h = RH(s), len = tail ? 1.6 + 3.8 * r() : 0.5 + 2.2 * r() * r(), rad = tail ? 0.0045 : 0.0022 + 0.0016 * r();
    const base = b.count, rnd = r();
    for (let j = 0; j <= hairSeg; j++) for (let k = -1; k <= 1; k += 2)
      b.vert({ position: [Math.sin(th) * h * ASP(s) * 0.97, Math.cos(th) * h * 0.86, s], aA: [1, j / hairSeg, k, len], aB: [rad, rnd, 0, 0] });
    for (let j = 0; j < hairSeg; j++) { const a = base + j * 2; b.idx.push(a, a + 1, a + 2, a + 1, a + 3, a + 2); }
  }
  return b.build();
}

function innardGeo(seed: number, segs: number, ring: number, lam: number, lu: number, lv: number): THREE.BufferGeometry {
  // aK: kind (0 cord, 1 lamella, 2 gut), along 0..1, random
  const b = new GeoBuilder({ position: 3, normal: 3, aK: 4 });
  const r = rng(seed);
  const cy = (s: number) => RH(s) * 0.16, cr = (s: number) => 0.022 + 0.1 * RH(s);
  const tube = (kind: number, s0: number, s1: number, cx: (s: number) => number, cyf: (s: number) => number, rad: (s: number) => number) =>
    b.grid(ring, segs, (u, vv) => {
      const v = (vv < 0.06 ? vv * vv / 0.06 * 0.5 + vv * 0.5 : vv), s = s0 + (s1 - s0) * v, th = u * Math.PI * 2, R = rad(s) * Math.sqrt(Math.max(0, 1 - Math.max(0, 1 - Math.min(v, 1 - v) * 90) ** 2)) * (kind === 0 ? 0.16 + 0.84 * Math.min(1, Math.max(0, (v - 0.012) / 0.075)) ** 0.8 + 0.07 * Math.sin(v * 210) * Math.sin(v * 83) : 1);
      return { position: [cx(s) + Math.sin(th) * R, cyf(s) + Math.cos(th) * R, s], normal: [Math.sin(th), Math.cos(th), 0], aK: [kind, v, th / 6.2832, 0] };
    });
  tube(0, 0.012, 0.985, (s) => 0.012 * Math.sin(s * 34), (s) => cy(s) + 0.01 * Math.sin(s * 27), cr);
  tube(2, 0.05, 0.9, (s) => 0.05 * RH(s) * 2 * Math.sin(s * 41 + 1), (s) => -RH(s) * 0.52 + 0.03 * Math.sin(s * 55), (s) => (0.018 + 0.07 * RH(s)) * (1 + 0.25 * Math.sin(s * 90) * Math.sin(s * 37)));
  for (let sd = -1; sd <= 1; sd += 2) {
    let s = 0.065, left = 0, size = 1, tilt = 0, droop = 0, cnt = 1, k = 0;
    const n = lam / 2, step = 0.80 / n;
    for (let i = 0; i < n; i++) {
      if (left <= 0) { cnt = left = 6 + Math.floor(r() * 8); k = 0; s += step * (1.2 + 1.8 * r()); tilt = 0.35 + 0.5 * r(); droop = 0.05 + 0.75 * r(); size = 0.72 + 0.4 * r(); }
      left--; const c01 = (k++ + 0.5) / cnt; s += step * (0.62 + 0.34 * r());
      if (s > 0.95) break;
      const env = 0.55 + 0.45 * Math.sin(Math.PI * Math.min(1, c01 * 1.15)); // clusters swell and taper
      const R = RH(s), len = Math.min(R * 0.88, R * (0.70 + 0.28 * r()) * env * size), wid = (0.02 + 0.105 * R) * (0.75 + 0.5 * r()) * (0.6 + 0.4 * size), th = 0.007 + 0.036 * R * (0.7 + 0.5 * r());
      const tl = tilt + (c01 - 0.3) * 0.5 + (r() - 0.5) * 0.25, dr = droop + (r() - 0.5) * 0.3, tw = (r() - 0.5) * 0.7, rnd = r(), bend = 0.2 + 1.0 * r(), wob = (r() - 0.5) * 0.5;
      const ry = 0.05 + 0.6 * r(), x0 = sd * cr(s) * 0.93 * Math.sqrt(1 - ry * ry), y0 = cy(s) - cr(s) * ry;
      b.grid(lu, lv, (u, v0) => {
        const v = 1 - Math.pow(1 - v0, 1.7), a = u * Math.PI * 2;
        const tip = v > 0.78 ? Math.sqrt(Math.max(0.0004, 1 - ((v - 0.78) / 0.22) ** 2)) : 1; // round end
        const prof = (0.34 + 0.66 * Math.min(1, v * 1.7)) * tip * (1 + 0.1 * Math.sin(v * 9 + rnd * 9));
        const out = len * v, back = len * (tl * v * v * 0.9 + 0.12 * v + wob * 0.15 * Math.sin(v * 3.1));
        const cw = Math.cos(a) * wid * prof, ct = Math.sin(a) * th * prof, drop = dr * out + bend * 0.45 * len * v * v;
        const c = Math.cos(tw), q = Math.sin(tw);
        const nl = Math.hypot(Math.cos(a) * th, Math.sin(a) * wid) || 1, nw = (Math.cos(a) * th) / nl, nt = (Math.sin(a) * wid) / nl, end = (1 - tip) * 1.2;
        return { position: [x0 + sd * out * (1 - 0.2 * v) , y0 - drop + cw * c + ct * q, s - (-back + ct * c - cw * q) / L], normal: [sd * (nw * 0.15 + end), nw * c + nt * q, nt * c - nw * q - end * tl], aK: [1, v, rnd, Math.cos(a)] };
      });
    }
  }
  return b.build();
}

const SPINE_GLSL = /* glsl */`
uniform vec4 uSp[${SN}];
uniform float uTime, uBeat, uGlow, uScale;
void crSpine(float s, out vec3 P, out vec3 F, out vec3 R, out vec3 U){
  float x = clamp(s, 0.0, 1.0) * ${(SN - 1).toFixed(1)}; int i = min(int(x), ${SN - 2}); float f = x - float(i);
  vec4 b = uSp[i], c = uSp[i+1];
  vec4 a = i > 0 ? uSp[i-1] : 2.0*b - c;
  vec4 d = i < ${SN - 2} ? uSp[i+2] : 2.0*c - b;
  vec4 m0 = 0.5*(c-a), m1 = 0.5*(d-b); float f2=f*f, f3=f2*f;
  vec4 p = (2.0*f3-3.0*f2+1.0)*b + (f3-2.0*f2+f)*m0 + (-2.0*f3+3.0*f2)*c + (f3-f2)*m1;
  vec3 dp = ((6.0*f2-6.0*f)*b + (3.0*f2-4.0*f+1.0)*m0 + (-6.0*f2+6.0*f)*c + (3.0*f2-2.0*f)*m1).xyz;
  F = -normalize(dp); P = p.xyz;
  P -= F * max(s - 1.0, 0.0) * ${L.toFixed(1)} * uScale;
  P += F * max(-s, 0.0) * ${L.toFixed(1)} * uScale;
  U = normalize(vec3(0.0,1.0,0.0) - F*F.y); R = cross(F, U);
  float cr = cos(p.w), sr = sin(p.w); vec3 U2 = U*cr + R*sr; R = R*cr - U*sr; U = U2;
}
vec3 crBody(vec3 q){ vec3 P,F,R,U; crSpine(q.z, P,F,R,U); return P + (R*q.x + U*q.y) * uScale; }
`;

const COMMON_FRAG = /* glsl */`
uniform sampler2D tDetail, tNormal; uniform float uTime, uBeat, uGlow, uSeed;
const vec3 CR_FLASH = vec3(0.20, 0.58, 0.86);
`;

interface Individual {
  readonly root: THREE.Group;
  /** head position (object space) */
  readonly position: THREE.Vector3;
  readonly dir: THREE.Vector3;
  readonly target: THREE.Vector3;
  speed: number;
  scale: number;
  roll: number;
  history: THREE.Vector3[]; // newest first, spacing HSTEP
  acc: number;
  hold: number; // seconds of external guidance left
  seed: number;
  spine: THREE.Vector4[];
  u: { uTime: THREE.IUniform; uScale: THREE.IUniform; uSeed: THREE.IUniform; uVeil: THREE.IUniform };
  near: THREE.Mesh[]; far: THREE.Mesh[]; fins: THREE.Mesh[];
  finPhase: number;
  /** Zeitmaß: 1 = ruhiges Ziehen, bis ~4 für Geleit (Regie der Tauchszene) */
  pace?: number;
  waypoints: { point: THREE.Vector3; then?: () => void }[];
}
const HSTEP = 0.12;

export interface SingerOptions {
  count?: number; seed?: number;
  /** centre of the area they patrol (object space) and its radius */
  home?: THREE.Vector3; radius?: number;
  /** vertical limits (object space) */
  minY?: number; maxY?: number;
  /** let them steer themselves (default). false: call `guide` */
  autopilot?: boolean;
  medium?: Medium;
}

/**
 * Europa: "Sänger". 14 m electric swimmer. Nose of an individual points along its path; the whole body follows
 * the track of its front end. Draw calls: 5 for each near (<30 m) animal (max. 2), 3 for the others.
 */
export class EurSinger implements Creature {
  readonly object = new THREE.Group();
  readonly individuals: Individual[] = [];
  readonly medium: Medium;
  /** strength of the discharge glow (radiance) */
  glow = 1;
  autopilot: boolean;
  private disposables: { dispose(): void }[] = [];
  private shared = { uBeat: { value: 0 }, uGlow: { value: 0 }, uResY: { value: 1080 } };
  private opt: Required<Omit<SingerOptions, 'medium' | 'autopilot'>>;
  private r: () => number;
  private tmp = new THREE.Vector3(); private tmp2 = new THREE.Vector3();

  static async load(baseUrl: string, _gltf?: unknown, opts: SingerOptions = {}): Promise<EurSinger> {
    const [d, n] = await Promise.all([loadTex(baseUrl + 'flesh_detail.webp'), loadTex(baseUrl + 'flesh_normal.webp')]);
    return new EurSinger(d, n, opts);
  }

  constructor(tDetail: THREE.Texture, tNormal: THREE.Texture, opts: SingerOptions) {
    this.opt = {
      count: opts.count ?? 5, seed: opts.seed ?? 7, home: opts.home ?? new THREE.Vector3(), radius: opts.radius ?? 28,
      minY: opts.minY ?? -40, maxY: opts.maxY ?? 20,
    };
    this.autopilot = opts.autopilot ?? true;
    this.medium = opts.medium ?? makeMedium();
    this.r = rng(this.opt.seed);
    this.object.name = 'eur_singer';
    const hi = { shell: shellGeo(190, 56), finL: finGeo(-1, 260, 12), finR: finGeo(1, 260, 12), soft: softGeo(3, 176, 10, 46, 22), inn: innardGeo(5, 190, 10, 250, 8, 8) };
    const lo = { shell: shellGeo(56, 20), finL: finGeo(-1, 84, 4), finR: finGeo(1, 84, 4), inn: innardGeo(5, 60, 6, 190, 4, 3) };
    this.disposables.push(...Object.values(hi), ...Object.values(lo), tDetail, tNormal);
    for (let i = 0; i < this.opt.count; i++) this.individuals.push(this.spawn(i, hi, lo, tDetail, tNormal));
    // run in so that bodies are already lying on their tracks
    const ctx = { time: 0 } as CreatureCtx;
    for (let i = 0; i < 260; i++) this.steer(0.12, ctx);
    this.place();
  }

  private spawn(i: number, hi: Record<string, THREE.BufferGeometry>, lo: Record<string, THREE.BufferGeometry>, tDetail: THREE.Texture, tNormal: THREE.Texture): Individual {
    const { opt, r } = this, a = (i / opt.count) * 6.283 + r();
    const spine = Array.from({ length: SN }, () => new THREE.Vector4());
    const u = { uTime: { value: 0 }, uScale: { value: 1 }, uSeed: { value: r() }, uVeil: { value: 0.3 } };
    const base = { uSp: { value: spine }, tDetail: { value: tDetail }, tNormal: { value: tNormal }, ...this.shared, ...u };
    const shell = fleshMaterial({
      name: 'singer-shell', uniforms: base, f0: 0.006, roughness: 0.42, transparent: true, depthWrite: true,
      vertexPars: SPINE_GLSL + /* glsl */`varying vec3 vT, vB, vN0; varying vec2 vS; varying float vR; varying vec2 vXY;` + pulseGLSL(1),
      vertexMain: /* glsl */`
        vec3 q = position; float s = q.z;
        float fl = crPulse(uBeat - s * 0.3);
        q.xy *= 1.0 - 0.018 * fl + 0.01 * sin(uTime * 0.5 - s * 9.0);
        vec3 P,F,R,U; crSpine(s, P,F,R,U);
        crPos = P + (R*q.x + U*q.y) * uScale;
        crNormal = normalize(R*normal.x + U*normal.y + F*normal.z);
        vT = mat3(modelViewMatrix) * F; vB = mat3(modelViewMatrix) * normalize(cross(crNormal, F));
        vN0 = mat3(modelViewMatrix) * U; vXY = q.xy; vS = vec2(uv.x, s); vR = length(position.xy);`,
      fragmentPars: COMMON_FRAG + NOISE_GLSL + pulseGLSL(1) + 'varying vec3 vT, vB, vN0; varying vec2 vS, vXY; varying float vR;',
      fragmentMain: /* glsl */`
        vec3 T = normalize(vT), B = normalize(vB);
        // metric uv: x along the body, y around (3 repeats, seam-free)
        vec2 m = vec2(vS.y * ${L.toFixed(1)}, vS.x * 3.0);
        vec2 par = vec2(dot(crV, T), -dot(crV, B) * 0.8) / max(crNV, 0.35);
        vec2 u1 = m * vec2(0.8, 1.0) + uSeed;
        vec3 d1 = texture2D(tDetail, u1 * vec2(1.0, 1.0)).rgb;
        vec3 d2 = texture2D(tDetail, (u1 - par * 0.035) * vec2(1.0, 1.0) * 1.7 + 0.37).rgb;   // second, deeper fibre layer
        vec3 d3 = texture2D(tDetail, u1 * 4.0).rgb;                                          // cm detail
        vec3 nm = texture2D(tNormal, u1).rgb; vec3 nm2 = texture2D(tNormal, u1 * 3.0).rgb;
        float blotch = nm.b;
        vec2 nxy = (nm.xy + nm2.xy - 1.0) * 0.55;
        // annular muscle bands
        float ringP = m.x * 5.2 + (blotch - 0.5) * 1.6; float ring = pow(0.5 + 0.5 * sin(ringP * 6.2832), 6.0);
        nxy.x += 0.14 * cos(ringP * 6.2832);
        normal = normalize(normal + T * nxy.x + B * nxy.y);
        crNV = clamp(abs(dot(normal, crV)), 0.05, 1.0);
        float head = 1.0 - smoothstep(0.0, 0.09, vS.y);
        float dorsal = 0.5 + 0.5 * cos(vS.x * 6.2832);
        float fibre = pow(d1.b, 1.5) * 0.6 + pow(d2.b, 1.5) * 0.45;
        float path = 1.0 / (0.12 + crNV);
        float tau = (0.016 + 0.026 * blotch + 0.030 * dorsal * dorsal) * path * path * 0.8;
        tau += fibre * 0.20 * path * (0.4 + blotch) + ring * 0.035 * path * blotch * 2.0 + d2.r * 0.045 + d1.r * d1.r * 0.05 + d3.b * d3.b * 0.05 * path;
        tau += head * 0.14 * path;
        // lateral lines: rows of electroreceptor pores
        float rows = 0.0; { float ry = abs(vS.x - 0.5); for(int k=0;k<3;k++){ float c = 0.12 + 0.105*float(k); float dy = (ry - c) * 6.28 * vR; float px = m.x*6.0 + float(k)*0.37; float ix = floor(px); float dx = (fract(px)-0.5)/6.0; float rr = 0.010 + 0.006*crH1(ix+float(k)*31.0); rows += smoothstep(rr, rr*0.45, length(vec2(dx, dy))) ; } }
        float gran = smoothstep(0.22, 0.6, d1.g) + 0.6 * smoothstep(0.3, 0.7, d3.g) * smoothstep(0.35, 0.65, blotch);
        vec3 tissue = mix(vec3(0.24, 0.40, 0.62), vec3(0.55, 0.64, 0.78), clamp(fibre * 1.4 + ring * 0.3, 0.0, 1.0));
        tissue = mix(tissue, vec3(0.80, 0.46, 0.46), (0.10 + 0.40 * head) * (0.4 + blotch));      // blush from the blood
        tissue = mix(tissue, vec3(0.93, 0.80, 0.60), clamp(gran, 0.0, 1.0));
        tissue = mix(tissue, vec3(0.92, 0.86, 0.80), clamp(rows, 0.0, 1.0) * 0.8);
        tau += gran * 0.8 + rows * 0.7;
        // light scattered by the organs bleeds into the gelatin: closest approach of the view ray to the organ column
        vec3 Ub = normalize(vN0), Rb = cross(T, Ub); vec2 vd = -vec2(dot(crV, Rb), dot(crV, Ub)); float vl = max(length(vd), 0.05); vd /= vl;
        vec2 rel = vec2(0.0, -0.10 * vR) - vXY; float dist = abs(rel.x * vd.y - rel.y * vd.x) / max(vR, 0.02);
        float organ = exp(-dist * dist * 5.5) * smoothstep(0.04, 0.12, vS.y) * (0.75 + 0.5 * sin(vS.y * 61.0) * 0.5);
        tissue = mix(tissue, vec3(0.86, 0.17, 0.10), clamp(organ * 1.1, 0.0, 0.85)); tau += organ * 0.20;
                diffuseColor.rgb = tissue; diffuseColor.a = 1.0 - exp(-tau);
        cr.thin = 0.85; cr.volume = 0.75; cr.through = vec3(1.0, 0.86, 0.80); cr.forward = 0.8;
        roughnessFactor = 0.38 + 0.25 * fibre;
        float fl = crPulse(uBeat - vS.y * 0.3) * uGlow * smoothstep(0.03, 0.1, vS.y);
        totalEmissiveRadiance += CR_FLASH * fl * (0.012 + 0.075 * organ) * (0.7 + fibre);`,
    }, this.medium);
    const fin = fleshMaterial({
      name: 'singer-fin', uniforms: base, f0: 0.008, roughness: 0.4, transparent: true, depthWrite: false, side: THREE.DoubleSide,
      vertexPars: SPINE_GLSL + /* glsl */`attribute vec3 aFin; varying vec3 vT, vB; varying vec3 vF; varying float vSl;
        vec3 finLocal(float u, float s){ // right, up, forward offsets in metres from the root
          float w = aFin.y; float env = smoothstep(0.085, 0.25, s) * (1.0 - 0.35*smoothstep(0.8, 1.0, s));
          float ph = s * 15.5 - uTime + aFin.z * 0.35;
          float ang = (0.72 * sin(ph - u * 1.15) + 0.12 * sin(ph * 1.9 + 1.0)) * env - 0.16 - 0.16 * u;
          float ruf = u * u * u * (0.030 * sin(s * 251.0 + uTime * 0.7) + 0.035 * sin(s * 143.0 - uTime * 0.9 + 2.0)) * smoothstep(0.0, 0.3, w);
          return vec3(w * u * cos(ang), w * u * sin(ang) + ruf, -0.22 * u * u * w);
        }`,
      vertexMain: /* glsl */`
        float s = position.z, u = aFin.x;
        vec3 P,F,R,U; crSpine(s, P,F,R,U); R *= aFin.z;
        vec3 o = finLocal(u, s);
        vec3 du = finLocal(u + 0.03, s) - finLocal(u - 0.03, s);
        vec3 ds = finLocal(u, s + 0.002) - finLocal(u, s - 0.002); ds.z -= 0.004 * ${L.toFixed(1)};
        vec3 n = normalize(cross(du, ds));
        crPos = P + (R * (abs(position.x) + o.x) + U * (position.y + o.y) + F * o.z) * uScale;
        crNormal = normalize(R*n.x + U*n.y + F*n.z);
        vT = mat3(modelViewMatrix) * F; vB = mat3(modelViewMatrix) * normalize(R*du.x + U*du.y + F*du.z);
        vF = vec3(u, s, aFin.y); vSl = du.y;`,
      fragmentPars: COMMON_FRAG + NOISE_GLSL + pulseGLSL(1) + 'varying vec3 vT, vB; varying vec3 vF; varying float vSl;',
      fragmentMain: /* glsl */`
        vec3 T = normalize(vT), B = normalize(vB);
        float x = vF.x * vF.z, z = vF.y * ${L.toFixed(1)};           // metres across / along
        vec2 u1 = vec2(x * 0.55, (z + x * 0.25) * 0.42) + uSeed * 3.0;
        vec3 d1 = texture2D(tDetail, u1).rgb, d2 = texture2D(tDetail, u1 * 3.1 + 0.2).rgb;
        vec3 nm = texture2D(tNormal, u1 * 1.5).rgb; vec2 nxy = (nm.xy - 0.5) * 0.7;
        // fin rays: fine paired struts, slightly irregular, branching in the outer half
        float rp = (z + x * 0.25 + (nm.b - 0.5) * 0.10) * 9.0; float r1 = abs(fract(rp) - 0.5) * 2.0;
        float rp2 = rp * 2.0 + 0.5; float r2 = abs(fract(rp2) - 0.5) * 2.0;
        float ray = smoothstep(0.80, 0.98, r1) * (1.0 - 0.6 * vF.x) + 0.6 * smoothstep(0.78, 0.98, r2) * smoothstep(0.35, 0.7, vF.x);
        nxy.y += 0.25 * (fract(rp) - 0.5) * smoothstep(0.3, 1.0, r1);
        normal = normalize(normal + (B * nxy.x + T * nxy.y));
        crNV = clamp(abs(dot(normal, crV)), 0.05, 1.0);
        // ragged margin
        float edgeN = crN2(vec2(z * 9.0, uSeed * 7.0)) * 0.6 + crN2(vec2(z * 31.0, 3.0)) * 0.4;
        float lim = 1.0 - (0.012 + 0.035 * edgeN * edgeN) / max(vF.z, 0.12);
        float aa = fwidth(vF.x) + 1e-4; float edge = 1.0 - smoothstep(lim - aa, lim + aa, vF.x);
        float dm = (lim - vF.x) * vF.z;                                      // metres to margin
        float margin = exp(-abs(dm) / 0.016) * (0.45 + 0.55 * nm.b * 2.0);
        float root = 1.0 - smoothstep(0.0, 0.45, vF.x);
        float path = 1.0 / (0.16 + crNV);
        float tau = (0.014 + 0.035 * root * root + 0.022 * nm.b) * path * path * 0.75 + ray * 0.07 * path + d1.r * 0.07 * (0.4 + nm.b) + d2.b * d2.b * 0.10 * path + margin * 0.42;
        float gran = smoothstep(0.25, 0.65, d1.g) + 0.5 * smoothstep(0.35, 0.8, d2.g);
        tau += gran * 0.6;
        vec3 tissue = mix(vec3(0.28, 0.43, 0.62), vec3(0.64, 0.69, 0.76), clamp(ray + margin * 0.7 + d1.r * 0.5, 0.0, 1.0));
        tissue = mix(tissue, vec3(0.86, 0.42, 0.36), root * 0.55 + 0.12 * nm.b);
        tissue = mix(tissue, vec3(0.93, 0.80, 0.60), clamp(gran, 0.0, 1.0));
        diffuseColor.rgb = tissue; diffuseColor.a = (1.0 - exp(-tau)) * edge * smoothstep(0.0, 0.05, vF.x + 0.02);
        cr.thin = 1.0; cr.volume = 0.7; cr.through = vec3(1.0, 0.88, 0.84); cr.forward = 1.0;
        roughnessFactor = 0.36;
        float fl = crPulse(uBeat - vF.y * 0.3) * uGlow;
        totalEmissiveRadiance += CR_FLASH * fl * edge * (0.035 * root + 0.03 * ray * root);`,
    }, this.medium);
    const soft = fleshMaterial({
      name: 'singer-soft', uniforms: { ...base, uResY: this.shared.uResY }, f0: 0.008, roughness: 0.4, transparent: true, depthWrite: false, side: THREE.DoubleSide,
      vertexPars: SPINE_GLSL + HAIR_GLSL + /* glsl */`attribute vec4 aA, aB; uniform float uVeil; varying vec4 vA; varying float vCov; varying vec3 vB;
        vec3 veil(float th, float v){
          float ray = 0.5 + 0.5 * cos(th * 14.0);
          float len = (0.50 + 0.07 * ray + 0.06 * sin(th * 3.0 + 1.0)) * (1.0 - 0.22 * cos(th)) ;
          float open = mix(2.35, 0.95, uVeil) + 0.16 * sin(th * 2.0 + uTime * 0.6) + 0.10 * sin(uTime * 0.9 + th);
          float ang = open + v * (0.75 - 0.9 * uVeil) + 0.30 * v * v * sin(uTime * 0.9 + th * 5.0) + 0.20 * v * v * sin(th * 7.0 + 1.5 * sin(th * 2.0) + uTime * 0.4);
          return vec3(sin(ang) * len * v, 0.0, cos(ang) * len * v); // radial, -, forward
        }`,
      vertexMain: /* glsl */`
        vA = aA; vCov = 1.0;
        if (aA.x < 0.5) {
          vec3 P,F,R,U; crSpine(position.z, P,F,R,U);
          float th = aA.y; vec3 rad = R*sin(th) + U*cos(th), tan1 = R*cos(th) - U*sin(th);
          vec3 o = veil(th, aA.z), ov = veil(th, aA.z + 0.05) - veil(th, max(aA.z - 0.05, 0.0)), ot = veil(th + 0.03, aA.z) - veil(th - 0.03, aA.z);
          crPos = P + (R*position.x + U*position.y + rad*o.x + F*o.z) * uScale;
          float rr = length(position.xy) + o.x;
          vec3 dv = rad*ov.x + F*ov.z, dt = tan1*(rr*0.06) + rad*ot.x + F*ot.z;
          crNormal = normalize(cross(dv, dt)); vB = mat3(modelViewMatrix) * normalize(dv);
        } else {
          float t = aA.y, s = position.z; float len = aA.w;
          vec3 c[2];
          for (int k = 0; k < 2; k++) {
            float tt = t + float(k) * 0.02;
            vec3 P,F,R,U; crSpine(s + tt * len / ${L.toFixed(1)} * 0.96, P,F,R,U);
            vec2 q = position.xy * (1.0 + 0.55 * tt * (1.0 - 0.5*tt));
            float w1 = tt * tt * len;
            q += w1 * 0.12 * vec2(sin(uTime * 0.35 + aB.y * 40.0 - tt * 4.0), cos(uTime * 0.28 + aB.y * 70.0 - tt * 3.4) - 0.5);
            c[k] = P + (R*q.x + U*q.y) * uScale;
          }
          crPos = crHair(c[0], c[1] - c[0], aA.z, aB.x * (1.0 - 0.75 * t) * uScale, vCov, crNormal);
          vB = vec3(0.0, 1.0, 0.0);
        }`,
      fragmentPars: COMMON_FRAG + NOISE_GLSL + 'varying vec4 vA; varying float vCov; varying vec3 vB;',
      fragmentMain: /* glsl */`
        if (vA.x < 0.5) {
          float th = vA.y, v = vA.z; vec3 B = normalize(vB);
          float c7 = abs(cos(th * 7.0)); float ray = smoothstep(0.93, 1.0, c7) * (1.0 - 0.5 * v);
          vec2 u1 = vec2(v * 0.45, th * 0.6366) + uSeed;
          vec3 d1 = texture2D(tDetail, u1).rgb, d2 = texture2D(tDetail, u1 * 2.0 + 0.3).rgb, nm = texture2D(tNormal, u1).rgb;
          normal = normalize(normal + B * (nm.x - 0.5) * 0.6 + cross(normal, B) * (nm.y - 0.5) * 0.6); crNV = clamp(abs(dot(normal, crV)), 0.06, 1.0);
          float path = 1.0 / (0.16 + crNV); float margin = smoothstep(0.93, 0.985, v);
          float tau = (0.018 + 0.06 * (1.0 - v)) * path * path * 0.8 + ray * 0.16 + d1.r * 0.07 + d2.b * d2.b * 0.12 * path + margin * 0.30 + smoothstep(0.4, 0.9, d2.g) * 0.7;
          vec3 tissue = mix(vec3(0.30, 0.42, 0.60), vec3(0.88, 0.44, 0.38), 0.15 + 0.35 * ray + 0.5 * nm.b * (1.0 - v));
          tissue = mix(tissue, vec3(0.93, 0.82, 0.68), clamp(margin * 0.6 + smoothstep(0.4, 0.9, d2.g), 0.0, 1.0));
          diffuseColor.rgb = tissue; diffuseColor.a = (1.0 - exp(-tau)) * (1.0 - smoothstep(0.99, 1.0, v)) * smoothstep(0.0, 0.03, v);
        } else {
          diffuseColor.rgb = mix(vec3(0.75, 0.55, 0.52), vec3(0.62, 0.68, 0.76), vA.y);
          float e = 1.0 - pow(abs(vA.z), 2.0);
          diffuseColor.a = vCov * (0.35 + 0.4 * (1.0 - e)) * smoothstep(0.0, 0.05, vA.y) * (1.0 - smoothstep(0.6, 1.0, vA.y)) * smoothstep(0.0, 0.3, e);
        }
        cr.thin = 1.0; cr.volume = 0.8; cr.through = vec3(1.0, 0.86, 0.82);`,
    }, this.medium);
    const inn = fleshMaterial({
      name: 'singer-innards', uniforms: base, f0: 0.007, roughness: 0.4, transparent: false,
      vertexPars: SPINE_GLSL + 'attribute vec4 aK; varying vec4 vK; varying float vS; varying vec3 vQ;',
      vertexMain: /* glsl */`
        vec3 q = position; 
        if (aK.x == 1.0) { float w = aK.y * aK.y; q.x += sign(q.x) * w * 0.012 * sin(uTime * 0.8 + position.z * 30.0); q.y += w * 0.022 * sin(uTime * 0.6 - position.z * 26.0 + aK.z); q.z += w * 0.0010 * sin(uTime * 0.7 + position.z * 40.0); }
        vec3 P,F,R,U; crSpine(q.z, P,F,R,U);
        crPos = P + (R*q.x + U*q.y) * uScale; crNormal = normalize(R*normal.x + U*normal.y + F*normal.z);
        vK = aK; vS = q.z; vQ = position;`,
      fragmentPars: COMMON_FRAG + NOISE_GLSL + pulseGLSL(1) + 'varying vec4 vK; varying float vS; varying vec3 vQ;',
      fragmentMain: /* glsl */`
        vec3 col; float fl = crPulse(uBeat - vS * 0.3) * uGlow;
        float fres = pow(1.0 - crNV, 2.0);
        if (vK.x < 0.5) { // cord
          vec3 d = texture2D(tDetail, vec2(vS * 9.0, vK.z)).rgb;
          col = mix(vec3(0.42, 0.055, 0.055), vec3(0.78, 0.27, 0.22), 0.45 * d.b + 0.5 * d.r + 0.25 * crFbm(vec2(vS * 160.0, vK.z * 4.0))); col = mix(col, vec3(0.86, 0.62, 0.60), fres * 0.45);
          col = mix(col, vec3(0.80, 0.55, 0.54), 1.0 - smoothstep(0.015, 0.07, vS));
          totalEmissiveRadiance += CR_FLASH * fl * 0.022 * (0.4 + fres);
        } else if (vK.x < 1.5) { // electro lamella
          vec2 lu = vec2(vK.y * 0.30 + vK.z * 5.0, vK.w * 0.055 + vK.z * 3.0);
          vec3 d = texture2D(tDetail, lu).rgb, nm = texture2D(tNormal, lu * 1.7).rgb;
          normal = normalize(normal + vec3(nm.xy - 0.5, 0.0) * 0.35); crNV = clamp(abs(dot(normal, crV)), 0.05, 1.0); fres = pow(1.0 - crNV, 1.6);
          float hue = 0.5 + 0.5 * sin(vS * 61.0 + vK.z * 2.0);
          vec3 deep = mix(vec3(0.30, 0.018, 0.016), vec3(0.52, 0.060, 0.022), hue * 0.7 + 0.3 * vK.z);
          vec3 lit = mix(vec3(0.80, 0.115, 0.060), vec3(0.92, 0.27, 0.075), hue);
          col = mix(deep, lit, 0.25 + 0.55 * fres + 0.25 * smoothstep(0.5, 1.0, vK.y));
          col = mix(col, vec3(0.94, 0.45, 0.28), 0.22 * d.b + 0.25 * d.r * smoothstep(0.1, 0.6, vK.y));
          col = mix(col, vec3(0.96, 0.74, 0.50), smoothstep(0.80, 1.0, vK.y) * (0.25 + 0.6 * step(0.55, fract(vK.z * 7.0))));
          col = mix(vec3(0.55, 0.12, 0.10), col, smoothstep(0.0, 0.18, vK.y)); col *= mix(0.42, 1.0, smoothstep(0.05, 0.6, vK.y)) * (0.62 + 0.38 * abs(vK.w));                 // crowded roots are dark
          float gap = 0.12 + 0.88 * pow(abs(vK.w), 1.5) + 0.5 * fres;
          totalEmissiveRadiance += CR_FLASH * fl * gap * mix(1.0, 0.25, smoothstep(0.2, 1.0, vK.y)) * (0.35 + 0.8 * vK.z) * 0.6;
        } else { // gut
          float n = crFbm(vec2(vS * 120.0, vK.z * 5.0)); 
          col = mix(vec3(0.34, 0.24, 0.12), vec3(0.72, 0.56, 0.30), n); col = mix(col, vec3(0.85, 0.80, 0.68), fres * 0.7);
        }
        diffuseColor.rgb = col; cr.thin = 0.55; cr.volume = 0.3; cr.wrap = 0.45; cr.through = vec3(1.0, 0.36, 0.16);`,
    }, this.medium);
    this.disposables.push(shell, fin, soft, inn);
    const root = new THREE.Group(); root.name = 'singer_' + i;
    const mk = (g: THREE.BufferGeometry, m: THREE.Material, order: number) => { const x = new THREE.Mesh(g, m); x.renderOrder = order; root.add(x); return x; };
    const near = [mk(hi.inn, inn, 0), mk(hi.finL, fin, 1), mk(hi.shell, shell, 2), mk(hi.finR, fin, 3), mk(hi.soft, soft, 4)];
    const far = [mk(lo.inn, inn, 0), mk(lo.finL, fin, 1), mk(lo.shell, shell, 2), mk(lo.finR, fin, 3)];
    bindResolution(near[4], this.shared.uResY);
    this.object.add(root);
    const pos = new THREE.Vector3(Math.cos(a) * opt.radius * (0.5 + 0.5 * r()), THREE.MathUtils.lerp(opt.minY, opt.maxY, 0.35 + 0.4 * r()), Math.sin(a) * opt.radius * (0.5 + 0.5 * r())).add(opt.home);
    const dir = new THREE.Vector3(-Math.sin(a), 0, Math.cos(a));
    const n = Math.ceil((L * 1.25) / HSTEP) + 4;
    const history = Array.from({ length: n }, (_, k) => pos.clone().addScaledVector(dir, -k * HSTEP));
    return {
      root, position: pos, dir, target: pos.clone().addScaledVector(dir, 10), speed: 0.8, scale: i === 0 ? 1 : 0.72 + 0.4 * r(), roll: 0,
      history, acc: 0, hold: 0, seed: r() * 100, spine, u, near, far, fins: [near[1], near[3]], finPhase: r() * 6, waypoints: [],
    };
  }

  /** Send one animal through a list of points (object space). It swims there by itself with natural turning radius. */
  guide(index: number, points: THREE.Vector3[], onArrive?: () => void): void {
    this.individuals[index].waypoints = points.map((p, k) => ({ point: p.clone(), then: k === points.length - 1 ? onArrive : undefined }));
  }

  /** Let one animal glide past `point` at `clearance` metres (skin distance), e.g. past the player. */
  passBy(index: number, point: THREE.Vector3, clearance = 3, onPassed?: () => void): void {
    const a = this.individuals[index], to = this.tmp.copy(point).sub(a.position); to.y = 0;
    const d = to.length() || 1; to.divideScalar(d);
    const side = new THREE.Vector3(-to.z, 0, to.x); if (side.dot(a.dir) < 0) side.negate();
    const off = clearance + 1.6; // half width incl. fins
    const p1 = point.clone().addScaledVector(side, off).addScaledVector(to, -11);
    const p2 = point.clone().addScaledVector(side, off);
    const p3 = point.clone().addScaledVector(side, off + 3).addScaledVector(to, 16);
    this.guide(index, [p1, p2, p3], onPassed);
  }

  private steer(dt: number, ctx: CreatureCtx): void {
    const { opt, tmp, tmp2 } = this;
    for (let k = 0; k < this.individuals.length; k++) {
      const a = this.individuals[k];
      if (a.waypoints.length) {
        a.target.copy(a.waypoints[0].point);
        const passed = tmp.copy(a.target).sub(a.position);
        if (passed.length() < 3 || (passed.length() < 9 && passed.dot(a.dir) < 0)) { const w = a.waypoints.shift()!; w.then?.(); }
      } else if (this.autopilot && a.position.distanceTo(a.target) < 6) {
        // next patrol point: keep circling home, change height gently
        tmp.copy(a.position).sub(opt.home); const ang = Math.atan2(tmp.z, tmp.x) + 0.9 + this.r() * 0.6, rad = opt.radius * (0.45 + 0.55 * this.r());
        a.target.set(Math.cos(ang) * rad, THREE.MathUtils.lerp(opt.minY, opt.maxY, 0.15 + 0.7 * this.r()), Math.sin(ang) * rad).add(opt.home);
      }
      tmp.copy(a.target).sub(a.position).normalize();
      for (const o of this.individuals) if (o !== a) { // keep distance
        tmp2.copy(a.position).sub(o.position); const d = tmp2.length();
        if (d < 9) tmp.addScaledVector(tmp2, (9 - d) / 9 / Math.max(d, 0.1) * 0.8);
      }
      if (a.position.y > opt.maxY - 2) tmp.y -= 0.4; if (a.position.y < opt.minY + 2) tmp.y += 0.4;
      tmp.y = THREE.MathUtils.clamp(tmp.y, -0.45, 0.45); tmp.normalize();
      const turn = Math.acos(THREE.MathUtils.clamp(tmp.dot(a.dir), -1, 1)), maxT = 0.11 * dt * (a.pace ?? 1);
      if (turn > 1e-4) {
        if (turn > 2.9) tmp.addScaledVector(tmp2.set(-a.dir.z, 0, a.dir.x), 0.4).normalize();
        a.dir.lerp(tmp, Math.min(1, (maxT * Math.min(1, turn * 2.5)) / turn)).normalize();
      }
      const yaw = tmp2.set(-a.dir.z, 0, a.dir.x).dot(tmp);
      a.roll += (THREE.MathUtils.clamp(yaw, -1, 1) * 0.38 * Math.min(1, turn * 1.5) - a.roll) * Math.min(1, dt * 0.35);
      a.speed = (0.82 + 0.18 * Math.sin(ctx.time * 0.11 + a.seed)) * (a.pace ?? 1);
      const step = a.speed * dt; a.position.addScaledVector(a.dir, step); a.acc += step;
      while (a.acc >= HSTEP) {
        a.acc -= HSTEP; const last = a.history.pop()!; last.copy(a.position).addScaledVector(a.dir, -a.acc); a.history.unshift(last);
      }
      a.finPhase += dt * (0.55 + 0.45 * a.speed);
    }
  }

  private place(): void {
    for (const a of this.individuals) {
      const len = L * a.scale, u = a.u; u.uScale.value = a.scale;
      for (let i = 0; i < SN; i++) {
        const s = i / (SN - 1), d = s * len + a.acc, x = d / HSTEP;
        // history[0] lies `acc` behind the head
        const xi = (s * len - a.acc) / HSTEP, j = Math.floor(xi), f = xi - j;
        const p = a.spine[i];
        if (xi < 0) { p.set(a.position.x, a.position.y, a.position.z, 0); const q = a.history[0], g = (s * len) / Math.max(a.acc, 1e-5); p.x += (q.x - p.x) * g; p.y += (q.y - p.y) * g; p.z += (q.z - p.z) * g; }
        else { const A = a.history[Math.min(j, a.history.length - 2)], B = a.history[Math.min(j + 1, a.history.length - 1)]; p.set(A.x + (B.x - A.x) * f, A.y + (B.y - A.y) * f, A.z + (B.z - A.z) * f, 0); }
        // very gentle body wave, growing towards the tail
        const amp = (0.03 + 0.30 * s * s) * a.scale, ph = s * 7.5 - a.finPhase * 0.62;
        p.y += amp * Math.sin(ph); const side = amp * 0.6 * Math.sin(ph * 0.71 + 1.7);
        p.x += -a.dir.z * side; p.z += a.dir.x * side;
        p.w = a.roll * (1 - 0.55 * s) + 0.12 * s * Math.sin(ph * 0.6);
        void x;
      }
    }
  }

  update(dt: number, ctx: CreatureCtx): void {
    if (dt > 0) this.steer(Math.min(dt, 0.1), ctx);
    this.place();
    this.shared.uBeat.value = ctx.beatPhase;
    this.shared.uGlow.value = this.glow * (ctx.mood === 'silent' ? 0.04 : ctx.mood === 'answer' ? 1.4 : 1);
    const order = this.individuals.map((a) => ({ a, d: Math.min(...[0, 8, 16, 24, 31].map((i) => Math.hypot(a.spine[i].x - ctx.playerPos.x, a.spine[i].y - ctx.playerPos.y, a.spine[i].z - ctx.playerPos.z))) })).sort((p, q) => p.d - q.d);
    order.forEach(({ a, d }, rank) => {
      const near = d < (rank === 0 ? 30 : rank === 1 ? 12 : 0);
      for (const m of a.near) m.visible = near; for (const m of a.far) m.visible = !near;
      a.u.uTime.value = a.finPhase;
      // the veil opens when something interesting is close: it listens
      const want = THREE.MathUtils.clamp(1 - (a.position.distanceTo(ctx.playerPos) - 4) / 10, 0.12, 0.85);
      a.u.uVeil.value += (want - a.u.uVeil.value) * Math.min(1, dt * 0.4);
      // draw the fin on the far side first
      const mid = a.spine[12], nxt = a.spine[13];
      const fx = mid.x - nxt.x, fz = mid.z - nxt.z, right = (ctx.playerPos.x - mid.x) * -fz + (ctx.playerPos.z - mid.z) * fx > 0;
      for (const set of [a.near, a.far]) { set[1].renderOrder = right ? 1 : 3; set[3].renderOrder = right ? 3 : 1; }
      this.tmp.set(a.spine[15].x, a.spine[15].y, a.spine[15].z);
      for (const m of near ? a.near : a.far) setBounds(m, this.tmp, L * 0.75 * a.scale);
    });
  }

  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
