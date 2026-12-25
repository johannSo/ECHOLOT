import { AnimationAction, AnimationMixer, Bone, BufferAttribute, BufferGeometry, CustomBlending, DstColorFactor, Group, LoopRepeat, Matrix4, Mesh, MeshStandardMaterial, Object3D, Quaternion, ShaderMaterial, SkinnedMesh, Vector2, Vector3, Vector4, ZeroFactor } from 'three';
import type { Game, GameSystem } from '../core/game';
import { Eva, JUMP_WINDUP } from '../game/eva';
import { clamp, damp, saturate, smoothstep } from '../core/math';

interface ClipInfo { duration: number; loop: boolean; speed?: number; launch_time?: number; turn_rate_deg?: number; press_times?: number[] }
const MICRO = 0.3, REST_ANKLE = 0.13, EYE_Y = 1.69, EYE_Z = -0.085, NECK_CUT = 1.45;
/** Zusammengesetzte Einmal-Abläufe */ const CHAIN: Record<string, string[]> = { kneel_scan: ['kneel_scan_in', 'kneel_scan', 'kneel_scan_out'] };
const TOE_REST = 0.04; const HOP_DOWN = 0.8125, HOP_LEN = 0.36, HOP_TIME = 0.45;
interface Leg { thigh: Bone; shin: Bone; foot: Bone; toe: Bone; lock: Vector3; dx: number; dz: number; locked: boolean; plant: number; off: number; n: Vector3; pos: Vector3 }

/** Mika im Raumanzug: Überblendung der Clips nach Tempo und Schwerkraft, Fuß-IK mit Haftpunkten, Blick, Blinzeln, Scanner.
 *  Knochen: Identität in Ruhelage, Blick −Z, rechts +X (tools/astronaut/skeleton.py). Alle Rechnungen im Figurenraum (Ursprung = Füße). */
/** gemeinsames Spiel: auf dem Rücken. Der Rucksack hält den Oberkörper hoch, Arme und Beine liegen locker daneben; e 0..1 */
export function layDown(B: Record<string, Object3D>, model: Object3D, e: number) { model.rotation.x += e * 1.58; model.position.y = 0.352 * e; /* flach auf dem Rucksack, Beine zum Boden */ rot(B.head as Bone, _x, 0.22 * e); rot(B.thigh_L as Bone, _x, 0.1 * e); rot(B.shin_L as Bone, _x, -0.8 * e); rot(B.thigh_R as Bone, _x, -0.15 * e); rot(B.thigh_R as Bone, _z, 0.1 * e); rot(B.shin_R as Bone, _x, -0.14 * e); rot(B.upperarm_L as Bone, _x, -0.35 * e); rot(B.upperarm_L as Bone, _z, -0.5 * e); rot(B.upperarm_R as Bone, _x, -0.3 * e); rot(B.upperarm_R as Bone, _z, 0.35 * e); model.updateMatrixWorld(true); }
export class Astronaut implements GameSystem {
  name = 'astronaut'; ready = false; readonly group = new Group(); /** Kopf gegen Ruhelage (x rechts, y oben, z vorwärts) */ readonly headDelta = new Vector3(); gaitWeight = 1;
  /** Freie Regie: Figur an wahrem Ort mit festem Clip (Zwischenszenen) */ stage: { clip: string; pos: Vector3; quat: Quaternion; t?: number } | null = null;
  private model!: Object3D; private mixer!: AnimationMixer; private act: Record<string, AnimationAction> = {}; private w: Record<string, number> = {}; private info: Record<string, ClipInfo> = {}; /** Bodenkontakt in den Clips (Phase) und Schrittlängen, aus clips.json */ private readonly K = { walkOn: 0.43, l1: 0.245, r0: 0.136, r1: 0.423, ws: 1.82, ls: 2.27 }; private b: Record<string, Bone> = {}; private legs: Leg[] = []; private loading: Promise<void> | null = null;
  private faceParts: Object3D[] = []; private morphs: { m: Mesh; i: number }[] = []; private gold: Object3D | null = null; private goldA = 0; private display: MeshStandardMaterial | null = null; private screen: MeshStandardMaterial | null = null; private hard: MeshStandardMaterial | null = null; private readonly cut = { value: 99 }; private lampN: Object3D[] = []; private eyes: Object3D | null = null; private scanner: Object3D | null = null; private tool: Object3D | null = null; private hasTether = false;
  private tIdle = 0; private tAir = 0; private tTurn = 0; private landT = 9; private landW = 0; private clipName: string | null = null; private clipT = 0; private pel = 0; private yawH = 0; private pitchH = 0; private lean = new Vector3(); private blink = 2; private sacT = 0; private readonly sac = new Vector3(); private scanW = 0; private readonly pend = new Vector3(); private readonly pendV = new Vector3(); private seen = false;
  constructor(private g: Game) { }
  init() { const g = this.g, load = () => void this.load(); this.group.visible = false; this.group.name = 'astronaut'; g.scene.add(this.group); g.events.on('touchdown', load); g.events.on('mode', (e) => { if (e.to === 'eva') load(); }); g.events.on('step', (e) => { if (e.kind === 'land' && e.foot === 'R') { this.landT = 0; this.landW = saturate(0.25 + e.power * 0.9); } }); }
  duration(name: string): number | undefined { const c = CHAIN[name]; if (c) return c.reduce((a, k) => a + (this.info[k]?.duration ?? 0), 0) || undefined; return this.info[name]?.duration; }
  load(): Promise<void> {
    return (this.loading ??= (async () => {
      const A = this.g.assets, low = this.g.settings.quality === 'niedrig'; try {
        const [gltf, clips] = await Promise.all([A.model(low ? 'astronaut/astronaut_lod1.glb' : 'astronaut/astronaut.glb'), A.json('astronaut/clips.json')]); this.info = clips.clips; const wm = clips.clips.walk_mars, lm = clips.clips.lope_moon, K = this.K; if (wm?.contacts) { K.walkOn = wm.contacts.left.up / wm.duration; K.ws = wm.stride; } if (lm?.contacts) { K.l1 = lm.contacts.left.up / lm.duration; K.r0 = lm.contacts.right.down / lm.duration; K.r1 = lm.contacts.right.up / lm.duration; K.ls = lm.stride; } const m = (this.model = gltf.scene); this.group.add(m, this.contactM); this.mixer = new AnimationMixer(m);
        for (const c of gltf.animations) { const a = this.mixer.clipAction(c); a.setLoop(LoopRepeat, Infinity); a.play(); a.setEffectiveWeight(0); a.paused = false; this.act[c.name] = a; this.w[c.name] = 0; }
        m.traverse((o: any) => { if (o.isBone) { this.b[o.name] = o; this.bones.push(o); this.saved.push({ p: o.position.clone(), q: o.quaternion.clone() }); } if (!o.isMesh) return; const mt = o.material as MeshStandardMaterial; o.castShadow = /^suit_(soft|hard)/.test(mt.name); o.receiveShadow = true; o.frustumCulled = false; if ((o as SkinnedMesh).isSkinnedMesh) (o as SkinnedMesh).normalizeSkinWeights?.(); this.dress(o, mt); });
        const L = (s: string): Leg => ({ thigh: this.b['thigh_' + s], shin: this.b['shin_' + s], foot: this.b['foot_' + s], toe: this.b['toe_' + s], dx: 0, dz: 0, lock: new Vector3(), locked: false, plant: 0, off: 0, n: new Vector3(0, 1, 0), pos: new Vector3() }); this.legs = [L('L'), L('R')]; this.eyes = m.getObjectByName('view_eyes') ?? null; this.gold = m.getObjectByName('visor_gold') ?? null; this.tool = m.getObjectByName('tool_R') ?? null; for (const s of ['L', 'R']) { const o = m.getObjectByName('lamp_' + s); if (o) this.lampN.push(o); } this.hasTether = !!this.b.tether_R;
        this.ready = true; const e = this.g.get<Eva>('eva'); if (e) e.footAt = (f, out) => this.footAt(f, out); void A.model('astronaut/scanner.glb').then((s) => { this.scanner = s.scene.clone(true); this.scanner.traverse((o: any) => { if (o.isMesh) { o.castShadow = o.receiveShadow = true; o.frustumCulled = false; if (/screen/.test(o.material.name)) this.screen = o.material; } }); this.scanner.visible = false; (this.tool ?? m).add(this.scanner); }).catch(() => { });
      } catch (e) { console.warn('Astronaut noch nicht verfügbar', e); this.loading = null; }
    })());
  }
  private dress(o: Mesh, mt: MeshStandardMaterial) {
    if (/^(face|eyes|visor)/.test(o.name) || /^(skin|eyes|visor)/.test(mt.name)) this.faceParts.push(o); const d = o.morphTargetDictionary, k = d?.blink; if (k !== undefined) this.morphs.push({ m: o, i: k });
    o.onBeforeShadow = (_r, _o, _c, sc: any) => { if (sc.right > 200) o.geometry.setDrawRange(0, 0); }; o.onAfterShadow = () => { o.geometry.setDrawRange(0, Infinity); }; // in der Fernkaskade kleiner als ein Texel
    if (/display/.test(mt.name)) { this.display = mt; return; } if (/visor_gold/.test(mt.name)) mt.envMapIntensity = 1.25; if (/visor_clear/.test(mt.name)) { mt.depthWrite = false; o.renderOrder = 12; } if (!/^suit_(soft|hard)/.test(mt.name)) return; if (/hard/.test(mt.name)) this.hard = mt;
    // Ich-Ansicht: alles oberhalb des Halsrings ausblenden (Schatten bleibt vollständig), dazu Kragen und Schultern dicht vor dem Auge: angeschnitten ragen sie sonst als Klingen ins Bild
    const sk = (o as SkinnedMesh).skeleton, deq = new Vector2(1, 0); if (sk) { sk.bones[0].updateWorldMatrix(true, false); const M = _m.multiplyMatrices(sk.bones[0].matrixWorld, sk.boneInverses[0]); deq.set(M.elements[5], M.elements[13]); } // Quantisierung der Netzdaten steckt in den Bindematrizen
    mt.onBeforeCompile = (s) => { s.uniforms.uCut = this.cut; s.uniforms.uDeq = { value: deq }; s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying float vBindY; uniform vec2 uDeq;').replace('#include <begin_vertex>', '#include <begin_vertex>\nvBindY=position.y*uDeq.x+uDeq.y;'); s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\nvarying float vBindY; uniform float uCut;').replace('#include <clipping_planes_fragment>', '#include <clipping_planes_fragment>\nif(vBindY>uCut||uCut<90.&&length(vViewPosition)<.36+.05*fract(52.98*fract(dot(gl_FragCoord.xy,vec2(.0671,.00584))))) discard;'); };
  }
  /** wahrer Fußpunkt (Ballen) */
  private footAt(f: 'L' | 'R', out: Vector3) { const e = this.g.get<Eva>('eva'), l = this.legs[f === 'L' ? 0 : 1]; if (!l?.foot || !this.group.visible || l.pos.lengthSq() < 1e-6) return; out.set(l.pos.x, 0, l.pos.z - 0.04).applyQuaternion(e.quat).add(e.pos); }

  // ---------- Pose ----------
  private want: Record<string, number> = {};
  /** wird von Eva.update vor der Kamera gerufen */
  animate(e: Eva, dt: number) {
    if (!this.ready) return; const W = this.want, G = e.gait, micro = e.grav < MICRO; for (const k in this.w) W[k] = 0; this.tIdle += dt; this.landT += dt; const clip = e.clip;
    if (clip !== this.clipName) { this.clipName = clip; this.clipT = 0; } else this.clipT += dt;
    let rate = 9; const air = e.state === 'air'; this.tAir = air ? this.tAir + dt : 0;
    if (clip) { const ch = CHAIN[clip]; let t = this.clipT, name = clip; if (ch) for (name of ch) { const d = this.info[name]?.duration ?? 0; if (t < d || name === ch[ch.length - 1]) break; t -= d; } if (this.act[name]) { W[name] = 1; this.time(name, t); } else W.idle = 1; if (ch && this.clipT > 0.3) rate = 60; }
    else if (e.state === 'ladder') { W.climb_ladder = 1; this.time('climb_ladder', G.phase * this.dur('climb_ladder')); rate = 40; }
    else if (e.jumpT >= 0) { W.jump_start = 1; const lt = this.info.jump_start?.launch_time ?? 0.67; this.time('jump_start', lt * (0.3 + 0.7 * (1 - e.jumpT / JUMP_WINDUP))); rate = 22; }
    else if (micro && (air ? !this.jumped : G.speed > 0.12)) W.hop_micro = 1;
    else if (air) { const k = smoothstep(0, 0.25, this.tAir); W.air = 1; if (this.tAir < 0.16) this.time('jump_start', Math.min(this.dur('jump_start'), (this.info.jump_start?.launch_time ?? 0.67) + this.tAir * 0.2)); rate = 7 + 6 * k; }
    else {
      const mv = G.move, tw = smoothstep(0.12, 0.5, Math.abs(e.turn)) * (1 - mv); W.walk_mars = mv * (1 - G.lope); W.lope_moon = mv * G.lope; W[e.turn > 0 ? 'turn_left' : 'turn_right'] = tw; W.idle = Math.max(0, 1 - mv - tw); const ld = this.dur('land'), lw = this.landW * (1 - smoothstep(0.35, 0.95, this.landT / ld)) * (1 - 0.75 * mv); if (this.landT < ld && lw > 0.01) { for (const k in W) W[k] *= 1 - lw; W.land = lw; this.time('land', this.landT); rate = 26; }
    }
    if (!air) this.jumped = e.jumpT >= 0; const back = e.backward ? 1 : 0; this.time('idle', this.tIdle); const ph = back ? 1 - G.phase : G.phase; this.time('walk_mars', warp(ph, G.right, 0.5) * this.dur('walk_mars')); this.time('lope_moon', warp(ph, G.right, this.K.r0) * this.dur('lope_moon')); this.time('hop_micro', G.phase * this.dur('hop_micro')); this.time('air', this.tAir); this.tTurn += (dt * Math.abs(e.turn)) / 1.047; this.time('turn_left', this.tTurn); this.time('turn_right', this.tTurn);
    let sum = 0; const k = 1 - Math.exp(-rate * dt); for (const n in this.w) { this.w[n] += ((W[n] ?? 0) - this.w[n]) * k; if (this.w[n] < 0.002 && !W[n]) this.w[n] = 0; sum += this.w[n]; } for (const n in this.act) this.act[n].setEffectiveWeight(sum > 0 ? this.w[n] / sum : n === 'idle' ? 1 : 0);
    this.pose(); this.layers(e, dt); this.feet(e, dt); this.group.quaternion.copy(e.quat); if (e.lie > 0) layDown(this.b, this.model!, e.lie * e.lie * (3 - 2 * e.lie));
    if (this.eyes) { _a.setFromMatrixPosition(this.eyes.matrixWorld); this.headDelta.set(_a.x * 0.8, clamp((_a.y - EYE_Y) * 0.85, -0.9, 0.3), clamp(-(_a.z - EYE_Z) * 0.8, -0.3, 0.6)); }
  }
  /** Der Mixer schreibt unveränderte Spuren nicht erneut: Zusatzdrehungen der letzten Runde deshalb erst zurücknehmen */
  private pose() { const B = this.bones, P = this.saved; for (let i = 0; i < B.length; i++) { B[i].quaternion.copy(P[i].q); B[i].position.copy(P[i].p); } this.mixer.update(0); for (let i = 0; i < B.length; i++) { P[i].q.copy(B[i].quaternion); P[i].p.copy(B[i].position); } }
  private readonly contactM = contactMesh(); private bones: Bone[] = []; private saved: { p: Vector3; q: Quaternion }[] = [];
  private jumped = false;
  private dur(n: string) { return this.info[n]?.duration ?? 1; }
  private time(n: string, t: number) { const a = this.act[n]; if (!a) return; const d = a.getClip().duration; a.time = this.info[n]?.loop ? ((t % d) + d) % d : clamp(t, 0, d - 1e-4); }

  /** Zusatzbewegungen über den Clips: Oberkörper in Blickrichtung, Neigung gegen Beschleunigung, Augen, Blinzeln, Leine */
  private layers(e: Eva, dt: number) {
    const b = this.b, inv = _q0.copy(e.quat).invert(), free = this.clipName || e.state === 'ladder' ? 0 : 1, f = _a.copy(e.fwd).applyQuaternion(inv), ya = Math.atan2(-f.x, -f.z), yaw = clamp(ya, -1.15, 1.15) * free * (e.backward ? 0.6 : 1) * (1 - smoothstep(1.7, 2.4, Math.abs(ya))); this.yawH = damp(this.yawH, yaw, 9, dt); this.pitchH = damp(this.pitchH, clamp(e.pitch, -0.8, 0.7) * free * (1 - smoothstep(1.7, 2.4, Math.abs(ya))), 9, dt);
    rot(b.spine, _y, this.yawH * 0.18); rot(b.chest, _y, this.yawH * 0.26); rot(b.chest, _x, this.pitchH * 0.16); rot(b.neck, _y, this.yawH * 0.24); rot(b.neck, _x, this.pitchH * 0.2); rot(b.head, _y, this.yawH * 0.26); rot(b.head, _x, this.pitchH * 0.34);
    const ac = _b.copy(e.accel).applyQuaternion(inv), s = 0.5 / (e.grav + 2.2), on = e.grounded ? 1 : 0.15; this.lean.x = damp(this.lean.x, clamp(ac.z * s, -0.26, 0.2) * on, 7, dt); this.lean.z = damp(this.lean.z, clamp(-ac.x * s, -0.2, 0.2) * on, 7, dt); rot(b.spine, _x, this.lean.x * 0.55); rot(b.spine, _z, this.lean.z * 0.55); this.model.rotation.set(this.lean.x * 0.45 - e.tilt, 0, this.lean.z * 0.45);
    rot(b.chest, _x, -0.006 * Math.sin(e.breathPhase * 6.283) * (1 + e.exertion));
    // Augen: kleine Sprünge, folgen dem Blick
    this.sacT -= dt; if (this.sacT < 0) { this.sacT = 0.7 + Math.random() * 2.2; this.sac.set((Math.random() - 0.5) * 0.09, (Math.random() - 0.5) * 0.2, 0); } for (const n of ['eye_L', 'eye_R']) if (b[n]) { rot(b[n], _y, clamp(yaw - this.yawH * 0.94, -0.35, 0.35) + this.sac.y); rot(b[n], _x, this.pitchH * 0.25 + this.sac.x); }
    this.blink -= dt; if (this.blink < -0.16) this.blink = 1.8 + Math.random() * 4.5; const bl = this.blink < 0 ? Math.sin((-this.blink / 0.16) * Math.PI) : 0; for (const m of this.morphs) m.m.morphTargetInfluences![m.i] = bl;
    // Sicherungsleine: gedämpftes Pendel, Frequenz ∝ √(g/l)
    if (this.hasTether) { const p = this.pend, v = this.pendV, w2 = (e.grav + 0.25) / 0.16, h = Math.min(dt, 0.033); v.x += (-p.x * w2 + ac.z * 2.6) * h; v.z += (-p.z * w2 - ac.x * 2.6) * h; v.multiplyScalar(Math.exp(-2.2 * h)); p.addScaledVector(v, h); p.x = clamp(p.x, -0.9, 0.9); p.z = clamp(p.z, -0.1, 0.8); rot(b.tether_R, _x, p.x); rot(b.tether_R, _z, p.z); }
  }
  /** Kontaktfenster des Fußes i (0 links) im laufenden Schritt, 1 = Clip sieht Bodenkontakt vor */
  private contact(i: number, e: Eva) {
    const K = this.K, G = e.gait, ph = e.backward ? 1 - G.phase : G.phase, on = (p: number, a: number, b: number) => (p >= a - 0.004 && p <= b ? 1 : 0), a = warp(ph, G.right, 0.5), l = warp(ph, G.right, K.r0), W = i ? on(a, 0.5, 0.5 + K.walkOn) : on(a, 0, K.walkOn), L = i ? on(l, K.r0, K.r1) : on(l, 0, K.l1);
    const m = (this.w.walk_mars ?? 0) + (this.w.lope_moon ?? 0); return m < 0.05 ? 1 : 1 - Math.min(1, m) + Math.min(1, m) * (W + (L - W) * G.lope);
  }
  /** Fuß-IK: der Ballen haftet in der Standphase (Ferse darf abrollen), Schrittweite wird dem echten Tempo angepasst, Becken folgt dem tieferen Fuß */
  private feet(e: Eva, dt: number) {
    const K = this.K, m = this.model, t = this.g.terrain, G = e.gait, hop = this.w.hop_micro ?? 0, hq = (G.phase - HOP_DOWN + 1) % 1, hs = (hq < HOP_LEN ? hq / HOP_LEN - 0.5 : 0.5 - smoothstep(0, 1, (hq - HOP_LEN) / (1 - HOP_LEN))) * Math.min(0.62, e.gait.speed * HOP_TIME) * hop * (e.backward ? -1 : 1); m.position.y = this.pel; this.group.matrixWorld.identity(); m.updateMatrixWorld(true); const ik = e.grounded && e.state !== 'ladder' && !!t; let low = 0, need = 0;
    const mv = Math.min(1, (this.w.walk_mars ?? 0) + (this.w.lope_moon ?? 0)), ratio = 1 + (clamp(G.stride / (K.ws + (K.ls - K.ws) * G.lope), 0.55, 1.45) - 1) * mv * G.move, mesh = e.floorSurface === 'metal' || e.floorSurface === 'rock'; if (ik) _q4.copy(e.quat).invert();
    for (let i = 0; i < 2; i++) {
      const l = this.legs[i], a = l.pos.setFromMatrixPosition(l.foot.matrixWorld), toe = _c.setFromMatrixPosition(l.toe.matrixWorld), h = Math.min(a.y - REST_ANKLE, toe.y - TOE_REST) - this.pel, p = ik ? (1 - smoothstep(0.03, 0.085, h)) * this.contact(i, e) : 0; l.plant = damp(l.plant, p, p > l.plant ? 45 : 22, dt); if (!ik) { l.locked = false; l.off = damp(l.off, 0, 12, dt); l.dx = damp(l.dx, 0, 12, dt); l.dz = damp(l.dz, 0, 12, dt); a.x += l.dx; a.z += l.dz + hs; continue; }
      const tx = toe.x - a.x, tz = toe.z - a.z; a.z = a.z * ratio + hs;
      // Haftpunkt: Ballen bleibt liegen, bis er im Clip abhebt oder zu weit weg ist
      if (p > 0.6) { if (!l.locked) { l.locked = true; l.lock.set(a.x + tx + l.dx, 0, a.z + tz + l.dz).applyQuaternion(e.quat).add(e.pos); } const b = _b.copy(l.lock).sub(e.pos).applyQuaternion(_q4), dx = b.x - a.x - tx, dz = b.z - a.z - tz; if (Math.hypot(dx, dz) > 0.3) l.locked = false; else { l.dx = dx; l.dz = dz; } } else l.locked = false;
      if (!l.locked) { l.dx = damp(l.dx, 0, 9, dt); l.dz = damp(l.dz, 0, 9, dt); } a.x += l.dx; a.z += l.dz;
      const T = _t.set(a.x + tx * 0.5, 0, a.z + tz * 0.5).applyQuaternion(e.quat).add(e.pos), d = mesh ? 0 : clamp(-t!.altitude(T) - e.visOff, -0.45, 0.45); l.off = damp(l.off, d, 24, dt); if (mesh) l.n.set(0, 1, 0); else { t!.normalAt(T, 0.16, _c).applyQuaternion(_q4); l.n.lerp(_c, 1 - Math.exp(-16 * dt)).normalize(); }
      a.y += l.off * Math.max(l.plant, 0.35) - this.pel; a.y = Math.max(a.y, l.off + REST_ANKLE - 0.012); low = Math.min(low, l.off * Math.max(l.plant, G.move < 0.2 ? 1 : 0));
      // Reicht das gestreckte Bein nicht, sinkt das Becken
      const hip = _p1.setFromMatrixPosition(l.thigh.matrixWorld), hx = a.x - hip.x, hz = a.z - hip.z, LL = 0.808; need = Math.max(need, (hip.y - this.pel - a.y - Math.sqrt(Math.max(0.09, LL * LL - hx * hx - hz * hz))) * smoothstep(0.3, 0.8, l.plant));
    }
    this.pel = damp(this.pel, ik ? Math.max(-0.34, Math.min(low, -need)) : 0, 14, dt); if (!ik && (e.state === 'ladder' || this.clipName)) return;
    for (const l of this.legs) {
      _q3.setFromRotationMatrix(l.foot.matrixWorld); if (_a.setFromMatrixPosition(l.foot.matrixWorld).distanceToSquared(l.pos) > 1e-7) { solve(l.thigh, l.shin, l.foot, l.pos, _pole.set(0, 0, -1)); setWorldQuat(l.foot, _q3); }
      if (l.plant > 0.02) { _q2.setFromUnitVectors(_y, l.n); _q1.identity().slerp(_q2, l.plant * 0.9); setWorldQuat(l.foot, _q3.premultiply(_q1)); }
    }
  }
  /** Scanner in der rechten Hand vor die Brust heben */
  private holdScanner(e: Eva, dt: number) {
    const on = !!this.g.get('scan')?.active && !e.clip && this.scanner ? 1 : 0; this.scanW = damp(this.scanW, on, on ? 7 : 5, dt); if (this.scanner) this.scanner.visible = this.scanW > 0.05 || !!e.clip?.startsWith('kneel_scan'); if (this.scanW < 0.02 || !this.tool || !this.b.upperarm_R) return; const w = this.scanW, h = this.b.hand_R; const first = e.view === 'first', p = this.pitchH;
    const a = _a.setFromMatrixPosition(h.matrixWorld); _b.set(first ? 0.15 : 0.13, (first ? 1.36 : 1.3) + 0.32 * p, (first ? -0.52 : -0.47) + 0.1 * Math.abs(p)).applyAxisAngle(_y, this.yawH * 0.7); a.lerp(_b, w); _q3.setFromRotationMatrix(h.matrixWorld); solve(this.b.upperarm_R, this.b.forearm_R, h, _t.copy(a), _pole.set(0.55, -0.8, 0.25)); _q2.setFromAxisAngle(_y, this.yawH * 0.8).multiply(_q1.setFromAxisAngle(_x, p * 0.8 + 0.12)).multiply(_q1.copy(this.tool.quaternion).invert()); _q3.slerp(_q2, w); setWorldQuat(h, _q3);
  }
  update(dt: number) { if (this.ready && this.stage && dt > 0) { const s = this.stage; for (const n in this.act) this.act[n].setEffectiveWeight(n === s.clip ? 1 : 0); s.t = (s.t ?? 0) + dt; this.time(s.clip, s.t); this.pose(); this.model.position.y = 0; this.model.rotation.set(0, 0, 0); } }
  late(dt: number) {
    const g = this.g, e = g.get<Eva>('eva'); if (!this.ready || !e) { this.group.visible = false; return; } const st = this.stage, on = !!st || (g.mode === 'eva' && e.active); this.group.visible = on; if (!on) return;
    const first = !st && e.view === 'first'; this.cut.value = first ? NECK_CUT : 99; for (const p of this.faceParts) p.visible = !first; if (st) { this.group.quaternion.copy(st.quat); g.world.place(this.group, st.pos); } else { _a.copy(e.pos).addScaledVector(e.up, e.visOff); g.world.place(this.group, _a); }
    { const u = (this.contactM.material as ShaderMaterial).uniforms, C = u.uC.value as Vector4[], N = u.uN.value as Vector3[], ok = !st && e.state !== 'ladder' && !!g.terrain; this.contactM.visible = ok; if (ok) { const h = e.grounded ? 0 : Math.max(0, g.terrain!.altitude(e.pos)), far = 1 / (1 + h * h * 14); this.legs.forEach((l, i) => { const lift = Math.max(0, l.pos.y - l.off - REST_ANKLE); C[i].set(l.pos.x, l.off - h, l.pos.z - 0.045, 0.62 * far / (1 + lift * lift * 90)); N[i].copy(l.n); }); C[2].set(0, (this.legs[0].off + this.legs[1].off) / 2 - h, 0, 0.3 * far); N[2].copy(this.legs[0].n).add(this.legs[1].n).normalize(); } }
    const L = g.pipeline.refLum; if (this.display) this.display.emissiveIntensity = L * 0.35; if (this.screen) this.screen.emissiveIntensity = L * 0.45; if (this.hard) { this.hard.emissive.setScalar(1); this.hard.emissiveIntensity = e.lamp ? L * 9 : 0; }
    if (this.gold) { this.goldA = damp(this.goldA, e.visor ? 1 : 0, 5, dt || 0.016); this.gold.rotation.x = (1 - this.goldA) * 1.75; if (this.goldA < 0.01 && !e.visor) this.gold.visible = false; }
    if (!st && e.view === 'third' && e.lamp && this.lampN.length === 2) { this.group.updateMatrixWorld(true); const dir = _f.copy(e.fwd).multiplyScalar(Math.cos(e.pitch * 0.8)).addScaledVector(e.up, Math.sin(e.pitch * 0.8) - 0.05); for (let i = 0; i < 2; i++) { const l = g.lamps[i]; l.position.setFromMatrixPosition(this.lampN[i].matrixWorld).addScaledVector(dir, 0.05); l.target.position.copy(l.position).addScaledVector(dir, 5); l.updateMatrixWorld(); l.target.updateMatrixWorld(); } }
  }
  /** nach Fuß-IK, vor der Kamera */
  arms(e: Eva, dt: number) { if (this.ready) { this.holdScanner(e, dt); this.holdLoad(e, dt); } }
  /** Last an der linken Hand (story/carry.ts), Ursprung = Griff, `userData.wide` = halbe Breite: seitlich getragen wie ein Koffer, Arm vom Bein abgespreizt */ cargo: Object3D | null = null; private loadOn: Object3D | null = null; private loadW = 0;
  private holdLoad(e: Eva, dt: number) {
    const L = this.cargo; if (L !== this.loadOn) { this.loadOn?.removeFromParent(); this.loadOn = L; if (L) this.group.add(L); } const on = L && !e.clip && e.state !== 'ladder' ? 1 : 0; this.loadW = damp(this.loadW, on, 8, dt); const h = this.b.hand_L, w = this.loadW; if (!L || !h || !this.b.upperarm_L) return; const G = e.gait, sw = Math.sin((G.phase + 0.25) * 6.283) * G.move;
    if (w > 0.02) { _q3.setFromRotationMatrix(h.matrixWorld); _a.setFromMatrixPosition(h.matrixWorld).lerp(_b.set(-0.2 - (L.userData.wide ?? 0.2), 0.88 + this.pel - 0.012 * Math.abs(sw), (e.view === 'first' ? -0.27 /* ein Blick nach unten zeigt die Last */ : -0.1) - 0.05 * sw), w); solve(this.b.upperarm_L, this.b.forearm_L, h, _t.copy(_a), _pole.set(-0.35, -0.2, 0.9)); _q2.setFromAxisAngle(_x, 0.12 * w).multiply(_q3); setWorldQuat(h, _q3.slerp(_q2, w)); }
    /* rechte Hand hängt locker daneben, statt etwas zu halten, das nicht da ist */ const v = w * (1 - Math.min(1, this.scanW * 4)) * (e.grounded ? 0.85 : 0.4), R = this.b.hand_R; if (v > 0.02 && R && this.b.upperarm_R) { _q3.setFromRotationMatrix(R.matrixWorld); _a.setFromMatrixPosition(R.matrixWorld).lerp(_b.set(0.3, 0.86 + this.pel, -0.05 + 0.13 * sw), v); solve(this.b.upperarm_R, this.b.forearm_R, R, _t.copy(_a), _pole.set(0.35, -0.2, 0.9)); setWorldQuat(R, _q3); }
    L.visible = e.state !== 'ladder'; L.position.setFromMatrixPosition(h.matrixWorld); L.position.y -= 0.085; L.quaternion.setFromAxisAngle(_x, clamp(this.pend.x * 0.3, -0.2, 0.2)).multiply(_q1.setFromAxisAngle(_z, clamp(this.pend.z * 0.3 - 0.03, -0.15, 0.15)));
  }
}
/** Kontaktschatten des Umgebungslichts unter Sohlen und Rumpf: drei weiche Flecken, multiplikativ, ein Aufruf */
export function contactMesh() {
  const g = new BufferGeometry(), P = new Float32Array(36), I: number[] = []; for (let i = 0; i < 3; i++) { P.set([-1, -1, i, 1, -1, i, 1, 1, i, -1, 1, i], i * 12); I.push(i * 4, i * 4 + 1, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 3); } g.setAttribute('position', new BufferAttribute(P, 3)); g.setIndex(I);
  const m = new ShaderMaterial({ transparent: true, depthWrite: false, blending: CustomBlending, blendSrc: DstColorFactor, blendDst: ZeroFactor, uniforms: { uC: { value: [new Vector4(), new Vector4(), new Vector4()] }, uN: { value: [new Vector3(0, 1, 0), new Vector3(0, 1, 0), new Vector3(0, 1, 0)] } },
    vertexShader: `uniform vec4 uC[3]; uniform vec3 uN[3]; varying vec2 vQ; varying float vA; void main(){ int i=int(position.z+.5); vec2 sz=i==2?vec2(.62,.52):vec2(.17,.27); vec3 n=uN[i], x=normalize(cross(vec3(0.,0.,1.),n)*-1.), z=cross(x,n); vQ=position.xy; vA=uC[i].w; vec3 p=uC[i].xyz+x*position.x*sz.x+z*position.y*sz.y+n*.01; vec4 w=modelMatrix*vec4(p,1.); gl_Position=projectionMatrix*viewMatrix*w; float d=length(w.xyz); gl_Position.z*=d/(d-min(d*.5,.05+.006*d)); }`,
    fragmentShader: `varying vec2 vQ; varying float vA; void main(){ float r=dot(vQ,vQ); if(r>1.) discard; float a=(1.-r)*(1.-r)*vA; gl_FragColor=vec4(vec3(1.-a),1.); }` }); m.side = 2;
  const o = new Mesh(g, m); o.frustumCulled = false; o.renderOrder = 7; o.name = 'kontaktschatten'; return o;
}
const _m = new Matrix4();
/** Clip-Phase so verziehen, dass der rechte Auftritt bei `to` statt `from` liegt */ export function warp(p: number, from: number, to: number) { return p < from ? (p / from) * to : to + ((p - from) / (1 - from)) * (1 - to); }
export function rot(b: Object3D | undefined, axis: Vector3, a: number) { if (b && a) b.quaternion.premultiply(_qr.setFromAxisAngle(axis, a)); }
/** Weltdrehung (Figurenraum) eines Knochens setzen */
export function setWorldQuat(b: Object3D, q: Quaternion) { _qp.setFromRotationMatrix(b.parent!.matrixWorld).invert(); b.quaternion.copy(_qp.multiply(q)); b.updateWorldMatrix(false, true); }
function turnWorld(b: Object3D, dq: Quaternion) { _qw.setFromRotationMatrix(b.matrixWorld).premultiply(dq); _qp.setFromRotationMatrix(b.parent!.matrixWorld).invert(); b.quaternion.copy(_qp.multiply(_qw)); b.updateWorldMatrix(false, true); }
/** Zwei-Knochen-IK: Beugung zuerst, dann Ausrichtung auf das Ziel; `pole` = Seite, zu der das Gelenk zeigt */
export function solve(A: Object3D, B: Object3D, C: Object3D, target: Vector3, pole: Vector3) {
  const a = _p1.setFromMatrixPosition(A.matrixWorld), b = _p2.setFromMatrixPosition(B.matrixWorld), c = _p3.setFromMatrixPosition(C.matrixWorld), la = a.distanceTo(b), lb = b.distanceTo(c), d = clamp(a.distanceTo(target), Math.abs(la - lb) + 0.02, (la + lb) * 0.998);
  _u.copy(b).sub(a).normalize(); _v.copy(c).sub(b).normalize(); const cur = Math.acos(clamp(_u.dot(_v), -1, 1)), want = Math.PI - Math.acos(clamp((la * la + lb * lb - d * d) / (2 * la * lb), -1, 1)); _n.crossVectors(_u, _v); if (_n.lengthSq() < 1e-5) _n.crossVectors(pole, _u).multiplyScalar(1); if (_n.lengthSq() < 1e-8) return; _n.normalize(); turnWorld(B, _qd.setFromAxisAngle(_n, want - cur));
  c.setFromMatrixPosition(C.matrixWorld); _u.copy(c).sub(a).normalize(); _v.copy(target).sub(a).normalize(); turnWorld(A, _qd.setFromUnitVectors(_u, _v));
}
const _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _t = new Vector3(), _f = new Vector3(), _pole = new Vector3(), _u = new Vector3(), _v = new Vector3(), _n = new Vector3(), _p1 = new Vector3(), _p2 = new Vector3(), _p3 = new Vector3(), _x = new Vector3(1, 0, 0), _y = new Vector3(0, 1, 0), _z = new Vector3(0, 0, 1), _q0 = new Quaternion(), _q1 = new Quaternion(), _q2 = new Quaternion(), _q3 = new Quaternion(), _q4 = new Quaternion(), _qr = new Quaternion(), _qp = new Quaternion(), _qw = new Quaternion(), _qd = new Quaternion();
