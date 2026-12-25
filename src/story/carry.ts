import { CatmullRomCurve3, CylinderGeometry, Group, Mesh, MeshStandardMaterial, Object3D, TubeGeometry, Vector3 } from 'three';
import type { Game } from '../core/game'; import type { Collider } from '../game/eva'; import { folder } from '../entities/antenna';
import { dirToLatLon, eastNorth, latLonToDir, lookQuat, smoothstep } from '../core/math';
/** Wurzelknoten aus props/horchposten.glb */ export type Prop = 'quelle' | 'antenne' | 'batterie';
/** Spielstand: Grad, Kurs (rad, 0 = Nord), wire = Kennung des Postens, zu dem ein Kabel führt */
interface Rec { n: Prop; body: string; lat: number; lon: number; h: number; wire?: string }
interface View { rec: Rec; root: Group; pos: Vector3; col: Collider; rock: { c: Vector3; r: number }; wire: Mesh | null; dead: boolean }
export const GLB = 'props/horchposten.glb'; const NEAR = 700, FAR = 900, SOCKET = new Vector3(0.13, 0.575, -0.25);
/** Griffpunkt, Nicken und Drehung in der linken Hand (die Antenne hängt zusammengelegt an ihrem Bügel, Kopf voraus und etwas tiefer); Halbmesser und Höhe des Hindernisses */
export const HOLD: Record<Prop, { grip: [number, number, number]; rx: number; ry: number; r: number; high: number }> = { quelle: { grip: [0, 0.703, 0], rx: 0, ry: Math.PI / 2, r: 0.25, high: 0.7 }, antenne: { grip: [0.085, 1.27, 0], rx: -1.68, ry: -Math.PI / 2, r: 0.3, high: 1.8 }, batterie: { grip: [0, 0.27, 0], rx: 0, ry: Math.PI / 2, r: 0.18, high: 0.28 } };
/** Getragenes und Abgestelltes der Handlung: eins hängt an der linken Hand, der Rest steht dort, wo es hingestellt wurde, und bleibt im Spielstand (`flags.props`) */
export class Carry {
  /** in der Hand */ held: Prop | null = null; private views = new Map<string, View>(); private acc = 0; private shown: Prop | null = null; /** Antenne klappt beim Aufnehmen zusammen (s) */ private fold: { set(k: number): void } | null = null; private foldT = 0; private cable: MeshStandardMaterial | null = null; private seen: unknown = null; private spot = new Map<string, { rec: Rec; T: unknown; p: Vector3 }>();
  constructor(private g: Game) { g.events.on('ref', () => this.clear()); g.events.on('post', (e: any) => { if (e?.kind === 'taken') this.cut(e.id); else if (e?.kind === 'moved') { if (e.alone) this.cut(e.id); else this.follow(e.id, e.from, e.pos); } }); }
  private get recs(): Record<string, Rec> { return ((this.g.get('story')?.flags ?? NONE).props ??= {}); }
  private get T(): any { const g = this.g; return g.terrain && g.surfaceId === g.world.ref.id ? g.terrain : null; }
  /** In die linke Hand nehmen; `id` = steht schon irgendwo und verschwindet dort */
  take(n: Prop, id?: string) { if (id) this.remove(id); this.held = n; this.g.events.emit('prop', { kind: 'take', n }); }
  /** Hand leer, ohne dass etwas stehen bleibt (z. B. weil daraus ein Posten wird) */
  drop() { this.held = null; }
  /** Abstellen: steht ab jetzt dort, auch nach dem Laden. face = wahrer Punkt, dem die Vorderseite zugewandt ist */
  stand(id: string, n: Prop, pos: Vector3, face?: Vector3 | null, wire?: string) {
    this.remove(id); if (this.held === n) this.held = null; const { lat, lon } = dirToLatLon(pos), { east, north } = eastNorth(_u.copy(pos).normalize()), d = _d.copy(face ?? pos).sub(pos); this.recs[id] = { n, body: this.g.world.ref.id, lat, lon, h: Math.atan2(d.dot(east), d.dot(north)), ...(wire ? { wire } : null) }; this.acc = 9; this.g.events.emit('prop', { kind: 'set', n, id, pos: pos.clone() });
  }
  has(id: string) { return !!this.recs[id]; }
  remove(id: string) { delete this.recs[id]; const v = this.views.get(id); if (v) this.unshow(id, v); }
  /** wahrer Fußpunkt, null auf einem anderen Körper; gehört diesem Objekt */
  at(id: string): Vector3 | null { const r = this.recs[id], T = this.T; if (!r || !T || r.body !== this.g.world.ref.id) return null; const c = this.spot.get(id); if (c && c.rec === r && c.T === T) return c.p; const p = latLonToDir(r.lat, r.lon); p.multiplyScalar(this.g.world.ref.R + T.heightAt(p)); this.spot.set(id, { rec: r, T, p }); return p; }
  /** Posten abgebaut: Kabel weg, bis wieder einer in Reichweite steht */
  private cut(post: string) { for (const v of this.views.values()) if (v.rec.wire === post && v.wire) { this.g.scene.remove(v.wire); v.wire.geometry.dispose(); v.wire = null; } }
  /** Posten musste dem Schiff ausweichen: Was an seinem Kabel hängt, steht wieder im selben Abstand daneben */
  private follow(post: string, from: Vector3, to: Vector3) { const r = this.recs; for (const id in r) { const q = r[id], p = q.wire === post ? this.at(id) : null; if (!p || p.distanceTo(from) > 40) continue; const n = p.clone().sub(from).add(to), { lat, lon } = dirToLatLon(n), v = this.views.get(id); r[id] = { ...q, lat, lon }; if (v) this.unshow(id, v); this.acc = 9; } }
  /** alles aus der Szene (Neustart, anderer Körper); der Spielstand bleibt */
  clear() { for (const [id, v] of [...this.views]) this.unshow(id, v); this.spot.clear(); }
  update(dt: number) {
    const g = this.g; if (this.held !== this.shown) this.hand(); if (this.fold) { this.foldT += dt; const k = Math.min(1, this.foldT / 0.8); this.fold.set(smoothstep(0, 1, k)); if (k >= 1) this.fold = null; } if ((this.acc += dt) < 0.4) return; this.acc = 0; const r = this.recs; if (r !== this.seen) { this.seen = r; this.clear(); }
    for (const [id, v] of [...this.views]) if (r[id] !== v.rec || v.pos.distanceTo(g.view.pos) > FAR) this.unshow(id, v); if (!this.T || g.mode === 'cruise') return;
    for (const id in r) { const p = this.at(id); if (!p || p.distanceTo(g.view.pos) > NEAR) continue; const v = this.views.get(id); if (!v) void this.show(id, r[id], p); else if (r[id].wire && !v.wire) this.lay(v); }
  }
  late() { for (const v of this.views.values()) { this.g.world.place(v.root, v.pos); if (v.wire) this.g.world.place(v.wire, v.pos); } }

  // ---------- Darstellung ----------
  private async node(n: Prop): Promise<Object3D | null> { try { const o = (await this.g.assets.model(GLB)).scene.getObjectByName(n); if (!o) return null; const c = o.clone(true); c.position.set(0, 0, 0); c.traverse((x) => { if ((x as Mesh).isMesh) x.castShadow = x.receiveShadow = true; }); return c; } catch (e) { console.warn('Traglast', e); return null; } }
  /** Last an die Figur geben: Ursprung = Griffpunkt */
  private hand() { const n = (this.shown = this.held), A = this.g.get('astronaut'); if (!A) return; A.cargo = null; this.fold = null; if (!n) return; void this.node(n).then((o) => { if (!o || this.held !== n) return; const H = HOLD[n], w = new Group(), t = new Group(); t.rotation.set(H.rx, H.ry, 0); o.position.set(-H.grip[0], -H.grip[1], -H.grip[2]); t.add(o); w.add(t); w.name = 'last_' + n; w.userData.wide = n === 'quelle' ? 0.24 : n === 'antenne' ? 0.14 : 0.13; if (n === 'antenne') { this.fold = folder(o); this.foldT = 0; this.fold.set(0); } A.cargo = w; }); }
  private async show(id: string, rec: Rec, pos: Vector3) {
    const g = this.g, H = HOLD[rec.n], root = new Group(), up = _u.copy(pos).normalize(), { east, north } = eastNorth(up), nrm = g.terrain!.normalAt(pos, 0.3, new Vector3()); lookQuat(north.multiplyScalar(Math.cos(rec.h)).addScaledVector(east, Math.sin(rec.h)), nrm, root.quaternion); root.name = 'prop_' + id; g.world.place(root, pos);
    const cyl = new Mesh(new CylinderGeometry(H.r, H.r, H.high, 8).translate(0, H.high / 2, 0)); cyl.visible = false; root.add(cyl); const v: View = { rec, root, pos, col: { mesh: cyl, origin: pos, surface: 'metal' }, rock: { c: pos, r: H.r + 0.2 }, wire: null, dead: false }; this.views.set(id, v); g.scene.add(root); g.get('eva')?.colliders.add(v.col); const R = g.get('rocks'); R?.exclude?.add(v.rock); R?.refresh?.(); const o = await this.node(rec.n); if (o && !v.dead) root.add(o);
  }
  /** Kabel lose über den Boden bis an den Fuß des Postens, sobald er steht */
  private lay(v: View) {
    const g = this.g, e = g.get('posts')?.at?.(v.rec.wire!) as Vector3 | null, T = this.T; if (!e || !T) return; const L = e.distanceTo(v.pos); if (L > 40 || L < 0.6) return; const R = g.world.ref.R, a = SOCKET.clone().applyQuaternion(v.root.quaternion), up = v.pos.clone().normalize(), f = _d.set(0, 0, -1).applyQuaternion(v.root.quaternion).clone(), end = e.clone().sub(v.pos), s = new Vector3().crossVectors(end, up).normalize(), P = [a, a.clone().addScaledVector(f, 0.1).addScaledVector(up, -0.05)], n = Math.max(6, Math.round(L * 2.2)), b = a.clone().addScaledVector(f, 0.24);
    for (let i = 0; i <= n; i++) { const k = i / n, p = b.clone().lerp(end, k * (1 - 0.16 / L)).addScaledVector(s, 0.24 * Math.sin(k * 7.5) * Math.sin(Math.PI * k) + 0.09 * Math.sin(k * 19 + 1) * Math.sin(Math.PI * k)).add(v.pos); p.normalize(); p.multiplyScalar(R + T.heightAt(p) + 0.013 + 0.03 * smoothstep(0.96, 1, k)); P.push(p.sub(v.pos)); }
    /* die Kurve schwingt am Knick unter dem Sockel sonst in den Boden */ const Q = new CatmullRomCurve3(P, false, 'centripetal').getPoints(n * 5); for (const p of Q) { _d.copy(p).add(v.pos); const h = R + T.heightAt(_d) + 0.02; if (_d.length() < h) p.copy(_d.setLength(h)).sub(v.pos); }
    this.cable ??= new MeshStandardMaterial({ color: 0x15161a, roughness: 0.62 }); const m = (v.wire = new Mesh(new TubeGeometry(new CatmullRomCurve3(Q, false, 'centripetal'), n * 5, 0.0125, 5), this.cable)); m.castShadow = m.receiveShadow = true; m.name = 'kabel'; g.world.place(m, v.pos); g.scene.add(m);
  }
  private unshow(id: string, v: View) { v.dead = true; this.views.delete(id); this.spot.delete(id); const g = this.g; g.scene.remove(v.root); v.col.mesh.geometry.dispose(); g.get('eva')?.colliders.delete(v.col); const R = g.get('rocks'); if (R?.exclude?.delete(v.rock)) R.refresh?.(); if (v.wire) { g.scene.remove(v.wire); v.wire.geometry.dispose(); } }
}
const NONE: Record<string, any> = {}, _u = new Vector3(), _d = new Vector3();
