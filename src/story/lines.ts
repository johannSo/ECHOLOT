import RAW from './lines.json'; import { L } from '../core/i18n'; import type { Who } from '../crew/types';
/** Funk und Bordstimme in der gewählten Sprache; Quelle der Wahrheit für Stimme und Untertitel ist lines.json (text = deutsch, en = englisch) */
export interface Line { id: string; who: 'falk' | 'lot' | 'johanna'; text: string }
/** Zeile, die es nur im gemeinsamen Spiel gibt (docs/CREW.md 8.3): for = Zeile, die sie ersetzt; to, not = nur für diese Person, für alle außer ihr; enVoice = vorhandene englische Aufnahme */
export interface CrewLine extends Line { for?: string; to?: Who; not?: Who; enVoice?: string }
interface Raw { id: string; who: string; text: string; en: string; crew?: number; for?: string; to?: string; not?: string; enVoice?: string }
const ALL = RAW as Raw[], line = (l: Raw) => ({ id: l.id, who: l.who, text: L(l.text, l.en) }) as Line;
/** alle Zeilen des Alleinspiels, ohne die der Mannschaft */ const LINES: Line[] = ALL.filter((l) => !l.crew).map(line);
export default LINES;
export const CREW_LINES: CrewLine[] = ALL.filter((l) => l.crew).map((l) => ({ ...line(l), for: l.for, to: l.to as Who | undefined, not: l.not as Who | undefined, enVoice: l.enVoice }));
/** alle Kennungen in der Reihenfolge der Datei: Index im Netz (`l`, Zustandskarte), neue Zeilen nur hinten */ export const LINE_IDS: readonly string[] = ALL.map((l) => l.id);
