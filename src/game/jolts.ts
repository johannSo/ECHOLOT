import { Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game';
import { damp, smoothstep } from '../core/math'; import { U } from '../render/shared'; import { Bolt } from '../render/bolt';
/** Höchste Höhe (m über 1 bar) der beiden Einschläge, Mindestabstand (s), so lange muss das Bild nach einer Blende (geladener Stand) schon voll zu sehen sein (s), Funkstille davor (s), Dauer der Dunkelheit und des Wiederhochfahrens (s) */
const TOP = [42e3, 24e3], GAP = 5, CLEAR = 2.5, QUIET = 1, DARK = 1.5, BACK = 1.3;
/** Kleine Spannung. Jupiter: zwei nahe Blitze beim Abstieg (`arm()`): ein einzelner Lichtstoß (kein Flackern, wegen Lichtempfindlichkeit), Ruck, Cockpit 1,5 s dunkel, Bildschirme fahren wieder hoch.
 *  Das Schiff bleibt steuerbar, es geht nie etwas verloren. Europa: `geiger` = Klicks je Sekunde im Anzug. Vertrag: docs/ACTION.md */
export class Jolts implements GameSystem {
  name = 'jolts'; /** bisherige Einschläge seit arm() */ count = 0; armed = false; /** Klicks je Sekunde (nur zu Fuß auf Europa nennenswert) */ geiger = 0;
  /** Dauer der Dunkelheit diesmal */ private dk = DARK; private quiet = 0; private since = 99; private clear = 0; private t = 99; private power = false; private pos = new Vector3(); private amp = 0; private slot = -1; private drift = 0; private bolt: Bolt | null = null;
  constructor(private g: Game) { g.events.on('mode', () => this.restore()); g.events.on('story', () => { this.restore(); this.armed = false; }); }
  arm() { this.restore(); this.armed = true; this.count = 0; this.quiet = 0; this.since = 99; Bolt.warm(this.g); }
  /** Mannschaft: ein Einschlag an diesem Ort, bei allen zugleich; `dark` = so lange ist es im Cockpit dunkel (s) */ hit(at: Vector3, dark = DARK) { this.dk = dark; this.strike(at); }
  /** Mannschaft: Jemand hat die Sicherung gewechselt, der Strom kommt früher */ sooner(s: number) { if (this.power && this.t < this.dk) this.t = Math.min(this.dk, this.t + s); }
  disarm() { this.armed = false; this.restore(); }
  onRef() { this.restore(); }
  /** Bordstrom zurück, Lichtstoß aus */
  private restore() { if (this.power) { this.power = false; this.g.get('shipView')?.power?.(1); } const f = this.slot < 0 ? null : this.g.get('clouds')?.flashes?.[this.slot]; if (f) f.w = f.amp = 0; this.slot = -1; this.amp = 0; this.t = 99; this.bolt?.dispose(); this.bolt = null; }
  /** Landung, Funk, Bilder der Handlung, offene Menüs und die Aufblende (geladener Stand) gehen vor */
  private get free() { const g = this.g, st = g.get('story'), f = g.get('flight'); return g.mode === 'flight' && this.clear > CLEAR && g.world.ref.id === 'jupiter' && !g.ship.landed && !f?.auto && !f?.locked && !st?.cine && !st?.choosing && !st?.recovering && !st?.radio?.busy; }
  update(dt: number) {
    if (dt <= 0) return; this.click(dt); this.since += dt; this.clear = this.g.pipeline.fade > 0.98 ? this.clear + dt : 0; if (this.t < this.dk + BACK) this.dark(dt); if (!this.armed) return;
    this.quiet = this.free ? this.quiet + dt : 0; const a = this.g.ship.alt; if (this.count >= 2) { if (!this.power) this.armed = false; return; }
    if (this.quiet < QUIET || this.since < GAP || a > TOP[this.count] || (a > 14e3 && a < 15.2e3) /* gleich darunter meldet sich LOT */) return; this.strike();
  }
  private strike(at?: Vector3) {
    const g = this.g, s = g.ship, v = g.view, d = 900 + 500 * Math.random(), C = g.get('clouds'); this.count++; this.since = 0; this.t = 0; this.power = true; g.get('shipView')?.power?.(0);
    /* schräg voraus, damit man ihn sieht, aber neben der Bildmitte und vor den Fensterholmen */ const up = _u.copy(s.pos).normalize(), f = _f.set(0, 0, -1).applyQuaternion(v.quat); f.addScaledVector(up, -f.dot(up)).normalize(); _r.crossVectors(f, up); this.pos.copy(s.pos).addScaledVector(f, d * 0.97).addScaledVector(_r, d * 0.25 * (this.count % 2 ? 1 : -1)).addScaledVector(up, 250); if (at) this.pos.copy(at);
    this.bolt?.dispose(); this.bolt = new Bolt(g, this.pos, up);
    if (C?.flashes) { this.slot = C.flashes[0].t > C.flashes[1].t ? 0 : 1; const x = C.flashes[this.slot], o = C.flashes[1 - this.slot]; x.pos.copy(this.pos); x.amp = 0; o.amp = 0; this.amp = U.uSunRaw.value.r * 0.1; }
    g.get('flight')?.addShake?.(1.05); g.events.emit('lightning', { distance: d, power: 1, near: true }); g.events.emit('jolt', { n: this.count });
  }
  private dark(dt: number) { this.t += dt; const S = this.g.get('shipView'); if (this.t < this.dk) return; S?.power?.(smoothstep(0, 1, (this.t - this.dk) / BACK)); if (this.t >= this.dk + BACK) { this.power = false; S?.power?.(1); } }
  /** Ein Lichtstoß: 50 ms Anstieg, dann weiches Abklingen */ private get w() { return this.t < 1.4 ? smoothstep(0, 0.05, this.t) * Math.exp(-this.t * 5.5) : 0; }
  late() {
    if (this.bolt) { if (this.t < 0.7) this.bolt.set(smoothstep(0, 0.04, this.t) * Math.exp(-this.t * 8)); else { this.bolt.dispose(); this.bolt = null; } } if (this.slot < 0) return; const C = this.g.get('clouds'), x = C?.flashes?.[this.slot], w = this.w; if (!x) return; if (this.t >= 1.4) { x.w = 0; this.slot = -1; return; } x.pos.copy(this.pos); x.amp = 0; x.t = 0; x.w = this.amp * w;
    const k = U.uSunRaw.value.r * 0.9 * w; for (const c of [U.uAmbSky.value, U.uAmbGround.value]) { c.r += k * 0.86; c.g += k * 0.92; c.b += k; }
  }
  /** Europa liegt im Strahlungsgürtel des Jupiter: draußen gut fünf Klicks je Sekunde, im Schatten des Schiffs weniger, an Bord und unter dem Eis fast nichts */
  private click(dt: number) {
    const g = this.g, m = g.mode, eu = g.world.ref.id === 'europa'; let want = 0; if (eu && m === 'eva') { this.drift += dt; const E = g.get('eva'), d = E?.pos ? E.pos.distanceTo(g.ship.pos) : 99; want = (5.2 + 1.3 * Math.sin(this.drift * 0.31) + 0.8 * Math.sin(this.drift * 0.83 + 2)) * (0.4 + 0.6 * smoothstep(5, 16, d)); } else if (eu && (m === 'dive' || (m === 'flight' && g.ship.landed))) want = 0.12; this.geiger = damp(this.geiger, want, 1.6, dt); if (this.geiger < 0.01) this.geiger = 0;
  }
}
const _u = new Vector3(), _f = new Vector3(), _r = new Vector3();
