import './fonts.css'; import './style.css';
import { Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game'; import { Input } from '../core/input';
import { storeSettings } from '../core/settings';
import { L } from '../core/i18n'; import { C, h, rem, show, txt } from './dom'; import { loadLayout } from './keys'; import { date, day } from './fmt';
import { Hud } from './hud'; import { Markers, MarkerDef } from './markers'; import { Shell } from './shell';
import { Menus } from './menus'; import { MapScreen } from './map'; import { openLogbook } from './logbook'; import { PhotoMode } from './photo'; import { runCredits, endScreen, EndStats } from './credits'; import { crewEnd } from '../crew/ui/end';
/** Vollbild über dem Spiel. Der oberste Eintrag bekommt alle Tasten. */
export interface Screen { el: HTMLElement; /** Spiel anhalten (Standard: ja) */ pause?: boolean; /** Anzeigen bleiben sichtbar */ keepHud?: boolean; focus?: HTMLElement | null; /** true = verarbeitet */ key?(e: KeyboardEvent): boolean | void; /** Esc/B: false = nicht schließbar */ back?(): boolean | void; tick?(dt: number, now: number): void; closed?(): void }
type Who = 'falk' | 'lot' | 'johanna';
/** Hinweis nennt die Taste; wer gerade am Gamepad spielt, sieht dessen Knopf */ const PADKEY: Record<string, string> = { LEER: 'RT', F: 'A', R: 'X' };
const WHO: Record<Who, string> = { falk: 'Ines Falk, Darmstadt', lot: L('LOT, Bordrechner', "LOT, ship's computer"), johanna: L('Johanna Arndt, Aufzeichnung', 'Johanna Arndt, recording') };
interface Prompt { el: HTMLElement; cap: HTMLElement; bar: HTMLElement; tx: HTMLElement; key: string }

export class UI implements GameSystem {
  name = 'ui'; readonly root: HTMLElement; readonly film: HTMLElement; private top: HTMLElement; readonly hudEl: HTMLElement; readonly hudView: Hud; readonly markers: Markers; readonly menus: Menus; private stack: Screen[] = []; private pausedBefore = false; private last = performance.now(); /** Uhr der Oberfläche in Sekunden */ clock = 0;
  private subEl: HTMLElement; private subWho: HTMLElement; private subSay: HTMLElement; private subKey: HTMLElement; private subMore: HTMLElement; private pages: { t: string; until: number }[] = []; private goalEl: HTMLElement; private goalT: HTMLElement; private goalH: HTMLElement; private notes: HTMLElement; private noteList: { el: HTMLElement; t: number; key: string }[] = []; private promptBox: HTMLElement; /** Hinweise, die auch in einer Filmszene stehen bleiben: dort ist die übrige Anzeige weg */ private filmBox: HTMLElement; private prompts = new Map<string, Prompt>();
  private card: HTMLElement; private cardPl: HTMLElement; private cardDy: HTMLElement; private bars: HTMLElement; private hudOn = true; private cardT = 0; private cardRes: (() => void) | null = null; private fader: { from: number; to: number; t: number; d: number; res: () => void } | null = null; private boxed = false; private padPrev = 0; private audioOn = false; private started = false;
  constructor(readonly g: Game) {
    this.root = document.getElementById('ui') ?? document.body.appendChild(h('div', { id: 'ui' }));
    this.hudEl = h('div', { class: 'hud off' }); this.film = h('div', { class: 'film' }); this.top = h('div', { class: 'toplayer' }); this.markers = new Markers(this); this.hudView = new Hud(this);
    this.goalEl = h('div', { class: 'goal part' }, (this.goalT = h('b')), (this.goalH = h('span'))); this.notes = h('div', { class: 'notes', role: 'status' }); this.promptBox = h('div', { class: 'prompts' }); this.filmBox = h('div', { class: 'prompts' });
    this.hudEl.prepend(this.markers.el); this.hudEl.append(this.goalEl, this.promptBox);
    this.bars = h('div', { class: 'bars' }, h('i'), h('i')); this.card = h('div', { class: 'card' }, (this.cardDy = h('div', { class: 'dy' })), (this.cardPl = h('div', { class: 'pl' }))); this.subEl = h('div', { class: 'subs part', 'aria-live': 'polite' }, h('div', { class: 'in' }, (this.subWho = h('span', { class: 'who' })), (this.subSay = h('span', { class: 'say' })), h('span', { class: 'sk' }, (this.subKey = h('span', { class: 'kc' }, 'Enter')), (this.subMore = h('span', null, L('\u00a0weiter   ·   halten: Gespräch überspringen', '\u00a0next   ·   hold: skip conversation'))))));
    this.film.append(this.bars, this.card, this.filmBox, this.notes, this.subEl); this.root.append(this.hudEl, this.film, this.top); this.menus = new Menus(this);
    window.addEventListener('keydown', (e) => this.onKey(e as KeyboardEvent), true); const first = (e: Event) => { if (!((e.target as Element | null)?.closest?.('.lang') || (this.menus.booting && /^(Tab|Arrow)/.test((e as KeyboardEvent).code ?? '')))) this.unlockAudio(); }; /* Sprachwahl startet keinen Ton */ addEventListener('pointerdown', first, true); addEventListener('keydown', first, true);
    g.canvas.addEventListener('click', () => { if (this.playing && !this.menuOpen) g.input.lock(); });
    document.addEventListener('pointerlockchange', () => { if (!document.pointerLockElement && this.playing && !this.menuOpen && !this.photoOn && !this.g.crew /* die anderen fliegen weiter: nur um einen Klick bitten */) this.openPause(); });
    document.addEventListener('visibilitychange', () => { if (document.hidden && this.playing && !this.menuOpen && this.g.input.locked && !this.g.crew) this.openPause(); });
    g.canvas.addEventListener('webglcontextlost', () => this.lost());
    void loadLayout(); this.applySettings(false); this.measure(); document.fonts?.ready.then(() => this.measure()); addEventListener('resize', () => { this.measure(); this.stack.forEach((s) => (s.el as any).onresizeUi?.()); });
  }
  private photoOn = false;
  /** Grafikkarte weg (Treiber, Ruhezustand): sichern und zum Neuladen auffordern, Gelände und Karten lassen sich nicht im Lauf wiederherstellen */
  private lost() {
    if (this.menus.booting) { this.menus.fail(new Error(L('Die Grafikkarte hat die Verbindung verloren.', 'The graphics card lost its connection.'))); return; } try { this.g.get('story')?.autosave?.(); } catch { /* dann gilt der letzte Stand */ } this.popAll(); const b = h('button', { class: 'btn go', onclick: () => location.reload() }, L('Neu laden', 'Reload'));
    this.push({ el: h('div', { class: 'screen choose', role: 'alertdialog', 'aria-label': L('Bild verloren', 'Picture lost'), tabindex: -1 }, h('div', { class: 'q' }, h('h2', null, L('Die Grafikkarte hat die Verbindung verloren', 'The graphics card lost its connection')), h('p', { style: 'margin:1rem 0' }, L('Das passiert nach dem Ruhezustand oder einem Neustart des Treibers. Nach dem Neuladen geht es über „Fortsetzen“ an der laufenden Etappe weiter.', 'This happens after sleep mode or a driver restart. After reloading, “Continue” takes you back to the current stage.')), h('div', { class: 'btns' }, b))), focus: b, back: () => false });
  }
  init() {
    const e = this.g.events; e.on('story', (p) => { if (p?.step === 'free' && this.rolled) { this.rolled = false; this.endAt = this.clock + 4; } });
    const back = new Vector3(), home: MarkerDef = { pos: () => (this.g.mode === 'eva' && this.g.ship.landed && !this.markers.has('ship') ? back.copy(this.g.get('eva')?.hatchPos?.() ?? this.g.ship.pos) : null), label: 'Kormoran', kind: 'ship', minDist: 18 }; // Rückweg zu Fuß
    e.on('mode', (m) => { this.marker('ui:heim', m?.to === 'eva' ? home : null); this.hudView.reset(); if (!this.playing) this.setPrompt('interact', null); });
    e.on('autoland', (on) => { if (on) this.notify(L('Landeautomatik übernimmt', 'Autoland taking over')); else setTimeout(() => { if (!this.g.ship.landed && this.g.mode === 'flight') this.notify(L('Landeautomatik aus', 'Autoland off')); }, 400); }); // nach dem Aufsetzen kein Hinweis nötig
    e.on('decouple', (on) => this.notify(on ? L('Antriebsregelung gelöst. Das Schiff treibt.', 'Drive control decoupled. The ship is drifting.') : L('Antriebsregelung aktiv', 'Drive control active')));
  }
  /** Spielmodus, in dem der Spieler steuert */ get playing() { const m = this.g.mode; return m === 'flight' || m === 'cruise' || m === 'eva' || m === 'dive' || m === 'cinematic'; }
  get menuOpen() { return this.stack.length > 0 || this.menus.booting; }

  // ---------- Vollbilder ----------
  push(s: Screen) {
    const g = this.g, i = g.input; if (!this.stack.length) { this.padPrev = -1; /* noch gehaltene Knöpfe zählen im Menü nicht */ this.pausedBefore = g.paused; if (g.crew?.pilot && g.mode === 'flight') this.halt(); i.enabled = false; i.down.clear(); i.mouseButtons = 0; } this.stack.push(s); i.unlock(); this.syncPause(); this.top.append(s.el); void s.el.offsetWidth; s.el.classList.add('on'); (s.focus ?? s.el).focus?.({ preventScroll: true });
  }
  pop(s?: Screen, relock = true) {
    const x = s ?? this.stack.at(-1); if (!x) return; const k = this.stack.indexOf(x); if (k < 0) return; this.stack.splice(k, 1); x.el.classList.remove('on'); x.el.style.pointerEvents = 'none'; setTimeout(() => x.el.remove(), 300); x.closed?.(); this.syncPause(); const t = this.stack.at(-1);
    if (t) (t.focus ?? t.el).focus?.({ preventScroll: true }); else { this.g.input.enabled = true; this.g.canvas.focus({ preventScroll: true }); if (relock && this.playing) this.g.input.lock(); }
  }
  /** Mannschaft: Wer fliegt und das Menü öffnet, lässt das Schiff bremsen; Landeautomatik und Zielautomatik machen weiter */
  private halt() { const g = this.g, f = g.get('flight') as any; if (!f || f.auto || g.get('guide')?.auto) return; f.setSpeed = 0; if (g.ship.decoupled) { g.ship.decoupled = false; g.events.emit('decouple', false); } }
  popAll() { while (this.stack.length) this.pop(undefined, false); }
  private syncPause() { const p = this.g.crew ? false /* die anderen fliegen weiter */ : this.stack.length ? this.stack.some((s) => s.pause !== false) : this.pausedBefore; if (p !== this.g.paused) { this.g.paused = p; this.g.events.emit('paused', p); } }
  private onKey(e: KeyboardEvent) {
    if (this.menus.booting) { e.stopPropagation(); if (!e.ctrlKey && !e.metaKey) this.menus.bootKey(e); return; } const t = this.stack.at(-1);
    if (!t) return; e.stopPropagation(); if (e.ctrlKey || e.metaKey) return; if (t.key?.(e)) { e.preventDefault(); return; } if (e.code === 'Escape') { e.preventDefault(); if (e.repeat) return; if (t.back?.() === undefined) this.pop(t); } else if (e.code === 'F1') e.preventDefault();
  }
  /** Fokus unter den Knöpfen eines Bereichs bewegen */
  move(box: Element, d: number, sel = 'button:not([disabled])') { const a = [...box.querySelectorAll<HTMLElement>(sel)].filter((x) => x.offsetParent); if (!a.length) return; const i = a.indexOf(document.activeElement as HTMLElement); a[i < 0 ? 0 : (i + d + a.length) % a.length].focus(); }
  private unlockAudio() { if (this.audioOn) return; try { this.g.get('sound')?.unlock?.(); this.audioOn = !!this.g.get('sound'); } catch (e) { console.warn('Ton', e); } }

  // ---------- Vertrag ----------
  /** Untertitel steht gerade (Hinweise rücken dann nach oben) */ get talking() { return this.pages.length > 0; }
  subtitle(who: Who, text: string, seconds: number) {
    this.pages.length = 0; if (!text || !this.g.settings.subtitles) return; const wd = this.subEl.clientWidth || 600, a = split(text, Math.min(104, Math.max(44, Math.floor((wd / (rem() * 1.32 * 0.5)) * 2 * 0.9)))), n = a.reduce((s, x) => s + x.length + 12, 0); let t = this.clock; for (const x of a) { t += (seconds * (x.length + 12)) / n; this.pages.push({ t: x, until: t }); }
    this.pages.at(-1)!.until += 0.25; txt(this.subWho, WHO[who] ?? who); txt(this.subKey, performance.now() - this.g.input.padUsed < 8000 ? 'B' : 'Enter'); this.subEl.className = 'subs part w-' + who; (this.subEl as any)._s = undefined;
  }
  objective(text: string | null, hint?: string) { const f = text && (this.goalT as any)._t !== text; if (text) { txt(this.goalT, text); this.goalH.replaceChildren(...rich(hint ?? '')); } show(this.goalEl, !!text); if (f) { this.goalEl.classList.remove('fresh'); void this.goalEl.offsetWidth; this.goalEl.classList.add('fresh'); } }
  prompt(id: string, text: string | null, opts?: { key?: string; progress?: number; hot?: boolean; film?: boolean }) { this.setPrompt(id, text, opts); }
  private setPrompt(id: string, text: string | null, o: { key?: string; progress?: number; /** jetzt sofort: orange */ hot?: boolean; /** gehört zur Filmszene und bleibt darin sichtbar */ film?: boolean } = {}) {
    let p = this.prompts.get(id); if (text == null) { if (p) { p.el.remove(); this.prompts.delete(id); } return; } let key = o.key ?? ''; if (!key) { const m = /^(\S{1,12}) {2,}(.+)$/.exec(text); if (m) { key = m[1]; text = m[2]; } } if (this.g.input.onPad) key = PADKEY[key] ?? key;
    if (!p) { const cap = h('span'), bar = h('i'), tx = h('span'); p = { el: h('div', { class: 'prompt' }, h('span', { class: 'cap' }, cap, bar), tx), cap, bar, tx, key: '\0' }; this.prompts.set(id, p); } const box = o.film && !this.hudOn ? this.filmBox : this.promptBox; if (p.el.parentElement !== box) box.append(p.el);
    if (p.key !== key) { p.key = key; txt(p.cap, key === 'LEER' ? L('Leertaste', 'Space') : key); p.cap.parentElement!.style.minWidth = key ? '' : '7rem'; p.cap.parentElement!.style.height = key ? '' : '.375rem'; } p.el.classList.toggle('hot', !!o.hot); p.el.classList.toggle('bare', !key && o.progress === undefined); txt(p.tx, text); p.bar.style.setProperty('--p', String(o.progress ?? 0));
  }
  /** Mannschaft: Weiter geht es, wenn mehr als die Hälfte will; votes = „1 von 2“ */ skipNote(votes: string | null) { txt(this.subMore, L('\u00a0weiter', '\u00a0next') + (votes ? `   ·   ${votes}` : '')); }
  /** Unterkante des Auftrags in Pixeln */ goalBottom() { const e = this.goalEl; return e.classList.contains('on') ? e.offsetTop + e.offsetHeight : e.offsetTop - 10; } readonly rich = rich;
  marker(id: string, m: MarkerDef | null) { this.markers.set(id, m); }
  notify(text: string, kind: 'info' | 'warn' | 'log' = 'info') {
    if (kind === 'log') text = text.replace(/^(Logbuch|Logbook): /, ''); const old = this.noteList.find((n) => n.key === text); if (old) { old.t = this.clock + 5; return; } const el = h('div', { class: 'note n-' + kind }, kind === 'log' ? h('small', null, L('Im Logbuch', 'In the logbook')) : null, h('span', null, rich(text))); this.notes.append(el); this.noteList.push({ el, t: this.clock + Math.max(5, text.length / 13), key: text }); if (this.noteList.length > (this.g.crew ? 3 : 4)) this.noteList.shift()!.el.remove();
  }
  title(big: string, small = '', seconds = 5): Promise<void> { this.cardRes?.(); const jd = this.g.world.jd; if (small && !/\d{4}|\b(Tag|Day)\b/.test(small)) small += L(` · Tag ${day(jd)}, ${date(jd)}`, ` · Day ${day(jd)}, ${date(jd)}`); txt(this.cardPl, big); txt(this.cardDy, small); this.cardDy.style.display = small ? '' : 'none'; const c = this.g.crew && big.length > 16 ? 'card satz' : 'card'; this.card.className = c; void this.card.offsetWidth; this.card.className = c + ' on'; this.cardT = this.clock + seconds; return new Promise((r) => (this.cardRes = r)); }
  choice(q: string, options: { id: string; label: string; detail?: string }[]): Promise<string> {
    return new Promise((res) => {
      const pick = (id: string) => { this.pop(scr); this.g.events.emit('choice', { id }); res(id); }; const op = h('div', { class: 'op' }, options.map((o) => h('button', { 'data-choice': o.id, onclick: () => pick(o.id) }, h('b', null, o.label), o.detail ? h('span', null, o.detail) : null)));
      const el = h('div', { class: 'screen choose', role: 'dialog', 'aria-label': q, tabindex: -1 }, h('div', { class: 'q' }, h('h2', null, q), op));
      const scr: Screen = { el, pause: false, back: () => false, key: (e) => { if (e.code === 'ArrowRight' || e.code === 'ArrowDown') { this.move(op, 1); return true; } if (e.code === 'ArrowLeft' || e.code === 'ArrowUp') { this.move(op, -1); return true; } const n = /^(?:Digit|Numpad)([1-9])$/.exec(e.code); if (n && options[+n[1] - 1]) { pick(options[+n[1] - 1].id); return true; } } }; this.push(scr);
    });
  }
  fade(to: 0 | 1, seconds: number, color = '#000'): Promise<void> { const p = this.g.pipeline; this.fader?.res(); if (to === 0 || p.fade < 0.01) p.fadeColor.set(color).convertLinearToSRGB() /* gemischt wird nach dem Tonemapping */; if (seconds <= 0) { p.fade = to; this.fader = null; return Promise.resolve(); } return new Promise((res) => (this.fader = { from: p.fade, to, t: 0, d: seconds, res })); }
  letterbox(on: boolean) { this.boxed = on; show(this.bars, on); this.root.classList.toggle('boxed', on); }
  hud(visible: boolean) { this.hudOn = visible; }
  /** Abspann; danach erscheint das Schlussbild, sobald die Geschichte auf „free“ steht */
  credits(): Promise<void> { this.rolled = true; return runCredits(this); } private rolled = false; private endAt = 0;
  endScreen(s: EndStats = {}): Promise<'free' | 'menu'> { return this.g.crew ? crewEnd(this, this.g.crew) : endScreen(this, s); }
  openMap() { if (!this.menuOpen) new MapScreen(this); }
  openLog(id?: string) { openLogbook(this, id); }
  openPause() { if (!this.menuOpen) this.menus.pause(); }
  openPhoto() { if (this.menuOpen || this.photoOn || this.g.mode === 'cruise') return; this.photoOn = true; new PhotoMode(this, () => (this.photoOn = false)); }

  // ---------- Ablauf ----------
  /** Startbild → Hauptmenü. Aus main.ts nach g.init() */
  begin() { this.started = true; const a = this.g.systems, i = a.indexOf(this); if (i >= 0 && i < a.length - 1) { a.splice(i, 1); a.push(this); } const p = this.menus.main(); void p.then(() => this.menus.arrive()); return p; }
  applySettings(store = true) { const g = this.g, s = g.settings; g.input.sensitivity = s.sensitivity; g.input.invertY = s.invertY; if (store) { storeSettings(s); g.resize(); g.events.emit('settings', s); const so = g.get('sound'); (so?.applySettings ?? so?.engine?.applySettings)?.call(so?.applySettings ? so : so?.engine, s); } }
  /** Lage der Lotleine: Mitte des T-Stamms im Titel */
  measure() {
    this.hudView.unit = rem() / 16;
    const m = h('div', { class: 'mark', style: 'visibility:hidden;right:auto;left:0' }), a = h('span', null, 'ECHOLO'), b = h('span', null, 'T'); m.append(a, b); this.root.append(m); const w = a.getBoundingClientRect().width, t = b.getBoundingClientRect().width, ls = parseFloat(getComputedStyle(m).letterSpacing) || 0, edge = Math.max(rem() * 2.4, innerWidth * 0.055); m.remove();
    this.markW = { stem: w + (t - ls) / 2, over: t - (t - ls) / 2 }; document.documentElement.style.setProperty('--lot-x', Math.round(edge + this.markW.stem) + 'px'); document.documentElement.style.setProperty('--mark-over', this.markW.over + 'px');
  }
  markW = { stem: 400, over: 20 }; private freeT = 0; private freeOn = false; /** Tests ohne Mauszeigersperre */ private readonly quiet = new URLSearchParams(location.search).has('manual');

  update(dt: number) {
    const now = performance.now(), real = Math.min(0.1, (now - this.last) / 1000); this.last = now; const st = dt > 0 ? dt : real; this.clock += st; const g = this.g, i = g.input;
    if (this.fader) { const f = this.fader; f.t += st / f.d; const k = Math.min(1, f.t), e = k * k * (3 - 2 * k); g.pipeline.fade = f.from + (f.to - f.from) * e; if (k >= 1) { this.fader = null; f.res(); } }
    if (this.endAt && this.clock > this.endAt && !this.menuOpen) { this.endAt = 0; const st = g.get('story'), b = st?.flags?.branch; void this.endScreen({ answered: b ? b === 'answer' : undefined }).then((x) => { if (x === 'menu') { if (g.crew) { this.menus.boarding.forget(); g.crew.leave(); } else if (st?.quitToMenu) st.quitToMenu(); else location.reload(); } }); }
    if (this.menuOpen) this.pad(); else if (this.playing) {
      if (i.pressed('pause')) this.openPause(); else if (i.pressed('map') && g.mode !== 'dive' && !g.get('story')?.choosing) this.openMap(); else if (i.pressed('log')) this.openLog(); else if (i.pressed('photo')) this.openPhoto(); else if (i.pressed('help')) { this.menus.pause('controls'); }
    }
    { const need = this.playing && !this.menuOpen && !this.photoOn && !i.locked && i.enabled && !g.get('story')?.debug?.bot && now - i.padUsed > 4000; this.freeT = need ? this.freeT + real : 0; const on = this.freeT > (g.crew ? 0.25 : 1.6) && document.hasFocus() && !this.quiet; if (on !== this.freeOn) { this.freeOn = on; if (g.crew) this.setPrompt('ui:maus', on ? L('Klicken zum Weiterspielen   ·   Esc: Menü', 'Click to continue   ·   Esc: menu') : null); else this.setPrompt('ui:maus', on ? L('Maus übernehmen', 'Capture mouse') : null, { key: L('Klick ins Bild', 'Click the view') }); } }
    this.menus.update(st, now); const t = this.stack.at(-1); t?.tick?.(st, now);
  }
  late(dt: number) {
    const g = this.g, c = this.clock, vis = this.playing && this.hudOn && !this.photoOn && g.mode !== 'cinematic' && this.stack.every((s) => s.keepHud) && !this.menus.booting; show(this.hudEl, !vis, 'off'); const op = vis ? Math.min(1, g.pipeline.fade * 1.4) : 1; if ((this.hudEl as any)._o !== op) { (this.hudEl as any)._o = op; this.hudEl.style.opacity = op < 1 ? String(op) : ''; }
    if (vis) { this.markers.update(); this.hudView.update(dt); }
    while (this.pages.length && c > this.pages[0].until) this.pages.shift(); const pg = this.pages[0]; if (pg) txt(this.subSay, pg.t); show(this.subEl, !!pg && !this.photoOn && !this.stack.some((s) => s.pause !== false));
    if (this.cardRes && c > this.cardT) { const r = this.cardRes; this.cardRes = null; this.card.classList.add('out'); r(); } const fv = this.photoOn || this.stack.some((s) => s.pause !== false) ? 'hidden' : ''; if (this.film.style.visibility !== fv) this.film.style.visibility = fv;
    for (let k = this.noteList.length - 1; k >= 0; k--) { const n = this.noteList[k]; if (c > n.t) n.el.classList.add('out'); if (c > n.t + 0.6) { n.el.remove(); this.noteList.splice(k, 1); } }
  }
  /** Menübedienung mit Gamepad: Steuerkreuz/Stick, A, B */
  pad() {
    const p = Input.activePad(); if (!p) return; const b = (n: number) => p.buttons[n]?.pressed, y = p.axes[1], x = p.axes[0]; const m = (b(12) || y < -0.6 ? 1 : 0) | (b(13) || y > 0.6 ? 2 : 0) | (b(14) || x < -0.6 ? 4 : 0) | (b(15) || x > 0.6 ? 8 : 0) | (b(0) ? 16 : 0) | (b(1) || b(9) ? 32 : 0); let d = m & ~this.padPrev; this.padPrev = m;
    const now = performance.now(), ae = document.activeElement as HTMLElement | null, rng = ae instanceof HTMLInputElement && ae.type === 'range' ? ae : null; if (d & 12) this.padT = now + 420; else if (rng && m & 12 && now > this.padT) { d |= m & 12; this.padT = now + 70; } if (!d) return;
    const send = (code: string) => (document.activeElement ?? document.body).dispatchEvent(new KeyboardEvent('keydown', { code, key: code, bubbles: true, cancelable: true })); if (d & 1) send('ArrowUp'); if (d & 2) send('ArrowDown');
    if (rng && d & 12) { if (d & 4) rng.stepDown(); else rng.stepUp(); rng.dispatchEvent(new Event('input', { bubbles: true })); } else { if (d & 4) send('ArrowLeft'); if (d & 8) send('ArrowRight'); }
    if (d & 16) { if (ae?.tagName === 'BUTTON' && (!this.menus.booting || ae.closest('.boot'))) ae.click(); else send('Enter'); } if (d & 32) send('Escape');
  } private padT = 0;
}
/** Untertitel in Seiten zu höchstens zwei Zeilen teilen, bevorzugt an Satzenden */
function split(t: string, max = 96): string[] {
  t = t.trim(); if (t.length <= max) return [t]; const out: string[] = []; let cur = ''; const parts = t.match(/[^.!?…]+[.!?…]+["“”»]?\s*|[^.!?…]+$/g) ?? [t];
  const add = (s: string) => { if ((cur + s).trim().length <= max) cur += s; else { if (cur.trim()) out.push(cur.trim()); cur = s; } };
  for (const p of parts) { if (p.trim().length <= max) { add(p); continue; } // langer Satz: an Kommas, sonst an Wörtern, gleichmäßig
    const n = Math.ceil(p.trim().length / max), aim = p.trim().length / n; let rest = p.trim(); while (rest.length > max) { let k = -1; for (let i = 0; i < Math.min(max, rest.length); i++) if (/[,:;]/.test(rest[i]) && rest[i + 1] === ' ' && i > aim * 0.55) k = i + 1; if (k < 0) k = rest.lastIndexOf(' ', Math.min(max, aim + 10)); add(rest.slice(0, k) + ' '); rest = rest.slice(k).trim(); } add(rest + ' '); }
  if (cur.trim()) out.push(cur.trim()); return out;
}
/** „F  Öffnen" oder „… dann T  Reiseflug": Großbuchstabe(n) plus zwei Leerzeichen wird zur Taste */
export function rich(t: string): Node[] { const out: Node[] = []; let i = 0; for (const m of t.matchAll(/(^|\s)([A-ZÄÖÜ0-9]{1,6}) {2}(?=\S)/g)) { const k = m.index! + m[1].length; if (k > i) out.push(document.createTextNode(t.slice(i, k))); const w = m.index! + m[0].length, word = /^\S+/.exec(t.slice(w))![0]; /* Taste und erstes Wort bleiben in einer Zeile */ out.push(h('span', { class: 'kw' }, h('span', { class: 'kc' }, m[2] === 'LEER' ? L('Leertaste', 'Space') : m[2] === 'SHIFT' ? L('Umschalt', 'Shift') : m[2]), '\u00a0' + word)); i = w + word.length; } out.push(document.createTextNode(t.slice(i))); return out; }
export type { Vector3 }; void C; void Shell;
