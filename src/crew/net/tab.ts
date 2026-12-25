import type { Link, Net, PeerInfo } from '../types';
/** Mehrere Tabs eines Browsers über BroadcastChannel, nur mit ?dev (docs/CREW.md 3.7): Spielern nützt der Weg nichts, er würde ihnen ein Schiff zeigen, zu dem niemand kommen kann */
export async function tab(): Promise<Net | null> { return typeof BroadcastChannel === 'function' && new URLSearchParams(location.search).has('dev') ? tabNet() : null; }
const GONE = 5000; let last = 0;
export function tabNet(): Net { const open = new Set<TabLink>(); return { kind: 'tab', join: async (code) => { const l = new TabLink(code.toUpperCase()); open.add(l); return l; }, close: () => { for (const l of open) l.leave(); open.clear(); } }; }
class TabLink implements Link {
  readonly kind = 'tab'; readonly me = 't' + [...crypto.getRandomValues(new Uint8Array(6))].map((b) => b.toString(16).padStart(2, '0')).join('') + ++last; private ch: BroadcastChannel | null; private mine: Record<string, unknown> = {}; private at = Date.now(); private others = new Map<string, PeerInfo & { seen: number }>(); private list: readonly PeerInfo[] | null = null; private beat: ReturnType<typeof setInterval>;
  constructor(code: string) {
    this.ch = new BroadcastChannel('echolot-crew-' + code); this.beat = setInterval(() => this.say(), 1000); this.say(true); addEventListener('pagehide', this.bye);
    this.ch.onmessage = (e) => {
      let m: unknown; try { m = JSON.parse(String(e.data)); } catch { return; } if (!m || typeof m !== 'object') return; const { i, d, q, b } = m as { i?: unknown; d?: unknown; q?: unknown; b?: unknown }; if (typeof i !== 'string' || i === this.me) return; if (b === 1) { if (this.others.delete(i)) this.list = null; return; }
      if (!d || typeof d !== 'object' || Array.isArray(d)) return; const t = Date.now(); this.others.set(i, { id: i, me: false, data: d as Record<string, unknown>, at: t, seen: t }); this.list = null; if (q === 1) this.say();
    };
  }
  /** ganzer Stand; q = bitte antworten */ private say(q = false) { this.ch?.postMessage(JSON.stringify({ i: this.me, d: this.mine, ...(q && { q: 1 }) })); }
  private bye = () => { this.ch?.postMessage(JSON.stringify({ i: this.me, b: 1 })); };
  up() { return !!this.ch; } onEnd() { /* dieser Weg endet nur mit dem Tab */ }
  peers(): readonly PeerInfo[] { if (!this.ch) return []; const t = Date.now(); for (const [i, p] of this.others) if (t - p.seen > GONE) { this.others.delete(i); this.list = null; } return (this.list ??= [{ id: this.me, me: true, data: this.mine, at: this.at }, ...this.others.values()]); }
  set(patch: Record<string, unknown | null>) { if (!this.ch) return; const d = { ...this.mine }; for (const k of Object.keys(patch)) if (patch[k] === null) delete d[k]; else d[k] = patch[k]; this.mine = d; this.at = Date.now(); this.list = null; this.say(); }
  leave() { if (!this.ch) return; this.bye(); clearInterval(this.beat); removeEventListener('pagehide', this.bye); this.ch.close(); this.ch = null; this.others.clear(); this.list = null; }
}
