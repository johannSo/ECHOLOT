import { Group, Mesh, Object3D, Quaternion, Vector3 } from 'three';
import type { Game } from '../core/game'; import { eastNorth, lookQuat } from '../core/math';
/** Einzelstück aus einem Modell, das eine Etappe ins Gelände legt (die umgefallene Antenne). Lädt nach, hält den Platz von Geröll frei und verschwindet mit der Etappe. Der Vektor aus `pos` bleibt beim Aufrufer. */
export class Prop {
  private group = new Group(); private rock: { c: Vector3; r: number } | null = null; private dead = false; private at = new Vector3(1e99, 0, 0); private q = new Quaternion(); shown = true;
  /** heading: Kurs (rad); lie: Zusatzdrehung im Modell; up: Höhe des Ursprungs über dem Boden */
  constructor(private g: Game, glb: string, node: string, private pos: () => Vector3 | null, private o: { heading?: number; lie?: Quaternion; up?: number; clear?: number } = {}) {
    this.group.name = 'fund_' + node; this.group.visible = false; g.assets.model(glb).then(async (m) => { const s = m.scene.getObjectByName(node); if (!s || this.dead) return; const c: Object3D = s.clone(true); c.position.set(0, 0, 0); c.traverse((x) => { if ((x as Mesh).isMesh) x.castShadow = x.receiveShadow = true; }); await g.renderer?.compileAsync?.(c, g.camera, g.scene).catch(() => { }); if (this.dead) return; this.group.add(c); g.scene.add(this.group); }, (e) => console.warn('Fundstück', node, e));
  }
  late() {
    const p = this.shown ? this.pos() : null, g = this.g; this.group.visible = !!p; if (!p) return; if (p.distanceToSquared(this.at) > 1e-4) { this.at.copy(p); _u.copy(p).normalize(); if (g.terrain) g.terrain.normalAt(p, 1, _n); else _n.copy(_u); const { east, north } = eastNorth(_u, _e, _f), h = this.o.heading ?? 0; _d.copy(north).multiplyScalar(Math.cos(h)).addScaledVector(east, Math.sin(h)); lookQuat(_d, _n, this.q); this.group.quaternion.copy(this.q); if (this.o.lie) this.group.quaternion.multiply(this.o.lie); this.free(); const R = g.get('rocks'); if (R?.exclude) { this.rock = { c: p.clone(), r: this.o.clear ?? 1.4 }; R.exclude.add(this.rock); R.refresh?.(); } }
    _d.set(0, this.o.up ?? 0, 0).applyQuaternion(this.q).add(p); g.world.place(this.group, _d);
  }
  private free() { if (!this.rock) return; const R = this.g.get('rocks'); R?.exclude?.delete(this.rock); R?.refresh?.(); this.rock = null; }
  dispose() { this.dead = true; this.free(); this.g.scene.remove(this.group); }
}
const _u = new Vector3(), _n = new Vector3(), _e = new Vector3(), _f = new Vector3(), _d = new Vector3();
