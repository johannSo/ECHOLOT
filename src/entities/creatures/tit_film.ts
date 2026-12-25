import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { fleshMaterial, loadTex, makeMedium, Medium, setBounds } from './flesh';
import { Creature, CreatureCtx, rng } from './types';

/** One swell component: height += amp * sin(dot(dir, xz) * 2pi / length - time * speed * 2pi / length) */
export interface Swell { dir: THREE.Vector2; length: number; amp: number; speed: number }
export interface FilmOptions {
  count?: number; seed?: number; radius?: number; minSize?: number; maxSize?: number;
  /** up to 3; pass the engine's own sea so that the rafts ride on it. Liquid level is y = 0 */
  swell?: Swell[];
  drift?: THREE.Vector2;
  medium?: Medium;
}
const NR = 40, NT = 132;

const SHAPE = /* glsl */`
attribute vec4 aA, aB; // x, z, size, heading ; seed, sail strength, curl, -
uniform float uTime; uniform vec3 uCam; uniform vec4 uSwell[3]; uniform float uSpeed[3];
float crSea(vec2 p){ float h = 0.0; for (int i = 0; i < 3; i++) { float k = 6.28318 / uSwell[i].z; h += uSwell[i].w * sin(dot(uSwell[i].xy, p) * k - uTime * uSpeed[i] * k); } return h; }
float crRim(float t, float s){ return 1.0 + 0.17 * sin(2.0 * t + s) + 0.10 * sin(3.0 * t + s * 2.3) + 0.055 * sin(5.0 * t + s * 4.1) + 0.030 * sin(9.0 * t + s * 7.7) + 0.016 * sin(17.0 * t + s * 3.3); }
float crSail(float t, float s){ t -= s * 1.7; float a = pow(0.5 + 0.5 * cos(t), 5.0), b = pow(0.5 + 0.5 * cos(t - 2.3), 8.0), c = pow(0.5 + 0.5 * cos(t + 2.0), 11.0); return 0.36 * max(a, max(b * 0.8, c * 0.65)); }
vec3 crFilm(vec2 q, out float curl){ // q: rho 0..1, theta
  float s = aB.x, t = q.y, S = crSail(t, s) * aB.y, R = 0.5 * aA.z * crRim(t, s);
  float breathe = 0.86 + 0.14 * sin(uTime * 0.09 + t * 2.0 + s * 5.0);
  float roll = 0.55 * (0.05 + 0.05 * (0.5 + 0.5 * sin(3.0 * t + s * 9.0)) + 0.03 * sin(7.0 * t + s)) * aB.z, len = mix(roll * 4.4 * breathe, 0.62 * aA.z * 0.5, S), rad = mix(roll, 0.20 * aA.z, S);
  float a = q.x * R, a0 = R - len, x = min(a, a0), y = 0.0, w = max(a - a0, 0.0) / rad; curl = w;
  if (w > 0.0) { float amax = mix(4.6, 1.62 + 0.2 * sin(uTime * 0.21 + s * 8.0), S); w = min(w, amax); float sh = 1.0 - 0.10 * w * (1.0 - S); x += rad * sh * sin(w); y += rad * (1.0 - cos(w) * sh) * 1.0; }
  // slack wrinkles near the rim, sails flutter very slowly
  float ed = smoothstep(0.45, 1.0, q.x); y += ed * 0.0038 * aA.z * (1.0 + sin(t * 23.0 + s * 6.0 + sin(t * 7.0) * 2.0)) + S * w * 0.03 * sin(uTime * 0.6 + t * 9.0 + s);
  float th = t + aA.w; vec2 p = aA.xy + vec2(cos(th), sin(th)) * x; float sea = crSea(p); return vec3(p.x, sea + y + 0.012, p.y); }
`;

/** Shared by the film and by the engine if it wants the same glints: thin film reflectance for three wavelengths. */
export const THIN_FILM_GLSL = /* glsl */`
vec3 crInterference(float nm, float cosI, float nFilm, float nBelow){
  float s2 = (1.0 - cosI * cosI) / (nFilm * nFilm), ct = sqrt(1.0 - s2); float r1 = (1.0 - nFilm) / (1.0 + nFilm), r2 = (nFilm - nBelow) / (nFilm + nBelow);
  vec3 ph = 4.0 * 3.14159 * nFilm * nm * ct / vec3(612.0, 540.0, 462.0); return vec3(r1 * r1 + r2 * r2) + 2.0 * r1 * r2 * cos(ph); }
`;

/** Titan: "Filmtreiber". Rafts of stacked azotosome membranes on liquid methane. 1 draw call. */
export class TitFilm implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  /** linear HDR colours of the sky that is mirrored in the film */
  readonly sky = { zenith: new THREE.Color(0.30, 0.17, 0.065), horizon: new THREE.Color(0.52, 0.31, 0.12) };
  readonly rafts: { x: number; z: number; size: number; heading: number; spin: number; seed: number }[] = [];
  private u: Record<string, THREE.IUniform>; private mesh: THREE.Mesh; private geo: THREE.InstancedBufferGeometry; private drift: THREE.Vector2; private radius: number; private disposables: { dispose(): void }[] = [];

  static async load(baseUrl: string, _gltf: GLTFLoader, opts: FilmOptions = {}): Promise<TitFilm> {
    const [n, d] = await Promise.all([loadTex(baseUrl + 'flesh_normal.webp', { aniso: 16 }), loadTex(baseUrl + 'flesh_detail.webp', { aniso: 16 })]); return new TitFilm(n, d, opts);
  }

  constructor(tNormal: THREE.Texture, tDetail: THREE.Texture, o: FilmOptions) {
    this.object.name = 'tit_film'; this.medium = o.medium ?? makeMedium(); this.drift = o.drift ?? new THREE.Vector2(0.035, 0.012); this.radius = o.radius ?? 26; const r = rng(o.seed ?? 6), n = o.count ?? 12;
    for (let i = 0; i < n; i++) {
      const size = THREE.MathUtils.lerp(o.minSize ?? 1.8, o.maxSize ?? 8, i === 0 ? 0.8 : r() ** 1.7); let x = 0, z = 0;
      for (let k = 0; k < 60; k++) { const a = r() * 6.283, q = Math.sqrt(r()) * this.radius * (0.35 + 0.65 * (k / 60) + 0.2); x = Math.cos(a) * q; z = Math.sin(a) * q; if (this.rafts.every((g) => Math.hypot(g.x - x, g.z - z) > (g.size + size) * 0.62)) break; }
      this.rafts.push({ x, z, size, heading: r() * 6.283, spin: (r() - 0.5) * 0.008, seed: r() * 6.283 });
    }
    const sw = [...(o.swell ?? [{ dir: new THREE.Vector2(0.9, 0.43), length: 9, amp: 0.045, speed: 1.35 }, { dir: new THREE.Vector2(0.5, 0.87), length: 4.3, amp: 0.018, speed: 0.95 }, { dir: new THREE.Vector2(-0.3, 0.95), length: 2.1, amp: 0.006, speed: 0.66 }])];
    while (sw.length < 3) sw.push({ dir: new THREE.Vector2(1, 0), length: 10, amp: 0, speed: 0 });
    this.u = { uTime: { value: 0 }, uCam: { value: new THREE.Vector3(0, 2, 0) }, uSwell: { value: sw.map((s) => new THREE.Vector4(s.dir.x, s.dir.y, s.length, s.amp)) }, uSpeed: { value: sw.map((s) => s.speed) }, tNormal: { value: tNormal }, tDetail: { value: tDetail }, uZenith: { value: this.sky.zenith }, uHorizon: { value: this.sky.horizon } };
    const g = (this.geo = new THREE.InstancedBufferGeometry()), pos: number[] = [], idx: number[] = [];
    for (let j = 0; j <= NR; j++) for (let i = 0; i <= NT; i++) { const v = j / NR; pos.push(1 - (1 - v) ** 1.7, (i / NT) * Math.PI * 2, 0); } // rows get denser towards the curled rim
    for (let j = 0; j < NR; j++) for (let i = 0; i < NT; i++) { const a = j * (NT + 1) + i; idx.push(a, a + 1, a + NT + 1, a + 1, a + NT + 2, a + NT + 1); }
    g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setAttribute('normal', new THREE.Float32BufferAttribute(pos.map((_, i) => (i % 3 === 1 ? 1 : 0)), 3)); g.setIndex(idx); g.instanceCount = n;
    g.setAttribute('aA', new THREE.InstancedBufferAttribute(new Float32Array(n * 4), 4)); g.setAttribute('aB', new THREE.InstancedBufferAttribute(new Float32Array(this.rafts.flatMap((q) => [q.seed, 0.55 + 0.45 * r(), 0.7 + 0.8 * r(), 0])), 4));
    const mat = fleshMaterial({
      name: 'titan-film', uniforms: this.u, transparent: true, depthWrite: true, side: THREE.DoubleSide, f0: 0.03, roughness: 0.12,
      vertexPars: SHAPE + 'varying vec4 vQ; varying vec3 vO; varying vec2 vL;',
      vertexMain: /* glsl */`
        float c, c2; vec2 q = position.xy; vec3 p = crFilm(q, c); float e = 0.012; float er = q.x > 0.985 ? -e : e;
        vec3 dr = (crFilm(q + vec2(er, 0.0), c2) - p) * sign(er), dt = crFilm(q + vec2(0.0, e), c2) - p; crNormal = q.x < 0.02 ? vec3(0.0, 1.0, 0.0) : normalize(cross(dt, dr)); crPos = uCam + (p - uCam) * 0.985; // a hair closer to the eye: a film never dips below the liquid
        vQ = vec4(q, c, aB.x); vO = p; vL = vec2(cos(q.y), sin(q.y)) * q.x * 0.5 * aA.z * crRim(q.y, aB.x);`,
      fragmentPars: THIN_FILM_GLSL + /* glsl */`uniform sampler2D tNormal, tDetail; uniform float uTime; uniform vec3 uZenith, uHorizon; varying vec4 vQ; varying vec3 vO; varying vec2 vL;
        vec3 crSkyT(vec3 d){ float y = abs(d.y); return mix(uHorizon, uZenith, 1.0 - exp(-3.2 * y)); }`,
      fragmentMain: /* glsl */`
        vec2 w = vL * 0.04 + vQ.w; vec3 a = texture2D(tNormal, w + 0.0011 * uTime).rgb, b = texture2D(tNormal, w * 1.8 - 0.0017 * uTime + a.b * 0.10).rgb; vec3 f = texture2D(tNormal, vL * 1.4).rgb; float fib = texture2D(tDetail, vL * vec2(0.6, 0.6) + 0.2).b;
        float curl = smoothstep(0.0, 1.0, vQ.z);
        vec3 wn = vec3(b.x - 0.5, 0.0, b.y - 0.5) * 0.10 + vec3(f.x - 0.5, 0.0, f.y - 0.5) * 0.12; normal = normalize(normal + (viewMatrix * vec4(wn, 0.0)).xyz); crNV = max(abs(dot(normal, crV)), 0.03);
        // stacked membranes: thick in the middle, thinning to the rim, flowing in slow sheets
        float nm = 115.0 + 60.0 * a.b + 35.0 * b.b + 25.0 * (1.0 - vQ.x) + 15.0 * curl;
        vec3 R = crInterference(nm, crNV, 1.43, mix(1.28, 1.0, step(0.05, vQ.z)));
        // three to five membrane stacks reflect together; steps between them show as faint contour lines
        R = mix(vec3(dot(R, vec3(0.333))), R, mix(0.60, 0.95, smoothstep(0.30, 0.02, length(fwidth(vL))))); // unresolved thickness steps wash the colours out
        float layers = 2.8 + 2.6 * a.b + 1.2 * curl; R = 1.0 - pow(1.0 - clamp(R, 0.0, 0.9), vec3(layers)); R = mix(R, vec3(1.0), pow(1.0 - crNV, 5.0) * 0.6);
        vec3 rd = (vec4(reflect(-crV, normal), 0.0) * viewMatrix).xyz; vec3 refl = crSkyT(rd) * R;
        float tau = (0.055 + 0.16 * fib * fib + 0.07 * a.b) / (0.35 + crNV) * (1.0 + 0.9 * curl) + 0.28 * smoothstep(0.985, 1.0, vQ.x);
        diffuseColor.rgb = mix(vec3(0.20, 0.135, 0.075), vec3(0.34, 0.24, 0.14), fib); float body = 1.0 - exp(-tau); float Ra = dot(R, vec3(0.3, 0.5, 0.2)); diffuseColor.a = 1.0 - (1.0 - body) * (1.0 - Ra);
        diffuseColor.rgb *= body / max(diffuseColor.a, 1e-3); totalEmissiveRadiance += refl; cr.thin = 0.4; cr.volume = 0.5; cr.through = vec3(1.0, 0.86, 0.62); roughnessFactor = 0.14; crAmbSpec = 0.0; crSpec = 0.8;`,
    }, this.medium);
    this.mesh = new THREE.Mesh(g, mat); this.mesh.name = 'rafts'; this.mesh.renderOrder = 2; this.mesh.onBeforeRender = (_r, _s, cam) => { this.mesh.worldToLocal((this.u.uCam.value as THREE.Vector3).setFromMatrixPosition(cam.matrixWorld)); }; this.object.add(this.mesh); this.disposables.push(g, mat, tNormal, tDetail);
  }

  /** Amplitude (m) of one swell component at run time, e.g. to let the rafts ripple with the beat */
  setAmp(i: number, amp: number): void { this.u.uSwell.value[i].w = amp; }

  update(dt: number, ctx: CreatureCtx): void {
    this.u.uTime.value = ctx.time; const a = this.geo.getAttribute('aA') as THREE.InstancedBufferAttribute; let far = 1;
    this.rafts.forEach((q, i) => {
      q.x += this.drift.x * dt; q.z += this.drift.y * dt; q.heading += q.spin * dt; const d = Math.hypot(q.x, q.z), m = this.radius * 1.3; if (d > m) { q.x *= -0.98 * (m / d); q.z *= -0.98 * (m / d); }
      a.setXYZW(i, q.x, q.z, q.size, q.heading); far = Math.max(far, d + q.size);
    });
    a.needsUpdate = true; setBounds(this.mesh, this.object.position.clone().set(0, 0, 0), far);
  }
  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
