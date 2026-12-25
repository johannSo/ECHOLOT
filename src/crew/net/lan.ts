import type { Link, Net, PeerInfo } from '../types';
/** Vermittlung in start.mjs über /__crew (docs/CREW.md 3.7). start.mjs schreibt `<meta name="echolot-crew">` in die Startseite: Nur dann gibt es sie, im Alleinspiel wird nichts angefragt */
export async function lan(): Promise<Net | null> { return document.querySelector('meta[name="echolot-crew"]') && /^https?:$/.test(location.protocol) ? lanNet(location.origin) : null; }
/** Die meisten Pakete je Sekunde, größtes Paket in Byte (die Vermittlung nimmt 6144), ab wann eine Lücke zählt, Stille bis zum Neuaufbau, Zahl der Versuche (rund zwei Minuten; im Ruhezustand zählt keiner) */
const EVERY = 33, MAX = 5900, GRACE = 3000, SILENT = 13000, TRIES = 45, enc = new TextEncoder(), plain = (o: unknown): o is Record<string, unknown> => !!o && typeof o === 'object' && !Array.isArray(o);
const secret = () => { let s = ''; for (const b of crypto.getRandomValues(new Uint8Array(24))) s += b.toString(16).padStart(2, '0'); return s; };
/** `make` nur für Tests in Node */ export function lanNet(origin: string, make: (url: string) => WebSocket = (u) => new WebSocket(u)): Net {
  const open = new Set<LanLink>(); return {
    kind: 'lan', close: () => { for (const l of open) l.leave(); open.clear(); },
    join: async (code) => { const l = new LanLink(origin.replace(/^http/, 'ws') + '/__crew', 'crew-' + code.toLowerCase(), make); await l.ready; open.add(l); l.onEnd(() => open.delete(l)); return l; },
    /** Adressen für Freunde, die wahrscheinlichste zuerst, jede endet mit „/“. Nur der eigene Rechner darf das Netz öffnen; wer selbst über das Netz spielt, gibt die eigene Adresse weiter. Leer = keine gefunden oder nicht erlaubt */
    openLan: async () => {
      if (!/^http:\/\/(localhost|127\.0\.0\.1)(:|$)/.test(origin)) return [{ name: '', url: origin + '/' }];
      // Marke jedes Mal frisch holen: start.mjs kann inzwischen neu gestartet sein
      const t = /<meta name="echolot-crew" content="([\w-]+)">/.exec(await (await fetch(origin + '/', { cache: 'no-store' })).text())?.[1]; if (!t) return []; const r = await fetch(origin + '/__lan', { method: 'POST', headers: { 'X-Echolot-Token': t } }); if (!r.ok) return [];
      const l: unknown = await r.json(); return Array.isArray(l) ? l.filter((x) => plain(x) && typeof x.name === 'string' && typeof x.url === 'string' && /^http:\/\/[\d.]+(:\d+)?\/$/.test(x.url)).map((x) => ({ name: x.name.slice(0, 40), url: x.url })) : [];
    },
  };
}
class LanLink implements Link {
  readonly kind = 'lan'; me = ''; readonly ready: Promise<void>; private ok!: () => void; private no!: (e: Error) => void; private ws: WebSocket | null = null; private key = secret(); private mine: Record<string, unknown> = {}; private at = Date.now(); private others = new Map<string, PeerInfo>(); private list: readonly PeerInfo[] | null = null;
  private live = false; private over = false; private tries = 0; private since = Date.now(); private heard = 0; private seen = Date.now(); private dirty = false; private sent = 0; private later: ReturnType<typeof setTimeout> | undefined; private again: ReturnType<typeof setTimeout> | undefined; private watch: ReturnType<typeof setInterval>; private ends: ((why: 'refused' | 'lost') => void)[] = [];
  constructor(private url: string, private room: string, private make: (url: string) => WebSocket) { this.ready = new Promise((ok, no) => { this.ok = ok; this.no = no; }); this.watch = setInterval(() => this.look(), 1000); this.dial(); }
  up() { return !this.over && (this.live || (!!this.me && Date.now() - this.since < GRACE)); }
  /** Während einer Lücke bleibt der letzte Stand der anderen stehen */ peers(): readonly PeerInfo[] { return this.over ? [] : (this.list ??= [{ id: this.me, me: true, data: this.mine, at: this.at }, ...this.others.values()]); }
  onEnd(f: (why: 'refused' | 'lost') => void) { this.ends.push(f); }
  set(patch: Record<string, unknown | null>) { if (this.over) return; const d = { ...this.mine }; for (const k of Object.keys(patch)) if (patch[k] === null) delete d[k]; else d[k] = patch[k]; this.mine = d; this.at = Date.now(); this.list = null; this.dirty = true; this.push(); }
  leave() { if (this.over) return; this.write('{"l":1}'); this.stop(); }
  private write(t: string) { try { if (this.ws?.readyState === 1) this.ws.send(t); } catch { /* der Neuaufbau kümmert sich */ } }
  /** Neuesten Stand senden, höchstens 30-mal je Sekunde; staut sich die Leitung, warten und nur den letzten schicken */
  private push() {
    if (!this.live || !this.dirty) return; const wait = EVERY - (Date.now() - this.sent); if (wait > 0 || this.ws!.bufferedAmount > 16384) { this.later ??= setTimeout(() => { this.later = undefined; this.push(); }, Math.max(EVERY / 2, Math.min(EVERY, wait))); return; }
    const t = JSON.stringify({ p: this.mine }), n = enc.encode(t).length; this.dirty = false; this.sent = Date.now(); if (n > MAX) console.error('Paket zu groß', n); else this.write(t);
  }
  private dial() {
    this.again = undefined; if (this.over) return; let ws: WebSocket; this.tries++; this.heard = Date.now(); try { ws = this.ws = this.make(this.url); } catch (e) { console.warn('Verbindung', e); this.retry(); return; }
    ws.onopen = () => { if (ws === this.ws) this.write(JSON.stringify({ j: this.room, k: this.key })); }; ws.onmessage = (e) => { if (ws === this.ws) this.take(e.data); }; ws.onerror = () => { }; ws.onclose = (e) => { if (ws === this.ws) this.lost(e.code); };
  }
  private take(raw: unknown) {
    this.heard = Date.now(); let m: unknown; try { m = JSON.parse(String(raw)); } catch { return; } if (!plain(m)) return;
    if (typeof m.w === 'string') { this.me = m.w; this.others.clear(); this.list = null; this.live = this.dirty = true; this.tries = 0; } if (!this.live) return;
    if (plain(m.s)) { for (const id of Object.keys(m.s)) { const o = m.s[id]; if (id === this.me) continue; if (plain(o)) this.others.set(id, { id, me: false, data: o, at: this.heard }); else this.others.delete(id); } this.list = null; } if (typeof m.w === 'string') { this.push(); this.ok(); }
  }
  private lost(code: number) {
    if (this.over) return; if (this.live) this.since = code ? Date.now() : this.heard; this.live = false; this.drop();
    // 4001 Raum voll, 4002 derselbe Schlüssel hat sich neu verbunden
    if (code === 4001 || code === 4002) this.stop(code === 4001 ? 'refused' : 'lost'); else this.retry();
  }
  private drop() { const w = this.ws; this.ws = null; if (w) { w.onopen = w.onmessage = w.onclose = null; w.onerror = () => { }; try { w.close(); } catch { /* schon zu */ } } }
  private retry() { if (this.tries >= (this.me ? TRIES : 3)) { this.stop('lost'); return; } this.again ??= setTimeout(() => this.dial(), Math.min(3000, 250 * 1.6 ** Math.min(8, this.tries - 1)) * (0.8 + 0.4 * Math.random())); }
  /** jede Sekunde: Die Vermittlung meldet sich alle 5 s. War die Seite selbst angehalten, warten die Nachrichten noch in der Schlange */
  private look() { const t = Date.now(); if (t - this.seen > 3000) this.heard = t; this.seen = t; if (this.ws && t - this.heard > (this.live ? SILENT : 8000)) this.lost(0); else this.push(); }
  private stop(why?: 'refused' | 'lost') { if (this.over) return; this.over = true; this.live = false; clearInterval(this.watch); clearTimeout(this.later); clearTimeout(this.again); this.drop(); this.others.clear(); this.list = null; if (why) { this.no(new Error(why)); for (const f of this.ends) f(why); } }
}
