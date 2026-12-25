import { Color, CustomBlending, DstColorFactor, InstancedMesh, Matrix4, Mesh, MeshStandardMaterial, Object3D, PlaneGeometry, Quaternion, ShaderMaterial, Vector3, ZeroFactor } from 'three';
import type { Game } from '../core/game';
import { clamp, damp, saturate, smoothstep } from '../core/math';
import { LOOKS } from '../world/looks'; import { NOISE_GLSL } from '../render/shared';
import { Assets } from '../render/assets'; import { DustRing } from '../render/ring'; import { Sparks } from '../render/sparks'; import { Tracks } from '../render/tracks';
import type { Eva } from '../game/eva'; import type { Prospector } from '../game/machines'; import { NUM } from '../game/machines';

const FILE = 'props/schuerfer.glb', FAR = 350, DEG = Math.PI / 180, WHEELS = ['rad_L1', 'rad_L2', 'rad_L3', 'rad_R1', 'rad_R2', 'rad_R3'], FEET = ['fuss_1', 'fuss_2', 'fuss_3', 'fuss_4'], LEAVES = [0, 1, 2, 3, 4, 5].map((i) => 'blatt_' + i);
interface Part { o: Object3D; p: Vector3; q: Quaternion }
/** Ein Modell in der Szene mit den Federn und Gelenken, die nur das Auge braucht */
interface View { x: Prospector; root: Object3D; body: Part; hammer: Part; horn: Part; wheels: Part[]; off: number[]; feet: Part[]; leaves: Part[]; batt: Object3D | null; inst: { m: InstancedMesh; nodes: Object3D[] }[]; lamp: MeshStandardMaterial; /** Blech mit Staubschicht */ skin: MeshStandardMaterial | null; lampAt: Object3D | null; contact: Mesh; /** Hub, Nicken, Rollen und ihre Geschwindigkeiten */ s: number[]; foot: number; open: number[]; sag: number; sagV: number; v: number; at: Vector3; way: number[]; mark: number[]; shots: number; bright: number }

/** Darstellung der Schürfer: Räder, Fahrwerk, Hammer, Füße, Trichter, Lampe, Staub, Funken, Strahl. Regeln stehen in game/machines.ts */
export class MachineFx {
  readonly dust: DustRing; readonly sparks: Sparks; readonly tracks: Tracks; private views = new Map<Prospector, View>(); private tpl: Object3D | null = null; private wait = 0; private loading = false; private time = 0; private readonly from = new Vector3(); private readonly to = new Vector3();
  constructor(private g: Game) { this.dust = new DustRing(g, NUM.ringV); this.sparks = new Sparks(g); this.tracks = new Tracks(g); g.events.on('scan:jam', () => { if (g.mode === 'eva') this.sparks.broke(); }); }

  // ---------- Stichworte aus den Regeln ----------
  /** Schlag n (1…3) */ blow(x: Prospector, n: number) { this.dust.blow(this.strike(x), n); const v = this.views.get(x); if (v) { v.s[3] += n === 3 ? 0.55 : 0.3; v.s[4] += (n === 3 ? 0.5 : 0.25) * (n & 1 ? 1 : -0.6); } }
  ring(x: Prospector) { this.dust.launch(this.strike(x)); }
  private strike(x: Prospector) { return _s.copy(x.pos).addScaledVector(x.fwd, STRIKE); }
  drop(x: Prospector) { const v = this.views.get(x); if (!v) return; this.g.scene.remove(v.root); v.lamp.dispose(); v.skin?.dispose(); (v.contact.material as ShaderMaterial).dispose(); for (const i of v.inst) i.m.dispose(); this.views.delete(x); if (!this.views.size && this.tpl) Assets.release(this.tpl); }

  // ---------- Modell ----------
  private load() { if (this.loading || this.tpl || this.wait > 0) return; this.loading = true; Promise.resolve(this.g.assets.model(FILE)).then((m: any) => { this.tpl = m.scene; }).catch(() => { this.wait = 12; }).finally(() => { this.loading = false; }); }
  private build(x: Prospector): View {
    const root = this.tpl!.clone(true), N = (n: string) => root.getObjectByName(n) ?? new Object3D(), P = (n: string): Part => { const o = N(n); return { o, p: o.position.clone(), q: o.quaternion.clone() }; }; root.name = 'schuerfer_' + x.id; let lamp!: MeshStandardMaterial, skin: MeshStandardMaterial | null = null;
    root.traverse((o) => { const m = o as Mesh; if (!m.isMesh) return; m.receiveShadow = true; m.castShadow = m.name === 'rumpf' || m.name === 'trichter' || m.name.startsWith('rad') || m.name.startsWith('blatt'); if ((m.material as any).name === 'lampe') { lamp = (m.material as MeshStandardMaterial).clone(); lamp.color.setRGB(0.1, 0.09, 0.08); /* dunkles Glas: in der Sonne bleibt sonst jede Farbe blass */ m.material = lamp; } else m.material = skin ??= dusty(m.material as MeshStandardMaterial); });
    // Füße hängen am Rumpf, damit sie sein Federn mitmachen
    root.updateMatrixWorld(true); for (const n of FEET) { const o = N(n), b = N('rumpf'); if (o.parent && o.parent !== b) b.attach(o); }
    const inst: View['inst'] = []; for (const names of [WHEELS.slice(0, 3), WHEELS.slice(3), FEET, LEAVES]) { const nodes = names.map(N), a = nodes[0] as Mesh; if (!a.isMesh) continue; const m = new InstancedMesh(a.geometry, a.material, nodes.length); m.frustumCulled = false; m.castShadow = a.castShadow; m.receiveShadow = true; for (const n of nodes) n.visible = false; root.add(m); inst.push({ m, nodes }); }
    const c = new Mesh(CONTACT_G, contact()); c.frustumCulled = false; c.renderOrder = 7; c.name = 'kontakt'; root.add(c);
    const v: View = { x, root, body: P('rumpf'), hammer: P('hammer'), horn: P('trichter'), wheels: WHEELS.map(P), off: [0, 0, 0, 0, 0, 0], feet: FEET.map(P), leaves: LEAVES.map(P), batt: root.getObjectByName('batterie') ?? null, inst, lamp: lamp ?? new MeshStandardMaterial(), skin, lampAt: root.getObjectByName('a_lampe') ?? null, contact: c, s: [0, 0, 0, 0, 0, 0], foot: x.phase === 'horcht' ? 1 : 0, open: [0, 0, 0, 0, 0, 0], sag: 0, sagV: 0, v: 0, at: new Vector3(1e99, 0, 0), way: [0, 0], mark: [x.way[0], x.way[1]], shots: 9, bright: 0 };
    if (x.off && x.dead > 5) { v.sag = SAG; v.open = LIMP.slice(); v.foot = 1; } this.g.scene.add(root); this.views.set(x, v); this.dust.warm(); this.sparks.warm(); this.tracks.warm(); return v;
  }

  // ---------- je Bild ----------
  late(dt: number, list: Map<string, Prospector>, active: Prospector | null) {
    const g = this.g; this.time += dt; this.wait -= dt; this.sparks.clear(); let any = false; for (const x of list.values()) { if (!x.placed) continue; const d = x.pos.distanceTo(g.view.pos), on = d < FAR; if (on) any = true; let v = this.views.get(x); if (!v) { if (!on || !this.tpl) continue; v = this.build(x); } v.root.visible = on; if (on) this.animate(v, dt, d); if ((x.phase === 'anker' || x.phase === 'horcht') && d < 60) this.dust.prepare(this.strike(x)); }
    if (any && !this.tpl) this.load(); const e = g.get<Eva>('eva'), gr = e?.grav ?? 1.62; this.dust.late(dt, gr); this.tracks.late(); this.beam(dt, active, e, gr);
  }
  private beam(dt: number, A: Prospector | null, e: Eva | undefined, gr: number) {
    const g = this.g, sc = g.get('scan'), foot = g.mode === 'eva' && !!e?.active, on = foot && !!A && !!sc?.active && !!sc.fight; if (foot && e) {
      const em = g.get('astronaut')?.scanner?.getObjectByName?.('scanner_emitter') as Object3D | undefined, v = g.view; if (em && g.get('astronaut').scanner.visible) { em.updateWorldMatrix(true, false); this.from.setFromMatrixPosition(em.matrixWorld); } else this.from.set(0.16, -0.24, -0.5).applyQuaternion(v.quat);
      if (on) { const hit = sc.current?.id === 'schuerfer_' + A!.id; if (hit) _t.copy(A!.horn()); else _t.copy(v.pos).addScaledVector(_d.set(0, 0, -1).applyQuaternion(v.quat), NUM.reach + 1.5); if (this.to.distanceToSquared(_t) > 400) this.to.copy(_t); else this.to.lerp(_t, 1 - Math.exp(-28 * dt)); this.sparks.glow(2, _t.copy(this.from).add(g.world.camera), BEAM, 1.6, 0.05);
        if (hit) { const k = A!.fill, q = 0.85 + 0.15 * Math.sin(this.time * 40); this.sparks.glow(1, A!.horn(), _c.copy(BEAM).lerp(WHITE, k * 0.6), (A!.open ? 0.8 + 1.1 * k : 0.3) * q, A!.open ? 0.12 + 0.2 * k : 0.08); } } }
    this.sparks.late(dt, e?.up ?? _y, gr, on, this.from, this.to, A?.lit ? A.fill : 0);
  }
  private animate(v: View, dt: number, dist: number) {
    const g = this.g, x = v.x, t = g.terrain; if (!t) return; v.root.quaternion.copy(x.quat); g.world.place(v.root, x.pos); const s = v.s, dead = x.off ? x.dead : -1, fresh = dead >= 0 && dead < 4, T = Math.min(dt, 0.05);
    // Räder: Weg geteilt durch Halbmesser, jedes Rad fährt sein eigenes Stück Boden nach
    if (v.at.distanceToSquared(x.pos) > 6e-4 || x.turn) { v.at.copy(x.pos); const R = t.R; v.wheels.forEach((w, i) => { _p.copy(w.p).setY(0).applyQuaternion(x.quat).add(x.pos); const l = _p.length(); v.off[i] = clamp(R + t.heightAt(_p) - l, -0.1, 0.1); }); }
    const jerk = x.o.fixed && x.phase === 'fahrt' && x.awake && x.t > 0.3 && x.t < 1.9 ? Math.max(0, Math.sin(x.t * 9)) * 0.05 : 0; for (let i = 0; i < 6; i++) { const w = v.wheels[i], sd = i < 3 ? 0 : 1; w.o.position.y = damp(w.o.position.y, w.p.y + v.off[i], 14, dt); w.o.quaternion.copy(w.q).multiply(_q.setFromAxisAngle(_x, -(x.way[sd] / RADIUS) - (i === 4 ? jerk * 3 * Math.sin(this.time * 7) : 0))); }
    for (let i = 0; i < 2; i++) { const m = x.way[i]; if (Math.abs(m - v.mark[i]) >= Tracks.step) { if (Math.abs(m - v.mark[i]) < 1 && dist < 70) { _p.set((i ? 1 : -1) * GAUGE, 0, 0.62).applyQuaternion(x.quat).add(x.pos); this.tracks.add(_p, x.fwd, m, 0.9); } v.mark[i] = m; } }
    // Rumpf: gefedert gegen Schläge, Anfahren und Bremsen; auf den Füßen steht er etwas höher
    const down = x.phase === 'anker' || x.phase === 'schlag' || (x.phase === 'horcht' && x.t < x.listen - 0.35) || x.off, was = v.foot; v.foot = clamp(v.foot + (down ? 1 : -1) * dt / 0.5, 0, 1); if (was < 0.8 && v.foot >= 0.8) s[3] += 0.12;
    const slump = dead >= 0 ? smoothstep(0.7, 1.3, dead) : 0, avg = (v.off[0] + v.off[1] + v.off[2] + v.off[3] + v.off[4] + v.off[5]) / 6, acc = dt > 0 ? (x.v - v.v) / Math.max(dt, 0.008) : 0; v.v = x.v; const goal = [avg + 0.022 * smoothstep(0.75, 1, v.foot) - 0.045 * slump, (v.off[0] + v.off[3] - v.off[2] - v.off[5]) * 0.25 + clamp(acc, -2, 2) * 0.014 - 0.03 * slump, (v.off[3] + v.off[4] + v.off[5] - v.off[0] - v.off[1] - v.off[2]) * 0.18 + 0.045 * slump];
    for (let i = 0; i < 3; i++) { s[i + 3] += ((goal[i] - s[i]) * 260 - s[i + 3] * 17) * T; s[i] = clamp(s[i] + s[i + 3] * T, -0.12, 0.12); } const buzz = x.plus > 0 && x.phase === 'horcht' ? 0.004 + 0.004 * Math.sin(this.time * 7) /* jemand hält sie fest: sie zerrt */ : x.lit ? 0.0035 * x.fill : fresh && dead < 1 ? 0.005 * (1 - dead) : 0; v.body.o.position.copy(v.body.p); v.body.o.position.y += s[0] + buzz * Math.sin(this.time * 211); v.body.o.quaternion.copy(v.body.q).multiply(_q.setFromAxisAngle(_x, s[1])).multiply(_q.setFromAxisAngle(_z, s[2] + buzz * Math.sin(this.time * 173)));
    (v.contact.material as ShaderMaterial).uniforms.uF.value = v.foot; const fy = 0.18 * smoothstep(0, 1, v.foot); for (const f of v.feet) f.o.position.y = f.p.y - fy - s[0]; v.hammer.o.position.y = v.hammer.p.y - this.hammer(x) - (x.phase === 'schlag' ? s[0] : 0);
    // Trichter: beim Horchen offen, unter dem Strahl flattern die Blätter, danach hängt er
    const yaw = -x.hornYaw, open = x.phase === 'horcht'; if (dead >= 0) { v.sagV += ((SAG - v.sag) * 46 - v.sagV * 5.5) * T * smoothstep(0.25, 0.6, dead); v.sag += v.sagV * T; } v.horn.o.quaternion.setFromAxisAngle(_y, yaw).multiply(_q.setFromAxisAngle(_x, v.sag + (open ? 0.05 * Math.sin(this.time * 1.7) : 0))).multiply(v.horn.q);
    for (let i = 0; i < 6; i++) { const to = x.off ? LIMP[i] : open ? (x.t > 0.045 * i ? 1 : 0) : 0; v.open[i] = x.off ? damp(v.open[i], to, 2.6, dt) : clamp(v.open[i] + (to > v.open[i] ? dt / 0.3 : -dt / 0.14), 0, 1); const k = v.open[i], e = x.off ? k : k * k * (3 - 2 * k) + 0.1 * Math.sin(k * Math.PI) * (open ? 1 : 0), fl = x.lit ? 0.02 + 0.09 * x.fill : fresh ? 0.12 * Math.max(0, 1 - dead * 1.3) : 0; const l = v.leaves[i]; l.o.quaternion.copy(l.q).multiply(_q.setFromAxisAngle(_x, 70 * DEG * e + fl * Math.sin(this.time * (61 + 7 * i) + i))); }
    if (v.batt) v.batt.visible = x.battery; this.lamp(v, dt, dead);
    // Funken beim Treffer, beim Abschalten drei Stöße
    if (dead < 0) { if (x.hits !== v.shots) { if (x.hits > v.shots) { this.sparks.burst(x.horn()); s[4] -= 0.5; } v.shots = x.hits; } } else if (dead < 4) { const n = dead < 0.32 ? 1 : dead < 0.8 ? 2 : 3; if (v.shots < 100) v.shots = 100; if (v.shots < 100 + n) { v.shots++; this.sparks.burst(x.horn()); if (v.shots === 103) this.dust.blow(this.strike(x), 4); } }
    v.root.updateMatrixWorld(true); _m.copy(v.root.matrixWorld).invert(); if (v.skin) { const u = v.skin.userData.dust, k = LOOKS[g.world.ref.style ?? 'ice'] ?? LOOKS.ice; u.uRootInv.value.copy(_m); u.uDust.value.setRGB(...k.tint).multiplyScalar(1.12); } for (const { m, nodes } of v.inst) { for (let i = 0; i < nodes.length; i++) m.setMatrixAt(i, _m2.multiplyMatrices(_m, nodes[i].matrixWorld)); m.instanceMatrix.needsUpdate = true; }
  }
  /** Hub des Hammers (m nach unten): zieht auf, fällt, prellt zurück */
  private hammer(x: Prospector): number { if (x.phase !== 'schlag') return x.phase === 'horcht' ? -0.02 * (1 - saturate(x.t / 0.3)) : 0; const B = NUM.blows; let y = 0; for (let i = 0; i < B.length; i++) { const u = x.t - B[i], A = i === B.length - 1 ? 0.35 : 0.33, up = i === B.length - 1 ? 0.045 : 0.03; if (u < -0.075) { y = -up * saturate((u + 0.075 + 0.14) / 0.14); break; } if (u < 0) { const k = 1 + u / 0.075; y = -up + (A + up) * k * k; break; } if (u < 0.12) { const k = u / 0.12; y = A * (1 - k) * (1 - k); if (i === B.length - 1 || x.t < B[i + 1] - 0.075) break; } } return y; }
  /** Orange: wach und gefährlich. Blau: horcht. Aus: tot */
  private lamp(v: View, dt: number, dead: number) {
    const x = v.x, t = this.time; let k = 0; const c = _c; if (x.off) { c.copy(ORANGE); k = dead < 1.4 ? (Math.sin(dead * 53) + Math.sin(dead * 31) > 0.1 ? 1.5 : 0.1) * (1 - dead / 1.4) : 0; } else if (x.phase === 'schlaf') { c.copy(ORANGE); k = (t % 2.8) < 0.16 ? 0.7 : 0; } else if (x.phase === 'horcht') { c.copy(BLUE); if (x.lit) k = 1.5 + 1.1 * x.fill * (0.5 + 0.5 * Math.sin(t * 47)); else k = 1.5 + 0.25 * Math.sin(t * 5); } else { c.copy(ORANGE); k = x.phase === 'schlag' ? 2.1 : x.phase === 'anker' ? (Math.sin(x.t * 38) > -0.2 ? 1.9 : 0.35) : 0.9; if (x.phase === 'fahrt' && x.t < 0) k *= x.mute ? 0.45 + 0.55 * Math.sin(t * 3.4) ** 2 /* wach, horcht herüber */ : Math.sin(t * 71) > 0 ? 1 : 0.2; }
    v.bright = damp(v.bright, k, 30, dt || 0.016); v.lamp.emissive.copy(c); v.lamp.emissiveIntensity = v.bright * 0.36 * this.g.pipeline.refLum; /* Die Bildkurve macht jede überstrahlte Farbe weiß: Das Glas bleibt unter dieser Grenze, Helligkeit zeigt der Hof */ if (v.lampAt && v.bright > 0.02) this.sparks.glow(0, _t.copy(LAMP).applyQuaternion(x.quat).add(x.pos), c, v.bright * 0.34, 0.22 + 0.12 * v.bright);
  }
}
/** Maße aus dem Modell (schuerfer.glb): Raddurchmesser, halbe Spur, Hammer vor der Mitte, Lampe */ const RADIUS = 0.2, GAUGE = 0.505, STRIKE = 0.275, LAMP = new Vector3(-0.315, 1.0, -0.335), SAG = -0.62, LIMP = [0.18, 0.5, 0.72, 0.85, 0.42, 0.26];
/** Neun Jahre Staub in der Farbe der Welt: dick auf allem, was nach oben zeigt, und unten, wo Räder und Hammer ihn hochwerfen. Höhe und Neigung im Rahmen der Maschine, das Korn sitzt fest auf dem Teil */
function dusty(src: MeshStandardMaterial): MeshStandardMaterial {
  const m = src.clone(), U = { uRootInv: { value: new Matrix4() }, uDust: { value: new Color() } }; m.userData.dust = U; m.onBeforeCompile = (s) => { Object.assign(s.uniforms, U);
    s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nuniform mat4 uRootInv; varying vec3 vDp,vDn,vDo;').replace('#include <project_vertex>', `#include <project_vertex>
 { mat4 dm=uRootInv*modelMatrix;
 #ifdef USE_INSTANCING
  dm=dm*instanceMatrix;
 #endif
  vDo=position; vDp=(dm*vec4(position,1.)).xyz; vDn=mat3(dm)*normal; }`);
    s.fragmentShader = s.fragmentShader.replace('#include <common>', `#include <common>\nuniform vec3 uDust; varying vec3 vDp,vDn,vDo; float dustK; ${NOISE_GLSL}`).replace('#include <color_fragment>', `#include <color_fragment>
 { float n=vn3(vDo*5.)*.5+vn3(vDo*17.)*.3+vn3(vDo*61.)*.2, up=smoothstep(.25,.95,normalize(vDn).y), low=1.-smoothstep(.12,.72,vDp.y+(n-.5)*.35);
  dustK=clamp(max(up*.92,low*.8)*smoothstep(.12,.5,n+.22*up+.15*low)+.30*n*n+.06,0.,.93); diffuseColor.rgb=mix(diffuseColor.rgb,uDust*(.86+.28*n),dustK); }`).replace('#include <roughnessmap_fragment>', '#include <roughnessmap_fragment>\n roughnessFactor=mix(roughnessFactor,.97,dustK);').replace('#include <metalnessmap_fragment>', '#include <metalnessmap_fragment>\n metalnessFactor*=1.-dustK;'); }; m.customProgramCacheKey = () => 'schuerferstaub'; return m;
}
/** Umgebungsverdeckung am Boden: Räder, Füße und der Bauch der Maschine (multipliziert das Gelände wie bei der Figur) */
const CONTACT_G = new PlaneGeometry(2.2, 2.8).rotateX(-Math.PI / 2), contact = () => new ShaderMaterial({ transparent: true, depthWrite: false, blending: CustomBlending, blendSrc: DstColorFactor, blendDst: ZeroFactor, uniforms: { uF: { value: 0 } }, vertexShader: `varying vec2 vP; void main(){ vP=position.xz; vec4 w=modelMatrix*vec4(position+vec3(0.,.01,0.),1.); gl_Position=projectionMatrix*viewMatrix*w; float d=length(w.xyz); gl_Position.z*=d/(d-min(d*.5,.10+.006*d)); }`, fragmentShader: `varying vec2 vP; uniform float uF; float el(vec2 p, vec2 c, vec2 r){ vec2 q=(p-c)/r; return exp(-dot(q,q)); }
void main(){ vec2 a=vec2(abs(vP.x),vP.y); float o=el(a,vec2(.505,-.58),vec2(.13,.17))+el(a,vec2(.505,.03),vec2(.13,.17))+el(a,vec2(.505,.62),vec2(.13,.17)); o=min(o,1.)*.72; o=max(o,uF*.6*max(el(a,vec2(.245,-.665),vec2(.12)),el(a,vec2(.255,.715),vec2(.12)))); vec2 b=max(abs(vP)-vec2(.36,.62),0.); float s=.42*exp(-dot(b,b)/.075); gl_FragColor=vec4(vec3((1.-o)*(1.-s)),1.); }` });
const ORANGE = new Color(1, 0.15, 0), BLUE = new Color(0, 0.14, 1), BEAM = new Color(0.32, 0.86, 1), WHITE = new Color(1, 1, 1);
const _x = new Vector3(1, 0, 0), _y = new Vector3(0, 1, 0), _z = new Vector3(0, 0, 1), _p = new Vector3(), _s = new Vector3(), _t = new Vector3(), _d = new Vector3(), _c = new Color(), _q = new Quaternion(), _m = new Matrix4(), _m2 = new Matrix4();
