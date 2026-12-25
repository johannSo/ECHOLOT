import type { CrewGame, RepairApi, RepairKind, Slot } from './types'; import type { UI } from '../ui/ui'; import { css, h, show, txt } from '../ui/dom'; import { beatCount, BEAT_PERIOD } from '../entities/creatures/rhythm'; import { L } from '../core/i18n'; import { Vector3 } from 'three'; import './ui/repair.css';
/** Zahlen der kleinen Reparaturen (s) */
export const FIX = { /** danach geht es von selbst wieder */ self: 25, /** so genau muss man den Schlag treffen */ beat: 0.35, /** mindestens so lange halten: Antippen zählt nicht */ hold: 0.6, /** so viel früher kommt der Strom zurück */ sooner: 1, /** kurz zeigen, dass es sitzt */ glad: 0.7, /** ab dieser Sinkgeschwindigkeit klappert es nach der Landung, m/s */ hard: 4.5 } as const;
const KINDS: readonly RepairKind[] = ['blitz', 'eis', 'landung', 'crash'];
const WHAT: Record<RepairKind, string> = { blitz: L('Dein Bild flackert', 'Your picture is flickering'), eis: L('Eis auf deiner Scheibe', 'Ice on your window'), landung: L('Etwas klappert', 'Something is rattling'), crash: L('Eine Klappe hat sich gelöst', 'A panel has come loose') };
/** Kleine Reparaturen (docs/CREW.md 5.8): F halten, eine Marke läuft im Takt des Herzschlags über eine Linie, beim Schlag loslassen. Jeder macht seine eigene und urteilt selbst; nur das Ergebnis geht als Ereignis an die anderen */
export class Repair implements RepairApi {
  name = 'repair'; private kind: RepairKind | null = null; private left = 0; private held = 0; private glad = 0; private free = false; /** F gehört gerade mir */ private took = false; private armed = false; private vn: [t: number, v: number][] = []; /** Bruch: so lange her, null = keiner */ private broke: number | null = null; private rattle = 0; private lub = 0; /** gelungen, daneben (Prüfstand) */ done = 0; missed = 0;
  private box: HTMLElement | null = null; private line!: HTMLElement; private dot!: HTMLElement; private word!: HTMLElement; private how!: HTMLElement; private veil!: HTMLElement; private seen = '';
  constructor(readonly g: CrewGame) { }
  init() {
    const g = this.g; g.events.on('touchdown', (p) => { const v = Math.max(p?.v ?? 0, ...this.vn.map((x) => x[1])); this.vn.length = 0; if (v > FIX.hard) this.offer('landung', this.crew()); });
    g.events.on('crash', () => { if (g.crew.pilot) g.crew.event('crash'); }); g.crew.onEvent((_from, kind, v) => { if (kind === 'crash') this.broke = 0; if (kind === 'repair' && KINDS[v[0]] === 'blitz') g.get('jolts')?.sooner?.(FIX.sooner); });
    if (typeof document === 'undefined' || !document.createElement || !g.get('ui')?.hudEl) return; const ui = g.get('ui') as UI; this.veil = h('div', { class: 'fixveil' }); this.box = h('div', { class: 'fix' }, (this.word = h('b')), (this.line = h('div', { class: 'ln' }, h('i', { class: 'z' }), (this.dot = h('i', { class: 'm' })))), (this.how = h('span'))); ui.hudEl.prepend(this.veil); ui.hudEl.append(this.box); show(this.box, false);
  }
  /** alle an Bord, die nicht fliegen */ private crew(): Slot[] { return this.g.crew.active.filter((m) => m.station !== 'pilot' && !m.body).map((m) => m.slot); }
  get busy(): boolean { return this.kind !== null; }
  /** nie zwei zugleich: Was gerade kaputt ist, geht vor */
  offer(kind: RepairKind, forSlots: readonly Slot[]): void { const C = this.g.crew; if (this.kind || C.pilot || C.n < 2 || !forSlots.includes(C.me) || !this.aboard) return; this.kind = kind; this.left = FIX.self; this.held = 0; this.glad = 0; this.armed = false; this.rattle = 0.3; }
  /** Sekunden bis zum nächsten Schlag (negativ) oder seit dem letzten, und wie lange schon gehalten; null = gerade nichts zu tun */ get mark(): { off: number; held: number } | null { if (!this.free || !this.kind) return null; const b = beatCount(this.g.time); return { off: (b - Math.round(b)) * BEAT_PERIOD, held: this.held }; }
  private get aboard() { const m = this.g.mode; return m === 'flight' || m === 'cruise'; }
  /** Stille Szenen, Abstimmungen, die Zündung und alles, was F gerade braucht, gehen vor */
  private get open(): boolean {
    const g = this.g, C = g.crew, S = g.get('story'), G = S?.activeGoal, c = g.get('interact')?.current; if (!this.kind || this.glad > 0 || C.quiet || C.at.quiet || C.at.rescue || C.at.launch !== null || C.fast || S?.cine || S?.recovering || S?.choosing || C.ui.asking || g.get('ui')?.menuOpen) return false;
    return !(c && (c.id !== 'ship_exit' || G?.kind === 'exit')) && !(['key', 'tap', 'use'].includes(G?.kind) && (G.id === undefined || G.kind === 'use' || G.id === 'interact'));
  }
  /** am Anfang des Bildes, bevor ein anderer F sieht (crew/index.ts) */
  keys(dt: number) {
    const i = this.g.input, on = i.raw('interact') > 0.3; if (this.took && !on) { this.took = false; i.mute.delete('interact'); } this.free = this.open; if (!this.free) { this.held = 0; this.armed = false; return; } if (!this.armed) { this.armed = !on; return; }
    if (on) { this.took = true; i.mute.add('interact'); i.take('interact'); const m = this.mark!; this.held += dt; if (m.off >= 0 && this.lub <= 0) { this.lub = 1.6; this.g.crew.sound.crew('tap'); } return; }
    if (!this.held) return; const m = this.mark!, long = this.held >= FIX.hold; this.held = 0; if (!long) return; if (Math.abs(m.off) > FIX.beat) { this.missed++; this.g.crew.sound.crew('repair_miss'); return; } this.done++; this.g.crew.sound.crew('repair_hit'); this.g.crew.event('repair', KINDS.indexOf(this.kind!)); this.left = 0; this.glad = FIX.glad;
  }
  update(dt: number) {
    const g = this.g, C = g.crew, s = g.ship; if (dt <= 0) return; if (g.mode === 'flight' && !s.landed) { this.vn.push([g.time, -s.vel.dot(_u.copy(s.pos).normalize())]); while (this.vn.length && g.time - this.vn[0][0] > 0.35) this.vn.shift(); }
    /* nach dem Bruch, sobald das Schiff wieder steht */ if (this.broke !== null) { const down = C.at.rescue || !!C.feed('u')?.crashed || !!g.get('story')?.recovering; this.broke += dt; if (this.broke > 2 && !down) { if (this.broke < 40) this.offer('crash', this.crew()); this.broke = null; } } this.lub -= dt;
    if (this.kind) { if (!this.aboard || C.pilot) this.kind = null; else if (this.glad > 0) { if ((this.glad -= dt) <= 0) this.kind = null; } else { if ((this.left -= dt) <= 0) this.kind = null; if ((this.kind === 'landung' || this.kind === 'crash') && (this.rattle -= dt) <= 0) { this.rattle = 0.09 + (Math.random() < 0.3 ? 0.5 + 0.9 * Math.random() : 0); const S = g.get('sound'); if (S?.engine?.running && !C.quiet) S.foley.one('switch', 0.1 + 0.08 * Math.random(), 0.62 + 0.1 * Math.random(), 2200, 0.35); } } } this.draw();
  }
  private draw() {
    if (!this.box) return; const k = this.kind, on = !!k && (this.free || this.glad > 0) && (this.g.get('ui') as UI).playing, m = this.mark, well = this.glad > 0; const veil = k && !well && (k === 'blitz' || k === 'eis') ? (k === 'eis' ? Math.min(1, this.left / 4) : 1) : 0; css(this.veil, 'opacity', veil.toFixed(2)); show(this.box, on); const key = this.g.input.onPad ? 'A' : 'F', t = `${k}|${on}|${well}|${this.held > 0}|${key}`;
    if (t !== this.seen) { this.seen = t; if (k) { this.veil.className = 'fixveil ' + k; txt(this.word, well ? L('Sitzt', 'Fixed') : WHAT[k]); this.how.replaceChildren(...(this.g.get('ui') as UI).rich(well ? '' : this.held > 0 ? L('beim Schlag loslassen', 'let go on the beat') : L(`${key}  halten, beim Schlag loslassen`, `${key}  hold, let go on the beat`))); } this.box.classList.toggle('run', this.held > 0); this.box.classList.toggle('ok', well); }
    if (m) css(this.dot, 'left', (50 + (m.off / BEAT_PERIOD) * 100).toFixed(1) + '%');
  }
}
const _u = new Vector3();
