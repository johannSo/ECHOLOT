import type { Link, Net, OpenShip, PeerInfo } from '../types';
/** Raum der Seite auf claude.ai (docs/CREW.md 3.7): `claude.use('room')`, je Schiff ein eigener Raum, nur Anwesenheit, nie `emit`. Die Plattform fasst Sendungen zusammen, gibt Neuen den Stand und verbindet selbst neu. Jede Methode kann fehlen oder ablehnen, nichts davon erreicht das Spiel */
interface RawPeer { peer?: unknown; sameTab?: unknown; kind?: unknown; presence?: unknown; updatedAt?: unknown }
interface Room { join?(name: string): Promise<Room>; presence?(patch: Record<string, unknown>): Promise<void>; peers?(): readonly RawPeer[]; connected?(): boolean; onPeers?(f: (c: unknown) => void, e?: (e: { code?: string }) => void): () => void; onConnection?(f: (on: boolean) => void, e?: (e: { code?: string }) => void): () => void; leave?(): Promise<void> }
/** Fristen in ms; Tests kürzen sie */ export const WAIT = { use: 60000, join: 15000, me: 10000, grace: 3000, again: 2000, /** so lange getrennt: neu beitreten */ dead: 15000 };
/** Danach geht es auf dieser Seite nicht mehr; alles andere ist vorübergehend */ const FINAL = ['revoked', 'not_granted', 'capability_disabled', 'capability_removed', 'transform_error', 'not_permitted'];
const plain = (o: unknown): o is Record<string, unknown> => !!o && typeof o === 'object' && !Array.isArray(o), sleep = (ms: number) => new Promise<void>((r) => setTimeout(r, ms)), codeOf = (e: unknown) => String((e as { code?: unknown } | null)?.code ?? '');
const within = <T>(p: Promise<T> | T, ms: number): Promise<T | null> => { let h: ReturnType<typeof setTimeout>; return Promise.race([Promise.resolve(p), new Promise<null>((r) => { h = setTimeout(() => r(null), ms); })]).finally(() => clearTimeout(h)); };
/** Aufrufe, deren Ergebnis niemand braucht */ const quiet = (f: () => unknown) => { try { void Promise.resolve(f()).catch((e) => { if (codeOf(e) === 'invalid_argument') console.error('Raum', e); }); } catch (e) { console.warn('Raum', e); } };
const list = (r: Room | null): readonly RawPeer[] => { try { const l = r?.peers?.(); return Array.isArray(l) ? l : []; } catch { return []; } }, isOn = (r: Room | null) => { try { return r?.connected ? r.connected() === true : !!r; } catch { return false; } };

export async function hosted(): Promise<Net | null> {
  const use = (globalThis as { claude?: { use?: (n: string) => Promise<unknown> } }).claude?.use; if (typeof use !== 'function') return null;
  const room = await within((globalThis as any).claude.use('room') as Promise<Room | null>, WAIT.use).catch(() => null); return room && typeof room.join === 'function' && typeof room.presence === 'function' ? new HostedNet(room) : null;
}
class HostedNet implements Net {
  readonly kind = 'hosted'; private links = new Set<HostedLink>(); private mine: string | null = null; constructor(private room: Room) { }
  async join(code: string): Promise<Link> { const l = new HostedLink(this.room, 'crew-' + code.toLowerCase()); await l.start(); this.links.add(l); l.onEnd(() => this.links.delete(l)); return l; }
  /** Offene Schiffe aus der Vorhalle; die Angaben sind fremd und werden hier geprüft */
  ships(): readonly OpenShip[] {
    const out = new Map<string, OpenShip>(); for (const p of list(this.room)) {
      if (p.kind !== 'viewer' || p.sameTab === true || !plain(p.presence)) continue; const s = p.presence.ship; if (!plain(s)) continue; const { c, n, s: step, v } = s;
      if (typeof c === 'string' && /^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{5}$/.test(c) && c !== this.mine && Number.isInteger(n) && (n as number) >= 1 && (n as number) <= 4 && Number.isInteger(step) && (step as number) >= 0 && (step as number) <= 11 && typeof v === 'string' && /^[0-9a-f]{6}$/.test(v) && !out.has(c) && out.size < 20) out.set(c, { code: c, n: n as number, step: step as number, hash: v });
    } return [...out.values()];
  }
  announce(s: OpenShip | null) { this.mine = s?.code ?? null; quiet(() => this.room.presence!({ ship: s && { c: s.code, n: s.n, s: s.step, v: s.hash } })); }
  close() { if (this.mine) this.announce(null); for (const l of this.links) l.leave(); this.links.clear(); }
}
class HostedLink implements Link {
  readonly kind = 'hosted'; me = ''; private room: Room | null = null; private off: (() => void)[] = []; private mine: Record<string, unknown> = {}; private at = Date.now(); private raw: readonly RawPeer[] | null = null; private out: readonly PeerInfo[] | null = null; private known = new WeakMap<object, PeerInfo>(); private over = false; private down = 0; /** letzter Beitritt */ private tried = 0; private busy = false; /** Grund, den der eben betretene Raum schon meldete, während der Beitritt noch lief */ private late: { r: Room; code: string } | null = null; private ends: ((why: 'refused' | 'lost') => void)[] = [];
  constructor(private lobby: Room, private name: string) { }
  /** Beitreten und die eigene Kennung abwarten; sie steht erst in peers(), wenn die Plattform geantwortet hat */
  async start() {
    for (let i = 0; ; i++) { try { await this.enter(); break; } catch (e) { const f = FINAL.includes(codeOf(e)); if (f || i >= 2) { this.stop(); throw new Error(f ? 'refused' : 'lost'); } await sleep(WAIT.again); } }
    const t = Date.now(); while (!this.find()) { if (Date.now() - t > WAIT.me) { this.leave(); throw new Error('lost'); } await sleep(50); }
  }
  private async enter() {
    const p = Promise.resolve(this.lobby.join!(this.name)), r = await within(p, WAIT.join); if (!r) { p.then((x) => { if (this.room !== x) quiet(() => x?.leave?.()); }, () => { }); throw new Error('Raum antwortet nicht'); } if (this.over) { quiet(() => r.leave?.()); return; }
    this.room = r; this.late = null; this.tried = Date.now(); this.raw = this.out = null; const bad = (e: { code?: string }) => this.broken(r, codeOf(e)); for (const f of [() => r.onPeers?.(() => { this.out = null; }, bad), () => r.onConnection?.(() => { }, bad)]) try { const o = f(); if (typeof o === 'function') this.off.push(o); } catch (e) { console.warn('Raum', e); }
    quiet(() => r.presence!({ ...this.mine }));
  }
  private find(): boolean { if (this.me) return true; for (const r of [this.room, this.lobby]) for (const p of list(r)) if (p.sameTab === true && typeof p.peer === 'string') { this.me = p.peer; this.out = null; return true; } return false; }
  /** Raum oder Berechtigung verloren: vorübergehende Gründe führen zu neuem Beitritt */
  private broken(r: Room, code: string) { if (this.over || r !== this.room) return; if (this.busy) { this.late ??= { r, code }; return; } if (FINAL.includes(code)) { this.stop(code === 'not_permitted' ? 'refused' : 'lost'); return; } this.busy = true; void this.again(); }
  private async again() { this.quit(); for (let i = 0; i < 30 && !this.over; i++) { try { await this.enter(); const l = this.late as { r: Room; code: string } | null; if (!l) { this.busy = false; return; } /* der neue Raum ist auch schon zu Ende */ if (FINAL.includes(l.code)) { this.busy = false; this.stop(l.code === 'not_permitted' ? 'refused' : 'lost'); return; } this.quit(); } catch (e) { if (FINAL.includes(codeOf(e))) break; } await sleep(WAIT.again * Math.min(3, 1 + i / 4)); } this.busy = false; this.stop('lost'); }
  /** alten Raum loslassen */ private quit() { for (const f of this.off) try { f(); } catch { /* schon ab */ } this.off = []; this.room = null; this.late = null; }
  /** Die Plattform erneuert die Verbindung ab und zu: erst eine Lücke von 3 s zählt */ up() { if (this.over) return false; if (isOn(this.room)) { this.down = 0; return true; } this.down ||= Date.now(); const n = Date.now(); /* sie schafft es nicht: selbst neu beitreten, erst hinaus, dann hinein */ if (n - Math.max(this.down, this.tried) > WAIT.dead && this.room && !this.busy) { const r = this.room; this.busy = true; this.quit(); void within(Promise.resolve().then(() => r.leave?.()), WAIT.grace).catch(() => { }).then(() => this.again()); } return n - this.down < WAIT.grace; }
  onEnd(f: (why: 'refused' | 'lost') => void) { this.ends.push(f); }
  peers(): readonly PeerInfo[] {
    if (this.over) return []; const raw = this.room ? list(this.room) : this.raw ?? []; if (this.out && raw === this.raw) return this.out; this.raw = raw;
    // Nur Zuschauer der Seite, keine Werkzeuge; unveränderte Einträge bleiben dasselbe Objekt
    this.out = [{ id: this.me, me: true, data: this.mine, at: this.at }, ...raw.filter((p) => plain(p) && p.kind === 'viewer' && p.sameTab !== true && typeof p.peer === 'string' && p.peer !== this.me).map((p) => { let i = this.known.get(p); if (!i) this.known.set(p, (i = { id: p.peer as string, me: false, data: plain(p.presence) ? p.presence : {}, at: typeof p.updatedAt === 'number' ? p.updatedAt : Date.now() })); return i; })]; return this.out;
  }
  set(patch: Record<string, unknown | null>) { if (this.over) return; const d = { ...this.mine }; for (const k of Object.keys(patch)) if (patch[k] === null) delete d[k]; else d[k] = patch[k]; this.mine = d; this.at = Date.now(); this.out = null; const r = this.room; if (r) quiet(() => r.presence!(patch)); }
  leave() { const r = this.room; this.stop(); quiet(() => r?.leave?.()); }
  private stop(why?: 'refused' | 'lost') { if (this.over) return; this.over = true; for (const f of this.off) try { f(); } catch { /* schon ab */ } this.off = []; this.room = null; this.out = null; if (why) for (const f of this.ends) f(why); }
}
