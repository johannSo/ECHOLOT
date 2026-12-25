import { BoxGeometry, AnimationAction, AnimationMixer, Bone, BufferAttribute, BufferGeometry, Color, CylinderGeometry, Group, LoopOnce, Matrix4, Mesh, MeshStandardMaterial, Object3D, Quaternion, SkinnedMesh, SphereGeometry, Texture, Vector3 } from 'three';
import type { Game } from '../../core/game';
import { clamp, smoothstep } from '../../core/math';
import { U } from '../../render/shared';

/** Beinrichtung (Zylinderachse, nach unten außen) je Fuß 0/1 vorn, 2/3 hinten; aus tools/ship/hull.py */
const HINGE = [[-1.6, -0.96, -5.15], [1.6, -0.96, -5.15], [-2.14, -0.94, 5.25], [2.14, -0.94, 5.25]], ANKLE = [[-2.72, -2.78, -5.45], [2.72, -2.78, -5.45], [-3.72, -2.78, 5.7], [3.72, -2.78, 5.7]];
export const FEET = [new Vector3(-2.72, -3, -5.45), new Vector3(2.72, -3, -5.45), new Vector3(-3.72, -3, 5.7), new Vector3(3.72, -3, 5.7)];
interface Leg { d: Vector3; oleo: Bone[]; foot: Bone[]; base: Vector3[]; baseF: Vector3[] }
interface Set3 { root: Object3D; mixer: AnimationMixer; act: Record<string, AnimationAction>; meshes: Mesh[] }
/** Rumpfstrahler an den Flossenspitzen (Ort, Richtung) und ausfahrbarer Lichtmast auf dem Rücken: Fuß, Achse, Hub, Kopf blickt nach vorn unten */
export const FLOODS = [-1, 1].map((s) => ({ pos: new Vector3(s * 4.42, 1.66, 5.42), dir: new Vector3(-s * 3.7, -1.0, -11).normalize() }));
export const MAST = { foot: new Vector3(-0.95, 1.62, 6.15), axis: new Vector3(-0.05, 0.985, 0.16).normalize(), len: 1.25, dir: new Vector3(0.1, -0.5, -1).normalize() };
/** Mastkopf so weit ausgefahren (0..1), wie ihn ein Sensorkopf braucht, um über Rumpf und Leitwerk zu sehen (src/crew/heads.ts) */ export const RAISED = 0.257;
/** Bezeichner der Austrittspunkte im Modell; Richtung = lokale −Z */
export interface Port { name: string; pos: Vector3; dir: Vector3 }

/** Rumpf der Kormoran: hochaufgelöstes Modell aus der Nähe, LOD1 in der Ferne und als Schattenwerfer für die Technik (62k Dreiecke gespart je Kaskade). */
export class Exterior {
  readonly group = new Group(); ready = false; readonly ports: Record<string, Port> = {}; readonly legs: Leg[] = []; /** Einfederung je Bein (m) und Neigung der Teller */ readonly comp = [0, 0, 0, 0]; readonly tilt = [new Quaternion(), new Quaternion(), new Quaternion(), new Quaternion()];
  private hi!: Set3; private lo!: Set3; private loHull: Mesh[] = []; private loMech: Mesh[] = []; private glowMain: MeshStandardMaterial[] = []; private glowLift: MeshStandardMaterial[] = []; private matLand: MeshStandardMaterial[] = []; private matNav: MeshStandardMaterial[] = []; private matInt: MeshStandardMaterial | null = null; private key = ''; private far = false; private inside = false; /** Lichtmast 0..1 ausgefahren (Ziel), Helligkeit der Rumpfstrahler 0..1 */ mastTarget = 0; flood = 0; mast = 0; private rig = new Group(); private slide: Group[] = []; private lens!: { flood: MeshStandardMaterial; mast: MeshStandardMaterial }; private capsule = 0; capsuleTarget = 0;
  /** Hitze der Außenhaut (Eintritt): Temperatur-Leuchtdichte und Anströmung in Schiffsachsen */ readonly heatU = { shGlow: { value: new Color(0, 0, 0) }, shFlow: { value: new Vector3(0, 0, -1) }, shInv: { value: new Matrix4() } };
  constructor(private g: Game) { this.group.name = 'kormoran'; this.group.visible = false; }

  async load() {
    const A = this.g.assets, [h, l] = await Promise.all([A.model('ship/ship.glb'), A.model('ship/ship_lod1.glb')]); const q = this.g.settings.quality; if (q !== 'hoch') h.scene.traverse((o) => { const m = (o as Mesh).material as MeshStandardMaterial | undefined; if (m?.isMeshStandardMaterial) { shrink(m.normalMap, 2048); if (q === 'niedrig') { shrink(m.map, 2048); shrink(m.roughnessMap, 1024); } } });
    this.hi = this.make(h.scene, h.animations); this.lo = this.make(l.scene, l.animations); this.group.add(this.hi.root, this.lo.root, this.rig); this.fixtures();
    for (const m of this.lo.meshes) (/^hull/.test(m.name) ? this.loHull : /^mech/.test(m.name) ? this.loMech : []).push(m);
    for (const m of [...this.loHull, ...this.loMech]) { m.castShadow = true; m.onBeforeShadow = (_r, _o, _c, sc: any) => { m.geometry.setDrawRange(0, this.casts(m, sc) ? Infinity : 0); }; m.onAfterShadow = () => { m.geometry.setDrawRange(0, this.far ? Infinity : 0); }; }
    for (const m of this.hi.meshes) if (/^hull/.test(m.name)) { m.onBeforeShadow = (_r, _o, _c, sc: any) => { if (sc.right > 200) m.geometry.setDrawRange(0, 0); }; m.onAfterShadow = () => { m.geometry.setDrawRange(0, Infinity); }; }
    h.scene.updateMatrixWorld(true); h.scene.traverse((o) => { if (/^(eng_|rcs_|light_|foot_|eva_|cockpit_eye|cam_target|dock_port|capsule_bay)/.test(o.name) && !(o as Mesh).isMesh) this.ports[o.name] = { name: o.name, pos: new Vector3().setFromMatrixPosition(o.matrixWorld), dir: new Vector3(0, 0, -1).transformDirection(o.matrixWorld) }; });
    for (let i = 0; i < 4; i++) { const d = new Vector3(...(ANKLE[i] as [number, number, number])).sub(new Vector3(...(HINGE[i] as [number, number, number]))).normalize(), f = (n: string) => [this.hi, this.lo].map((s) => s.root.getObjectByName(`gear${i}_${n}`) as Bone); const oleo = f('oleo'), foot = f('foot'); this.legs.push({ d, oleo, foot, base: oleo.map((b) => b.position.clone()), baseF: foot.map((b) => b.position.clone()) }); }
    this.pose(this.g.ship.gear, this.g.ship.hatch, 0); this.apply(); this.ready = true;
  }
  /** Sichtbare Leuchten: zwei Strahlergehäuse an den Flossen, dreiteiliger Teleskopmast mit zwei Lampenfeldern */
  private fixtures() {
    const body = new MeshStandardMaterial({ color: 0x3a3c3f, metalness: 0.55, roughness: 0.55 }), tube = new MeshStandardMaterial({ color: 0xb9bcc0, metalness: 0.9, roughness: 0.34 }), lens = () => new MeshStandardMaterial({ color: 0x8c9196, metalness: 0.1, roughness: 0.18, emissive: 0xfff4e2, emissiveIntensity: 0 }); this.lens = { flood: lens(), mast: lens() };
    const add = (g: BufferGeometry, m: MeshStandardMaterial, to: Object3D, p: Vector3, d: Vector3) => { const q = new Mesh(g, m); q.position.copy(p); q.quaternion.setFromUnitVectors(_z, d); q.castShadow = false; q.receiveShadow = true; to.add(q); return q; };
    const can = new CylinderGeometry(0.085, 0.065, 0.17, 18).rotateX(Math.PI / 2), hood = new CylinderGeometry(0.098, 0.092, 0.05, 18, 1, true).rotateX(Math.PI / 2), glass = new CylinderGeometry(0.076, 0.076, 0.012, 18).rotateX(Math.PI / 2), foot = new BoxGeometry(0.05, 0.16, 0.07);
    for (const f of FLOODS) { add(can, body, this.rig, f.pos, f.dir); add(hood, body, this.rig, _v.copy(f.pos).addScaledVector(f.dir, 0.1).clone(), f.dir); add(glass, this.lens.flood, this.rig, _v.copy(f.pos).addScaledVector(f.dir, 0.088).clone(), f.dir); add(foot, body, this.rig, _v.copy(f.pos).add(_w.set(0, -0.1, 0.02)).clone(), _z); }
    const M = MAST, holder = new Group(); holder.position.copy(M.foot); holder.quaternion.setFromUnitVectors(new Vector3(0, 1, 0), M.axis); this.rig.add(holder); const t = (r: number, h: number, y: number, m: MeshStandardMaterial, to: Object3D) => { const c = new Mesh(new CylinderGeometry(r, r, h, 16), m); c.position.y = y; c.receiveShadow = true; to.add(c); }; t(0.14, 0.1, 0.0, body, holder); t(0.075, 0.42, 0.18, body, holder);
    let to: Object3D = holder; for (let i = 0; i < 3; i++) { const g = new Group(); to.add(g); t(0.058 - i * 0.013, M.len, 0.35 - M.len / 2, tube, g); t(0.066 - i * 0.013, 0.05, 0.35, body, g); this.slide.push(g); to = g; }
    const head = (this.top = new Group()); this.holder = holder; head.position.y = 0.42; head.quaternion.setFromUnitVectors(_z, _v.copy(M.dir).applyQuaternion(holder.quaternion.clone().invert())); to.add(head); for (const s of [-1, 1]) { const b = new Mesh(new BoxGeometry(0.24, 0.15, 0.06), body), l = new Mesh(new BoxGeometry(0.215, 0.125, 0.012), this.lens.mast); b.position.set(s * 0.135, 0, 0.0); l.position.set(s * 0.135, 0, 0.034); head.add(b, l); }
  }
  private top!: Group; private holder!: Group; private eyes: Partial<Record<'belly' | 'stern', Group>> | null = null;
  /** Sensorköpfe der Mannschaft: jeder zeigt, wohin sein Spieler sieht (Richtung in Schiffsachsen, null = niemand, Ruhelage). `own` = Kopf, durch den man gerade selbst sieht: der steht nicht im eigenen Bild. Allein wird das nie gerufen, dann gibt es Bauch- und Heckkopf nicht */
  sensors(d: Record<'mast' | 'belly' | 'stern', Vector3 | null>, own: 'mast' | 'belly' | 'stern' | null, belly: Vector3, stern: Vector3) {
    if (!this.eyes) { const body = new MeshStandardMaterial({ color: 0x3a3c3f, metalness: 0.55, roughness: 0.55 }), glass = new MeshStandardMaterial({ color: 0x0b0f14, metalness: 0.2, roughness: 0.08 }), make = (p: Vector3, y: number, z: number /* Fuß auf dem Rumpf, vom Kopf aus */) => { const g = new Group(), b = new Group(), part = (geo: BufferGeometry, m: MeshStandardMaterial, to: Object3D) => { const q = new Mesh(geo, m); q.receiveShadow = true; to.add(q); return q; }; g.position.copy(p); { const f = new Vector3(0, y, z), rod = part(new CylinderGeometry(0.035, 0.05, f.length(), 14), body, g); rod.position.copy(f).multiplyScalar(0.5); rod.quaternion.setFromUnitVectors(_y, f.negate().normalize()); } part(new SphereGeometry(0.095, 20, 14), body, b); part(new CylinderGeometry(0.062, 0.07, 0.07, 18).rotateX(Math.PI / 2), body, b).position.z = 0.085; part(new CylinderGeometry(0.052, 0.052, 0.012, 18).rotateX(Math.PI / 2), glass, b).position.z = 0.121; b.name = 'kopf'; g.add(b); this.rig.add(g); return g; }; this.eyes = { belly: make(belly, 0.38, 0), stern: make(stern, -0.78, -0.35) }; }
    const turn = (o: Object3D, v: Vector3) => o.quaternion.setFromRotationMatrix(_m.lookAt(v, _o, Math.abs(v.y) > 0.98 ? _z : _y)); for (const k of ['belly', 'stern'] as const) { const g = this.eyes[k]!; g.visible = own !== k; turn(g.children[1], d[k] ?? (k === 'belly' ? _fwd : _z)); }
    this.top.visible = own !== 'mast'; if (this.mast < RAISED + 0.02) { turn(this.top, _v.copy(d.mast ?? MAST.dir)); this.top.quaternion.premultiply(_hq.copy(this.holder.quaternion).invert()); } else this.top.quaternion.setFromUnitVectors(_z, _v.copy(MAST.dir).applyQuaternion(_hq.copy(this.holder.quaternion).invert()));
  }
  /** Ort des Mastkopfs in Schiffsachsen */ mastHead(out: Vector3) { return out.copy(MAST.foot).addScaledVector(MAST.axis, 0.77 + 3 * MAST.len * 0.96 * smoothstep(0, 1, this.mast)); }
  private make(root: Object3D, clips: any[]): Set3 {
    const meshes: Mesh[] = [], mixer = new AnimationMixer(root), act: Record<string, AnimationAction> = {}; root.traverse((o) => { const m = o as Mesh; if (m.isMesh) meshes.push(m); });
    for (const m of [...meshes]) {
      const mt = m.material as MeshStandardMaterial; m.receiveShadow = true; m.castShadow = /^hull/.test(m.name); if ((m as SkinnedMesh).isSkinnedMesh) m.frustumCulled = false; for (const t of [mt.map, mt.normalMap, mt.roughnessMap]) if (t) t.anisotropy = 8;
      if (/^(hull|mech)$/.test(mt.name)) this.patch(mt); if (mt.name === 'canopy_glass') { mt.envMapIntensity = 1.6; mt.depthWrite = false; m.renderOrder = 4; } if (mt.name === 'light_land') this.matLand.push(mt); if (mt.name === 'light_nav') this.matNav.push(mt); if (mt.name === 'interior_glow') this.matInt = mt;
      if (mt.name === 'engine_glow') { const [a, b] = splitZ(m, 5); mt.emissive.setRGB(1, 1, 1); m.geometry = a; this.glowMain.push(mt); const k = m.clone(); k.geometry = b; k.material = mt.clone(); this.glowLift.push(k.material as MeshStandardMaterial); m.parent!.add(k); meshes.push(k); }
    }
    for (const c of clips) { const a = mixer.clipAction(c); a.setLoop(LoopOnce, 1); a.clampWhenFinished = true; a.play(); a.paused = true; act[c.name] = a; } return { root, mixer, act, meshes };
  }
  /** Eintrittsglut in die Rumpfmaterialien: angeströmte Flächen leuchten, dunkle Kacheln stärker */
  private patch(m: MeshStandardMaterial) {
    if (m.userData.sh) return; m.userData.sh = true; m.onBeforeCompile = (s) => { Object.assign(s.uniforms, this.heatU); s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec3 vShN,vShP; uniform mat4 shInv;').replace('#include <defaultnormal_vertex>', '#include <defaultnormal_vertex>\nvShN=inverseTransformDirection(transformedNormal,viewMatrix);').replace('#include <project_vertex>', '#include <project_vertex>\nvShP=(shInv*(modelMatrix*vec4(transformed,1.))).xyz;'); s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\nvarying vec3 vShN,vShP; uniform vec3 shGlow,shFlow; uniform mat4 shInv;').replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\nif(shGlow.r>0.){ float w=dot(normalize(vShN),shFlow), al=dot(diffuseColor.rgb,vec3(.333)); /* Staupunkt und Kanten am heißesten, nach hinten kühler; Fugen und helle Fliesen strahlen schwächer */ float k=smoothstep(.12,1.,w); vec3 f3=(mat3(shInv)*shFlow); float run=dot(vShP,-f3)+8.5; float q=k*k*mix(1.,.30,smoothstep(0.,11.,run)); q*=1.-smoothstep(.10,.24,al); q*=smoothstep(1.15,.35,vShP.y); /* weiße Matten, Kanzelrahmen und Flossen bleiben kalt */ vec3 tl=floor(vShP*vec3(4.,4.,4.)); q*=clamp(sqrt(al/.05),.3,1.4)*(.55+.6*fract(sin(dot(tl,vec3(12.98,78.2,37.7)))*43758.5)*smoothstep(.0,.6,q)); totalEmissiveRadiance+=vec3(q,q*q*.55,q*q*q*.35)*shGlow; }'); }; m.customProgramCacheKey = () => 'kormoran';
  }
  private casts(m: Mesh, sc: any) { const near = sc.right < 200, hull = this.loHull.includes(m); if (this.inside) return near && sc.right > 5; if (this.far) return near || hull; return near ? !hull : hull; }
  /** Bewegliche Teile nach Fortschritt 0..1 (Fahrwerk, Luke, Kapselklappen) */
  private pose(gear: number, hatch: number, caps: number) {
    const k = `${gear.toFixed(4)},${hatch.toFixed(4)},${caps.toFixed(3)}`; if (k === this.key) return; this.key = k;
    this.legs.forEach((L) => { L.oleo.forEach((b, i) => b.position.copy(L.base[i])); L.foot.forEach((b, i) => { b.position.copy(L.baseF[i]); b.quaternion.identity(); }); }); // Federweg lösen, sonst merkt sich der Mixer die verschobene Lage nicht
    for (const s of [this.hi, this.lo]) { const set = (n: string, f: number) => { const a = s.act[n]; if (a) a.time = clamp(f, 0, 1) * a.getClip().duration * 0.99999; }; set('gear', gear); set('hatch', hatch); set('capsule', caps); s.mixer.update(0); }
    this.legs.forEach((L) => { L.oleo.forEach((b, i) => L.base[i].copy(b.position)); L.foot.forEach((b, i) => L.baseF[i].copy(b.position)); });
  }
  private apply() { for (let i = 0; i < this.legs.length; i++) { const L = this.legs[i], c = this.comp[i] / Math.max(0.3, -L.d.y); L.oleo.forEach((b, k) => b.position.copy(L.base[k]).addScaledVector(L.d, -c)); L.foot.forEach((b, k) => { b.position.copy(L.baseF[k]).addScaledVector(L.d, -c); b.quaternion.copy(this.tilt[i]); }); } }

  /** inside: Kamera im Cockpit, Rumpf nur als Schattenwerfer; dist: Kameraabstand */
  update(dt: number, inside: boolean, dist: number, o: { main: number; lift: number; nozzle: number; lights: number; hatchLight: number; nav: number; strobe: number; cabin: number; day: number }) {
    if (!this.ready) return; const s = this.g.ship, L = this.g.pipeline.refLum; this.capsule += clamp(this.capsuleTarget - this.capsule, -dt / 2.5, dt / 2.5); this.pose(s.gear, s.hatch, this.capsule); this.apply(); this.inside = inside; this.far = !inside && dist > (this.far ? 125 : 140); this.group.visible = dist < 9000;
    this.mast += clamp(this.mastTarget - this.mast, -dt / 3, dt / 3); for (const g of this.slide) g.position.y = MAST.len * 0.96 * smoothstep(0, 1, this.mast); this.rig.visible = !inside && !this.far; this.lens.flood.emissiveIntensity = L * 16 * (0.35 + 0.65 * o.day) * this.flood; this.lens.mast.emissiveIntensity = L * 16 * (0.35 + 0.65 * o.day) * (this.mast > 0.3 ? o.lights : 0); this.hi.root.visible = !inside && !this.far; for (const m of this.lo.meshes) { const cast = this.loHull.includes(m) || this.loMech.includes(m); m.visible = cast || this.far; if (cast) m.geometry.setDrawRange(0, this.far ? Infinity : 0); }
    const E = 0.35 + 0.65 * o.day, fire = (mt: MeshStandardMaterial, t: number, big: number) => { // Brennkammer: Verbrennungsleuchten plus nachglühende Wand (dunkelrot → orange)
      const hot = smoothstep(750, 1500, o.nozzle * big), w = Math.pow(t, 0.7); mt.emissive.setRGB(0.55 * hot + 5.2 * w, 0.13 * hot * hot + 4.6 * w, 0.02 * hot * hot + 4.9 * w); mt.emissiveIntensity = L * 2.2 * E; };
    for (const m of this.glowMain) fire(m, o.main, 1); for (const m of this.glowLift) fire(m, o.lift, 0.9); for (const m of this.matLand) m.emissiveIntensity = L * 14 * E * Math.max(o.lights, o.hatchLight * 0.8); for (const m of this.matNav) m.emissiveIntensity = L * 1.6 * E * o.nav; if (this.matInt) this.matInt.emissiveIntensity = L * 0.16 * E * o.cabin;
  }
  /** Kollisionskörper aus LOD1: Fahrwerk unten, Luke zu, dazu die ausgeklappte Leiter. In Schiffsachsen. */
  collider(): Mesh {
    const P: number[] = [], I: number[] = [], v = new Vector3(); this.group.updateMatrixWorld(true); const inv = this.group.matrixWorld.clone().invert(); const key = this.key; this.pose(1, 0, 0); const c = [...this.comp]; this.comp.fill(0); this.apply(); this.lo.root.updateMatrixWorld(true);
    for (const m of [...this.loHull, ...this.loMech]) { const g = m.geometry, n = P.length / 3; if ((m as SkinnedMesh).isSkinnedMesh) (m as SkinnedMesh).skeleton.update(); for (let i = 0; i < g.attributes.position.count; i++) { m.getVertexPosition(i, v).applyMatrix4(m.matrixWorld).applyMatrix4(inv); P.push(v.x, v.y, v.z); } const ix = g.index!; for (let i = 0; i < ix.count; i += 3) { const a = ix.getX(i), b = ix.getX(i + 1), d = ix.getX(i + 2); /* nur, was man zu Fuß erreicht */ if (Math.min(P[(n + a) * 3 + 1], P[(n + b) * 3 + 1], P[(n + d) * 3 + 1]) < 1.6) I.push(n + a, n + b, n + d); } }
    // Leiter als schmale Platte, Fußteller etwas breiter
    const add = (g: BufferGeometry) => { const n = P.length / 3, p = g.attributes.position; for (let i = 0; i < p.count; i++) P.push(p.getX(i), p.getY(i), p.getZ(i)); const ix = g.index!; for (let i = 0; i < ix.count; i++) I.push(n + ix.getX(i)); g.dispose(); };
    const lad = new CylinderGeometry(0.23, 0.23, 2.5, 8).scale(0.35, 1, 1); lad.rotateZ(-0.206); lad.translate(-3.07, -1.66, -3.26); add(lad);
    this.comp.splice(0, 4, ...c); this.key = ''; const [ge, ha, ca] = key.split(',').map(Number); this.pose(ge, ha, ca); this.apply(); const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setIndex(I); return new Mesh(g);
  }
  /** Lichtanteil 0..1 des Tages am Schiff (für Eigenleuchten) */
  static day(refLum: number) { const c = U.uSunColor.value; return clamp((c.r * 0.2126 + c.g * 0.7152 + c.b * 0.0722) / Math.max(1e-9, refLum) / 2, 0, 1); }
}
/** Netz an einer Ebene z (Schiffsachsen) in zwei Indexhälften teilen */
function splitZ(m: Mesh, z: number): [BufferGeometry, BufferGeometry] {
  m.updateWorldMatrix(true, false); const g = m.geometry, v = new Vector3(), a: number[] = [], b: number[] = [], ix = g.index!; for (let i = 0; i < ix.count; i += 3) { v.fromBufferAttribute(g.attributes.position as BufferAttribute, ix.getX(i)).applyMatrix4(m.matrixWorld); (v.z > z ? a : b).push(ix.getX(i), ix.getX(i + 1), ix.getX(i + 2)); }
  return [a, b].map((l) => { const n = new BufferGeometry(); for (const k in g.attributes) n.setAttribute(k, g.attributes[k]); n.setIndex(l); return n; }) as [BufferGeometry, BufferGeometry];
}
/** Bild vor dem Hochladen verkleinern (Grafikspeicher) */
export function shrink(t: Texture | null, max: number) { const im: any = t?.image; if (!t || !im?.width || im.width <= max) return; const h = Math.round((im.height * max) / im.width), c = new OffscreenCanvas(max, h), x = c.getContext('2d')!; x.imageSmoothingQuality = 'high'; x.drawImage(im, 0, 0, max, h); t.image = c.transferToImageBitmap(); im.close?.(); t.needsUpdate = true; }
const _o = new Vector3(), _y = new Vector3(0, 1, 0), _fwd = new Vector3(0, 0, -1), _m = new Matrix4(), _hq = new Quaternion(), _z = new Vector3(0, 0, 1), _v = new Vector3(), _w = new Vector3();
