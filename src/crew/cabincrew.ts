import { BoxGeometry, BufferGeometry, Color, Group, Mesh, MeshStandardMaterial, Quaternion, Vector3 } from 'three'; import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js'; import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { CabinApi, CrewGame, Member, Slot } from './types'; import { Fig, kit, type Kit } from './figure'; import { clamp } from '../core/math'; import type { CockpitRig } from '../entities/cockpitScreens';
/** Augpunkte der vier Plätze vom Auge des Piloten aus, Schiffsachsen, in m; dazu, wie weit man den Kopf nach links und rechts dreht. Alle vier sitzen: Unter der Decke hinten sind nur 1,8 m Platz */
export const SEATS: readonly { eye: Vector3; left: number; right: number }[] = [{ eye: new Vector3(0, 0, 0), left: 2.7, right: 2.7 }, { eye: new Vector3(0.74, 0.02, 0.92), left: 2.3, right: 1.35 }, { eye: new Vector3(-0.74, 0.02, 0.92), left: 1.35, right: 2.3 }, { eye: new Vector3(0, 0.05, 1.27), left: 1.7, right: 1.7 }];
/** Griffe von Schubhebel und Knüppel, vom Auge des Piloten aus */ const HOLD: readonly [Vector3, Vector3] = [new Vector3(-0.4, -0.375, -0.19), new Vector3(0.41, -0.33, -0.2)]; /** verzurrter Ersatzanzug auf dem zweiten Platz, Achsen des Cockpits */ const SPARE = [0.55, 0.93, -0.81, -0.53, 0.62, 0.97];
interface One { fig: Fig; root: Group; seat: number; show: number; hold: [Vector3, Vector3]; eye: Vector3; head: Vector3; on: boolean }
/** Die anderen in der Kabine (docs/CREW.md 12): sitzen um einen herum, sehen dorthin, wohin ihr Kopf am Rumpf sieht, der Pilot hat die Hände an den Hebeln. Der eigene Blick wandert auf den eigenen Platz. Nur zu sehen, solange man in der Kabine sitzt */
export class CabinCrew implements CabinApi {
  name = 'cabincrew'; private kit: Kit | null = null; private ones = new Map<Slot, One>(); private seats: Mesh[] = []; private rig: CockpitRig | null = null; private off = new Vector3(); constructor(readonly g: CrewGame) { }
  init() { void kit(this.g, true).then((k) => { this.kit = k; }).catch(() => { /* figures.ts meldet es */ }); }
  /** Platz: Der Pilot vorn; wer dort zu Hause wäre, nimmt solange den Platz des Piloten. So rückt bei einem Tausch nur einer */
  seat(slot: Slot): number { const M = [...this.g.crew.members].filter((m) => !m.lost).sort((a, b) => a.slot - b.slot), home = M.findIndex((m) => m.slot === slot), p = M.findIndex((m) => m.station === 'pilot'); if (home < 0) return 3; return Math.min(3, p <= 0 ? (p < 0 ? home + (home < 3 ? 1 : 0) : home) : home === p ? 0 : home === 0 ? p : home); }
  eye(slot: Slot, out: Vector3): Vector3 { return out.copy(this.g.get('shipView')?.anchors.eye ?? this.g.get('flight').eye).add(SEATS[this.seat(slot)].eye); }
  /** Kopf eines Freundes in der Kabine, wahr; null = gerade nicht zu sehen */ head(slot: Slot, out: Vector3): Vector3 | null { const o = this.ones.get(slot), s = this.g.ship; return o?.on ? out.copy(this.eye(slot, out)).applyQuaternion(s.quat).add(this.g.get('shipView').pos) : null; }
  /** Ich sitze in der Kabine und sehe sie */ private get inside() { return !!this.g.get('shipView')?.cockpit?.root.visible; }

  update(dt: number) {
    const g = this.g, C = g.crew, fl = g.get('flight'), me = C.my, aboard = (g.mode === 'flight' || g.mode === 'cruise') && !me.body;
    if (!this.inside) { for (const o of this.ones.values()) o.on = false; return; } const S = SEATS[C.pilot ? 0 : this.seat(C.me)], v = g.view, h = fl.head;
    if (aboard && !C.pilot) { this.off.copy(S.eye).applyQuaternion(g.ship.quat); v.pos.add(this.off); const y = clamp(h.yaw, -S.right, S.left), p = clamp(h.pitch, -0.85, 1.1); if (y !== h.yaw || p !== h.pitch) { h.yaw = y; h.pitch = p; v.quat.copy(g.ship.quat).multiply(_q.setFromAxisAngle(_y, y)).multiply(_q.setFromAxisAngle(_x, p)); } }
    const K = this.kit, V = g.get('shipView'), rig = V.cockpit.rig; if (!K || !rig) return; if (rig !== this.rig) this.fit(rig);
    for (const m of C.members) {
      const on = !m.me && !m.lost && !m.body && !m.loading, s = this.seat(m.slot); let o = this.ones.get(m.slot); if (o && o.fig.who !== m.who) { o.fig.dispose(); o.root.removeFromParent(); this.ones.delete(m.slot); o = undefined; }
      if (!o) { if (!on) continue; o = this.make(m, K, rig); } if (s !== o.seat) { if (o.show <= 0 || !o.on) { o.seat = s; this.put(o); } else o.show = Math.max(0, o.show - dt * 4); } else o.show = clamp(o.show + (on ? dt * 2.2 : -dt * 2.8), 0, 1); o.on = on; if (o.show <= 0) continue; const still = m.gap >= 3;
      o.fig.far = o.root.position.distanceTo(S.eye); o.fig.sit(still ? 0 : m.aim.yaw, still ? -0.1 : m.aim.pitch, V.cockpit.felt, dt, o.seat === 0 ? o.hold : null);
    }
    for (const [k, o] of this.ones) if (!C.members.some((m) => m.slot === k)) { o.show = 0; o.on = false; }
    this.seats.forEach((q, i) => { let used = false; for (const o of this.ones.values()) used ||= o.seat === i + 1 && o.show > 0; q.visible = used; });
  }
  late(dt: number) { if (!this.inside) return; for (const m of this.g.crew.members) { const o = this.ones.get(m.slot); if (!o) continue; const G = o.fig.group; if (!(G.visible = o.show > 0)) continue; o.fig.suit.uCv.value = o.show; o.fig.late(dt, m.name, null, m.o2); } }
  private make(m: Member, K: Kit, rig: CockpitRig): One { const fig = new Fig(this.g, K, m.who, (x, suit) => rig.person(x, suit)), root = new Group(), eye = fig.eyes(new Vector3()); const o: One = { fig, root, seat: this.seat(m.slot), show: 0, hold: [HOLD[0].clone().add(eye), HOLD[1].clone().add(eye)], eye, head: new Vector3(), on: false }; root.add(fig.group); this.g.get('shipView').cockpit.root.add(root); this.put(o); this.ones.set(m.slot, o); return o; }
  private put(o: One) { o.root.position.copy(SEATS[o.seat].eye); o.fig.group.position.copy(o.eye).negate(); o.fig.reset(); }
  /** Kabine für mehrere: Der Ersatzanzug räumt den zweiten Platz, drei Klappsitze kommen dazu */
  private fit(rig: CockpitRig) {
    this.rig = rig; const c = rig.nodes.cabin_canvas as Mesh | undefined; if (c?.geometry?.index) { const G = (c.geometry = c.geometry.clone()), P = G.attributes.position, I = G.index!, keep: number[] = [], v = new Vector3(), B = SPARE; c.updateMatrix(); for (let i = 0; i < I.count; i += 3) { let n = 0; for (let k = 0; k < 3; k++) { v.fromBufferAttribute(P, I.getX(i + k)).applyMatrix4(c.matrix); if (v.x > B[0] && v.x < B[1] && v.y > B[2] && v.y < B[3] && v.z > B[4] && v.z < B[5]) n++; } if (n < 3) keep.push(I.getX(i), I.getX(i + 1), I.getX(i + 2)); } G.setIndex(keep); }
    const cloth = new MeshStandardMaterial({ color: new Color(0.075, 0.085, 0.09), roughness: 0.92 }), steel = new MeshStandardMaterial({ color: new Color(0.34, 0.34, 0.33), roughness: 0.45, metalness: 0.7 }); rig.person(cloth, false); rig.person(steel, false);
    /* Sitzfläche 0,78 m unter dem Auge, wie beim Piloten */ const box = (w: number, h: number, d: number, x: number, y: number, z: number, r = 0, rx = 0) => { const q: BufferGeometry = (r ? new RoundedBoxGeometry(w, h, d, 3, r) : new BoxGeometry(w, h, d)).toNonIndexed(); q.rotateX(rx); q.translate(x, y, z); return q; };
    const soft = mergeGeometries([box(0.42, 0.07, 0.4, 0, -0.835, -0.12, 0.03, 0.04), box(0.4, 0.52, 0.07, 0, -0.48, 0.17, 0.03, -0.1), box(0.045, 0.46, 0.012, -0.11, -0.44, 0.128, 0, -0.1), box(0.045, 0.46, 0.012, 0.11, -0.44, 0.128, 0, -0.1)])!, hard = mergeGeometries([box(0.44, 0.022, 0.42, 0, -0.878, -0.12), box(0.03, 0.72, 0.03, -0.2, -0.62, 0.215, 0, -0.1), box(0.03, 0.72, 0.03, 0.2, -0.62, 0.215, 0, -0.1), box(0.03, 0.035, 0.36, -0.2, -0.9, 0.0), box(0.03, 0.035, 0.36, 0.2, -0.9, 0.0), box(0.026, 0.46, 0.026, -0.2, -1.1, -0.02, 0, 0.62), box(0.026, 0.46, 0.026, 0.2, -1.1, -0.02, 0, 0.62)])!;
    const root = this.g.get('shipView').cockpit.root; for (let i = 1; i < 4; i++) { const q = new Mesh(soft, cloth), s = new Mesh(hard, steel); q.add(s); q.position.copy(SEATS[i].eye); q.castShadow = s.castShadow = false; q.receiveShadow = s.receiveShadow = true; q.visible = false; root.add(q); this.seats.push(q); }
  }
}
const _q = new Quaternion(), _x = new Vector3(1, 0, 0), _y = new Vector3(0, 1, 0);
