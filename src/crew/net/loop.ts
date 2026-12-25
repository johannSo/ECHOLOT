import type { Link, Net, OpenShip, PeerInfo } from '../types';
export interface LoopOpts { seed?: number; /** Laufzeit von bis, s */ delay?: [number, number]; /** Anteil verlorener Pakete */ loss?: number; /** so lange sehen die anderen einen Gekappten noch, s */ gone?: number }
type Data = Readonly<Record<string, unknown>>; interface Seen { data: Data; at: number; seq: number }
interface Peer { id: string; code: string; data: Data; text: string; at: number; seq: number; /** gekappt seit, bis; -1 = nicht */ from: number; till: number; seen: Map<string, Seen>; list: readonly PeerInfo[] | null; end: ((why: 'refused' | 'lost') => void)[]; dead: boolean }
/** Grenze wie auf der Plattform: ein größeres Objekt gilt nicht */ export const LIMIT = 4096; const GRACE = 3, LOST = 120, enc = new TextEncoder();
const freeze = <T>(o: T): T => { if (o && typeof o === 'object') { Object.freeze(o); for (const v of Object.values(o)) freeze(v); } return o; };
/** Tests: alle Mitspieler in einem Prozess, Zeit nur über tick(). Jedes Paket ist der ganze Stand; es kommt je Empfänger mit eigener Laufzeit an oder geht verloren, ein älteres überschreibt nie ein neueres. Neue und Zurückgekehrte bekommen den letzten Stand sicher (wie bei Seite und Vermittlung). Empfangenes ist eingefroren: Wer es verändert, fällt hier auf. */
export class LoopHub {
  private all: Peer[] = []; private n = 0; private fly: { t: number; to: Peer; from: Peer; s: Seen | null }[] = []; private s: number; private open = new Map<object, OpenShip>(); t = 0;
  /** größtes gesendetes Objekt in Byte, Zahl der Sendungen, davon verloren */ max = 0; sent = 0; lost = 0;
  constructor(readonly o: LoopOpts = {}) { this.s = (o.seed ?? 1) >>> 0; }
  private rnd() { let x = (this.s = (this.s + 0x6d2b79f5) >>> 0); x = Math.imul(x ^ (x >>> 15), x | 1); x ^= x + Math.imul(x ^ (x >>> 7), x | 61); return ((x ^ (x >>> 14)) >>> 0) / 4294967296; }
  private isCut(p: Peer) { return p.from >= 0; }
  private put(to: Peer, from: Peer, s: Seen | null) { const o = to.seen.get(from.id); if (!s) { if (!o) return; to.seen.delete(from.id); } else { if (o && o.seq >= s.seq) return; to.seen.set(from.id, { ...s, at: this.t * 1000 }); } to.list = null; }
  /** null = ist weg */ private send(to: Peer, from: Peer, s: Seen | null, safe = false) { if (to === from || to.code !== from.code) return; const [a, b] = this.o.delay ?? [0, 0]; if (!safe && this.o.loss && this.rnd() < this.o.loss) { this.lost++; return; } if (b <= 0) this.put(to, from, s); else this.fly.push({ t: this.t + a + (b - a) * this.rnd(), to, from, s }); }
  private state(p: Peer): Seen { return { data: p.data, at: 0, seq: p.seq }; }
  /** beide Richtungen auf den neuesten Stand */ private greet(p: Peer) { for (const q of this.all) if (q !== p && !this.isCut(q)) { this.send(q, p, this.state(p), true); this.send(p, q, this.state(q), true); } }
  /** Spielzeit weiter */
  tick(dt: number) {
    this.t += dt; if (this.fly.length) { const due = this.fly.filter((f) => f.t <= this.t).sort((a, b) => a.t - b.t); if (due.length) { this.fly = this.fly.filter((f) => f.t > this.t); for (const f of due) if (!f.to.dead && !this.isCut(f.to) && !(f.s && (f.from.dead || this.isCut(f.from)))) this.put(f.to, f.from, f.s); } }
    for (const p of [...this.all]) if (this.isCut(p)) { if (this.t >= p.till) { p.from = -1; for (const id of [...p.seen.keys()]) if (!this.all.some((q) => q.id === id && !this.isCut(q))) { p.seen.delete(id); p.list = null; } this.greet(p); } else if (this.t - p.from >= LOST) this.end(p.id, 'lost'); else if (this.t - p.from >= (this.o.gone ?? 6)) for (const q of this.all) if (q !== p && !this.isCut(q)) this.put(q, p, null); }
  }
  /** Verbindung für sec Sekunden kappen, ab 120 s gilt sie als verloren; danach ist derselbe Mitspieler wieder da */ cut(id: string, sec: number) { const p = this.all.find((x) => x.id === id); if (p) { if (!this.isCut(p)) p.from = this.t; p.till = this.t + sec; } }
  /** Verbindung endgültig beenden, ohne dass der Mitspieler es will */ end(id: string, why: 'refused' | 'lost') { const p = this.all.find((x) => x.id === id); if (!p) return; this.drop(p); for (const f of p.end) f(why); }
  private drop(p: Peer) { if (p.dead) return; p.dead = true; this.all = this.all.filter((q) => q !== p); for (const q of this.all) if (!this.isCut(q)) this.send(q, p, null, true); p.seen.clear(); p.list = null; }
  net(): Net {
    const key = {}; return { kind: 'loop', close: () => { this.open.delete(key); }, ships: () => [...this.open].filter(([k]) => k !== key).map(([, s]) => s), announce: (s) => { if (s) this.open.set(key, { ...s }); else this.open.delete(key); }, join: async (code): Promise<Link> => {
      if (this.all.filter((p) => p.code === code).length >= 8) throw new Error('refused');
      const me: Peer = { id: 'p' + ++this.n, code, data: freeze({}), text: '', at: this.t * 1000, seq: 1, from: -1, till: 0, seen: new Map(), list: null, end: [], dead: false }; this.all.push(me); this.greet(me);
      return { kind: 'loop', me: me.id, up: () => !me.dead && !(this.isCut(me) && this.t - me.from >= GRACE), onEnd: (f) => { me.end.push(f); }, leave: () => this.drop(me),
        peers: () => me.dead ? [] : (me.list ??= [{ id: me.id, me: true, data: me.data, at: me.at }, ...[...me.seen].map(([id, s]) => ({ id, me: false, data: s.data, at: s.at }))]),
        set: (patch) => {
          if (me.dead) return; const d: Record<string, unknown> = { ...me.data }; for (const k of Object.keys(patch)) if (patch[k] === null) delete d[k]; else d[k] = patch[k]; const text = JSON.stringify(d), size = enc.encode(text).length; if (size > LIMIT) { console.error('Paket zu groß', size); return; }
          if (text !== me.text) { me.text = text; me.data = freeze(JSON.parse(text)); me.at = this.t * 1000; me.seq++; } /* wie auf claude.ai: Was sich nicht geändert hat, gilt nicht als neues Lebenszeichen */ me.list = null; this.max = Math.max(this.max, size); this.sent++; if (!this.isCut(me)) for (const q of this.all) if (!this.isCut(q)) this.send(q, me, this.state(me));
        } };
    } };
  }
}
