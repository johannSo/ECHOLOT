import { Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game';
import { BODIES } from '../world/bodies'; import { L } from '../core/i18n';
/** Messstrahl (R halten): das Ziel nächst der Bildmitte wird vermessen und ins Logbuch eingetragen. */
export interface ScanPoint { id: string; pos: () => Vector3 | null; /** Größe des Ziels */ radius: number; range: number; label: string; life?: boolean; log: string; enabled?: () => boolean; /** Sekunden */ time?: number; done?: () => void; /** Gegner (Maschine, Eis): bekommt den Strahl je Bild selbst, wird nie „erfasst“: kein Logbuch, kein Ereignis `scanned` */ beam?: (dt: number) => void; /** Fortschritt 0..1 dazu */ fill?: () => number; /** eigene Strahlachse: Ablage im Verhältnis zum Strahl, bis 1 = getroffen (statt Winkel zur Bildmitte) */ miss?: () => number; /** Strahl bringt gerade nichts: Hinweis ohne Taste (leeres `label` = gar keiner) */ readonly idle?: boolean }
export class Scan implements GameSystem {
  name = 'scan'; current: ScanPoint | null = null; progress = 0; active = false; readonly done = new Set<string>(); private m = new Map<string, ScanPoint>(); private shown = ''; private n = 0; private empty = 0; /** Strahl überlastet: tot, bis die Taste losgelassen wird */ jammed = false; /** Gefecht: nur Ziele mit `beam` anbieten (setzen machines.ts und ice.ts) */ fight = false; jam() { if (this.jammed) return; this.jammed = true; this.g.events.emit('scan:jam'); }
  constructor(private g: Game) { }
  init() {
    // Jeder Himmelskörper lässt sich aus dem Orbit vermessen
    const g = this.g, w = g.world; for (const b of BODIES) this.add({ id: 'body_' + b.id, label: b.name, log: 'body_' + b.id, radius: b.R, range: b.id === 'sun' ? 1.2e11 : b.R * 16, time: 2, pos: () => (w.ref.id === b.id ? _zero.set(0, 0, 0) : w.bodyPos(b.id)), enabled: () => (g.mode === 'flight' || (g.mode === 'cruise' && !!g.crew)) && !g.ship.landed && !g.get('story')?.lesson && (w.ref.id !== b.id || g.ship.alt > Math.max(9e4, b.R * 0.03)) && !!g.get('log')?.entry?.('body_' + b.id) });
  }
  add(p: ScanPoint) { this.m.set(p.id, p); } remove(id: string) { this.m.delete(id); if (this.current?.id === id) { this.current = null; this.progress = 0; } } has(id: string) { return this.done.has(id); } /** alles Messbare (Marken der Mannschaft) */ all() { return this.m.values(); }
  update(dt: number) {
    const g = this.g, ui = g.get('ui'); if (dt <= 0) return; const H = g.crew?.heads, head = !!H?.on && !H.locked, ok = ((g.mode === 'cruise' && head) || g.mode === 'flight' || g.mode === 'eva' || g.mode === 'dive') && !ui?.menuOpen && !g.get('story')?.cine && !(g.mode === 'flight' && (g.get('flight')?.locked || (H?.on && H.locked))), more = H ? H.boost('beam') : 1 /* geschenkte Kraft */, down = g.input.held('scan') > 0.3; if (!down) this.jammed = false; const held = ok && down && !this.jammed;
    if (held !== this.active) { this.active = held; g.events.emit(held ? 'scan:start' : 'scan:stop', { id: this.current?.id ?? null }); } if (!ok) this.current = null; else if (held || this.n++ % 6 === 0) this.pick();
    const c = this.current; if (c && held) { this.empty = 0; if (c.beam) { c.beam(dt * more); this.progress = c.fill?.() ?? 0; } else this.progress += (dt * more) / (c.time ?? (c.life ? 2.6 : 1.6)); if (this.progress >= 1 && !c.beam) this.finish(c); } else { this.progress = Math.max(0, this.progress - dt * 1.5); this.empty = held ? this.empty + dt : 0; } this.show(ui);
  }
  private pick() {
    const g = this.g, o = g.view.pos, f = _f.set(0, 0, -1).applyQuaternion(g.view.quat), fly = g.mode === 'flight' || g.mode === 'cruise', H = g.crew?.heads, hd = H?.on ? H.head : null, R = g.world.ref.R - 3000; let best: ScanPoint | null = null, bs = 1e9;
    for (const p of this.m.values()) {
      if (this.done.has(p.id) || (this.fight && !p.beam) || (p.enabled && !p.enabled())) continue; const q = p.pos(); if (!q) continue; const d = _d.copy(q).sub(o), l = d.length(); if (l > p.range) continue; d.divideScalar(l || 1); const ang = Math.acos(Math.min(1, Math.max(-1, d.dot(f)))), tol = Math.max(0.09, Math.atan(p.radius / Math.max(l, 0.1))); const k = p.miss ? p.miss() : ang / tol; if (k > 1 && (p.miss || l > p.radius * 1.2)) continue;
      if (fly && l > 5e4 && q !== _zero) { const t = -o.dot(d); if (t > 0 && t < l && _e.copy(o).addScaledVector(d, t).length() < R) continue; } // vom Körper verdeckt
      if (hd && !p.beam && !H!.sees(q, hd)) continue; // der Rumpf ist im Weg
      const sc = k + (p.log.startsWith('body_') ? 1.2 : 0) - (p === this.current ? 0.2 : 0); if (sc < bs) { bs = sc; best = p; }
    } if (best !== this.current) { this.current = best; this.progress = 0; }
  }
  private finish(c: ScanPoint) { this.progress = 0; this.done.add(c.id); this.current = null; this.g.get('log')?.unlock(c.log); this.g.events.emit('scanned', { id: c.id, life: !!c.life }); try { c.done?.(); } catch (e) { console.error('scan', c.id, e); } }
  /** zu mehreren: R gehört gerade einer eigenen Arbeit (eine Dichtung prüfen, den Boden messen), dann fehlt kein Messziel */ private keyed() { const G = this.g.get('story')?.goal; return G?.kind === 'key' && G.id === 'scan'; }
  private show(ui: any) { const c = this.current, txt = this.jammed ? L('Strahl überlastet: Taste loslassen', 'Beam overloaded: let go of the key') : c?.beam ? c.label || null : c ? (this.active ? L('Messe: ', 'Scanning: ') : L('Vermessen: ', 'Scan: ')) + c.label : this.empty > 0.4 && this.g.get('ice')?.state !== 'läuft' && !(this.g.crew && this.keyed()) ? L('Kein Messziel im Strahl', 'Nothing to scan in the beam') : null, bare = !this.jammed && !!c?.idle, k = txt ? `${txt}|${bare}|${Math.round(this.progress * 50)}` : ''; if (k === this.shown) return; this.shown = k; ui?.prompt?.('scan', txt, txt ? (bare ? {} : { key: 'R', progress: c && !this.jammed ? this.progress : undefined }) : undefined); }
}
const _d = new Vector3(), _e = new Vector3(), _f = new Vector3(), _zero = new Vector3();
