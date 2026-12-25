import { Quaternion, Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game';
import { clamp, fmtDist, saturate, smoothstep } from '../core/math'; import { L } from '../core/i18n';
/** Wegführung: kennt das laufende Ziel der Handlung, gibt weite Strecken schneller frei, fliegt, taucht oder geht auf Wunsch selbst hin (T) und meldet sich,
 *  wenn jemand sich verirrt. Schiff, Kapsel und Anzug fragen hier nach; die Handlung selbst weiß davon nichts. */
export class Guide implements GameSystem {
  name = 'guide'; /** Zielort (wahr) */ readonly pos = new Vector3(); has = false; dist = Infinity; /** Automatik führt */ auto = false; /** T wurde in diesem Bild hier verbraucht */ used = false; kind = 'wait'; r = 0;
  /** Ziel verlangt mehr als nur in die Nähe */ private close = false; private key: unknown = null; private best = Infinity; private lost = 0; private told = 0; private stuck = 0; private tries = 0; private prev = new Vector3(); private side = 1; private detour = 0; private leg: Vector3 | null = null; private busy = false; private readonly way = new Vector3(); private readonly mine = new Vector3();
  constructor(private g: Game) { }
  private get story(): any { return this.g.get('story'); }
  private read() {
    const g = this.g, st = this.story, G = st?.activeGoal, m = g.mode, ok = !!G && !st.recovering && !st.done && (m === 'flight' || m === 'dive' || m === 'eva'); this.has = false; this.dist = Infinity; this.kind = ok ? G.kind : 'wait'; this.r = G?.r ?? 0; this.close = !!G?.close; if (G !== this.key && !(this.auto && ok && G?.kind === 'enter')) { this.key = G; this.best = Infinity; this.lost = 0; this.tries = 0; if (this.auto) this.stop(); }
    if (!ok) { if (this.auto) this.stop(); return; } const p: Vector3 | null = this.kind === 'enter' ? (m === 'eva' ? g.get('eva')?.hatchPos?.() ?? null : null) : ['fly', 'scan', 'land', 'dive', 'walk', 'use'].includes(this.kind) ? G.pos?.() ?? null : null;
    this.mine.copy(m === 'dive' ? g.get('dive').pos : m === 'eva' ? g.get('eva').pos : g.ship.pos); if (p) { this.pos.copy(p); this.has = true; this.dist = p.distanceTo(this.mine); }
  }
  /** Angebot der Automatik, null = gerade keins */
  get offer(): 'aim' | 'pilot' | 'land' | 'alt' | 'dive' | 'walk' | 'home' | null {
    const g = this.g, m = g.mode, k = this.kind, d = this.dist, s = g.ship; if (g.crew && !g.crew.pilot && m === 'flight') return g.crew.heads.on && g.get('ice')?.state === 'läuft' ? 'aim' : null; /* steuern kann nur, wer am Steuer sitzt; einen Sensorkopf führt die Automatik im Eis */ if (this.busy || this.story?.cine || this.story?.choosing) return null;
    if (m === 'flight') { if (s.landed || g.get('flight')?.locked) return null; if (g.get('ice')?.state === 'läuft') return 'aim'; if (k === 'alt') return 'alt'; if (k === 'land') return g.terrain && !g.get('flight')?.auto ? 'land' : null; return (k === 'fly' || k === 'scan') && this.has && d > Math.max(300, this.r * 1.15) ? 'pilot' : null; }
    if (m === 'dive') return (k === 'dive' || k === 'scan') && this.has && d > this.r + 8 ? 'dive' : null;
    if (m === 'eva') { const e = g.get('eva'); if (e?.locked) return null; if (k === 'enter') return d > 14 ? 'home' : null; return (k === 'walk' || k === 'use' || k === 'scan') && this.has && d > Math.max(this.close ? 0 : 12, this.r * 1.1) ? 'walk' : null; } return null;
  }
  /** Zusatz zur Tastenzeile des Auftrags */
  hint(h: string | null): string | null {
    if (this.auto) return `${this.g.mode === 'eva' ? L('Der Anzug geht selbst', 'The suit is walking by itself') : L('Die Automatik steuert', 'The autopilot is steering')}   ·   ${L('Jede Steuertaste übernimmt', 'Any control key takes over')}`; const o = this.offer; if (!o || o === 'land' || o === 'aim') return h; const t = o === 'home' ? L('T  Zur Leiter', 'T  to the ladder') : L('T  Automatik', 'T  autopilot'); return h ? `${h}   ·   ${t}` : t;
  }
  toggle() {
    if (this.auto) { this.stop(); return true; } const o = this.offer; if (!o) return false; this.used = true; if (o === 'aim') { this.g.get('ice').assist(); return true; }
    if (o === 'land') { this.g.input.press('autoland'); return true; } if (o === 'home') { void this.home(); return true; } this.auto = true; this.stuck = this.detour = 0; this.leg = null; this.prev.copy(this.mine); this.g.events.emit('guide', true); return true;
  }
  stop() { if (!this.auto) return; this.auto = false; const e = this.g.get('eva'); if (e?.goal) { e.goal.res(false); e.goal = null; } this.g.events.emit('guide', false); }
  /** Rückweg zu Fuß überspringen: Schnitt an die Leiter */
  private async home() { this.busy = true; try { await this.g.get('eva')?.toLadder?.(); } finally { this.busy = false; } }
  update(dt: number) {
    this.used = false; if (dt <= 0) return; const g = this.g, i = g.input; this.read(); if (g.get('ui')?.menuOpen) return; const aim = this.offer === 'aim', pad = aim || g.mode !== 'flight' || this.kind !== 'land' ? i.padTap('autoland') : false;
    if (this.auto && (i.held('forward') + i.held('back') + i.held('left') + i.held('right') + i.held('up') + i.held('down') + i.held('brake') > 0.3 || (g.mode === 'flight' && i.pressed('autoland')))) { this.stop(); if (pad) i.take('autoland'); }
    else if ((i.pressed('cruise') || pad) && (this.auto || this.offer)) { this.used = true; this.toggle(); /* sonst landet Flight mit demselben Knopf */ if (pad) i.take('autoland'); }
    else if (aim && i.pressed('autoland')) { i.take('autoland'); g.get('ui')?.notify?.(g.get('ice')?.shield ? L('Landen erst, wenn wir hindurch sind', "No landing until we're through") : L('Landen erst, wenn der Fänger voll ist', 'No landing until the collector is full'), 'info'); }
    if (this.auto) { if (!this.offer || this.offer === 'aim') this.stop(); else if (g.mode === 'eva') this.walk(dt); } else this.watch(dt);
  }
  /** Weg zu Fuß: um das Schiff herum, an Hindernissen seitlich vorbei */
  private walk(dt: number) {
    const e = this.g.get('eva'), sp = this.prev.distanceTo(e.pos) / dt; this.prev.copy(e.pos); this.stuck = sp < 0.2 ? this.stuck + dt : Math.max(0, this.stuck - dt * 2); this.detour -= dt;
    if (this.stuck > 1.6) { this.stuck = 0; if (++this.tries > 7) { this.stop(); this.g.get('ui')?.notify?.(L('Hier kommt der Anzug allein nicht weiter.', "The suit can't get any further here by itself."), 'info'); return; } this.detour = 2.6; this.side = -this.side; const up = _u.copy(e.pos).normalize(), d = _d.copy(this.pos).sub(e.pos); d.addScaledVector(up, -d.dot(up)).normalize(); this.way.crossVectors(d, up).multiplyScalar(this.side * 7).addScaledVector(d, 2.5).add(e.pos); this.go(this.way, 0.8); return; }
    if (this.detour > 0 && e.goal) return; const q = around(this.g, _h.copy(this.pos)), mid = q.distanceToSquared(this.pos) > 1; if (!e.goal || !this.leg || this.leg.distanceToSquared(q) > 0.3) { this.leg = (this.leg ?? new Vector3()).copy(q); this.go(q, mid ? 1 : Math.max(1.1, this.r * 0.7)); }
  }
  private go(p: Vector3, stop: number) { void this.g.get('eva').goTo(p, { run: true, stop }); }
  /** Wer sich länger nicht nähert, bekommt Richtung und Taste genannt */
  private watch(dt: number) {
    if (!this.has || !this.offer || this.offer === 'aim' || this.dist < 8 /* steht davor: die Marke genügt */ || this.story?.cine || this.g.get('posts')?.placing || (this.g.get('machines')?.heat ?? 0) > 0.3) { this.lost = 0; return; } this.told -= dt; if (this.dist < this.best * 0.97) { this.best = this.dist; this.lost = 0; return; } this.lost += dt; if (this.lost < 16 || this.told > 0) return; this.told = 40; this.lost = 0; this.best = this.dist;
    const v = this.g.view, d = _d.copy(this.pos).sub(v.pos).normalize().applyQuaternion(_q.copy(v.quat).invert()), a = Math.atan2(d.x, -d.z), w = Math.abs(a) > 2.2 ? L('hinter dir', 'behind you') : a > 0.5 ? L('rechts von dir', 'to your right') : a < -0.5 ? L('links von dir', 'to your left') : d.y > 0.5 ? L('über dir', 'above you') : d.y < -0.5 ? L('unter dir', 'below you') : L('voraus', 'ahead'); const o = this.offer; this.g.get('ui')?.notify?.(`${L('Das Ziel liegt', 'The target is')} ${fmtDist(this.dist)} ${w}.   ${o === 'land' ? L('B  Landeautomatik', 'B  autoland') : o === 'home' ? L('T  Zur Leiter', 'T  to the ladder') : L('T  Automatik', 'T  autopilot')}`, 'info');
  }
  /** 0..1: wie genau diese Richtung aufs Ziel zeigt; `flat` nur in der Waagerechten */
  toward(dir: Vector3, flat = false): number { if (!this.has) return 0; const d = _d.copy(this.pos).sub(this.mine), f = _f.copy(dir); if (flat) { const u = _u.copy(this.mine).normalize(); d.addScaledVector(u, -d.dot(u)); f.addScaledVector(u, -f.dot(u)); } if (d.lengthSq() < 1 || f.lengthSq() < 1e-4) return 0; return smoothstep(0.72, 0.93, d.normalize().dot(f.normalize())); }
  /** Höhe, die bis zur Mitte des verlangten Bereichs noch fehlt (m, negativ = sinken) */
  get climb() { const G = this.story?.activeGoal; if (G?.kind !== 'alt') return 0; const lo = G.min ?? -1e9, hi = G.max ?? 1e9; return (hi < 1e8 ? (lo + hi) / 2 : lo + 1e3) - this.g.ship.alt; }
  /** waagerechte Entfernung (m) */
  get flat() { if (!this.has) return 0; const u = _u.copy(this.mine).normalize(), d = _d.copy(this.pos).sub(this.mine); return d.addScaledVector(u, -d.dot(u)).length(); }
  /** Drehraten und Schub für das Schiff: out.x Nicken, out.y Gieren (rad/s), out.z Schub 0..1 */
  steer(out: Vector3, vm: number): Vector3 {
    const s = this.g.ship; let L = this.dist, want = this.r * 0.75; const d = _d.copy(this.pos).sub(s.pos); let f = 0;
    if (this.kind === 'alt') { const far = -this.climb, up = _u.copy(s.pos).normalize(), h = _f.set(0, 0, -1).applyQuaternion(s.quat); h.addScaledVector(up, -h.dot(up)); if (h.lengthSq() < 0.01) h.set(up.z, 0, -up.x); const p = clamp(-far / 5000, -1.2, 1.2); d.copy(h.normalize()).multiplyScalar(Math.cos(p)).addScaledVector(up, Math.sin(p)); L = Math.abs(far); want = 150; f = clamp(L / 3000, 0.15, 1); }
    d.normalize().applyQuaternion(_q.copy(s.quat).invert()); const off = Math.acos(clamp(-d.z, -1, 1)), y = Math.atan2(d.x, -d.z), x = Math.abs(y) > 2.6 ? 0 : Math.atan2(d.y, Math.hypot(d.x, d.z)); if (this.kind !== 'alt') f = clamp((L * 0.35) / Math.max(vm, 1), 0.05, 1); return out.set(clamp(x * 1.6, -0.75, 0.75), clamp(-y * 1.6, -0.75, 0.75), L > want ? f * saturate((0.7 - off) / 0.4) : 0);
  }
}
/** Weg um das geparkte Schiff (Schiffsachsen, Draufsicht): schneidet die Strecke das Rechteck um Rumpf und Fahrwerk, erst die günstigste Ecke ansteuern. Ändert `h`. */
export function around(g: Game, h: Vector3): Vector3 {
  const s = g.ship, e = g.get('eva'); if (!s.landed || e.pos.distanceTo(s.pos) > 400) return h; const a = _a.copy(e.pos).sub(s.pos).applyQuaternion(_q.copy(s.quat).invert()), t = _b.copy(h).sub(s.pos).applyQuaternion(_q), X = 5.2, Z = 11, W = 7.2, N = 13;
  const inside = (x: number, z: number) => Math.abs(x) < X && Math.abs(z) < Z; const cross = (x0: number, z0: number, x1: number, z1: number) => { for (let i = 1; i < 40; i++) if (inside(x0 + ((x1 - x0) * i) / 40, z0 + ((z1 - z0) * i) / 40)) return true; return false; };
  let tx = t.x, tz = t.z; if (inside(tx, tz)) { if (Math.abs(a.z - tz) < 2.5 && a.x * tx > 0 && Math.abs(a.x) > Math.abs(tx) - 1) return h; tx = Math.sign(tx || -1) * W; } /* Ziel an der Bordwand: seitlich heran */
  const to = (x: number, z: number) => h.copy(a.set(x, 0, z)).applyQuaternion(s.quat).add(s.pos); if (inside(a.x, a.z)) return to((Math.sign(a.x) || 1) * W, a.z); if (!cross(a.x, a.z, tx, tz)) return tx === t.x ? h : to(tx, tz);
  let bx = 0, bz = 0, bd = 1e9; for (const sx of [-W, W]) for (const sz of [-N, N]) { if (cross(a.x, a.z, sx, sz) || Math.hypot(a.x - sx, a.z - sz) < 1.2) continue; const d = Math.hypot(a.x - sx, a.z - sz) + (cross(sx, sz, tx, tz) ? 2 * W + Math.hypot(-sx - tx, sz - tz) : Math.hypot(sx - tx, sz - tz)); if (d < bd) { bd = d; bx = sx; bz = sz; } } return bd < 1e9 ? to(bx, bz) : h;
}
const _u = new Vector3(), _d = new Vector3(), _f = new Vector3(), _h = new Vector3(), _a = new Vector3(), _b = new Vector3(), _q = new Quaternion();
