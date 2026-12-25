import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { fleshMaterial, loadTex, makeMedium, Medium, NOISE_GLSL, setBounds } from './flesh';
import { bindResolution, HAIR_GLSL } from './hair';
import { Creature, CreatureCtx, rng } from './types';

export interface FilamentOptions {
  /** single threads in the box that travels with the player */
  count?: number; seed?: number;
  /** edge length of the wrapped box in metres */
  box?: number;
  /** tangles (threads that caught each other) */
  tangles?: number;
  /** wind in m/s, object space, relative to the player's frame */
  wind?: THREE.Vector3;
  /** fine droplets drifting with the threads */
  droplets?: number;
  medium?: Medium;
}
const SEG = 44;

/** Venus: "Schwebfaeden". Hollow, hydrogen filled threads drifting in the haze. Endless swarm around the player. 2 draw calls. */
export class VenusFilament implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  readonly wind: THREE.Vector3;
  private u = { uTime: { value: 0 }, uResY: { value: 540 }, uP: { value: new THREE.Vector3() }, uDrift: { value: new THREE.Vector3() }, uBox: { value: 18 }, uAmount: { value: 1 }, uNear: { value: 0.35 } };
  /** share of threads present 0..1 (each one fades on its own), radius kept free around the eye (cabin), droplets on/off */
  get amount() { return this.u.uAmount.value; } set amount(v: number) { this.u.uAmount.value = v; } set near(m: number) { this.u.uNear.value = m; } set droplets(on: boolean) { if (this.meshes[1]) this.meshes[1].visible = on; }
  private meshes: THREE.Mesh[] = []; private disposables: { dispose(): void }[] = [];

  static async load(baseUrl: string, _gltf: GLTFLoader, opts: FilamentOptions = {}): Promise<VenusFilament> {
    return new VenusFilament(await loadTex(baseUrl + 'flesh_normal.webp'), opts);
  }

  constructor(tNormal: THREE.Texture, o: FilamentOptions) {
    this.object.name = 'venus_filament'; this.medium = o.medium ?? makeMedium(); this.wind = o.wind ?? new THREE.Vector3(0.55, 0.05, 0.2); this.u.uBox.value = o.box ?? 18;
    const r = rng(o.seed ?? 17), singles = o.count ?? 900, tangles = o.tangles ?? 10, per = 26, n = singles + tangles * per, B = this.u.uBox.value;
    const a = new Float32Array(n * 4), b = new Float32Array(n * 4), c = new Float32Array(n * 4); let i = 0;
    const put = (p: number[], len: number, rad: number, curl: number, seed: number, spread: number) => { a.set([...p, seed], i * 4); const th = r() * 6.283, z = (r() * 2 - 1) * 0.55, q = Math.sqrt(1 - z * z); b.set([q * Math.cos(th), z, q * Math.sin(th), len], i * 4); c.set([rad, curl, spread, r()], i * 4); i++; };
    for (let k = 0; k < singles; k++) { const L = 0.06 + 2.9 * r() ** 2.6; put([r() * B, r() * B, r() * B], L, (0.0020 + 0.0060 * Math.min(1, L / 2.2)) * (0.7 + 0.6 * r()), 0.25 + 0.75 * r(), r(), 0); }
    for (let t = 0; t < tangles; t++) { const p = [r() * B, r() * B, r() * B], s = r(), w = 0.16 + 0.30 * r(); for (let k = 0; k < per; k++) put(p, 0.5 + 2.2 * r(), 0.0022 + 0.0035 * r(), 1.8 + 2.6 * r(), s, w); }
    const g = new THREE.InstancedBufferGeometry(); const pos: number[] = [], idx: number[] = [];
    for (let s = 0; s <= SEG; s++) for (const x of [-1, 1]) pos.push(x, s / SEG, 0); for (let s = 0; s < SEG; s++) { const q = s * 2; idx.push(q, q + 1, q + 2, q + 1, q + 3, q + 2); }
    g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setAttribute('normal', new THREE.Float32BufferAttribute(pos.map(() => 0.577), 3)); g.setIndex(idx); g.instanceCount = n;
    g.setAttribute('aA', new THREE.InstancedBufferAttribute(a, 4)); g.setAttribute('aB', new THREE.InstancedBufferAttribute(b, 4)); g.setAttribute('aC', new THREE.InstancedBufferAttribute(c, 4));
    const mat = fleshMaterial({
      name: 'venus-thread', uniforms: { ...this.u, tNormal: { value: tNormal } }, transparent: true, depthWrite: false, side: THREE.DoubleSide, f0: 0.035, roughness: 0.28,
      vertexPars: HAIR_GLSL + /* glsl */`
        attribute vec4 aA, aB, aC; uniform float uTime, uBox, uAmount, uNear; uniform vec3 uP, uDrift; varying vec4 vT; varying float vCover, vFade; varying vec3 vNrm, vSide;
        vec3 crRot(vec3 v, vec3 k, float a){ return v * cos(a) + cross(k, v) * sin(a) + k * dot(k, v) * (1.0 - cos(a)); }
        // centre line: slow travelling bends on top of a loose helix; stays inextensible to first order
        vec3 crThread(float s){
          float L = aB.w, curl = aC.y, sd = aA.w * 40.0 + aC.w * 90.0; vec3 d = aB.xyz; vec3 e = normalize(cross(d, vec3(0.21, 0.93, 0.31))), f = cross(d, e); float x = s - 0.5, t = uTime;
          float w1 = 2.6 * curl, w2 = 5.7 * curl, w3 = 11.0 + 6.0 * curl;
          vec3 p = d * x * L * (1.0 - 0.16 * min(curl, 2.5));
          p += e * L * (0.17 * sin(x * w1 + sd + t * 0.21) + 0.055 * sin(x * w2 - t * 0.37 + sd * 1.7) + 0.013 * sin(x * w3 + t * 0.6 + sd * 2.3));
          p += f * L * (0.15 * cos(x * w1 * 1.13 + sd * 0.7 - t * 0.17) + 0.050 * cos(x * w2 * 0.91 + t * 0.31 + sd) + 0.012 * sin(x * w3 * 1.1 - t * 0.5 + sd * 3.1));
          if (aC.z > 0.0) { // tangle: smooth loops with loose ends
            float h = aC.w * 60.0, k = L * 1.9; float out_ = 1.0 + 1.6 * pow(abs(x) * 2.0, 4.0) * fract(h);
            p = aC.z * out_ * vec3(sin(x * k * 1.00 + h + t * 0.05), 0.75 * sin(x * k * 1.31 + h * 1.7), sin(x * k * 0.83 + h * 2.9 - t * 0.04)); p += 0.12 * aC.z * vec3(sin(x * k * 3.1 + h), cos(x * k * 2.7 + h), sin(x * k * 3.7)); }
          // eddies turn every thread as a whole
          return crRot(p, normalize(vec3(sin(sd), 1.3, cos(sd))), t * 0.05 * (aC.z > 0.0 ? 1.0 : 1.0 + aC.w)); }`,
      vertexMain: /* glsl */`
        float sd = aA.w * 40.0; vec3 o = aA.xyz + uDrift * (0.75 + 0.5 * aA.w) + vec3(sin(uTime * 0.23 + sd), 0.6 * sin(uTime * 0.31 + sd * 2.0), cos(uTime * 0.19 + sd * 3.0)) * 0.35;
        vec3 c0 = mod(o - uP + uBox * 0.5, uBox) - uBox * 0.5; float s = position.y; vec3 p = crThread(s), d = normalize(crThread(s + 0.01) - crThread(s - 0.01));
        float dist = length(c0); vFade = smoothstep(uBox * 0.5, uBox * 0.36, dist) * smoothstep(uNear, uNear + 0.55 + 0.25 * uNear, dist) * smoothstep(0.0, 0.12, uAmount * 1.12 - fract(aA.w * 7.31 + aC.w * 3.7));
        float taper = smoothstep(0.0, 0.04, s) * smoothstep(1.0, 0.94, s); float rad = aC.x * (0.35 + 0.65 * taper) * step(0.001, vFade); vec3 nn;
        crPos = crHair(uP + c0 + p, d, position.x, rad, vCover, nn); crNormal = nn; vNrm = normalize(normalMatrix * nn); vSide = normalize(cross(normalize((modelViewMatrix * vec4(d, 0.0)).xyz), vNrm)); vT = vec4(position.x, s * aB.w, aA.w * 13.0 + aC.w * 7.0, aC.x);`,
      fragmentPars: NOISE_GLSL + 'uniform sampler2D tNormal; varying vec4 vT; varying float vCover, vFade; varying vec3 vNrm, vSide;',
      fragmentMain: /* glsl */`
        float x = clamp(vT.x, -1.0, 1.0), z = sqrt(max(0.0, 1.0 - x * x)); normal = normalize(normalize(vNrm) * z + normalize(vSide) * x); crNV = max(z, 0.05);
        float cells = vT.y / (vT.w * 4.6) + vT.z; cells += 0.55 * sin(cells * 0.73 + vT.z) + 0.3 * sin(cells * 0.31); float ce = fract(cells), id = floor(cells), h = crH1(id + floor(vT.z)); float fw = clamp(fwidth(cells) * 1.4, 0.0, 1.0);
        float sept = mix(exp(-pow(min(ce, 1.0 - ce) / 0.07, 2.0)), 0.16, fw);                               // cross walls carry the pigment
        float grain = texture2D(tNormal, vec2(vT.y * 9.0, x * 0.10 + vT.z)).b;
        float gas = mix(1.0, 0.72, step(0.45, h) * (1.0 - fw));                                              // gas filled chambers are clear
        float wall = 0.16 / (z + 0.10) * 0.9; float pig = (0.55 + 0.9 * grain) * gas * mix(1.0, 1.3, smoothstep(0.3, 0.8, crN2(vec2(vT.y * 2.0, vT.z))));
        float tau = wall * 1.1 + sept * 0.75 * (0.4 + 0.6 * z) + pig * z * 1.15;
        vec3 col = mix(vec3(0.060, 0.030, 0.010), vec3(0.014, 0.008, 0.005), clamp(sept * 0.6 + pig * 0.55, 0.0, 1.0));
        // sulfuric acid beads
        float bc = vT.y * 38.0 + vT.z * 5.0, bh = crH1(floor(bc) + 3.0); vec2 bp = vec2((fract(bc) - 0.5) / 38.0 / vT.w, x - (bh - 0.5) * 0.7); float bead = smoothstep(0.42, 0.30, length(bp)) * step(0.82, bh) * (1.0 - smoothstep(0.12, 0.45, fwidth(bc)));
        normal = normalize(mix(normal, normalize(vNrm + vSide * (x - (bh - 0.5) * 0.7) * 2.0), bead * 0.8)); roughnessFactor = mix(0.34, 0.06, bead);
        diffuseColor.rgb = mix(col, vec3(0.30, 0.22, 0.1), bead * 0.4); diffuseColor.a = (1.0 - exp(-tau)) * vCover * vFade;
        crSpec = vCover * vFade * (0.35 + 0.65 * bead); crAmbSpec = 0.25; cr.thin = 0.6; cr.volume = 0.3; cr.through = vec3(1.0, 0.55, 0.2); cr.forward = 0.7;`,
    }, this.medium);
    const m = new THREE.Mesh(g, mat); m.renderOrder = 2; bindResolution(m, this.u.uResY); this.object.add(m); this.meshes.push(m); this.disposables.push(g, mat, tNormal);
    // droplets of the haze (visible close to the visor only)
    const nd = o.droplets ?? 900; if (nd) {
      const p = new Float32Array(nd * 3); for (let k = 0; k < nd * 3; k++) p[k] = r(); const dg = new THREE.BufferGeometry(); dg.setAttribute('position', new THREE.BufferAttribute(p, 3));
      const dm = new THREE.ShaderMaterial({ name: 'venus-droplets', transparent: true, depthWrite: false, uniforms: { ...this.u, uTint: { value: new THREE.Color(0.95, 0.80, 0.52) } },
        vertexShader: `uniform vec3 uP, uDrift; uniform float uTime, uResY; varying float a; void main(){ vec3 q = mod(position * 7.0 + uDrift * 1.4 + 0.15 * sin(uTime * vec3(0.7,0.5,0.6) + position.zxy * 40.0) - uP + 3.5, 7.0) - 3.5; vec4 v = modelViewMatrix * vec4(uP + q, 1.0); gl_Position = projectionMatrix * v; float d = max(-v.z, 0.05), s = 0.0035 * projectionMatrix[1][1] * uResY / d; gl_PointSize = clamp(s, 1.5, 14.0); a = min(1.0, s * s / 2.25) * smoothstep(3.4, 1.8, length(q)) * smoothstep(0.25, 0.6, d) * mix(1.0, 0.25, smoothstep(3.0, 14.0, s)); }`,
        fragmentShader: `uniform vec3 uTint; varying float a; void main(){ vec2 q = gl_PointCoord * 2.0 - 1.0; float r = length(q); float k = smoothstep(1.0, 0.6, r); gl_FragColor = vec4(uTint * (0.75 + 0.5 * smoothstep(0.2, 0.9, r) * -q.y), a * k * 0.5); }` });
      const pts = new THREE.Points(dg, dm); pts.renderOrder = 3; this.object.add(pts); this.meshes.push(pts as unknown as THREE.Mesh); this.disposables.push(dg, dm); bindResolution(pts, this.u.uResY);
    }
  }

  update(dt: number, ctx: CreatureCtx): void {
    this.u.uTime.value = ctx.time; this.u.uP.value.copy(ctx.playerPos); this.u.uDrift.value.addScaledVector(this.wind, dt);
    for (const m of this.meshes) setBounds(m, ctx.playerPos, this.u.uBox.value);
  }
  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
