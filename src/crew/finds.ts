import { Quaternion, Vector3 } from 'three';
import type { CrewGame, FindsApi, FindId, Pose } from './types'; import type { Source } from '../game/receiver'; import type { ScanPoint } from '../game/scan'; import { BODY } from '../world/bodies'; import { L } from '../core/i18n';
/** Funde in der Reihenfolge der Handlung: wohin die Köpfe sehen und was alle danach lesen (docs/CREW.md 5.7) */
export const FINDS: Readonly<Record<FindId, { body: string; text: string }>> = {
  find_erde: { body: 'earth', text: L('Die Polarlichter der Erde senden, stärker als jeder Radiosender. Am Boden merkt man nichts davon, die Lufthülle hält es ab.', "Earth's auroras transmit, more strongly than any radio station. On the ground you never notice, because the upper atmosphere blocks it.") },
  find_sonne: { body: 'sun', text: L('Das Radiorauschen der Sonne wurde 1942 entdeckt. Man hielt es zuerst für einen Störsender.', "The Sun's radio noise was discovered in 1942. At first it was taken for enemy jamming.") },
  find_luecke: { body: 'earth', text: L('Erde und Mond. In die Lücke dazwischen passen im Mittel alle anderen Planeten, nebeneinander. Knapp.', 'Earth and the Moon. On average, all the other planets would fit into the gap between them, side by side. Just about.') },
  find_jupiter: { body: 'jupiter', text: L('Jupiters Radioausbrüche wurden 1955 zufällig entdeckt. Der Mond Io löst viele davon aus.', "Jupiter's radio bursts were discovered by accident in 1955. Many of them are set off by its moon Io.") },
  find_saturn: { body: 'saturn', text: L('Saturns Radiotakt sollte verraten, wie lang ein Tag dort dauert. Dann änderte sich der Takt. Der Tag nicht.', "Saturn's radio pulse was supposed to tell us how long a day lasts there. Then the pulse changed. The day didn't.") },
  find_uranus: { body: 'uranus', text: L('William Herschel fand Uranus 1781 von seinem Garten aus. Er hielt ihn für einen Kometen.', 'William Herschel found Uranus in 1781, from his garden. He took it for a comet.') },
  find_neptun: { body: 'neptune', text: L('Neptun wurde 1846 erst berechnet und dann gesehen. Seitdem hat er die Sonne noch keine zwei Mal umrundet.', "In 1846, Neptune was calculated first and seen afterwards. It hasn't been round the Sun twice since.") },
};
const ORDER = Object.keys(FINDS) as FindId[]; /** s Strahl für einen; Winkel, bis zu dem der Strahl eines Mitspielers dazuzählt (rad): Sein Blick kommt 0,3 s verspätet, und das Schiff dreht sich */ const NEED = 2, NEAR = 0.25;
/** Funde im Reiseflug: Köpfe hören sie leise, der Pilot sieht, wer freie Sicht braucht, die Strahlen aller zählen zusammen, den Satz lesen alle. Gemerkt wird ein Fund wie jede Messung (scan.done), damit gehört er auch Nachzüglern und dem Spielstand */
export class Finds implements FindsApi {
  name = 'finds'; current: FindId | null = null; /** gemeinsamer Füllstand 0..1 */ fill = 0; private left = 0; private res: ((ok: boolean) => void) | null = null; private words: { id: FindId; t: number }[] = []; private calm = 0; private rx = false; private busy = 0; private told: Set<FindId> | null = null; private set = new Set<FindId>(); private n = -1; private claimed = false; private wait = 0;
  constructor(readonly g: CrewGame) { }
  init() { this.g.events.on('story', () => this.stop()); }
  get found(): ReadonlySet<FindId> { const D = this.g.get('scan')?.done as Set<string> | undefined; if (D && D.size !== this.n) { this.n = D.size; this.set = new Set(ORDER.filter((i) => D.has(i))); } return this.set; }
  /** wahrer Ort des Ziels */ at(id = this.current): Vector3 | null { if (!id) return null; const w = this.g.world, b = FINDS[id].body; return w.ref.id === b ? _p.set(0, 0, 0) : _p.copy(w.bodyPos(b)); }
  start(id: FindId, seconds: number): Promise<boolean> {
    const g = this.g, C = g.crew; if (this.found.has(id)) return Promise.resolve(true); if (C.fast) return Promise.resolve(false); this.stop(); this.current = id; this.fill = 0; this.left = seconds; this.claimed = false; const pos = () => this.at(id);
    const src: Source = { pos, voices: 1, strength: 0.75, tone: true }; if (g.get('receiver')) g.get('receiver').extra = src; C.heads.target(pos, L('Unbekanntes Signal', 'Unknown signal')); const b = BODY[FINDS[id].body]; const p: ScanPoint = { id, pos, radius: b.R, range: 1e14, label: L('Unbekanntes Signal', 'Unknown signal'), log: '', enabled: () => C.heads.on && !!C.heads.head && C.heads.sees(this.at(id)!, C.heads.head), beam: () => { }, fill: () => this.fill }; g.get('scan')?.add(p);
    return new Promise((r) => (this.res = r));
  }
  stop(): void { this.end(false); }
  private end(ok: boolean) { const id = this.current; if (!id) return; const g = this.g, R = g.get('receiver'); this.current = null; if (R) { R.extra = null; if (this.rx && R.on) R.toggle(false); } this.rx = false; g.get('scan')?.remove(id); g.crew.heads.target(null); if (this.claimed && !ok) g.crew.unclaim(id); const r = this.res; this.res = null; r?.(ok); }

  update(dt: number) {
    if (dt <= 0) return; const g = this.g, C = g.crew, sc = g.get('scan'); this.speak(dt); const id = this.current; if (!id) { this.roam(dt); return; }
    if (g.mode !== 'cruise' && g.mode !== 'flight') { this.end(false); return; } if (sc?.done.has(id)) { this.end(true); return; }
    const R = g.get('receiver'); if (C.heads.on && R && !R.on && !this.rx) { this.rx = true; R.toggle(true); } /* der Kopf hört von selbst hin; wer den Horcher ausschaltet, behält recht */
    const rate = this.beams(); this.fill = Math.min(1, this.fill + (dt * rate) / NEED); this.busy = rate > 0 ? 1.5 : this.busy - dt; this.left -= dt; if (this.fill >= 1 && !this.claimed) { this.claimed = true; this.wait = 0; C.claim(id); }
    if (C.host && !C.fast) { const m = C.met(id); if (m) C.settle(id, m); } if ((this.claimed || C.claims(id).length > 0) && (C.rec(id) || (this.claimed && (this.wait += dt) > 3 /* der Host sucht nicht mehr mit: dann erfährt er es wie jede Messung */))) { sc?.done.add(id); g.events.emit('scanned', { id, life: false }); this.end(true); return; } if (this.left <= 0 && this.busy <= 0 && !this.claimed) this.end(false);
  }
  /** Strahlen, die gerade darauf liegen, mit geschenkter Kraft */
  private beams(): number { const g = this.g, C = g.crew, p = _q.copy(this.at()!), sc = g.get('scan'); let r = 0; for (const m of C.members) { if (m.lost || m.body || m.station === 'pilot') continue; if (m.me) { if (sc?.active && sc.current?.id === this.current) r += C.heads.boost('beam'); continue; } if (!C.figure(m.slot)?.scanning || !C.heads.pose(m.slot, _o)) continue; if (_f.set(0, 0, -1).applyQuaternion(_o.quat).angleTo(_d.copy(p).sub(_o.pos)) < NEAR) r += C.heads.boost('beam', m.slot); } return r; }
  /** Sätze zu neuen Funden, sobald niemand spricht. Was schon im Spielstand steht, wird nicht vorgelesen */
  private speak(dt: number) {
    const g = this.g, C = g.crew, S = g.get('story'), F = this.found; if (!S?.running && !S?.done) { this.told = null; return; } if (!this.told || C.fast) { this.told = new Set(F); this.words.length = 0; return; } if (F.size !== this.told.size) for (const id of F) if (!this.told.has(id)) { this.told.add(id); this.words.push({ id, t: g.time }); const log = g.get('log'); if (log?.entry(id)) log.unlock(id); }
    this.calm = S.radio?.busy || C.quiet ? 0 : this.calm + dt; const w = this.words[0]; if (!w || (this.calm < 0.4 && g.time - w.t < 25)) return; this.words.shift(); this.calm = -4; g.get('ui')?.notify?.(L(`Fund ${F.size} von ${ORDER.length}. ${FINDS[w.id].text}`, `Find ${F.size} of ${ORDER.length}. ${FINDS[w.id].text}`));
  }
  private quiet = 0;
  /** Freies Erkunden: Was unterwegs übersehen wurde, meldet sich auf der nächsten Reise wieder. Jeder Rechner kommt auf denselben Fund, denn alle kennen dieselben und fliegen denselben Flug */
  private roam(dt: number) { const g = this.g, S = g.get('story'), c = g.get('cruise'); if (!S?.done || g.mode !== 'cruise' || !c?.active || g.crew.n < 2) { this.quiet = 0; return; } this.quiet = S.radio?.busy ? 0 : this.quiet + dt; const left = c.duration * (1 - c.progress) - 2; if (this.quiet < 3 || c.progress < 0.08 || left < 6) return; const id = ORDER.find((i) => !this.found.has(i) && FINDS[i].body !== c.target?.body); this.quiet = -1e9; if (id) void this.start(id, Math.min(14, left)); }
  /** Gespräch, 9 s je Fund und 9 s Luft */ cruiseSeconds(ids: string[], finds: number): number { return ids.reduce((a, i) => a + this.g.crew.radio.length(i) + 0.75, 0) + 9 * finds + 9; }
}
const _p = new Vector3(), _q = new Vector3(), _f = new Vector3(), _d = new Vector3(), _o: Pose = { pos: new Vector3(), quat: new Quaternion() };
