import RAW from './log.json'; import CREW_RAW from './crew/log.json'; import { L } from '../core/i18n'; import type { LogEntry } from './logbook';
/** Logbucheinträge in der gewählten Sprache; Quelle der Wahrheit ist log.json (Felder oben = deutsch, en = englisch) */
type Raw = LogEntry & { en: Pick<LogEntry, 'title' | 'place' | 'text' | 'facts' | 'source'> }; const pick = (a: Raw[]): LogEntry[] => a.map(({ en, ...de }) => L(de, { ...de, ...en })), LOG = pick(RAW as Raw[]);
export default LOG;
/** nur im gemeinsamen Spiel (docs/CREW.md 8.4): neue Einträge und, bei gleicher Kennung, Ersatz für den Text des Alleinspiels. Zählt nicht zur Gesamtzahl allein */ export const CREW_LOG: LogEntry[] = pick(CREW_RAW as unknown as Raw[]);
