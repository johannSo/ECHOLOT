import { BufferAttribute, BufferGeometry, Color, CylinderGeometry, DoubleSide, Group, Line3, Material, Matrix4, Mesh, Object3D, Quaternion, Ray, ShaderMaterial, SphereGeometry, Texture, Vector3 } from 'three';
import { MeshBVH } from 'three-mesh-bvh';
import type { Game, GameSystem } from '../core/game';
import type { Collider } from './eva';
import type { Source } from './receiver';
import { BODY } from '../world/bodies'; import { PLACES } from '../world/places'; import { clamp, damp, dirToLatLon, eastNorth, latLonToDir, lookQuat, smoothstep } from '../core/math'; import { L } from '../core/i18n'; import { pulse } from '../entities/creatures/rhythm'; import { foldAntenna } from '../entities/antenna';
export type PostKind = 'antenne' | 'posten' | 'mast';
export interface PlaceOpts { id: string; body: string; kind: PostKind; best: () => Vector3 | null; accept?: number; src?: { voices: number; tone?: boolean } }
export interface Placing { readonly id: string; readonly kind: PostKind; done: boolean; level: number; word: string | null; /** zu nah am Schiff: keine Vorschau, der Grund steht beim Horcher */ close: boolean; readonly pos: Vector3; cancel(): void }
/** Spielstand: lat/lon Grad, h Kurs (rad, 0 = Nord), y Höhe über dem Gelände, wenn er auf Firn oder Eis eines Schauplatzes steht. Ohne lat: geschenkt, Platz wird beim nächsten Besuch gesucht */
interface Rec { body: string; lat?: number; lon?: number; h?: number; y?: number; k?: PostKind }
interface View { id: string; rec: Rec; pos: Vector3; group: Group; body: Object3D; col: Collider; rock: { c: Vector3; r: number }; lamp: ShaderMaterial | null; own: Material[]; /** Aufbau 0..1 */ t: number; dir: 1 | -1; /** Kippen (Sturm), wahre Achsen */ tilt: Quaternion | null; lift: number; q: Quaternion; model: Object3D | null; /** Netze während des Aufbaus: eigene Punkte, Ruhelage */ bend: { mesh: Mesh; geo: BufferGeometry; rest: BufferGeometry; p: BufferAttribute; r: Float32Array }[] }
interface Solid { c: Collider; bvh: MeshBVH; m: Matrix4; inv: Matrix4; scale: number; mid: Vector3; r: number; x: number; y: number; z: number; ref: string }
interface Spot { key: string; c: Vector3; ship: Vector3; n: number; p: Vector3 | null }
/** Maße je Bauart: Fußkreis, größte Neigung (tan), Höhe, Hüllradius, Abstand der Vorschau, Aufbauzeit */
const KIND: Record<PostKind, { foot: number; slope: number; high: number; rad: number; dist: number; build: number }> = { antenne: { foot: 0.4, slope: 0.21, high: 2, rad: 0.3, dist: 3, build: 1.6 }, posten: { foot: 0.62, slope: 0.21, high: 2.2, rad: 0.42, dist: 3.2, build: 1.6 }, mast: { foot: 0.5, slope: 0.13, high: 5.5, rad: 0.36, dist: 4.4, build: 1.9 } };
const TOTAL = ['moon', 'mercury', 'mars', 'io', 'europa', 'ganymede', 'callisto', 'enceladus', 'titan', 'miranda', 'triton'], SHIP = 14, ROUGH = 0.09, HOLD = 1.2, NEAR = 700, FAR = 900, GLB = 'props/horchposten.glb';
/** Horchposten nach Gehör aufstellen. Vertrag: docs/ACTION.md */
export class Posts implements GameSystem {
  name = 'posts'; placing: Placing | null = null; readonly total = TOTAL.length;
  private s: Session | null = null; private views = new Map<string, View>(); private acc = 0; private solids = new Map<Collider, Solid>(); private near: Solid[] = []; private mine = new Set<Collider>(); private spots: Spot[] = []; private where = new Map<string, { rec: Rec; lat: number; T: unknown; p: Vector3 }>(); private ghost: { k: PostKind; group: Group; mat: ShaderMaterial; deep: ShaderMaterial } | null = null; private making: PostKind | null = null; /** fertig übersetzter Posten für das laufende Aufstellen: steht im selben Bild, in dem die Vorschau verschwindet */ private spare: { k: PostKind; o: Object3D } | null = null; private free = false; private aim: Vector3 | null = null; /** freigehaltene Plätze: Geröll kehrt erst zurück, wenn niemand mehr hinsieht */ private kept: { c: Vector3; r: number }[] = [];
  private readonly U = { uExp: { value: null as Texture | null }, uRef: { value: 1 } };
  constructor(private g: Game) { }
  init() {
    const g = this.g, e = g.events, it = g.get('interact'); it?.add({ id: 'post_place', pos: () => (this.s && this.s.word === null ? this.s.hand : null), radius: 7, anywhere: true, hold: HOLD, modes: ['eva'], label: () => (this.s ? SETUP[this.s.kind]() : ''), enabled: () => !!this.s?.live && !g.get('eva')?.locked, use: () => this.put() });
    it?.add({ id: 'post_take', pos: () => this.reachable()?.hand ?? null, radius: 3.2, hold: HOLD, modes: ['eva'], label: () => L('Horchposten abbauen', 'Take down the listening post'), enabled: () => !this.s?.live && this.story?.done === true && !g.get('eva')?.locked, use: () => { const v = this.reachable(); if (v) { this.take(v.v.id); this.offer(v.v.rec.body); } } });
    e.on('eva:exit', () => { const b = g.world.ref; if (this.story?.done && b.landable) this.offer(b.id); }); e.on('eva:enter', () => { if (this.free) this.s?.cancel(); }); e.on('mode', (m) => { if (m?.to === 'cruise' && this.free) this.s?.cancel(); }); e.on('touchdown', () => this.aside());
  }
  onRef() { for (const v of [...this.views.values()]) this.drop(v); this.release(0); this.solids.clear(); this.near.length = 0; this.where.clear(); this.spots.length = 0; if (this.free) this.s?.cancel(); }
  /** Mannschaft: Wer trägt, hört schlechter, solange ein anderer in der Nähe voraushören kann (docs/CREW.md 6.1). Der Platz selbst bleibt derselbe */ get aided(): boolean { const g = this.g, C = g.crew, E = g.get('eva'); return !!C && !!E && g.mode === 'eva' && C.active.some((m) => !m.me && !!m.body && !m.body.dive && m.station !== 'down' && m.body.pos.distanceTo(E.pos) < 150); }
  private get story(): any { return this.g.get('story'); }
  private get recs(): Record<string, Rec> { const f = this.story?.flags; if (!f) return NONE; return (f.posts ??= {}); }
  /** Boden bekannt? */ private get T(): any { const g = this.g; return g.terrain && g.surfaceId === g.world.ref.id ? g.terrain : null; }

  // ---------- Bestand ----------
  has(id: string) { return !!this.recs[id]; }
  get count() { let n = 0; const r = this.recs; for (const i of TOTAL) if (r[i]) n++; return n; }
  /** wahrer Fußpunkt; null = auf einem anderen Körper oder ohne Ort. Der Vektor gehört posts */
  at(id: string): Vector3 | null {
    const r = this.recs[id], T = this.T; if (!r || r.lat === undefined || r.body !== this.g.world.ref.id || !T) return null; const w = this.where.get(id); if (w && w.rec === r && w.lat === r.lat && w.T === T) return w.p; const d = latLonToDir(r.lat, r.lon!), p = d.clone().multiplyScalar(this.g.world.ref.R + T.heightAt(d) + (r.y ?? 0)); this.where.set(id, { rec: r, lat: r.lat, T, p }); return p;
  }
  /** Alter Spielstand: gilt als aufgestellt, der Platz findet sich beim nächsten Besuch am Schauplatz */
  grant(id: string) { const r = this.recs; if (r[id] || !BODY[id]) return; r[id] = { body: id, k: kindOf(id) }; }
  /** zu mehreren: ein neuer Host hat anders entschieden, der Posten zieht an die Stelle, die für alle gilt */
  shift(id: string, lat: number, lon: number, h: number, y: number) { const r = this.recs[id], from = this.at(id)?.clone() ?? null; if (!r) return; r.lat = lat; r.lon = lon; r.h = h; if (y) r.y = y; else delete r.y; const v = this.views.get(id); if (v) this.drop(v); const pos = this.at(id)?.clone() ?? null; if (from && pos) this.g.events.emit('post', { id, kind: 'moved', from, pos, /** nur der Posten: was an seinem Kabel hängt, stand schon richtig */ alone: true }); this.story?.autosave?.(); }
  take(id: string) { const r = this.recs; if (!r[id]) return; const pos = this.at(id)?.clone() ?? null; delete r[id]; const v = this.views.get(id); if (v) { this.unsolid(v); v.dir = -1; } this.g.events.emit('post', { id, kind: 'taken', pos }); this.story?.autosave?.(); }
  /** Zusatzdrehung um den Fuß (wahre Achsen), z. B. ein umfallender Mast; null = steht; lift hebt den Fuß (m) */
  tilt(id: string, q: Quaternion | null, lift = 0) { const v = this.views.get(id); if (v) { v.tilt = q; v.lift = lift; } }
  /** Ein eigener Posten in der Nähe ist in Betrieb: Satz für die Horcher-Anzeige, die sonst „nur Rauschen“ meldet */
  get sending(): string | null { const E = this.g.get('eva'); if (E?.active) for (const v of this.views.values()) if (v.dir > 0 && v.pos.distanceTo(E.pos) < 40) return (v.rec.k ?? 'posten') === 'antenne' ? L('Antenne sendet', 'Antenna is live') : L('Horchposten sendet', 'Post is live'); return null; }
  private reachable(): { v: View; hand: Vector3 } | null { const E = this.g.get('eva'); if (!E?.active) return null; let b: View | null = null, bd = 3.2; for (const v of this.views.values()) { if (v.dir < 0 || v.t < 1) continue; const d = v.pos.distanceTo(E.pos); if (d < bd) { bd = d; b = v; } } return b ? { v: b, hand: _hand.copy(b.pos).addScaledVector(E.up, 1.1) } : null; }

  // ---------- Boden prüfen ----------
  /** Hindernisse der Schauplätze im Umkreis r um c; eigene Posten zählen über ihren Abstand */
  private gather(c: Vector3, r: number) {
    const E = this.g.get('eva'), ref = this.g.world.ref.id; this.near.length = 0; if (!E) return; for (const k of E.colliders as Set<Collider>) { if (this.mine.has(k)) continue; const o = k.origin; let e = this.solids.get(k);
      if (!e || e.x !== o.x || e.y !== o.y || e.z !== o.z || e.ref !== ref) { const geo = k.mesh.geometry as BufferGeometry & { boundsTree?: MeshBVH }; if (!geo.boundingSphere) geo.computeBoundingSphere(); let root: Object3D = k.mesh; while (root.parent && root.parent !== this.g.scene && root.parent.type !== 'Scene') root = root.parent; k.mesh.updateWorldMatrix(true, false); const m = k.mesh.matrixWorld.clone(), q = m.elements; q[12] += o.x - root.position.x; q[13] += o.y - root.position.y; q[14] += o.z - root.position.z; const scale = m.getMaxScaleOnAxis(); e = { c: k, bvh: geo.boundsTree ?? (geo.boundsTree = new MeshBVH(geo)), m, inv: m.clone().invert(), scale, mid: geo.boundingSphere!.center.clone().applyMatrix4(m), r: geo.boundingSphere!.radius * scale, x: o.x, y: o.y, z: o.z, ref }; this.solids.set(k, e); }
      if (e.mid.distanceTo(c) < e.r + r) this.near.push(e); }
    if (this.solids.size > E.colliders.size + 8) for (const k of this.solids.keys()) if (!E.colliders.has(k)) this.solids.delete(k);
  }
  /** Bodenhöhe über dem Bezugsradius: Gelände oder, vom Strahlbeginn `top` abwärts, ein natürliches Netz darüber. Kunstbauten sind kein Boden */
  private floor(p: Vector3, top: number): number {
    const T = this.T, h = T.heightAt(p); if (!this.near.length) return h; const l = p.length(), R = this.g.world.ref.R; let y = h; for (const e of this.near) { _ray.origin.copy(p).multiplyScalar((R + top) / l); _ray.direction.copy(p).multiplyScalar(-1 / l); _ray.applyMatrix4(e.inv); const hit = e.bvh.raycastFirst(_ray, DoubleSide, 0, (top - h + 1) / e.scale); if (hit) y = Math.max(y, top - hit.distance * e.scale); } return y;
  }
  /** Taugt der Boden um p? Setzt _n (Neigung des Fußkreises) und bad (0 eben … 1 Grenze); p wird auf den Boden gesetzt. Ergebnis: Grund oder null */
  private bad = 0; private slope = 0;
  private ground(p: Vector3, k: PostKind, top: number): string | null {
    const g = this.g, R = g.world.ref.R, K = KIND[k], T = this.T, up = _up.copy(p).normalize(); eastNorth(up, _e, _nn); const h0 = this.floor(p, top); p.copy(up).multiplyScalar(R + h0); let gx = 0, gy = 0, sum = 0, low = h0; for (let i = 0; i < 6; i++) { const c = COS[i], s = SIN[i]; _q.copy(p).addScaledVector(_e, c * K.foot).addScaledVector(_nn, s * K.foot); const h = (H[i] = this.floor(_q, top)); gx += h * c; gy += h * s; sum += h; low = Math.min(low, h); }
    gx /= 3 * K.foot; gy /= 3 * K.foot; const mean = sum / 6; let rough = Math.abs(h0 - mean) * 0.8; for (let i = 0; i < 6; i++) rough = Math.max(rough, Math.abs(H[i] - mean - (gx * COS[i] + gy * SIN[i]) * K.foot)); this.slope = Math.hypot(gx, gy); this.bad = Math.max(this.slope / K.slope, rough / ROUGH); _n.copy(up).addScaledVector(_e, -gx).addScaledVector(_nn, -gy).normalize(); p.copy(up).multiplyScalar(R + mean * 0.7 + Math.min(h0, mean) * 0.3);
    const sea = T.field?.seaLevel; if (sea !== undefined && low < sea + 0.35) { this.bad = 9; return L('Im Methan', 'In methane'); } if (this.slope > K.slope) return L('Zu steil', 'Too steep'); return rough > ROUGH ? L('Zu uneben', 'Too uneven') : null;
  }
  private keepOff(p: Vector3): string | null { const s = this.g.ship; return s.landed && flat(p, s.pos) < SHIP ? L('Zu nah am Schiff', 'Too close to the ship') : null; }
  /** Steht dort etwas? */
  private blocked(p: Vector3, k: PostKind, id: string | null, rocks = true): string | null {
    const K = KIND[k], up = _up.copy(p).normalize(), way = L('Im Weg', 'Blocked'); if (this.near.length) for (const e of this.near) { const r = (K.rad + 0.12) / e.scale; for (let y = K.rad + 0.35; y < K.high; y += 0.75) { _q.copy(p).addScaledVector(up, y).applyMatrix4(e.inv); const hit = e.bvh.closestPointToPoint(_q, _hit, 0, r); if (hit && hit.distance < r) return way; } }
    if (this.near.length && this.hit(_q.copy(p).addScaledVector(up, 0.5), up, 60)) return L('Kein Himmel', 'No open sky');
    for (const i in this.recs) if (i !== id) { const o = this.at(i); if (o && flat(o, p) < 3) return way; } const m = this.g.get('machines')?.active?.pos; if (m && flat(m, p) < 2.5) return way; if (rocks) for (const h of this.g.get('rocks')?.nearest?.(p, K.foot) ?? []) if (h.top > 0.3) return way; return null;
  }
  /** trifft ein Strahl (wahr) ein Hindernis? */
  private hit(o: Vector3, d: Vector3, far: number) { for (const e of this.near) { _ray.origin.copy(o); _ray.direction.copy(d); _ray.applyMatrix4(e.inv); if (e.bvh.raycastFirst(_ray, DoubleSide, 0, far / e.scale)) return true; } return false; }
  /** Guter Platz im Umkreis: eben, frei, erreichbar, nicht am Schiff, nicht am Landeplatz, nicht in Methan. Gleiche Eingaben, gleicher Platz; darf jedes Bild gerufen werden (der Vektor gehört posts, bleibt gleich, solange sich nichts ändert) */
  spot(center: Vector3, seed = 0, near = 15, far = 35): Vector3 | null {
    const g = this.g, T = this.T, w = g.world, E = g.get('eva'); if (!T || !center) return null; const n = (E?.colliders.size ?? 0) - this.mine.size, key = `${w.ref.id}|${seed}|${near}|${far}`; let c = this.spots.find((q) => q.key === key && q.c.distanceToSquared(center) < 4); const s = g.ship.landed ? g.ship.pos : _zero;
    if (c && c.n === n && c.ship.distanceToSquared(s) < 1) return c.p; this.gather(center, far * 1.6 + 6); /* Schauplatz nachgeladen oder Schiff umgesetzt: behalten, was noch taugt */ if (c?.p) { c.n = n; c.ship.copy(s); _p.copy(c.p); if (!this.keepOff(_p) && !this.pads(_p) && (this.ground(_p, 'mast', this.rise(c.p)), this.bad < 1.6) && !this.blocked(_p, 'mast', null, false)) return c.p; }
    const p = this.search(center, seed, near, far); if (!c) { this.spots.unshift((c = { key, c: center.clone(), ship: new Vector3(), n, p: null })); if (this.spots.length > 6) this.spots.pop(); } c.n = n; c.ship.copy(s); return (c.p = p);
  }
  private rise(p: Vector3) { return Math.max(p.length() - this.g.world.ref.R, this.T.heightAt(p)) + 2.4; }
  /** im Bereich eines Landeplatzes der Handlung? */
  private pads(p: Vector3) { const g = this.g; for (const q of PLACES) { if (q.body !== g.world.ref.id) continue; const a = g.get('sites')?.site?.(q.id)?.anchor?.('landing') ?? null; latLonToDir(q.lat, q.lon, _q).multiplyScalar(p.length()); if (a) _q.copy(a); else if (LAND[q.id]) { eastNorth(_up.copy(_q).normalize(), _e, _nn); _q.addScaledVector(_nn, LAND[q.id]); } if (flat(_q, p) < SHIP) return true; } const t = g.get('flight')?.auto?.target; return !!t && flat(t, p) < SHIP; }
  private search(center: Vector3, seed: number, near: number, far: number): Vector3 | null {
    const T = this.T, R = this.g.world.ref.R, up = center.clone().normalize(), { east, north } = eastNorth(up), hc = Math.max(center.length() - R, T.heightAt(center)), from = center.clone(), hs = this.floor(from, hc + 2.4), sea: number | undefined = T.field?.seaLevel, best = new Vector3(); let bs = Infinity; const a0 = seed * 1.7 + 0.6;
    for (let turn = 0; turn < 3 && bs === Infinity; turn++) { const f = turn === 2 ? far * 1.6 : far, N = turn === 2 ? 220 : 110, soft = [1, 1.6, 2.6][turn];
      for (let i = 0; i < N && bs > 0.2; i++) {
        const r = Math.sqrt(near * near + (f * f - near * near) * ((i * 0.618034 + 0.37) % 1)), a = a0 + i * 2.399963, x = Math.cos(a), z = Math.sin(a); _p.copy(up).multiplyScalar(R).addScaledVector(east, x * r).addScaledVector(north, z * r); if (this.keepOff(_p) || this.pads(_p)) continue; const h = this.floor(_p, hs + r * 0.35 + 2.4); this.ground(_p, 'mast', h + 1.2); if (this.bad > soft) continue;
        let sc = this.bad + Math.abs(r - (near + f) / 2) * 0.008 - clamp((h - hs) / r, -0.1, 0.1) * 2; if (sc >= bs) continue; if (sea !== undefined) { let wet = h < sea + 0.6; for (let j = 0; j < 6 && !wet; j++) { _q.copy(_p).addScaledVector(east, COS[j] * 13).addScaledVector(north, SIN[j] * 13); wet = T.heightAt(_q) < sea + 0.1; } if (wet) continue; }
        if (this.blocked(_p, 'mast', null, false)) continue; /* Weg dorthin: keine Stufe, kein Abgrund, kein Methan */ let last = hs, steep = 0; const m = Math.ceil(r / 1.5); for (let j = 1; j <= m; j++) { _q.copy(up).multiplyScalar(R).addScaledVector(east, (x * r * j) / m).addScaledVector(north, (z * r * j) / m); const y = this.floor(_q, last + 2); steep = Math.max(steep, (Math.abs(y - last) * m) / r); if (sea !== undefined && y < sea) steep = 9; last = y; } if (steep > 0.62 || Math.abs(last - (_p.length() - R)) > 0.6) { if (turn < 2 || steep > 1.2) continue; sc += steep; }
        if (sc < bs && this.near.length) { _d.copy(_p).sub(from); const l = _d.length(); if (this.hit(_q.copy(from).addScaledVector(up, 1.2), _d.divideScalar(l), l)) sc += 0.6; /* Wand dazwischen */ } if (sc < bs) { bs = sc; best.copy(_p); } } }
    return bs < Infinity ? best : null;
  }

  // ---------- Aufstellen ----------
  place(o: PlaceOpts): Placing { this.s?.cancel(); this.free = false; const s = new Session(this.g, o, () => this.end(s)); if (this.has(o.id)) { s.done = true; return s; } this.s = this.placing = s; const b = o.best(); this.g.events.emit('post', { id: o.id, kind: 'start', pos: b?.clone() ?? null }); void this.shape(o.kind); return s; }
  private end(s: Session) { if (this.s !== s) return; const g = this.g, r = g.get('receiver'); if (r && r.source === s.src) r.source = null; if (s.rock) { this.kept.push(s.rock); s.rock = null; } s.live = false; g.get('ui')?.marker?.('post_wort', null); this.s = this.placing = null; if (this.ghost) this.ghost.group.visible = false; if (this.free) { this.free = false; this.aim = null; g.get('ui')?.marker?.('post_frei', null); this.story?.setObjective?.(null); } }
  /** Freies Erkunden: diesem Körper fehlt noch ein Posten */
  offer(body: string): Placing | null {
    const g = this.g, st = this.story; if (!st?.done || !TOTAL.includes(body) || body !== g.world.ref.id || this.has(body) || this.s || !this.T) return null; const E = g.get('eva'), at = (g.ship.landed && E.pos.distanceTo(g.ship.pos) < 80 ? g.ship.pos : E.pos).clone(), get = () => (this.aim = g.world.ref.id === body ? this.spot(at, 5) : null); if (!get()) return null;
    const s = this.place({ id: body, body, kind: kindOf(body), best: get, src: { voices: 5 } }); this.free = true; const n = () => L(`Horchposten ${this.count + 1} von ${this.total}`, `Listening post ${this.count + 1} of ${this.total}`); g.get('receiver')?.toggle?.(true); g.get('ui')?.marker?.('post_frei', { pos: () => this.aim, label: n(), kind: 'goal', minDist: 5 }); st.setObjective?.(n(), L('Aufstellen, wo der Herzschlag am klarsten ist   ·   N  Horcher', 'Set it up where the heartbeat is clearest   ·   N  Listener')); return s;
  }
  private put() {
    const s = this.s, g = this.g, E = g.get('eva'); if (!s || !E) return; const p = s.goal, { lat, lon } = dirToLatLon(p), y = p.length() - g.world.ref.R - this.T.heightAt(p), free = this.free; const rec: Rec = { body: s.o.body, lat, lon, h: s.h, k: s.kind }; if (Math.abs(y) > 0.002) rec.y = y; this.recs[s.id] = rec; const pos = p.clone(); s.pos.copy(p); s.done = true; s.word = null; s.level = 1; this.end(s); void this.show(s.id, 0);
    g.events.emit('post', { id: s.id, kind: 'placed', pos }); this.story?.autosave?.(); void E.playClip?.('interact'); if (free) { const n = this.count; g.get('ui')?.notify?.(L(`Horchposten ${n} von ${this.total} steht.`, `Listening post ${n} of ${this.total} is up.`)); if (n === this.total) void g.get('ui')?.title?.(L('Elf Horchposten', 'Eleven listening posts'), L('Das Sonnensystem hört zu.', 'The solar system is listening.'), 6); }
  }
  /** Schiff auf einem Posten gelandet: er steht danach 14 m daneben */
  private aside() {
    const g = this.g, w = g.world, T = this.T; if (!T) return; for (const id in this.recs) { const p = this.at(id); if (!p || flat(p, g.ship.pos) >= SHIP - 2) continue; const up = _u.copy(g.ship.pos).normalize(), d = p.clone().sub(g.ship.pos); d.addScaledVector(up, -d.dot(up)); if (d.lengthSq() < 0.01) d.set(1, 0, 0).applyQuaternion(g.ship.quat); d.normalize(); this.gather(g.ship.pos, 30); const k = this.recs[id].k ?? 'posten', best = new Vector3(); let bs = Infinity;
      for (let i = 0; i < 64; i++) { const a = ((i & 1 ? 1 : -1) * Math.ceil((i % 16) / 2) * Math.PI) / 8, r = SHIP + 0.4 + 2.2 * (i >> 4); _p.copy(d).applyAxisAngle(up, a).multiplyScalar(r).add(g.ship.pos); const t = this.ground(_p, k, this.floor(_p, g.ship.pos.length() - w.ref.R + 1) + 1.5), sc = this.bad + (t ? 4 : 0) + (this.blocked(_p, k, id) ? 8 : 0) + Math.abs(a) * 0.15 + (r - SHIP) * 0.12; if (sc < bs) { bs = sc; best.copy(_p); } }
      const from = p.clone(), { lat, lon } = dirToLatLon(best), r = this.recs[id], y = best.length() - w.ref.R - T.heightAt(best); r.lat = lat; r.lon = lon; if (Math.abs(y) > 0.002) r.y = y; else delete r.y; const v = this.views.get(id); if (v) this.drop(v); g.events.emit('post', { id, kind: 'moved', from, pos: this.at(id)!.clone() }); this.story?.autosave?.(); }
  }

  // ---------- Schleife ----------
  update(dt: number) {
    const g = this.g; if (dt > 0) { for (const v of this.views.values()) { if (v.dir > 0 ? v.t < 1 : true) { v.t += (v.dir * dt) / KIND[v.rec.k ?? 'posten'].build; if (v.t <= 0 && v.dir < 0) { this.drop(v); continue; } v.t = Math.min(1, v.t); } } if ((this.acc += dt) > 0.5) { this.acc = 0; this.tend(); } }
    const s = this.s; if (!s) return; const E = g.get('eva'), r = g.get('receiver'), T = this.T; const live = (s.live = g.mode === 'eva' && !!E?.active && !!T && g.world.ref.id === s.o.body); if (!live) { if (r?.source === s.src) r.source = null; s.level = 0; g.get('ui')?.marker?.('post_wort', null); s.shown = ''; return; } if (dt <= 0) return;
    const b = s.o.best(), K = KIND[s.kind], acc = s.o.accept ?? 4, up = E.up as Vector3; if (r && r.source !== s.src) r.source = s.src;
    if (b) { if (!s.rock || s.rock.c.distanceToSquared(b) > 0.25) { const R = g.get('rocks'); if (s.rock) R?.exclude?.delete(s.rock); s.rock = { c: b.clone(), r: 1.4 }; R?.exclude?.add(s.rock); R?.refresh?.(); } }
    // Vorschau folgt dem Blick auf den Boden, einige Meter voraus
    const D = clamp(E.pitch < -0.05 ? 1.69 / Math.tan(-E.pitch) : 9, 2, K.dist); s.acc += dt; _p.copy(E.pos).addScaledVector(E.fwd, D); const moved = flat(_p, s.last); if (s.acc > 0.4 || (s.acc > 0.08 && moved > 0.06) || s.fresh) { s.acc = 0; s.last.copy(_p); this.choose(s, b, acc, up, D); }
    if (s.fresh) { s.pos.copy(s.goal); s.quat.copy(s.gq); s.fresh = false; } const f = 1 - Math.exp(-16 * dt); s.pos.lerp(s.goal, f); s.quat.slerp(s.gq, f); s.hand.copy(s.pos).addScaledVector(up, 1); s.top.copy(s.pos).addScaledVector(up, Math.min(K.high, 2.3)); const d = b ? toSeg(b, E.pos, s.goal, up) : Infinity; s.level = b ? loud(d) : 0; s.src.strength = s.level * (this.aided ? 0.4 : 1); s.ok = damp(s.ok, s.word === null ? 1 : 0, 9, dt);
    const k = s.close ? '' : s.word ?? ''; if (k !== s.shown) { s.shown = k; g.get('ui')?.marker?.('post_wort', k ? { pos: () => s.top, label: k, kind: 'goal', edge: false, bare: true } : null); }
  }
  /** Platz der Vorschau bestimmen: voraus; nah am besten Platz rückt sie auf die nächste Stelle, die taugt */
  private choose(s: Session, b: Vector3 | null, acc: number, up: Vector3, D: number) {
    const g = this.g, E = g.get('eva'), R = g.world.ref.R, top = E.pos.length() - R + 2.4, k = s.kind; this.gather(E.pos, 9); const close = !!b && toSeg(b, E.pos, s.last, up) <= acc; let first: string | null = null; _f.copy(E.fwd); _r.crossVectors(_f, up); s.h = Math.atan2(_f.dot(eastNorth(up, _e, _nn).east), _f.dot(_nn));
    for (let i = 0; i < (close ? 13 : 1); i++) {
      const it = i === 1 || i === 12; if (it) { const q = flat(b!, E.pos); if (q > D + 3 || (i === 1 && (q < 1.4 || _d.copy(b!).sub(E.pos).dot(_f) < 0))) continue; _p.copy(b!); } else { const j = Math.max(0, i - 1), a = i ? (j & 1 ? 1 : -1) * Math.ceil(j / 2) * 0.3 : 0, q = i ? (j % 3 === 0 ? D * 0.72 : j % 3 === 1 ? D : D * 1.25) : D; _p.copy(E.pos).addScaledVector(_f, Math.cos(a) * q).addScaledVector(_r, Math.sin(a) * q); }
      let t = this.keepOff(_p); const e = this.ground(_p, k, top); /* der ausgesuchte Platz gilt immer: nie steht jemand ohne Ausweg da */ if (!t && e && !(it && this.bad < 3)) t = e; t ??= this.blocked(_p, k, s.id, !it); if (!t && Math.abs(_p.length() - E.pos.length()) > 2) t = L('Zu steil', 'Too steep');
      if (i === 0) { first = t; s.goal.copy(_p); lookQuat(_f, _n, s.gq); if (!t || !close) break; } else if (!t) { first = null; s.goal.copy(_p); lookQuat(_f, _n, s.gq); break; } }
    s.close = !!first && !!this.keepOff(s.goal); s.word = first ?? (close ? null : L('Zu leise', 'Too faint'));
  }

  // ---------- Darstellung ----------
  private release(far: number) { const R = this.g.get('rocks'), p = this.g.view.pos; let n = 0; for (let i = this.kept.length - 1; i >= 0; i--) if (this.kept[i].c.distanceTo(p) >= far) { R?.exclude?.delete(this.kept[i]); this.kept.splice(i, 1); n++; } if (n) R?.refresh?.(); }
  /** Posten in der Nähe laden, ferne entladen, geschenkten einen Platz suchen */
  private tend() {
    const g = this.g, w = g.world, T = this.T, r = this.recs; for (const v of [...this.views.values()]) { const p = v.dir > 0 ? this.at(v.id) : v.pos; if (!T || !p || v.pos !== p && v.dir > 0 || p.distanceTo(g.view.pos) > FAR || (v.dir > 0 && r[v.id] !== v.rec)) this.drop(v); } if (this.kept.length) this.release(250); if (!T || !g.surfaceReady || g.mode === 'cruise') return;
    for (const id in r) { const q = r[id]; if (q.body !== w.ref.id) continue; if (q.lat === undefined) this.settle(id, q); const p = this.at(id); if (p && !this.views.has(id) && p.distanceTo(g.view.pos) < NEAR) void this.show(id, 1); }
  }
  /** Platz für einen geschenkten Posten: nahe am Schauplatz seiner Mission, sonst am Schiff */
  private settle(id: string, q: Rec) { const g = this.g, P = PLACES.find((x) => x.body === q.body && x.mission); let c: Vector3 | null = null; if (P) { const u = latLonToDir(P.lat, P.lon); c = u.multiplyScalar(g.world.ref.R + this.T.heightAt(u)); const S = g.get('sites'); if (c.distanceTo(g.view.pos) > 1500 || (S?.site && !S.site(P.id))) return; } else if (g.ship.landed) c = g.ship.pos; if (!c) return; const p = this.spot(c, 5); if (!p) return; const { lat, lon } = dirToLatLon(p), y = p.length() - g.world.ref.R - this.T.heightAt(p); Object.assign(q, { lat, lon, h: 0.7 }); if (Math.abs(y) > 0.002) q.y = y; }
  private async show(id: string, t: number) {
    const g = this.g, rec = this.recs[id], pos = this.at(id); if (!rec || !pos || this.views.has(id)) return; const k = rec.k ?? 'posten', K = KIND[k], group = new Group(), body = new Object3D(); group.name = 'post_' + id; group.add(body); this.gather(pos, 2); _p.copy(pos); this.ground(_p, k, pos.length() - g.world.ref.R + 1.2); const h = rec.h ?? 0, q = new Quaternion(); eastNorth(_up.copy(pos).normalize(), _e, _nn); _f.copy(_nn).multiplyScalar(Math.cos(h)).addScaledVector(_e, Math.sin(h)); lookQuat(_f, _n, q); group.quaternion.copy(q); g.world.place(group, pos);
    const cyl = new Mesh(new CylinderGeometry(K.rad * 0.8, K.rad, K.high, 10).translate(0, K.high / 2, 0)); cyl.visible = false; group.add(cyl); const col: Collider = { mesh: cyl, origin: pos, surface: 'metal' }, v: View = { id, rec, pos, group, body, col, rock: { c: pos, r: K.foot + 0.25 }, lamp: null, own: [], t, dir: 1, tilt: null, lift: 0, q, model: null, bend: [] }; this.views.set(id, v); this.pose(v); g.scene.add(group); this.mine.add(col); g.get('eva')?.colliders.add(col); const R = g.get('rocks'); R?.exclude?.add(v.rock); R?.refresh?.();
    try { const sp = this.spare?.k === k ? this.spare.o : null; this.spare = null; const m = sp ?? (await this.node(k)); if (this.views.get(id) !== v) return; if (m) { this.dress(v, m); if (!sp) await g.renderer?.compileAsync?.(m, g.camera, g.scene).catch(() => { }); if (this.views.get(id) === v) { v.model = m; this.pose(v); body.add(m); } } } catch (e) { console.warn('Horchposten', e); }
  }
  /** eigene Kopie eines Wurzelknotens; Netze und Materialien bleiben geteilt */
  private async node(k: PostKind): Promise<Object3D | null> { const m = await this.g.assets.model(GLB), o = m.scene.getObjectByName(k); if (!o) return null; const c = o.clone(true); c.position.set(0, 0, 0); c.traverse((x) => { if ((x as Mesh).isMesh) x.castShadow = x.receiveShadow = true; }); return c; }
  /** Statuslampe */
  private dress(v: View, m: Object3D) {
    const at = LED[v.rec.k ?? 'posten']; if (at && !m.getObjectByName('led')) { const o = new Mesh(DOME, NOLED); o.name = 'led'; o.position.set(...at); m.add(o); } /* Antenne und Mast bringen keine eigene mit */
    m.traverse((o) => { const x = o as Mesh; if (!x.isMesh || (x.material as Material).name !== 'led') return; v.lamp ??= new ShaderMaterial({ uniforms: { ...this.U, uK: { value: 0 }, uCol: { value: new Color(0.42, 1, 0.55) } }, vertexShader: 'varying vec3 vN,vP; void main(){ vec4 p=modelViewMatrix*vec4(position,1.); vN=normalMatrix*normal; vP=p.xyz; gl_Position=projectionMatrix*p; }', fragmentShader: EXPO + 'uniform float uK; uniform vec3 uCol; varying vec3 vN,vP; void main(){ float c=abs(dot(normalize(vN),normalize(vP))); gl_FragColor=vec4(uCol*eyeL()*(.04+uK*(.35+c)),1.); }' }); x.material = v.lamp; x.castShadow = false; }); if (v.lamp) v.own.push(v.lamp);
  }
  private unsolid(v: View) { this.mine.delete(v.col); this.g.get('eva')?.colliders.delete(v.col); }
  private drop(v: View) { this.unsolid(v); this.views.delete(v.id); this.g.scene.remove(v.group); this.unbend(v); v.col.mesh.geometry.dispose(); for (const m of v.own) m.dispose(); const R = this.g.get('rocks'); if (R?.exclude?.delete(v.rock)) R.refresh?.(); }
  /** Aufbau im Takt von `post_set`: Beine setzen (0…0,4 s), Rohr ausziehen (0,55…0,97 s), einrasten, bei 1,55 s meldet er sich mit der Lampe. Abbau umgekehrt */
  private pose(v: View) {
    const k = v.rec.k ?? 'posten', t = v.t, B = v.body, T = t * KIND[k].build; if (t >= 1) { B.quaternion.identity(); B.position.set(0, 0, 0); this.unbend(v); if (LED[k]) this.led(v, true); return; } if (LED[k]) this.led(v, false); const on = v.dir > 0, a = on ? smoothstep(0, 0.42, T) : smoothstep(0.15, 0.7, T), b = k === 'mast' ? smoothstep(0.35, 1.6, T) : on ? smoothstep(0.55, 0.97, T) : smoothstep(0.95, 1.4, T);
    if (k !== 'posten') B.quaternion.setFromAxisAngle(_x, -0.55 * (1 - a)); const fold = 0.46 * (1 - a); B.position.y = k === 'posten' ? 1.137 * Math.cos(0.505 - fold) - 0.995 : 0; if (!v.model) return;
    if (!v.bend.length) v.model.traverse((o) => { const m = o as Mesh; if (!m.isMesh || m.material === v.lamp || m.name === 'led') return; const rest = m.geometry, q = rest.getAttribute('position'), r = new Float32Array(q.count * 3); for (let i = 0; i < q.count; i++) { r[i * 3] = q.getX(i); r[i * 3 + 1] = q.getY(i); r[i * 3 + 2] = q.getZ(i); } const p = new BufferAttribute(r.slice(), 3), geo = new BufferGeometry(); for (const n in rest.attributes) geo.setAttribute(n, n === 'position' ? p : rest.attributes[n]); geo.setIndex(rest.index); geo.boundingSphere = rest.boundingSphere; m.geometry = geo; v.bend.push({ mesh: m, geo, rest, p, r }); });
    const c = Math.cos(fold), n = Math.sin(fold); for (const e of v.bend) { const P = e.p.array as Float32Array, R = e.r; for (let i = 0; i < R.length; i += 3) {
      let x = R[i], y = R[i + 1], z = R[i + 2]; const r = Math.hypot(x, z); let q = r;
      if (k === 'posten') { if (y < 1.03 && r > 0.045 && Math.abs(r - 0.07 - (1.02 - y) * 0.553) < 0.09) { /* Beine schwenken um ihr Gelenk am Kopf */ const u = r - 0.07, w = y - 1.02; q = 0.07 + u * c + w * n; y = 1.02 + w * c - u * n; } else if (y > 1.3) { y = 1.3 + (y - 1.3) * (0.2 + 0.8 * b); if (r > 0.04) q = r * (0.2 + 0.8 * b); } }
      else if (k === 'mast') { if (y > 0.13) y = 0.13 + (y - 0.13) * (0.22 + 0.78 * b); } else { /* kommt zusammengelegt aus der Hand: erst die Stützen, dann die Dipolarme */ foldAntenna(P, i, x, y, z, 1 - b, 1 - a); continue; }
      if (q !== r) { x *= q / r; z *= q / r; } P[i] = x; P[i + 1] = y; P[i + 2] = z; } e.p.needsUpdate = true; }
  }
  private led(v: View, on: boolean) { const o = v.model?.getObjectByName('led'); if (o) o.visible = on; }
  private unbend(v: View) { for (const e of v.bend) { e.mesh.geometry = e.rest; /* geteilte Punktdaten vor dem Entsorgen lösen */ for (const n in e.geo.attributes) if (n !== 'position') e.geo.deleteAttribute(n); e.geo.setIndex(null); e.geo.dispose(); } v.bend.length = 0; }
  /** Vorschau: Glas aus Licht, erst Tiefe, dann Farbe, damit sich nichts Inneres überlagert */
  private async shape(k: PostKind) {
    if (this.spare?.k !== k) void this.node(k).then(async (o) => { if (!o) return; await this.g.renderer?.compileAsync?.(o, this.g.camera, this.g.scene).catch(() => { }); if (this.s?.kind === k) this.spare = { k, o }; }).catch(() => { });
    if (this.ghost?.k === k || this.making === k) return; this.making = k; try { const m = await this.node(k); if (!m || this.making !== k) return; if (this.ghost) { this.g.scene.remove(this.ghost.group); this.ghost.mat.dispose(); this.ghost.deep.dispose(); }
      const vs = 'varying vec3 vN,vP; void main(){ vec4 p=modelViewMatrix*vec4(position,1.); vN=normalMatrix*normal; vP=p.xyz; gl_Position=projectionMatrix*p; }', mat = new ShaderMaterial({ transparent: true, depthWrite: false, side: DoubleSide, uniforms: { ...this.U, uOk: { value: 0 }, uT: { value: 0 } }, vertexShader: vs, fragmentShader: EXPO + 'uniform float uOk,uT; varying vec3 vN,vP; void main(){ float f=1.-abs(dot(normalize(vN),normalize(vP))); f*=f; vec3 c=mix(vec3(1.,.21,.035),vec3(.92,.97,1.),uOk); gl_FragColor=vec4(c*eyeL()*(.52+1.05*f),(.42+.48*f)*(.93+.07*sin(uT*2.6))); }' }), deep = new ShaderMaterial({ colorWrite: false, side: DoubleSide, transparent: true, vertexShader: 'void main(){ gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }', fragmentShader: 'void main(){ gl_FragColor=vec4(0.); }' }), group = new Group(); group.name = 'post_vorschau';
      const c = m.clone(true); for (const [o, q, n] of [[c, deep, 30], [m, mat, 31]] as const) { o.traverse((x) => { const y = x as Mesh; if (y.isMesh) { y.material = q; y.renderOrder = n; y.castShadow = y.receiveShadow = false; } }); group.add(o); } group.visible = false; this.ghost = { k, group, mat, deep }; await this.g.renderer?.compileAsync?.(group, this.g.camera, this.g.scene).catch(() => { }); if (this.ghost?.group === group) { this.g.scene.add(group); } else { mat.dispose(); deep.dispose(); } } catch (e) { console.warn('Horchposten', e); } finally { if (this.making === k) this.making = null; }
  }
  late() {
    const g = this.g, w = g.world, s = this.s, G = this.ghost; this.U.uExp.value = (g.pipeline as any).exp?.[0]?.texture ?? null; this.U.uRef.value = g.pipeline.refLum; if (G) { const on = (G.group.visible = !!s?.live && !s.close && s.kind === G.k && !g.get('eva')?.clip); if (on) { w.place(G.group, s!.pos); G.group.quaternion.copy(s!.quat); G.mat.uniforms.uOk.value = s!.ok; G.mat.uniforms.uT.value = g.time; } }
    if (!this.views.size) return; const beat = pulse(g.time, 1); for (const v of this.views.values()) { w.place(v.group, v.lift ? _p.copy(v.pos).addScaledVector(_up.copy(v.pos).normalize(), v.lift) : v.pos); v.group.quaternion.copy(v.q); if (v.tilt) v.group.quaternion.premultiply(v.tilt); if (v.t < 1) this.pose(v); else if (v.bend.length || v.body.position.y) this.pose(v); if (v.lamp) v.lamp.uniforms.uK.value = v.t < 1 ? 0 : beat * beat * 1.6; }
  }
}
/** Eine Aufstellung: Vorschau (wahr), Ziel der Vorschau, Quelle für den Horcher */
class Session implements Placing {
  done = false; level = 0; close = true; word: string | null = L('Zu leise', 'Too faint'); readonly pos = new Vector3(); readonly goal = new Vector3(); readonly quat = new Quaternion(); readonly gq = new Quaternion(); readonly hand = new Vector3(); readonly top = new Vector3(); readonly last = new Vector3(); h = 0; acc = 1; fresh = true; live = false; ok = 0; shown = ''; rock: { c: Vector3; r: number } | null = null; readonly src: Source; readonly id: string; readonly kind: PostKind;
  constructor(g: Game, readonly o: PlaceOpts, private off: () => void) { this.id = o.id; this.kind = o.kind; const E = g.get('eva'); if (E) this.pos.copy(E.pos); this.src = { pos: () => o.best(), voices: o.src?.voices ?? 1, strength: 0, omni: true, tone: o.src?.tone }; }
  /** bester Platz (wahr) */ get best() { return this.o.best(); }
  cancel() { if (!this.done) this.off(); }
}
const SETUP: Record<PostKind, () => string> = { antenne: () => L('Antenne aufstellen', 'Set up the antenna'), posten: () => L('Horchposten aufstellen', 'Set up the listening post'), mast: () => L('Mast aufstellen', 'Set up the mast') };
const kindOf = (id: string): PostKind => (id === 'moon' ? 'antenne' : id === 'titan' ? 'mast' : 'posten');
/** Empfang nach Entfernung vom besten Platz: von 35 m an hörbar, auf den letzten Metern klar */
const loud = (d: number) => 0.07 + 0.93 * Math.exp(-Math.pow(d / 11, 1.15));
/** waagerechter Abstand */ const flat = (a: Vector3, b: Vector3) => { const l = b.length() || 1, d = _w.copy(a).sub(b), v = d.dot(b) / l; return Math.sqrt(Math.max(0, d.lengthSq() - v * v)); };
/** waagerechter Abstand von b zur Strecke Spieler–Vorschau: wächst nie, wenn man darauf zugeht */
const toSeg = (b: Vector3, p: Vector3, q: Vector3, up: Vector3) => { const s = _s.copy(q).sub(p), d = _w.copy(b).sub(p); s.addScaledVector(up, -s.dot(up)); d.addScaledVector(up, -d.dot(up)); return d.addScaledVector(s, -clamp(d.dot(s) / (s.lengthSq() || 1), 0, 1)).length(); };
/** Leuchtdichte, die bei jeder Belichtung gleich hell wirkt */
const EXPO = 'uniform sampler2D uExp; uniform float uRef; float eyeL(){ float e=texture2D(uExp,vec2(.5)).r; return e>0.?min(1./e,uRef*3.):uRef; }\n';
/** Landeplätze, die nicht im Ursprung des Schauplatzes liegen: Meter nach Norden (gilt, bis die Szene geladen ist) */ const LAND: Record<string, number> = { daedalus: -90, triton_feld: -80 };
/** Lampe der Modelle ohne eigene: Kopf der Antenne, Senderkasten des Masts */
const LED: Partial<Record<PostKind, [number, number, number]>> = { antenne: [0, 1.87, 0], mast: [0.045, 1.638, -0.125] }, DOME = new SphereGeometry(0.015, 10, 5, 0, Math.PI * 2, 0, Math.PI / 2), NOLED = new ShaderMaterial(); NOLED.name = 'led';
const NONE: Record<string, Rec> = {}, H = new Float64Array(6), COS = [0, 1, 2, 3, 4, 5].map((i) => Math.cos((i * Math.PI) / 3)), SIN = [0, 1, 2, 3, 4, 5].map((i) => Math.sin((i * Math.PI) / 3));
const _p = new Vector3(), _q = new Vector3(), _up = new Vector3(), _u = new Vector3(), _e = new Vector3(), _nn = new Vector3(), _n = new Vector3(), _d = new Vector3(), _f = new Vector3(), _r = new Vector3(), _w = new Vector3(), _s = new Vector3(), _hand = new Vector3(), _zero = new Vector3(), _x = new Vector3(1, 0, 0), _qq = new Quaternion(), _ray = new Ray(), _hit = { point: new Vector3(), distance: 0, faceIndex: 0 };
