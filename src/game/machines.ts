import { DoubleSide, Matrix4, Mesh, Object3D, Quaternion, Ray, Vector3 } from 'three';
import { MeshBVH } from 'three-mesh-bvh';
import type { Game, GameSystem } from '../core/game';
import { clamp, damp, dirToLatLon, eastNorth, latLonToDir, lookQuat, saturate, wrapPi } from '../core/math';
import { L } from '../core/i18n';
import { Eva, JUMP_WINDUP, type Collider } from './eva';
import { MachineFx } from '../entities/schuerfer';

/** Alle Zahlen des Schürfers (Sekunden, Meter, m/s). Ein Durchgang: fahren, verankern, hämmern, horchen */
export const NUM = {
  drive: 2.5, anchor: 1.0, hammer: 1.0, listen: 2.0, /** Horchpause nach so vielen Treffern am Spieler */ mercy: 3.0, mercyAfter: 3, /** Ring hat niemanden erreicht: Er horcht so viel länger, damit auch der gewinnt, der zurückweicht statt springt */ miss: 2.4, /** Schläge im Hämmern; der letzte löst den Ring aus */ blows: [0.3, 0.6, 0.95],
  /** Pause nach einem Treffer, Anlauf nach dem Wecken */ stun: 0.8, start: 0.6, /** so lange bleibt der Trichter höchstens länger offen, wenn der Strahl schon über die Hälfte steht */ grace: 0.5,
  beam: 1.2, reach: 8, /** Strahl beim Hämmern: so lange verzeiht er */ jam: 0.15, /** ohne Strahl fällt der Fortschritt (je s) */ fall: 0.35,
  speed: 0.9, accel: 1.4, turn: 0.75, /** Abstand, den sie zum Spieler hält */ near: 3.2, horn: 2.4, hornListen: 0.6,
  ringV: 9, ringR: 10, ringH: 0.15, /** Hinweis zum Absprung: so lange vor dem ersten richtigen Augenblick (Reaktionszeit), höchstens so lange vor dem letzten */ lead: 0.12, late: 0.87, knock: 3, knockUp: 1.2, o2: 0.15,
  /** Auslauf um den Standplatz, Abstand zum Schiff, größte Steigung beim Aufstellen und Fahren (tan) */ leash: 30, ship: 14, flat: 0.2, slope: 0.36,
  /** weiter weg ruht sie; ab hier hält sie die Handlung für ein Gefecht */ far: 130, fight: 16, /** weckt sich selbst (Option near) */ near0: 25,
  /** Umriss zum Wegschieben: halbe Länge der Achse, Halbmesser */ half: 0.4, rad: 0.68,
};
export type Phase = 'schlaf' | 'fahrt' | 'anker' | 'schlag' | 'horcht' | 'aus';
export interface MachineOpts { id: string; body: string; /** Wunschpunkt (wahr) */ at: () => Vector3 | null; need: number; /** kann nicht fahren, dreht nur den Trichter */ fixed?: boolean; /** Auslauf um den Standplatz (m) */ leash?: number; /** wacht von selbst auf, wenn der Spieler näher kommt (true = 25 m) */ near?: boolean | number; /** wach, aber noch am Horchen: fährt und schlägt nicht, solange das wahr ist (LOT erklärt gerade) */ wait?: () => boolean }
export interface Machine { readonly id: string; readonly pos: Vector3; horn(): Vector3; hits: number; need: number; off: boolean; awake: boolean; phase: Phase; readonly open: boolean; /** Staubring ist unterwegs */ readonly rolling: boolean; /** steht im Gelände (vorher ist pos nur der Wunschpunkt) */ readonly placed: boolean; /** Batterie steckt noch; auf false setzen, wenn sie entnommen wird (bleibt gespeichert) */ battery: boolean; /** ein Satz zur laufenden Phase, für die Zielzeile */ readonly hint: string }
interface Saved { body: string; lat: number; lon: number; heading: number; hits: number; struck: number; off: boolean; battery: boolean; /** Mitte des Auslaufs */ home: [number, number] }

/** Eine Maschine: Zustand der Regeln und alles, was die Darstellung daraus liest */
export class Prospector implements Machine {
  readonly pos = new Vector3(); /** Standplatz: Mitte des Auslaufs */ readonly home = new Vector3(); readonly up = new Vector3(0, 1, 0); readonly nrm = new Vector3(0, 1, 0); readonly fwd = new Vector3(0, 0, -1); readonly quat = new Quaternion();
  hits = 0; struck = 0; off = false; awake = false; placed = false; phase: Phase = 'schlaf'; /** Sekunden in der Phase */ t = 0; /** 0..1 Fortschritt des Strahls */ fill = 0; /** Strahl liegt gerade an */ lit = false; open = false;
  v = 0; /** Drehrate */ turn = 0; hornYaw = 0; /** Weg der linken und rechten Räder (m) */ readonly way = [0, 0]; blow = 0; /** Zeit seit dem Ring, −1 = keiner */ ring = -1; readonly ringAt = new Vector3(); passed = true; /** letzter Ring lief ins Leere */ missed = false; /** Absprunghinweis zu diesem Ring: 0 keiner, 1 bereit, 2 jetzt */ cue: 0 | 1 | 2 = 0; /** Sekunden bis zum Absprung, als der Hinweis erschien */ span = 1; /** jetzt noch bis dahin */ ready = 0; /** wach, aber LOT redet noch */ mute = false; private offT = 0;
  /** Batterie steckt noch (die Handlung darf sie herausnehmen) */ _battery = true; get battery() { return this._battery; } set battery(on: boolean) { if (this._battery === on) return; this._battery = on; this.changed(); } changed: () => void = () => {}; private readonly hornP = new Vector3(); over = 0; beamed = 0; plan = 0; /** steht vor einem Hindernis */ held = false; side = 1; readonly want = new Vector3(); go = 0; readonly probe = new Vector3(1e99, 0, 0); rock: { c: Vector3; r: number } | null = null; roofs = new Map<Collider, { inv: Matrix4; o: Vector3 }>();
  constructor(public o: MachineOpts) { } get id() { return this.o.id; } /** nötige Treffer bei mehreren Spielern (crew/brawl.ts) */ many: number | null = null; /** Horchphase, wie sie der Besitzer der Maschine ansagt */ told: number | null = null; /** jemand hält sie von hinten fest: so viel länger horcht sie */ plus = 0; get need() { return this.many ?? this.o.need; } get listen() { return this.told ?? (this.struck >= NUM.mercyAfter ? NUM.mercy : NUM.listen) + (this.missed ? NUM.miss : 0) + this.plus; }
  /** Sekunden seit dem Abschalten */ get dead() { return this.off ? this.offT : -1; } set dead(t: number) { this.offT = t; }
  horn() { return this.hornP; }
  /** Staubring ist unterwegs */ get rolling() { return this.ring >= 0 && !this.passed; }
  get hint() { if (this.rolling) return JUMP(); switch (this.phase) { case 'anker': return L('Gleich schlägt der Hammer: bereit zum Springen', 'The hammer is about to strike: get ready to jump'); case 'schlag': return JUMP(); case 'horcht': return L('R  oder linke Maustaste halten, Trichter in der Bildmitte', 'R  or left mouse button: hold, horn in the centre'); case 'aus': return L('Die Maschine ist aus', 'The machine is off'); default: return this.o.fixed ? L('Bis auf 8 m heran und warten, bis der Trichter aufgeht', 'Get within 8 m and wait for the horn to open') : L('Etwa 5 m Abstand halten und warten, bis der Trichter aufgeht', 'Keep about 5 m away and wait for the horn to open'); } }
  pose() { const f = _f.copy(this.fwd).addScaledVector(this.nrm, -this.fwd.dot(this.nrm)).normalize(); lookQuat(f, this.nrm, this.quat); _v.copy(f).applyAxisAngle(this.nrm, -this.hornYaw); this.hornP.copy(this.pos).addScaledVector(this.nrm, HORN[0]).addScaledVector(f, HORN[1]).addScaledVector(_v, HORN[2]); }
}

/** Verlassene Bergbauroboter: schlagen auf den Boden, horchen nach Wasser. Wer in der Horchpause den Messstrahl in den Trichter hält, überlastet sie. Vertrag: docs/ACTION.md */
export class Machines implements GameSystem {
  name = 'machines'; heat = 0; active: Prospector | null = null; /** jetzt abspringen, dann geht der Ring unter den Füßen durch */ dodge = false; readonly list = new Map<string, Prospector>(); readonly fx: MachineFx; private seen: any = null; private local: any = {}; private fighting = false; private tip = 0; /** Absprunghinweis steht gerade da */ private coached = false; private gauged: Prospector | null = null; private named = '';
  constructor(private g: Game) { this.fx = new MachineFx(g); }
  init() { this.g.events.on('touchdown', () => this.aside()); }

  // ---------- Anlegen, Spielstand ----------
  private get flags(): Record<string, any> { return this.g.get('story')?.flags ?? this.local; }
  /** Anderer Spielstand geladen: was davon nicht neu bestellt wird, verschwindet */
  private sync() { const f = this.flags; if (f === this.seen) return; if (this.seen) for (const id of [...this.list.keys()]) this.remove(id); this.seen = f; }
  spawn(o: MachineOpts): Prospector {
    this.sync(); let x = this.list.get(o.id); if (x) { if (x.o.body !== o.body) { this.remove(o.id); return this.spawn(o); } x.o = o; if (!this.g.crew && !x.off && x.hits >= o.need) x.hits = o.need - 1; return x; }
    x = new Prospector(o); this.list.set(o.id, x); const me = x; x.changed = () => { if (me.placed) this.save(me, true); }; const s: Saved | undefined = this.flags.machines?.[o.id]; if (s) { x.hits = this.g.crew ? s.hits ?? 0 /* wie viele nötig sind, sagt dort der Besitzer */ : Math.min(s.hits ?? 0, o.need - (s.off ? 0 : 1)); x.struck = s.struck ?? 0; x.off = !!s.off; x._battery = s.battery !== false; if (x.off) { x.phase = 'aus'; x.dead = 99; } } const q = o.at(); if (q) x.pos.copy(q);
    const p = x, all = this, behind = () => { const e = this.g.get<Eva>('eva'); return e?.view === 'third' ? this.g.view.pos.distanceTo(e.eye) : 0; }; /* Außenkamera steht hinter der Figur: Reichweite zählt trotzdem vom Helm */ this.g.get('scan')?.add({ id: 'schuerfer_' + o.id, radius: 0.32, get range() { return NUM.reach + behind(); }, log: '', pos: () => (p.placed && this.here(p) ? p.horn() : null), enabled: () => p.awake && !p.off && this.g.mode === 'eva', /* immer nur eine Anweisung: Solange der Ring kommt, gilt der Sprung */ get label() { return p.phase === 'schlag' ? (all.g.get('scan')?.active ? L('Hammer schlägt: Strahl aus', 'Hammer striking: beam off') : '') : all.coached ? '' : p.phase === 'horcht' ? L('Trichter offen: Strahl halten', 'Horn open: hold the beam') : L('Trichter zu: warten, bis er horcht', 'Horn closed: wait until it listens'); }, /* Taste nur zeigen, wenn sie etwas bewirkt */ get idle() { return !p.open; }, beam: (dt: number) => this.beam(p, dt), fill: () => p.fill });
    /* solange sie schläft: Wer neugierig ist, bekommt eine Antwort */ this.g.get('scan')?.add({ id: 'schuerfer_ruht_' + o.id, radius: 0.9, range: 14, log: 'tech_schuerfer', label: L('Schürfer, reglos', 'Prospector, motionless'), pos: () => (p.placed && this.here(p) ? _s.copy(p.pos).addScaledVector(p.nrm, 0.9) : null), enabled: () => !p.awake && !p.off && this.g.mode === 'eva', done: () => this.g.get('ui')?.notify?.(L('Firma Nordkolk. Er antwortet nicht, aber seine Batterie ist voll.', "Nordkolk company. It doesn't answer, but its battery is full.")) });
    return x;
  }
  get(id: string): Prospector | null { return this.list.get(id) ?? null; }
  remove(id: string) { const x = this.list.get(id); if (!x) return; this.unrock(x); this.list.delete(id); this.g.get('scan')?.remove('schuerfer_' + id); this.g.get('scan')?.remove('schuerfer_ruht_' + id); this.fx.drop(x); if (this.active === x) this.active = null; if (this.gauged === x) this.gauge(null); }
  wake(id: string) { const x = this.list.get(id); if (!x || x.off || x.awake || (this.g.crew && !this.g.crew.brawl.start(x))) return; x.awake = true; this.enter(x, 'fahrt', -NUM.start); this.emit(x, 'wake'); }
  sleep(id: string) { const x = this.list.get(id); if (!x || x.off) return; x.awake = false; this.enter(x, 'schlaf'); x.ring = -1; }
  emit(x: Prospector, kind: string, n?: number) { this.g.events.emit('machine', { id: x.id, kind, n, pos: x.pos }); }
  save(x: Prospector, auto = false) { const { lat, lon } = dirToLatLon(x.pos), h = dirToLatLon(x.home), { east, north } = eastNorth(x.up, _e, _n), s: Saved = { body: x.o.body, lat, lon, heading: Math.atan2(x.fwd.dot(east), x.fwd.dot(north)), hits: x.hits, struck: x.struck, off: x.off, battery: x.battery, home: [h.lat, h.lon] }; (this.flags.machines ??= {})[x.id] = s; if (auto) this.g.get('story')?.autosave?.(); }
  private here(x: Prospector) { return this.g.world.ref.id === x.o.body && !!this.g.terrain && this.g.surfaceId === x.o.body; }

  // ---------- Platz suchen ----------
  private place(x: Prospector) {
    const t = this.g.terrain!, R = this.g.world.ref.R, s: Saved | undefined = this.flags.machines?.[x.id]; if (s && s.body === x.o.body && s.lat !== undefined) { latLonToDir(s.lat, s.lon, x.pos); this.stand(x, t.heightAt(x.pos), s.heading); if (s.home) x.home.copy(latLonToDir(s.home[0], s.home[1], _v)).multiplyScalar(R + t.heightAt(_v)); return; }
    const c = x.o.at(); if (!c) return; const u = _u.copy(c).normalize().clone(), { east, north } = eastNorth(u, new Vector3(), new Vector3()); let best: Vector3 | null = null, bs = 1e9; const h0 = (hash(x.id) % 628) / 100;
    search: for (let r = 0; r <= 34; r += r < 12 ? 1.5 : 3) { const n = r ? Math.min(20, Math.ceil((6.283 * r) / 2.2)) : 1; for (let i = 0; i < n; i++) { const a = h0 + (i / n) * 6.283, p = u.clone().addScaledVector(east, (r * Math.cos(a)) / R).addScaledVector(north, (r * Math.sin(a)) / R).normalize(); p.multiplyScalar(R + t.heightAt(p)); const q = this.bad(x, p, true) * 40 + r; if (q < bs) { bs = q; best = p; } if (q === r) break search; } }
    if (!best) return; x.pos.copy(best); this.stand(x, t.heightAt(best), h0 - Math.PI); this.save(x);
  }
  stand(x: Prospector, h: number, heading: number) {
    const R = this.g.world.ref.R; x.pos.setLength(R + h); x.up.copy(x.pos).normalize(); const { east, north } = eastNorth(x.up, _e, _n); x.fwd.copy(north).multiplyScalar(Math.cos(heading)).addScaledVector(east, Math.sin(heading)).normalize(); x.home.copy(x.pos); this.g.terrain!.normalAt(x.pos, 1, x.nrm); x.placed = true; x.pose();
    this.unrock(x); const k = this.g.get('rocks'); if (k?.exclude) { x.rock = { c: x.pos.clone(), r: 2.6 }; k.exclude.add(x.rock); k.refresh?.(); }
  }
  private unrock(x: Prospector) { if (!x.rock) return; const k = this.g.get('rocks'); k?.exclude?.delete(x.rock); k?.refresh?.(); x.rock = null; }
  /** Schiff ist zu nah gelandet: Maschine rückt beiseite */
  private aside() { for (const x of this.list.values()) { if (!x.placed || !this.here(x) || x.pos.distanceTo(this.g.ship.pos) > NUM.ship) continue; const c = x.pos.clone(), m = this.flags.machines; if (m) delete m[x.id]; const at = x.o.at; x.o = { ...x.o, at: () => c }; this.place(x); x.o.at = at; } }
  /** Wie schlecht steht sie hier? 0 = gut. Beim Aufstellen (neu) strenger */
  private bad(x: Prospector, p: Vector3, fresh = false): number {
    const g = this.g, t = g.terrain!, u = _w.copy(p).normalize(), h = t.heightAt(p); let b = 0; const s = g.ship; if (s.landed || fresh) b += Math.max(0, NUM.ship - p.distanceTo(s.pos));
    if (fresh) { const L = g.get('story')?.landTarget?.() as Vector3 | null; if (L) b += Math.max(0, NUM.ship - L.distanceTo(p)); } else b += Math.max(0, p.distanceTo(x.home) - (x.o.leash ?? NUM.leash));
    const n = t.normalAt(p, 1, _nn).dot(u), tan = Math.sqrt(Math.max(0, 1 - n * n)) / Math.max(0.05, n); b += 12 * Math.max(0, tan - (fresh ? NUM.flat : NUM.slope)); const sea = (t as any).field?.seaLevel; if (sea !== undefined) b += 5 * Math.max(0, sea + (fresh ? 0.5 : 0.2) - h);
    if (fresh) { const { east, north } = eastNorth(u, _e, _n), R = g.world.ref.R; for (let i = 0; i < 8; i++) { const a = i * 0.785, q = _q0.copy(p).addScaledVector(east, 1.3 * Math.cos(a)).addScaledVector(north, 1.3 * Math.sin(a)); q.setLength(R + t.heightAt(q)); b += 6 * Math.max(0, Math.abs(q.sub(p).dot(_nn)) - 0.14); } }
    for (const k of g.get('rocks')?.nearest?.(p, fresh ? 2 : 0.95) ?? []) if (k.top > (fresh ? 0.6 : 0.24)) b += Math.max(0, k.r + (fresh ? 1.6 : 0.95) - k.pos.distanceTo(p)); return b + (this.roof(x, p, u, h, fresh ? 1.6 : 0.8) ? 3 : 0);
  }
  /** Gebautes oder Fels über dem Gelände (Höhle, Station) */
  private roof(x: Prospector, p: Vector3, u: Vector3, h: number, r: number): boolean {
    const E = this.g.get<Eva>('eva'); if (!E?.colliders?.size) return false; if (x.roofs.size > E.colliders.size) x.roofs.clear(); const R = this.g.world.ref.R, { east, north } = eastNorth(u, _e, _n);
    for (const c of E.colliders) { const geo = c.mesh.geometry as any; if (!geo.boundingSphere) geo.computeBoundingSphere(); let k = x.roofs.get(c); if (!k || !k.o.equals(c.origin)) { let root: Object3D = c.mesh; while (root.parent && root.parent.type !== 'Scene') root = root.parent; c.mesh.updateWorldMatrix(true, false); const m = c.mesh.matrixWorld.clone(), q = m.elements; q[12] += c.origin.x - root.position.x; q[13] += c.origin.y - root.position.y; q[14] += c.origin.z - root.position.z; x.roofs.set(c, (k = { inv: m.invert(), o: c.origin.clone() })); }
      if (_v.copy(p).applyMatrix4(k.inv).distanceTo(geo.boundingSphere.center) > geo.boundingSphere.radius + 3) continue; const bvh: MeshBVH = geo.boundsTree ?? (geo.boundsTree = new MeshBVH(geo));
      for (let i = 0; i < 5; i++) { const a = i * 1.571; _ray.origin.copy(p); if (i) _ray.origin.addScaledVector(east, r * Math.cos(a)).addScaledVector(north, r * Math.sin(a)); _ray.origin.setLength(R + h + 30); _ray.direction.copy(u).negate(); _ray.applyMatrix4(k.inv); const hit = bvh.raycastFirst(_ray, DoubleSide); if (hit && hit.distance < 30 - 0.35) return true; } } return false;
  }

  // ---------- Regeln ----------
  enter(x: Prospector, p: Phase, t = 0) { x.phase = p; x.t = t; x.blow = 0; if (p === 'schlag') { x.missed = false; x.cue = 0; } x.over = 0; x.open = p === 'horcht'; if (p !== 'horcht') x.fill = 0; }
  /** Messstrahl liegt auf dem Trichter (ruft scan je Bild) */
  private beam(x: Prospector, dt: number) {
    const B = this.g.crew?.brawl; if (!B) x.beamed = 2; if (x.phase === 'schlag') { x.over += dt; if (x.over > NUM.jam) { x.over = 0; this.g.get('scan')?.jam(); this.emit(x, 'jam'); } return; } if (!x.open) return; if (B) { B.shoot(x, dt); return; } x.fill = Math.min(1, x.fill + dt / NUM.beam); if (x.fill >= 1) this.hit(x);
  }
  /** abgeschaltet */ shut(x: Prospector) { x.off = true; x.awake = false; x.dead = 0; x.ring = -1; x.v = x.turn = 0; this.enter(x, 'aus'); this.emit(x, 'off', x.hits); }
  hit(x: Prospector) {
    x.hits++; x.fill = 0; x.open = false; this.emit(x, 'hit', x.hits); if (x.hits >= x.need) this.shut(x); else { this.enter(x, 'fahrt', -NUM.stun); this.emit(x, 'close'); } this.save(x, true);
  }
  /** Staubring erreicht die Figur am Boden */
  private strike(x: Prospector, E: Eva) {
    const g = this.g; if (g.settings.resist === 'ruhig') return; const d = _v.copy(E.pos).sub(x.ringAt); d.addScaledVector(E.up, -d.dot(E.up)); if (d.lengthSq() < 0.01) d.copy(x.fwd); d.normalize().multiplyScalar(NUM.knock).addScaledVector(E.up, NUM.knockUp); if (!E.knock(d)) return;
    x.struck++; E.o2 = Math.max(0, E.o2 - NUM.o2); g.pipeline.hurt = Math.min(1, g.pipeline.hurt + 0.55); const sc = g.get('scan'); if (sc?.active) sc.jam(); x.fill = 0; g.crew?.brawl.spill(); this.emit(x, 'struck', x.struck); this.save(x);
  }
  /** Schläge, die bis jetzt fällig sind; der letzte löst den Ring aus */
  blows(x: Prospector, E: Eva) { const pd = x.pos.distanceTo(E.pos); while (x.blow < NUM.blows.length && x.t >= NUM.blows[x.blow]) { x.blow++; this.emit(x, 'blow', x.blow); if (pd < 14 && E.grounded) E.dip -= 0.012 * (1 - pd / 14) * x.blow; this.fx.blow(x, x.blow); if (x.blow === NUM.blows.length) { x.ring = Math.max(0, x.t - NUM.blows[x.blow - 1]); x.passed = false; x.ringAt.copy(x.pos).addScaledVector(x.fwd, 0.275); this.fx.ring(x); this.emit(x, 'ring'); } } }
  /** aim: wen sie jagt (zu mehreren sagt das crew/brawl.ts; null = niemanden) */
  step(x: Prospector, dt: number, E: Eva, aim: Vector3 | null = E.pos) {
    x.mute = x.phase === 'fahrt' && x.t < 0 && !!x.o.wait?.(); if (!x.mute) x.t += dt;
    if (x.phase === 'fahrt') { if (x.t >= 0) this.steer(x, dt, aim); this.move(x, dt, x.t > 0 && x.t < NUM.drive - 0.35); if (x.t >= NUM.drive) { x.v = x.turn = 0; this.enter(x, 'anker', x.t - NUM.drive); this.emit(x, 'anchor'); } }
    else if (x.phase === 'anker') { this.move(x, dt, false); if (x.t >= NUM.anchor) this.enter(x, 'schlag', x.t - NUM.anchor); }
    if (x.phase === 'schlag') {
      this.blows(x, E);
      if (x.t >= NUM.hammer) { this.enter(x, 'horcht', x.t - NUM.hammer); this.emit(x, 'listen'); }
    } else if (x.phase === 'horcht') { const T = x.listen, more = x.fill > 0.5 && x.beamed > 0 ? NUM.grace : 0; if (x.t >= T + more) { this.enter(x, 'fahrt'); this.emit(x, 'close'); this.save(x); } }
    // Trichter folgt dem Spieler; beim Hämmern steht er, beim Horchen sucht er träge
    if (x.phase !== 'schlag' && aim) { const d = _v.copy(aim).sub(x.pos), r = _r.crossVectors(x.fwd, x.up), a = Math.atan2(d.dot(r), d.dot(x.fwd)), k = (x.phase === 'horcht' ? NUM.hornListen : NUM.horn) * dt; x.hornYaw = wrapPi(x.hornYaw + clamp(wrapPi(a - x.hornYaw), -k, k)); }
    if (x.phase === 'horcht' && !x.beamed) x.fill = Math.max(0, x.fill - NUM.fall * dt);
  }
  ringStep(x: Prospector, dt: number, E: Eva) {
    if (x.ring < 0) return; x.ring += dt; const r = x.ring * NUM.ringV; if (!x.passed) { const d = flat(E.pos, x.ringAt, E.up); if (d > NUM.ringR && r >= NUM.ringR) x.passed = x.missed = true; else if (r >= d) { x.passed = true; const t = this.g.terrain!, perch = E.grounded && t.altitude(E.pos) > 0.6; if (E.footH < NUM.ringH && !perch) this.strike(x, E); else if (E.state === 'air') this.flags.ring_ok = Math.min(9, (this.flags.ring_ok ?? 0) + 1); } } if (r > NUM.ringR) x.ring = -1;
  }

  // ---------- Fahren ----------
  /** Kurs: zum Spieler, außerhalb des Auslaufs nach Hause; um Hindernisse herum */
  private steer(x: Prospector, dt: number, aim: Vector3 | null) {
    if (x.o.fixed || (x.plan -= dt) > 0) return; x.plan = 0.25; const leash = x.o.leash ?? NUM.leash, chase = !!aim && aim.distanceTo(x.home) < leash + 8, T = chase ? aim! : x.home, d = _v.copy(T).sub(x.pos); d.addScaledVector(x.up, -d.dot(x.up)); const l = d.length(), stop = chase ? NUM.near : 2; if (l > 0.05) x.want.copy(d).divideScalar(l); else x.want.copy(x.fwd); x.go = 0; if (l < stop) return;
    const now = this.bad(x, x.pos), R = this.g.world.ref.R; for (const f of FAN) { const a = f * x.side; _d.copy(x.want).applyAxisAngle(x.up, a); let ok = true; for (const s of [0.8, 1.7]) { _p.copy(x.pos).addScaledVector(_d, s); _p.setLength(R + this.g.terrain!.heightAt(_p)); const b = this.bad(x, _p); if (b > 0 && b > now - 0.02) { ok = false; break; } } if (ok) { if (a) x.side = Math.sign(a); x.want.copy(_d); x.go = 1; return; } }
  }
  private move(x: Prospector, dt: number, on: boolean) {
    const g = this.g, R = g.world.ref.R, c = clamp(x.fwd.dot(x.want), -1, 1), an = Math.acos(c), sg = Math.sign(_c.crossVectors(x.fwd, x.want).dot(x.up)) || 1, go = on && !x.o.fixed; const tw = go && (x.go || x.want.lengthSq() > 0.5) && an > 0.03 ? sg * Math.min(NUM.turn, an * 2.5) : 0; x.turn = damp(x.turn, tw, 7, dt); if (Math.abs(x.turn) < 1e-3 && !tw) x.turn = 0;
    let v = go && x.go ? NUM.speed * saturate((0.75 - an) / 0.4) : 0; if (v > 0) { _p.copy(x.pos).addScaledVector(x.fwd, 0.5); _p.setLength(R + g.terrain!.heightAt(_p)); if (x.probe.distanceToSquared(_p) > 0.04) { x.probe.copy(_p); const b = this.bad(x, _p); x.held = b > 0 && b > this.bad(x, x.pos); } if (x.held) v = 0; }
    x.v += clamp(v - x.v, -NUM.accel * 1.6 * dt, NUM.accel * dt); if (x.v > 0.02 && x.v - NUM.accel * dt <= 0.02 && v > 0) this.emit(x, 'drive'); if (x.turn) x.fwd.applyAxisAngle(x.up, x.turn * dt); x.way[0] += (x.v - x.turn * 0.505) * dt; x.way[1] += (x.v + x.turn * 0.505) * dt;
    if (x.v > 0) { x.pos.addScaledVector(x.fwd, x.v * dt); x.pos.setLength(R + g.terrain!.heightAt(x.pos)); x.up.copy(x.pos).normalize(); } x.fwd.addScaledVector(x.up, -x.fwd.dot(x.up)).normalize(); if (x.v > 0 || x.turn) { g.terrain!.normalAt(x.pos, 0.9, _nn); x.nrm.lerp(_nn, 1 - Math.exp(-6 * dt)).normalize(); }
  }
  /** Der Rumpf schiebt die Figur weg (Kapselumriss, sanft) */
  private shove(x: Prospector, E: Eva, dt: number) {
    if (E.state === 'ladder') return; const d = _v.copy(E.pos).sub(x.pos), h = d.dot(x.up); if (h > 1.5 || h < -2 || d.lengthSq() > 9) return; const a = clamp(d.dot(x.fwd), -NUM.half, NUM.half); d.addScaledVector(x.up, -h).addScaledVector(x.fwd, -a); let l = d.length(); if (l < 1e-3) { d.crossVectors(x.fwd, x.up); l = d.length(); } const o = NUM.rad + 0.36 - l; if (o <= 0) return; d.divideScalar(l); const r = E.pos.length(); E.pos.addScaledVector(d, Math.min(o, 2.5 * dt + o * (1 - Math.exp(-14 * dt)))); E.pos.setLength(r); const n = E.vel.dot(d); if (n < x.v * 0.5) E.vel.addScaledVector(d, -n);
  }

  // ---------- Schleife ----------
  update(dt: number) {
    if (dt <= 0) return; this.sync(); const g = this.g, E = g.get<Eva>('eva'), st = g.get('story'), foot = g.mode === 'eva' && !!E?.active; let near: Prospector | null = null, nd = 1e9; const B = g.crew?.brawl ?? null, menu = !!g.get('ui')?.menuOpen; /* Menü offen: alles bleibt, wie es ist; die anderen kämpfen weiter */ if (menu && !B) return; this.dodge = false; let tip: Prospector | null = null; for (const x of this.list.values()) {
      B?.sync(x, dt, this.here(x)); if (!this.here(x)) { if (x.placed) { x.placed = false; this.unrock(x); this.fx.drop(x); x.roofs.clear(); } if (x.awake) this.enter(x, 'fahrt'); x.ring = -1; continue; }
      if (!x.placed) { this.place(x); if (!x.placed) continue; } if (x.off) x.dead += dt; const d = foot ? E.pos.distanceTo(x.pos) : 1e9, me = foot && !E.locked && !st?.cine && !st?.recovering && d < NUM.far && !menu, live = B ? B.live(x) : me; if (x.beamed > 0) x.beamed--; x.lit = x.beamed > 0 && x.open;
      if (!x.awake && !x.off && x.o.near && live && (B ? B.close(x) : d) < (x.o.near === true ? NUM.near0 : x.o.near)) this.wake(x.id); if (foot) this.shove(x, E, dt); if (!x.awake) { x.pose(); continue; }
      if (live) { if (B) B.step(x, dt, E); else this.step(x, dt, E); if (me) this.ringStep(x, dt, E); else if (x.ring >= 0) { /* geht mich nichts an: bin an Bord oder im Menü */ x.passed = true; if ((x.ring += dt) * NUM.ringV > NUM.ringR) x.ring = -1; } if (me && d < nd) { nd = d; near = x; } if (x.awake && me) this.cue(x, E); if (x.cue && x === near) tip = x; } else if (x.phase !== 'fahrt' || x.t > 0) { this.enter(x, 'fahrt'); x.ring = -1; x.v = x.turn = 0; } x.pose();
    }
    this.active = near; const A = this.active, hot = A && nd < 40 ? saturate((40 - nd) / 14) * (A.phase === 'schlag' ? 1 : A.phase === 'horcht' ? 0.8 : 0.65) : 0; this.heat = hot || this.heat > 0.002 ? damp(this.heat, hot, hot > this.heat ? 1.2 : 0.45, dt) : 0;
    const F = !!A && nd < NUM.fight, sc = g.get('scan'); if (sc && F !== this.fighting) { this.fighting = F; sc.fight = F; } this.coach(sc && F ? tip : null); this.gauge(F ? A : null);
  }
  /** Sekunden, bis die Front bei der Figur ist, auch schon vor dem letzten Schlag; rechnet mit, wohin sie gerade geht. −1 = kommt nicht an */
  private eta(x: Prospector, E: Eva): number {
    const last = NUM.blows[NUM.blows.length - 1], t0 = x.ring >= 0 ? (x.passed ? NaN : -x.ring) : x.phase === 'schlag' && x.blow < NUM.blows.length ? last - x.t : x.phase === 'anker' ? NUM.anchor - x.t + last : NaN; if (t0 !== t0) return -1;
    const c = x.ring >= 0 ? x.ringAt : _p.copy(x.pos).addScaledVector(x.fwd, 0.275), d = _r.copy(E.pos).sub(c); d.addScaledVector(E.up, -d.dot(E.up)); const l = d.length(), to = l > 0.05 ? -E.vel.dot(d) / l : 0, w = Math.max(t0, (l + NUM.ringV * t0) / (NUM.ringV + to)); return NUM.ringV * (w - t0) > NUM.ringR + (x.cue ? 0.5 : 0) ? -1 : w;
  }
  /** Absprung: Anlauf 0,2 s, dann ist die Sohle von t1 bis t2 über Ringhöhe. Erst „bereit“, dann „jetzt“; wer auf „jetzt“ sofort oder bis gut eine halbe Sekunde später drückt, kommt über den Ring. Der Hinweis springt nie zurück */
  private cue(x: Prospector, E: Eva) {
    if (x.phase !== 'schlag' && !x.rolling) x.cue = 0; const w = this.eta(x, E), gr = E.grav, v = Eva.jumpV(gr), q = v * v - 2 * gr * (NUM.ringH + 0.02); if (w <= 0 || q <= 0) { x.cue = 0; return; }
    const s = Math.sqrt(q), t1 = JUMP_WINDUP + (v - s) / gr, t2 = JUMP_WINDUP + (v + s) / gr; if (E.grounded && w >= t1 + 0.07 && w <= t1 + (t2 - t1) * 0.62) this.dodge = true; if (!E.grounded || E.jumpT >= 0) { if (x.cue === 2) x.cue = 0; return; } if (x.phase === 'anker') return;
    const open = Math.min(t2, t1 + NUM.late - NUM.lead) + NUM.lead; if (w <= t1) x.cue = 0; else if (w <= open) x.cue = 2; else if (x.cue < 2) { if (!x.cue) x.span = w - open; x.cue = 1; } x.ready = w - open;
  }
  /** Tastenhinweis zum Absprung, bis man dreimal über den Ring gekommen ist */
  private coach(x: Prospector | null) {
    const c = x && this.g.settings.resist !== 'ruhig' && (this.flags.ring_ok ?? 0) < 3 ? x.cue : 0, p = c === 1 ? Math.round(20 * saturate(1 - x!.ready / Math.max(0.1, x!.span))) / 20 : 0, k = c * 10 + p; this.coached = c > 0; if (k === this.tip) return; this.tip = k;
    this.g.get('ui')?.prompt?.('machine', c === 2 ? L('Jetzt springen', 'Jump now') : c === 1 ? L('Bereit zum Springen', 'Get ready to jump') : null, c === 2 ? { key: 'LEER', hot: true } : { progress: p });
  }
  /** Anzeige am Trichter: Fortschritt des Strahls als Ring, darunter eine Raute je nötigem Treffer */
  private gauge(x: Prospector | null) {
    const name = x ? this.g.crew?.brawl.label(x) ?? L('Schürfer', 'Prospector') : ''; if (x === this.gauged && name === this.named) return; this.gauged = x; this.named = name; this.g.get('ui')?.marker?.('schuerfer_ziel', x ? { pos: () => x.horn(), label: name, kind: 'gauge', edge: true, gauge: () => ({ p: x.fill, on: x.open && !(x.rolling && this.coached), n: x.hits, of: x.need, r: 0.2 }) } : null);
  }
  late(dt: number) { this.fx.late(dt, this.list, this.active); }
}
const JUMP = () => L('Kurz vor dem Staubring springen oder mehr als 10 m Abstand halten', 'Jump just before the dust ring, or stay more than 10 m away');
/** Trichtermündung aus schuerfer.glb: Höhe, Drehkranz vor der Mitte, Ausladung */ const HORN = [1.345, 0.2, 0.243];
/** Ausweichkurse, nächstliegende zuerst */ const FAN = [0, 0.45, -0.45, 0.9, -0.9, 1.35, -1.35, 1.9, -1.9, 2.6, -2.6];
const flat = (a: Vector3, b: Vector3, up: Vector3) => { const d = _c.copy(a).sub(b); return d.addScaledVector(up, -d.dot(up)).length(); };
const hash = (s: string) => { let h = 7; for (let i = 0; i < s.length; i++) h = (h * 31 + s.charCodeAt(i)) >>> 0; return h; };
const _s = new Vector3(), _v = new Vector3(), _w = new Vector3(), _f = new Vector3(), _d = new Vector3(), _p = new Vector3(), _c = new Vector3(), _r = new Vector3(), _u = new Vector3(), _e = new Vector3(), _n = new Vector3(), _nn = new Vector3(), _q0 = new Vector3(), _ray = new Ray(); void Mesh;
