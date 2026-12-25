import { Vector3 } from 'three';
import type { CrewGame, PingsApi, Phrase, Slot } from './types'; import { BODIES } from '../world/bodies'; import { L } from '../core/i18n'; import { css, h, show, txt } from '../ui/dom'; import { keyOf } from '../ui/keys';
/** Zurufe nach Nummer; die Nummer reist, der Satz erscheint in der Sprache des Lesers */
export const PHRASES: readonly string[] = [L('Hier!', 'Here!'), L('Hört ihr das?', 'Do you hear that?'), L('Leise!', 'Quiet!'), L('Ich mache das', "I've got it"), L('Hilfe!', 'Help!'), L('Danke', 'Thanks'), L('Bereit', 'Ready'), L('Seht euch das an', 'Look at that')];
/** Marke: so lange (s), so viele je Person, so weit auseinander (s) */ const STAY = 6, EACH = 2, APART = 1.5, FAR = 6000;
/* was eine Marke meint: [Boden, Ding am Ort, Schiff, Eisstück, Himmelskörper, Richtung] und bis zu drei Zahlen */ const GROUND = 0, THING = 1, SHIP = 2, ICE = 3, BODY = 4, DIR = 5;
interface Thing { label: string; r: number; pos(): Vector3 | null; /** trägt für einen selbst gerade schon ein Schild an derselben Stelle (Maschine im Gefecht): die Marke schweigt so lange */ told?(): boolean }
interface Ping { id: string; from: Slot; t: number }
/** Marken und Zurufe (docs/CREW.md 5.5). Alles Empfangene wird hier neu benannt: Es reisen nur Zahlen */
export class Pings implements PingsApi {
  name = 'pings'; private t = 0; private last = -9; private said = -9; private list: Ping[] = []; private n = 0; private at = new Map<Slot, number>(); private spoke = new Map<Slot, number>(); /** Rad offen, gewählt −1 = nichts */ private open = 0; private pick = -1; private px = 0; private py = 0; private wheel: HTMLElement | null = null; private items: HTMLElement[] = []; private line: HTMLElement | null = null; private lineT = 0;
  constructor(readonly g: CrewGame) { }
  init() {
    this.g.crew.onEvent((from, kind, v) => { if (kind === 'ping') this.shown(from, v); else if (kind === 'phrase') this.heard(from, v[0]); }); const ui = this.g.get('ui'); if (typeof document === 'undefined' || !ui?.hudEl?.append) return;
    this.items = PHRASES.map((p, i) => { const a = (i / 8) * 2 * Math.PI, e = h('span', null, p); css(e, '--x', Math.sin(a).toFixed(3)); css(e, '--y', (-Math.cos(a)).toFixed(3)); return e; }); this.wheel = h('div', { class: 'pwheel' }, h('i'), this.items); this.line = h('div', { class: 'pline part' }, h('b'), h('span')); ui.hudEl.append(this.wheel); /* zuoberst in der Spalte der Tasten und Balken: so liegt nie eins auf dem anderen */ (ui.hudEl.querySelector('.prompts') ?? ui.hudEl).prepend(this.line);
  }
  private get free() { const g = this.g, ui = g.get('ui'); return ui?.playing !== false && !ui?.menuOpen && !ui?.photoOn && !g.crew.quiet && !g.get('story')?.cine && g.mode !== 'cinematic' && g.mode !== 'menu'; }
  update(dt: number) {
    const g = this.g, i = g.input; if (dt <= 0) return; this.t += dt; const ok = this.free; this.turn(dt, ok);
    /* am Steuer liegt auf dem rechten Stick die Bremse */ if (ok && !this.open && i.pressed('mark') && !(g.crew.pilot && g.mode === 'flight' && i.padTap?.('mark'))) this.mark();
    for (let k = this.list.length - 1; k >= 0; k--) if (this.t > this.list[k].t) this.drop(k); if (this.lineT > 0 && (this.lineT -= dt) <= 0) show(this.line!, false);
  }
  private drop(k: number) { this.g.get('ui')?.marker?.(this.list[k].id, null); this.list.splice(k, 1); }
  onRef() { while (this.list.length) this.drop(0); }

  // ---------- Marken ----------
  /** alles, was einen Namen hat und hier steht */
  private *things(): Generator<Thing> {
    const g = this.g; for (const a of g.get('machines')?.list?.values() ?? []) if (a.placed) yield { label: L('Schürfer', 'Prospector'), r: 1.3, pos: () => a.horn(), told: () => g.get('machines')?.gauged === a };
    for (const p of g.get('scan')?.all?.() ?? []) { if (!p.label || p.beam || p.log?.startsWith('body_') || (p.enabled && !p.enabled())) continue; yield { label: p.label, r: p.radius, pos: p.pos }; }
  }
  mark(): void {
    const g = this.g, C = g.crew; if (this.t - this.last < APART || !this.free || C.my.station === 'down') return; const o = g.view.pos, f = _f.set(0, 0, -1).applyQuaternion(g.view.quat); let v: number[] | null = null;
    const ground = this.cast(o, f), hit = ground ?? 1e13; let best = 1; const near = (p: Vector3 | null, r: number, slack = 0.035) => { if (!p) return false; const d = _d.copy(p).sub(o), l = d.length(); if (l < 0.5 || l > hit + r + 2) return false; const k = Math.acos(Math.min(1, Math.max(-1, d.dot(f) / l))) / Math.max(slack, Math.atan(r / l)); if (k >= best) return false; best = k; return true; };
    if (g.mode !== 'cruise') { for (const x of this.things()) { const p = x.pos(); if (near(p, x.r)) v = [THING, p!.x, p!.y, p!.z]; } if (g.mode !== 'dive' && !(g.mode === 'flight') && near(g.ship.pos, 5)) v = [SHIP]; g.get('ice')?.pieces?.forEach((p: { live: boolean; pos: Vector3; r: number }, k: number) => { if (p.live && near(p.pos, p.r, 0.06)) v = [ICE, k]; }); }
    if (!v && ground === null && g.mode !== 'dive') { BODIES.forEach((b, k) => { const p = b.id === g.world.ref.id ? null : g.world.bodyPos(b.id); if (near(p, b.R)) v = [BODY, k]; }); v ??= [DIR, f.x, f.y, f.z]; }
    if (!v) { const l = ground ?? 14; _d.copy(o).addScaledVector(f, l); v = [GROUND, _d.x, _d.y, _d.z]; } this.last = this.t; C.event('ping', ...v);
  }
  /** Weg bis zum Gelände oder zum nächsten festen Ding, m; null = trifft nichts */
  private cast(o: Vector3, f: Vector3): number | null {
    const g = this.g, T = g.terrain, e = g.get('eva'); if (g.mode === 'dive') { const l = g.get('dive')?.clear(o, f, 60) ?? 60; return l < 60 ? l : null; } if (g.mode === 'cruise') return null; let t = 0, a = 0, far = Infinity; if (e?.active) { const l = e.clearRay(o, f, 200); if (l < 200) far = l; }
    if (!T || g.surfaceId !== g.world.ref.id) { const b = o.dot(f), c = o.lengthSq() - g.world.ref.R ** 2, q = b * b - c; return q > 0 && b < 0 ? -b - Math.sqrt(q) : null; }
    for (let i = 0; i < 160 && t < Math.min(far, FAR); i++) { const h0 = T.altitude(_a.copy(o).addScaledVector(f, t)); if (h0 < 0.05) { let lo = a, hi = t; for (let k = 0; k < 10; k++) { const m = (lo + hi) / 2; if (T.altitude(_a.copy(o).addScaledVector(f, m)) < 0) hi = m; else lo = m; } return Math.min(far, hi); } a = t; t += Math.max(0.35, h0 * 0.6); }
    return far < Infinity ? far : null;
  }
  /** Marke eines Mitspielers (oder die eigene) zeigen */
  private shown(from: Slot, v: number[]) {
    const g = this.g, C = g.crew, m = C.members.find((x) => x.slot === from), ui = g.get('ui'); if (!m || this.t - (this.at.get(from) ?? -9) < APART * 0.7) return; this.at.set(from, this.t); const [k, x, y, z] = v; let pos: (() => Vector3 | null) | null = null, label = '', minDist = 0, bare = false;
    if ((k === GROUND || k === THING) && v.length === 4) { const p = new Vector3(x, y, z), R = g.world.ref.R; if (g.mode !== 'dive' && Math.abs(p.length() - R) > 6e4) return; pos = () => p; if (k === THING) { let bd = 4; for (const t of this.things()) { const q = t.pos(), d = q ? q.distanceTo(p) - t.r : 9; if (q && d < bd) { bd = d; label = t.label; pos = () => (t.told?.() ? null : t.pos() ?? p); } } } else if ((m.station === 'mast' || m.station === 'belly' || m.station === 'stern') && C.mark.take(from, p)) { this.cue('mark'); return; } }
    else if (k === SHIP) { if (g.mode === 'dive') return; label = L('Schiff', 'Ship'); pos = () => _g.copy(g.ship.pos).addScaledVector(_a.copy(g.ship.pos).normalize(), 2.5); minDist = 4; } else if (k === ICE) { const p = g.get('ice')?.pieces?.[x]; if (!p?.live) return; label = L('Eis', 'Ice'); pos = () => (p.live ? p.pos : null); } else if (k === BODY && BODIES[x]) { const b = BODIES[x]; label = b.name; pos = () => g.world.bodyPos(b.id); } else if (k === DIR && v.length === 4) { const d = new Vector3(x, y, z); if (Math.abs(d.length() - 1) > 0.05) return; bare = true; pos = () => _g.copy(g.world.camera).addScaledVector(d, 1e9); } if (!pos) return;
    const mine = this.list.filter((q) => q.from === from); if (mine.length >= EACH) this.drop(this.list.indexOf(mine[0])); const id = `ruf_${from}_${this.n++ % 9}`; this.list.push({ id, from, t: this.t + STAY }); ui?.marker?.(id, { pos, label: /* nie nur ein Name: das sähe aus, als stünde dort jemand */ m.me ? (label ? L(`Deine Marke: ${label}`, `Your mark: ${label}`) : L('Deine Marke', 'Your mark')) : label ? `${m.name}: ${label}` : L(`${m.name} zeigt hierher`, `${m.name} points here`), kind: 'crew', color: m.color, edge: true, minDist, bare }); this.cue('mark', k === GROUND || k === THING ? pos() ?? undefined : undefined); C.tags && (C.tags as { tap?(s: Slot): void }).tap?.(from);
  }
  private cue(n: 'mark' | `phrase_${Phrase}`, pos?: Vector3) { this.g.crew.sound.crew(n, pos); }

  // ---------- Zurufe ----------
  /** Rad: gehalten öffnet es sich, Maus oder rechter Stick wählt, Loslassen ruft. Der Blick steht so lange still */
  private turn(dt: number, ok: boolean) {
    const g = this.g, i = g.input, held = ok && i.held('phrase') > 0.3; if (held) { this.open += dt; i.still = true; this.px = this.px * 0.9 + (i.mouseDX ?? 0); this.py = this.py * 0.9 + (i.mouseDY ?? 0); const l = Math.hypot(this.px, this.py); if (l > 14) this.pick = Math.round(((Math.atan2(this.px, -this.py) / (2 * Math.PI)) * 8 + 8) % 8) % 8; if (i.pressed('interact')) { /* A oder F schließt ohne Ruf */ this.pick = -1; } }
    else if (this.open > 0) { const p = this.pick; this.open = 0; this.pick = -1; this.px = this.py = 0; i.still = false; if (ok && p >= 0) this.phrase(p as Phrase); }
    if (this.wheel) { show(this.wheel, held); if (held) this.items.forEach((e, k) => show(e, k === this.pick)); }
  }
  phrase(i: Phrase): void { if (!PHRASES[i] || this.t - this.said < 1.2) return; this.said = this.t; this.g.crew.event('phrase', i); }
  private heard(from: Slot, i: number) {
    const g = this.g, C = g.crew, m = C.members.find((x) => x.slot === from), p = PHRASES[i]; if (!m || !p || C.quiet || this.t - (this.spoke.get(from) ?? -9) < 0.8) return; this.spoke.set(from, this.t); this.cue(`phrase_${i as Phrase}`, !m.me && m.body && !m.body.dive === (g.mode !== 'dive') ? m.body.pos : undefined); (C.tags as { say?(s: Slot, t: string): void }).say?.(from, p);
    if (this.line) { txt(this.line.firstChild as HTMLElement, m.name); txt(this.line.lastChild as HTMLElement, p); css(this.line, '--c', m.color); show(this.line, true); this.lineT = 3.6; }
    /* Hier und Hilfe: man will wissen, wo */ if ((i === 0 || i === 4) && !m.me) { const id = `rufer_${from}`; this.list = this.list.filter((q) => q.id !== id); this.list.push({ id, from: from, t: this.t + (i === 4 ? 10 : 5) }); g.get('ui')?.marker?.(id, { pos: () => { const b = m.body; return b && b.dive === (g.mode === 'dive') ? _g.copy(b.pos).addScaledVector(b.up, 1.2) : null; }, label: i === 4 ? L(`${m.name} braucht Hilfe`, `${m.name} needs help`) : L(`${m.name} ist hier`, `${m.name} is here`), kind: 'crew', color: m.color, edge: true, minDist: 12 }); }
  }
  /** Tastenname für Hinweise */ static key = () => keyOf('phrase');
}
const _a = new Vector3(), _d = new Vector3(), _f = new Vector3(), _g = new Vector3();
