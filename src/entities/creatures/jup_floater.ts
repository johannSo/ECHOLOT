import * as THREE from 'three';
import { fleshMaterial, GeoBuilder, loadTex, makeMedium, Medium, NOISE_GLSL, setBounds } from './flesh';
import { bindResolution, HAIR_GLSL } from './hair';
import { pulseGLSL } from './rhythm';
import { Creature, CreatureCtx, rng } from './types';

const SHAPE_GLSL = /* glsl */`
uniform float uTime, uBeat, uVoice;
attribute vec4 aInst; // seed, rib count, breath delay (beats), age 0..1
/** a: azimuth, v: 0 top .. 1 mouth, 1..1.16 siphon. Unit radius. b: breathing */
vec3 crShape(float a, float v, float b, out float lobe){
  float seed = aInst.x, nr = aInst.y;
  float ph = min(v, 1.0) * 3.14159 * 0.865;
  float x = sin(ph), y = cos(ph);
  y = y < 0.0 ? y * (0.62 + 0.10 * aInst.w) : y * 0.70;
  // long folded siphon hanging from the tucked underside, frayed at the lip
  float t = max(v - 1.0, 0.0) / 0.16; float neck = 1.0 - pow(1.0 - t, 2.2);
  float lob = 0.5 + 0.5 * sin(a * 5.0 + 1.2 * sin(a * 2.0 + seed * 4.0));
  y -= t * (0.42 + 0.14 * sin(seed * 3.0)) + t * t * (0.62 * lob * lob + 0.10 * sin(a * 3.0 + seed));
  x -= 0.30 * neck; x += t * t * (0.10 - 0.10 * lob);
  float folds = sin(a * 9.0 + 1.6 * sin(a * 2.0 + seed) + 2.5 * t) + 0.55 * sin(a * 16.0 - 3.0 * t + seed);
  x += (0.020 * smoothstep(0.80, 1.05, v) + 0.030 * t) * folds + 0.022 * t * t * (sin(a * 27.0 + 9.0 * t - uTime * 0.25) + 0.6 * sin(a * 41.0 - 14.0 * t + uTime * 0.18));
  x *= mix(1.0, 1.0 - 0.14 * b, smoothstep(0.85, 1.06, v));                // siphon closes while breathing out
  // panels bulge between the ribs; some are slack
  float rp = a * nr / 6.28318 + 0.55 * sin(a * 2.0 + seed * 5.0) + 0.26 * sin(a * 5.0 + seed) + 0.16 * sin(y * 4.0 + a * 3.0 + seed) * smoothstep(0.05, 0.4, v), cell = floor(rp), f = fract(rp);
  float slack = 0.6 + 0.8 * fract(sin((mod(cell, nr) + seed * 13.0) * 12.9898) * 43758.5);
  lobe = pow(sin(f * 3.14159), 0.7);
  float amp = (0.024 + 0.012 * b) * slack * smoothstep(0.0, 0.25, v) * (1.0 - smoothstep(0.75, 1.0, v));
  x += amp * (lobe - 0.7) * (0.35 + x);
  // growth is never perfectly round
  float lb = 0.5 + 0.5 * sin(a * (3.0 + floor(fract(seed * 1.7) * 3.0)) + seed * 2.0 + y * 1.1); x *= 0.95 + 0.13 * lb * smoothstep(0.03, 0.45, v) * (1.0 - 0.6 * smoothstep(0.7, 1.0, v)); // drei bis fünf große Gaskammern statt einer Kugel
  x *= 1.0 + 0.035 * sin(a * 2.0 + seed * 7.0) + 0.02 * sin(a * 3.0 - seed * 3.0 + y * 2.5) + 0.012 * sin(y * 9.0 + seed);
  x *= 1.0 - 0.034 * b * sin(min(v, 1.0) * 3.14159);
  y *= 1.0 + 0.016 * b;
  vec3 p = vec3(cos(a) * x, y, sin(a) * x);
  float dr = y < -0.55 ? (y + 0.55) : 0.0; p.x += 0.16 * dr * sin(uTime * 0.11 + seed) ; p.z += 0.14 * dr * cos(uTime * 0.09 + seed * 2.0);
  p.x *= 1.0 + 0.30 * fract(seed * 3.7); p.y += 0.10 * p.x * sin(seed * 11.0) * smoothstep(-0.9, 0.2, y); // elongated, slightly lopsided
  p.x += 0.07 * (y * y) * sin(seed * 5.0) + 0.02 * sin(uTime * 0.05 + seed); p.z += 0.06 * (y * y) * cos(seed * 9.0);
  return p;
}
float crBreath(float v){ return crPulse(uBeat - aInst.z - v * 0.10) * uVoice; }
#ifdef USE_INSTANCING
#define CRMV (modelViewMatrix * instanceMatrix)
#else
#define CRMV modelViewMatrix
#endif
`;

const FRAG = /* glsl */`uniform sampler2D tDetail, tNormal; uniform float uTime, uBeat;`;

export interface FloaterOptions {
  count?: number; seed?: number;
  /** horizontal spread of the herd and vertical spread in metres (object origin = centre) */
  spread?: number; height?: number;
  /** diameters in metres */
  minSize?: number; maxSize?: number;
  /** explicit herd (overrides the options above) */
  herd?: { position: THREE.Vector3; diameter: number }[];
  /** number of sinkers and edge length of the box they live in (follows the player) */
  sinkers?: number; sinkerBox?: number;
  medium?: Medium;
}

/** Jupiter: "Schweber". Herd of hot-hydrogen balloon beings plus fast small "Sinker". 4 draw calls. */
export class JupFloater implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  /** position (object space), diameter and sway of each being; may be edited */
  readonly herd: { position: THREE.Vector3; diameter: number; yaw: number; seed: number; ribs: number; delay: number; age: number }[] = [];
  private hi: THREE.InstancedMesh; private lo: THREE.InstancedMesh; private arms: THREE.InstancedMesh; private sink: THREE.Mesh;
  private u = { uTime: { value: 0 }, uBeat: { value: 0 }, uVoice: { value: 1 }, uResY: { value: 1080 }, uPlayer: { value: new THREE.Vector3() }, uBox: { value: 500 } };
  private disposables: { dispose(): void }[] = [];

  static async load(baseUrl: string, _gltf?: unknown, opts: FloaterOptions = {}): Promise<JupFloater> {
    const [d, n] = await Promise.all([loadTex(baseUrl + 'flesh_detail.webp'), loadTex(baseUrl + 'flesh_normal.webp')]);
    return new JupFloater(d, n, opts);
  }

  constructor(tDetail: THREE.Texture, tNormal: THREE.Texture, o: FloaterOptions) {
    this.object.name = 'jup_floater'; this.medium = o.medium ?? makeMedium();
    const r = rng(o.seed ?? 4), count = o.herd?.length ?? o.count ?? 7, spread = o.spread ?? 520, height = o.height ?? 220;
    for (let i = 0; i < count; i++) {
      let p = new THREE.Vector3(), d = 0;
      if (o.herd) { p = o.herd[i].position.clone(); d = o.herd[i].diameter; }
      else for (let k = 0; k < 40; k++) {
        d = THREE.MathUtils.lerp(o.minSize ?? 60, o.maxSize ?? 200, i === 0 ? 0.8 : Math.pow(r(), 1.4));
        const a = r() * 6.283, q = i === 0 ? 0 : Math.sqrt(0.08 + 0.92 * r()) * spread;
        p.set(Math.cos(a) * q, (r() - 0.5) * height, Math.sin(a) * q);
        if (this.herd.every((h) => h.position.distanceTo(p) > (h.diameter + d) * 0.85)) break;
      }
      this.herd.push({ position: p, diameter: d, yaw: r() * 6.283, seed: r() * 10, ribs: 18 + Math.floor(r() * 5) * 2, delay: i === 0 ? 0 : 0.05 * r(), age: THREE.MathUtils.clamp((d - 60) / 140, 0, 1) });
    }
    const env = (na: number, nv: number, siphon: number) => {
      const b = new GeoBuilder({ position: 3 });
      b.grid(na, nv + siphon, (u, _v, _i, j) => ({ position: [u * Math.PI * 2, j <= nv ? j / nv : 1 + 0.16 * ((j - nv) / siphon), 0] }));
      const g = b.build(), split = na * nv * 6; g.addGroup(0, split, 0); g.addGroup(split, g.getIndex()!.count - split, 1);
      return g;
    };
    const gHi = env(256, 60, 18), gLo = env(128, 28, 8);
    const uni = { ...this.u, tDetail: { value: tDetail }, tNormal: { value: tNormal } };
    const skin = fleshMaterial({
      name: 'floater-skin', uniforms: uni, transparent: true, depthWrite: true, f0: 0.026, roughness: 0.42, side: THREE.FrontSide,
      vertexPars: pulseGLSL(1) + SHAPE_GLSL + 'varying vec4 vI; varying vec3 vP, vPd, vUx, vUy, vUz; varying vec3 vAV; varying float vD;',
      vertexMain: /* glsl */`
        float a = position.x, v = position.y, l, l2; float b = crBreath(v);
        crPos = crShape(a, v, b, l);
        vec3 da = crShape(a + 0.012, v, b, l2) - crShape(a - 0.012, v, b, l2);
        vec3 dv = crShape(a, v + 0.006, b, l2) - crShape(a, max(v - 0.006, 0.0005), b, l2);
        crNormal = normalize(cross(dv, da) + vec3(0.0, v < 0.004 ? 1.0 : 0.0, 0.0));
        if (dot(crNormal, vec3(crPos.x, crPos.y * 0.3, crPos.z)) < 0.0) crNormal = -crNormal;
        vI = aInst; vP = crPos; vAV = vec3(a, v, b);
        mat3 m = mat3(CRMV); vD = length(m[0]); m /= vD; vUx = m[0]; vUy = m[1]; vUz = m[2];`,
      fragmentPars: FRAG + NOISE_GLSL + /* glsl */`varying vec4 vI; varying vec3 vP, vPd, vUx, vUy, vUz; varying vec3 vAV; varying float vD;
        `,
      fragmentMain: /* glsl */`
        float a = vAV.x, v = vAV.y, b = vAV.z; vec3 P = vP; float R = vD;             // metres = unit * R
        mat3 toV = mat3(vUx, vUy, vUz); vec3 rd = normalize(-crV * toV);                 // view ray in body axes
        float rxz = length(P.xz);
        vec3 Ta = vec3(-sin(a), 0.0, cos(a)), Tv = normalize(cross(Ta, vec3(P.x, P.y * 0.8, P.z) / max(length(P), 1e-3)));
        // metric skin coordinates, stretched along the ribs
        float arcs = max(rxz, 0.12) * R;
        vec2 m = vec2(v * 2.2 * R, a * R * 0.62);
        float yr = v < 1.0 ? cos(v * 2.7175) : -0.91; yr *= yr < 0.0 ? 0.62 + 0.10 * vI.w : 0.70; float warp = 0.16 * sin(yr * 4.0 + a * 3.0 + vI.x) * smoothstep(0.05, 0.4, v);
        float ribs = a * vI.y / 6.28318 + 0.55 * sin(a * 2.0 + vI.x * 5.0) + 0.26 * sin(a * 5.0 + vI.x) + warp; float cell = floor(ribs), f = fract(ribs); float hc = crH1(mod(cell, vI.y) + vI.x);
        vec3 d1 = texture2D(tDetail, m / 46.0 + vI.x).rgb, d2 = texture2D(tDetail, m / 13.0 + 0.3).rgb, d3 = texture2D(tDetail, m / 3.4).rgb;
        vec3 n1 = texture2D(tNormal, m / 46.0 + vI.x).rgb, n2 = texture2D(tNormal, m / 9.0).rgb, n3 = texture2D(tNormal, m / 150.0 + 0.41 * vI.x).rgb;
        float strong = mod(cell + step(0.5, f), 2.0) < 0.5 ? 1.0 : smoothstep(0.16, 0.42, v); // every second rib starts lower down
        // crow's feet: wrinkles radiating from the rib cords, tighter when the skin contracts
        float fr = min(f, 1.0 - f); float wr = exp(-fr * 9.0) * (0.45 + 0.8 * b) * smoothstep(0.12, 0.35, v) * strong;
        float wav = sin(m.x * 0.85 + hc * 40.0 + 5.0 * fr) + 0.6 * sin(m.x * 2.1 + hc * 90.0 - 9.0 * fr);
        float wf = fwidth(m.x), cw = cos(m.x * 0.85 + hc * 40.0 + 5.0 * fr) * 0.32 * (1.0 - smoothstep(0.7, 2.0, wf)) + 0.35 * cos(m.x * 2.1 + hc * 90.0 - 9.0 * fr) * (1.0 - smoothstep(0.3, 0.8, wf)); // finer than a pixel: fade
        vec2 nx = (n1.xy + n2.xy - 1.0) * vec2(0.55) + vec2(cw * wr * 0.9, 0.0);
        vec3 vTa = toV * Ta, vTv = toV * Tv; normal = normalize(normal + vTv * nx.x + vTa * nx.y); crNV = clamp(abs(dot(normal, crV)), 0.04, 1.0);
        float cord; { float g = min(f, 1.0 - f), w = fwidth(ribs); cord = (1.0 - smoothstep(0.022, 0.05 + min(w, 0.4), g)) * strong * min(1.0, 0.08 / max(w, 0.02)); } float cord2 = 0.0;
        { float g = abs(f - 0.5); cord2 = (1.0 - smoothstep(0.006, 0.03 + fwidth(ribs), g)) * 0.6; }
        float hoops = smoothstep(0.90, 0.995, sin(v * 96.0 + 1.5 * (n1.b - 0.5) + hc * 0.8)) * smoothstep(0.05, 0.2, v);
        float cap = smoothstep(0.60, 0.10, v + 0.24 * (n3.b - 0.5) + 0.05 * (n1.b - 0.5));               // sun-facing pigment
        float freck = smoothstep(0.48, 0.80, n1.b * 0.45 + n3.b * 0.62 + 0.10 * cap) * (0.35 + 0.65 * d3.b);
        // radiating marks: every second pair of panels carries a dark wedge that opens towards the rim (as in compass jellies), ragged and never quite alike
        float mk = ribs * 0.5 + 0.09 * (n3.b - 0.5) + 0.03 * (n1.b - 0.5), mf = abs(fract(mk) - 0.5), mh = crH1(mod(floor(mk), vI.y * 0.5) + vI.x * 3.0);
        float mw = mix(0.03, 0.34, smoothstep(0.18, 0.86, v)) * (0.70 + 0.5 * mh), aaM = 0.045 + fwidth(ribs) * 0.6;
        float mark = (1.0 - smoothstep(mw - aaM, mw + aaM, mf)) * mix(1.0, 0.45, smoothstep(0.10, 0.0, mf - mw + 0.12) * smoothstep(0.35, 0.7, v)) * smoothstep(0.10, 0.26, v + 0.1 * (n3.b - 0.5)) * (1.0 - smoothstep(0.84, 0.97, v)) * (0.75 + 0.35 * n1.b);
        float veins = pow(d1.r, 1.4) * 0.5 * smoothstep(0.35, 0.65, n3.b) + d2.r * 0.35 * (0.3 + n1.b);
        float siph = smoothstep(0.78, 0.99, v + 0.05 * (n1.b - 0.5));
        float pig = clamp(max(cap * 0.90, mark * 0.95) + freck * 0.50, 0.0, 0.92);                      // melanin-like: blocks light from both sides
        // ---- skin
        vec3 skinC = mix(vec3(0.70, 0.55, 0.38), vec3(0.80, 0.70, 0.56), n3.b);
        skinC = mix(skinC, vec3(0.72, 0.60, 0.48), smoothstep(0.55, 0.95, v) * 0.7);
        skinC = mix(skinC, vec3(0.185, 0.085, 0.056), pig);
        skinC = mix(skinC, vec3(0.46, 0.265, 0.165), clamp(veins * 0.40, 0.0, 0.6));
        skinC = mix(skinC, vec3(0.86, 0.78, 0.64), clamp(d2.g * 0.7 + d3.g * 0.35 * (1.0 - cap), 0.0, 0.7) * (1.0 - 0.75 * pig));
        skinC *= 0.74 + 0.18 * d3.b + 0.10 * d2.b - 0.12 * d3.r;
        skinC = mix(skinC, vec3(0.80, 0.68, 0.52), cord * 0.34 + cord2 * 0.10); skinC = mix(skinC, vec3(0.58, 0.44, 0.33), hoops * 0.25);
        { float fo = sin(a * 9.0 + 1.6 * sin(a * 2.0 + vI.x)); skinC = mix(skinC, mix(vec3(0.36, 0.20, 0.13), vec3(0.58, 0.42, 0.30), clamp(0.35 + 0.35 * fo + 0.4 * d1.b, 0.0, 1.0)), siph); }
        float T = (1.0 - 0.55 * max(cap, mark)) * (1.0 - 0.35 * freck) * (1.0 - 0.5 * cord - 0.2 * cord2) * (1.0 - 0.55 * clamp(veins, 0.0, 1.0)) * (1.0 - 0.15 * hoops);
        T *= mix(0.45, 1.0, smoothstep(0.0, 0.55, crNV));                                                  // oblique = thicker
        // ---- far wall seen through the skin (ellipsoid approximation)
        vec3 E = vec3(1.0 + 0.30 * fract(vI.x * 3.7), P.y < 0.0 ? 0.66 : 0.72, 1.0); vec3 pe = P / E, re = rd / E; float A = dot(re, re), B = dot(pe, re);
        float tt = max(-2.0 * B / A, 0.0); vec3 Q = P + rd * tt; vec3 Nq = normalize(Q / (E * E));
        float qa = atan(Q.z, Q.x), qv = acos(clamp(Q.y / 0.70, -1.0, 1.0)) / 2.72;
        float inside = smoothstep(0.02, 0.5, tt) * (1.0 - smoothstep(0.95, 1.02, v));
        vec3 qd = texture2D(tNormal, vec2(qv * 2.35, qa * 0.62) * R / 150.0 + 0.41 * vI.x).rgb;
        float qrib; { float g = abs(fract(qa * vI.y / 6.28318 + 0.5) - 0.5); qrib = 1.0 - 0.26 * exp(-g * g * 160.0); }
        float qcap = smoothstep(0.50, 0.05, qv + 0.16 * (qd.b - 0.5));
        vec3 wall = mix(vec3(0.78, 0.63, 0.46), vec3(0.50, 0.28, 0.14), qcap) * qrib * (0.75 + 0.5 * qd.b);
        // ---- heating organ: lobed dark-red mass below the crown, seen as path length through a soft ellipsoid (reads the same from every side)
        vec3 oc = vec3(0.0, 0.15, 0.0), os = vec3(0.25, 0.36, 0.25) * (1.0 + 0.05 * b), op = (P - oc) / os, od = rd / os;
        float oa = dot(od, od), tc = max(-dot(op, od) / oa, 0.0); vec3 K = P + rd * tc - oc;
        float ka = atan(K.z, K.x), kr = length(K.xz), sc = clamp((0.37 - K.y) / 0.74, 0.0, 1.0);
        float lob = 1.0 + smoothstep(0.0, 0.12, kr) * (0.20 * sin(ka * 5.0 + vI.x) * sin(sc * 9.0 + vI.x * 2.0) + 0.08 * sin(ka * 11.0 + sc * 17.0));
        vec3 of = 0.5 * (texture2D(tDetail, K.xz * 1.6 + vI.x).rgb + texture2D(tDetail, K.xy * 1.6 + vI.x * 0.7).rgb), on = texture2D(tNormal, K.xy * 1.1 + K.zx * 0.7 + vI.x).rgb;
        lob *= 0.90 + 0.40 * (on.b - 0.35); float q = length(op + od * tc) / lob, len = 2.0 * max(1.0 - q * q, 0.0) * lob / sqrt(oa);
        float organ = (1.0 - exp(-9.0 * len)) * (0.72 + 0.28 * of.b); organ *= inside * smoothstep(0.0, 0.15, tc);
        float stays = smoothstep(0.82, 1.0, sin(ka * vI.y * 0.25 + sin(sc * 6.0) * 0.6)) * smoothstep(0.03, 0.14, kr) * exp(-pow(kr / 0.55, 2.0)) * 0.4 * inside * (1.0 - organ);
        vec3 orgC = mix(vec3(0.040, 0.012, 0.010), vec3(0.17, 0.070, 0.045), smoothstep(0.0, 1.0, q) * 0.6 + 0.5 * of.r);
        wall *= 1.0 - 0.97 * organ; wall *= mix(vec3(1.0), vec3(1.0, 0.56, 0.38), 0.6 * exp(-pow(max(q - 1.0, 0.0) * 2.1, 2.0)) * inside); wall *= 1.0 - stays;
        diffuseColor.rgb = skinC * mix(1.0, mix(0.55, 1.0, siph), T * smoothstep(0.1, 0.7, crNV));
        cr.thin = T * 0.6 * (1.0 - 0.85 * organ) * (1.0 - 0.6 * pig); cr.volume = 0.25; cr.wrap = 0.55; cr.through = vec3(1.0, 0.72, 0.46); cr.forward = 0.35;
        cr.inner = (wall * 0.85 + orgC * organ * 0.6) * T * 1.05 * inside * (1.0 - 0.72 * pig); cr.innerN = toV * Nq;
        // siphon folds: thin wet tissue, light arrives through the opposite side
        if (siph > 0.0) { cr.inner = mix(cr.inner, vec3(0.62, 0.30, 0.17) * (0.35 + 0.65 * d2.b) * 0.55, siph); cr.thin = mix(cr.thin, 0.24, siph); cr.innerN = normalize(mix(cr.innerN, toV * vec3(-P.x, 0.4, -P.z), siph)); }
        roughnessFactor = mix(0.34, 0.50, cap) + 0.14 * d2.b + 0.10 * d3.r;
        // the envelope is a film: clouds shine through where it is thin, the limb and the organ close it
        float clr = T * smoothstep(0.12, 0.75, crNV) * (1.0 - organ) * (1.0 - 0.6 * stays) * (1.0 - siph) * (0.75 + 0.5 * n3.b) * (1.0 - 0.75 * pig); diffuseColor.a = 1.0 - 0.40 * clamp(clr, 0.0, 1.0); diffuseColor.rgb *= mix(1.0, 0.75, clr) * mix(vec3(1.0), mix(vec3(0.24, 0.13, 0.11), vec3(0.42, 0.27, 0.22), of.b), organ) * mix(vec3(1.0), vec3(0.92, 0.88, 1.0), 1.0 - siph);
        { float eN = abs(dot(normalize(nonPerturbedNormal), crV)); diffuseColor.a *= smoothstep(0.0, 1.5 * fwidth(eN) + 1e-4, eN); } // the overlay target has no MSAA: soften the outline here`,
    }, this.medium);
    const siphon = fleshMaterial({
      name: 'floater-siphon', uniforms: uni, transparent: true, depthWrite: false, side: THREE.DoubleSide, f0: 0.012, roughness: 0.5,
      vertexPars: pulseGLSL(1) + SHAPE_GLSL + 'varying vec4 vI; varying vec3 vP, vAV, vUx, vUy, vUz; varying float vD;',
      vertexMain: /* glsl */`
        float a = position.x, v = position.y, l; float b = crBreath(v);
        crPos = crShape(a, v, b, l); vec3 da = crShape(a + 0.008, v, b, l) - crShape(a - 0.008, v, b, l), dv = crShape(a, v + 0.004, b, l) - crShape(a, v - 0.004, b, l);
        crNormal = normalize(cross(dv, da)); vI = aInst; vP = crPos; vAV = vec3(a, (v - 1.0) / 0.16, b);
        mat3 m = mat3(CRMV); vD = length(m[0]); m /= vD; vUx = m[0]; vUy = m[1]; vUz = m[2];`,
      fragmentPars: FRAG + NOISE_GLSL + 'varying vec4 vI; varying vec3 vP, vAV, vUx, vUy, vUz; varying float vD;',
      fragmentMain: /* glsl */`
        float a = vAV.x, t = vAV.y; vec2 m = vec2(t * 0.95, a * 0.24) * vD;
        vec3 d1 = texture2D(tDetail, m / 30.0 + vI.x).rgb, d2 = texture2D(tDetail, m / 8.0).rgb, n1 = texture2D(tNormal, m / 14.0).rgb;
        vec3 Ta = mat3(vUx, vUy, vUz) * vec3(-sin(a), 0.0, cos(a)); normal = normalize(normal + Ta * (n1.y - 0.5) * 0.7 + vUy * (n1.x - 0.5) * 0.5); crNV = clamp(abs(dot(normal, crV)), 0.05, 1.0);
        float fold = 0.5 + 0.5 * sin(a * 9.0 + 1.6 * sin(a * 2.0 + vI.x) + 2.5 * t);
        float lip = t + 0.05 * (crN2(vec2(a * 14.0, vI.x)) - 0.5); float edge = smoothstep(0.90, 0.985, lip);
        float tau = (0.55 * (1.0 - t) * (1.0 - t) + 0.10 + 0.10 * n1.b) / (0.22 + crNV) + d1.b * d1.b * 0.55 + d2.b * d2.b * 0.25 + d1.r * 0.30 * (1.0 - 0.6 * t) + fold * 0.22 * (1.0 - 0.5 * t) + edge * 0.5;
        tau = mix(5.0, tau, smoothstep(0.02, 0.62, t)); tau += 0.25 * (1.0 - t);
        vec3 col = mix(vec3(0.34, 0.18, 0.12), vec3(0.60, 0.44, 0.32), clamp(0.15 + 0.55 * t + 0.5 * d1.b, 0.0, 1.0)); col = mix(col, vec3(0.72, 0.56, 0.42), edge * 0.5 + d2.g * 0.4);
        diffuseColor.rgb = col; diffuseColor.a = (1.0 - exp(-tau)) * (1.0 - smoothstep(0.985, 1.0, lip));
        cr.thin = 0.24; cr.volume = 0.4; cr.forward = 0.08; cr.wrap = 0.4; cr.through = vec3(1.0, 0.70, 0.48);`,
    }, this.medium);
    this.disposables.push(siphon);
    this.hi = new THREE.InstancedMesh(gHi, [skin, siphon], 2); this.lo = new THREE.InstancedMesh(gLo, [skin, siphon], count); this.hi.renderOrder = this.lo.renderOrder = 1;
    for (const [m, n] of [[this.hi, 2], [this.lo, count]] as const) m.geometry.setAttribute('aInst', new THREE.InstancedBufferAttribute(new Float32Array(n * 4), 4));

    // ---- tentacles
    const b = new GeoBuilder({ position: 3, aA: 4 }); const NT = 62, SEG = 40;
    for (let i = 0; i < NT; i++) {
      const arm = i < 9, az = arm ? (i / 9) * 6.283 + (r() - 0.5) * 0.4 : r() * 6.283, len = arm ? 1.5 + 1.1 * r() : 0.5 + 2.3 * Math.pow(r(), 1.6), rad = arm ? 0.052 : 0.0016 + 0.0022 * r(), rnd = r(), base = b.count;
      for (let j = 0; j <= SEG; j++) for (let s = -1; s <= 1; s += 2) b.vert({ position: [az, j / SEG, s], aA: [len, rad, rnd, arm ? 1 : 0] });
      for (let j = 0; j < SEG; j++) { const q = base + j * 2; b.idx.push(q, q + 1, q + 2, q + 1, q + 3, q + 2); }
    }
    const gA = b.build(); gA.setAttribute('aInst', new THREE.InstancedBufferAttribute(new Float32Array(count * 4), 4));
    const armM = fleshMaterial({
      name: 'floater-arms', uniforms: uni, transparent: true, depthWrite: false, side: THREE.DoubleSide, f0: 0.006, roughness: 0.8,
      vertexPars: pulseGLSL(1) + SHAPE_GLSL + HAIR_GLSL + /* glsl */`attribute vec4 aA; varying vec4 vA; varying vec3 vH; varying float vCov;
        vec3 strand(float az, float t){
          float l; vec3 root = crShape(az, aA.w > 0.5 ? 0.985 : (aA.z < 0.45 ? 1.13 : 0.985 + 0.05 * fract(aA.z * 17.0)), 0.0, l) * vec3(0.98, 0.995, 0.98); float s = t * aA.x; float w = 1.0 - exp(-s * 1.4);
          float lag = uTime * 0.16 - s * 1.5 + aInst.x * 3.0;                         // slow wave running down
          float pull = crPulse(uBeat - aInst.z - 0.16 - s * 0.22) * uVoice;
          vec3 p = root + vec3(cos(az), 0.0, sin(az)) * (0.10 * w + 0.10 * s * aA.z) ;
          p.y -= s * (1.0 - 0.018 * pull);
          p.x += w * (0.20 * sin(lag) + 0.07 * sin(lag * 2.3 + aA.z * 20.0)) + 0.030 * s * sin(s * 5.0 - uTime * 0.23 + aA.z * 50.0);
          p.z += w * (0.16 * cos(lag * 0.83 + 1.0) + 0.07 * sin(lag * 1.9 + aA.z * 31.0)) + 0.030 * s * cos(s * 4.3 - uTime * 0.2 + aA.z * 70.0);
          return p; }`,
      vertexMain: /* glsl */`
        vec3 p0 = strand(position.x, position.y), p1 = strand(position.x, position.y + 0.012);
        float t = position.y; float rad = aA.y * (aA.w > 0.5 ? (1.0 - 0.7 * t) * (0.35 + 0.65 * smoothstep(0.0, 0.2, t)) : 1.25 * (1.0 - 0.8 * t));
        crPos = crHair(p0, p1 - p0, position.z, rad, vCov, crNormal); vA = aA; vH = vec3(position.z, t * aA.x, t);`,
      fragmentPars: FRAG + NOISE_GLSL + 'varying vec4 vA; varying vec3 vH; varying float vCov;',
      fragmentMain: /* glsl */`
        float x = vH.x, s = vH.y; float al; vec3 col;
        if (vA.w > 0.5) { // arm: muscular cord with hundreds of fine side threads
          float ax = abs(x); float wx = fwidth(x); float cw = 0.055 + 0.015 * sin(s * 90.0); float cordA = (1.0 - smoothstep(cw, max(cw * 1.4, cw + wx * 1.2), ax)) * min(1.0, cw * 2.2 / max(wx, 0.001));
          float k = s * 130.0 + ax * 5.0 * (0.6 + vA.z) + vA.z * 40.0; float id = floor(k); float th = abs(fract(k) - 0.5) * 2.0;
          float lenT = 0.45 + 0.55 * crH1(id + step(0.0, x) * 57.0); float aa = clamp(fwidth(k) * 1.5, 0.0, 1.0);
          float threads = mix(smoothstep(0.62, 0.95, th), 0.24, aa) * (1.0 - smoothstep(lenT * 0.75, lenT, ax));
          al = max(cordA * 0.96, threads * 0.58 * (1.0 - ax)) ; col = mix(vec3(0.42, 0.20, 0.14), vec3(0.24, 0.060, 0.045), cordA * (0.5 + 0.5 * sin(s * 46.0)));
        } else { al = 0.9 * (1.0 - 0.4 * x * x); col = mix(vec3(0.24, 0.085, 0.060), vec3(0.42, 0.26, 0.18), vH.z); }
        diffuseColor.rgb = col; diffuseColor.a = al * vCov * (1.0 - smoothstep(0.75, 1.0, vH.z)) * smoothstep(0.0, 0.02, vH.z);
        cr.thin = 0.5; cr.volume = 0.6; cr.forward = 0.15; cr.through = vec3(1.0, 0.80, 0.62);`,
    }, this.medium);
    this.arms = new THREE.InstancedMesh(gA, armM, count); this.arms.renderOrder = 2; bindResolution(this.arms, this.u.uResY);

    // ---- sinkers: thin plates with a keel, tumbling down fast
    const ns = o.sinkers ?? 700; this.u.uBox.value = o.sinkerBox ?? 420;
    const sg = new THREE.InstancedBufferGeometry(); {
      const c = new GeoBuilder({ position: 3, normal: 3 });
      c.grid(8, 4, (u, v) => { const an = u * 6.2832, rr = Math.sin(v * Math.PI); const y = Math.cos(v * Math.PI); return { position: [Math.cos(an) * rr, y * 0.12 + 0.22 * rr * rr * Math.cos(an) * Math.cos(an), Math.sin(an) * rr * 0.55], normal: [Math.cos(an) * rr * 0.12, y, Math.sin(an) * rr * 0.2] }; }, true);
      const g0 = c.build(); sg.setAttribute('position', g0.getAttribute('position')); sg.setAttribute('normal', g0.getAttribute('normal')); sg.setIndex(g0.getIndex());
      const arr = new Float32Array(ns * 4); for (let i = 0; i < ns * 4; i++) arr[i] = r(); sg.setAttribute('aS', new THREE.InstancedBufferAttribute(arr, 4)); sg.instanceCount = ns;
    }
    const sinkM = fleshMaterial({
      name: 'floater-sinker', uniforms: uni, transparent: true, depthWrite: false, side: THREE.DoubleSide, f0: 0.03, roughness: 0.45,
      vertexPars: /* glsl */`uniform float uTime, uBox, uResY; uniform vec3 uPlayer; attribute vec4 aS; varying float vFade; varying float vEdge;
        mat3 rot(vec3 e){ vec3 c = cos(e), s = sin(e); return mat3(c.y*c.z, c.y*s.z, -s.y, s.x*s.y*c.z-c.x*s.z, s.x*s.y*s.z+c.x*c.z, s.x*c.y, c.x*s.y*c.z+s.x*s.z, c.x*s.y*s.z-s.x*c.z, c.x*c.y); }`,
      vertexMain: /* glsl */`
        float sz = mix(0.12, 0.55, pow(aS.w, 3.0)); float sp = 3.0 + 5.0 * aS.x + 2.0 * aS.w; float T = uTime + aS.y * 100.0;
        vec3 q = aS.xyz * uBox; q.y -= T * sp; q.x += T * 1.6 * (aS.z - 0.3) + 3.0 * sin(T * 0.9 + aS.x * 30.0); q.z += T * 1.1 * (aS.y - 0.5) + 3.0 * cos(T * 0.7 + aS.z * 30.0);
        q = mod(q - uPlayer + 0.5 * uBox, uBox) - 0.5 * uBox;
        float d = length(q); vFade = (1.0 - smoothstep(0.36, 0.5, d / uBox)) * smoothstep(8.0, 20.0, d);
        float px = d * 2.0 / (projectionMatrix[1][1] * uResY); float k = max(sz, px * 0.7); vFade *= min(1.0, sz * sz / (k * k));
        mat3 M = rot(vec3(0.7 * sin(T * 2.2), T * (0.8 + aS.x), 0.8 * cos(T * 1.9 + aS.z * 9.0)));
        crPos = uPlayer + q + M * position * k; crNormal = normalize(M * normal); vEdge = length(position.xz);`,
      fragmentPars: 'varying float vFade; varying float vEdge;',
      fragmentMain: /* glsl */`diffuseColor.rgb = mix(vec3(0.17, 0.105, 0.075), vec3(0.58, 0.47, 0.36), smoothstep(0.4, 1.0, vEdge)); diffuseColor.a = vFade * mix(0.95, 0.5, vEdge * vEdge); cr.thin = 0.8; cr.through = vec3(1.0, 0.78, 0.58);`,
    }, this.medium);
    this.sink = new THREE.Mesh(sg, sinkM); this.sink.renderOrder = 3; this.sink.frustumCulled = false; bindResolution(this.sink, this.u.uResY);
    this.disposables.push(gHi, gLo, gA, sg, skin, armM, sinkM, tDetail, tNormal);
    this.object.add(this.hi, this.lo, this.arms, this.sink);
    this.update(0, { time: 0, pulse: 0, beatPhase: 0, playerPos: new THREE.Vector3(), lampPos: new THREE.Vector3(), lampDir: new THREE.Vector3(), lampOn: false });
  }

  private m = new THREE.Matrix4(); private q = new THREE.Quaternion(); private e = new THREE.Euler(); private p = new THREE.Vector3(); private s = new THREE.Vector3();

  update(_dt: number, ctx: CreatureCtx): void {
    const t = ctx.time; this.u.uTime.value = t; this.u.uBeat.value = ctx.beatPhase; this.u.uVoice.value = ctx.mood === 'silent' ? 0.15 : 1; this.u.uPlayer.value.copy(ctx.playerPos);
    // films blend back to front; the two nearest get the fine skin (insertion sort, no garbage)
    const H = this.herd, n = H.length, c = this.p, o = this.order, D = this.dist; let nh = 0, nl = 0, far = 0; if (o.length !== n) { o.length = 0; for (let i = 0; i < n; i++) o.push(i); }
    for (let i = 0; i < n; i++) D[i] = H[i].position.distanceTo(ctx.playerPos); for (let i = 1; i < n; i++) { const k = o[i]; let j = i - 1; while (j >= 0 && D[o[j]] < D[k]) { o[j + 1] = o[j]; j--; } o[j + 1] = k; }
    let n0 = -1, n1 = -1; for (let i = 0; i < n; i++) { const q = D[i] / H[i].diameter; if (q > 7) continue; if (n0 < 0 || q < D[n0] / H[n0].diameter) { n1 = n0; n0 = i; } else if (n1 < 0 || q < D[n1] / H[n1].diameter) n1 = i; }
    for (const i of o) { const h = H[i], w = h.seed;
      c.copy(h.position); c.y += 5 * Math.sin(t * 0.045 + w * 2); c.x += 6 * Math.sin(t * 0.031 + w); c.z += 6 * Math.cos(t * 0.027 + w * 3);
      this.q.setFromEuler(this.e.set(0.05 * Math.sin(t * 0.06 + w), h.yaw + t * 0.004, 0.05 * Math.cos(t * 0.05 + w * 1.7)));
      this.m.compose(c, this.q, this.s.setScalar(h.diameter / 2)); if (i === n0 || i === n1) this.put(this.hi, nh++, h); else this.put(this.lo, nl++, h); this.put(this.arms, i, h); far = Math.max(far, c.length() + h.diameter * 2.5);
    }
    this.hi.count = nh; this.lo.count = nl; this.hi.visible = nh > 0; this.lo.visible = nl > 0;
    for (const m of [this.hi, this.lo, this.arms]) { m.instanceMatrix.needsUpdate = true; m.geometry.getAttribute('aInst').needsUpdate = true; setBounds(m, ZERO, far); }
  }
  private order: number[] = []; private dist: number[] = [];
  private put(mesh: THREE.InstancedMesh, k: number, h: { seed: number; ribs: number; delay: number; age: number }) { mesh.setMatrixAt(k, this.m); (mesh.geometry.getAttribute('aInst') as THREE.InstancedBufferAttribute).setXYZW(k, h.seed, h.ribs, h.delay, h.age); }

  dispose(): void { this.object.removeFromParent(); this.hi.dispose(); this.lo.dispose(); this.arms.dispose(); for (const d of this.disposables) d.dispose(); }
}
const ZERO = new THREE.Vector3();
