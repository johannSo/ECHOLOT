import type { By, Key, Rec, Slot } from './types'; import { CLAIMS, DONE, keyOk } from './check';
/** Zahlen, wie sie im Paket stehen: beim Entscheider und bei allen anderen dieselben */ export const tidy = (v: readonly number[]) => v.map((x) => (Number.isInteger(x) ? x : +x.toPrecision(11)));
/** Benannte Schlüssel einer Etappe: Meldungen je Platz (in der Reihenfolge des Eintreffens) und die Entscheidungen des Hosts. Das Netz bedient session.ts */
export class Keys {
  readonly claimed = new Map<Key, Map<Slot, number[]>>(); readonly done = new Map<Key, Rec>(); /** war entschieden und ist zurückgenommen */ readonly undone = new Set<Key>(); /** wächst mit jeder Entscheidung */ rev = 0; private full = false;
  static ok(k: unknown, v: unknown = []): boolean { return keyOk(k) && Array.isArray(v) && v.length <= 6 && v.every((x) => Number.isFinite(x)); }
  claim(s: Slot, k: Key, v: number[] = []) { if (!Keys.ok(k, v)) { console.error('Schlüssel ungültig', k, v); return; } let m = this.claimed.get(k); if (!m) this.claimed.set(k, (m = new Map())); m.set(s, tidy(v)); }
  unclaim(s: Slot, k: Key) { const m = this.claimed.get(k); if (m?.delete(s) && !m.size) this.claimed.delete(k); } claims(k: Key): Slot[] { return [...(this.claimed.get(k)?.keys() ?? [])]; } said(k: Key, s: Slot): number[] | null { return this.claimed.get(k)?.get(s) ?? null; }
  /** Meldungen eines Platzes: genau diese gelten noch */ sync(s: Slot, now: Record<Key, number[]>) { for (const [k, m] of this.claimed) if (m.has(s) && !(k in now)) this.unclaim(s, k); for (const k in now) if (!this.done.has(k)) this.claim(s, k, now[k]); }
  /** eigene offene Meldungen für das Paket, höchstens acht: was schon entschieden ist, bleibt weg */ open(s: Slot): Record<Key, number[]> { const o: Record<Key, number[]> = {}; let n = 0; for (const [k, m] of this.claimed) { const v = m.get(s); if (v && !this.done.has(k) && n++ < CLAIMS) o[k] = v; } if (n > CLAIMS) console.error('Zu viele offene Meldungen', [...this.claimed.keys()]); return o; }
  rec(k: Key): Rec | null { return this.done.get(k) ?? null; }
  settle(k: Key, r: Rec) { if (!Keys.ok(k, r.v)) { console.error('Schlüssel ungültig', k, r); return; } if (!this.done.has(k) && this.done.size >= DONE) { if (!this.full) console.error('Zu viele Schlüssel in dieser Etappe', k, [...this.done.keys()].join()); this.full = true; return; } this.done.set(k, { slot: r.slot, v: tidy(r.v) }); this.undone.delete(k); this.rev++; }
  /** zurücknehmen: Alte Meldungen gelten nicht mehr, sonst wäre er gleich wieder entschieden */ revoke(k: Key) { if (!this.done.delete(k)) return; this.undone.add(k); this.claimed.delete(k); this.rev++; }
  /** Stand des Hosts übernehmen. `same` = derselbe Host wie bisher: was fehlt, hat er zurückgenommen; sonst weiß der neue es noch nicht (Ergebnis) */
  adopt(done: Record<Key, Rec>, same: boolean): Record<Key, Rec> { const miss: Record<Key, Rec> = {}; for (const [k, r] of this.done) if (!(k in done)) { if (same) this.revoke(k); else miss[k] = r; } for (const k in done) { this.done.set(k, done[k]); this.undone.delete(k); } return miss; }
  /** Regel erfüllt? Eine leere Runde erfüllt nie „all“ */ met(k: Key, by: By, active: readonly Slot[]): boolean { const c = this.claims(k), n = active.filter((s) => c.includes(s)).length; return by === 'any' ? c.length > 0 : active.length > 0 && (by === 'all' ? n === active.length : n * 2 > active.length); }
  /** neue Etappe */ reset() { this.claimed.clear(); this.done.clear(); this.undone.clear(); this.full = false; this.rev++; }
}
