import type { Game, GameSystem } from '../core/game';
import RAW, { CREW_LOG } from './log'; import { WHO, type Who } from '../crew/types'; const CREW = new Map(CREW_LOG.map((e) => [e.id, e]));
/** Einträge, die zu einer Figur gehören: nur mit ihr an Bord */ const OF = /^(?:pers|brief)_(mika|robin|kim|sascha)$/;
/** Logbuch: Einträge aus log.json; freigeschaltet durch Messstrahl und Handlung. */
export interface LogEntry { id: string; title: string; place: string; /** welt | ort | leben | technik | person | wissen */ kind: string; text: string; facts: string[]; source: string; /** true = im Spiel erfunden */ fiction?: boolean }
export class Logbook implements GameSystem {
  name = 'log'; private map = new Map((RAW as LogEntry[]).map((e) => [e.id, e])); private open = new Map<string, number>(); private n = 0; /** zuletzt freigeschaltet */ last: string | null = null;
  constructor(private g: Game) {
    const e = g.events, aboard = () => g.crew!.members.filter((m) => m.picked && !m.lost).map((m) => m.who); /* wer an Bord ist, steht im Heft, sobald Licht ist (docs/CREW.md 8.4) */ e.on('story', (p: any) => { if (g.crew && p?.stage !== 'boot') for (const w of WHO) if (aboard().includes(w)) this.unlock('pers_' + w, w !== g.crew.my.who); });
    e.on('say', (p: any) => { const w = g.crew ? ({ m10_r2: 'robin', m10_k: 'kim', m10_s: 'sascha' } as Record<string, Who>)[p?.id] : undefined; if (w) this.unlock('brief_' + w); });
  }
  /** Alles, was es zu finden gibt. In der Mannschaft kommen die Einträge der Figuren an Bord dazu, und zwei Texte sind andere */
  get entries(): LogEntry[] { const C = this.g.crew; if (!C) return RAW as LogEntry[]; const mine = CREW_LOG.filter((e) => { const w = OF.exec(e.id)?.[1] as Who | undefined; return w && (this.open.has(e.id) || !!C.who(w)); }); return [...(RAW as LogEntry[]).map((e) => CREW.get(e.id) ?? e), ...mine]; }
  /** Einträge der Mannschaft kennt nur das gemeinsame Spiel */ entry(id: string) { return (this.g.crew ? CREW.get(id) : undefined) ?? this.map.get(id); } has(id: string) { return this.open.has(id); } get count() { return this.open.size; }
  /** Reihenfolge des Freischaltens */ order(id: string) { return this.open.get(id) ?? -1; } list() { return [...this.open.keys()]; }
  restore(ids: string[]) { this.open.clear(); this.n = 0; for (const i of ids) if (this.entry(i)) this.open.set(i, this.n++); }
  unlock(id: string, still = false): boolean { const e = this.entry(id); if (!e) { console.warn('Logbucheintrag fehlt', id); return false; } if (this.open.has(id)) return false; this.open.set(id, this.n++); if (still) return true; this.last = id; this.g.get('ui')?.notify?.(e.title, 'log'); this.g.events.emit('log', { id, title: e.title, first: true }); return true; }
}
