import { Vector3 } from 'three';
import type { CrewCtx } from './ctx'; import { hidden, look, off, sees, type Job } from './jobs'; import type { PosFn } from '../ctx'; import { BODY } from '../../world/bodies'; import { clamp } from '../../core/math'; import { L } from '../../core/i18n';
/** Eigene Arbeit für die Etappen ab dem Saturn (docs/CREW.md 6.2), gebaut auf jobs.ts: mit dem Horcher zurückhören, die eigenen Posten prüfen, nach Hause senden */
type Txt = () => string; export interface Hear extends Partial<Omit<Job, 'step' | 'goal' | 'word' | 'text'>> { text: string; label: string; word: Txt; /** wie Source.voices */ voices: number; /** nach Fortschritt 0..1 */ strength: (k: number) => number; sec?: number }
const _z = new Vector3();
/** dieselbe Arbeit auch am Steuer, im Reiseflug, wenn der Ort durch die Scheibe zu sehen ist */ const helm = (c: CrewCtx, j: Job, pos: PosFn): Job => ({ ...j, id: j.id + '_p', at: 'pilot', nr: undefined, when: () => c.g.mode === 'cruise' && (!j.when || !!j.when()) && sees(c, pos()) });
/** Den Horcher auf etwas halten und hören, was dort klingt */
export function hear(c: CrewCtx, id: string, pos: PosFn, o: Hear): Job {
  const { voices, strength, sec = 8, label, text, ...rest } = o; let p = 0; const src = { pos, voices, get strength() { return strength(p); } };
  return { id, at: 'head', text, hint: L('Den Horcher auf den stärksten Ausschlag halten', 'Keep the Listener on the strongest reading'), goal: { kind: 'aim', id, pos, r: 0.13 }, bar: L('Horchen', 'Listening'), mark: { pos, label }, ...rest, when: () => !!pos() && (!rest.when || !!rest.when()), begin: () => { if (c.rx && !c.rx.on) c.rx.toggle(true); c.source(src); rest.begin?.(); }, end: () => { if (c.rx?.source === src) c.source(null); rest.end?.(); }, step: (dt) => (p = clamp(p + (off(c, pos()) < 0.2 ? dt : -dt * 0.3) / sec, 0, 1)) };
}
/** Auf eine Welt hören, an den Köpfen und im Reiseflug auch am Steuer. `near`: Ort, solange man noch dort ist */
export function lausche(c: CrewCtx, id: string, body: string, o: Hear & { near?: PosFn }): Job[] { const w = c.g.world, { near, ...h } = o, pos: PosFn = () => (w.ref.id === body ? (c.g.mode === 'cruise' ? _z : near?.() ?? null) : hidden(c, w.bodyPos(body)) ? null : w.bodyPos(body)); return [hear(c, id, pos, h), helm(c, hear(c, id, pos, h), pos)]; }
/** Etwas nach Darmstadt senden: im Reiseflug die Erde in der Mitte halten. Sie liegt fast immer achteraus, darum ist es Sache eines Kopfes; das Steuer bekommt es nur, wenn sie vor der Scheibe steht. Einmal genügt für alle */
export function senden(c: CrewCtx, what: string): Job[] {
  const w = c.g.world, pos: PosFn = () => (w.ref.id === 'earth' ? null : w.bodyPos('earth')); let sent = false; c.aside('gesendet', () => sent, () => { sent = true; });
  const mk = (id: string, at: 'head' | 'pilot'): Job => look(c, id, pos, L(`Nach Darmstadt senden: ${what}`, `Send to Darmstadt: ${what}`), { at, nr: at === 'head' ? [1] : undefined, sec: 7, r: 0.12, label: L('Erde', 'Earth'), hint: L('Die Erde in der Mitte halten', 'Keep Earth centred'), bar: L('Senden', 'Sending'), when: () => c.g.mode === 'cruise' && !sent && sees(c, pos()), done: () => { sent = true; }, word: () => { const m = Math.max(1, Math.round((pos()?.distanceTo(c.g.view.pos) ?? 0) / 1.79875e10)); return L(`Gesendet. In ${m} Minuten ist es in Darmstadt.`, `Sent. It will reach Darmstadt in ${m} minutes.`); } });
  return [mk('senden', 'head'), mk('senden_p', 'pilot')];
}
/** aufgestellte Posten außer auf der Erde, die ältesten zuerst */ export const posten = (c: CrewCtx): [string, string][] => Object.entries((c.flags.posts ?? {}) as Record<string, { body: string }>).filter(([, p]) => p?.body !== 'earth' && !!BODY[p?.body]).map(([id, p]) => [id, p.body]);
/** Die Horchposten, die diese Mannschaft aufgestellt hat: nachsehen, ob sie senden. Beim Heimflug tragen sie den Schlag weiter */
export function netz(c: CrewCtx, max = 3): Job[] { return posten(c).slice(-max).flatMap(([id, body], i) => lausche(c, 'netz_' + id, body, { nr: [i % 3], voices: 1, strength: (k) => 0.12 + 0.25 * k, sec: 6, label: BODY[body].name, text: L(`Den Horchposten prüfen: ${BODY[body].name}`, `Check the listening post: ${BODY[body].name}`), word: () => L(`${BODY[body].name}: Der Posten sendet.`, `${BODY[body].name}: the post is transmitting.`) })); }
