import { Vector3 } from 'three';
import type { CrewGame, Member, RopesApi, StormPacket } from './types'; import { STATES, STORM, type Storm } from '../game/storm'; import type { Goal } from '../story/ctx'; import { damp } from '../core/math'; import { L } from '../core/i18n';
/** Zahlen der knarrenden Seile (s, m) */
export const ROPE = { /** erstes Knarren nach Ankunft der Front, Ruhe bis zum nächsten, danach fängt keins mehr an */ first: 1.2, rest: 0.9, last: 9.5, /** so lange hält es noch; ist niemand in der Nähe, dazu der Weg im Laufschritt */ hold: 4, near: 5, run: 2.6, most: 9.5, /** hält jemand den Mast fest */ foot: 1.5, /** Nachfrist für die Leitung; für den, der schon zieht */ late: 0.4, pull: 1, /** so viele verpasste, dann fällt der Mast */ missed: 2 } as const;
/** Knarrende Seile am Mast auf Titan (docs/CREW.md 4, 6.2). Der Host führt die Uhr des Sturms, sagt, welches Seil knarrt, und ob der Mast fällt; wer zieht, meldet `seil_<i>` (story/crew/m7.ts). Wind und Schwanken rechnet jeder aus derselben Uhr */
export class Ropes implements RopesApi {
  name = 'ropes'; /** knarrendes Seil, Rest in s, volle Zeit, verpasst */ private i: number | null = null; private left = 0; private full: number = ROPE.hold; private missed = 0; /** frühestens dann das nächste (s nach der Front); so viele haben schon geknarrt */ private next = 0; private count = 0; private used = new Set<number>(); private odd = 0; private tick = 0; private shown = ''; private on = false; private readonly shake = [0, 0, 0];
  constructor(readonly g: CrewGame) { }
  private get S(): Storm { return this.g.get('storm'); } creak(): number | null { return this.i; } /** Host: Seil i ist nachgezogen */ tighten(i: number): void { if (this.i !== i || !this.g.crew.host) return; this.quiet(true); }
  /** Seil gibt Ruhe */ private quiet(held: boolean) { const p = this.i === null ? null : this.S.anchors[this.i], E = this.g.get('eva'); this.i = null; this.next = this.S.since + ROPE.rest; if (!held) this.S.jerk(1); if (p && this.g.mode === 'eva' && (!held || E.pos.distanceTo(p) < 5)) this.g.crew.sound.crew(held ? 'repair_hit' : 'repair_miss'); }
  /** wie sehr Seil k gerade schlägt, 0..1 */ stir(k: number) { return this.shake[k]; }

  // ---------- Uhr und Sturz, aus game/storm.ts ----------
  begin() { this.i = null; this.left = this.missed = this.next = this.odd = this.count = 0; this.used.clear(); this.shake.fill(0); this.items(true); }
  /** Zeit des Hosts übernehmen; false = ich führe sie selbst */
  sync(M: Storm, dt: number): boolean {
    const C = this.g.crew; if (C.host) return false; const p = C.feed('storm'); if (!p || p.phase === 'aus') return false; M.time(C.now() - p.t); if (p.creak !== this.i) { if (this.i !== null) this.quiet(p.missed <= this.missed); this.i = p.creak; this.full = Math.max(0.5, p.creakT); this.left = p.creakT; if (p.creak !== null) this.start(); } else if (this.i !== null) this.left = Math.max(0, this.left - dt); this.missed = p.missed;
    if ((p.state === 1 || p.state === 2) && !M.toppled) { M.topple({ loose: p.loose, fall: p.fall, lean: p.lean, down: p.state === 2 }); this.i = null; } /* wer später kam, übernimmt, was schon sitzt */ const down = p.state === 1 || p.state === 2, same = p.loose === M.loose && down === M.fallen && p.fixed.every((x, k) => x === M.fixed[k]); this.odd = same ? 0 : this.odd + dt; if (this.odd > 1.5) { this.odd = 0; p.fixed.forEach((x, k) => { M.fixed[k] = x; }); M.loose = p.loose; if (M.fallen && !down) M.stand(); /* fiel nur hier, während die Leitung weg war */ } return true;
  }
  /** Host: a = s nach Ankunft der Front */
  rule(M: Storm, a: number, dt: number) {
    const C = this.g.crew; if (M.fallen || M.toppled || a < 0 || !M.fixed.every(Boolean)) { this.i = null; return; }
    if (this.i === null) { if (this.count < C.scale.ropes && a > Math.max(ROPE.first, this.next) && a < ROPE.last && C.anyOut()) this.pick(M); return; }
    /* bleiben gerade Pakete aus, zählt niemand: der andere zieht vielleicht schon */ if (C.members.some((m) => !m.me && m.body && !m.lost && m.gap > 1)) return; this.left -= dt; const at = M.anchors[this.i], pulls = C.members.some((m) => m.body && m.body.pos.distanceTo(at) < 3.4 && this.holds(m)); if (this.left > -(pulls ? ROPE.pull : ROPE.late)) return;
    const i = this.i; this.missed++; this.quiet(false); if (this.missed >= ROPE.missed && this.g.settings.resist !== 'ruhig') { M.fixed[i] = false; M.topple(); }
  }
  private holds(m: Member) { return m.me ? this.g.get('interact').progress > 0 : !!this.g.crew.figure(m.slot)?.hold; }
  /** erst da, wo jemand in der Nähe steht; keins zweimal, solange noch andere übrig sind */
  private pick(M: Storm) { const C = this.g.crew, d = M.anchors.map((p) => Math.min(...C.active.map((m) => (m.body ? m.body.pos.distanceTo(p) : 1e3)))); if (this.used.size > 2) this.used.clear(); let b = -1, bs = 1e9; d.forEach((x, k) => { const s = (this.used.has(k) ? 100 : 0) + (x < 14 ? 0 : x) + 8 * Math.random(); if (s < bs) { bs = s; b = k; } }); this.used.add(b); this.i = b; this.left = this.full = Math.min(ROPE.most, ROPE.hold + Math.max(0, d[b] - ROPE.near) / ROPE.run) + (this.steady ? ROPE.foot : 0); this.start(); }
  private start() { this.tick = 0; this.count++; }
  private foot(): Vector3 { const M = this.S; return _f.copy(M.mast).addScaledVector(_u.copy(M.mast).normalize(), 0.9); }
  /** jemand hält den Mast am Fuß fest: Er schwankt halb so viel */ get steady(): boolean { const M = this.S; return M.anchors.length > 0 && !M.fallen && this.g.crew.members.some((m) => m.body && m.body.pos.distanceTo(M.mast) < 3.4 && this.holds(m) && (!m.me || this.g.get('interact').current?.id === 'mast_halten')); }
  /** so viele ziehen am liegenden Mast; zusammen geht es schneller */ get hands(): number { const M = this.S; return Math.max(1, this.g.crew.members.filter((m) => m.body && m.body.pos.distanceTo(M.mast) < 4.4 && (m.me || this.holds(m))).length); }

  // ---------- Für die Handlung (story/crew/m7.ts) ----------
  private get ready() { const M = this.S; return this.g.crew.n > 1 && !M.fallen && !M.toppled && (M.phase === 'zieht auf' || M.phase === 'da') && M.fixed.every(Boolean); }
  /** mein Platz: das Seil, dessen Anker ich gesetzt habe; wer keinen hat, ein freies; ist keins mehr frei, der Fuß des Masts (3) */
  private post(): number { const C = this.g.crew, out = C.members.filter((m) => m.body && !m.away && !m.lost), of: (number | null)[] = [null, null, null]; const has = new Set<number>(); for (let k = 0; k < 3; k++) { const s = C.rec('anker_' + k)?.slot; if (s !== undefined && !has.has(s) && out.some((m) => m.slot === s)) { of[k] = s; has.add(s); } } for (const m of out) if (!has.has(m.slot)) { const k = of.indexOf(null); if (k < 0) break; of[k] = m.slot; has.add(m.slot); } const k = of.indexOf(C.me); return k < 0 ? 3 : k; }
  goal(): Goal | null { return this.ready ? this.goals[this.post()] : null; }
  private goals: Goal[] = [...[0, 1, 2].map((i): Goal => ({ kind: 'walk', pos: () => this.S.anchors[i] ?? null, r: 2.4, close: true })), { kind: 'use', id: 'mast_halten', pos: () => this.foot(), r: 2.6, close: true }];
  text(): string | null { return !this.ready ? null : this.post() === 3 ? L('Den Mast am Fuß festhalten: Er schwankt nur halb so viel', 'Hold the foot of the mast: it sways only half as much') : L('An deinem Seil bleiben und hinhören', 'Stay by your rope and listen'); }
  hint(): string | null { if (!this.ready) return null; const F = this.g.input.onPad ? 'A' : 'F'; return this.i !== null ? L(`${F}  am knarrenden Seil halten`, `${F}  hold at the creaking rope`) : this.post() === 3 ? L(`${F}  gedrückt halten`, `${F}  keep holding`) : L(`Wenn es knarrt: hin und ${F} halten`, `When it creaks: go there and hold ${F}`); }

  // ---------- Je Bild ----------
  private items(on: boolean) {
    if (on === this.on) return; this.on = on; const it = this.g.get('interact'); if (!on) { it?.remove('mast_halten'); return; } it?.add({ id: 'mast_halten', radius: 2.8, hold: 1e4, anywhere: true, modes: ['eva'], label: L('Mast festhalten', 'Hold the mast'), pos: () => this.foot(), enabled: () => this.ready && (this.S.phase === 'da' || this.S.left < 8), use: () => { } });
  }
  update(dt: number) {
    const g = this.g, C = g.crew, M = this.S; if (dt <= 0 || !M) return; if (M.phase === 'aus') { if (this.on) { this.items(false); this.i = null; this.shake.fill(0); this.sign(); } C.put('storm', null); return; }
    for (let k = 0; k < 3; k++) this.shake[k] = damp(this.shake[k], this.i === k ? 1 : 0, this.i === k ? 5 : 9, dt); if (this.i !== null && (this.tick -= dt) <= 0) { this.tick = 1 + 0.5 * Math.random(); if (M.anchors[this.i]) C.sound.crew('creak', M.anchors[this.i]); } this.sign();
    if (C.host) C.put('storm', this.packet(M));
  }
  private packet(M: Storm): StormPacket { return { phase: M.phase, fixed: [...M.fixed], loose: M.loose, state: STATES.indexOf(M.pose), t: Math.max(0, this.g.crew.now() - M.since), lean: Math.max(-4, Math.min(4, M.lean)), fall: M.falling, creak: this.i, missed: this.missed, creakT: Math.max(0, this.left) }; }
  /** die Zeit, die es noch hält, für alle draußen */
  private sign() { const g = this.g, ui = g.get('ui'), i = g.mode === 'eva' ? this.i : null, f = i === null ? 0 : Math.max(0, Math.min(1, this.left / this.full)), k = i === null ? '' : `${i}|${Math.round(f * 40)}`; if (k === this.shown) return; this.shown = k; ui?.prompt?.('mission', i === null ? null : L('Seil knarrt', 'Rope creaking'), i === null ? undefined : { progress: f }); }
}
const _f = new Vector3(), _u = new Vector3();
