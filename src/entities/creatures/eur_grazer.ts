import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { fleshMaterial, loadTex, makeMedium, Medium, setBounds } from './flesh';
import { loadGeometries } from './gltfgeo';
import { pulseGLSL } from './rhythm';
import { Creature, CreatureCtx, rng } from './types';

export interface GrazerOptions {
  count?: number; seed?: number; radius?: number;
  /** height of the ice underside in object space (default 0 everywhere) */
  ceiling?: (x: number, z: number) => number;
  /** body length range in metres */
  minSize?: number; maxSize?: number;
  medium?: Medium;
}
const NEAR = 2, NEAR_DIST = 4;

const VERT = /* glsl */`
attribute vec4 _arig; attribute vec4 aG; // gait phase (cycles), seed, activity 0..1, curl
uniform float uTime, uBeat;
varying vec4 vRig; varying vec3 vP; varying float vSeed;
vec3 crWalk(vec3 p, float id, float w, float kind, float seed){
  if (kind == 1.0 && id >= 0.0) {
    float seg = floor(id * 0.5), side = mod(id, 2.0);
    float ph = fract(aG.x - seg * 0.145 + side * 0.5);           // wave runs from the last pair forward
    float swing = smoothstep(0.0, 0.10, ph) * (1.0 - smoothstep(0.24, 0.34, ph));
    float x = ph < 0.30 ? mix(-0.5, 0.5, smoothstep(0.02, 0.30, ph)) : mix(0.5, -0.5, (ph - 0.30) / 0.70);
    float k = w * w; p.z += x * 0.085 * k * aG.z; p.y -= swing * 0.045 * k * aG.z;
  } else if (kind == 2.0) {
    float k = w * w; p.x += k * 0.05 * sin(uTime * 0.5 + seed * 20.0 + p.z * 9.0); p.z += k * 0.05 * sin(uTime * 0.37 + seed * 31.0 + p.x * 20.0) - k * 0.05 * aG.z;
  } else if (kind == 3.0) {
    p.y -= w * w * 0.016 * (0.5 + 0.5 * sin(uTime * 2.1 + id * 2.4)); p.z += w * 0.012 * sin(uTime * 2.1 + id * 2.4 + 1.2);
  }
  // peristalsis and a lazy curl of the whole body
  float body = 1.0 - w * step(0.5, kind);
  vec2 q = vec2(p.x, p.y + 0.215); q *= 1.0 + 0.030 * body * sin(p.z * 13.0 - uTime * 0.9 + seed * 9.0); p.x = q.x; p.y = q.y - 0.215;
  float c = aG.w * 0.9; p.x += c * p.z * p.z; p.z -= c * p.z * p.x * 0.8;
  return p;
}`;

/** Europa: "Eisweider". Flock hanging under the ice ceiling (object y = 0 is the ice, the animals hang at y < 0). up to 5 draw calls. */
export class EurGrazer implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  readonly flock: { x: number; z: number; heading: number; target: THREE.Vector2; size: number; seed: number; gait: number; act: number; curl: number; rest: number }[] = [];
  private u = { uTime: { value: 0 }, uBeat: { value: 0 }, uGlow: { value: 1 } };
  private hi: THREE.InstancedMesh; private lo: THREE.InstancedMesh; private gut: THREE.InstancedMesh; private gutLo: THREE.InstancedMesh;
  private ceil: (x: number, z: number) => number; private r: () => number; private radius: number;
  private disposables: { dispose(): void }[] = [];

  static async load(baseUrl: string, gltf: GLTFLoader, opts: GrazerOptions = {}): Promise<EurGrazer> {
    const [hi, lo, d, n] = await Promise.all([loadGeometries(gltf, baseUrl + 'eur_grazer_hi.glb'), loadGeometries(gltf, baseUrl + 'eur_grazer_lo.glb'), loadTex(baseUrl + 'flesh_detail.webp'), loadTex(baseUrl + 'flesh_normal.webp')]);
    return new EurGrazer(hi, lo, d, n, opts);
  }

  constructor(hi: Record<string, THREE.BufferGeometry>, lo: Record<string, THREE.BufferGeometry>, tDetail: THREE.Texture, tNormal: THREE.Texture, o: GrazerOptions) {
    this.object.name = 'eur_grazer'; this.medium = o.medium ?? makeMedium(); this.ceil = o.ceiling ?? (() => 0); this.radius = o.radius ?? 9;
    const r = (this.r = rng(o.seed ?? 21)), count = o.count ?? 20;
    for (let i = 0; i < count; i++) {
      let x = 0, z = 0; for (let k = 0; k < 30; k++) { const a = r() * 6.283, q = Math.sqrt(r()) * this.radius; x = Math.cos(a) * q; z = Math.sin(a) * q; if (this.flock.every((g) => Math.hypot(g.x - x, g.z - z) > 1.0)) break; }
      this.flock.push({ x, z, heading: 0.6 + (r() - 0.5) * 1.4, target: new THREE.Vector2(x, z), size: THREE.MathUtils.lerp(o.minSize ?? 0.42, o.maxSize ?? 0.95, r()), seed: r(), gait: r(), act: 1, curl: 0, rest: 0 });
    }
    const uni = { ...this.u, tDetail: { value: tDetail }, tNormal: { value: tNormal } };
    const main = (gut: boolean) => /* glsl */`
      float id = floor(_arig.x * 16.0 + 0.5) - 1.0, kind = floor(_arig.z * 8.0 + 0.5), w = _arig.y, seed = aG.y;
      vec3 p = ${gut ? 'crWalk(position, -1.0, 0.0, 0.0, seed)' : 'crWalk(position, id, w, kind, seed)'};
      float sq = 1.0 - 0.014 * crPulse(uBeat - 0.04); p.x *= sq;
      crPos = p; crNormal = normal; crNormal.x -= aG.w * 1.8 * p.z * normal.z; crNormal = normalize(crNormal);
      vRig = vec4(id, w, kind, _arig.w * 0.2); vP = position; vSeed = seed;`;
    const shell = fleshMaterial({
      name: 'grazer-shell', uniforms: uni, transparent: true, depthWrite: true, f0: 0.007, roughness: 0.42,
      vertexPars: pulseGLSL(1) + VERT + 'varying vec3 vON; varying vec3 vVX, vVY, vVZ;',
      vertexMain: main(false) + /* glsl */`
        vON = normal; mat3 mm = mat3(modelViewMatrix * instanceMatrix); float sc = length(mm[0]); vVX = mm[0] / sc; vVY = mm[1] / sc; vVZ = mm[2] / sc;`,
      fragmentPars: 'uniform sampler2D tDetail, tNormal; varying vec4 vRig; varying vec3 vP; varying float vSeed; varying vec3 vON; varying vec3 vVX, vVY, vVZ;',
      fragmentMain: /* glsl */`
        vec3 bw = pow(abs(normalize(vON)), vec3(3.0)); bw /= bw.x + bw.y + bw.z; vec3 q = vP * 2.1 + vSeed * 7.0;
        vec3 d = texture2D(tDetail, q.zy).rgb * bw.x + texture2D(tDetail, q.zx).rgb * bw.y + texture2D(tDetail, q.xy).rgb * bw.z;
        vec3 e = texture2D(tDetail, q.zy * 3.0).rgb * bw.x + texture2D(tDetail, q.zx * 3.0).rgb * bw.y + texture2D(tDetail, q.xy * 3.0).rgb * bw.z;
        vec3 n = texture2D(tNormal, q.zy * 1.6).rgb * bw.x + texture2D(tNormal, q.zx * 1.6).rgb * bw.y + texture2D(tNormal, q.xy * 1.6).rgb * bw.z;
        float w = vRig.y, limb = smoothstep(0.02, 0.26, w);
        float ring = pow(0.5 + 0.5 * sin(vP.z * 88.0 + 0.8 * sin(vP.x * 22.0) + n.b * 2.0), 16.0) * (1.0 - limb);          // circular muscle
        float annu = pow(0.5 + 0.5 * sin(vP.y * 420.0 + n.b * 2.0), 2.0) * limb * step(vRig.z, 1.5);                // foot annulation
        normal = normalize(normal + (vVX * (n.x - 0.5) + vVY * (n.y - 0.5)) * 0.7 + vVZ * (0.10 * cos(vP.z * 88.0 + 0.8 * sin(vP.x * 22.0) + n.b * 2.0) * (1.0 - limb)) + vVY * 0.11 * cos(vP.y * 420.0) * limb); crNV = clamp(abs(dot(normal, crV)), 0.05, 1.0);
        float az = atan(vP.x, -(vP.y + 0.215)); float bands = 0.0; for (int i = 0; i < 5; i++) { float c = -2.5133 + 1.25664 * float(i); float da = abs(az - c); bands += exp(-pow(da / 0.10, 2.0)); } bands *= (1.0 - limb) * (0.7 + 0.5 * d.b);
        float path = 1.0 / (0.14 + crNV); float thick = vRig.w;
        float tau = (0.36 + 0.16 * n.b) * pow(path, 1.15) * (1.0 - 0.45 * limb) + 0.05 * path * (1.0 - smoothstep(0.03, 0.08, thick)) + ring * 0.22 + bands * 0.55 + d.b * d.b * 0.12 + e.b * e.b * 0.12 + d.r * 0.035 + annu * 0.12;
        float gran = smoothstep(0.25, 0.7, d.g) + 0.6 * smoothstep(0.35, 0.8, e.g); tau += gran * 0.35;
        float tip = limb * smoothstep(0.80, 1.0, w) * step(vRig.z, 1.5); tau += tip * 0.35;
        vec3 c = mix(vec3(0.34, 0.44, 0.52), vec3(0.80, 0.86, 0.90), clamp(bands * 0.6 + ring * 0.8 + d.b * 0.25, 0.0, 1.0));
        c = mix(c, vec3(0.66, 0.30, 0.29), 0.10 + 0.24 * n.b + 0.10 * limb * (1.0 - w) + 0.15 * limb * step(2.5, vRig.z));
        c = mix(c, vec3(0.80, 0.74, 0.66), clamp(gran + tip * 0.45 + annu * 0.25, 0.0, 1.0));
        // gut content tints the gelatin around it
        float belly = exp(-dot(vP.xy - vec2(0.0, -0.235), vP.xy - vec2(0.0, -0.235)) / 0.02) * (1.0 - limb) * crNV; c = mix(c, vec3(0.50, 0.30, 0.13), belly * 0.55);
        diffuseColor.rgb = c; diffuseColor.a = 1.0 - exp(-tau);
        cr.thin = 0.6; cr.volume = 0.42; cr.forward = 0.4; cr.through = vec3(1.0, 0.84, 0.74); roughnessFactor = 0.40;`,
    }, this.medium);
    const inner = fleshMaterial({
      name: 'grazer-gut', uniforms: uni, transparent: false, f0: 0.006, roughness: 0.6,
      vertexPars: pulseGLSL(1) + VERT, vertexMain: main(true),
      fragmentPars: 'uniform sampler2D tDetail, tNormal; varying vec4 vRig; varying vec3 vP; varying float vSeed;',
      fragmentMain: /* glsl */`
        vec3 d = texture2D(tNormal, vP.zx * 5.0 + vSeed).rgb, e = texture2D(tDetail, vP.zy * 6.0).rgb;
        vec3 c = mix(vec3(0.07, 0.035, 0.012), vec3(0.36, 0.20, 0.065), smoothstep(0.3, 0.75, d.b * 0.7 + 0.3 * e.b)); c = mix(c, vec3(0.45, 0.37, 0.27), pow(1.0 - crNV, 2.0) * 0.6);
        normal = normalize(normal + vec3(d.xy - 0.5, 0.0) * 0.6); diffuseColor.rgb = c; cr.thin = 0.35; cr.volume = 0.4; cr.through = vec3(1.0, 0.6, 0.3);`,
    }, this.medium);
    const mk = (g: THREE.BufferGeometry, m: THREE.Material, n: number, order: number) => {
      const geo = g.clone(); geo.setAttribute('aG', new THREE.InstancedBufferAttribute(new Float32Array(n * 4), 4)); const x = new THREE.InstancedMesh(geo, m, n); x.renderOrder = order; this.object.add(x); this.disposables.push(geo, x); return x;
    };
    // depth prepass: only the nearest gelatin layer is shaded, no triangle-order artefacts where limbs overlap
    const pre = shell.clone(); pre.onBeforeCompile = shell.onBeforeCompile; pre.customProgramCacheKey = shell.customProgramCacheKey; pre.colorWrite = false; this.disposables.push(pre);
    this.hi = mk(hi.body, shell, NEAR, 3); this.lo = mk(lo.body, shell, count, 2);
    for (const [m, o] of [[this.hi, 1]] as const) { const q = new THREE.InstancedMesh(m.geometry, pre, m.instanceMatrix.count); q.instanceMatrix = m.instanceMatrix; q.renderOrder = o; m.userData.pre = q; this.object.add(q); } this.gut = mk(hi.gut, inner, NEAR, 0); this.gutLo = mk(lo.gut, inner, count, 0);
    this.disposables.push(shell, inner, tDetail, tNormal, ...Object.values(hi), ...Object.values(lo));
  }

  private m = new THREE.Matrix4(); private X = new THREE.Vector3(); private Y = new THREE.Vector3(); private Z = new THREE.Vector3(); private s = new THREE.Vector3(); private p = new THREE.Vector3();

  update(dt: number, ctx: CreatureCtx): void {
    this.u.uTime.value = ctx.time; this.u.uBeat.value = ctx.beatPhase;
    const hush = 1 - 0.85 * ctx.pulse; // they pause for the beat
    for (const g of this.flock) {
      if (g.rest > 0) g.rest -= dt; else if (g.target.distanceTo(this.tmp2.set(g.x, g.z)) < 0.35) {
        if (this.r() < 0.35) g.rest = 3 + 8 * this.r(); const a = this.r() * 6.283, q = Math.sqrt(this.r()) * this.radius; g.target.set(Math.cos(a) * q, Math.sin(a) * q);
      }
      let dx = g.target.x - g.x, dz = g.target.y - g.z; const l = Math.hypot(dx, dz) || 1; dx /= l; dz /= l;
      for (const o of this.flock) if (o !== g) { const ex = g.x - o.x, ez = g.z - o.z, d = Math.hypot(ex, ez), rr = (g.size + o.size) * 0.62; if (d < rr && d > 1e-3) { dx += (ex / d) * (rr - d) * 5; dz += (ez / d) * (rr - d) * 5; } }
      const want = Math.atan2(dx, dz); let da = want - g.heading; da = Math.atan2(Math.sin(da), Math.cos(da));
      const act = g.rest > 0 ? 0.12 : 1; g.act += (act - g.act) * Math.min(1, dt * 0.8);
      const turn = THREE.MathUtils.clamp(da, -1, 1) * 0.10 * g.act; g.heading += turn * dt; g.curl += (turn * 6 - g.curl) * Math.min(1, dt * 0.4);
      const v = 0.034 * g.size * g.act * hush * (1.1 - 0.5 * Math.min(1, Math.abs(da))); g.x += Math.sin(g.heading) * v * dt; g.z += Math.cos(g.heading) * v * dt;
      g.gait += (v * dt) / (0.121 * g.size); // stride: feet stay planted during the stance phase
    }
    const order = this.flock.map((g) => ({ g, d: Math.hypot(g.x - ctx.playerPos.x, g.z - ctx.playerPos.z, this.ceil(g.x, g.z) - 0.2 - ctx.playerPos.y) })).sort((a, b) => a.d - b.d);
    const nH = Math.min(NEAR, order.filter((x) => x.d < NEAR_DIST).length); let far = 1;
    const put = (mesh: THREE.InstancedMesh, k: number, g: (typeof this.flock)[number]) => { mesh.setMatrixAt(k, this.m); (mesh.geometry.getAttribute('aG') as THREE.InstancedBufferAttribute).setXYZW(k, g.gait % 64, g.seed, 0.25 + 0.75 * g.act, g.curl); };
    order.forEach(({ g }, i) => {
      const e = 0.18, y = this.ceil(g.x, g.z);
      this.Y.set(-(this.ceil(g.x + e, g.z) - this.ceil(g.x - e, g.z)) / (2 * e), 1, -(this.ceil(g.x, g.z + e) - this.ceil(g.x, g.z - e)) / (2 * e)).normalize();
      this.Z.set(Math.sin(g.heading), 0, Math.cos(g.heading)); this.X.crossVectors(this.Y, this.Z).normalize(); this.Z.crossVectors(this.X, this.Y);
      this.m.makeBasis(this.X, this.Y, this.Z).scale(this.s.setScalar(g.size)).setPosition(g.x, y, g.z); far = Math.max(far, Math.hypot(g.x, y, g.z) + 1);
      if (i < nH) { put(this.hi, nH - 1 - i, g); put(this.gut, i, g); } else { put(this.lo, order.length - 1 - i, g); put(this.gutLo, i - nH, g); } // transparent ones back to front
    });
    this.hi.count = this.gut.count = nH; this.lo.count = this.gutLo.count = order.length - nH; this.p.set(0, 0, 0);
    for (const m of [this.hi, this.lo, this.gut, this.gutLo]) { m.instanceMatrix.needsUpdate = true; m.geometry.getAttribute('aG').needsUpdate = true; m.visible = m.count > 0; setBounds(m, this.p, far); const q = m.userData.pre as THREE.InstancedMesh | undefined; if (q) { q.count = m.count; q.visible = m.visible; setBounds(q, this.p, far); } }
  }
  private tmp2 = new THREE.Vector2();
  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
