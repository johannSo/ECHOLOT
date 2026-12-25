import { BoxGeometry, CatmullRomCurve3, Group, Mesh, MeshStandardMaterial, Object3D, TubeGeometry, Vector3 } from 'three';
import type { Game } from '../../core/game';
import type { Place } from '../../world/places';
import { clamp, damp } from '../../core/math';
import { SiteBase } from './common';
import { IceMesh, iceMaterial, shadowRange } from './icekit';

/** Schollen: Ost, Nord, halbe Kanten, Drehung (Grad), Höhe, Kippung nach Ost und Süd */
const RAFTS = [[-150, 92, 42, 28, 24, 11, 0.02, -0.21], [-168, -78, 30, 46, -14, 8, 0.19, 0.04], [-106, 30, 11, 8, 40, 3.2, 0.26, -0.12], [-14, 122, 28, 19, -18, 7.5, 0.06, 0.27], [98, 62, 27, 36, 12, 6, -0.2, 0.06], [42, -116, 36, 21, 33, 8, 0.03, -0.26], [-99, -26, 6, 9, -20, 1.9, 0.27, 0.1], [74, -40, 9, 6, 60, 2.2, -0.28, 0.08], [-122, 4, 8, 5, 75, 2.4, 0.2, -0.25], [-70, 78, 12, 8, -40, 2.8, 0.1, 0.24],
  [-330, 60, 60, 44, 10, 19, 0.16, 0.05], [-290, 250, 70, 40, -30, 17, 0.1, 0.2], [-360, -160, 52, 70, 20, 20, 0.17, 0], [90, 300, 80, 46, 15, 15, 0, 0.22], [330, 120, 60, 80, -12, 18, -0.17, 0], [260, -210, 70, 50, 40, 17, -0.12, -0.14], [-60, -310, 84, 44, 8, 18, 0, -0.2], [-560, 120, 90, 70, 0, 30, 0.14, 0], [-620, -90, 70, 100, 30, 26, 0.12, 0.08]] as const;
const D = { x: -58, z: 1 }, FACE = Math.PI / 2; // Vorderseite des Gerüsts nach Osten, zum Landeplatz
/** Conamara Chaos, Europa: Lager der aufgegebenen Station. Die Tauchkapsel LOT hängt im Bohrgerüst über dem Schmelzschacht, dahinter geht Jupiter nie unter.
 *  api: openCapsule() Kuppel hoch, Licht an; capsuleGone(on) Kapsel fort, nur das Seil läuft in den Schacht.
 *  Zu mehreren (docs/CREW.md 6.2): spare(n) stellt n weitere Kapseln neben das Gerüst; Anker capsule_1 … capsule_3 (davor) und dicht_0 … dicht_3 (Dichtring); seat(i) = Platz darin; shut(i) Kuppel zu */
export default class Conamara extends SiteBase {
  private cap: Group | null = null; private capCol: Mesh | null = null; private dome: Group | null = null; private rope: Object3D | null = null; private gates: Object3D[] = []; private lit: { m: MeshStandardMaterial; k: number }[] = []; private open = false; private openK = 0; private gone = false; private on = 0;
  /** die übrigen Kapseln der Mannschaft */ private row: { cap: Group; dome: Group; col: Mesh }[] = []; private spares = 0; private closed = new Set<number>(); private domeK = [0, 0, 0, 0];
  constructor(g: Game, place: Place) { super(g, place); this.api = { openCapsule: () => { this.open = true; }, capsuleGone: (on = true) => { this.gone = on; if (on) this.open = false; else this.closed.clear(); this.apply(); }, spare: (n = 0) => { this.spares = n; this.apply(); }, shut: (i: number) => { this.closed.add(i); }, seat: (i: number) => { const o = i ? this.row[i - 1]?.cap : this.cap; if (!o || !this.ready) return null; const p = this.toLocalOf(o, 0, 0, 0), q = this.toLocalOf(o, 0, 0, -1); return { pos: this.toWorld(p.x, p.y, p.z), look: this.toWorld(q.x, q.y, q.z) }; } }; }
  private toLocalOf(o: Object3D, x: number, y: number, z: number) { return new Vector3(x, y, z).applyMatrix4(this.inRoot(o)); }

  async build() {
    const g = this.g, [camp, cap] = await Promise.all([this.model('props/lot_camp.glb'), this.model('props/capsule.glb')]); const N = (n: string) => camp.getObjectByName(n)!;
    // ---- Gerüst über dem Schacht: Füße auf der mittleren Höhe des Bodens ----
    let y = 0; for (let i = 0; i < 8; i++) { const a = i * 0.785 + 0.39; y += this.ground(D.x + Math.cos(a) * 4, D.z + Math.sin(a) * 4) / 8; } y -= 0.2; /* Füße ins Eis gedrückt: Steg bleibt unter Stufenhöhe */ const rig = new Group(); rig.name = 'geruest'; rig.position.set(D.x, y, D.z); rig.rotation.y = FACE; for (const n of ['derrick', 'gate_l', 'gate_r', 'collider_derrick']) { const o = N(n); rig.add(o); } this.root.add(rig); rig.updateMatrixWorld(true); this.gates = [N2(rig, 'gate_l'), N2(rig, 'gate_r')]; this.col(N2(rig, 'collider_derrick') as Mesh, 'metal');
    // ---- Kapsel: Vorderseite (−Z) zum Laufsteg; Kuppel an einem Scharnier oben ----
    cap.position.set(0, 1.66, 0); cap.rotation.y = Math.PI; rig.add(cap); this.cap = cap; const dome = new Group(); dome.position.set(0, 0.95, -0.24); cap.add(dome); for (const n of ['acrylic', 'acrylic_in']) { const o = cap.getObjectByName(n)!; o.position.sub(dome.position); dome.add(o); } this.dome = dome;
    cap.traverse((o) => { const m = o as Mesh; if (!m.isMesh) return; const mt = m.material as MeshStandardMaterial; if (/lamp_lens|screen/.test(mt.name)) { const c = this.own(mt.clone()); c.emissive.setRGB(...(/lens/.test(mt.name) ? [1, 0.93, 0.82] : [0.35, 0.75, 0.8]) as [number, number, number]); m.material = c; this.lit.push({ m: c, k: /lens/.test(mt.name) ? 7 : 0.9 }); } if (/acrylic/.test(mt.name)) { const c = this.own(mt.clone()); c.transparent = true; c.depthWrite = false; m.material = c; m.renderOrder = 9; } });
    cap.updateMatrixWorld(true); this.capCol = this.col(cap.getObjectByName('collider_capsule') as Mesh, 'metal');
    if (g.crew) this.others(cap);
    // unsichtbare Schranke um die Schachtöffnung, auch neben der Kapsel: niemand fällt 16 m tief
    this.rope = this.seil(rig);
    const lid = new Mesh(this.own(new BoxGeometry(3.4, 3.8, 3.4).translate(D.x, y - 0.1, D.z))); lid.visible = false; lid.name = 'schranke'; this.root.add(lid); this.solid(lid, 'metal');
    // ---- Station und Kleinteile ----
    const place = (n: string, x: number, z: number, rot: number, o: { tilt?: number; h?: number; rx?: number; rz?: number } = {}) => { const q = N(n); q.removeFromParent(); this.put(q, x, z, { rot, tilt: o.tilt ?? 0.8, h: o.h ?? 0, e: 1 }); if (o.rx) q.rotateX(o.rx); if (o.rz) q.rotateZ(o.rz); q.updateMatrixWorld(true); return q; };
    const sh = place('shelter', -73, -20, -0.55, { tilt: 0.3, h: -0.12, rz: 0.035 }), sc = N('collider_shelter') as Mesh; sc.position.copy(sh.position); sc.quaternion.copy(sh.quaternion); sc.updateMatrixWorld(true); this.root.add(sc); this.col(sc, 'metal');
    const small = [place('crate_a', -50.6, -6.2, 0.35), place('crate_b', -52.4, -8.1, 1.1), place('reel', -64.2, -6.4, 0.6, { h: -0.03 }), place('rtg', -88, -33, 0.4, { h: -0.03 }), place('dish', -65.5, -26.5, 2.2, { h: 0.52, rx: 1.15, rz: 0.3 })]; const c2 = small[0].clone(); this.put(c2, -66.6, -13.4, { rot: 1.9, tilt: 0.8, h: -0.02 }); c2.rotateZ(1.45); c2.position.y += 0.44; c2.updateMatrixWorld(true); small.push(c2);
    for (const o of small) { const m = o as Mesh; if (m.isMesh && o.name !== 'dish') { const c = new Mesh(this.own(boxOf(m).applyMatrix4(this.inRoot(m)))); c.visible = false; this.root.add(c); this.solid(c, 'metal'); } }
    this.shadow(rig); this.shadow(cap); this.shadow(sh); for (const o of small) this.shadow(o); dome.traverse((o) => { o.castShadow = o.receiveShadow = false; });
    // Kabel auf dem Eis: Wärmequelle → Station → Winde, eines ins Leere
    const cm = this.own(new MeshStandardMaterial({ color: 0x14151a, roughness: 0.6 })), co = this.own(new MeshStandardMaterial({ color: 0x8a3b0c, roughness: 0.6 })); this.kabel([[-88, -33], [-85, -30], [-81.5, -30.4], [-78, -26], [-75.4, -22.6], [-74.6, -20.4]], 0.02, cm); this.kabel([[-71.2, -18.6], [-69.6, -15], [-70.3, -10.5], [-67.6, -7], [-66.2, -3], [-63.4, 0.5], [-61.8, 1]], 0.017, cm); this.kabel([[-63.6, -6.6], [-62.2, -9.4], [-58.6, -10.2], [-56.9, -13.8], [-52, -15], [-47.5, -13.2], [-44, -16.6]], 0.014, co);
    // ---- Eis: gebrochene Schollen, Schutt an ihrem Fuß, aufgestellte Platten am Riss, wieder zugefrorene Trümmer dazwischen ----
    const near = new IceMesh(11), far = new IceMesh(23), chips = new IceMesh(37), /* Splitter ohne Schattenwurf */ r = near.r, nn = new Vector3(), D2 = Math.PI / 180;
    const free = (x: number, z: number, q: number) => Math.hypot(x, z) > 30 + q && Math.hypot(x - D.x, z - D.z) > 7.5 + q && Math.hypot(x + 73, z + 20) > 5 + q && !(x > D.x && x < 0 && Math.abs(z - (x / D.x) * D.z) < 6 + q) && Math.hypot(x + 60, z + 10) > 5 + q;
    // [Ost, Nord, halbe Kanten, Drehung, Höhe, Kippung Ost/Süd]
    const inside = (x: number, z: number, pad = 0) => RAFTS.some(([e, n, hx, hz, rot]) => { const w = rot * D2, dx = x - e, dz = -z - n, u = dx * Math.cos(w) - dz * Math.sin(w), v = dx * Math.sin(w) + dz * Math.cos(w); return (u / (hx + pad)) ** 2 + (v / (hz + pad)) ** 2 < 1; });
    for (const [e, n, hx, hz, rot, h, tx, tz] of RAFTS) { const d = Math.hypot(e, n), M = d < 230 ? near : far; let g = 0; for (let i = 0; i < 6; i++) { const a = i * 1.047; g += this.ground(e + Math.cos(a) * hx, -n + Math.sin(a) * hz) / 6; } const ring = M.raft({ x: e, z: -n, hx, hz, rot, h, y: g, tilt: [tx, tz], ground: (x, z) => this.ground(x, z), facet: d < 230 ? Math.max(1.2, h * 0.27) : h * 0.25, ridges: h > 5 ? Math.round(Math.min(hx, hz) / 3.5) : 2, deep: 3 + h * 0.3 });
      // abgestürzte Quader, die großen zuunterst an der Wand
      const N = Math.min(ring.length * 2, d < 230 ? 44 : 28); for (let i = 0; i < N; i++) { const q = ring[Math.floor(r() * ring.length)], z0 = h * (0.05 + 0.36 * r() ** 2.4), w = z0 * 0.3 + h * 0.9 * r() ** 2, x = q.x + q.nx * w + (r() - 0.5) * 3, z = q.z + q.nz * w + (r() - 0.5) * 3; if (free(x, z, z0)) (z0 < 0.7 ? chips : M).block(x, this.ground(x, z), z, z0, { tilt: 0.7, fresh: 0.35 + 0.5 * r(), cuts: z0 > 1.2 ? 6 : 4 }); } }
    // Riss: Platten, beim Aufreißen hochgestellt; zum Lager hin kleiner
    for (let i = 0; i < 150; i++) { const t = r() < 0.5 ? 1 : -1, n = (t > 0 ? 11 : 13) + 78 * r() ** 1.2, sd = r() < 0.5 ? -1 : 1, x = (t > 0 ? -50 : -51) + (n - 93) * (t > 0 ? 0.105 : 0.087) + sd * (4.2 + 4.5 * r() * r()), z = -t * n, z0 = 0.25 + 1.9 * r() ** 2.6 * Math.min(1, n / 30); if (free(x, z, z0) && !inside(x, z)) (z0 < 0.7 ? chips : near).block(x, this.ground(x, z), z, z0, { box: [1, 0.24 + 0.2 * r(), 0.6 + 0.3 * r()], tilt: 0.9, sink: 0.3, fresh: 0.5 + 0.5 * r(), cuts: 4 }); }
    // Matrix: Nester aus kantigen Brocken, halb eingefroren; dazwischen bleiben glatte Flächen
    for (let c = 0; c < 46; c++) { const a = r() * 6.283, q = 34 + 150 * Math.sqrt(r()), cx = Math.cos(a) * q - 28, cz = Math.sin(a) * q, m = 5 + Math.floor(12 * r()), sp = 2 + 7 * r(); for (let i = 0; i < m; i++) { const b = r() * 6.283, w = sp * Math.sqrt(r()), x = cx + Math.cos(b) * w, z = cz + Math.sin(b) * w, z0 = (0.25 + 2.0 * r() ** 3.2) * (0.6 + 0.8 * r()); if (free(x, z, z0) && !inside(x, z, 1) && this.normal(x, z, nn, 1.5).y > 0.86) (z0 < 0.7 ? chips : near).block(x, this.ground(x, z), z, z0, { sink: 0.34, fresh: 0.15 + 0.7 * r(), cuts: z0 > 1 ? 6 : 4 }); } }
    const mat = this.own(iceMaterial(this.T!, { old: [0.56, 0.61, 0.66], fresh: [0.33, 0.50, 0.64], frost: [0.64, 0.67, 0.70], stain: [0.30, 0.165, 0.10], k: [0.35, 0.6, 0.9, 0.12], glint: 1 }));
    for (const [M, name] of [[near, 'schollen'], [far, 'schollen_fern'], [chips, 'splitter']] as const) { const m = new Mesh(this.own(M.geometry()), mat); m.name = name; m.castShadow = M !== chips; m.receiveShadow = true; this.root.add(m); if (M !== chips) this.solid(m, 'ice'); if (M === far) shadowRange(m, 100, 1e9); }
    this.root.traverse((o) => { const m = o as Mesh; if (m.isMesh && m.castShadow && !/^schollen/.test(m.name)) shadowRange(m, 0, 200); });
    for (const [e, n, hx, hz] of RAFTS) this.clearRocks(e, -n, Math.max(hx, hz) * 0.9);
    this.clearRocks(0, 0, 28); this.clearRocks(D.x, D.z, 9); this.clearRocks(-73, -20, 5); this.clearRocks(-30, 0, 6);
    // ---- Anker ----
    this.setAnchor('landing', 0, 0); this.setAnchorAt('capsule', D.x + 2.28, y + 0.4, D.z); this.setAnchor('crack', -57, -16); this.setAnchorAt('dicht_0', D.x + 0.4, y + 2.5, D.z);
    this.apply(); this.openK = this.open ? 1 : 0;
  }
  clear() { super.clear(); this.cap = null; this.capCol = null; this.dome = null; this.row = []; this.rope = null; this.gates = []; this.lit = []; }

  /** Johanna hat mehr Kapseln bestellt, als sie brauchte: Sie stehen in einer Reihe auf dem Eis, die Kuppel zum Weg */
  private others(first: Group) {
    [[-53.6, 5.6, -0.2], [-49.4, 6.3, 0.08], [-45.2, 5.7, 0.24]].forEach(([x, z, rot], i) => {
      const cap = first.clone(true), y = this.ground(x, z) + 1.24; cap.name = 'kapsel_' + (i + 1); cap.position.set(x, y, z); cap.rotation.set(0, rot, 0); this.root.add(cap); cap.updateMatrixWorld(true); const dome = cap.children.find((o) => o.children.some((k) => k.name === 'acrylic')) as Group, col = this.col(cap.getObjectByName('collider_capsule') as Mesh, 'metal'); this.shadow(cap); dome.traverse((o) => { o.castShadow = o.receiveShadow = false; });
      this.row.push({ cap, dome, col }); this.clearRocks(x, z, 2.4); this.setAnchor('capsule_' + (i + 1), x - Math.sin(rot) * 2.2, z - Math.cos(rot) * 2.2, 0.4); this.setAnchorAt('dicht_' + (i + 1), x - Math.sin(rot) * 0.3, y + 0.9, z - Math.cos(rot) * 0.3);
    });
  }
  /** Lage in Schauplatzachsen (root kann schon gestellt sein) */
  private inRoot(o: Object3D) { this.root.updateMatrixWorld(true); return this.root.matrixWorld.clone().invert().multiply(o.matrixWorld); }
  private col(src: Mesh, surface: 'metal') { const c = new Mesh(this.own(src.geometry.clone().applyMatrix4(this.inRoot(src)))); src.visible = false; c.visible = false; c.name = src.name; this.root.add(c); this.solid(c, surface); return c; }
  /** Seil vom Gerüst in den Schacht (nur ohne Kapsel zu sehen) */
  private seil(rig: Group) { const c = new Mesh(this.own(new TubeGeometry(new CatmullRomCurve3([new Vector3(0, 3.1, 0), new Vector3(0, -2, 0), new Vector3(0, -15, 0)]), 6, 0.013, 6)), this.own(new MeshStandardMaterial({ color: 0x8a3b0c, roughness: 0.6 }))); c.visible = false; rig.add(c); return c; }
  private kabel(p: number[][], rad: number, m: MeshStandardMaterial) { const pts = p.map(([x, z]) => new Vector3(x, 0, z)), c = new CatmullRomCurve3(pts), n = Math.round(c.getLength() / 0.35), q = c.getSpacedPoints(n).map((v, i) => { v.x += 0.05 * Math.sin(i * 0.9); v.y = this.ground(v.x, v.z) + rad * 0.7; return v; }); const o = new Mesh(this.own(new TubeGeometry(new CatmullRomCurve3(q), n * 2, rad, 6)), m); o.castShadow = o.receiveShadow = true; this.root.add(o); }
  private apply() {
    if (!this.cap) return; this.cap.visible = !this.gone; if (this.rope) this.rope.visible = this.gone; const [a, b] = this.gates; if (a) { a.position.x = this.gone ? -1.62 : -0.72; b.position.x = this.gone ? 1.62 : 0.72; }
    const C = this.g.get('eva')?.colliders as Set<{ mesh: Mesh }> | undefined; if (C) { for (const c of [...C]) if (c.mesh === this.capCol) C.delete(c); } if (!this.gone && this.capCol) this.solid(this.capCol, 'metal'); if (this.gone) this.openK = 0; this.row.forEach((o, i) => { const on = !this.gone && i < this.spares; o.cap.visible = on; if (C) { for (const c of [...C]) if (c.mesh === o.col) C.delete(c); } if (on) this.solid(o.col, 'metal'); });
  }
  update(dt: number) {
    if (!this.dome) return; this.openK = clamp(this.openK + (this.open ? dt : -dt) / 2.6, 0, 1); const k = this.openK, e = k * k * (3 - 2 * k); this.dome.rotation.x = 1.25 * e; if (this.g.crew) { const shut = (i: number) => { const q = (this.domeK[i] = clamp(this.domeK[i] + (this.closed.has(i) ? dt : -dt) / 1.6, 0, 1)); return 1 - q * q * (3 - 2 * q); }; this.dome.rotation.x *= shut(0); this.row.forEach((o, i) => { o.dome.rotation.x = 1.25 * e * shut(i + 1); }); } this.on = damp(this.on, this.open ? 1 : 0.0, 3, dt); const L = this.g.pipeline.refLum; for (const l of this.lit) l.m.emissiveIntensity = L * l.k * (0.03 + 0.97 * this.on);
  }
}
const N2 = (g: Group, n: string) => g.getObjectByName(n)!;
/** Hülle eines Kleinteils als Hindernis */
function boxOf(m: Mesh) { m.geometry.computeBoundingBox(); const b = m.geometry.boundingBox!, s = b.getSize(new Vector3()), c = b.getCenter(new Vector3()); const g = new BoxGeometry(s.x, s.y, s.z); g.translate(c.x, c.y, c.z); return g; }
