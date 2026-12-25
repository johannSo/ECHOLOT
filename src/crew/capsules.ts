import { Group, Mesh, MeshStandardMaterial, Object3D, Quaternion, SphereGeometry, Vector3 } from 'three';
import type { CapsulesApi, CrewGame, Member, Slot } from './types'; import { FriendLight } from './lamps'; import { clamp, damp, lookQuat, saturate, smoothstep } from '../core/math'; import { LAYER, RY, STAGE } from '../entities/dive/layout'; import { waterize, W } from '../entities/dive/water'; import { LAMPS, type Cabin } from '../entities/dive/cabin';
/** Unter dieser Weite drängen sich Kapseln sanft auseinander, m */ const NEAR = 3.7; /** weiter weg schluckt das Wasser alles */ const SIGHT = 130;
interface One { root: Group; lens: MeshStandardMaterial; mark: MeshStandardMaterial; k: number; auto: number; aim: number; quat: Quaternion; p: Vector3; look: number }
/** Die Kapseln der anderen unter Europas Eis (docs/CREW.md 12): dasselbe Außenmodell wie die eigene in der Außensicht, mit Scheinwerfern, die wirklich Eis und Wrack treffen, Blasen im Kielwasser und ihren Druckwellen. Orte lokal = wahr - (0, RY, 0) */
export class Capsules implements CapsulesApi {
  name = 'capsules'; private ones = new Map<Slot, One>(); private from: Cabin | null = null; readonly light: FriendLight; private shells: { slot: Slot; p: Vector3; r: number }[] = []; private mid: Vector3 | null = null; private berth = new Vector3(); private wait = 0;
  constructor(readonly g: CrewGame) { this.light = new FriendLight(g, 6); }
  init() { const L = this.light; L.init(); L.u.uCone.value.set(0.752, 1); L.u.uTint.value.set(0.62, 0.96, 1); L.u.uAbs.value = W.uWExt.value; L.u.uAlb.value.set(0.42, 0.46, 0.46); L.u.uAir.value = 0.00095; this.g.crew.onEvent((from, kind) => { if (kind === 'sonar' && from !== this.g.crew.me) this.sonar(from); }); }
  at(slot: Slot): Object3D | null { const o = this.ones.get(slot); return o && o.k > 0 ? o.root : null; }
  private up: { slot: Slot; t: number; len: number } | null = null; lift(slot: Slot, seconds: number) { this.up = { slot, t: 0, len: seconds }; }
  get settled() { const D = this.g.get('dive'); return !this.mid || !D?.active || D.phase !== 'water' || _a.copy(D.pos).setY(D.pos.y - RY).distanceTo(this.berth) < 0.9; }
  /** Bogen vor der lesbaren Seite des Wracks, jeder an seinem Platz, von links nach rechts nach Nummer */
  arc(center: Vector3 | null, radius = 6) {
    const D = this.g.get('dive'); this.mid = center; if (!D) return; if (!center) { D.berth = null; return; } const c = _a.copy(center).setY(center.y - RY), M = this.g.crew.members.filter((m) => m.me || (!m.lost && m.body?.dive)).sort((a, b) => a.slot - b.slot), i = M.findIndex((m) => m.me), dx = STAGE.x - c.x, dz = STAGE.z - c.z, r = Math.max(radius, Math.hypot(dx, dz)), w = Math.atan2(dz, dx) + (i - (M.length - 1) / 2) * Math.min(0.5, 4.1 / r); D.berth = this.berth.set(c.x + Math.cos(w) * r, STAGE.y, c.z + Math.sin(w) * r);
  }
  ahead(from: Vector3, dir: Vector3, max: number): number { for (const m of this.g.crew.members) { const b = m.me ? null : m.body; if (!b || !this.wet(m)) continue; const l = _e.copy(b.pos).sub(from).length(); if (l > 1 && l < max + 1.2) { const n = Math.min(max, Math.max(1.5, l - 1.2)); max = n + (max - n) * smoothstep(0.94, 0.78, _e.dot(dir) / l); } } return max; }
  /** aus dem Schacht kommt jede von selbst ins Bild, das Eis verdeckt sie bis dahin */ private wet(m: Member) { const D = this.g.get('dive'), b = m.body; return !m.me && !m.lost && !!b?.dive && this.g.mode === 'dive' && D?.active && D.phase !== 'ascent' && b.pos.y - RY < 7; }
  private build() {
    const D = this.g.get('dive'), src: Cabin | undefined = D?.cabin; if (!src || !D.ready || !src.outside.children.length) { this.ones.clear(); this.from = null; return false; } if (this.from !== src) { this.ones.clear(); this.from = src; } return true;
  }
  private make(m: Member): One {
    const root = this.from!.outside.clone(true); let lens!: MeshStandardMaterial; root.traverse((o) => { const x = o as Mesh; if (!x.isMesh) return; x.castShadow = !/lens|acrylic|screen/.test((x.material as MeshStandardMaterial).name); x.receiveShadow = false; if ((x.material as MeshStandardMaterial).name === 'lamp_lens') x.material = lens ??= waterize((x.material as MeshStandardMaterial).clone(), { key: 'k_lamp_lens' }); });
    /* Positionslicht in der Farbe des Anzugs, oben auf der Kapsel: So erkennt man im Dunkeln, wer da fährt */ const mark = waterize(new MeshStandardMaterial({ name: 'positionslicht', color: 0x050505, roughness: 0.3 }), { key: 'positionslicht' }), q = new Mesh(new SphereGeometry(0.055, 12, 8), mark); mark.emissive.set(m.color); q.position.set(0, 1.62, 0.2); root.add(q); lens ??= mark;
    root.visible = false; root.traverse((o) => o.layers.set(LAYER)); this.g.get('dive').group.add(root); const o: One = { root, lens, mark, k: 0, auto: 1, aim: 13, quat: new Quaternion(), p: new Vector3(), look: 0 }; this.ones.set(m.slot, o); return o;
  }
  private sonar(from: Slot) { const m = this.g.crew.members.find((x) => x.slot === from); if (!m || !this.wet(m)) return; if (this.shells.length > 1) this.shells.shift(); this.shells.push({ slot: from, p: m.body!.pos.clone().setY(m.body!.pos.y - RY), r: 1 }); }

  update(dt: number) {
    const g = this.g, D = g.get('dive'); if (g.mode !== 'dive' || !D?.active) { this.shells.length = 0; for (const o of this.ones.values()) o.k = 0; return; } if (!this.build() || dt <= 0) return;
    if (this.mid && (this.wait -= dt) < 0) { this.wait = 1; this.arc(this.mid); } /* wer dazukommt oder geht, verschiebt den Bogen */
    for (const m of g.crew.members) {
      let o = this.ones.get(m.slot); const on = this.wet(m); if (!on) { /* taucht auf oder ist fort: Lichter aus, dann erst weg */ if (o && o.k > 0) { o.k = Math.max(0, o.k - dt * 0.8); o.p.y += dt * 1.5; } continue; } o ??= this.make(m); const b = m.body!, d = b.pos.distanceTo(D.pos); o.k = Math.min(1, o.k + dt * 0.9); o.p.copy(b.pos).setY(b.pos.y - RY); lookQuat(b.fwd, _y.set(0, 1, 0), _q); if (o.k < 0.05) o.quat.copy(_q); else o.quat.slerp(_q, 1 - Math.exp(-7 * dt));
      /* Lampen dimmen vor nahen Flächen wie die eigenen */ if ((o.look -= dt) < 0) { o.look = 0.25; o.aim = this.ahead(b.pos, b.fwd, D.clear(b.pos, b.fwd, 26)); const l = _a.copy(D.pos).sub(b.pos).length(); if (l > 1 && _a.dot(b.fwd) / l > 0.86) o.aim = Math.min(o.aim, Math.max(1.5, l - 1.2)); } o.auto = damp(o.auto, b.lamp ? clamp((o.aim / 13) ** 1.75, 0.035, 1) : 0, 1.8, dt);
      const v = b.vel.length(); if (v > 0.7 && Math.random() < dt * Math.min(9, 2.2 * v) && d < 60) { _a.set((Math.random() - 0.5) * 1.6, -0.9, 1.1).applyQuaternion(o.quat).add(o.p); D.bubbles.emit(_a.x, _a.y, _a.z, 0.007, 0.2); }
      /* Auftriebskörper stoßen sich ab. Genau aufeinander (alle kommen aus demselben Schacht): nach Nummer auseinander */ if (d < NEAR && D.phase === 'water') { _a.copy(D.pos).sub(b.pos); if (d < 0.6) { const w = g.crew.me * 1.571; _a.set(Math.cos(w), -0.1, Math.sin(w)); } _a.normalize(); D.vel.addScaledVector(_a, (NEAR - d) * 2.6 * dt); }
    }
    if (this.up && (this.up.t += dt) > this.up.len + 0.6) this.up = null;
    for (const s of this.shells) s.r += 48 * dt; while (this.shells.length && this.shells[0].r > 190) this.shells.shift();
  }
  late() {
    const g = this.g, D = g.get('dive'), L = this.light; L.clear(); if (g.mode !== 'dive' || !D?.active || !this.from) return; const cam = W.uCamL.value as Vector3, cine = !!g.get('story')?.cine;
    for (const m of g.crew.members) {
      const o = this.ones.get(m.slot); if (!o) continue; const d = o.p.distanceTo(cam), near = d < 1.6; o.root.visible = o.k > 0.02 && !near && d < SIGHT; if (!o.root.visible) continue; o.root.position.copy(o.p).sub(cam); o.root.quaternion.copy(o.quat);
      const U = this.up?.slot === m.slot ? smoothstep(0, 0.5, this.up.t) * smoothstep(this.up.len + 0.6, this.up.len, this.up.t) : 0, k = o.k * (cine ? 0.3 + 0.7 * U : 1), I = 520 * o.auto * k; o.lens.emissiveIntensity = 0.02 + 9 * saturate(o.auto * 3) * k; o.mark.emissiveIntensity = 1.6 * o.k * (0.55 + 0.45 * smoothstep(-0.2, 0.6, Math.sin(g.time * 2.1 + m.slot * 1.7))); if (d > 70) continue;
      _f.set(0, 0, -1).applyQuaternion(o.quat); _a.copy(LAMPS[0]).add(LAMPS[1]).multiplyScalar(0.5).applyQuaternion(o.quat).add(o.root.position); L.put(_a, _f, I); for (const p of LAMPS) L.glow(_b.copy(p).applyQuaternion(o.quat).add(o.root.position), _f, 2.2 * saturate(o.auto * 3) * k);
    }
    /* Druckwellen der anderen: Die zwei freien Schalen gehören sonst dem Wrack, wenn es erwacht */ if (W.uAwake.value <= 0) for (let i = 0; i < 2; i++) { const s = this.shells[i], C = W.uShellC.value[i]; if (!s) { C.setRGB(0, 0, 0); continue; } const q = Math.max(0, 1 - s.r / 190); C.setRGB(0.2, 0.85, 1.05).multiplyScalar(0.7 * q * q); W.uShell.value[i].set(s.p.x - cam.x, s.p.y - cam.y, s.p.z - cam.z, s.r); }
  }
}
const _a = new Vector3(), _e = new Vector3(), _b = new Vector3(), _f = new Vector3(), _y = new Vector3(), _q = new Quaternion();
