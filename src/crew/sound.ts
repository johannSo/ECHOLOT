import { Vector3 } from 'three'; import type { CrewGame, SoundApi, Cue, Member, Slot } from './types'; import { WHO } from './types'; import type { Sound } from '../audio/director'; import type { LoopHandle, LoopSet } from '../audio/AudioEngine'; import { saturate } from '../core/math';
/**
 * Töne der Mannschaft (docs/CREW.md 11). Zeichen sind kurze, weiche Töne aus dem Vorrat der Musik (D E G A), hier berechnet, keine Dateien. In der Welt klingt nur, was dort klingen kann:
 * Schritte der anderen durch den Boden (Vakuum: bis 6 m, dumpf) oder durch die Luft (bis 60 m), ihre Kapseln durch das Wasser. In ruhigen Szenen schweigen alle Zeichen, beim Lauschen auf Triton auch die Schritte.
 */
type Tone = [at: number, hz: number, gain: number, /** Abklingzeit s */ fall: number, /** Endhöhe, wenn der Ton gleitet */ to?: number]; const D = 293.66, E = 329.63, G = 392, A = 440, D5 = 587.33, E5 = 659.26, G5 = 783.99, A5 = 880;
const TONES: Record<string, Tone[]> = {
  join: [[0, D, 0.8, 0.5], [0.17, A, 1, 0.8]], leave: [[0, A, 0.8, 0.45], [0.2, D, 1, 0.9]], mark: [[0, A5, 0.7, 0.09], [0.075, A5, 0.35, 0.14]], vote: [[0, G, 0.8, 0.12]], ready: [[0, G, 0.7, 0.16], [0.09, D5, 0.9, 0.35]], offer: [[0, E, 0.8, 0.22], [0.14, A, 0.9, 0.4]], tick: [[0, D5, 0.9, 0.07]], tick_last: [[0, A5, 0.8, 0.3], [0, A, 0.5, 0.45]],
  power_give: [[0, D, 0.8, 0.5, A]], power_get: [[0, A, 0.7, 0.5, D5], [0.1, A5, 0.25, 0.5]], repair_hit: [[0, A5, 0.6, 0.12], [0.012, E5, 0.8, 0.28]], repair_miss: [[0, D / 2, 1, 0.13], [0.015, 155.56, 0.6, 0.1]], help: [[0, D, 0.7, 0.35], [0.16, G, 0.8, 0.4], [0.32, A, 1, 0.8]],
  phrase_0: [[0, A, 0.8, 0.12], [0.1, D5, 1, 0.35]], phrase_1: [[0, E, 0.8, 0.16], [0.15, G, 0.8, 0.16], [0.3, A, 0.9, 0.4]], phrase_2: [[0, G, 0.55, 0.2], [0.2, D, 0.6, 0.55]], phrase_3: [[0, D, 0.9, 0.14], [0.12, G, 1, 0.35]], phrase_4: [[0, E5, 1, 0.13], [0.16, E5, 1, 0.13], [0.32, E5, 1, 0.3]], phrase_5: [[0, A, 0.8, 0.2], [0.15, G, 0.8, 0.45]], phrase_6: [[0, D, 0.7, 0.4], [0, A, 0.8, 0.4]], phrase_7: [[0, D5, 0.7, 0.12], [0.1, E5, 0.8, 0.12], [0.2, A5, 0.8, 0.4]],
};
/** Pegel der Zeichen, gegen die Stimme gemessen (tests/audio_check.ts, Szenen mannschaft_*) */ const GAIN: Record<string, number> = { join: 0.55, leave: 0.55, mark: 0.4, vote: 0.4, ready: 0.45, offer: 0.5, tick: 0.45, tick_last: 0.55, power_give: 0.4, power_get: 0.45, repair_hit: 0.45, repair_miss: 0.6, help: 0.5 };
const TAU = Math.PI * 2, TOP = 0.2;
/** weicher Schlag wie auf Filz: Grundton, etwas Oktave, die schneller verklingt */
function felt(sr: number, tones: Tone[]) { const len = Math.max(...tones.map((t) => t[0] + t[3] * 3.2)) + 0.05, x = new Float32Array(Math.ceil(len * sr)); for (const [at, hz, gain, fall, to] of tones) { let p = 0; const s = Math.floor(at * sr); for (let i = 0; s + i < x.length; i++) { const t = i / sr, k = to ? saturate(t / (fall * 0.8)) : 0, f = to ? hz * Math.pow(to / hz, k * k * (3 - 2 * k)) : hz; p += (TAU * f) / sr; const a = Math.min(1, t / (to ? 0.12 : 0.008)), hold = to ? Math.min(1, Math.exp(-(t - fall * 0.8) / (fall * 0.5))) : Math.exp(-t / fall); x[s + i] += TOP * gain * a * a * (3 - 2 * a) * hold * (Math.sin(p) + 0.2 * Math.sin(2 * p) * Math.exp(-t / (fall * 0.35)) + 0.05 * Math.sin(3.01 * p) * Math.exp(-t / 0.05)); } } return shut(x, sr); }
/** Rauschen durch ein Ventil: Band um hz, schwillt an und ab */
function hiss(sr: number, len: number, hz: number) { const x = new Float32Array(Math.ceil(len * sr)), w = (TAU * hz) / sr; let s = 7, a = 0, b = 0; for (let i = 0; i < x.length; i++) { s = (s * 16807) % 2147483647; const n = s / 1073741823.5 - 1, t = i / sr; a += w * (n - a - b * 0.9); b += w * a; x[i] = a * 0.16 * Math.min(1, t / 0.06) * Math.exp(-Math.max(0, t - 0.35) / 0.28); } return shut(x, sr); }
/** Klick im Funk: nur für dich */ function click(sr: number) { const x = new Float32Array(Math.ceil(0.07 * sr)); for (let i = 0; i < x.length; i++) { const t = i / sr; x[i] = 0.2 * Math.min(1, t / 0.0012) * (Math.exp(-t / 0.006) * Math.sin(TAU * 1500 * t) + 0.6 * Math.exp(-t / 0.013) * Math.sin(TAU * 620 * t)); } return shut(x, sr); }
/** letzte 12 ms auf null ziehen */ function shut(x: Float32Array<ArrayBuffer>, sr: number) { const n = Math.min(x.length, Math.round(0.012 * sr)); for (let i = 0; i < n; i++) x[x.length - 1 - i] *= i / n; return x; }

/** Zeichen der Oberfläche; alles andere gehört zur Szene */ const WORLD = new Set<string>(['creak', 'tap', 'pulse', 'help', 'air', 'private', 'line_noise', 'line_clear']);
/** Stimme jeder Person im gemeinsamen Schlag */ const BEAT = ['pulse_lub', 'pulse_third', 'pulse_fourth', 'pulse_deep'], BEAT_GAIN = [0.6, 0.9, 0.9, 0.5];
/** Zündung: je Halter eine Schicht tiefer. [Klang, Tempo, Tiefpass, Pegel] */ const DEEP: [string, number, number, number][] = [['engine_main_loop', 0.8, 1100, 0.95], ['engine_lift_loop', 0.62, 480, 1.05], ['engine_lift_loop', 0.48, 320, 1.15], ['engine_main_loop', 0.4, 230, 1.25]];
const NEAR = 6, FAR = 60, _d = new Vector3(), _r = new Vector3(), S: LoopSet = {};
interface Seen { phase: number; state: string; vy: number; air: number; dive: boolean; ref: string }

export class CrewSound implements SoundApi {
  name = 'crewsound'; private seen = new Map<Slot, Seen>(); private last = new Map<string, number>(); private feet: number[] = []; private made = false; private motors = new Map<Slot, LoopHandle>(); private noise = 0; private noisy = false; private layers = 0; private fireT = -1e9; private fired = 0; private held = 0; private heldT = -1e9; private swell = false; private marks = new Set<string>(); private count = 0;
  constructor(readonly g: CrewGame) { }
  init() { const g = this.g; g.events.on('crew', (e) => { if (e.kind === 'join' || e.kind === 'back') this.crew('join'); else if (e.kind === 'lost') this.crew('leave'); }); g.events.on('story', () => { this.noise = 0; if (this.now - this.fireT > 5) this.held = 0; }); g.events.on('dive:ping', () => g.crew.event('sonar')); g.crew.onEvent((from, kind) => { if (kind === 'sonar' && from !== g.crew.me) this.sonar(from); }); }
  private get s(): Sound | undefined { return this.g.get('sound'); } private get now() { return this.s?.engine.now ?? 0; }
  /** beim Lauschen auf Triton schweigt alles, was die Mannschaft macht */ get hush() { return this.g.crew.quiet && !!this.s?.score.silent; }
  private ready() { const s = this.s; if (!s?.engine.running) return null; if (!this.made) { this.made = true; const e = s.engine; for (const k in TONES) e.define('crew_' + k, 'ui', (sr) => felt(sr, TONES[k])); e.define('crew_air', 'suit', (sr) => hiss(sr, 1.5, 1900)); e.define('crew_private', 'radio', click); } return s; }
  /** Richtung −1..1 und Entfernung zum Ohr */ private bearing(p: Vector3) { const v = this.g.view; _d.copy(p).sub(v.pos); const d = _d.length(); _r.set(1, 0, 0).applyQuaternion(v.quat); return { d, pan: (0.8 * _d.dot(_r)) / Math.max(d, 1.5) || 0.001 }; }

  crew(name: Cue, pos?: Vector3 | null, from?: Slot): void {
    const s = this.ready(), g = this.g, C = g.crew; if (name === 'line_noise' || name === 'line_clear') { this.noise = name === 'line_noise' ? 1 : 0; return; } if (!s || C.fast || g.mode === 'boot' || this.hush || (!WORLD.has(name) && (C.quiet || C.at.quiet))) return;
    /* Zwei Meldungen desselben Augenblicks sind ein Ton; Kommen und Gehen meldet vielleicht auch die Oberfläche */ const k = name + (from ?? ''), t = s.engine.now; if (t - (this.last.get(k) ?? -1e9) < (name === 'join' || name === 'leave' ? 1.5 : name === 'vote' || name === 'ready' ? 0.2 : 0.06)) return; this.last.set(k, t); const f = s.foley, b = pos ? this.bearing(pos) : null, pan = b?.pan ?? 0;
    switch (name) {
      case 'creak': /* jedes Seil hat seine Höhe; die Richtung verrät, welches */ s.action.world('mast_creak', pos, 1.15, 26, { rate: this.rope(pos) }); return;
      case 'tap': case 'pulse': { const who = Math.max(0, WHO.indexOf(from === undefined ? C.my.who : C.members.find((m) => m.slot === from)?.who ?? 'mika')); f.one(BEAT[who], BEAT_GAIN[who], 1, 5400, pan || [0, 0.25, -0.25, 0.12][who], t, 'signal'); if (name === 'pulse') f.one('pulse_dub', 0.45, 1, 5400, pan || [0, 0.25, -0.25, 0.12][who], t + 0.4, 'signal'); return; }
      case 'air': f.one('crew_air', 0.8); f.one('switch', 0.3, 0.8, 2600, 0, undefined, 'suit'); return; case 'help': f.one('suit_cloth', 0.7, 0.85); if (!C.quiet) f.one('crew_help', GAIN.help); return; case 'private': f.one('crew_private', 0.85); return;
      default: f.one('crew_' + name, (GAIN[name] ?? 0.42) * (b ? 1 / (1 + b.d / 400) : 1), 1, 20000, pan);
    }
  }
  private rope(p?: Vector3 | null) { const a = this.g.get('storm')?.anchors as Vector3[] | undefined; let i = 0, m = Infinity; if (p && a) a.forEach((q, k) => { const d = q.distanceToSquared(p); if (d < m) { m = d; i = k; } }); return [0.84, 1, 1.22][i % 3]; }

  // ---------- Gemeinsame Zündung ----------
  ignition(holding: number): void { const s = this.ready(); if (!s || this.g.crew.fast) return; this.fired = Math.max(1, Math.min(4, holding)); this.fireT = s.engine.now; this.held = 0; const f = s.foley; f.one('impact_hull', 0.75 + 0.12 * this.fired, 0.5, 200 + 50 * this.fired, 0, undefined, 'structure'); f.one('spool_up', 0.4, 0.7); f.one('creak', 0.25, 0.75, 20000, 0.3, s.engine.now + 0.5); }
  /** Schon beim Halten grummelt es, mit jedem mehr; beim Zünden bricht es los und verklingt */
  private burn(s: Sound) {
    const C = this.g.crew, t = s.engine.now, n = Math.max(C.claims('ignite').length, C.claims('ignite2').length); if (n) { this.held = n; this.heldT = t; } else if (t - this.heldT > 12) this.held = 0; const a = t - this.fireT, on = a < 9; if (!on && !this.held && !this.layers) return; const busy = s.engine.isVoicePlaying() ? 0.7 : 1; this.swell = false;
    for (let i = 0; i < 4; i++) { const [id, rate, cut, gain] = DEEP[i], up = on ? (i < this.fired ? 1 : 0) * (a < 2.6 ? 1 : Math.exp(-(a - 2.6) / 1.7)) : 0, wait = !on && i < this.held ? 0.16 : 0, k = Math.max(up, wait); if (!k && i >= this.layers) continue; if (k > 0.01) this.swell = true; S.gain = k > 0.01 ? gain * k * (up ? 1 : busy) : 0; S.rate = rate * (up ? 0.9 + 0.1 * Math.min(1, a / 1.5) : 0.8); S.lowpass = up ? cut : cut * 0.45; S.pan = undefined; S.t = up ? (a < 0.5 ? 0.12 : 0.5) : 0.8; s.engine.loop(id, 'zuend' + i).set(S); } this.layers = this.swell ? 4 : 0;
  }

  // ---------- Die anderen in der Welt ----------
  private sonar(from: Slot) { const s = this.ready(), g = this.g, m = g.crew.members.find((x) => x.slot === from), b = m?.body; if (!s || !b?.dive || g.mode !== 'dive' || this.hush || g.crew.fast) return; const k = 'sonar' + from, t = s.engine.now; if (t - (this.last.get(k) ?? -1e9) < 1) return; this.last.set(k, t); const { d, pan } = this.bearing(b.pos); if (d < 900) s.foley.one('sonar_ping', 0.45 / (1 + d / 60), 0.97, 1200 + 5000 / (1 + d / 40), pan, t + d / 1480); }
  /** ein Fuß eines anderen, höchstens acht Töne zugleich */
  private foot(s: Sound, m: Member, power: number, kind: 'step' | 'land' | 'jump') {
    const t = s.engine.now, b = m.body!, { d } = this.bearing(b.pos), air = s.foley.pressure > 100; if (d > (air ? FAR : NEAR)) return; this.feet = this.feet.filter((x) => x > t); if (this.feet.length >= 8) return; this.feet.push(t + 0.6); const E = this.g.get('eva'), sf = E?.floorSurface === 'metal' ? E.surface : E?.floorSurface ?? 'regolith';
    const gain = 0.5 * (0.35 + 0.75 * power), o = { rate: (kind === 'land' ? 0.86 : kind === 'jump' ? 0.94 : 0.96) + Math.random() * 0.12, ground: d < NEAR ? (air ? 0.6 : 1) : 0, air: 1 }; s.action.world(s.foley.sole(sf), b.pos, gain, air ? 9 : 4, o); if (kind === 'land' && power > 0.35) s.action.world('land', b.pos, gain * 0.7, air ? 9 : 4, o);
  }
  /** Zeichen, die niemand eigens meldet: jemand stimmt fürs Überspringen, ist in der Lobby bereit, die Startzählung läuft */
  private signs() {
    const C = this.g.crew, now = new Set<string>(); for (const n of ['skip', 'cruise'] as const) for (const [slot, v] of C.signals(n)) now.add(`${n}|${slot}|${v[0]}`); if (!C.lobby.started) for (const m of C.members) if (m.ready && !m.lost) now.add('ready|' + m.slot);
    for (const k of now) if (!this.marks.has(k)) this.crew(k.startsWith('ready') ? 'ready' : 'vote'); this.marks = now; const t = C.at.launch, left = t === null ? 0 : Math.max(0, Math.ceil(t - C.now())); if (left !== this.count) { this.count = left; if (left > 0) this.crew(left > 1 ? 'tick' : 'tick_last'); }
  }
  update(dt: number) {
    const g = this.g, C = g.crew, s = this.s; if (!s?.engine.running) return; this.signs(); if (dt <= 0) return; this.burn(s); const quiet = this.hush || C.fast || g.paused, me = C.my.body, ref = g.world.ref.id;
    /* Leitung halten: Falk rauscht nur, solange er spricht */ const line = this.noise && !quiet && g.get('story')?.radio?.current?.who === 'falk' ? 1 : 0; if (line || this.noisy) { this.noisy = !!line; S.gain = line * 5.5; /* die Datei ist sehr leise */ S.rate = 1; S.lowpass = 5200; S.pan = undefined; S.t = 0.3; s.engine.loop('radio_static_loop', 'crew_line').set(S); }
    for (const m of C.members) {
      if (m.me) continue; const b = m.lost || m.gap > 1 ? null : m.body, o = this.seen.get(m.slot); this.motor(s, m, b && b.dive && g.mode === 'dive' && !quiet ? b : null); if (!b) { if (o) this.seen.delete(m.slot); continue; } const G = b.gait, vy = b.vel.dot(b.up); if (!o || o.dive !== b.dive || o.ref !== ref) { this.seen.set(m.slot, { phase: G.phase, state: b.state, vy, air: 0, dive: b.dive, ref }); continue; }
      const p = o.phase, q = G.phase; let step = q - p; step -= Math.round(step); const hear = !quiet && !!me && !me.dive && !b.dive && g.mode === 'eva';
      if (hear) { if (o.state === 'air' && b.state === 'ground') { if (o.air > 0.12) this.foot(s, m, saturate(0.18 - o.vy / 4), 'land'); } else if (o.state === 'ground' && b.state === 'air') this.foot(s, m, vy > 1 ? 0.7 : 0.25, 'jump'); else if (b.state === 'ground' && G.move > 0.15 && step > 0) { const full = q < p, right = !full ? p < G.right && q >= G.right : p < G.right || q >= G.right; if (full || right) this.foot(s, m, saturate(0.16 + G.speed * 0.16 + (full && G.lope > 0.5 ? 0.12 : 0)), 'step'); } }
      o.air = b.state === 'air' ? o.air + dt : 0; if (b.state === 'air' || o.state !== 'air') o.vy = vy; o.phase = q; o.state = b.state;
    }
    for (const [slot, l] of this.motors) if (!C.members.some((m) => m.slot === slot)) { l.stop(); this.motors.delete(slot); }
  }
  private motor(s: Sound, m: Member, b: Member['body']) {
    let l = this.motors.get(m.slot); if (!b) { if (l) { l.stop(0.8); this.motors.delete(m.slot); } return; } const { d, pan } = this.bearing(b.pos), v = b.vel.length(); if (!l) this.motors.set(m.slot, (l = s.engine.loop('capsule_motor_loop', 'kapsel' + m.slot, { bus: 'water', pan: true, phase: 0.23 * m.slot })));
    S.gain = (0.04 + 0.5 * saturate(v * 0.4)) / (1 + (d / 14) ** 1.5); S.rate = 0.84 + 0.05 * m.slot + Math.min(0.35, v * 0.12); S.lowpass = 500 + 4500 / (1 + d / 20); S.pan = pan; S.t = 0.3; l.set(S);
  }
}
