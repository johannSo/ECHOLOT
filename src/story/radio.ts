import type { Game } from '../core/game';
import LINES, { CREW_LINES, LINE_IDS, type CrewLine, type Line } from './lines'; import { EN, L } from '../core/i18n'; import DUR from './durations.json'; import type { Crew } from '../crew/types';
/** Funk und Bordstimme: Warteschlange mit Vorrang für die Handlung, Untertitel, Stimme, Überspringen. */
export type { Line };
export const LINE: Record<string, Line> = Object.fromEntries(LINES.map((l) => [l.id, l]));
/** nur im gemeinsamen Spiel */ const CREW_LINE: Record<string, CrewLine> = Object.fromEntries(CREW_LINES.map((l) => [l.id, l]));
/** Mannschaft: was nur der Pilot oder nur der eigene Helm hört; alles andere entscheidet der Host (docs/CREW.md 3.8) */
const PILOT = new Set(['bark_fast', 'bark_slope', 'bark_gear', 'bark_gas', 'bark_venus', 'bark_sun', 'bark_earth', 'bark_fuel']), HELM = new Set(['bark_scan', 'bark_scan2', 'bark_scan_life', 'bark_far', 'bark_o2', 'bark_hatch', 'bark_eva', 'bark_jump', 'bark_photo', 'bark_struck', 'bark_jam', 'bark_c_down']);
/** Hier gehört der Augenblick nach dem letzten Wort zur Handlung (gemeinsame Zündung): kein Nachklang, kein Warten auf die andere Sprache */ const SHARP = new Set(['m0_c3']);
/** beim ersten Hören nicht zu überspringen */ const FIRM = new Set(['m5_12', 'm5_13', 'm5_14', 'm5_15', 'm5_16', 'm5_17', 'm9_06']);
/** id = Basiskennung (Alleinspiel: die der Zeile); own = nur für mich, ohne den Host; firm = nicht zu überspringen; due = so lange schon fällig (s) */
interface Item { line: Line; id: string; bark: boolean; wait: number; ttl: number; done?: () => void; own?: boolean; firm?: boolean; due?: number; /** persönlich: Klick davor steht noch aus */ click?: boolean }
/** zwei Zeilen erzählt die Mannschaft erst nach der mit der höheren Nummer: Steht der Host dort, kommen sie noch */ const AFTER: Record<string, string> = { m2_06: 'm2_07', m3_06: 'm3_07' };
export class Radio {
  private q: Item[] = []; private cur: Item | null = null; private left = 0; private gap = 0; private lastWho = ''; private lastFalk = -1e9; private cool = new Map<string, number>(); private token = 0;
  private held = 0; /** Überspringen-Taste wird gehalten: ganze Gespräche samt ihren Pausen laufen durch */ get hurry() { return this.held > 0.45; }
  /** bereits gehört (für das Funkprotokoll) */ readonly heard = new Set<string>();
  constructor(private g: Game) { }
  /** Es spricht jemand oder gleich spricht jemand (Handlung) */ get busy() { return !!this.cur || this.q.some((i) => !i.bark); } get current(): Line | null { return this.cur?.line ?? null; }
  /** Zeilen der Mannschaft kennt nur das gemeinsame Spiel; allein gelten sie als fehlend */ private line(id: string): Line | undefined { return LINE[id] ?? (this.g.crew ? CREW_LINE[id] : undefined); }
  /** Fassung dieser Zeile für mich: die Ersatzzeile der Mannschaft, deren to/not passt, sonst sie selbst */ pick(id: string): Line | null { const C = this.g.crew, me = C?.my.who; return (C && CREW_LINES.find((l) => l.for === id && (!l.to || l.to === me) && l.not !== me)) || (this.line(id) ?? null); }
  /** längste Aufnahme dieser Zeile unter beiden Sprachen und allen Fassungen, s (durations.json) */ length(id: string): number { const d = DUR as unknown as Record<string, [number, number]>; let m = Math.max(0, ...(d[id] ?? [])); if (this.g.crew) for (const l of CREW_LINES) if (l.for === id) m = Math.max(m, ...(d[l.id] ?? [])); return m; }
  /** Handlungszeilen; Promise nach der letzten */
  say(ids: string | string[]): Promise<void> { const a = Array.isArray(ids) ? ids : [ids]; if (!a.length) return Promise.resolve(); if (this.g.crew) return this.tell(a, false); this.g.get('sound')?.engine?.preloadVoice?.(a); return new Promise((res) => { a.forEach((id, i) => { const line = this.line(id); if (!line) { console.error('Zeile fehlt', id); if (i === a.length - 1) res(); return; } this.q.push({ line, id, bark: false, wait: 0, ttl: 1e9, done: i === a.length - 1 ? res : undefined }); }); }); }
  /** Beiläufiges: nur wenn sonst Ruhe ist; verfällt nach wenigen Sekunden */
  bark(id: string, cooldown = 60, ttl = 5, wait = 0.6): boolean { const C = this.g.crew, own = !!C && (PILOT.has(id) || HELM.has(id)); if (C && (own ? PILOT.has(id) && !C.pilot : !C.host)) return false; const t = this.g.time, line = C ? this.pick(id) : this.line(id); if (!line || this.g.get('story')?.cine || t < (this.cool.get(id) ?? -1) || this.busy || this.q.length) return false; this.cool.set(id, t + cooldown); this.q.push({ line, id, bark: true, wait: own && !C!.host ? wait + 0.8 /* erst hören, ob der Host gerade eine Zeile für alle beginnt */ : wait, ttl: own && !C!.host ? ttl + 0.8 : ttl, own }); return true; }
  update(dt: number) {
    const g = this.g; if (dt <= 0) return; if (g.crew) { this.team(dt, g.crew); return; } const may = !g.get('ui')?.menuOpen && !g.get('story')?.choosing; this.held = may && g.input.held('skip') > 0.3 ? this.held + dt : 0; if (this.cur) { this.left -= dt; if (this.hurry || (may && g.input.pressed('skip'))) { g.get('sound')?.engine?.stopVoice?.(); this.token++; g.get('ui')?.subtitle?.('lot', '', 0); this.left = Math.min(this.left, 0); this.gap = -0.3; } if (this.left <= 0) this.finish(); return; }
    this.gap = Math.max(0, this.gap - dt); for (let i = this.q.length - 1; i >= 0; i--) { const b = this.q[i]; if (!b.bark) continue; b.wait -= dt; b.ttl -= dt; if (b.ttl <= 0 || g.get('story')?.cine || this.q.some((x) => !x.bark)) this.q.splice(i, 1); }
    if (this.hurry && this.q.length) { /* Gespräch überspringen: Zeilen gelten als gehört, ohne gesprochen zu werden */ const n = this.q.shift()!; if (!n.bark) { this.heard.add(n.id); g.events.emit('say', { id: n.id, who: n.line.who, duration: 0.1 }); } this.cur = n; this.finish(); this.gap = 0; return; }
    if (this.gap > 0 || !this.q.length) return; const n = this.q[0]; if (n.bark && n.wait > 0) return; this.q.shift(); this.begin(n);
  }
  private begin(it: Item) {
    const g = this.g, C = g.crew, ui = g.get('ui'), l = it.line, est = l.text.length / 14 + 1.1, tk = ++this.token; this.cur = it; this.left = est; this.lastWho = l.who; if (C) this.open(it, C); if (!it.bark) this.heard.add(it.id);
    if (l.who === 'falk') { const d = g.world.lightDelayToEarth(g.view.pos); if (d > 45 && g.time - this.lastFalk > 40) ui?.notify?.(L(`Funkspruch aus Darmstadt · Laufzeit ${delay(d)}`, `Radio message from Darmstadt · delay ${delay(d)}`), 'info'); this.lastFalk = g.time + est; }
    if (C) { this.voice(it, C, tk); return; }
    let r: any = 0; try { r = g.get('sound')?.engine?.voice?.(l.id); } catch (e) { console.warn('Stimme', l.id, e); }
    const set = (d: any) => { d = typeof d === 'number' ? d : d?.duration; if (d > 0.3 && this.token === tk && this.cur === it) { this.left = d + 0.35; ui?.subtitle?.(l.who, l.text, d + 0.35); } }; if (typeof r === 'number') { if (r > 0.3) { this.left = r + 0.35; } } else if (r?.then) r.then(set, () => { }); ui?.subtitle?.(l.who, l.text, this.left); g.events.emit('say', { id: it.id, who: l.who, duration: this.left });
  }
  private finish() { const c = this.cur!; this.cur = null; if (this.voted) { this.voted = false; this.g.crew?.ui.vote(null); } const n = this.q[0]; this.gap = Math.max(0, this.gap < 0 ? 0.15 : n && n.line.who === c.line.who ? 0.35 : 0.75); this.g.events.emit('say:end', { id: c.id }); c.done?.(); }

  // ---------- Mannschaft: gemeinsamer Zeilenbeginn, eigene Fassung, Abstimmung (docs/CREW.md 3.8) ----------
  private seq = 0; /** letzte gesehene Nummer aus `l` */ private seen = -1; /** Nummer, zu der cur gehört; 0 = noch keine */ private mine = 0; private voted = false; private missed = new Set<string>();
  /** persönliche Zeilen: ohne den Host, Überspringen betrifft nur mich */ aside(ids: string[]): Promise<void> { return ids.length ? this.tell(ids, true) : Promise.resolve(); }
  /** Host sagt es allen, die gerade nichts hören (Unfall, jemand geht oder kommt) */ shout(id: string) { const line = this.pick(id); if (line && this.g.crew?.host) this.q.push({ line, id, bark: true, wait: 0.3, ttl: 20 }); }
  /** Aufnahmen vorher holen: In einer stillen Szene soll niemand auf seine Leitung warten */ ready(ids: string[]) { void this.g.get('sound')?.engine?.preloadVoice?.(ids.map((id) => this.file(this.pick(id)))); }
  private tell(ids: string[], own: boolean): Promise<void> {
    const C = this.g.crew!, a = ids.filter((id) => !(C.fast && this.past(id, own, C))); if (!a.length) return Promise.resolve(); this.g.get('sound')?.engine?.preloadVoice?.(a.map((id) => this.file(this.pick(id))));
    return new Promise((res) => { a.forEach((id, i) => { const line = this.pick(id), done = i === a.length - 1 ? res : undefined; if (!line) { console.error('Zeile fehlt', id); done?.(); return; } this.q.push({ line, id, bark: false, wait: 0, ttl: 1e9, own, done, click: own && i === 0 }); }); });
  }
  /** Nachholen: Hat der Host diese Zeile schon hinter sich? Bei der laufenden oder einer, die er noch vor sich hat, endet das Nachholen */
  private past(id: string, own: boolean, C: Crew): boolean {
    const l = C.feed('l'), now = !!l && !l.bark && l.id === id && C.now() - l.t0 < this.length(id); if (own) return true; if (!now) { const m = (x: string) => x.split('_')[0], a = LINE_IDS.indexOf(id), b = l && !l.bark ? LINE_IDS.indexOf(l.id) : -1; if (this.heard.has(id) || (b > a && AFTER[id] !== l!.id && LINE[id] && l && LINE[l.id] && m(id) === m(l.id))) { this.heard.add(id); this.missed.add(id); this.g.events.emit('say:end', { id }); return true; } }
    C.fast = false; return false;
  }
  /** Aufnahme dieser Zeile */ private file(l: Line | null): string { const e = (l as CrewLine | null)?.enVoice; return EN && e ? e : l?.id ?? ''; }
  private team(dt: number, C: Crew) {
    const g = this.g, l = C.feed('l'), now = C.now(), may = !g.get('ui')?.menuOpen && !g.get('story')?.choosing, press = may && g.input.pressed('skip'); let fresh = false; if (l && l.seq !== this.seen) { fresh = this.seen >= 0 || now - l.t0 < 3; this.seen = l.seq; }
    const c = this.cur; if (c) {
      this.left -= dt; if (!c.own && !C.host && l && l.id === c.id) this.mine = l.seq; if (c.own ? press : this.vote(c, press, C)) this.cut(); /* der Host ist längst weiter; was gleich zu Ende ist, darf ausreden */ else if (!C.host && !c.own && this.left > 1.3 && l && !l.bark && l.id !== c.id && now - l.t0 > 4 && this.q.some((i) => !i.own && !i.bark && i.id === l.id)) this.cut(); if (this.left <= 0) this.finish(); return;
    }
    this.gap = Math.max(0, this.gap - dt); for (let i = this.q.length - 1; i >= 0; i--) { const b = this.q[i]; if (!b.bark) continue; b.wait -= dt; b.ttl -= dt; if (b.ttl <= 0 || g.get('story')?.cine || this.q.some((x) => !x.bark)) this.q.splice(i, 1); }
    if (!C.host && l) {
      /* der Host nennt die Zeile: jetzt, auch wenn hier noch eine andere vorn steht */ const k = l.seq !== this.mine && !l.bark ? this.q.findIndex((i) => !i.own && !i.bark && i.id === l.id) : -1; if (k >= 0) { const n = this.q.splice(k, 1)[0]; this.mine = l.seq; this.begin(n); return; }
      if (fresh && (l.bark ? !C.quiet && !g.get('story')?.barks.hush && !g.get('story')?.cine /* wer hinterher ist, steckt vielleicht noch in der stillen Szene: keine Zurufe */ : this.missed.has(l.id)) && !this.q.length) { const line = this.pick(l.id); if (line) { this.mine = l.seq; this.begin({ line, id: l.id, bark: l.bark, wait: 0, ttl: 9 }); return; } }
    }
    if (this.gap > 0 || !this.q.length) return; const n = this.q[0]; if (n.bark && n.wait > 0) return;
    if (!C.host && n.own && n.bark && l && !l.bark && !this.heard.has(l.id) && now < l.t0 + this.length(l.id)) return; /* gerade beginnt eine Zeile für alle: Bemerkungen warten oder verfallen */
    if (!C.host && !n.own && !n.bark) { /* höchstens 1,5 s auf den Host warten; spricht er noch eine andere Zeile, so lange wie diese */ const talks = !!l && !l.bark && now < l.t0 + this.length(l.id) + 1; n.due = (n.due ?? 0) + (talks ? dt * 0.125 : dt); if (n.due < 1.5) return; this.mine = 0; }
    if (n.click) { /* ein leiser Klick: das ist nur für dich */ n.click = false; if (!C.lobby.sameRoom) { C.sound.crew('private'); this.gap = 0.35; return; } } this.q.shift(); this.begin(n);
  }
  /** Zeile beginnt: Der Host nennt sie allen */
  private open(it: Item, C: Crew) { this.voted = false; it.firm = FIRM.has(it.id) && !this.heard.has(it.id); if (C.host && !it.own) { this.seq = Math.max(this.seq, C.feed('l')?.seq ?? 0) + 1; this.mine = this.seq; C.put('l', { seq: this.seq, id: it.id, t0: C.now(), bark: it.bark }); } }
  /** Stimme und Untertitel; der Platz im Gespräch ist so lang wie die längste Aufnahme unter den Sprachen, höchstens 3 s länger als die eigene */
  private voice(it: Item, C: Crew, tk: number) {
    const g = this.g, ui = g.get('ui'), l = it.line, d = DUR as unknown as Record<string, [number, number]>, known = d[l.id]?.[EN ? 1 : 0] ?? this.left, sharp = SHARP.has(it.id), slot = (own: number) => (sharp ? own : (it.own || it.bark ? own : Math.max(own, Math.min(this.length(it.id), own + 3))) + 0.35); this.left = slot(known); ui?.subtitle?.(l.who, l.text, known + 0.35);
    let r: any = 0; if (!(it.own && C.lobby.sameRoom)) try { r = g.get('sound')?.engine?.voice?.(this.file(l)); } catch (e) { console.warn('Stimme', l.id, e); } const t0 = g.time, set = (x: any) => { x = typeof x === 'number' ? x : x?.duration; if (x > 0.3 && this.token === tk && this.cur === it) { this.left = Math.max(x + (sharp ? 0.03 : 0.35) /* geladen wurde erst jetzt: nie die eigene Aufnahme abschneiden */, slot(x) - (g.time - t0)); ui?.subtitle?.(l.who, l.text, x + 0.35); } }; if (typeof r === 'number') set(r); else if (r?.then) r.then(set, () => { });
    g.events.emit('say', { id: it.id, who: l.who, duration: this.left, text: l.text });
  }
  /** Mehr als die Hälfte der Aktiven will weiter? */
  private vote(c: Item, press: boolean, C: Crew): boolean {
    if (c.firm) return false; const s = this.mine; if (press && s) C.signal('skip', s); if (!s) return press && C.active.length < 2; const v = C.signals('skip'), have = C.active.filter((m) => v.get(m.slot)?.[0] === s).length, need = (C.active.length >> 1) + 1; if (have >= need) return true;
    if (have || this.voted) { this.voted = have > 0; C.ui.vote(have ? { id: 'skip', have, need, key: 'Enter' } : null); } return false;
  }
  private cut() { const g = this.g; g.get('sound')?.engine?.stopVoice?.(); this.token++; g.get('ui')?.subtitle?.('lot', '', 0); this.left = 0; this.gap = -0.3; if (this.voted) { this.voted = false; g.crew?.ui.vote(null); } }
  /** alles verwerfen (Laden, Abbruch) */
  clear() { const d = this.q.map((i) => i.done); d.push(this.cur?.done); this.q.length = 0; for (const f of d) f?.(); if (this.cur) { this.cur = null; this.g.get('sound')?.engine?.stopVoice?.(); this.g.get('ui')?.subtitle?.('lot', '', 0); } this.gap = 0; }
}
function delay(s: number) { return s < 100 ? `${Math.round(s)}\u00a0s` : s < 5400 ? `${Math.round(s / 60)}\u00a0min` : `${Math.floor(s / 3600)} h ${String(Math.round((s % 3600) / 60)).padStart(2, '0')} min`; }
