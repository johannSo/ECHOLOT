import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { fleshMaterial, loadTex, makeMedium, Medium, setBounds } from './flesh';
import { loadGeometries } from './gltfgeo';
import { pulseGLSL } from './rhythm';
import { Creature, CreatureCtx, rng } from './types';

export interface FanPlacement { position: THREE.Vector3; /** out of the ice wall */ normal: THREE.Vector3; size: number; variant?: 0 | 1 }
export interface FanOptions {
  /** explicit anchor points (e.g. raycast hits on the engine's ice walls); replaces the default scatter */
  placements?: FanPlacement[];
  /** default scatter: ice wall in the XY plane facing +Z, width x height in metres */
  count?: number; seed?: number; width?: number; height?: number; wallAt?: (x: number, y: number) => number;
  minSize?: number; maxSize?: number;
  /** direction of the vapour stream */
  flow?: THREE.Vector3;
  medium?: Medium;
}
const VOICES = 2;

const VERT = /* glsl */`
attribute vec4 aF; attribute vec3 aN; // seed, sway phase, beat delay, size; wall normal in fan space
uniform float uTime, uBeat;
vec3 crSway(vec3 p){
  float h = max(p.y, 0.0); float k = h * h;
  float a = 0.045 * sin(uTime * 0.52 + aF.y) + 0.020 * sin(uTime * 1.31 + aF.y * 2.3 + p.x * 1.5) + 0.05;
  p.z += k * a + k * 0.012 * sin(uTime * 3.1 + p.x * 6.0 + aF.y); p.y -= k * a * a * 0.5; return p;
}
float crFanPulse(float travel){ return crPulse(uBeat - 0.03 - aF.z - travel * 0.16); }
`;

/** Enceladus: "Faecher". Net fans rooted in the ice walls of the vapour crevice. 4 draw calls. */
export class EncFan implements Creature {
  readonly object = new THREE.Group();
  readonly medium: Medium;
  private u = { uTime: { value: 0 }, uBeat: { value: 0 }, uGlow: { value: 1 } };
  private items: { n: THREE.Vector3; d: number; m: THREE.Matrix4; f: number[]; v: number }[] = [];
  private meshes: THREE.InstancedMesh[] = [];
  private disposables: { dispose(): void }[] = [];

  static async load(baseUrl: string, gltf: GLTFLoader, opts: FanOptions = {}): Promise<EncFan> {
    const [g, net, d, n] = await Promise.all([loadGeometries(gltf, baseUrl + 'enc_fan.glb'), loadTex(baseUrl + 'enc_fan_net.webp', { repeat: false, aniso: 16 }), loadTex(baseUrl + 'flesh_detail.webp'), loadTex(baseUrl + 'flesh_normal.webp')]);
    return new EncFan(g, net, d, n, opts);
  }

  constructor(g: Record<string, THREE.BufferGeometry>, tNet: THREE.Texture, tDetail: THREE.Texture, tNormal: THREE.Texture, o: FanOptions) {
    this.object.name = 'enc_fan'; tNet.flipY = false; this.medium = o.medium ?? makeMedium();
    const r = rng(o.seed ?? 5), flow = (o.flow ?? new THREE.Vector3(0, 1, 0)).clone().normalize();
    const place: FanPlacement[] = o.placements ?? [];
    if (!o.placements) {
      // colonies: a few clusters, big ones in the middle, juveniles around
      const n = o.count ?? 22, W = o.width ?? 9, H = o.height ?? 5; const clusters = Math.max(2, Math.round(n / 5));
      const cs = Array.from({ length: clusters }, () => [(r() - 0.5) * W, (r() - 0.35) * H]);
      for (let i = 0; i < n; i++) {
        const c = cs[i % clusters], first = i < clusters; const a = r() * 6.283, q = first ? 0 : 0.3 + r() * 1.1; const x = c[0] + Math.cos(a) * q, y = c[1] + Math.sin(a) * q * 1.2;
        const s = THREE.MathUtils.lerp(o.minSize ?? 0.3, o.maxSize ?? 1.5, first ? 0.65 + 0.35 * r() : r() ** 2.2 * 0.7), e = 0.15, w = o.wallAt ?? (() => 0);
        place.push({ position: new THREE.Vector3(x, y, w(x, y)), normal: new THREE.Vector3(-(w(x + e, y) - w(x - e, y)) / (2 * e), -(w(x, y + e) - w(x, y - e)) / (2 * e), 1).normalize(), size: s });
      }
    }
    const X = new THREE.Vector3(), Y = new THREE.Vector3(), Z = new THREE.Vector3(), c = new THREE.Vector3(); let far = 0; for (const p of place) c.add(p.position); c.divideScalar(Math.max(1, place.length));
    place.forEach((p, i) => {
      // the fan stands across the stream and is pushed over by it
      Y.copy(p.normal).addScaledVector(flow, 0.45 + 0.5 * r()).normalize(); Z.copy(flow).addScaledVector(Y, -flow.dot(Y)); if (Z.lengthSq() < 0.01) Z.set(1, 0, 0).addScaledVector(Y, -Y.x); Z.normalize(); Z.applyAxisAngle(Y, (r() - 0.5) * 1.3); X.crossVectors(Y, Z);
      const q = new THREE.Vector3().copy(p.position).addScaledVector(p.normal, -0.01 * p.size); const m = new THREE.Matrix4().makeBasis(X, Y, Z).scale(new THREE.Vector3((r() < 0.5 ? -1 : 1) * 1, 1, 1).multiplyScalar(p.size)); if (m.determinant() < 0) m.scale(new THREE.Vector3(1, 1, -1)); m.setPosition(q);
      this.items.push({ n: p.normal.clone().transformDirection(new THREE.Matrix4().copy(m).invert()), d: 0, m, f: [r(), r() * 6.283, 0.05 * r() + 0.02 * p.position.distanceTo(c), p.size], v: p.variant ?? (i % 2) }); far = Math.max(far, q.distanceTo(c) + p.size * 1.2);
    });
    const uni = { ...this.u, tNet: { value: tNet }, tDetail: { value: tDetail }, tNormal: { value: tNormal } };
    const COL = /* glsl */`
      // straw to dusty rose tissue, paler to the rim where it is youngest
      vec3 crFanCol(float t, float s, float n){ vec3 c = mix(vec3(0.23, 0.085, 0.060), vec3(0.56, 0.34, 0.15), smoothstep(0.02, 0.50, t)); c = mix(c, vec3(0.74, 0.66, 0.50), smoothstep(0.40, 1.0, t)); c = mix(c, c * vec3(0.88, 0.80, 1.02), s); return c * (0.72 + 0.5 * n); }`;
    const branch = fleshMaterial({
      name: 'fan-branch', uniforms: uni, transparent: false, f0: 0.02, roughness: 0.42,
      vertexPars: pulseGLSL(VOICES) + VERT + 'attribute vec4 _afan; varying vec4 vF; varying vec3 vP; varying float vPulse, vSeed;',
      vertexMain: /* glsl */`
        float kind = floor(_afan.x * 4.0 + 0.5); vec3 p = position; float pu = crFanPulse(_afan.y);
        crNormal = normal; if (kind == 1.0) p += normal * (0.0022 * pu * _afan.w - 0.0008);
        if (kind == 0.0) p += normal * 0.0009;
        if (kind != 2.0) p = crSway(p); else { vec3 t = normalize(cross(aN, vec3(0.0, 0.0, 1.0))), b = cross(t, aN); p = t * p.x + aN * (p.y + 0.012) + b * p.z; crNormal = t * normal.x + aN * normal.y + b * normal.z; } vF = vec4(kind, _afan.yzw); vP = p; vPulse = pu; vSeed = aF.x; crPos = p;`,
      fragmentPars: 'uniform sampler2D tDetail, tNormal; uniform float uGlow; varying vec4 vF; varying vec3 vP; varying float vPulse, vSeed;' + COL,
      fragmentMain: /* glsl */`
        vec3 n = texture2D(tNormal, vP.xy * 3.0 + vSeed).rgb, d = texture2D(tDetail, vP.xy * vec2(9.0, 5.0) + vSeed).rgb;
        if (vF.x < 0.5) {
          vec3 c = crFanCol(vF.y, vSeed, n.b); c = mix(c, vec3(0.95, 0.90, 0.80), 0.35 * d.b * d.b);
          // hoar frost on the lower stem, where it touches the ice
          float fr = smoothstep(0.24, 0.02, vP.y + 0.16 * (n.b - 0.5)) * smoothstep(0.15, 0.55, d.g + 0.7 * n.b + 0.5 * smoothstep(0.08, 0.0, vP.y)); diffuseColor.rgb = mix(c, vec3(0.80, 0.86, 0.90), fr * 0.8); roughnessFactor = mix(0.40, 0.75, fr);
          normal = normalize(normal + vec3(n.xy - 0.5, 0.0) * 0.8); cr.thin = 0.25; cr.volume = 0.25; cr.through = vec3(1.0, 0.58, 0.36);
        } else if (vF.x < 1.5) {
          diffuseColor.rgb = mix(vec3(0.80, 0.66, 0.50), vec3(0.92, 0.88, 0.80), vF.w); cr.thin = 0.8; cr.volume = 0.7; cr.through = vec3(1.0, 0.82, 0.62); roughnessFactor = 0.3;
          totalEmissiveRadiance += vec3(0.52, 0.80, 0.66) * 0.42 * vPulse * uGlow * (0.35 + 0.65 * vF.w) * (0.5 + vF.z);
        } else { diffuseColor.rgb = vec3(0.30, 0.38, 0.42) * (0.7 + 0.5 * n.b); roughnessFactor = 0.12; cr.thin = 0.7; cr.volume = 0.6; cr.through = vec3(0.8, 0.95, 1.0); normal = normalize(normal + vec3(n.xy - 0.5, 0.0) * 0.7); } diffuseColor.rgb *= mix(0.30, 1.0, smoothstep(1.0, 9.0, length(vViewPosition)));`,
    }, this.medium);
    const net = fleshMaterial({
      name: 'fan-net', uniforms: uni, transparent: true, depthWrite: false, side: THREE.DoubleSide, f0: 0.02, roughness: 0.42,
      vertexPars: pulseGLSL(VOICES) + VERT + 'varying vec2 vU; varying vec3 vP; varying float vSeed, vB; varying float vDel;',
      vertexMain: 'vec3 p = crSway(position); crPos = p; crNormal = normal; vU = uv; vP = p; vSeed = aF.x; vB = uBeat - 0.03 - aF.z; vDel = 0.0;',
      fragmentPars: pulseGLSL(VOICES) + 'uniform sampler2D tNet, tNormal; uniform float uGlow; varying vec2 vU; varying vec3 vP; varying float vSeed, vB, vDel;' + COL,
      fragmentMain: /* glsl */`
        vec3 t = texture2D(tNet, vU).rgb; vec2 e = vec2(1.0 / 2048.0, 1.0 / 1024.0); vec3 n = texture2D(tNormal, vP.xy * 2.5 + vSeed).rgb;
        float mip = clamp(length(fwidth(vU) * vec2(2048.0, 1024.0)) * 0.5, 0.0, 1.0);
        float hx = texture2D(tNet, vU + vec2(e.x, 0.0)).g - texture2D(tNet, vU - vec2(e.x, 0.0)).g, hy = texture2D(tNet, vU + vec2(0.0, e.y)).g - texture2D(tNet, vU - vec2(0.0, e.y)).g;
        vec3 px = dFdx(-vViewPosition), py = dFdy(-vViewPosition); vec2 ux = dFdx(vU), uy = dFdy(vU); float det = ux.x * uy.y - ux.y * uy.x; vec3 T = normalize((px * uy.y - py * ux.y) * sign(det) + 1e-9), B = normalize((py * ux.x - px * uy.x) * sign(det) + 1e-9);
        normal = normalize(normal - (T * hx + B * hy) * 1.5 * (1.0 - mip)); crNV = max(abs(dot(normal, crV)), 0.05);
        // a thin mucus film between the meshes, broken here and there
        // outline at a fixed level: seen edge-on, the automatic level averages the whole sheet and would show it as a pale pane
        float in4 = textureLod(tNet, vU, 4.0).r, film = 0.05 * smoothstep(0.35, 0.65, n.b) * smoothstep(0.18, 0.42, in4), rim = smoothstep(0.03, 0.12, max(in4, textureLod(tNet, vU, 2.0).r));
        diffuseColor.rgb = crFanCol(t.b, vSeed, n.b); diffuseColor.a = clamp(t.r * 0.96 + film, 0.0, 1.0) * rim; if (diffuseColor.a < 0.004) discard;
        diffuseColor.rgb *= mix(0.30, 1.0, smoothstep(1.0, 9.0, length(vViewPosition))); cr.thin = 0.55; cr.volume = 0.4; cr.through = vec3(1.0, 0.70, 0.42); cr.forward = 0.35;
        float pu = crPulse(vB - t.b * 0.16); totalEmissiveRadiance += vec3(0.52, 0.80, 0.66) * 0.16 * pu * uGlow * smoothstep(0.62, 1.0, t.b) * t.r;`,
    }, this.medium);
    this.disposables.push(branch, net, tNet, tDetail, tNormal, ...Object.values(g));
    for (const v of [0, 1]) for (const [k, mat, order] of [['fan', branch, 0], ['net', net, 1]] as const) {
      const n = this.items.filter((i) => i.v === v).length; if (!n) continue; const geo = g[k + v].clone(); geo.setAttribute('aF', new THREE.InstancedBufferAttribute(new Float32Array(n * 4), 4)); geo.setAttribute('aN', new THREE.InstancedBufferAttribute(new Float32Array(n * 3), 3));
      const m = new THREE.InstancedMesh(geo, mat, n); m.name = k + v; m.renderOrder = order; m.userData.v = v; setBounds(m, c, far); this.object.add(m); this.meshes.push(m); this.disposables.push(geo, m);
    }
  }

  /** obstacle plates (parent space), one per fan from `min` metres up: spans the net, thick enough to keep the camera out of it */
  boxes(min: number): THREE.BufferGeometry[] { return this.items.filter((i) => i.f[3] >= min).map((i) => { const g = new THREE.BoxGeometry(0.95, 0.86, 1).translate(0, 0.47, 0.02), s = i.f[3]; g.scale(1, 1, 0.5 / s); g.deleteAttribute('uv'); return g.applyMatrix4(i.m); }); }
  /** overall brightness of the light (scene units) */ intensity = 1; private mood = 1;
  update(_dt: number, ctx: CreatureCtx): void {
    this.u.uTime.value = ctx.time; this.u.uBeat.value = ctx.beatPhase; const g = ctx.mood === 'silent' ? 0.12 : ctx.mood === 'answer' ? 1.7 : 1; this.mood += (g - this.mood) * 0.05; this.u.uGlow.value = this.mood * this.intensity;
    for (const i of this.items) { const e = i.m.elements; i.d = Math.hypot(e[12] - ctx.playerPos.x, e[13] - ctx.playerPos.y, e[14] - ctx.playerPos.z); }
    this.items.sort((a, b) => b.d - a.d); // nets blend back to front
    for (const m of this.meshes) { let k = 0; const a = m.geometry.getAttribute('aF') as THREE.InstancedBufferAttribute, b = m.geometry.getAttribute('aN') as THREE.InstancedBufferAttribute; for (const i of this.items) if (i.v === m.userData.v) { m.setMatrixAt(k, i.m); b.setXYZ(k, i.n.x, i.n.y, i.n.z); a.setXYZW(k++, i.f[0], i.f[1], i.f[2], i.f[3]); } a.needsUpdate = b.needsUpdate = true; m.instanceMatrix.needsUpdate = true; }
  }
  dispose(): void { this.object.removeFromParent(); for (const d of this.disposables) d.dispose(); }
}
