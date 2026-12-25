import { Vector3 } from 'three';
import type { Game, GameSystem, Mode } from '../core/game';
/** Benutzen mit F: nächstes Ding in Reichweite und Blickrichtung, optional gedrückt halten. */
export interface Interactable { id: string; /** wahre Position; null = gerade nicht vorhanden */ pos: () => Vector3 | null; radius: number; label: string | (() => string); hold?: number; modes?: Mode[]; /** Blickrichtung egal */ anywhere?: boolean; enabled?: () => boolean; use: () => unknown }
export class Interact implements GameSystem {
  name = 'interact'; current: Interactable | null = null; progress = 0; /** Mission sperrt Benutzung */ locked = false; private m = new Map<string, Interactable>(); private wait = 0; private release = false; private prev = false; private shown = '';
  /** Ein- und Ausstieg registriert eva.ts (ship_exit, ship_hatch) */
  constructor(private g: Game) { }
  add(i: Interactable) { this.m.set(i.id, i); } remove(id: string) { this.m.delete(id); if (this.current?.id === id) this.current = null; } has(id: string) { return this.m.has(id); }
  /** Standort des Spielers (Auge) im Koordinatensystem des aktuellen Modus */
  playerPos(): Vector3 { const g = this.g; if (g.mode === 'dive') { const d = g.get('dive'); if (d?.pos) return d.pos; } if (g.mode === 'eva') { const e = g.get('eva'); if (e?.pos) return e.pos; } return g.mode === 'flight' ? g.ship.pos : g.view.pos; }
  update(dt: number) {
    const g = this.g, ui = g.get('ui'); this.wait = Math.max(0, this.wait - dt); if (dt <= 0) return; if (this.locked || ui?.menuOpen) { this.set(null); this.show(ui); return; }
    const held = g.input.held('interact') > 0.3; if (!held) this.release = false; let best: Interactable | null = null, bs = 1e9; const p = this.playerPos(), f = _f.set(0, 0, -1).applyQuaternion(g.view.quat);
    if (this.wait <= 0) for (const i of this.m.values()) {
      if (!(i.modes ?? EVA).includes(g.mode) || (i.enabled && !i.enabled())) continue; const q = i.pos(); if (!q) continue; const d = Math.min(q.distanceTo(p), q.distanceTo(g.view.pos)); if (d > i.radius) continue; let sc = d / i.radius;
      if (!i.anywhere && g.mode !== 'flight') { const dot = _d.copy(q).sub(g.view.pos).normalize().dot(f); if (dot < 0.25 && d > 1.3) continue; sc += (1 - dot) * 1.4; } if (i === this.current) sc -= 0.15; if (sc < bs) { bs = sc; best = i; }
    }
    this.set(best); const c = this.current;
    if (c && !this.release) { if (c.hold) { const was = this.progress; this.progress = held ? Math.min(1, this.progress + dt / c.hold) : Math.max(0, this.progress - dt * 3); if (held && (was === 0 || this.progress === 1)) g.events.emit('interact:hold', { id: c.id, progress: this.progress }); if (this.progress >= 1) this.fire(c); } else if (g.input.pressed('interact') || (held && !this.prev)) this.fire(c); } this.prev = held;
    this.show(ui);
  }
  private set(i: Interactable | null) { if (i !== this.current) { this.current = i; this.progress = 0; } }
  private fire(i: Interactable) { this.progress = 0; this.release = true; this.wait = 0.5; this.set(null); this.g.events.emit('interact', { id: i.id }); try { const r = i.use() as any; r?.catch?.((e: unknown) => console.error('interact', i.id, e)); } catch (e) { console.error('interact', i.id, e); } }
  private show(ui: any) { const c = this.current, label = c ? (typeof c.label === 'string' ? c.label : c.label()) : '', k = c ? `${c.id}|${label}|${Math.round(this.progress * 50)}` : ''; if (k === this.shown) return; this.shown = k; ui?.prompt?.('interact', c ? label : null, c ? { key: 'F', progress: c.hold ? this.progress : undefined } : undefined); }
}
const EVA: Mode[] = ['eva'], _d = new Vector3(), _f = new Vector3();
