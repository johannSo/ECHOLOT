import type { Game } from '../core/game'; import type { Machine, MachineOpts } from '../game/machines'; import { L } from '../core/i18n';
/** Schürfer der Handlung und des freien Erkundens; Kennung = Körper. `near`: wacht von selbst auf, wenn man so nahe kommt (m) */
export const SCHUERFER: Record<string, Omit<MachineOpts, 'at'>> = {
  /** kann nicht mehr fahren, steht am Rückweg; das große `near` gibt LOT Zeit für seinen Satz */ moon: { id: 'moon', body: 'moon', need: 2, fixed: true, near: 34 },
  mars: { id: 'mars', body: 'mars', need: 3 },
  /** freies Erkunden (free.ts) */ callisto: { id: 'callisto', body: 'callisto', need: 3, near: true }, ganymede: { id: 'ganymede', body: 'ganymede', need: 3, near: true },
};
/** Maschine bestellen. Eine schon gespeicherte steht wieder da, wo sie stand */
export function schuerfer(g: Game, id: string, at: MachineOpts['at'] = () => null, o: Partial<MachineOpts> = {}): Machine | null { return g.get('machines')?.spawn({ ...SCHUERFER[id], at, ...o }) ?? null; }
/** Nach dem Laden: alles, was der Spielstand kennt, steht wieder im Gelände (abgeschaltete als Wrack) */
export function schuerferBack(g: Game, saved: Record<string, unknown> | undefined) { for (const id in saved) if (SCHUERFER[id]) schuerfer(g, id); }
/** Satz zur Phase für die Tastenzeile; steht der Trichter offen, aber außer Reichweite des Strahls, zuerst näher heran */
export const duelHint = (g: Game, m: Machine) => (g.crew ? g.crew.brawl.hint(m) : m.open && !m.rolling && m.horn().distanceTo(g.get('eva').eye) > 8 ? L('Bis auf 8 m heran, der Trichter ist offen', 'Get within 8 m, the horn is open') : m.hint);
