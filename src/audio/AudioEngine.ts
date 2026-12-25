/**
 * ECHOLOT – AudioEngine (WebAudio, keine Abhängigkeiten). Klanggraph, Laden, Stimmen, Musikspur. Regie: director.ts.
 *
 *   Loops ─ (Ein-/Ausblendung) ─ Öffnung (Tiefpass) ─ Pegel ─┐
 *   Ebenen danger/awe/life ─────────────────────────────────┤ shotDuck ─┐
 *   Szenen, Einwürfe ────────────────────────────────────────────────── ┴ Sprachlücke (EQ) ─ voiceDuck ─ Pause ─ musicBus ─┐
 *   SFX ─ Kategorie (Medium: Pegel, Tiefpass, Knochenschall) ┬ trocken ─ sfxDuck ┬ Spielpause ─ sfxBus ───────────────────┼─ master ─ Limiter ─ Clipper
 *                                                            └ Raum A/B (Faltung) ┘                                       │
 *   Oberfläche (hört man auch in der Pause) ─ uiBus ──────────────────────────────────────────────────────────────────────┤
 *   Stimme ─ (Helm/Funk) ─ analyser ─ voiceBus ───────────────────────────────────────────────────────────────────────────┘
 *
 * Takt: alle Stücke laufen mit 75 BPM im 3/4 = 2,4 s je Takt = eine Herzperiode. Loops, Ebenen, Szenen und der Herzschlag
 * liegen auf demselben Raster (epoch), Überblendungen können darum nie gegeneinander laufen.
 * Zeitgeber laufen über tick() in Audiozeit, nicht über setTimeout: so ist die Engine auch im OfflineAudioContext prüfbar.
 */
import { EN } from '../core/i18n';
import manifestJson from './manifest.json';
import { impulse, type SpaceId } from './spaces';

export type Medium = 'cabin' | 'chase_vacuum' | 'chase_air' | 'suit_vacuum' | 'suit_air' | 'water' | 'menu';
/** `ground` = Boden und Stiefel: trägt nur, solange man steht (setContact) */
export type Category = 'structure' | 'cabin' | 'air' | 'ground' | 'suit' | 'water' | 'ui' | 'radio' | 'signal';
interface ClipDef { file: string; start: number; end: number; loop: boolean; gain: number; dur: number }
interface SfxDef extends ClipDef { bus: Category; group: string }
interface MusicDef { loop: boolean; bars: number; duck: number; stems: Record<string, ClipDef> }
interface Manifest { bar: number; heartbeat: { lub: number; dub: number; third: number; deep: number }; music: Record<string, MusicDef>; layers: Record<string, ClipDef & { bars: number }>; sfx: Record<string, SfxDef>; variants: Record<string, string[]> }
const manifest = manifestJson as unknown as Manifest;
export const BAR = manifest.bar, HEARTBEAT = { period: manifest.bar, ...manifest.heartbeat };
export const trackBars = (id: string) => manifest.music[id]?.bars ?? 0;

/** t: Regelzeit in s (sonst 0,25); pan nur bei Loops mit {pan: true} */
export interface LoopSet { gain?: number; rate?: number; lowpass?: number; pan?: number; t?: number }
export interface LoopHandle { set(p: LoopSet): void; stop(fade?: number): void }
export interface Shot { stop(fade?: number): void }
export interface Volumes { master: number; music: number; sfx: number; voice: number }
export interface PlayOpts { gain?: number; rate?: number; pan?: number; delay?: number; /** Audiozeit statt delay */ at?: number; lowpass?: number; /** andere Kategorie als im Manifest */ bus?: Category; /** Einstieg in die Datei (s) */ from?: number }

/** gain, Tiefpass (Hz), Knochenleitung bei 140 Hz (dB), Anteil Raumklang */
type Path = [gain: number, lowpass: number, bone: number, room: number];
const OPEN = 20000, UI: Path = [1, OPEN, 0, 0], RX: Path = [1, OPEN, 0, 0];
const MEDIA: Record<Medium, { space: SpaceId; paths: Record<Category, Path> }> = {
  // Kabine: Strukturschall des Schiffs voll, Außenluft nur dumpf durch die Hülle, Anzug offen am Haken
  cabin: { space: 'cabin', paths: { structure: [1, OPEN, 0, 0.14], cabin: [1, OPEN, 0, 0.22], air: [0.62, 950, 2, 0.1], ground: [0.55, 380, 3, 0.1], suit: [0.8, 9000, 0, 0.2], water: [0.5, 700, 2, 0], ui: UI, radio: RX, signal: RX } },
  // Außenansicht: im Vakuum gibt es außen nichts zu hören. Man bleibt akustisch im Schiff, eine Tür weiter weg
  chase_vacuum: { space: 'cabin', paths: { structure: [0.62, 520, 3, 0.1], cabin: [0.3, 420, 0, 0.1], air: [0, 300, 0, 0], ground: [0.3, 300, 3, 0.05], suit: [0, 500, 0, 0], water: [0, 300, 0, 0], ui: UI, radio: RX, signal: RX } },
  chase_air: { space: 'open', paths: { structure: [0.75, 1500, 2, 0.12], cabin: [0.12, 420, 0, 0], air: [1, 9000, 0, 0.12], ground: [0.3, 300, 3, 0], suit: [0, 500, 0, 0], water: [0, 300, 0, 0], ui: UI, radio: RX, signal: RX } },
  // Vakuum: Luftschall existiert nicht. Das Schiff nur als Rest über Boden und Stiefel, der Anzug von innen voll
  suit_vacuum: { space: 'helmet', paths: { structure: [0.22, 210, 6, 0], cabin: [0, 300, 0, 0], air: [0, 200, 0, 0], ground: [1, 640, 4, 0.12], suit: [1, OPEN, 0, 0.2], water: [0, 300, 0, 0], ui: [0.9, 9000, 0, 0.05], radio: RX, signal: RX } },
  // Atmosphäre: Außenluft durch den Helm; Grenzfrequenz und Pegel der Luft setzt setAir()
  suit_air: { space: 'helmet', paths: { structure: [0.5, 900, 3, 0], cabin: [0, 300, 0, 0], air: [1, 4200, 1, 0.1], ground: [0.7, 520, 3, 0.06], suit: [0.85, OPEN, 0, 0.18], water: [0.7, 3000, 0, 0], ui: [0.9, 9000, 0, 0.05], radio: RX, signal: RX } },
  // Tauchkapsel: Wasser überträgt alles, Höhen gedämpft, die Schale klingt nach
  water: { space: 'water', paths: { structure: [0.8, 1400, 2, 0.35], cabin: [0.6, OPEN, 0, 0.05], air: [0, 300, 0, 0], ground: [0, 300, 0, 0], suit: [0.5, 6000, 0, 0.05], water: [1, 6500, 0, 0.3], ui: UI, radio: RX, signal: RX } },
  menu: { space: 'none', paths: { structure: [0, 200, 0, 0], cabin: [0, 200, 0, 0], air: [0, 200, 0, 0], ground: [0, 200, 0, 0], suit: [0, 200, 0, 0], water: [0, 200, 0, 0], ui: UI, radio: [0, OPEN, 0, 0], signal: [0, OPEN, 0, 0] } },
};
const CATS = Object.keys(MEDIA.cabin.paths) as Category[];
const NOOP: LoopHandle = { set() { }, stop() { } }, NOSHOT: Shot = { stop() { } };
const clamp = (v: number, a: number, b: number) => (v < a ? a : v > b ? b : v);

interface Track { id: string; out: GainNode; stems: Map<string, GainNode>; sources: AudioBufferSourceNode[]; at: number; offset: number; def: MusicDef }
interface CatNode { input: GainNode; lp: BiquadFilterNode; bone: BiquadFilterNode; out: GainNode; send: GainNode }
interface Entry { p: Promise<AudioBuffer | null>; buf: AudioBuffer | null; bytes: number; used: number; music: boolean }
interface Playing { id: string; buf: AudioBuffer; src: AudioBufferSourceNode; gain: GainNode; at: number; from: number }
type Ctx = AudioContext | OfflineAudioContext;
/** gleicht die leise gemischten Stücke an Geräusche und Stimme an */ const MUSIC_TRIM = 1.25;
/** SFX im Speicher (dekodiert), Musik: laufendes + nächstes Stück + Szene */ const SFX_BUDGET = 80e6;

/** Dauergeräusch: startet stumm, gibt seine Quelle frei, sobald es länger still ist */
class Loop implements LoopHandle {
  private g: GainNode; private lp: BiquadFilterNode; private src: AudioBufferSourceNode | null = null; private want = 0; private rate = 1; private cut = OPEN; private quiet = 0; private loading = false; private pn: StereoPannerNode | null = null; private side = 0; dead = false;
  constructor(private e: AudioEngine, private c: Ctx, readonly key: string, private d: SfxDef, dst: AudioNode, private phase?: number, pan = false) { this.g = c.createGain(); this.lp = c.createBiquadFilter(); this.g.gain.value = 0; this.lp.type = 'lowpass'; this.lp.Q.value = 0.4; this.lp.frequency.value = OPEN; this.lp.connect(this.g); if (pan) this.g.connect((this.pn = c.createStereoPanner())).connect(dst); else this.g.connect(dst); }
  set(p: LoopSet) {
    if (this.dead) return; const t = p.t ?? 0.25;
    if (p.gain !== undefined) { const v = p.gain < 0.0008 ? 0 : p.gain; if (Math.abs(v - this.want) > this.want * 0.015 + 1e-4 || (v === 0 && this.want !== 0)) { this.want = v; this.e.ramp(this.g.gain, this.d.gain * v, t); if (v > 0) { if (!this.src) this.begin(); } else this.quiet = this.c.currentTime; } }
    if (p.rate !== undefined) { const v = clamp(p.rate, 0.1, 4); if (Math.abs(v - this.rate) > 0.004) { this.rate = v; if (this.src) this.e.ramp(this.src.playbackRate, v, 0.3); } }
    if (p.lowpass !== undefined) { const v = clamp(p.lowpass, 20, OPEN); if (Math.abs(v - this.cut) > this.cut * 0.02) { this.cut = v; this.e.ramp(this.lp.frequency, v, t); } }
    if (p.pan !== undefined && this.pn && Math.abs(p.pan - this.side) > 0.02) { this.side = p.pan; this.e.ramp(this.pn.pan, clamp(p.pan, -1, 1), 0.12); }
  }
  private begin() {
    if (this.loading) return; this.loading = true; void this.e.load(this.e.sfxUrl(this.d), this.d).then((b) => {
      this.loading = false; if (!b || this.dead || this.src || this.want <= 0) return; const s = (this.src = this.c.createBufferSource()), L = this.d.end - this.d.start, at = this.c.currentTime + 0.02; s.buffer = b; s.loop = true; s.loopStart = this.d.start; s.loopEnd = this.d.end; s.playbackRate.value = this.rate; s.connect(this.lp);
      const o = this.d.group === 'signal' ? this.e.gridPhase(at, L) : (this.phase ?? Math.random() * 0.9) * L; s.start(at, this.d.start + o);
    });
  }
  tick(now: number) { if (this.src && this.want === 0 && now - this.quiet > 2.5) { this.e.halt(this.src); this.src.disconnect(); this.src = null; } }
  stop(fade = 0.4) { if (this.dead) return; this.dead = true; const t = this.c.currentTime, s = this.src; this.src = null; this.e.ramp(this.g.gain, 0, fade); if (s) this.e.halt(s, t + fade * 1.6 + 0.05); this.e.after(fade * 1.6 + 0.2, () => { this.g.disconnect(); this.lp.disconnect(); this.pn?.disconnect(); }); this.e.dropLoop(this); }
}

export class AudioEngine {
  ctx: Ctx | null = null; /** Beginn des gemeinsamen Taktrasters (Audiozeit) */ epoch = 0;
  private master!: GainNode; private musicBus!: GainNode; private voiceDuck!: GainNode; private voiceDip!: BiquadFilterNode; private shotDuck!: GainNode; private pauseLp!: BiquadFilterNode; private pauseGain!: GainNode; private openLp!: BiquadFilterNode; private levelGain!: GainNode; private layerBus!: GainNode; private shotBus!: GainNode;
  private sfxBus!: GainNode; private sfxDuck!: GainNode; /** Bodenschall weicht der Stimme kaum: nach den Hammerschlägen springt man */ private groundDuck!: GainNode; private play_!: GainNode; private uiBus!: GainNode; private voiceBus!: GainNode; private voiceHp!: BiquadFilterNode; private voiceLp!: BiquadFilterNode; private analyser!: AnalyserNode;
  private cats = new Map<Category, CatNode>(); private rooms: { c: ConvolverNode; in_: GainNode; g: GainNode; id: SpaceId }[] = []; private roomIn!: GainNode; private roomK = 0; private irs = new Map<SpaceId, AudioBuffer>();
  private cache = new Map<string, Entry>(); private warned = new Set<string>(); private pending = 0; private timers: { t: number; f: () => void }[] = [];
  private vol: Volumes = { master: 1, music: 0.8, sfx: 0.9, voice: 1 }; private medium: Medium = 'menu'; private air: [number, number] | null = null; private contact = 1;
  private track: Track | null = null; private musicToken = 0; private wanted: string | null = null; private stemWish: Record<string, number> = {}; private level = 1; private open = 1; private layers = new Map<string, { g: GainNode; src: AudioBufferSourceNode | null; want: number; quiet: number; busy: boolean }>();
  private loops = new Map<string, Loop>(); private lastVariant = new Map<string, number>(); private poly = new Map<string, number>();
  private voice_: Playing | null = null; private held: { id: string; buf: AudioBuffer; pos: number; gain: number } | null = null; private voiceToken = 0; private unduckAt = 0; private levelBuf: Float32Array<ArrayBuffer> = new Float32Array(1024);
  private shots = new Map<AudioBufferSourceNode, { id: string; g: GainNode; duck: number }>(); private paused = false; private disposed = false; private index: Record<string, { file: string; duration: number }> | null = null; private indexP: Promise<void> | null = null; private indexT = -1e9;
  /** wird aufgerufen, wenn eine Sprachzeile zu Ende ist (nicht bei stopVoice) */ onVoiceEnd: ((id: string) => void) | null = null;
  /** gilt eine in der Pause angehaltene Zeile noch? */ keepHeld: (id: string) => boolean = () => true;

  /** @param base Ordner mit music/ und sfx/; Stimmen in ../voice/ (englisch ../voice-en/). `tap` (Prüfstand): eigener Kontext, je Bus ein zusätzlicher Abgriff */
  constructor(private base = 'assets/audio/', private voiceBase = '', private tap?: { ctx: Ctx; master?: AudioNode; music?: AudioNode; sfx?: AudioNode; voice?: AudioNode }) { if (!this.base.endsWith('/')) this.base += '/'; this.voiceBase ||= this.base + (EN ? '../voice-en/' : '../voice/'); }

  // ------------------------------------------------------------------ Aufbau
  private warn(key: string, msg: string, e?: unknown) { if (this.warned.has(key)) return; this.warned.add(key); console.warn(`[audio] ${msg}`, e instanceof Error ? e.message : e ?? ''); }
  private build(): Ctx | null {
    if (this.ctx || this.disposed) return this.ctx;
    try {
      const c = (this.ctx = this.tap?.ctx ?? new AudioContext({ latencyHint: 'interactive', sampleRate: 48000 })), T = this.tap; const g = (v = 1) => { const n = c.createGain(); n.gain.value = v; return n; }, f = (type: BiquadFilterType, hz: number, q = 0.5, gain = 0) => { const n = c.createBiquadFilter(); n.type = type; n.frequency.value = hz; n.Q.value = q; n.gain.value = gain; return n; };
      // Limiter: Chrome hebt hinter dem Kompressor selbsttätig an (Aufholverstärkung) – lim_ nimmt genau das zurück. Der Clipper fängt den Rest
      const lim = c.createDynamicsCompressor(), clip = c.createWaveShaper(), cv = new Float32Array(2049); lim.threshold.value = -5; lim.knee.value = 4; lim.ratio.value = 16; lim.attack.value = 0.002; lim.release.value = 0.14; for (let i = 0; i < 2049; i++) { const x = i / 1024 - 1, a = Math.abs(x); cv[i] = Math.sign(x) * (a < 0.7 ? a : 0.7 + 0.22 * Math.tanh((a - 0.7) / 0.22)); } clip.curve = cv; const makeup = g(0.77);
      this.master = g(this.vol.master); this.master.connect(lim).connect(makeup).connect(clip).connect(T?.master ?? c.destination);
      this.musicBus = g(this.vol.music * MUSIC_TRIM); this.sfxBus = g(this.vol.sfx); this.uiBus = g(this.vol.sfx); this.voiceBus = g(this.vol.voice); for (const b of [this.musicBus, this.sfxBus, this.uiBus, this.voiceBus]) b.connect(this.master);
      if (T?.music) this.musicBus.connect(T.music); if (T?.sfx) { this.sfxBus.connect(T.sfx); this.uiBus.connect(T.sfx); } if (T?.voice) this.voiceBus.connect(T.voice);
      this.voiceDuck = g(); this.voiceDip = f('peaking', 1500, 0.55); this.shotDuck = g(); this.shotBus = g(); this.pauseLp = f('lowpass', OPEN); this.pauseGain = g(); this.openLp = f('lowpass', OPEN, 0.3); this.levelGain = g(this.level); this.layerBus = g();
      this.openLp.connect(this.levelGain).connect(this.shotDuck); this.layerBus.connect(this.shotDuck); this.shotDuck.connect(this.voiceDip); this.shotBus.connect(this.voiceDip); this.voiceDip.connect(this.voiceDuck).connect(this.pauseLp).connect(this.pauseGain).connect(this.musicBus);
      this.voiceHp = f('highpass', 20); this.voiceLp = f('lowpass', OPEN); this.analyser = c.createAnalyser(); this.analyser.fftSize = 1024; this.voiceHp.connect(this.voiceLp).connect(this.analyser).connect(this.voiceBus);
      this.play_ = g(); this.play_.connect(this.sfxBus); this.sfxDuck = g(); this.sfxDuck.connect(this.play_); this.groundDuck = g(); this.groundDuck.connect(this.play_); this.roomIn = g(); for (let i = 0; i < 2; i++) { const r = { in_: g(0), c: c.createConvolver(), g: g(1), id: 'none' as SpaceId }; r.c.normalize = false; this.roomIn.connect(r.in_).connect(r.c).connect(r.g).connect(this.sfxDuck); this.rooms.push(r); }
      for (const k of CATS) {
        const [gain, hz, bone, room] = MEDIA[this.medium].paths[k], input = g(), lp = f('lowpass', hz), b = f('peaking', 140, 0.8, bone), out = g(gain), send = g(room);
        input.connect(lp).connect(b).connect(out).connect(k === 'ui' ? this.uiBus : k === 'signal' || k === 'radio' ? this.play_ : k === 'ground' ? this.groundDuck : this.sfxDuck); out.connect(send).connect(this.roomIn); this.cats.set(k, { input, lp, bone: b, out, send });
      }
      this.epoch = c.currentTime + 0.05; this.space(MEDIA[this.medium].space, 0.01);
    } catch (e) { this.warn('ctx', 'WebAudio nicht verfügbar', e); this.ctx = null; }
    return this.ctx;
  }
  /** aus einer Nutzergeste heraus aufrufen. true = Ton läuft */
  async unlock(): Promise<boolean> { const c = this.build(); if (!c) return false; if (!this.indexP) void this.loadIndex(); if (c instanceof AudioContext && c.state !== 'running') { try { await Promise.race([c.resume(), new Promise((r) => setTimeout(r, 1500))]); } catch (e) { this.warn('resume', 'resume fehlgeschlagen', e); } } return this.running; }
  get running() { return !!this.ctx && (this.ctx.state === 'running' || !!this.tap); }
  /** Audiozeit; 0 ohne Kontext */ get now() { return this.ctx?.currentTime ?? 0; }
  /** Verzögerung bis zum Ohr (s) */ get latency() { const c = this.ctx as AudioContext | null; return c && !this.tap ? clamp((c.outputLatency || 0) + (c.baseLatency || 0), 0, 0.35) : 0; }
  /** Fenster verdeckt: kurz abblenden, dann Audiouhr anhalten (Stimme, Musik und Spiel bleiben beieinander) */
  async suspend() { const c = this.ctx; if (!(c instanceof AudioContext) || c.state !== 'running') return; this.ramp(this.master.gain, 0, 0.05); await new Promise((r) => setTimeout(r, 90)); if (document.hidden) { try { await c.suspend(); } catch { /* schon geschlossen */ } if (!document.hidden) void this.resume(); /* inzwischen zurück */ } else this.ramp(this.master.gain, this.vol.master, 0.1); }
  async resume() { const c = this.ctx; if (!(c instanceof AudioContext) || this.disposed) return; this.ramp(this.master.gain, this.vol.master, 0.4); try { await Promise.race([c.resume(), new Promise((r) => setTimeout(r, 1500))]); } catch { /* braucht eine Geste: director meldet sich erneut */ } this.ramp(this.master.gain, this.vol.master, 0.4); }
  dispose() { if (this.disposed) return; this.disposed = true; const c = this.ctx; for (const l of this.loops.values()) l.dead = true; this.loops.clear(); this.cache.clear(); this.timers.length = 0; this.track = null; this.ctx = null; if (c instanceof AudioContext) void c.close().catch(() => { }); }
  setVolumes(v: Partial<Volumes>) { Object.assign(this.vol, v); if (!this.ctx) return; for (const [n, x] of [[this.master, this.vol.master], [this.musicBus, this.vol.music * MUSIC_TRIM], [this.sfxBus, this.vol.sfx], [this.uiBus, this.vol.sfx], [this.voiceBus, this.vol.voice]] as [GainNode, number][]) this.ramp(n.gain, x, 0.08); }
  getVolumes(): Volumes { return { ...this.vol }; }

  /** exponentielle Annäherung; nach `sec` sind ~95 % erreicht. Setzt immer am aktuellen Wert an, also ohne Knacken */
  ramp(p: AudioParam, v: number, sec: number, at?: number) { const t = Math.max(at ?? 0, this.ctx!.currentTime); p.cancelScheduledValues(t); p.setTargetAtTime(v, t, Math.max(0.004, sec / 3)); }
  halt(s: AudioScheduledSourceNode, at = 0) { try { s.stop(at); } catch { /* schon beendet */ } }
  /** Aufgabe in `sec` Sekunden Audiozeit */ after(sec: number, f: () => void) { this.timers.push({ t: this.now + sec, f }); }
  dropLoop(l: Loop) { if (this.loops.get(l.key) === l) this.loops.delete(l.key); }
  /** einmal je Bild */
  tick() {
    const c = this.ctx; if (!c) return; const t = c.currentTime; for (let i = this.timers.length - 1; i >= 0; i--) if (this.timers[i].t <= t) { const f = this.timers[i].f; this.timers.splice(i, 1); f(); }
    for (const l of this.loops.values()) l.tick(t); for (const l of this.layers.values()) if (l.src && l.want === 0 && t - l.quiet > 9) { this.halt(l.src); l.src.disconnect(); l.src = null; } if (this.unduckAt && t > this.unduckAt) { this.unduckAt = 0; this.duck(false); }
  }

  // ------------------------------------------------------------------ Laden
  /** laufende Ladevorgänge (Prüfstand wartet darauf) */ get busy() { return this.pending; }
  load(url: string, clip?: ClipDef, music = false): Promise<AudioBuffer | null> {
    const c = this.ctx; if (!c) return Promise.resolve(null); let e = this.cache.get(url); if (e) { e.used = c.currentTime; return e.p; }
    if (performance.now() < (this.missing.get(url) ?? 0)) return Promise.resolve(null); const n: Entry = (e = { p: null as any, buf: null, bytes: 0, used: c.currentTime, music }); this.pending++; n.p = (async () => {
      try {
        const m = clip && this.made.get(clip.file); if (m) { const x = m(c.sampleRate), q = c.createBuffer(1, x.length, c.sampleRate); q.copyToChannel(x, 0); n.buf = q; n.bytes = x.length * 4; return q; }
        const r = await fetch(url); if (!r.ok) throw new Error(`HTTP ${r.status}`); if ((r.headers.get('content-type') ?? '').includes('text/html')) throw new Error('Datei fehlt');
        const b = await c.decodeAudioData(await r.arrayBuffer()); if (clip?.loop) healSeam(b, clip); n.buf = b; n.bytes = b.length * b.numberOfChannels * 4; if (!music) this.trim(); return b;
      } catch (x) { if (!this.disposed) this.warn(url, `nicht ladbar: ${url}`, x); if (this.cache.get(url) === n) this.cache.delete(url); this.missing.set(url, performance.now() + 30000); return null; } finally { this.pending--; }
    })(); this.cache.set(url, n); return n.p;
  }
  /** fehlgeschlagen, gesperrt bis (ms): verhindert Dauerfeuer, erlaubt aber einen neuen Versuch */ private missing = new Map<string, number>();
  /** am längsten nicht benutzte Geräusche freigeben (laufende Quellen halten ihren Puffer selbst) */
  private trim() { let s = 0; const a: [string, Entry][] = []; for (const x of this.cache) if (!x[1].music) { s += x[1].bytes; a.push(x); } if (s < SFX_BUDGET) return; a.sort((p, q) => p[1].used - q[1].used); for (const [k, x] of a) { if (s < SFX_BUDGET * 0.8) break; if (!x.buf) continue; s -= x.bytes; this.cache.delete(k); } }
  private made = new Map<string, (rate: number) => Float32Array<ArrayBuffer>>();
  /** Berechneter Klang (nur crew/sound.ts): danach unter seiner Kennung zu spielen wie eine Datei. make liefert eine Spur in der gegebenen Abtastrate */
  define(id: string, bus: Category, make: (rate: number) => Float32Array<ArrayBuffer>) { const file = 'made:' + id; this.made.set(file, make); manifest.sfx[id] = { file, start: 0, end: 0, loop: false, gain: 1, dur: 0, bus, group: 'made' }; }
  get memory() { let music = 0, sfx = 0; for (const e of this.cache.values()) if (e.music) music += e.bytes; else sfx += e.bytes; return { music, sfx, files: this.cache.size, loops: this.loops.size }; }
  musicUrl = (d: ClipDef) => `${this.base}music/${d.file}`; sfxUrl = (d: ClipDef) => `${this.base}sfx/${d.file}`;
  /** Gruppen: ship, foot, suit, env, dive, creature, signal, ui, machine, build, ice, storm, bolt, stinger – oder eine Musik-Kennung */
  async preload(group: string, filter?: (id: string) => boolean): Promise<void> {
    if (!this.ctx) return; const jobs: Promise<unknown>[] = [];
    if (group === 'stinger') { for (const m of Object.values(manifest.music)) if (m.duck > 0) for (const s of Object.values(m.stems)) jobs.push(this.load(this.musicUrl(s), s)); }
    else if (manifest.music[group]) jobs.push(...this.loadTrack(group)); else for (const [id, s] of Object.entries(manifest.sfx)) if (s.group === group && (!filter || filter(id))) jobs.push(this.load(this.sfxUrl(s), s));
    await Promise.all(jobs);
  }
  unload(group: string) { for (const s of Object.values(manifest.sfx)) if (s.group === group) this.cache.delete(this.sfxUrl(s)); }
  private loadTrack(id: string) { return Object.values(manifest.music[id].stems).map((s) => this.load(this.musicUrl(s), s, manifest.music[id].duck === 0)); }
  /** nur laufende, gewünschte und vorgemerkte Stücke im Speicher behalten (ein Stück = 45–110 MB dekodiert) */
  private trimMusic() { const k = new Set([this.track?.id, this.wanted, this.next, ...[...this.shots.values()].map((s) => s.id)]); for (const [id, m] of Object.entries(manifest.music)) if (m.duck === 0 && !k.has(id)) for (const s of Object.values(m.stems)) this.cache.delete(this.musicUrl(s)); }

  private next: string | null = null;
  /** nächstes Stück vorladen und behalten, bis ein anderes vorgemerkt wird (null = Vormerkung löschen) */
  prefetch(id: string | null) { if (id === this.next) return; this.next = id; if (id && this.ctx && manifest.music[id]) this.loadTrack(id); this.trimMusic(); }

  // ------------------------------------------------------------------ Taktraster
  nextBar(min = 0.06, every = 1): number { const B = BAR * every; return this.epoch + Math.ceil((this.now + min - this.epoch) / B) * B; }
  gridPhase(at: number, len: number) { return (((at - this.epoch) % len) + len) % len; }
  /** Stand des Herztakts, wie er JETZT aus den Lautsprechern kommt (s seit Taktbeginn) */
  get beat() { return this.gridPhase(this.now - this.latency, BAR); }
  /** Hüllkurven 0..1 für Licht und Bewegung */
  pulse() { const t = this.beat, h = manifest.heartbeat, e = (o: number, tau: number) => { const x = (t - o + BAR) % BAR; return x < 0.03 ? x / 0.03 : Math.exp(-(x - 0.03) / tau); }; return { bar: Math.floor((this.now - this.epoch) / BAR), phase: t / BAR, lub: e(h.lub, 0.16), dub: e(h.dub, 0.12), third: e(h.third, 0.12), deep: e(h.deep, 0.5) }; }

  // ------------------------------------------------------------------ Musik
  get musicId() { return this.wanted; } /** Szenen und Einwürfe laufen */ get scenes() { return [...this.shots.values()].map((s) => s.id); }
  /** Takte seit Beginn des laufenden Stücks */ get musicBar() { return this.track ? Math.max(0, (this.now - this.track.at) / BAR) : 0; }
  /** Loop-Stück wechseln; null = ausblenden. Beginnt auf dem nächsten Takt, wahlweise in einem anderen Abschnitt (`from`, Takte). fade in Sekunden */
  setMusic(id: string | null, o: { fade?: number; from?: number; stems?: Record<string, number> } = {}): void {
    if (o.stems) for (const [k, v] of Object.entries(o.stems)) this.setStem(k, v, o.fade ?? 2); if (id === this.wanted || !this.ctx) return;
    this.wanted = id; const token = ++this.musicToken, fade = o.fade ?? 2 * BAR; this.stemWish = { ...o.stems }; if (!id) { this.fadeOut(fade, this.now); return; }
    const def = manifest.music[id]; if (!def) { this.warn('m:' + id, `unbekannte Musik ${id}`); return; } const names = Object.keys(def.stems);
    void Promise.all(this.loadTrack(id)).then((bufs) => {
      const c = this.ctx; if (!c || token !== this.musicToken || this.disposed || bufs.every((b) => !b)) return; const at = this.nextBar(0.08); this.fadeOut(fade, at);
      const in_ = c.createGain(), out = c.createGain(), t: Track = { id, out, stems: new Map(), sources: [], at, offset: ((o.from ?? 0) % def.bars) * BAR, def }; in_.gain.value = 0; in_.gain.setValueAtTime(0, at); if (fade < 0.05) in_.gain.setValueAtTime(1, at); else in_.gain.setValueCurveAtTime(SIN, at, fade); in_.connect(out).connect(this.openLp);
      names.forEach((n, i) => { const b = bufs[i]; if (!b) return; const d = def.stems[n], s = c.createBufferSource(), g = c.createGain(); g.gain.value = this.stemWish[n] ?? (n === 'base' ? 1 : 0); s.buffer = b; s.loop = def.loop; s.loopStart = d.start; s.loopEnd = d.end; s.connect(g).connect(in_); s.start(at, d.start + t.offset); t.stems.set(n, g); t.sources.push(s); });
      this.track = t; this.trimMusic();
    });
  }
  private fadeOut(fade: number, at: number) { const t = this.track; if (!t || !this.ctx) return; this.track = null; this.ramp(t.out.gain, 0, fade * 0.95, at); const end = at + fade * 1.9 + 0.1; for (const s of t.sources) this.halt(s, end); this.after(end - this.now + 0.1, () => { t.out.disconnect(); t.sources.forEach((s) => s.disconnect()); this.trimMusic(); }); }
  /** z. B. setStem('tension', 0..1) im Reiseflug, setStem('singer', 0..1) im Wasser */
  setStem(stem: string, gain: number, fade = 1.5): void { if (this.stemWish[stem] === gain) return; this.stemWish[stem] = gain; const g = this.track?.stems.get(stem); if (g) this.ramp(g.gain, gain, fade); }
  /** Pegel (0..1) und Öffnung (0 dumpf … 1 offen) der Loop-Musik */
  setMix(level: number, open: number, sec = 2.5) { if (!this.ctx) { this.level = level; this.open = open; return; } if (Math.abs(level - this.level) > 0.004) { this.level = level; this.ramp(this.levelGain.gain, level, sec); } if (Math.abs(open - this.open) > 0.004) { this.open = open; this.ramp(this.openLp.frequency, open > 0.985 ? OPEN : 320 * Math.pow(2, open * 5.6), sec); } }
  /** Zusatzebenen danger, awe, life: passen harmonisch über jedes Stück, laufen im selben Takt */
  setLayer(id: string, gain: number, sec = 2.4): void {
    const c = this.ctx, d = manifest.layers?.[id]; if (!c || !d) return; let l = this.layers.get(id); if (!l) { if (gain < 0.01) return; const g = c.createGain(); g.gain.value = 0; g.connect(this.layerBus); this.layers.set(id, (l = { g, src: null, want: 0, quiet: 0, busy: false })); } if (gain < 0.01) gain = 0; const L = l;
    if (Math.abs(gain - l.want) > 0.02 || (gain === 0 && l.want !== 0)) { l.want = gain; this.ramp(l.g.gain, gain, sec); if (gain === 0) l.quiet = c.currentTime; }
    if (gain > 0 && !l.src && !l.busy) { l.busy = true; void this.load(this.musicUrl(d), d).then((b) => { L.busy = false; if (!b || L.src || L.want === 0 || this.ctx !== c) return; const s = (L.src = c.createBufferSource()), at = this.nextBar(0.05); s.buffer = b; s.loop = true; s.loopStart = d.start; s.loopEnd = d.end; s.connect(L.g); s.start(at, d.start); }); }
  }
  /** Szene (duck 0: verdrängt die Loop-Musik, beginnt im Takt) oder Einwurf (senkt sie ab, sofort). Löst auf, wenn sie zu Ende ist */
  async playOneShotMusic(id: string, o: { gain?: number; from?: number } = {}): Promise<void> {
    const def = manifest.music[id]; if (!def) { this.warn('m:' + id, `unbekannte Musik ${id}`); return; } if (!this.ctx) return; const b = (await Promise.all(this.loadTrack(id)))[0], c = this.ctx; if (!b || !c || this.disposed) return;
    const at = def.duck > 0 ? c.currentTime + 0.02 : this.nextBar(0.06), s = c.createBufferSource(), g = c.createGain(); g.gain.value = o.gain ?? 1; s.buffer = b; s.connect(g).connect(this.shotBus); s.start(at, (o.from ?? 0) * BAR); this.shots.set(s, { id, g, duck: def.duck }); this.ramp(this.shotDuck.gain, this.duckLevel(), def.duck > 0 ? 0.4 : 1.6, at);
    await new Promise<void>((res) => { s.onended = () => res(); }); this.shots.delete(s); g.disconnect(); if (this.ctx) { this.ramp(this.shotDuck.gain, this.duckLevel(), 3); this.trimMusic(); }
  }
  private duckLevel() { let m = 1; for (const s of this.shots.values()) m = Math.min(m, s.duck); return m; }
  stopOneShots(fade = 0.6) { if (!this.ctx) return; for (const [s, x] of this.shots) { this.ramp(x.g.gain, 0, fade); this.halt(s, this.now + fade * 1.6); } }

  // ------------------------------------------------------------------ Geräusche
  private resolve(id: string): SfxDef | null { const v = manifest.variants[id]; if (v) { let k = Math.floor(Math.random() * v.length); if (v.length > 1 && k === this.lastVariant.get(id)) k = (k + 1) % v.length; this.lastVariant.set(id, k); id = v[k]; } const d = manifest.sfx[id]; if (!d) this.warn('s:' + id, `unbekannter Klang ${id}`); return d ?? null; }
  /** Kennung mit Nummer = genau diese Variante, Stammname (z. B. 'step_ice') = zufällige, nie zweimal dieselbe */
  play(id: string, o: PlayOpts = {}): Shot {
    const d = this.resolve(id), c = this.ctx; if (!d || !c || !(this.running)) return NOSHOT; const n = this.poly.get(id) ?? 0, due = o.at ?? c.currentTime + (o.delay ?? 0), rate = clamp(o.rate ?? 1, 0.1, 4), gain = d.gain * (o.gain ?? 1), pan = o.pan ?? 0, lowpass = o.lowpass ?? OPEN, bus = o.bus ?? d.bus, from = Math.max(0, o.from ?? 0); /* sofort lesen: Aufrufer benutzen ihr Objekt weiter */ if (n > 7) return NOSHOT; this.poly.set(id, n + 1); let src: AudioBufferSourceNode | null = null, g: GainNode | null = null, off = false; const free = () => this.poly.set(id, (this.poly.get(id) ?? 1) - 1);
    void this.load(this.sfxUrl(d), d).then((b) => {
      if (!b || off || this.ctx !== c || c.currentTime - due > (this.tap ? 1e9 : 0.7)) { free(); return; }
      const s = (src = c.createBufferSource()), a = (g = c.createGain()); s.buffer = b; s.playbackRate.value = rate; a.gain.value = gain; let end: AudioNode = s;
      if (lowpass < OPEN) { const f = c.createBiquadFilter(); f.type = 'lowpass'; f.Q.value = 0.4; f.frequency.value = lowpass; end.connect(f); end = f; } end.connect(a); end = a; if (pan) { const p = c.createStereoPanner(); p.pan.value = clamp(pan, -1, 1); end.connect(p); end = p; }
      end.connect(this.cats.get(bus)!.input); s.onended = () => { end.disconnect(); free(); }; const t0 = Math.max(c.currentTime, due); if (from) { a.gain.setValueAtTime(0, t0); a.gain.linearRampToValueAtTime(gain, t0 + 0.03); } s.start(t0, d.start + from);
    });
    return { stop: (fade = 0.2) => { off = true; if (src && g && this.ctx === c) { this.ramp(g.gain, 0, fade); this.halt(src, c.currentTime + fade * 1.6); } } };
  }
  /** Dauergeräusch; gleicher key liefert den vorhandenen Loop zurück. Startet stumm und folgt set({gain}). phase 0..1: Einstiegspunkt */
  loop(id: string, key = id, o: { bus?: Category; phase?: number; /** Richtung über set({pan}) */ pan?: boolean } = {}): LoopHandle { const old = this.loops.get(key); if (old) return old; const c = this.ctx, d = c && this.resolve(id); if (!d || !c) return NOOP; const l = new Loop(this, c, key, d, this.cats.get(o.bus ?? d.bus)!.input, o.phase, o.pan); this.loops.set(key, l); return l; }
  stopAllLoops(fade = 0.6) { for (const l of [...this.loops.values()]) l.stop(fade); }
  /** Übertragungsweg wechseln (weich). air: [Pegel, Grenzfrequenz] der Außenluft, z. B. dünn und dumpf auf dem Mars */
  setMedium(m: Medium, fade = 0.6, air: [number, number] | null = null): void {
    const same = m === this.medium, sameAir = air?.[0] === this.air?.[0] && air?.[1] === this.air?.[1]; if (same && sameAir) return; this.medium = m; this.air = air; if (!this.ctx) return; const M = MEDIA[m];
    for (const k of CATS) { const [g, f, b, room] = M.paths[k], n = this.cats.get(k)!, A = k === 'air' && air; this.ramp(n.out.gain, A ? g * air![0] : k === 'ground' ? g * this.contact : g, fade); this.ramp(n.lp.frequency, A ? Math.min(f, air![1]) : f, fade); this.ramp(n.bone.gain, b, fade); this.ramp(n.send.gain, room, fade); }
    if (!same) this.space(M.space, fade); const suit = m === 'suit_vacuum' || m === 'suit_air'; this.ramp(this.voiceHp.frequency, suit ? 170 : 20, fade); this.ramp(this.voiceLp.frequency, suit ? 6800 : OPEN, fade);
  }
  getMedium(): Medium { return this.medium; }
  /** Sohlen am Boden 0..1: wer springt, hört den Boden nicht mehr */
  setContact(v: number) { if (v === this.contact) return; this.contact = v; const n = this.cats.get('ground'); if (n) this.ramp(n.out.gain, MEDIA[this.medium].paths.ground[0] * v, 0.05); }
  /** Raum überblenden: Antwort in den ruhenden Falter laden, dann Eingänge kreuzen (der alte Raum klingt aus) */
  space(id: SpaceId, fade = 0.6) { const c = this.ctx; if (!c || this.rooms[this.roomK].id === id) return; const a = this.rooms[this.roomK], b = this.rooms[(this.roomK ^= 1)]; this.ramp(a.in_.gain, 0, fade); if (id !== 'none') { let ir = this.irs.get(id); if (!ir) this.irs.set(id, (ir = impulse(c, id))); if (b.id !== id) b.c.buffer = ir; this.ramp(b.in_.gain, 1, fade); } else this.ramp(b.in_.gain, 0, fade); b.id = id; }
  /** Spiel angehalten: Geräusche schweigen, Musik rückt hinter die Tür, eine laufende Zeile wartet */
  setPaused(on: boolean) {
    if (on === this.paused) return; this.paused = on; if (!this.ctx) return; this.ramp(this.play_.gain, on ? 0 : 1, on ? 0.25 : 0.5); this.ramp(this.pauseLp.frequency, on ? 620 : OPEN, on ? 0.6 : 1.2); this.ramp(this.pauseGain.gain, on ? 0.62 : 1, 0.8);
    if (on) { const v = this.voice_; if (v) { const pos = this.now - v.at + v.from; this.cutVoice(0.05); if (pos < v.buf.duration - 0.25) this.held = { id: v.id, buf: v.buf, pos: Math.max(0, pos - 0.12), gain: v.gain.gain.value }; } } else { const h = this.held; this.held = null; if (h && this.keepHeld(h.id)) { this.cutVoice(0.05); this.speak(h.id, h.buf, h.gain, h.pos); } }
  }

  // ------------------------------------------------------------------ Stimme
  /** Verzeichnis der Zeilen. Fehlt es (noch), wird später erneut gefragt; so entstehen nie Ladefehler für fehlende Zeilen */
  private loadIndex(): Promise<void> { this.indexT = performance.now(); return (this.indexP = (async () => { try { const r = await fetch(this.voiceBase + 'index.json'), t = r.ok ? await r.text() : ''; this.index = t.trimStart().startsWith('{') ? JSON.parse(t) : null; } catch { this.index = null; } })()); }
  private async line(id: string) { if (!this.ctx) return null; if (!this.index && performance.now() - this.indexT > 20000) void this.loadIndex(); await this.indexP; const e = this.index?.[id]; return e ? this.load(this.voiceBase + e.file) : null; }
  /** Dauer laut Verzeichnis, 0 = nicht vorhanden */ voiceDuration(id: string) { return this.index?.[id]?.duration ?? 0; }
  preloadVoice(ids: string[]): Promise<unknown> { return Promise.all(ids.slice(0, 4).map((i) => this.line(i))); }
  /** startet eine Zeile und liefert deren Dauer in s (0, wenn sie fehlt oder kein Ton läuft) */
  async voice(id: string, o: { gain?: number } = {}): Promise<number> {
    const token = ++this.voiceToken; if (!this.running) return 0; const b = await this.line(id); if (!b || !this.ctx || token !== this.voiceToken || this.disposed) return 0; if (!this.paused) this.held = null; this.cutVoice(0.06); this.speak(id, b, o.gain ?? 1, 0); const e = this.index?.[id]; if (e) this.cache.delete(this.voiceBase + e.file) /* Zeilen laufen meist einmal */; return b.duration;
  }
  private speak(id: string, b: AudioBuffer, gain: number, from: number) {
    const c = this.ctx!, s = c.createBufferSource(), g = c.createGain(), at = c.currentTime + 0.03; g.gain.value = 0; g.gain.setValueAtTime(0, at); g.gain.linearRampToValueAtTime(gain, at + (from > 0 ? 0.06 : 0.004)); const end = at + b.duration - from; if (end - at > 0.3) { g.gain.setValueAtTime(gain, end - 0.09); g.gain.linearRampToValueAtTime(0, end - 0.05); /* hart geschnittene Enden */ } s.buffer = b; s.connect(g).connect(this.voiceHp); s.start(at, from); const p: Playing = (this.voice_ = { id, buf: b, src: s, gain: g, at, from }); this.unduckAt = 0; this.duck(true);
    s.onended = () => { g.disconnect(); if (this.voice_ !== p) return; this.voice_ = null; this.unduckAt = this.now + 0.9; this.onVoiceEnd?.(id); };
  }
  /** Musik unter der Stimme: leiser und in der Sprachlage ausgehöhlt; Bass und Luft bleiben. Bleibt zwischen zwei Zeilen unten */
  private duck(on: boolean) { if (!this.ctx) return; this.ramp(this.voiceDuck.gain, on ? 0.56 : 1, on ? 0.3 : 1.8); this.ramp(this.voiceDip.gain, on ? -6 : 0, on ? 0.3 : 1.8); this.ramp(this.sfxDuck.gain, on ? 0.5 : 1, on ? 0.3 : 1.4); this.ramp(this.groundDuck.gain, on ? 0.8 : 1, on ? 0.3 : 1.4); }
  private cutVoice(fade: number) { const v = this.voice_; if (!v || !this.ctx) return; this.voice_ = null; this.ramp(v.gain.gain, 0, fade); this.halt(v.src, this.now + fade * 1.8); this.unduckAt = this.now + 0.25; }
  stopVoice() { this.voiceToken++; if (!this.paused) this.held = null; this.cutVoice(0.05); }
  isVoicePlaying(): boolean { return !!this.voice_; }
  /** 0..1, für Sprechanzeige und Pegel */
  getVoiceLevel(): number { if (!this.ctx || !this.voice_) return 0; this.analyser.getFloatTimeDomainData(this.levelBuf); let s = 0; for (let i = 0; i < this.levelBuf.length; i++) s += this.levelBuf[i] * this.levelBuf[i]; return clamp((20 * Math.log10(Math.sqrt(s / this.levelBuf.length) + 1e-6) + 46) / 34, 0, 1); }
}
/** gleichleistungsartige Einblendung */ const SIN = Float32Array.from({ length: 64 }, (_, i) => Math.sin(((i / 63) * Math.PI) / 2));
/** Opus rekonstruiert Anfang und Ende eines Loops nie bitgleich. Die letzten 200 ms vor loopEnd werden darum in den Vorlauf vor loopStart (gleiche Musik, siehe encode.py) überblendet: der Sprung zurück ist danach samplegenau stetig. */
function healSeam(b: AudioBuffer, d: ClipDef) { const s = Math.round(d.start * b.sampleRate), e = Math.round(d.end * b.sampleRate), k = Math.min(Math.round(0.2 * b.sampleRate), s); if (k < 64 || e > b.length) return; for (let ch = 0; ch < b.numberOfChannels; ch++) { const x = b.getChannelData(ch); for (let i = 0; i < k; i++) { const w = 0.5 - 0.5 * Math.cos((Math.PI * (i + 1)) / k), o = e - k + i; x[o] = x[o] * (1 - w) + x[s - k + i] * w; } } }
