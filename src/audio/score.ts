import type { Game } from '../core/game';
import type { AudioEngine } from './AudioEngine';
import { BAR, trackBars } from './AudioEngine';
import { BODY } from '../world/bodies';
import { clamp, saturate } from '../core/math';
/**
 * Die Partitur als Zustandsautomat. Drei Schichten:
 *  1. Ort und Lage bestimmen das Stück (placeTrack). Beim freien Erkunden spielt es ein- bis anderthalbmal, geht, lässt 45–110 s nur die Welt klingen und kommt an anderer Stelle wieder.
 *  2. Handlungseinsätze (cue) setzen eine Regie darüber: Stück, Pegel, Öffnung, Stille, Szene. Sie gilt, bis der nächste Einsatz oder Handlungsschritt kommt.
 *  3. Senkrechte Spannung: Ebenen danger/awe/life und Spur tension, stufenlos nach dem, was gerade geschieht.
 */
interface Dir { /** Stück; null = keine Musik; weggelassen = nach Ort */ m?: string | null; /** Pegel */ lv?: number; /** Öffnung 0..1 */ op?: number; fade?: number; /** einmalige Szene */ scene?: string; /** nach der Szene */ next?: Dir; stems?: Record<string, number>; awe?: number; life?: number; /** Umgebungsgeräusche 0..1 */ amb?: number; /** eigener Herzschlag [Pegel, Stimmen] */ heart?: [number, number]; /** Pegel des empfangenen Herzschlags (Szenen bringen ihren eigenen mit) */ rx?: number; /** Verstärkung der Szene */ sg?: number; /** gar nichts: auch kein Puls, keine Ebenen */ silent?: boolean; /** Einwurf */ hit?: string; /** gilt bis zum Ende dieser Zeile */ until?: string; womb?: number; choir?: number; /** laufende Szene ausspielen lassen */ keep?: boolean; /** nicht pausieren */ steady?: boolean }
const HUSH: Dir = { m: null, fade: 4 }, SILENT: Dir = { m: null, fade: 1.2, amb: 0.12, silent: true };
const CUES: Record<string, Dir | null> = {
  new_game: { m: null, fade: 2, womb: 1, amb: 0 }, cockpit_off: { m: null, womb: 0.8, amb: 0.25 }, cockpit_boot: { m: 'orbit_earth', lv: 0.4, op: 0.42, fade: 9.6, steady: true }, m0_free: { m: 'orbit_earth', awe: 0.7 },
  m1_station: { lv: 0.6, op: 0.6 }, signal_first: { m: null, fade: 1.6, amb: 0.4 }, m2_descent: { awe: 0.5 }, life_first: { hit: 'life_found', lv: 0.75, life: 0.7 }, m3_cave: { lv: 0.45, op: 0.4 }, life_mars: { hit: 'life_found', lv: 0.55, op: 0.5, life: 0.8 }, bearing: { m: null, fade: 3.5, amb: 0.45, until: 'm3_07' },
  m4_descent: { awe: 0.9 }, life_jupiter: { hit: 'life_found', lv: 0.8, life: 0.8, awe: 0.4 },
  m5_descent: { m: null, fade: 5 }, m5_water: { m: 'europa_dive', lv: 0.8, op: 0.75, fade: 7.2 }, m5_singers: { m: 'europa_dive', stems: { singer: 1 }, steady: true }, m5_wreck: { m: 'europa_dive', lv: 0.13, op: 0.35, stems: { singer: 0 }, amb: 0.6, steady: true }, m5_reveal: { m: null, fade: 3, amb: 0.45 }, m5_johanna: { m: null, fade: 1.5, amb: 0.2, rx: 0.22, heart: [0.16, 1] },
  m5_answer: { m: null, scene: 'nereus_reveal', sg: 1.4, amb: 0.35, rx: 0.3, next: { m: 'europa_dive', stems: { singer: 0.8 }, lv: 0.7, fade: 9.6 } }, m5_surface: { m: 'europa_surface', lv: 0.5, op: 0.6, fade: 9.6 },
  m6_rings: { awe: 1 }, m6_plume: { awe: 0.6 }, m6_fans: { lv: 0.4, op: 0.5, life: 0.5 }, m7_shore: { m: 'titan', lv: 0.65 }, m7_silence: { m: null, fade: 2.5, amb: 0.5 },
  m8_silence: { m: null, fade: 4, amb: 0.14 }, m8_echo: { m: null, amb: 0.14 }, m8_johanna: { m: null, amb: 0.1, until: 'm8_06', next: { m: 'uranus_silence', fade: 9.6 } },
  m9_arrival: { m: 'triton_base', awe: 0.4 }, m9_dark: { m: 'triton_base', lv: 0.28, op: 0.5, steady: true }, m9_choir: { m: 'triton_base', lv: 0.22, op: 0.5, choir: 1, steady: true }, m9_echo: { m: 'triton_base', lv: 0.9, awe: 0.9, choir: 0.8, steady: true }, m9_last: SILENT,
  m9_answer: { m: null, scene: 'triton_finale_answer', sg: 1.25, amb: 0.4, rx: 0.4, next: HUSH }, m9_listen: { m: null, scene: 'triton_finale_listen', sg: 1.25, amb: 0.45, rx: 0.5, next: HUSH },
  m10_home: { m: 'homecoming', lv: 0.75, fade: 7.2, steady: true }, m10_earth: { m: 'homecoming', awe: 0.6, steady: true }, m10_end: { m: null, fade: 8, amb: 0, next: { m: null, scene: 'credits', amb: 0 } }, free: null, crash: { m: null, fade: 0.3, amb: 0.25, hit: 'crash' },
};
/** Regie, die ein Handlungsschritt schon beim Beginn (auch nach dem Laden) braucht; sonst gilt wieder der Ort */
const STAGES: Record<string, Dir> = { 'm8/brief': { m: null, amb: 0.14, fade: 2 }, 'm9/wahl': SILENT, 'm9/folge': SILENT, 'm10/aufbruch': { m: null, keep: true }, 'm10/erde': { m: 'homecoming', steady: true }, 'm1/signal': { lv: 0.35, op: 0.4 } };
const WORLD: Record<string, string> = { earth: 'orbit_earth', moon: 'moon', venus: 'venus', mars: 'mars', phobos: 'mars', deimos: 'mars', jupiter: 'jupiter', europa: 'europa_surface', saturn: 'saturn_enceladus', enceladus: 'saturn_enceladus', titan: 'titan', uranus: 'uranus_silence', neptune: 'triton_base', triton: 'triton_base', miranda: 'optional_worlds' };
export function trackFor(body: string): string { const p = BODY[body]?.parent; return WORLD[body] ?? (body !== 'sun' && p && p !== 'sun' && !['jupiter', 'earth'].includes(p) ? WORLD[p] : undefined) ?? 'optional_worlds'; }

export class Score {
  private dir: Dir = {}; /** freies Erkunden: spielt bis / ruht bis (Audiozeit) */ private playTo = 0; private restTo = 0; private echoAt = 0; private piece: string | null = null; private danger = 0; /** Gefecht oder Sturm 0..1 (director.ts) */ fight = 0; private fought = false; private awe = 0; private life = 0; private speed = 0; private lastHit = -1e9; private credits = 0; private cueId = '';
  /** Umgebungsgeräusche 0..1 (weich) */ amb = 1; womb = 0; choir = 0;
  constructor(private g: Game, private e: AudioEngine) { }
  /** aktueller Einsatz, Stück, Ruhe – für Anzeige und Tests */ get state() { return { cue: this.cueId, piece: this.piece, rest: this.e.now < this.restTo, danger: this.danger, awe: this.awe, life: this.life, amb: this.amb }; }
  get heart(): [number, number] | undefined { return this.dir.heart; } get beat() { return this.dir.rx ?? 1; } get silent() { return !!this.dir.silent; }

  cue(id: string) { if (id === 'm5_ping') return; /* nur Sonar, keine Musik */ if (!(id in CUES)) { console.warn('[audio] unbekannter Einsatz', id); return; } this.cueId = id; this.direct(CUES[id] ?? {}, id === 'free' || id === 'm5_surface' || id === 'm10_home' ? 7 : 3); if (id === 'm10_end') this.credits = this.e.now + 7; else this.credits = 0; }
  stage(step: string, stage: string) { const d = STAGES[`${step}/${stage}`]; if (d || !this.dir.scene) { this.cueId = ''; this.direct(d ?? { keep: true }, 3); } }
  sayEnd(id: string) { if (this.dir.until === id) this.direct(this.dir.next ?? {}, 3); }
  /** Unfall vorbei, neue Lage: zurück zum Ort */
  release() { this.direct({}, 3); }
  private direct(d: Dir, cut: number) {
    const e = this.e; this.dir = d; if (!d.keep) e.stopOneShots(cut); this.womb = d.womb ?? 0; this.choir = d.choir ?? 0; if (d.awe) this.awe = Math.max(this.awe, d.awe); if (d.life) this.life = Math.max(this.life, d.life); if (d.hit) this.hit(d.hit); if (d.stems) for (const k in d.stems) e.setStem(k, d.stems[k], 4.8); else e.setStem('singer', 0, 7);
    if (d.scene) { const id = d.scene; void e.playOneShotMusic(id, { gain: d.sg ?? 1 }).then(() => { if (this.dir === d && d.next) this.direct(d.next, 1); }); } this.restTo = 0; this.update(0, true);
  }
  /** kurzer Einwurf über allem; höchstens alle 12 s */
  hit(id: string, gain = 1) { const t = this.e.now; if (t - this.lastHit < 12 && id !== 'crash') return; this.lastHit = t; void this.e.playOneShotMusic(id, { gain }); }
  wonder(k: number) { this.awe = Math.max(this.awe, k); } closeness(k: number) { this.life = Math.max(this.life, k); }

  private place(): string | null { const g = this.g, m10 = g.get('story')?.mission?.id === 'm10' && !g.get('story')?.done; if (g.mode === 'boot') return null; if (g.mode === 'menu') return 'menu'; if (g.mode === 'cruise') return m10 ? 'homecoming' : 'cruise'; if (g.get('dive')?.active) return 'europa_dive'; if (m10 && g.world.ref.id === 'earth') return 'homecoming'; return trackFor(g.world.ref.id); }

  /** etwa 10-mal je Sekunde; dt = Audiozeit seit dem letzten Aufruf */
  update(dt: number, force = false) {
    const g = this.g, e = this.e, t = e.now, d = this.dir, s = g.ship, cruise = g.get('cruise'), eva = g.get('eva'), menu = g.mode === 'menu'; if (!e.running || (g.paused && !force && !menu)) return;
    // Lage → Spannung
    let want = 0; if (g.mode === 'flight') { for (const w of s.warnings) want = Math.max(want, w === 'SINKRATE' ? 0.9 : w === 'FAHRWERK' ? 0.5 : 0.3); want = Math.max(want, saturate((s.hullHeat - 0.35) * 1.5), saturate((s.gLoad - 4.5) / 4)); } if (eva?.active) want = Math.max(want, saturate((0.22 - eva.o2) * 6)); if (cruise?.active) want = 0; else if (this.fight > 0.12) { this.fought = true; want = Math.max(want, 0.95 * this.fight); } else if (this.danger < 0.04) this.fought = false; // Gefecht: zieht schnell an und ist wenige Sekunden danach vorbei
    this.danger += (want - this.danger) * (1 - Math.exp(-dt / (want > this.danger ? (this.fought ? 1 : 1.6) : this.fought ? 1.9 : 6))); const fast = g.mode === 'flight' && !s.landed ? saturate((s.speed - 90) / 700) * saturate(1 - s.radarAlt / 9000) : 0; this.speed += (fast - this.speed) * (1 - Math.exp(-dt / 2.5)); this.awe *= Math.exp(-dt / 38); this.life *= Math.exp(-dt / 45);
    const rx = g.get('receiver'), near = rx?.on && !rx.tone ? rx.level * 0.55 : 0, plume = g.get('plumes')?.here ?? 0; if (plume > 0.05) this.awe = Math.max(this.awe, 0.5 * saturate(plume * 4));
    this.amb += ((d.amb ?? 1) - this.amb) * (force ? 0 : 1 - Math.exp(-dt / 1.1)); if (this.credits && t > this.credits) { this.credits = 0; if (d.next) this.direct(d.next, 0.5); return; }
    // Stück und Atempausen
    let id = d.m !== undefined && !menu ? d.m : this.place(); const steady = menu || d.steady || g.mode === 'cruise' || id === null; if (cruise?.active && d.m === undefined && !menu && cruise.progress > 0.45) e.prefetch(trackFor(cruise.target?.body ?? 'earth')); else if (!cruise?.active) e.prefetch(null);
    if (id !== this.piece) { this.piece = id; this.restTo = 0; this.playTo = t + trackBars(id ?? '') * BAR * (1 + Math.random() * 0.6); e.setMusic(id, { fade: d.fade ?? (id === null ? 3.5 : menu ? 3 : 2 * BAR), stems: d.stems }); }
    else if (id && !steady) {
      if (this.restTo && t > this.restTo) { this.restTo = 0; const n = trackBars(id); this.playTo = t + n * BAR * (0.6 + Math.random() * 0.8); e.setMusic(id, { fade: 4 * BAR, from: 4 * Math.floor((Math.random() * n) / 4), stems: d.stems }); }
      else if (!this.restTo && t > this.playTo && this.danger < 0.3) { this.restTo = t + 45 + Math.random() * 65; this.echoAt = t + 22 + Math.random() * 12; e.setMusic(null, { fade: 14 }); }
    } else if (id && this.restTo) { this.restTo = 0; e.setMusic(id, { fade: 2 * BAR, stems: d.stems }); }
    const rest = !!this.restTo, quietBars = rest && t > this.echoAt && t < this.echoAt + 12 * BAR; // in der Atempause klingt das Motiv einmal von fern
    // Ebenen
    const off = id === null || menu || !!d.silent, q = d.lv ?? 1; e.setLayer('danger', off && (menu || d.silent || !this.fought) ? 0 : saturate(this.danger * 0.95), 2); e.setLayer('awe', off ? 0 : clamp(this.awe * 0.7 * Math.max(0.5, q), 0, 0.8), 4); e.setLayer('life', off ? 0 : quietBars ? 0.4 : clamp(Math.max(this.life * 0.6, near), 0, 0.7), 4);
    if (cruise?.active) { const p = cruise.progress; e.setStem('tension', saturate(p * 5) * saturate((1 - p) * 4) * 0.9, 3); }
    const walk = !!eva?.active, op = d.op ?? (walk ? 0.8 : s.landed && g.mode === 'flight' ? 0.75 : 0.9 + this.speed * 0.1), lv = q * (walk ? 0.78 : s.landed && g.mode === 'flight' ? 0.82 : 0.88 + 0.14 * this.speed); e.setMix(menu ? 1 : lv, menu ? 1 : op, force ? 2 : 2.8);
  }
}
