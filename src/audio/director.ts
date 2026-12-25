import type { Game, GameSystem } from '../core/game';
import { AudioEngine } from './AudioEngine';
import { Action } from './action'; import { Foley } from './foley'; import { Heart } from './heart'; import { Score } from './score';
/**
 * Tonregie, System 'sound'. Hört auf Spielzustand und Ereignisse, steuert Partitur (score.ts), Umgebung (foley.ts), Kampf und Bauen (action.ts) und Herzschlag (heart.ts).
 * Nach außen: unlock(), engine.voice/stopVoice, pulse(voices, level), applySettings(s). Alles andere ergibt sich aus Ereignissen (docs/ENGINE.md, Abschnitt Ton).
 */
export class Sound implements GameSystem {
  name = 'sound'; readonly engine: AudioEngine; readonly score: Score; readonly foley: Foley; readonly heart: Heart; readonly action: Action; private actT = 0; private lastT = 0; private scoreT = 0; private uiT = 0; private loaded = new Set<string>(); private womb = 0; private wasRecovering = false; private lifeCue = -1e9; private aim = ''; private aimT = -1e9; private floorT = -1e9; private off: (() => void)[] = [];
  /** @param test Prüfstand: fertige Engine auf einem OfflineAudioContext, ohne Fensterereignisse */
  constructor(private g: Game, test?: AudioEngine) {
    const e = (this.engine = test ?? new AudioEngine(`${g.assets.base.replace(/\/?$/, '/')}audio/`)); this.score = new Score(g, e); this.foley = new Foley(g, e); this.action = new Action(g, e, this.foley); this.heart = new Heart(e); this.applySettings(g.settings);
    e.keepHeld = (id) => g.get('story')?.radio?.current?.id === id; this.listen(); if (!test) this.dom();
  }
  /** aus der ersten Nutzergeste (ui.ts); darf beliebig oft kommen */
  async unlock(): Promise<boolean> { const ok = await this.engine.unlock(); if (ok) { this.need('ui'); this.need('signal', (id) => id.startsWith('pulse_') || id === 'rx_loop'); } return ok; }
  applySettings(s: { master: number; music: number; sfx: number; voice: number }) { this.engine.setVolumes({ master: s.master, music: s.music, sfx: s.sfx, voice: s.voice }); }
  /** Herzschlag vom Horcher (receiver.ts, je Takt). Meist ist der Takt da schon vorausgeplant */
  pulse(voices: number, level: number) { this.heart.pulse(voices, level * this.score.beat); }
  private need(group: string, filter?: (id: string) => boolean) { if (this.loaded.has(group) || !this.engine.running) return; this.loaded.add(group); void this.engine.preload(group, filter); }

  private listen() {
    const g = this.g, e = this.engine, f = this.foley, sc = this.score, on = (n: string, h: (p: any) => void) => this.off.push(g.events.on(n, h));
    this.action.listen(on); on('cue', ({ id }) => {
      if (id === 'new_game' || id === 'cockpit_off') { f.boot(false, false); } else if (id === 'cockpit_boot') f.boot(true); else if (id === 'm0_free' && f.power < 0.5) f.boot(true, false); else if (id === 'm5_descent') f.descend(true); else if (id === 'm5_water' || id === 'm5_surface') f.descend(false); if (id.startsWith('life_')) this.lifeCue = e.now; if (id === 'cockpit_boot' && g.get('story')?.done) return; /* freies Erkunden: Bord erwacht, Musik nach Ort */ sc.cue(id);
    });
    on('story', ({ step, stage }) => { if (!(step === 'm0' && (stage === 'schwarz' || !stage)) && step !== 'm0' && f.power < 1) f.boot(true, false); f.descend(false); sc.stage(step, stage); }); on('say:end', ({ id }) => sc.sayEnd(id));
    on('settings', (s) => this.applySettings(s)); on('paused', (p) => e.setPaused(!!p)); on('mode', ({ to }) => { if (to === 'eva') { this.need('foot'); this.need('suit'); } if (to === 'dive') this.need('dive'); if (to === 'menu') sc.release(); }); on('cruiseEnd', () => sc.wonder(0.8));
    on('step', (s) => { if (!g.crew?.sound.hush) f.step(s); }); on('touchdown', (p) => f.touchdown(p?.v ?? 1, !!p?.hard)); on('liftoff', () => f.one('creak', 0.3, 0.9)); on('bump', (p) => f.one('dust_hit', Math.min(1, 0.4 + (p?.v ?? 1) * 0.1), 0.6)); on('crash', () => f.crash()); on('eva:hardland', () => f.one('land', 1, 0.8)); on('floor', () => { if (e.now - this.floorT > 7) { this.floorT = e.now; f.one('creak', 0.5, 0.8); } }); /* kommt je Bild, solange man am Boden der Flughöhe hängt */
    on('hatch', (open) => f.one(open ? 'airlock_out' : 'airlock_in', 0.8)); on('gear', (x) => f.one(x ? 'gear_extend' : 'gear_retract', 0.8)); on('lights', () => { const out = !!g.get('eva')?.active; f.one('switch', out ? 0.35 : 0.6, 1, out ? 1800 : 20000, 0, undefined, out ? 'suit' : 'cabin'); }); on('autoland', (a) => f.one('switch', 0.5, a ? 1.05 : 0.9)); on('decouple', () => f.one('switch', 0.5, 0.95)); on('visor', () => f.one('suit_cloth', 0.6, 1.3)); on('receiver', (r) => f.one(r ? 'radio_on' : 'radio_off', 0.35));
    on('interact', ({ id }) => { if (/core/.test(id)) f.one('core_pull', 0.9); else if (/^(ship_|post_)|anker|anchor|mast/.test(id)) return; /* Schleuse klingt über 'hatch', Bauen über 'post' und 'storm' */ else if (/capsule|dive/.test(id)) f.one('hatch', 0.5, 1, 1200, 0, undefined, 'suit'); else f.one('switch', 0.5, 0.9, 3000, 0, undefined, g.get('eva')?.active ? 'suit' : 'cabin'); });
    on('scan:start', () => f.scan(true)); on('scan:stop', () => f.scan(false)); on('scanned', (p) => { f.scan(false); f.one('scan_confirm', 0.6); if (p?.life) { sc.closeness(0.9); if (e.now - this.lifeCue > 15 && !sc.silent && !g.get('story')?.cine) sc.hit('discovery', 0.8); } });
    on('dive:ping', (p) => f.sonar(p?.d ?? 1e9)); on('dive:breakthrough', () => f.breach()); on('dive:bump', (p) => f.one('impact_hull', Math.min(0.5, 0.15 + (p?.v ?? 0.5) * 0.15), 0.8, 900, 0, undefined, 'water')); on('dive:answer', () => f.one('singer_call', 0.75)); on('dive:water', () => { f.descend(false); f.ascend(false); }); on('dive:end', () => f.ascend(true)); on('dive:surface', () => { f.descend(false); f.ascend(false); });
    on('objective', (p) => { const t = String(p?.text ?? '').replace(/[\d.,]+/g, ''); if (!t || t === this.aim) return; /* Zählerstände sind kein neues Ziel */ this.aim = t; if (e.now - this.aimT > 6 && !g.get('story')?.cine && !sc.silent) { this.aimT = e.now; f.one('ui_objective', 0.4); } }); on('photo', () => f.one('switch', 0.5, 1.3, 20000, 0, undefined, 'ui')); on('lightning', (p) => p?.near || f.lightning(p?.distance ?? 1e9, p?.power ?? 0.5));
  }
  private dom() {
    const e = this.engine, d = document, wake = () => { if (e.ctx && !e.running) void e.resume(); }; const add = (t: EventTarget, n: string, h: (ev: any) => void, o?: AddEventListenerOptions) => { t.addEventListener(n, h, o); this.off.push(() => t.removeEventListener(n, h, o)); };
    add(d, 'visibilitychange', () => { if (d.hidden && !this.g.crew) void e.suspend(); /* in der Mannschaft läuft das Spiel verdeckt weiter, der Funk auch */ else void e.resume(); }); add(d, 'pointerdown', wake, { capture: true, passive: true }); add(d, 'keydown', wake, { capture: true, passive: true });
    // Bedienoberfläche: sehr leise, höchstens alle 70 ms
    const btn = (ev: Event) => (ev.target as HTMLElement | null)?.closest?.('#ui button, #ui [role=menuitem], #ui input, #ui a') as HTMLElement | null, tick = (id: string, k: number) => { const t = performance.now(); if (t - this.uiT < 70 || !e.running) return; this.uiT = t; this.foley.one(id, k); }; let last: HTMLElement | null = null;
    add(d, 'pointerover', (ev) => { const b = btn(ev); if (b && b !== last && !(b as HTMLButtonElement).disabled) tick('ui_move', 0.28); last = b; }, { passive: true }); add(d, 'focusin', (ev) => { const b = btn(ev); if (b && b !== last) tick('ui_move', 0.28); if (b) last = b; }); add(d, 'click', (ev) => { const b = btn(ev); if (b && !(b as HTMLButtonElement).disabled) { this.uiT = 0; tick('ui_select', 0.42); } }); add(d, 'keydown', (ev) => { if (ev.code === 'Escape' && this.g.get('ui')?.menuOpen) tick('ui_back', 0.35); });
  }

  update(dt: number) {
    const g = this.g, e = this.engine, rx = g.get('receiver'), sc = this.score, A = this.action, lv = rx?.tone ? 0 : (rx?.level ?? 0); this.heart.lock(g.time, dt, lv > 0.02); if (!e.running) return; e.tick(); const real = Math.min(0.25, Math.max(0, e.now - this.lastT)); this.lastT = e.now;
    sc.fight = A.heat; this.scoreT += real; if (this.scoreT >= 0.1) { sc.update(this.scoreT); this.scoreT = 0; } const h = sc.heart; this.heart.solo = h?.[0] ?? 0; this.heart.soloVoices = h?.[1] ?? 1; this.heart.mute = sc.silent; this.foley.choir = sc.choir; const busy = !g.paused; this.heart.update(busy ? lv * sc.beat : 0, rx?.voices ?? 1, g.world.ref.id); this.foley.charging = A.charging; this.foley.hiss = rx?.tone ? A.hiss : -1; this.foley.update(busy ? dt : 0, sc.amb); A.frame(busy ? dt : 0); this.actT += busy ? dt : 0; if (this.actT >= 0.05) { A.update(this.actT, sc.amb); this.actT = 0; }
    // Mutterleib: läuft auf demselben Taktraster wie alles andere
    if (sc.womb !== this.womb) { this.womb = sc.womb; e.loop('womb_loop').set({ gain: this.womb, lowpass: 20000 }); }
    if (g.mode === 'flight') this.need('ship'); const rec = !!g.get('story')?.recovering; if (this.wasRecovering && !rec) sc.release(); this.wasRecovering = rec;
  }
  dispose() { for (const f of this.off) f(); this.off.length = 0; this.engine.dispose(); }
}
