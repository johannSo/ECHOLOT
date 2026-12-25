import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { fleshMaterial, loadTex, makeMedium, Medium, NOISE_GLSL, setBounds } from './flesh';
import { Creature, CreatureCtx, rng } from './types';

export interface MatOptions {
  /** size of the patch in metres. Default surface: XY plane, facing +Z */
  width?: number; height?: number; seed?: number;
  /** lays the patch onto a rock: u,v in 0..1 -> write point and outward normal (object space) */
  surface?: (u: number, v: number, p: THREE.Vector3, n: THREE.Vector3) => void;
  segments?: number; nodules?: number;
  /** light level (0..1) that makes the veil retreat, seconds to retreat and to grow back */
  retreat?: number; regrow?: number;
  medium?: Medium;
}
const GX = 72, GY = 54;

const FIELD = /* glsl */`
uniform sampler2D tMat, tState; uniform vec2 uSize; uniform float uSeed; const float tMean = 0.569;
// growth of the veil: > 0 alive, the front lies at 0
float crGrow(vec2 uv){
  vec2 m = (uv - uSeed) * uSize; float th = texture2D(tMat, m * 0.31 + 0.13).b, th2 = texture2D(tMat, m * 1.1).b, ve = texture2D(tMat, m * 0.62).g;
  vec2 e = abs(uv * 2.0 - 1.0); // lobed outline: the edge is pushed around by two slow noise fields, so the patch never reads as a rectangle
  vec2 lb = vec2(texture2D(tMat, m * 0.16 + vec2(0.20, 0.34)).b * 0.65 + texture2D(tMat, m * 0.45 + vec2(0.20, 0.0)).b * 0.35, texture2D(tMat, m * 0.16 + vec2(0.63, 1.071)).b * 0.65 + texture2D(tMat, m * 0.45 + vec2(0.63, 0.0)).b * 0.35);
  float border = min(1.0 - pow(pow(e.x, 3.0) + pow(e.y, 3.0), 0.3333), 1.05 - length(uv * 2.0 - 1.0 + 1.5 * (lb - tMean)));
  float g = min(border * 2.4, 1.0) * 1.15 - 0.34 - 0.62 * (1.0 - th) + 0.24 * (th2 - 0.5) + 0.14 * ve;
  float r = texture2D(tState, uv).r; return g - r * (1.12 - 0.42 * ve - 0.2 * th2); }
float crHeight(vec2 uv){
  float g = crGrow(uv), t = smoothstep(0.0, 0.30, g); vec2 m = (uv - uSeed) * uSize; vec3 a = texture2D(tMat, m * 1.25).rgb;
  float lip = exp(-pow((g - 0.045) / 0.035, 2.0));                                      // rolled seam at the front
  return step(-0.02, g) * (t * (0.0035 + 0.0135 * a.r * (0.35 + 0.65 * t) * mix(0.35, 1.0, smoothstep(0.30, 0.62, texture2D(tMat, m * 0.47 + 0.7).b)) + 0.003 * texture2D(tMat, m * 0.62).g) + lip * 0.0055); }
`;

/** Mars: "Rostschleier". Living film on shaded rock that slowly creeps away from the lamp. 2 draw calls. */
export class MarsMat implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  /** mean retreat 0..1 (for story / audio triggers) */
  exposure = 0;
  private state = new Uint8Array(GX * GY * 4); private val = new Float32Array(GX * GY); private pts: Float32Array; private nrm: Float32Array; private tState: THREE.DataTexture; private acc = 0;
  private u: Record<string, THREE.IUniform>; private disposables: { dispose(): void }[] = [];

  static async load(baseUrl: string, _gltf: GLTFLoader, opts: MatOptions = {}): Promise<MarsMat> {
    return new MarsMat(await loadTex(baseUrl + 'mars_mat.webp', { aniso: 16 }), await loadTex(baseUrl + 'flesh_normal.webp'), opts);
  }

  constructor(tMat: THREE.Texture, tNormal: THREE.Texture, private o: MatOptions) {
    this.object.name = 'mars_mat'; this.medium = o.medium ?? makeMedium(); const W = o.width ?? 3.2, H = o.height ?? 2.4, r = rng(o.seed ?? 9);
    const surf = o.surface ?? ((u: number, v: number, p: THREE.Vector3, n: THREE.Vector3) => { p.set((u - 0.5) * W, (v - 0.5) * H, 0); n.set(0, 0, 1); });
    this.tState = new THREE.DataTexture(this.state, GX, GY, THREE.RGBAFormat); this.tState.magFilter = this.tState.minFilter = THREE.LinearFilter; this.tState.needsUpdate = true;
    this.u = { tMat: { value: tMat }, tNormal: { value: tNormal }, tState: { value: this.tState }, uSize: { value: new THREE.Vector2(W, H) }, uSeed: { value: (o.seed ?? 9) * 0.137 }, uTime: { value: 0 } };
    const p = new THREE.Vector3(), n = new THREE.Vector3(); this.pts = new Float32Array(GX * GY * 3); this.nrm = new Float32Array(GX * GY * 3);
    for (let j = 0; j < GY; j++) for (let i = 0; i < GX; i++) { surf((i + 0.5) / GX, (j + 0.5) / GY, p, n); p.toArray(this.pts, (j * GX + i) * 3); n.toArray(this.nrm, (j * GX + i) * 3); }
    // --- veil ---
    const nx = o.segments ?? 190, ny = Math.round((nx * H) / W); const pos: number[] = [], nor: number[] = [], uv: number[] = [], idx: number[] = [];
    for (let j = 0; j <= ny; j++) for (let i = 0; i <= nx; i++) { surf(i / nx, j / ny, p, n); pos.push(p.x, p.y, p.z); nor.push(n.x, n.y, n.z); uv.push(i / nx, j / ny); }
    for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) { const a = j * (nx + 1) + i; idx.push(a, a + 1, a + nx + 1, a + 1, a + nx + 2, a + nx + 1); }
    const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setAttribute('normal', new THREE.Float32BufferAttribute(nor, 3)); g.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2)); g.setIndex(idx); g.computeBoundingSphere();
    const veil = fleshMaterial({
      name: 'mars-veil', uniforms: this.u, transparent: true, depthWrite: false, f0: 0.030, roughness: 0.3,
      vertexPars: FIELD + 'varying vec2 vU;', vertexMain: 'crNormal = normal; crPos = position + normal * (crHeight(uv) + 0.0015); vU = uv;',
      fragmentPars: NOISE_GLSL + FIELD + 'uniform sampler2D tNormal; uniform float uTime; varying vec2 vU;',
      fragmentMain: /* glsl */`
        float g = crGrow(vU); vec2 m = (vU - uSeed) * uSize; vec3 a = texture2D(tMat, m * 1.25).rgb, b = texture2D(tMat, m * 4.3 + 0.37).rgb; vec3 fn = texture2D(tNormal, m * 3.0).rgb;
        float h0 = crHeight(vU) + 0.0011 * b.r; vec2 e = 0.0016 / uSize;
        float hx = crHeight(vU + vec2(e.x, 0.0)) + 0.0011 * texture2D(tMat, (m + vec2(0.0016, 0.0)) * 4.3 + 0.37).r - h0, hy = crHeight(vU + vec2(0.0, e.y)) + 0.0011 * texture2D(tMat, (m + vec2(0.0, 0.0016)) * 4.3 + 0.37).r - h0;
        vec3 px = dFdx(-vViewPosition), py = dFdy(-vViewPosition); vec2 ux = dFdx(vU), uy = dFdy(vU); float det = ux.x * uy.y - ux.y * uy.x; vec3 T = normalize((px * uy.y - py * ux.y) * sign(det) + 1e-9), B = normalize((py * ux.x - px * uy.x) * sign(det) + 1e-9);
        normal = normalize(normal - clamp((T * hx + B * hy) / 0.0016, -1.1, 1.1)); normal = normalize(normal + (T * (fn.x - 0.5) + B * (fn.y - 0.5)) * 0.35); crNV = max(dot(normal, crV), 0.05);
        float t = smoothstep(0.0, 0.30, g), wr = mix(0.62, a.r, mix(0.35, 1.0, smoothstep(0.30, 0.62, texture2D(tMat, m * 0.47 + 0.7).b))), fw = min(fwidth(g), 0.12), lw = max(0.04, fw), lip = exp(-pow((g - 0.05) / lw, 2.0)) * 0.04 / lw; // front and seam never narrower than a pixel
        vec3 base = vec3(0.040, 0.016, 0.010), rust = mix(vec3(0.130, 0.032, 0.012), vec3(0.31, 0.090, 0.026), smoothstep(0.25, 0.85, wr * 0.75 + 0.35 * b.r)), young = vec3(0.50, 0.20, 0.060);
        vec3 c = mix(base, rust, smoothstep(0.10, 0.55, wr + 0.25 * a.g)); c = mix(c, vec3(0.24, 0.115, 0.045), 0.55 * smoothstep(0.5, 0.95, a.g) * t);
        c = mix(young, c, smoothstep(0.02, 0.20, g)); c = mix(c, vec3(0.62, 0.36, 0.17), lip * 0.55);
        c *= 0.72 + 0.55 * texture2D(tMat, m * 0.31 + 0.13).b; c *= mix(0.72, 1.0, smoothstep(0.15, 0.55, wr));
        // what it leaves behind: a dark, drying stain of magnetite
        vec2 eb = abs(vU * 2.0 - 1.0); float stain = smoothstep(-0.34, -0.02, g + 0.10 * (b.r - 0.5)) * smoothstep(1.0, 0.78, max(eb.x, eb.y) + 0.12 * (a.b - 0.5)); float alive = smoothstep(-max(0.012, fw), max(0.006, 0.5 * fw), g);
        diffuseColor.rgb = mix(base * 1.2, c, alive); diffuseColor.a = mix(stain * (0.35 + 0.35 * b.r), mix(0.80, 0.985, t), alive);
        // slime: smooth in the hollows, taut over the folds
        float wet = alive * (0.55 + 0.45 * smoothstep(0.75, 0.2, wr)); roughnessFactor = mix(0.75, 0.20, wet) + 0.12 * b.g;
        crSpec = max(alive, 0.5 * stain); // no highlights where there is neither veil nor stain
        cr.thin = 0.12 * alive; cr.volume = 0.15 * alive; cr.through = vec3(1.0, 0.35, 0.12); cr.wrap = 0.12;`,
    }, this.medium);
    const mesh = new THREE.Mesh(g, veil); mesh.name = 'veil'; mesh.receiveShadow = true; mesh.renderOrder = 1; this.object.add(mesh); this.disposables.push(g, veil, tMat, tNormal, this.tState);
    // --- fruiting ridges: rows of small knobs, like slime mould sporangia on a seam ---
    const nn = o.nodules ?? 640, ig = new THREE.InstancedBufferGeometry(), sp: number[] = [], si: number[] = []; const SU = 8, SV = 7;
    for (let j = 0; j <= SV; j++) for (let i = 0; i <= SU; i++) { const t = (j / SV) * 2.35, a = (i / SU) * 6.2832; sp.push(Math.sin(Math.PI - t - 0.79 + 0.0) * 0 + Math.sin(2.35 - t) * Math.cos(a), 0.62 - Math.cos(2.35 - t) * 1, Math.sin(2.35 - t) * Math.sin(a)); }
    for (let k = 0; k < sp.length; k += 3) sp[k + 1] = 1.3 - sp[k + 1]; // y: 0 at the foot .. 1.68 at the tip
    for (let j = 0; j < SV; j++) for (let i = 0; i < SU; i++) { const a = j * (SU + 1) + i; si.push(a, a + 1, a + SU + 1, a + 1, a + SU + 2, a + SU + 1); }
    ig.setAttribute('position', new THREE.Float32BufferAttribute(sp, 3)); ig.setAttribute('normal', new THREE.Float32BufferAttribute(sp.map((v, k) => (k % 3 === 1 ? v - 0.68 : v)), 3)); ig.setIndex(si);
    const A = new Float32Array(nn * 4), N = new Float32Array(nn * 4), U = new Float32Array(nn * 2); let k = 0;
    while (k < nn) { // meandering seams
      let u = 0.18 + 0.64 * r(), v = 0.18 + 0.64 * r(), dir = r() * 6.283; const len = 14 + Math.floor(r() * 34), s0 = 0.55 + 0.75 * r();
      for (let q = 0; q < len && k < nn; q++) {
        dir += (r() - 0.5) * 0.7; u += (Math.cos(dir) * 0.011) / W; v += (Math.sin(dir) * 0.011) / H; if (u < 0.06 || u > 0.94 || v < 0.06 || v > 0.94) break;
        const uu = u + ((r() - 0.5) * 0.012) / W, vv = v + ((r() - 0.5) * 0.012) / H; surf(uu, vv, p, n); const env = Math.sin((Math.PI * (q + 0.5)) / len);
        A.set([p.x, p.y, p.z, (0.0034 + 0.0062 * r() ** 2) * s0 * (0.5 + 0.7 * env)], k * 4); N.set([n.x, n.y, n.z, r()], k * 4); U.set([uu, vv], k * 2); k++;
      }
    }
    ig.setAttribute('aA', new THREE.InstancedBufferAttribute(A, 4)); ig.setAttribute('aN', new THREE.InstancedBufferAttribute(N, 4)); ig.setAttribute('aU', new THREE.InstancedBufferAttribute(U, 2)); ig.instanceCount = nn;
    const knob = fleshMaterial({
      name: 'mars-knob', uniforms: this.u, transparent: false, f0: 0.032, roughness: 0.25,
      vertexPars: FIELD + 'attribute vec4 aA, aN; attribute vec2 aU; varying vec3 vL; varying float vR;',
      vertexMain: /* glsl */`
        float g = crGrow(aU), s = aA.w * smoothstep(0.03, 0.26, g); vec3 n = aN.xyz, t = normalize(cross(n, vec3(0.31, 0.9, 0.29))), b = cross(n, t); float a = aN.w * 6.283; vec3 t2 = t * cos(a) + b * sin(a), b2 = cross(n, t2); t = t2; b = b2;
        vec3 q = position * s; q.y *= 1.3 + 1.3 * aN.w; q.xz *= 0.85; q.x += q.y * (aN.w - 0.5) * 0.7; q.xz *= 1.0 - 0.32 * smoothstep(0.7, 0.0, position.y);
        crPos = aA.xyz + t * q.x + b * q.z + n * (q.y + crHeight(aU) * 0.7 - 0.0005); crNormal = normalize(t * normal.x + b * normal.z + n * normal.y); vL = position; vR = aN.w;`,
      fragmentPars: 'varying vec3 vL; varying float vR;',
      fragmentMain: /* glsl */`
        float h = vL.y / 1.68; vec3 c = mix(vec3(0.075, 0.018, 0.009), mix(vec3(0.20, 0.050, 0.016), vec3(0.42, 0.17, 0.045), vR), smoothstep(0.35, 1.0, h)); diffuseColor.rgb = c * mix(0.35, 1.0, smoothstep(0.0, 0.5, h));
        cr.thin = 0.12; cr.volume = 0.08; cr.through = vec3(1.0, 0.45, 0.15); roughnessFactor = 0.22;`,
    }, this.medium);
    const km = new THREE.Mesh(ig, knob); km.name = 'knobs'; setBounds(km, g.boundingSphere!.center, g.boundingSphere!.radius); this.object.add(km); this.disposables.push(ig, knob);
  }

  /** Clears all light damage. */
  reset(): void { this.val.fill(0); this.acc = 1; }

  update(dt: number, ctx: CreatureCtx): void {
    this.u.uTime.value = ctx.time; this.acc += dt; if (this.acc < 0.05) return; const h = Math.min(this.acc, 0.5); this.acc = 0;
    const lp = ctx.lampPos, ld = ctx.lampDir, up = h / (this.o.retreat ?? 7), down = h / (this.o.regrow ?? 80); let sum = 0;
    for (let i = 0; i < GX * GY; i++) {
      let e = 0;
      if (ctx.lampOn) { const x = this.pts[i * 3] - lp.x, y = this.pts[i * 3 + 1] - lp.y, z = this.pts[i * 3 + 2] - lp.z, d = Math.hypot(x, y, z) + 1e-4; const c = (x * ld.x + y * ld.y + z * ld.z) / d, f = -(x * this.nrm[i * 3] + y * this.nrm[i * 3 + 1] + z * this.nrm[i * 3 + 2]) / d; e = THREE.MathUtils.smoothstep(c, 0.90, 0.985) * Math.min(1, 6 / (d * d)) * Math.min(1, Math.max(0, f) * 1.6); }
      const v = this.val[i]; this.val[i] = e > v ? Math.min(e, v + up * e) : Math.max(e, v - down); sum += this.val[i]; this.state[i * 4] = Math.round(this.val[i] * 255);
    }
    this.exposure = sum / (GX * GY); this.tState.needsUpdate = true;
  }
  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
