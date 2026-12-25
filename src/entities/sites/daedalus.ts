import { AnimationAction, AnimationMixer, BoxGeometry, BufferAttribute, BufferGeometry, DataTexture, InstancedMesh, LinearFilter, LinearMipmapLinearFilter, LoopOnce, Matrix3, Matrix4, Mesh, MeshStandardMaterial, Object3D, Quaternion, RepeatWrapping, RGFormat, ShaderChunk, UnsignedByteType, Vector3 } from 'three';
import { rng } from '../creatures';
import { saturate, smoothstep } from '../../core/math';
import { merge, pick, SiteBase, tube } from './common';

/** Daedalus: Niederfrequenz-Station der Mondrückseite. Technikzelle mit Empfängerschrank, Dipolfeld unter einer Drahtantenne, alte Fahr- und Stiefelspuren */
const SX = 21.75, SZ = -15.82, FX = 63, FZ = -74, ROT = 0.42, DN = 6, DD = 8;
/** Zustand überlebt Entladen: 0 zu, 1 offen, 2 leer */ let memo = 0;
/** Kachelbare Knitterfolie als Steigungskarte (RG): untere Hülle verschobener Paraboloide in drei Größen (leicht gewölbte Spiegel, dazwischen scharfe Knicke), darüber lange Falten, die an den Knicken abbiegen */
function crumple(S = 384): DataTexture {
  const r = rng(5), out = new Uint8Array(S * S * 2), H = [0, 0, 0], lay = ([[5, 0.26, 0.7, 0.55, 0.55], [11, 0.32, 0.7, 0.5, 0.36], [23, 0.4, 0.5, 0.3, 0.12]] as const).map(([n, c, j, off, k]) => ({ n, c, k, P: Array.from({ length: n * n }, () => { const a = r() * 6.283, m = (0.2 + 0.8 * r()) * j; return [0.5 + (r() - 0.5) * 0.95, 0.5 + (r() - 0.5) * 0.95, Math.cos(a) * m, Math.sin(a) * m, r() ** 2 * off]; }) }));
  for (let y = 0; y < S; y++) for (let x = 0; x < S; x++) {
    const X = x / S, Y = y / S; let gx = 0, gy = 0;
    lay.forEach(({ n, c, k, P }, l) => { const u = X * n, v = Y * n, iu = Math.floor(u), iv = Math.floor(v); let b = 1e9, bx = 0, by = 0; for (let j = -2; j <= 2; j++) for (let i = -2; i <= 2; i++) { const q = P[((iv + j + n) % n) * n + ((iu + i + n) % n)], dx = u - iu - i - q[0], dy = v - iv - j - q[1], h = q[4] + q[2] * dx + q[3] * dy + c * (dx * dx + dy * dy); if (h < b) { b = h; bx = q[2] + 2 * c * dx; by = q[3] + 2 * c * dy; } } H[l] = b; gx += bx * k; gy += by * k; });
    const fold = (kx: number, ky: number, ph: number, h: number, mx: number, my: number, k: number) => { const t = kx * X + ky * Y + ph + h, f = t - Math.floor(t), e = Math.min(f, Math.abs(f - 0.5), 1 - f) * S / 6 /* Kante über zwei Texel, sonst Treppen */, s = (f < 0.5 ? k : -k) * Math.min(1, e) * saturate(Math.sin(6.2831853 * (my * X - mx * Y) + ph * 9) + 0.35) / Math.hypot(kx, ky); gx += s * kx; gy += s * ky; }; fold(1, 3, 0.2, 1.1 * H[0] + 0.25 * H[1], 1, 1, 0.3); fold(-3, 1, 0.55, 0.3 * H[1] - H[0], 1, -1, 0.26);
    const o = (y * S + x) * 2; out[o] = 127.5 + 127.5 * Math.max(-1, Math.min(1, gx)); out[o + 1] = 127.5 + 127.5 * Math.max(-1, Math.min(1, gy)); }
  const t = new DataTexture(out, S, S, RGFormat, UnsignedByteType); t.wrapS = t.wrapT = RepeatWrapping; t.generateMipmaps = true; t.minFilter = LinearMipmapLinearFilter; t.magFilter = LinearFilter; t.anisotropy = 8; t.needsUpdate = true; return t;
}
export default class Daedalus extends SiteBase {
  private px = { value: 0.001 }; private rack = { uRack: { value: 0 }, uRackInv: { value: new Matrix4() }, uRackRot: { value: new Matrix3() } }; private st: Object3D | null = null; private tube: MeshStandardMaterial | null = null; private mix: AnimationMixer | null = null; private open: AnimationAction | null = null; private core: Object3D | null = null; private leds: { m: MeshStandardMaterial; k: number; f: (t: number) => number }[] = [];
  api = {
    openRack: () => { if (memo >= 1) return; memo = 1; const a = this.open; if (a) { a.reset(); a.timeScale = 1; a.play(); } },
    takeCore: () => { if (memo < 1) this.api.openRack(); memo = 2; if (this.core) this.core.visible = false; },
    state: (n: number) => { memo = n; this.apply(); },
  };
  private apply() { const a = this.open; if (!a) return; if (this.core) this.core.visible = memo < 2; if (memo === 0) { a.stop(); this.mix!.update(0); } else { a.reset(); a.play(); a.time = a.getClip().duration; this.mix!.update(0); } }
  clear() { this.mix?.stopAllAction(); this.mix = null; this.open = null; this.core = null; this.leds = []; this.st = this.tube = null; super.clear(); }
  async build() {
    const r = rng(41), src = await this.g.assets.model('props/daedalus_station.glb'), st = await this.model('props/daedalus_station.glb'); const legs = [[-3, -3.6], [3, -3.6], [-3, 1.6], [3, 1.6]].map(([x, z]) => this.ground(SX + x, SZ + z)); const y0 = legs.reduce((a, b) => a + b, 0) / 4 - 0.03;
    st.position.set(SX, y0, SZ); this.root.add(st); this.shadow(st); st.updateMatrixWorld(true); const N = (n: string) => st.getObjectByName(n)!;
    const col = N('collider_station') as Mesh; col.visible = false; { const m = new Mesh(this.own(pick(col.geometry, ['position']).translate(SX, y0, SZ))); m.visible = false; this.root.add(m); this.solid(m, 'metal'); }
    // Kabel des Modells auf das echte Gelände legen, halb eingesunken
    { const c = N('cables') as Mesh, g = this.own(c.geometry.clone()), p = g.getAttribute('position'), o = new BufferAttribute(new Float32Array(p.count * 3), 3); for (let i = 0; i < p.count; i++) { const x = p.getX(i), z = p.getZ(i); o.setXYZ(i, x, p.getY(i) + this.ground(SX + x, SZ + z) - y0 - 0.006, z); } g.setAttribute('position', o); c.geometry = g; c.castShadow = false; }
    this.core = N('core'); this.mix = new AnimationMixer(st); this.open = this.mix.clipAction(src.animations.find((a) => a.name === 'cabinet_open') ?? src.animations[0]); this.open.setLoop(LoopOnce, 1); this.open.clampWhenFinished = true; this.apply();
    const led = (n: string, k: number, f: (t: number) => number) => { const m = N(n) as Mesh, c = this.own((m.material as MeshStandardMaterial).clone()); m.material = c; this.leds.push({ m: c, k, f }); };
    led('status_led', 1.6, (t) => (t % 2.4 < 0.16 ? 1 : 0.02)); led('door_led', 1.2, (t) => (t % 1.2 < 0.6 ? 1 : 0.1)); led('core_glow', 1.5, (t) => 0.75 + 0.25 * Math.sin(t * 2.6));
    this.finish(st);
    await this.antennas(r); this.berm();
    // Fahrspuren: vom alten Landeplatz im Südwesten am Schiff vorbei zur Station und weiter ins Antennenfeld
    await this.ruts([[-74, 150], [-38, 118], [-20, 84], [-6, 52], [6, 26], [13, 4], [16.6, -6.2]]); await this.ruts([[16.6, -6.2], [21, -4], [29, -8], [32.5, -20], [33, -38], [40, -52], [50, -56], [62, -51], [82, -58], [97, -74], [94, -98], [74, -108], [48, -103], [36, -86], [33.5, -62], [33, -38]]); await this.ruts([[8, 21], [21, 9], [46, 6], [80, 18], [128, 12]], { strength: 0.7 });
    const F = (i: number, j: number): [number, number] => { const [x, z] = this.field(i, j); return [x + 1.2, z + 0.9]; }, ex: [number, number, number][] = []; for (let i = 0; i < 9; i++) { const a = i * 2.4 + r(), d = 0.35 + 0.16 * i; ex.push([SX + 0.3 + Math.cos(a) * d * 1.2, SZ + 3.5 + Math.abs(Math.sin(a)) * d, r() < 0.7 ? (r() - 0.5) * 0.9 : r() * 6.28]); }
    this.prints([[[17.6, -4.6], [20, -8.6], [21.6, -11.4]], [[22.4, -11.2], [27.5, -10.6], [29.5, -14], [28.2, -19], [25, -22.5]], [[20.9, -11.2], [16.8, -11], [13.8, -13.6], [12.4, -17], [13, -21.4], [18, -23.4], [25, -22.5]], [[34.6, -40], F(-2.5, 2.5), F(-1.5, 2.5), F(-0.5, 2.5), F(0.5, 2.5), F(0.5, 1.5), F(-0.5, 1.5), F(-1.5, 1.5), F(-2.5, 1.5), [35, -56]], [[34.6, -40], [35, -38.4], [30, -27], [29.6, -14]]], ex, r);
    this.clearRocks(SX, SZ, 6.5); this.clearRocks(SX - 5, SZ, 4); this.clearRocks(0, 90, 14); this.clearRocks(SX + 4.7, SZ - 2.1, 2.5);
    this.setAnchor('landing', 0, 90); this.setAnchorAt('rack', SX + 0.12, y0 + 1.38, SZ + 1.95); this.setAnchor('view', 35, -40);
  }
  /** Oberflächen des Modells: Knicke in der Goldfolie, Leuchte im Empfängerschrank */
  private finish(st: Object3D) {
    this.st = st; const wr = { value: this.own(crumple()) }, R = this.rack, done = new Map<string, MeshStandardMaterial>(); st.traverse((o) => { const m = o as Mesh, a = m.material as MeshStandardMaterial; if (!m.isMesh || (a.name !== 'daedalus' && a.name !== 'cabinet')) return; let c = done.get(a.name); if (!c) { c = this.own(a.clone()); done.set(a.name, c); (a.name === 'cabinet' ? lit : foil)(c); } m.material = c; });
    /* Folie: Knicke aus der Kachel über die Modellachsen gelegt; streifendes Sonnenlicht zählt nach der glatten Form, sonst blitzt der Eigenschatten punktweise auf */
    function foil(m: MeshStandardMaterial) {
      m.onBeforeCompile = (s) => { s.uniforms.uWr = wr; s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vOp,vOn;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvOp=position; vOn=normal;');
        s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\nvarying vec3 vOp,vOn; uniform sampler2D uWr; uniform mat3 normalMatrix; float gG;').replace('#include <map_fragment>', '#include <map_fragment>\ngG=smoothstep(.12,.25,diffuseColor.r-diffuseColor.b);')
          .replace('#include <normal_fragment_maps>', `#include <normal_fragment_maps>
{ vec3 a=abs(vOn); vec2 q=(a.x>a.y&&a.x>a.z?vOp.zy:a.y>a.z?vOp.xz:vOp.xy)/.9; vec2 w=texture2D(uWr,q).rg*2.-1.; vec3 g=a.x>a.y&&a.x>a.z?vec3(0.,w.y,w.x):a.y>a.z?vec3(w.x,0.,w.y):vec3(w,0.); normal=normalize(normal-normalMatrix*g*(.55*gG)); }`)
          .replace('#include <lights_fragment_begin>', ShaderChunk.lights_fragment_begin.replace('csmShadow() : 1.0;', 'csmShadow() : 1.0;\n directLight.color*=mix(1.,smoothstep(.02,.18,dot(nonPerturbedNormal,directLight.direction)),gG);')); }; m.customProgramCacheKey = () => 'daedalusfolie';
    }
    /* Schrank: Leuchtstreifen oben im Rahmen, beleuchtet nur den Innenraum */
    function lit(m: MeshStandardMaterial) {
      m.onBeforeCompile = (s) => { Object.assign(s.uniforms, R); s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vRk; uniform mat4 uRackInv;').replace('#include <project_vertex>', '#include <project_vertex>\nvRk=(uRackInv*modelMatrix*vec4(transformed,1.)).xyz;');
        s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\nvarying vec3 vRk; uniform float uRack; uniform mat3 uRackRot;').replace('#include <aomap_fragment>', `#include <aomap_fragment>
if(uRack>0.){ vec3 p=vRk; vec3 k=smoothstep(vec3(.50,.52,.215),vec3(.455,.47,.18),abs(p-vec3(0.,1.36,1.70))); vec3 l=vec3(clamp(p.x,-.33,.33),1.80,1.86)-p; float d2=dot(l,l); vec3 Lr=normalize(mat3(viewMatrix)*(uRackRot*l)); float ao=1.;
#ifdef USE_AOMAP
 ao=ambientOcclusion;
#endif
 reflectedLight.indirectDiffuse+=diffuseColor.rgb*vec3(1.,.87,.68)*(uRack*k.x*k.y*k.z*ao*max(0.,dot(normal,Lr)*.8+.2)/(.12+d2)); }`); }; m.customProgramCacheKey = () => 'daedalusschrank';
    }
    this.tube = this.own(new MeshStandardMaterial({ color: 0x141210, emissive: 0xffe2b8, emissiveIntensity: 0 })); const t = new Mesh(this.own(new BoxGeometry(0.7, 0.012, 0.02)), this.tube); t.position.set(0, 1.8, 1.84); t.name = 'schrankleuchte'; st.add(t);
  }
  private field(i: number, j: number): [number, number] { const x = i * DD, z = j * DD, c = Math.cos(ROT), s = Math.sin(ROT); return [FX + x * c - z * s, FZ + x * s + z * c]; }
  private async antennas(r: () => number) {
    const d = await this.model('props/dipole_antenna.glb'); let dm: Mesh | null = null; d.traverse((o) => { if ((o as Mesh).isMesh) dm = o as Mesh; }); const D = dm! as Mesh, inst = new InstancedMesh(D.geometry, D.material, DN * DN), M = new Matrix4(), q = new Quaternion(), qy = new Quaternion(), p = new Vector3(), S = new Vector3(1, 1, 1), n = new Vector3(), Y = new Vector3(0, 1, 0), cols: BufferGeometry[] = []; let k = 0;
    for (let j = 0; j < DN; j++) for (let i = 0; i < DN; i++) { const [x0, z0] = this.field(i - (DN - 1) / 2, j - (DN - 1) / 2), x = x0 + (r() - 0.5) * 0.3, z = z0 + (r() - 0.5) * 0.3; this.normal(x, z, n, 1.2).lerp(Y, 0.4); n.x += (r() - 0.5) * 0.03; n.z += (r() - 0.5) * 0.03; n.normalize(); q.setFromUnitVectors(Y, n).multiply(qy.setFromAxisAngle(Y, -ROT + (r() - 0.5) * 0.06)); p.set(x, this.ground(x, z) - 0.012, z); inst.setMatrixAt(k++, M.compose(p, q, S)); cols.push(tube([p.clone().setY(p.y - 0.2), p.clone().setY(p.y + 1.3)], 0.06, 4)); }
    inst.castShadow = inst.receiveShadow = true; inst.name = 'dipolfeld'; inst.computeBoundingSphere(); this.root.add(inst); this.own(inst as any);
    // Kabelstränge je Reihe zur Station
    const cab: BufferGeometry[] = [], L = (DN - 1) / 2; for (let j = 0; j < DN; j++) cab.push(this.cable([this.field(L, j - L), this.field(0, j - L), this.field(-L, j - L), this.field(-L - 0.85, j - L + 0.1)], 0.016, { seed: j * 3.1 }));
    cab.push(this.cable([this.field(-L - 0.85, -L), this.field(-L - 1, 0), this.field(-L - 0.9, L), [38.4, -50], [33.8, -36], [29.8, -24], [SX + 6.3, SZ - 4.6], [SX + 2.6, SZ - 2.4]], 0.032, { seed: 5, wander: 0.2, sink: 0.5 })); cab.push(this.cable([this.field(-L - 0.8, -L), this.field(-L - 0.95, 0.2), this.field(-L - 0.8, L), [38.6, -49.6], [34.1, -36.3], [30.2, -24.3], [SX + 6, SZ - 4.2], [SX + 2.4, SZ - 2]], 0.022, { seed: 9, wander: 0.24, sink: 0.5 }));
    const cm = this.own(new MeshStandardMaterial({ color: 0x8b8477, roughness: 0.85, metalness: 0 })), ca = new Mesh(this.own(merge(cab)), cm); ca.receiveShadow = true; ca.castShadow = true; ca.name = 'kabel'; this.root.add(ca);
    // Drahtantenne: Rhombus zwischen vier Gittermasten, Abspannung zu Bodenankern
    const metal: BufferGeometry[] = [], wire: BufferGeometry[] = [], cer: BufferGeometry[] = [], tops: Vector3[] = [], B = 3.75, H = 9.2; const V = (x: number, y: number, z: number) => new Vector3(x, y, z);
    for (const [i, j] of [[0, B * 1.12], [B * 1.12, 0], [0, -B * 1.12], [-B * 1.12, 0]] as [number, number][]) { const [x, z] = this.field(i, j), g = this.ground(x, z), out = V(x - FX, 0, z - FZ).normalize(); this.mast(x, g, z, H, metal); tops.push(V(x, g + H, z)); cols.push(tube([V(x, g - 0.3, z), V(x, g + 3, z)], 0.2, 5));
      for (const a of [0, 1.9, -1.9]) { const c = Math.cos(a), s = Math.sin(a), gx = x + (out.x * c - out.z * s) * 5.4, gz = z + (out.x * s + out.z * c) * 5.4, gy = this.ground(gx, gz); for (const h of a === 0 ? [H - 0.25, H * 0.55] : [H - 0.25]) { wire.push(tube([V(x, g + h, z), V(gx, gy + 0.1, gz)], 0.007, 3)); const e = V(gx, gy + 0.1, gz).lerp(V(x, g + h, z), 0.1); metal.push(tube([e, V(gx, gy + 0.1, gz).lerp(V(x, g + h, z), 0.14)], 0.018, 6)); } metal.push(tube([V(gx, gy + 0.16, gz), V(gx, gy - 0.2, gz)], 0.02, 6)); this.plate(gx, gy + 0.02, gz, 0.2, 0.035, metal); } }
    const FEED = V(FX, this.ground(FX, FZ) + 6.6, FZ); for (let i = 0; i < 4; i++) { const a = tops[i], b = tops[(i + 1) % 4], pts: Vector3[] = [], sag = 0.5; for (let t = 0; t <= 20; t++) pts.push(a.clone().lerp(b, t / 20).setY(a.y + (b.y - a.y) * (t / 20) - 0.12 - sag * 4 * (t / 20) * (1 - t / 20))); wire.push(tube(pts, 0.009, 3)); for (const [u, v] of [[0.012, 0.024], [0.988, 0.976]]) { const e = a.clone().lerp(b, u), f = a.clone().lerp(b, v); e.y -= 0.14 + 0.02; f.y -= 0.17 + 0.02; cer.push(...this.insulator(e, f)); }
      const w: Vector3[] = []; for (let t = 0; t <= 14; t++) w.push(a.clone().lerp(FEED, t / 14).add(V(0, -0.2 - 0.5 * 4 * (t / 14) * (1 - t / 14), 0))); wire.push(tube(w, 0.009, 3)); cer.push(...this.insulator(w[0].clone().lerp(w[1], 0.2), w[0].clone().lerp(w[1], 0.38))); }
    this.lathe([[0, 0.16], [0.09, 0.16], [0.13, 0.1], [0.13, -0.12], [0.1, -0.16], [0.03, -0.17], [0.03, -0.26], [0, -0.26]], FEED.x, FEED.y - 0.2, FEED.z, metal, 14); wire.push(tube([V(FEED.x, FEED.y - 0.44, FEED.z), V(FEED.x + 0.1, FEED.y * 0.5 + this.ground(FX, FZ) * 0.5, FEED.z), V(FEED.x + 0.35, this.ground(FX + 0.35, FZ), FEED.z)], 0.012, 5));
    const mat = (c: number, m: number, ro: number) => this.own(new MeshStandardMaterial({ color: c, metalness: m, roughness: ro })), add = (g: BufferGeometry[], m: MeshStandardMaterial, n: string, sh = true) => { const x = new Mesh(this.own(merge(g)), m); x.castShadow = sh; x.receiveShadow = true; x.name = n; this.root.add(x); };
    add(metal, mat(0x7d7d7b, 0.55, 0.6), 'masten'); const wm = mat(0xb4845c, 0.6, 0.6); this.hair(wm); add(wire, wm, 'draht'); add(cer, mat(0xd9d4c8, 0, 0.35), 'isolatoren'); const cg = new Mesh(this.own(merge(cols.map((g) => pick(g, ['position']))))); cg.visible = false; this.root.add(cg); this.solid(cg, 'metal');
  }
  /** Feine Drähte: nie schmaler als ein Bildpunkt, dafür entsprechend durchscheinend – sonst zerfallen sie in Punkte */
  private hair(m: MeshStandardMaterial) {
    m.transparent = true; m.depthWrite = false; const u = this.px; m.onBeforeCompile = (s) => { s.uniforms.uPxW = u; s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nuniform float uPxW; varying float vFine;').replace('#include <begin_vertex>', 'vec3 transformed=position; { float R0=length(vec3(.009)) *.577, d=length((modelViewMatrix*vec4(position,1.)).xyz), w=max(R0,uPxW*d*.75); transformed+=normal*(w-R0); vFine=R0/w; }'); s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\nvarying float vFine;').replace('#include <opaque_fragment>', 'diffuseColor.a*=vFine;\n#include <opaque_fragment>'); }; m.customProgramCacheKey = () => 'draht';
  }
  /** Dreigurtmast mit Ausfachung, Fußplatte und Kopf */
  private mast(x: number, y: number, z: number, H: number, out: BufferGeometry[]) {
    const V = (k: number, h: number, s = 1) => { const a = (k / 3) * Math.PI * 2 + 0.3; return new Vector3(x + Math.cos(a) * 0.17 * s, y + h, z + Math.sin(a) * 0.17 * s); }, n = Math.round(H / 0.42); for (let k = 0; k < 3; k++) { out.push(tube([V(k, -0.05), V(k, H)], 0.017, 6)); for (let i = 0; i < n; i++) { const h = 0.1 + (i * (H - 0.2)) / n, h1 = 0.1 + ((i + 1) * (H - 0.2)) / n; out.push(tube([V(k, h), V(k + 1, h1)], 0.007, 4)); if (i % 2 === 0) out.push(tube([V(k, h), V(k + 1, h)], 0.007, 4)); } }
    this.plate(x, y + 0.03, z, 0.36, 0.05, out); this.plate(x, y + H, z, 0.22, 0.03, out); this.lathe([[0, 0.34], [0.012, 0.33], [0.02, 0.06], [0.055, 0.04], [0.055, 0], [0, 0]], x, y + H, z, out, 10); for (let k = 0; k < 3; k++) out.push(tube([V(k, 0.02, 1.7), V(k, 0.42)], 0.012, 5));
  }
  private plate(x: number, y: number, z: number, r: number, h: number, out: BufferGeometry[]) { this.lathe([[0, h / 2], [r * 0.96, h / 2], [r, h * 0.3], [r, -h / 2], [0, -h / 2]], x, y, z, out, 12); }
  private insulator(a: Vector3, b: Vector3): BufferGeometry[] { const p: Vector3[] = [], o: BufferGeometry[] = [tube([a, b], 0.012, 6)]; for (let i = 0; i < 4; i++) { p[0] = a.clone().lerp(b, 0.15 + 0.22 * i); p[1] = a.clone().lerp(b, 0.24 + 0.22 * i); o.push(tube([p[0], p[1]], 0.034, 8)); } return o; }
  private lathe(pr: [number, number][], x: number, y: number, z: number, out: BufferGeometry[], seg: number) {
    const P: number[] = [], N: number[] = [], U: number[] = [], I: number[] = []; for (let i = 0; i < pr.length - 1; i++) { const [r0, h0] = pr[i], [r1, h1] = pr[i + 1], l = Math.hypot(r1 - r0, h1 - h0) || 1, nr = -(h1 - h0) / l, nh = (r1 - r0) / l, b = P.length / 3; for (let k = 0; k <= seg; k++) { const a = (k / seg) * 6.28318, c = Math.cos(a), s = Math.sin(a); P.push(x + c * r0, y + h0, z + s * r0, x + c * r1, y + h1, z + s * r1); N.push(c * nr, nh, s * nr, c * nr, nh, s * nr); U.push(k / seg, 0, k / seg, 1); if (k) { const v = b + k * 2; I.push(v - 2, v, v - 1, v, v + 1, v - 1); } } }
    const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setAttribute('normal', new BufferAttribute(new Float32Array(N), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(U), 2)); g.setIndex(I); out.push(g);
  }
  /** Aufgeschobener Regolithwall gegen den Triebwerksstaub der alten Landestelle im Nordwesten */
  private berm() {
    const R = 15.5, C: [number, number] = [SX - 1, SZ], n = (x: number, z: number) => Math.sin(x * 1.1 + Math.sin(z * 0.9) * 1.4) * 0.5 + Math.sin(z * 1.9 - x * 0.7 + 1) * 0.3 + Math.sin(x * 3.7 + z * 2.9) * 0.2, H = (x: number, z: number) => { let a = Math.atan2(z - C[1], x - C[0]); if (a < 0) a += Math.PI * 2; const d = Math.hypot(x - C[0], z - C[1]) - R - 0.7 * Math.sin(a * 7), k = smoothstep(2.82, 3.15, a) * smoothstep(4.5, 4.05, a), w = 1.75 + 0.3 * Math.sin(a * 11 + 1), f = Math.max(0, 1 - Math.abs(d) / w); return k * (1.35 + 0.16 * n(x * 0.6, z * 0.6)) * (f * f * (3 - 2 * f) * 0.45 + f * 0.55) + 0.05 * k * f * n(x * 1.15 + 4, z * 1.15) - 0.13 * k * smoothstep(3.6, 2.4, d) * smoothstep(1.2, 2.2, d); };
    this.groundPatch({ x0: C[0] - 20.5, z0: C[1] - 20.5, w: 21, d: 26, step: 0.3, height: (x, z, y) => { const e = Math.min(1, Math.min(x - C[0] + 20.5, C[0] + 0.5 - x, z - C[1] + 20.5, C[1] + 5.5 - z)), h = H(x, z); return y + h - 0.05 * (1 - smoothstep(0.02, 0.1, Math.abs(h) * Math.max(0, e))); }, surface: 'regolith', name: 'wall' }); for (let a = 2.95; a < 4.4; a += 0.2) this.clearRocks(C[0] + Math.cos(a) * R, C[1] + Math.sin(a) * R, 2.6);
  }
  update(dt: number) { this.mix?.update(dt); }
  late() { if (this.st && this.tube) { const E = this.g.pipeline.refLum, k = E * [0, 0.1, 0.06][Math.min(2, memo)] * smoothstep(0.1, 0.9, memo > 0 && this.open ? this.open.time / this.open.getClip().duration : 0); this.rack.uRack.value = k; this.tube.emissiveIntensity = k * 6; this.st.updateWorldMatrix(true, false); this.rack.uRackInv.value.copy(this.st.matrixWorld).invert(); this.rack.uRackRot.value.setFromMatrix4(this.st.matrixWorld); }
    this.px.value = (2 * Math.tan((this.g.view.fov * Math.PI) / 360)) / Math.max(1, this.g.pipeline.h); const t = this.g.time, E = this.g.pipeline.refLum, dead = memo >= 2; for (let i = 0; i < this.leds.length; i++) { const l = this.leds[i]; l.m.emissiveIntensity = dead && i < 2 ? 0 : l.k * E * l.f(t); } }
}
