import { Quaternion, Vector3 } from 'three';
import type { CrewGame, Head, HeadsApi, Member, Pose, Slot } from './types'; import { HEADS } from './types'; import type { PosFn } from '../story/ctx'; import { BODIES } from '../world/bodies'; import { MAST, RAISED } from '../entities/ship/exterior'; import { HeadView } from './ui/head'; import { L } from '../core/i18n';
import { clamp, DEG, lookQuat, smoothstep, wrapPi } from '../core/math'; import './ui/head.css';
/** Ort in Schiffsachsen, Mitte und halbe Breite des Schwenks, Nicken von/bis, erster Blick (Gieren, Nicken), alles in Grad. free: wie weit der Rumpf ins Bild ragt, je 15° Gieren ab vorn nach links; Mast und Heck sehen darüber frei, der Bauch darunter (tools/ship/heads.mjs) */
export interface Port { pos: Vector3; mid: number; half: number; lo: number; hi: number; start: readonly [number, number]; free: readonly number[]; /** mit ausgefahrenem Fahrwerk */ gear?: readonly number[] }
export const PORTS: Readonly<Record<Head, Port>> = {
  mast: { pos: new Vector3(-1.02, 3.09, 6.38), mid: 0, half: 180, lo: -25, hi: 90, start: [0, 4], free: [-6, -17, -31, -39, -32, -24, -24, -24, -48, -48, -38, -35, -38, -32, -33, -27, -33, -31, -16, -18, -24, -19, -14, -6] },
  belly: { pos: new Vector3(0, -1.62, -8.2), mid: 0, half: 180, lo: -90, hi: 15, start: [0, -35], free: [31, 31, 31, 30, 29, 24, 23, 18, 13, 7, 4, 2, 2, 2, 4, 7, 13, 18, 23, 24, 29, 30, 31, 31], gear: [31, 31, 31, 30, 29, 24, 23, 18, 13, -21, -3, -10, 2, -10, -3, -21, 13, 18, 23, 24, 29, 30, 31, 31] },
  stern: { pos: new Vector3(0, 2.3, 7.35), mid: 180, half: 150, lo: -60, hi: 60, start: [180, -10], free: [26, 23, -10, -17, -12, -9, -10, -32, -32, -26, -30, -33, -31, -33, -30, -26, -32, -32, -10, -9, -12, -17, 12, 24] },
};
/** Zahlen der Köpfe (docs/CREW.md 5.2, 5.3) */ export const POWER = { /** s halten */ hold: 0.4, /** s Wirkung */ sec: 6, /** s bis zur nächsten eigenen */ rest: 10, beam: 1.6, cool: 3, speed: 1.25, /** ab dieser Hitze geht die Kraft in die Kühlung */ hot: 0.6 }; export const ZOOM = 18;
const KIND = ['beam', 'cool', 'speed'] as const; export type Gift = (typeof KIND)[number]; interface Grant { from: Slot; to: Slot; kind: Gift; until: number }
/** gewünschte freie Sicht eines Kopfes */ export interface Sight { slot: Slot; pos: PosFn; label: string }
/** Sensorköpfe Mast, Bauch, Heck: Bild, Blick, Strahl, Kraft geben (docs/CREW.md 5.1 bis 5.3). Der Blick steht fest im Raum: in den Achsen des Bezugskörpers, im Reiseflug in Trägheitsachsen */
export class Heads implements HeadsApi {
  name = 'heads'; locked = false; /** wahrer Ort, dem der Kopf von selbst folgt (T im Eis) */ chase: Vector3 | null = null; /** V: Blick vom eigenen Sitz in der Kabine statt durch den Kopf */ cabin = false; /** Bildwinkel jetzt und Ziel, Grad */ fov = 62; zoom = 62; /** Blende 1..0 nach dem Umschalten */ shutter = 0; /** s seit dem letzten Umschalten */ since = 0; /** Halten der Krafttaste 0..1 */ hold = 0; /** eigene Kraft: wirkt bis, wieder bereit ab (Uhr der Mannschaft) */ gaveTill = 0; ready = 0; /** der Rumpf verdeckt die Bildmitte */ blocked = false;
  private dir = new Vector3(0, 0, -1); private up = new Vector3(0, 1, 0); private inert = false; private was: Head | null = null; private held = 0; private spent = false; private turn = 0; private gifts: Grant[] = []; private given = new Map<Slot, number>(); private view: HeadView | null = null; private mine: { pos: PosFn; label: string } | null = null; private told = { t: 0, k: '0,0,0,0' }; private others = new Map<Slot, { body: number; dir: Vector3; until: number }>(); private camWas = false; private shut = 0;
  constructor(readonly g: CrewGame) { }
  init() {
    const g = this.g, C = g.crew; C.onEvent((from, kind, v) => { if (kind === 'power') this.gift(from, v); else if (kind === 'sight') this.wants(from, v); }); g.events.on('story', () => { this.mine = null; }); g.events.on('mode', () => { this.hold = this.held = 0; });
    if (g.get('ui')?.hudEl) this.view = new HeadView(this);
  }
  /** mein Kopf, auch wenn ich gerade in die Kabine sehe */ get head(): Head | null { const g = this.g, m = g.crew.my; return (g.mode === 'flight' || g.mode === 'cruise') && !m.body && !g.crew.pilot && HEADS.includes(m.station as Head) ? (m.station as Head) : null; }
  get on(): boolean { return !this.cabin && this.head !== null; }
  /** an Bord und nicht am Steuer */ private get aboard() { const g = this.g; return (g.mode === 'flight' || g.mode === 'cruise') && !g.crew.my.body && !g.crew.pilot && !g.get('story')?.recovering; }
  /** Platz am Kopf h nehmen. Der Blick bleibt auf dem, was man gerade ansieht, wenn dieser Kopf es auch sieht; der Bauch sucht dicht über Land den Boden */
  /** vom Bild des Kopfes auf den eigenen Sitz in der Kabine und zurück (V, Schlussbild) */
  seat(on: boolean) { if (!this.head || on === this.cabin) return; this.cabin = on; this.cut(); const g = this.g, fl = g.get('flight'); if (fl) { fl.cam = on ? 'cockpit' : 'chase'; if (on) fl.resetHead(); } g.events.emit('camera', on ? 'cockpit' : 'chase'); }
  go(h: Head) { const C = this.g.crew; if (C.pilot || C.my.body) return; const old = this.on, s = this.g.ship, near = h === 'belly' && this.g.mode === 'flight' && this.g.world.ref.landable && s.alt < 4000, keep = old && !near && this.clear(h, _a.copy(this.dir).applyQuaternion(this.toShip(_q))); C.my.station = h; this.cabin = false; this.was = h; if (!keep) this.gaze(h); this.cut(); this.g.events.emit('head', { head: h }); }
  /** Bild umgeschaltet: kurze Blende, neue Belichtung */ cut() { this.shutter = this.shut = 1; this.since = 0; this.turn = 0; const p = this.g.pipeline; if (p) p.resetExposure = true; }
  /** Achsen des Raums, in dem der Blick feststeht → Achsen des Bezugskörpers ist die Umkehrung */ private frame(out: Quaternion) { return this.inert ? out.copy(this.g.world.inertialQuat(this.g.world.ref.id)) : out.identity(); }
  /** Raum → Schiffsachsen */ private toShip(out: Quaternion) { return out.copy(this.frame(_qf).multiply(this.g.ship.quat)).invert(); }
  private gaze(h: Head) { const P = PORTS[h], q = this.toShip(_q).invert(); dirOf(P.start[0] * DEG, P.start[1] * DEG, this.dir).applyQuaternion(q); this.vertical(this.up, q); this.fov = this.zoom = this.g.settings.fov; }
  /** oben: nahe an einem Körper dessen Lot, weit draußen das Oben des Schiffs beim Hinsetzen */ private vertical(out: Vector3, q: Quaternion) { return this.near ? out.copy(this.g.ship.pos).normalize().applyQuaternion(this.frame(_qf)) : out.set(0, 1, 0).applyQuaternion(q); }
  private get near() { const g = this.g; return g.mode === 'flight' && g.ship.alt < g.world.ref.R * 1.5 && g.world.ref.id !== 'sun'; }
  onRef(from: string, to: string) { if (this.inert) return; const w = this.g.world, q = _q.copy(w.inertialQuat(to)).invert().multiply(w.inertialQuat(from)); this.dir.applyQuaternion(q); this.up.applyQuaternion(q); }

  update(dt: number) {
    const g = this.g, C = g.crew, i = g.input, fl = g.get('flight'), m = C.my, s = g.ship; this.shutter = this.shut = Math.max(0, this.shut - dt / 0.3); if (this.inert !== (g.mode === 'cruise')) { const q = _q.copy(g.world.inertialQuat(g.world.ref.id)); if (this.inert) q.invert(); this.dir.applyQuaternion(q); this.up.applyQuaternion(q); this.inert = !this.inert; }
    this.expire(); this.tell(dt); if (this.aboard && dt > 0) this.keys(); const h = this.head, on = this.on;
    if (h !== this.was) { this.was = h; if (h) { this.gaze(h); this.cut(); } this.cabin = false; }
    if (on && fl && !g.get('ui')?.photoOn) fl.cam = 'chase'; else if (this.camWas && !on && fl && fl.cam === 'chase' && !C.pilot) fl.cam = 'cockpit'; this.camWas = on;
    if (!h || !on) { this.hold = this.held = 0; this.view?.update(dt); return; }
    this.since += dt; if (dt > 0 && !g.get('ui')?.menuOpen) { this.follow(h); this.look(dt, i); } this.limit(h, m); if (dt > 0) this.give(dt);
    // Bild
    const v = g.view, q = this.frame(_q2).invert(), f = _f.copy(this.dir).applyQuaternion(q), u = _u.copy(this.up).applyQuaternion(q); this.place(h, v.pos); if (fl) v.pos.addScaledVector(_a.copy(fl.shakeOff).applyQuaternion(s.quat), 0.6); lookQuat(f, u, v.quat); v.fov = this.fov; v.near = 0.12; v.focus.copy(s.pos); v.focusOn = true; this.view?.update(dt);
  }
  /** Köpfe am Rumpf zeigen, wohin ihr Spieler sieht. Sitzen mehrere am selben, gilt der erste */
  late() { const g = this.g, X = g.get('shipView')?.ext; if (!X?.ready || g.mode === 'dive') return; const d = { mast: null, belly: null, stern: null } as Record<Head, Vector3 | null>; for (const m of g.crew.members) { const h = m.station as Head; if (!m.lost && !m.body && HEADS.includes(h) && !d[h]) d[h] = dirOf(m.aim.yaw, m.aim.pitch, new Vector3()); } X.sensors(d, this.on ? this.head : null, PORTS.belly.pos, PORTS.stern.pos); }
  /** Plätze: 2 Mast, 3 Bauch, 4 Heck; zu zweit wechselt 2 zwischen Mast und Bauch. Im Flug setzt sich jeder von selbst, landend bleibt man, wo man ist */
  private keys() {
    const g = this.g, C = g.crew, i = g.input, m = C.my; if (this.locked || g.get('ui')?.menuOpen) return; const now = HEADS.includes(m.station as Head) ? (m.station as Head) : null;
    if (!now && (g.mode === 'cruise' || !g.ship.landed)) { this.go(HEADS[this.turnOf() % 3]); return; } for (let k = 0; k < 3; k++) if (i.pressed('seat' + (k + 2))) { this.go(k === 0 && now === 'mast' && !this.cabin && C.n === 2 ? 'belly' : HEADS[k]); return; }
    if (now && i.padTap('autoland') && g.get('ice')?.state !== 'läuft') { this.go(HEADS[(HEADS.indexOf(now) + 1) % 3]); return; }
    if (now && i.pressed('view')) this.seat(!this.cabin);
  }
  /** mein Rang unter denen, die an Bord sind und nicht fliegen */ private turnOf() { return this.g.crew.active.filter((m) => m.slot < this.g.crew.me && m.station !== 'pilot' && !m.body).length; }
  /** wohin sich dieser Kopf dreht: Maus um das Lot und die Querachse, Q/E ein Achtelkreis, Rad oder W/S näher */
  private look(dt: number, i: CrewGame['input']) {
    const wide = this.g.settings.fov, l = i.look(), k = (0.9 * this.fov) / 62; this.zoom = clamp(this.zoom * Math.exp(i.wheel * 0.14 - (i.held('forward') - i.held('back')) * 1.1 * dt), ZOOM, wide); this.fov += (this.zoom - this.fov) * (1 - Math.exp(-12 * dt)); if (i.pressed('rollLeft')) this.turn += Math.PI / 4; if (i.pressed('rollRight')) this.turn -= Math.PI / 4; const t = clamp(this.turn, -3.4 * dt, 3.4 * dt); this.turn -= t;
    const want = _a.copy(this.up); if (this.near) this.vertical(want, _q); /* das Lot wandert mit; der Blick bleibt, nur das Bild richtet sich auf */ if (this.up.dot(want) < -0.98) this.up.addScaledVector(_b.set(this.up.y, this.up.z, this.up.x), 0.1).normalize(); this.up.lerp(want, 1 - Math.exp(-1.6 * dt)).normalize();
    const d = this.dir, U = this.up, el = Math.asin(clamp(d.dot(U), -1, 1)), to = clamp(el - l.y * k, -STEEP, STEEP); _b.copy(d).addScaledVector(U, -d.dot(U)); if (_b.lengthSq() < 1e-8) _b.crossVectors(U, Math.abs(U.x) < 0.8 ? _x : _z); _b.normalize().applyAxisAngle(U, t - l.x * k); d.copy(_b).multiplyScalar(Math.cos(to)).addScaledVector(U, Math.sin(to)).normalize();
    if (this.chase) { const w = _a.copy(this.chase).sub(this.g.view.pos).normalize().applyQuaternion(this.frame(_qf)), a = d.angleTo(w); if (a > 1e-4) d.lerp(w, Math.min(1, (Math.min(1.7, a * 4) * dt) / a)).normalize(); }
  }
  /** Der Kopf führt nach: Was fast in der Mitte steht (gewünschtes Ziel oder Messziel), bleibt dort, auch wenn es am Himmel wandert. Eis und Maschinen muss man selbst halten */
  private follow(h: Head) {
    const c = this.g.get('scan')?.current as { id: string; pos(): Vector3 | null; beam?: unknown } | null, mine = this.mine?.pos(), own = this.mine, q = this.frame(_q2), dirTo = (p: Vector3) => _e.copy(p).sub(this.place(h, _c)).normalize().applyQuaternion(q); let key: unknown = null, t: Vector3 | null = null;
    if (mine && dirTo(mine).angleTo(this.dir) < 0.14) { key = own; t = _e; } else if (c && (!c.beam || c.id.startsWith('find_'))) { const p = c.pos(); if (p && dirTo(p).angleTo(this.dir) < 0.14) { key = c.id; t = _e; } } if (t && key === this.trail.key && this.trail.at.angleTo(t) < 0.06) this.dir.applyQuaternion(_q3.setFromUnitVectors(this.trail.at, t)).normalize(); this.trail.key = t ? key : null; if (t) this.trail.at.copy(t);
  }
  private trail: { key: unknown; at: Vector3 } = { key: null, at: new Vector3() };
  /** Grenzen des Kopfes gleiten mit dem Schiff: dreht es sich weit genug, nimmt es den Blick mit */
  private limit(h: Head, m: Member) { const P = PORTS[h], q = this.toShip(_q), a = _a.copy(this.dir).applyQuaternion(q), yaw = Math.atan2(-a.x, -a.z), pitch = Math.asin(clamp(a.y, -1, 1)), p = clamp(pitch, P.lo * DEG, P.hi * DEG), off = wrapPi(yaw - P.mid * DEG), y = P.half >= 180 ? yaw : wrapPi(P.mid * DEG + clamp(off, -P.half * DEG, P.half * DEG)); if (Math.abs(p - pitch) > 1e-6 || Math.abs(wrapPi(y - yaw)) > 1e-6) { dirOf(y, p, a); this.dir.copy(a).applyQuaternion(q.invert()).normalize(); } m.aim.yaw = y; m.aim.pitch = p; this.blocked = !this.clear(h, a); }

  // ---------- Ort und freie Sicht ----------
  /** wahrer Ort eines Kopfes; der Mastkopf fährt nachts mit dem Lichtmast ganz aus */
  place(h: Head, out: Vector3) { const g = this.g, V = g.get('shipView'), e = V?.ext; if (h === 'mast' && e?.mast > RAISED) out.copy(MAST.foot).addScaledVector(MAST.axis, 0.89 + 3 * MAST.len * 0.96 * smoothstep(0, 1, e.mast)); else out.copy(PORTS[h].pos); return out.applyQuaternion(g.ship.quat).add(V?.pos ?? g.ship.pos); }
  /** Richtung in Schiffsachsen: innerhalb des Schwenks und am Rumpf vorbei? */
  clear(h: Head, d: Vector3): boolean { const P = PORTS[h], p = Math.asin(clamp(d.y / (d.length() || 1), -1, 1)) / DEG, y = Math.atan2(-d.x, -d.z) / DEG; if (p < P.lo - 1 || p > P.hi + 1 || Math.abs(wrapPi((y - P.mid) * DEG)) > (P.half + 1) * DEG) return false; const T = P.gear && this.g.ship.gear > 0.5 ? P.gear : P.free, k = (((y / 15) % 24) + 24) % 24, i = Math.floor(k), f = T[i % 24] + (T[(i + 1) % 24] - T[i % 24]) * (k - i); return h === 'belly' ? p < f : p > f; }
  /** sähe dieser Kopf den Ort p, wenn man ihn dorthin dreht? Was der Himmelskörper verdeckt, prüft, wer fragt */ sees(p: Vector3, h: Head): boolean { this.place(h, _c); return this.clear(h, _c.subVectors(p, _c).normalize().applyQuaternion(_q.copy(this.g.ship.quat).invert())); }
  /** Kopf, der p sieht: am liebsten der eigene */ seer(p: Vector3): Head | null { const own = this.head; if (own && this.sees(p, own)) return own; return HEADS.find((h) => this.sees(p, h)) ?? null; }
  pose(slot: Slot, out: Pose): boolean {
    const C = this.g.crew, m = C.members.find((x) => x.slot === slot); if (!m || m.body || !HEADS.includes(m.station as Head)) return false; if (m.me) { if (!this.on) return false; out.pos.copy(this.g.view.pos); out.quat.copy(this.g.view.quat); return true; }
    this.place(m.station as Head, out.pos); const q = this.g.ship.quat; lookQuat(dirOf(m.aim.yaw, m.aim.pitch, _f).applyQuaternion(q), this.near ? _u.copy(this.g.ship.pos).normalize() : _u.set(0, 1, 0).applyQuaternion(q), out.quat); return true;
  }

  // ---------- Kraft geben ----------
  /** gerade geschenkte Kraft, null = keine */ gifted(kind: Gift, slot: Slot = this.g.crew.me): Grant | null { return this.gifts.find((x) => x.kind === kind && (kind === 'cool' || x.to === slot)) ?? null; }
  boost(what: Gift, slot: Slot = this.g.crew.me): number { return this.gifted(what, slot) ? POWER[what] : 1; }
  /** wem sie jetzt am meisten hilft: erst einem, der misst oder bricht, dann der Kühlung, dann dem Steuer */
  need(): { to: Slot; kind: Gift } | null {
    const g = this.g, C = g.crew, busy = C.members.filter((m) => !m.me && !m.lost && !m.away && (m.beam > 0 || C.figure(m.slot)?.scanning)), P = C.members.find((m) => m.station === 'pilot' && !m.lost), dry = busy.find((m) => !this.gifted('beam', m.slot)) ?? busy[0]; if (dry) return { to: dry.slot, kind: 'beam' };
    if (g.mode === 'flight' && g.ship.hullHeat > POWER.hot) return { to: P?.slot ?? C.me, kind: 'cool' }; return P && !P.me && g.mode === 'flight' && !g.ship.landed && !g.get('flight')?.auto ? { to: P.slot, kind: 'speed' } : null;
  }
  private give(dt: number) {
    const g = this.g, C = g.crew, i = g.input, now = C.now(), down = !this.locked && i.held('up') > 0.3 && !g.get('ui')?.menuOpen; if (!down) { this.held = this.hold = 0; this.spent = false; return; } if (this.spent || now < this.ready || g.get('story')?.cine /* im Film gehört das Bild der Szene */) { this.hold = 0; return; } this.held += dt; this.hold = Math.min(1, this.held / POWER.hold); if (this.held < POWER.hold) return; this.spent = true; this.hold = 0; const n = this.need();
    if (!n) { g.get('ui')?.notify?.(L('Gerade braucht niemand Kraft', 'Nobody needs power right now')); return; } this.gaveTill = now + POWER.sec; this.ready = now + POWER.rest; C.event('power', n.to, KIND.indexOf(n.kind)); C.sound.crew('power_give'); g.get('ui')?.notify?.(n.kind === 'beam' ? L(`Kraft für ${this.nameOf(n.to)}: der Strahl misst schneller`, `Power for ${this.nameOf(n.to)}: the beam scans faster`) : n.kind === 'cool' ? L('Kraft für die Kühlung', 'Power for the cooling') : L(`Kraft für ${this.nameOf(n.to)}: das Schiff darf schneller`, `Power for ${this.nameOf(n.to)}: the ship may go faster`));
  }
  private nameOf(s: Slot) { return this.g.crew.members.find((m) => m.slot === s)?.name ?? '?'; }
  /** Geschenk aus dem Netz: nur von einem, der an Bord an einem Kopf sitzt, und nicht öfter, als er darf */
  private gift(from: Slot, v: number[]) {
    const C = this.g.crew, now = C.now(), F = C.members.find((m) => m.slot === from), T = C.members.find((m) => m.slot === v[0]), kind = KIND[v[1]]; if (!F || !T || !kind || F.body || F.station === 'pilot' || (kind === 'beam' && from === v[0]) || (kind === 'speed' && T.station !== 'pilot') || now - (this.given.get(from) ?? -99) < POWER.rest - 1.5) return; this.given.set(from, now);
    const old = this.gifts.find((x) => x.to === T.slot && x.kind === kind); if (old) old.until = Math.min(now + 2 * POWER.sec, old.until + POWER.sec); /* zwei Geschenke verlängern, sie verstärken nicht */ else this.gifts.push({ from, to: T.slot, kind, until: now + POWER.sec }); if (T.me && !F.me) { C.sound.crew('power_get'); this.g.get('ui')?.notify?.(L(`${F.name} gibt dir Kraft`, `${F.name} gives you power`)); }
  }
  private expire() { const now = this.g.crew.now(); if (this.gifts.some((x) => x.until < now)) this.gifts = this.gifts.filter((x) => x.until >= now); }

  // ---------- Freie Sicht: was ein Kopf sehen möchte, weiß auch das Steuer ----------
  target(p: PosFn | null, label = '') { this.mine = p ? { pos: p, label } : null; }
  /** Ort, den der eigene Kopf gerade sehen soll */ get wish(): Vector3 | null { return this.mine?.pos() ?? null; }
  /** alle Wünsche, der eigene eingeschlossen, solange der Betreffende an einem Kopf sitzt */
  sights(): Sight[] { const C = this.g.crew, w = this.g.world, now = C.now(), a: Sight[] = []; for (const [slot, x] of this.others) { const m = C.members.find((q) => q.slot === slot); if (!m || m.lost || m.body || x.until < now || !HEADS.includes(m.station as Head)) continue; const id = BODIES[x.body]?.id, far = new Vector3(); a.push({ slot, label: BODIES[x.body]?.name ?? '', pos: () => (id ? (w.ref.id === id ? far.set(0, 0, 0) : w.bodyPos(id)) : far.copy(x.dir).applyQuaternion(_q.copy(w.inertialQuat(w.ref.id)).invert()).multiplyScalar(1e12)) }); } if (this.mine && this.head) a.push({ slot: C.me, ...this.mine }); return a; }
  /** eigenen Wunsch den anderen sagen: Himmelskörper oder Richtung unter den Sternen; nach einer Änderung und alle 5 s */
  private tell(dt: number) { this.told.t -= dt; const g = this.g, w = g.world, p = this.mine && this.head ? this.mine.pos() : null; let v = [0, 0, 0, 0]; if (p) { const n = BODIES.findIndex((b) => p.distanceTo(w.ref.id === b.id ? _z0 : w.bodyPos(b.id)) < b.R * 0.5), d = _a.copy(p).sub(g.ship.pos).normalize().applyQuaternion(w.inertialQuat(w.ref.id)); v = [n + 1, n < 0 ? +d.x.toFixed(2) : 0, n < 0 ? +d.y.toFixed(2) : 0, n < 0 ? +d.z.toFixed(2) : 1]; } const k = v.join(); if (k === this.told.k ? !p || this.told.t > 0 : this.told.t > 3.8 && !!p) return; this.told = { t: 5, k }; g.crew.event('sight', ...v); }
  private wants(from: Slot, v: number[]) { if (from === this.g.crew.me) return; const n = v[0]; if (!Number.isInteger(n) || n < 0 || n > BODIES.length || v.length < 4) return; const d = new Vector3(v[1], v[2], v[3]); if (!n && !v[1] && !v[2] && !v[3]) { this.others.delete(from); return; } if (d.lengthSq() < 0.5 || d.lengthSq() > 2) return; this.others.set(from, { body: n - 1, dir: d.normalize(), until: this.g.crew.now() + 12 }); }
}
/** Richtung in Schiffsachsen: Gieren nach links, Nicken nach oben (rad) */ export const dirOf = (yaw: number, pitch: number, out: Vector3) => out.set(-Math.sin(yaw) * Math.cos(pitch), Math.sin(pitch), -Math.cos(yaw) * Math.cos(pitch));
const STEEP = 88 * DEG, _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _e = new Vector3(), _q3 = new Quaternion(), _f = new Vector3(), _u = new Vector3(), _q = new Quaternion(), _q2 = new Quaternion(), _qf = new Quaternion(), _x = new Vector3(1, 0, 0), _z = new Vector3(0, 0, 1), _z0 = new Vector3();
