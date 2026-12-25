import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { fleshMaterial, loadTex, makeMedium, Medium, NOISE_GLSL, setBounds } from './flesh';
import { bindResolution, HAIR_GLSL } from './hair';
import { BEAT_PERIOD, pulseGLSL } from './rhythm';
import { Creature, CreatureCtx, rng } from './types';

export interface ChoirOptions {
  /** individual rosettes and radius of the field they fill (m) */
  count?: number; radius?: number; seed?: number;
  /** beyond `radius` the field continues as a shader glow up to here */
  horizon?: number;
  /** depth of the rosettes below the ice surface (y = 0) */
  minDepth?: number; maxDepth?: number;
  /** draws a window of clear ice over the engine's terrain */
  iceSheet?: boolean;
  /** draw everything projected onto y = surface, so that it is not hidden by opaque terrain (parallax stays exact) */
  surface?: number;
  /** explicit rosettes [x, z, size, depth m, brightness 0..1]; replaces the even scatter (composition by the scene) */
  spots?: number[][];
  /** speed of the wave of light, m/s */
  waveSpeed?: number;
  /** overall brightness of the light (HDR, linear) */
  intensity?: number;
  medium?: Medium;
}
const NEAR = 48, FADE0 = 6, FADE1 = 9, VAR = 4, VOICES = 5;
interface Fil { pts: number[][]; r: number; t0: number }

function rosette(seed: number): Fil[] {
  const r = rng(seed), out: Fil[] = [], n = 44 + Math.floor(r() * 18);
  const grow = (x: number, y: number, z: number, a: number, len: number, rad: number, t0: number, depth: number) => {
    const N = depth ? 5 : 9, pts = [[x, y, z]]; let k = (r() - 0.5) * 1.2; const step = len / N, up = (r() - 0.4) * 0.16; const kids: number[] = depth < 2 ? (depth ? [2 + Math.floor(r() * 2)] : [3, 5 + Math.floor(r() * 2), 7]) : [];
    for (let i = 1; i <= N; i++) {
      k += (r() - 0.5) * 1.6; a += k * step * 1.5; x += Math.cos(a) * step; z += Math.sin(a) * step; y += step * (up * (1 - (1.6 * i) / N) + (r() - 0.5) * 0.05); pts.push([x, y, z]);
      if (kids.includes(i) && r() < 0.8) grow(x, y, z, a + (r() < 0.5 ? -1 : 1) * (0.28 + 0.4 * r()), len * (0.30 + 0.26 * r()), rad * 0.6, t0 + (len * i) / N, depth + 1);
    }
    out.push({ pts, r: rad, t0 });
  };
  for (let i = 0; i < n; i++) { const a = ((i + (r() - 0.5) * 0.9) / n) * 6.2832; grow(0, 0, 0, a, 0.24 + 0.24 * r() ** 0.7, 0.0030 * (0.7 + 0.6 * r()), 0, 0); }
  return out;
}

const COMMON = pulseGLSL(VOICES) + NOISE_GLSL + /* glsl */`
uniform float uFrostT, uBeat, uSpeed, uGlow, uSurface, uAnswer, uInt, uLampOn, uBody, uLampK; uniform vec3 uFront; /* single front: radius, width, strength */ uniform vec2 uOrigin; uniform vec3 uClear, uLampP, uLampD;
// light runs outwards from the listener
float crWave(vec2 xz, float extra){ float d = length(xz - uOrigin) / uSpeed + extra; float w = crPulse(uBeat - d / ${BEAT_PERIOD.toFixed(3)} + 40.0); float q = (d - extra) * uSpeed - uFront.x, f = q > 0.0 ? exp(-q * q / (uFront.y * uFront.y)) : 0.72 * exp(q / (uFront.y * 1.6)) + 0.28 * exp(q / (uFront.y * 9.0)); return w * w * mix(1.0, exp(-d * 0.12), 0.6 - 0.25 * uAnswer) + uFront.z * f; }
float crFrost(vec2 p){ float n = crFbm(p * 0.045 + 3.0) + 0.35 * (crFbm(p * 0.55) - 0.5); n -= 0.5 * (1.0 - smoothstep(uClear.z * 0.7, uClear.z * 1.6 + 0.01, length(p - uClear.xy))) * step(0.01, uClear.z); return smoothstep(uFrostT, uFrostT + 0.13, n); }
#ifndef CR_CAM
uniform vec3 uCam;
#endif
vec3 crOnIce(vec3 p){ if (uCam.y > uSurface + 0.05 && p.y < uSurface) { float k = (uCam.y - uSurface) / (uCam.y - p.y); return uCam + (p - uCam) * k * 0.984; } return p; } // 1.6 % closer to the eye: wins against terrain
vec3 crTone(float t){ return mix(vec3(1.00, 0.74, 0.46), vec3(0.26, 0.70, 0.80), smoothstep(0.0, 0.62, t)); }
`;

export { COMMON as CHOIR_GLSL };
/** Triton: "Lichtchor". Fields of luminous rosettes under clear ice, a wave of light from the player to the horizon. 3 draw calls. */
export class TriChoir implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  private u: Record<string, THREE.IUniform>; private near: { x: number; z: number; y: number; s: number; rot: number; v: number; d: number; id: number }[] = []; private nearMeshes: THREE.Mesh[] = []; private far: THREE.Mesh; private disposables: { dispose(): void }[] = []; private horizon: number;

  static async load(baseUrl: string, _gltf: GLTFLoader, opts: ChoirOptions = {}): Promise<TriChoir> { return new TriChoir(await loadTex(baseUrl + 'flesh_normal.webp', { aniso: 16 }), opts); }

  constructor(tNormal: THREE.Texture, o: ChoirOptions) {
    this.object.name = 'tri_choir'; this.medium = o.medium ?? makeMedium(); const r = rng(o.seed ?? 77), R = o.radius ?? 110, n = o.count ?? 6500, H = (this.horizon = o.horizon ?? 1600), d0 = o.minDepth ?? 0.7, d1 = o.maxDepth ?? 3.2;
    const variants = Array.from({ length: VAR }, (_, i) => rosette((o.seed ?? 77) * 13 + i)); const S = 512, cv = document.createElement('canvas'); cv.width = S * VAR; cv.height = S; const c = cv.getContext('2d')!; c.fillStyle = '#000'; c.fillRect(0, 0, cv.width, S); c.globalCompositeOperation = 'lighten'; c.lineCap = 'round';
    // impostor atlas drawn from the same filaments. R core, G arc length from the centre, B soft tissue
    variants.forEach((fs, v) => { c.save(); c.beginPath(); c.rect(v * S, 0, S, S); c.clip(); for (const pass of [0, 1]) for (const f of fs) { const L = f.pts.length - 1; for (let i = 0; i < L; i++) { const t = f.t0 + (0.05 * i), g = Math.round(Math.min(1, (f.t0 + (i / L) * 0.3) / 0.62) * 255); void t; const w = f.r * (1 - (0.65 * i) / L) * S; c.lineWidth = pass ? Math.max(1.1, w * 1.1) : Math.max(5, w * 5); c.strokeStyle = pass ? `rgb(${Math.round(255 * Math.min(1, 0.45 + w * 0.5))},${g},90)` : `rgb(0,${g},${34 - pass})`; c.beginPath(); c.moveTo((v + 0.5 + f.pts[i][0]) * S, (0.5 + f.pts[i][2]) * S); c.lineTo((v + 0.5 + f.pts[i + 1][0]) * S, (0.5 + f.pts[i + 1][2]) * S); c.stroke(); } } c.restore(); });
    const tRos = new THREE.CanvasTexture(cv); tRos.colorSpace = THREE.NoColorSpace; tRos.anisotropy = 16; tRos.flipY = false;
    this.u = { tRos: { value: tRos }, tNormal: { value: tNormal }, uTime: { value: 0 }, uBeat: { value: 0 }, uSpeed: { value: o.waveSpeed ?? 45 }, uInt: { value: o.intensity ?? 1 }, uLampP: { value: new THREE.Vector3() }, uLampD: { value: new THREE.Vector3(0, -1, 0) }, uLampOn: { value: 0 }, uGlow: { value: 0.5 }, uAnswer: { value: 0 }, uSurface: { value: o.surface ?? 0.012 }, uOrigin: { value: new THREE.Vector2() }, uP: { value: new THREE.Vector3() }, uCam: { value: new THREE.Vector3(0, 1.7, 0) }, uResY: { value: 540 }, uRad: { value: new THREE.Vector2(R, H) }, uBody: { value: 1 }, uLampK: { value: 1 }, uFront: { value: new THREE.Vector3(-1e4, 10, 0) }, uFrostT: { value: 0.56 }, /** kein Reif in diesem Kreis: x, z, Halbmesser */ uClear: { value: new THREE.Vector3(0, 0, 0) } };
    // --- field ---
    const A = new Float32Array(n * 4), B = new Float32Array(n * 4); let k = 0; const cell = Math.sqrt((Math.PI * R * R) / (n * 1.35)), G = Math.ceil(R / cell); const spots: number[][] = [];
    if (!o.spots)
    for (let j = -G; j <= G; j++) for (let i = -G; i <= G; i++) { const x = (i + (r() - 0.5) * 0.95) * cell, z = (j + (r() - 0.5) * 0.95) * cell, q = Math.hypot(x, z); if (q > R) continue; const dens = 0.5 + 0.28 * Math.sin(x * 0.11 + 1) * Math.cos(z * 0.09) + 0.22 * Math.sin(x * 0.043 - z * 0.061 + 2); if (r() < 0.30 + 0.8 * dens) spots.push([x, z, dens]); }
    if (o.spots) for (const [x, z, s, dep, br] of o.spots) { if (k >= n) break; const rot = r() * 6.283, v = Math.floor(r() * VAR), id = Math.min(0.999, Math.max(0, br)); A.set([x, -dep, z, s], k * 4); B.set([rot, v, id, 0], k * 4); this.near.push({ x, y: -dep, z, s, rot, v, d: 0, id }); k++; }
    for (const [x, z, dens] of spots) { if (k >= n) break; const s = (1.0 + 4.6 * r() ** 2.1) * (0.6 + 0.7 * dens), y = -THREE.MathUtils.lerp(d0, d1, 0.65 * r() + 0.35 * (1 - dens)) * 0.76, rot = r() * 6.283, v = Math.floor(r() * VAR); A.set([x, y, z, s], k * 4); B.set([rot, v, r(), 0], k * 4); this.near.push({ x, y, z, s, rot, v, d: 0, id: B[k * 4 + 2] }); k++; }
    const attrs = (g: THREE.InstancedBufferGeometry, a: Float32Array, b: Float32Array) => { g.setAttribute('aA', new THREE.InstancedBufferAttribute(a, 4)); g.setAttribute('aB', new THREE.InstancedBufferAttribute(b, 4)); };
    const bind = (m: THREE.Mesh) => { bindResolution(m, this.u.uResY); const f = m.onBeforeRender; m.onBeforeRender = (...a) => { f.apply(m, a); const cam = a[2] as THREE.Camera; m.worldToLocal((this.u.uCam.value as THREE.Vector3).setFromMatrixPosition(cam.matrixWorld)); }; };
    const add = (g: THREE.BufferGeometry, m: THREE.Material, order: number, name: string) => { const x = new THREE.Mesh(g, m); x.name = name; x.renderOrder = order; setBounds(x, new THREE.Vector3(), H); bind(x); this.object.add(x); this.disposables.push(g, m); return x; };
    // --- impostors ---
    const q = new THREE.InstancedBufferGeometry(); q.setAttribute('position', new THREE.Float32BufferAttribute([-0.5, 0, -0.5, 0.5, 0, -0.5, -0.5, 0, 0.5, 0.5, 0, 0.5], 3)); q.setIndex([0, 2, 1, 1, 2, 3]); attrs(q, A.subarray(0, k * 4), B.subarray(0, k * 4)); q.instanceCount = k;
    const GLOWMAT = { transparent: true, depthWrite: false, blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor } as const;
    const FADEICE = 'float ice = exp(-max(0.0, -vW.y) * 0.32) * (1.0 - 0.93 * crFrost(vS)) ;';
    this.far = add(q, new THREE.ShaderMaterial({ name: 'choir-far', ...GLOWMAT, uniforms: this.u,
      vertexShader: COMMON + `attribute vec4 aA, aB; uniform vec3 uP; varying vec2 vU, vS, vC; varying vec3 vW; varying vec3 vI; void main(){ float ca = cos(aB.x), sa = sin(aB.x); vec3 p = vec3(aA.x, aA.y, aA.z) + aA.w * vec3(ca * position.x - sa * position.z, 0.0, sa * position.x + ca * position.z); float d = length(aA.xz - uP.xz); vI = vec3(smoothstep(${FADE0}.0, ${FADE1}.0, d) * smoothstep(${R.toFixed(1)}, ${(R * 0.72).toFixed(1)}, length(aA.xz)), aB.z, aA.w); vC = aA.xz; vU = vec2((position.x + 0.5 + aB.y) / ${VAR}.0, position.z + 0.5); vW = p; vec3 s = crOnIce(p); vS = s.xz; gl_Position = vI.x <= 0.0 ? vec4(2.0, 2.0, 2.0, 1.0) : projectionMatrix * modelViewMatrix * vec4(s, 1.0); }`,
      fragmentShader: COMMON + `uniform sampler2D tRos; varying vec2 vU, vS, vC; varying vec3 vW, vI; void main(){ vec3 t = texture2D(tRos, vU).rgb; ${FADEICE} float w = crWave(vC, 0.10 * vI.y + t.g * vI.z * 0.10); vec2 rq = (vW.xz - vC) / vI.z; float fall = exp(-dot(rq, rq) * 14.0), far = length(vW - uCam), px = fwidth(rq.x) + fwidth(rq.y); float core = t.r * mix(1.0, fall * 0.8, smoothstep(0.02, 0.10, px)), soft = t.b * fall * smoothstep(0.30, 0.04, px); float hub = exp(-dot(vW.xz - vC, vW.xz - vC) / (vI.z * vI.z * 0.004)); float g = (core * (0.55 + 0.55 * t.g) + soft * 0.75 + hub * 0.9) * (0.012 + w) * uGlow * (0.7 + 0.6 * vI.y); vec3 col = crTone(t.g) * g * uInt * 0.95 + vec3(0.0016, 0.0020, 0.0022) * uBody * core; float a = core * 0.25; gl_FragColor = vec4(col * ice * vI.x, a * ice * vI.x); }` }), 3, 'choir_far');
    // --- near rosettes: real filaments ---
    const nb = Math.min(NEAR, k);
    for (let v = 0; v < VAR; v++) {
      const pos: number[] = [], tan: number[] = [], at: number[] = [], idx: number[] = []; let base = 0;
      for (const f of variants[v]) { const L = f.pts.length - 1; for (let i = 0; i <= L; i++) { const a = f.pts[Math.max(0, i - 1)], b = f.pts[Math.min(L, i + 1)]; for (const s of [-1, 1]) { pos.push(...f.pts[i]); tan.push(b[0] - a[0], b[1] - a[1], b[2] - a[2]); at.push(s, f.r * (1 - 0.65 * (i / L)), Math.min(1, (f.t0 + (i / L) * 0.3) / 0.62), i / L); } } for (let i = 0; i < L; i++) { const m = base + i * 2; idx.push(m, m + 1, m + 2, m + 1, m + 3, m + 2); } base += (L + 1) * 2; }
      const g = new THREE.InstancedBufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setAttribute('tangent3', new THREE.Float32BufferAttribute(tan, 3)); g.setAttribute('aT', new THREE.Float32BufferAttribute(at, 4)); g.setIndex(idx); attrs(g, new Float32Array(nb * 4), new Float32Array(nb * 4)); g.instanceCount = 0;
      const m = new THREE.ShaderMaterial({ name: 'choir-near', ...GLOWMAT, side: THREE.DoubleSide, uniforms: this.u,
        vertexShader: COMMON + HAIR_GLSL + `attribute vec4 aA, aB, aT; attribute vec3 tangent3; uniform vec3 uP; uniform float uTime; varying vec4 vT; varying vec2 vS, vC; varying vec3 vW, vI; varying float vCover; void main(){ float ca = cos(aB.x), sa = sin(aB.x); mat3 M = mat3(ca, 0.0, sa, 0.0, 1.0, 0.0, -sa, 0.0, ca); vec3 l = position; l.y += 0.010 * sin(uTime * 0.11 + aB.z * 30.0 + l.x * 9.0) * aT.z; vec3 p = aA.xyz + M * l * aA.w; vec3 nn; float cv; vec3 h = crHair(p, M * tangent3, aT.x, aT.y * (0.24 * aA.w + 0.6), cv, nn); float d = length(aA.xz - uP.xz); vI = vec3(1.0 - smoothstep(${FADE0}.0, ${FADE1}.0, d), aB.z, aA.w); vC = aA.xz; vT = vec4(aT.x, aT.z, aT.w, aT.y); vCover = cv; vW = p; vec3 s = crOnIce(h); vS = s.xz; gl_Position = projectionMatrix * modelViewMatrix * vec4(s, 1.0); }`,
        fragmentShader: COMMON + `varying vec4 vT; varying vec2 vS, vC; varying vec3 vW, vI; varying float vCover; void main(){ ${FADEICE} float z = sqrt(max(0.0, 1.0 - vT.x * vT.x)); float w = crWave(vC, 0.10 * vI.y + vT.y * vI.z * 0.10); float bead = pow(0.5 + 0.5 * sin(vT.z * 38.0 + vI.y * 9.0), 6.0); float hub = exp(-dot(vW.xz - vC, vW.xz - vC) / (vI.z * vI.z * 0.006)); float g = (0.50 + 0.65 * vT.y + 1.6 * hub) * (1.0 - 0.75 * smoothstep(0.55, 1.0, vT.z)) * (0.55 + 0.45 * z + 0.6 * bead) * (0.012 + w) * uGlow * (0.7 + 0.6 * vI.y); float body = 0.5 + 0.5 * (1.0 - z); vec3 col = crTone(vT.y) * g * uInt * 0.62 + vec3(0.0016, 0.0020, 0.0022) * uBody * body; vec3 lv = vW - uLampP; float ld = dot(lv, lv) + 0.3; col += vec3(0.50, 0.42, 0.36) * body * uLampOn * uLampK * smoothstep(0.80, 0.95, dot(lv, uLampD) / sqrt(ld)) / ld; float k = vCover * ice * vI.x; gl_FragColor = vec4(col * k, (0.22 + 0.25 * body) * k); }` });
      const x = add(g, m, 4, 'choir_near' + v); x.visible = false; this.nearMeshes.push(x);
    }
    this.disposables.push(tRos, tNormal);
    // --- window of clear ice, carries the far glow ---
    if (o.iceSheet !== false) {
      const g = new THREE.RingGeometry(0.01, H, 72, 40, 0, Math.PI * 2); g.rotateX(-Math.PI / 2); const p = g.attributes.position; for (let i = 0; i < p.count; i++) { const x = p.getX(i), z = p.getZ(i), q = Math.hypot(x, z) / H, f = q ** 1.6; p.setX(i, x * f); p.setZ(i, z * f); }
      add(g, fleshMaterial({
        name: 'choir-ice', uniforms: this.u, transparent: true, depthWrite: false, f0: 0.018, roughness: 0.16,
        vertexPars: 'uniform float uSurface; uniform vec3 uCam; varying vec3 vO;', vertexMain: 'vec3 q = vec3(position.x, uSurface * 0.6, position.z); vO = q; crPos = uCam + (q - uCam) * (uCam.y > uSurface ? 0.986 : 1.0); crNormal = vec3(0.0, 1.0, 0.0); ',
        fragmentPars: COMMON + /* glsl */`uniform sampler2D tNormal; uniform vec2 uRad; varying vec3 vO;
          vec2 crH22(vec2 p){ return vec2(crH2(p), crH2(p + 41.7)); }
          // fracture polygons: distance to voronoi borders, some borders healed
          float crCrack(vec2 p, float w){ p += 0.35 * vec2(crN2(p * 1.3), crN2(p * 1.3 + 9.0)) + 0.05 * vec2(crN2(p * 7.0), crN2(p * 7.0 + 5.0)); vec2 n = floor(p), f = p - n, mr, mg; float md = 8.0;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) { vec2 g = vec2(i, j), r = g + crH22(n + g) - f; float d = dot(r, r); if (d < md) { md = d; mr = r; mg = g; } }
            float e = 8.0, id = 0.0; for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) { vec2 g = mg + vec2(i, j), r = g + crH22(n + g) - f; if (dot(mr - r, mr - r) > 1e-5) { float d = dot(0.5 * (mr + r), normalize(r - mr)); if (d < e) { e = d; id = crH2(min(n + g, n + mg) + 3.0 * abs(g - mg)); } } }
            float fw = max(length(dFdx(p)), length(dFdy(p))) + 1e-4; w *= 0.4 + 1.2 * id; return step(0.38, id) * smoothstep(w + fw, w * 0.3, e) * min(1.0, 2.0 * w / fw); }`,
        fragmentMain: /* glsl */`
          vec2 xz = vO.xz; float d = length(xz), dc = length(vO - uCam); vec3 I = normalize(vO - uCam); vec2 par = I.xz / max(0.25, -I.y); par *= min(1.0, 3.0 / max(length(par), 1e-3));
          vec3 a = texture2D(tNormal, xz * 0.21).rgb, b = texture2D(tNormal, xz * 0.031 + 0.4).rgb; vec3 wn = vec3(a.x - 0.5, 0.0, a.y - 0.5) * 0.10 * exp(-dc * 0.03) + vec3(b.x - 0.5, 0.0, b.y - 0.5) * 0.10; normal = normalize(normal + (viewMatrix * vec4(wn, 0.0)).xyz); crNV = max(dot(normal, crV), 0.02);
          float fr = crFrost(xz), lod = exp(-dc * 0.02);
          float c1 = crCrack(xz * 0.21, 0.0030), c2 = crCrack((xz + par * 0.35) * 0.13 + 11.0, 0.006 + 0.03 * crN2(xz * 0.8)), c3 = 0.0; // surface, 0.35 m, 1.1 m
          float veil = crFbm((xz + par * 0.5) * 0.5) ; vec2 bp = (xz + par * 0.25) * 9.0, bi = floor(bp); float bh = crH2(bi); float bub = step(0.93, bh) * smoothstep(0.22 * fract(bh * 91.0) + 0.05, 0.0, length(fract(bp) - 0.5)) * exp(-dc * 0.15);
          vec3 clear_ = mix(vec3(0.006, 0.012, 0.016), vec3(0.030, 0.050, 0.058), smoothstep(0.35, 0.8, veil)); vec3 c = clear_ + vec3(0.62, 0.70, 0.72) * (0.75 * c1 + 0.55 * c2 * lod + 0.20 * c3 * lod + 0.4 * bub); c = mix(c, vec3(0.74, 0.66, 0.60) * (0.75 + 0.4 * a.b), fr);
          diffuseColor.rgb = c; roughnessFactor = mix(0.13 + 0.15 * a.b, 0.85, fr); cr.volume = 0.2; cr.thin = 0.0;
          float edge = smoothstep(uRad.y, uRad.y * 0.7, d); diffuseColor.a = edge;
          // beyond the single rosettes: cells of the same size, seen edge-on as a shimmer
          float hz = 1.0; float farF = smoothstep(uRad.x * 0.66, uRad.x * 0.95, d) * edge; if (farF > 0.0) { vec2 q = xz / 3.1 + 0.7 * vec2(crN2(xz * 0.23), crN2(xz * 0.23 + 7.0)); float cn = crH2(floor(q)), sm = clamp(length(vec2(dFdx(q.x), dFdy(q.x))) + length(vec2(dFdx(q.y), dFdy(q.y))), 0.0, 1.0); vec2 jo = 0.5 + 0.3 * vec2(crH2(floor(q) + 5.0) - 0.5, crH2(floor(q) + 9.0) - 0.5); float cel = mix(exp(-7.0 * dot(fract(q) - jo, fract(q) - jo)) * smoothstep(0.35, 1.0, cn) * 3.0, 0.62, smoothstep(0.12, 0.6, sm)); cel *= 0.55 + 0.9 * crN2(xz * vec2(0.05, 0.05) + 3.0); float big = 0.55 + 0.9 * smoothstep(0.3, 0.7, crFbm(xz * 0.013)); float w = crWave(xz, 0.1 * cn * (1.0 - sm)); totalEmissiveRadiance += crTone(0.7) * 0.030 * uInt * cel * big * (0.018 + w) * uGlow * farF * (1.0 - 0.9 * fr); }`,
      }, this.medium), 2, 'choir_ice');
    }
  }

  /** shared uniforms, for an ice surface drawn by the scene (use with CHOIR_GLSL) */
  get uniforms(): Record<string, THREE.IUniform> { return this.u; }
  /** brightness: light of the choir, unlit tissue, reflection of the lamp (scene units) */
  light(intensity: number, body: number, lamp: number) { this.u.uInt.value = intensity; this.u.uBody.value = body; this.u.uLampK.value = lamp; }
  /** one-off front of light at `radius` m from the listener; strength 0 = off */
  setFront(radius: number, width: number, strength: number) { this.u.uFront.value.set(radius, width, strength); }
  update(dt: number, ctx: CreatureCtx): void {
    const u = this.u; u.uTime.value = ctx.time; u.uBeat.value = ctx.beatPhase; u.uP.value.copy(ctx.playerPos); u.uLampP.value.copy(ctx.lampPos); u.uLampD.value.copy(ctx.lampDir); u.uLampOn.value = ctx.lampOn ? 1 : 0; u.uOrigin.value.set(ctx.playerPos.x, ctx.playerPos.z);
    const g = ctx.mood === 'silent' ? 0.035 : ctx.mood === 'answer' ? 1.5 : 0.8, e = 1 - Math.exp(-dt * 0.7); u.uGlow.value += (g - u.uGlow.value) * e; u.uAnswer.value += ((ctx.mood === 'answer' ? 1 : 0) - u.uAnswer.value) * e;
    for (const n of this.near) n.d = Math.hypot(n.x - ctx.playerPos.x, n.z - ctx.playerPos.z); const sel = this.near.filter((n) => n.d < FADE1).sort((a, b) => a.d - b.d).slice(0, NEAR);
    this.nearMeshes.forEach((m, v) => { const geo = m.geometry as THREE.InstancedBufferGeometry, a = geo.getAttribute('aA') as THREE.InstancedBufferAttribute, b = geo.getAttribute('aB') as THREE.InstancedBufferAttribute; let k = 0; for (const n of sel) if (n.v === v) { a.setXYZW(k, n.x, n.y, n.z, n.s); b.setXYZW(k++, n.rot, n.v, n.id, 0); } geo.instanceCount = k; m.visible = k > 0; a.needsUpdate = b.needsUpdate = true; });
  }
  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
