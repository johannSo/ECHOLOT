import { Vector3 } from 'three';
import type { Game } from '../core/game'; import type { Machine } from '../game/machines'; import type { Story } from './story';
import { eastNorth, latLonToDir } from '../core/math'; import { L } from '../core/i18n'; import { duelHint, schuerfer } from './schuerfer';
/** Welten, auf denen nach dem Ende noch ein Schürfer umgeht: Abstand zum Landeplatz (m) und Richtung (Grad ab Nord) */
const WILD: Record<string, [number, number]> = { callisto: [72, 40], ganymede: [78, 215] };
/** Nach dem Ende: Horchposten auf den übrigen Welten (Auftrag und Vorschau macht posts.ts), dazu je ein Schürfer auf Kallisto und Ganymed und jeder, den man in der Handlung stehen ließ. Vorher ist davon nichts zu sehen */
export class FreeRoam {
  private m: Machine | null = null; private marked = ''; private fight = false; private readonly at = new Vector3();
  constructor(private g: Game, private s: Story) { }
  init() {
    const e = this.g.events, s = this.s, once = (id: string) => { if (!s.flags[id]) { s.flags[id] = 1; void s.radio.say(id); } };
    e.on('post', (p) => { if (!s.done) return; if (p.kind === 'start') once('free_b1'); else if (p.kind === 'placed' && this.g.get('posts').count >= this.g.get('posts').total) once('free_b2'); });
    e.on('touchdown', () => this.meet()); e.on('story', (p) => { if (p.step === 'free') this.meet(); else this.leave(); }); e.on('ref', () => this.leave());
    e.on('machine', (p) => { if (s.done && p.kind === 'off' && p.id === this.m?.id) this.g.get('ui')?.notify?.(L('Der Schürfer ist abgeschaltet.', 'The prospector is shut down.')); });
  }
  /** Schiff steht: Maschine in Sichtweite, aber in Ruhe. Wer weit entfernt neu landet, trifft sie dort wieder; ein Wrack bleibt, wo es ist */
  private meet() {
    const g = this.g, s = g.ship, id = g.world.ref.id, W = WILD[id], M = g.get('machines'); if (!M || !this.s.done || !s.landed) return; if (!W) { /* auf dem Mond kann noch eine stehen, an der man vorbeigegangen ist */ const m = M.get(id); this.m = m && !m.off ? m : null; return; } const k = this.s.flags.machines?.[id];
    if (k && !k.off && latLonToDir(k.home[0], k.home[1], _a).angleTo(s.pos) * g.world.ref.R > 1200) { M.remove(id); delete this.s.flags.machines[id]; }
    const u = _a.copy(s.pos).normalize(), { east, north } = eastNorth(u), a = (W[1] * Math.PI) / 180; this.at.copy(s.pos).addScaledVector(north, W[0] * Math.cos(a)).addScaledVector(east, W[0] * Math.sin(a)); this.m = schuerfer(g, id, () => (g.world.ref.id === id ? this.at : null));
  }
  private leave() { this.m = null; this.mark(''); this.end(); }
  private mark(k: string) { if (k === this.marked) return; this.marked = k; const m = this.m; this.g.get('ui')?.marker?.('schuerfer_frei', k && m ? { pos: () => (m.placed ? _p.copy(m.pos).addScaledVector(_u.copy(m.pos).normalize(), 1.9) : null), label: L('Schürfer', 'Prospector'), kind: 'poi', minDist: 7 } : null); }
  /** Kampf vorbei oder zu weit weg: das Angebot für den Posten kommt zurück */
  private end() { if (!this.fight) return; this.fight = false; this.s.setObjective(null); if (this.s.done && this.g.mode === 'eva') this.g.get('posts')?.offer?.(this.g.world.ref.id); }
  update(_dt: number) {
    const m = this.m; if (!m) return; const g = this.g, foot = g.mode === 'eva' && !!g.get('eva')?.active, d = foot ? m.pos.distanceTo(g.get('eva').pos) : 1e9; this.mark(!m.off && m.placed && foot && d < 600 ? 'an' : '');
    const on = foot && m.awake && !m.off && d < (this.fight ? 55 : 40); if (on === this.fight) return; if (!on) { this.end(); return; } /* die Vorschau des Postens stünde sonst vor der Maschine, und F stellte ihn mitten im Kampf auf */ this.fight = true; g.get('posts')?.placing?.cancel(); this.s.setObjective(L('Den Schürfer abschalten', 'Shut down the prospector'), () => duelHint(g, m));
  }
}
const _a = new Vector3(), _p = new Vector3(), _u = new Vector3();
