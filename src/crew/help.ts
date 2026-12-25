import { Vector3 } from 'three';
import type { CrewGame, HelpApi, Member, Slot } from './types'; import { css, h, show, txt } from '../ui/dom'; import { L } from '../core/i18n'; import { clamp, damp, smoothstep } from '../core/math';
/** Zeiten und Weiten (docs/CREW.md 5.5), s und m */ export const HELP = { near: 2.3, up: 0.6, share: 2, air: 3, wait: 25, /** umgeworfen, ohne Hilfe */ dazed: 3.2, low: 0.25, group: 60, machine: 25, come: 15, /** in dieser Weite lohnt das Warten auf Freunde */ hope: 400 } as const;
/* Ereignis `help`: [0, Dauer] ich liege · [1, Platz] ich helfe ihm auf. `air`: [Platz, Vorrat danach, 0 geteilt | 1 aufgeweckt] */
/** Füreinander da sein: aufhelfen, Luft teilen, jemanden ohne Luft wecken, zur Gruppe aufschließen. Jeder ändert nur die eigene Figur; der andere bekommt ein Ereignis und nimmt es an */
export class Help implements HelpApi {
  name = 'help'; private t = 0; /** liegt bis */ private lies = new Map<Slot, number>(); private out = false; private left = 0; private daze = 0; private wait = 0; private lastD = new Map<Slot, number>(); private come = ''; private comeT = 0; private hinted = false; private asked = false; private busy = false; private box: HTMLElement | null = null; private secs!: HTMLElement; private who!: HTMLElement; private shown = false; private standT = -1; private gave = -9;
  constructor(readonly g: CrewGame) { }
  get down() { return this.out; } fallen(slot: Slot) { const m = this.g.crew.members.find((x) => x.slot === slot); return m?.station === 'down' || (this.lies.get(slot) ?? 0) > this.t; }
  init() {
    const g = this.g, C = g.crew; C.onEvent((from, k, v) => this.heard(from, k, v)); const it = g.get('interact'); let best: Member | null = null; const pick = (f: (m: Member) => boolean, r: number) => { best = null; const e = g.get('eva'); if (!e?.active || e.locked || this.out || C.quiet || g.get('story')?.cine) return null; let d = r; for (const m of C.members) { if (m.me || m.lost || m.gap > 2 || !m.body || m.body.dive || !f(m)) continue; const l = this.at(m, _a).distanceTo(e.pos); if (l < d) { d = l; best = m; } } return best as Member | null; }, name = (m: Member | null) => m?.name ?? '';
    const add = (id: string, f: (m: Member) => boolean, hold: number, label: (n: string) => string, use: (m: Member) => void) => { let m: Member | null = null; it?.add({ id, pos: () => { m = pick(f, HELP.near + 0.4); return m ? this.at(m, _b).addScaledVector(m.body!.up, 0.5) : null; }, radius: HELP.near + 0.6, hold, label: () => label(name(m)), modes: ['eva'], use: () => { if (m) use(m); } }); };
    add('hilfe_luft', (m) => m.station === 'down' && C.my.o2 > 0.03, HELP.air, (n) => L(`${n} Luft geben`, `Give ${n} air`), (m) => { const e = g.get('eva'), q = e.o2 / 3; e.o2 -= q; C.event('air', m.slot, q, 1); void e.playClip('kneel_scan_out'); });
    add('hilfe_auf', (m) => m.station !== 'down' && this.fallen(m.slot), HELP.up, (n) => L(`${n} aufhelfen`, `Help ${n} up`), (m) => { C.event('help', 1, m.slot); this.lies.delete(m.slot); });
    add('hilfe_teilen', (m) => m.station !== 'down' && !this.fallen(m.slot) && m.o2 < HELP.low && C.my.o2 > m.o2 + 0.08 && this.t - this.gave > 3, HELP.share, (n) => L(`Luft mit ${n} teilen`, `Share air with ${n}`), (m) => { const e = g.get('eva'), q = (e.o2 + m.o2) / 2; e.o2 = q; this.gave = this.t; C.event('air', m.slot, q, 0); });
    const ui = g.get('ui'); if (typeof document === 'undefined' || !ui?.hudEl?.prepend) return; this.secs = h('b'); this.who = h('span'); this.box = h('div', { class: 'pdown' }, h('div', { class: 'in' }, this.who, this.secs)); ui.hudEl.prepend(this.box);
  }
  private at(m: Member, o: Vector3) { return o.copy(m.body!.pos); }
  private heard(from: Slot, kind: string, v: number[]) {
    const g = this.g, C = g.crew, e = g.get('eva'), m = C.members.find((x) => x.slot === from); if (!m || (kind !== 'help' && kind !== 'air')) return; const near = m.me || (m.body && C.my.body && m.body.pos.distanceTo(C.my.body.pos) < 12);
    if (kind === 'help') { if (v[0] === 0) { if (v.length === 2) this.lies.set(from, this.t + clamp(v[1], 0, 6)); } else if (v[0] === 1) { this.lies.delete(v[1] as Slot); if (v[1] === C.me && !m.me && near && this.daze > 0) { this.daze = 1e-6; g.crew.sound.crew('help'); } } return; }
    if (v.length !== 3 || !near) return; if (m.me) { g.crew.sound.crew('air'); return; } if (v[0] !== C.me || !e?.active) return; const q = clamp(v[1], 0, 1); g.crew.sound.crew('air');
    if (v[2] === 1) { if (!this.out) return; e.o2 = Math.max(e.o2, Math.min(q, 0.34)); this.wake(); g.get('ui')?.notify?.(L(`${m.name} hat dir Luft gegeben.`, `${m.name} gave you some air.`)); } else if (q > e.o2) { e.o2 = Math.min(q, (e.o2 + 1) / 2 + 0.02); g.get('ui')?.notify?.(L(`${m.name} teilt die Luft mit dir.`, `${m.name} is sharing air with you.`)); }
  }

  // ---------- Selbst am Boden ----------
  fall(): boolean {
    const g = this.g, C = g.crew, e = g.get('eva'); if (this.out || !e?.active) return this.out; const hope = C.active.some((m) => !m.me && m.body && !m.body.dive && m.station !== 'down' && m.body.pos.distanceTo(e.pos) < HELP.hope); if (!hope || C.quiet || g.get('story')?.recovering) return false;
    this.out = true; this.left = HELP.wait; this.daze = 0; this.come = ''; this.lastD.clear(); e.locked = true; C.my.station = 'down'; this.aim(e); return true;
  }
  private aim(e: any) { const p0 = e.pitch; void e.tween(0.9, (k: number) => { if (this.out || this.daze > 0) e.pitch = p0 + (0.42 - p0) * smoothstep(0, 1, k); }); }
  /** Von den Füßen gerissen (Ring des Schürfers): auf den Rücken, bis man selbst hochkommt oder jemand hilft */
  private hit() { const g = this.g, e = g.get('eva'); this.daze = HELP.dazed; e.locked = true; g.crew.event('help', 0, HELP.dazed); this.aim(e); }
  private wake() { const e = this.g.get('eva'), C = this.g.crew; this.out = false; this.daze = 0; if (C.my.station === 'down') C.my.station = 'none'; if (e) e.locked = false; }
  private mine(dt: number) {
    const g = this.g, C = g.crew, e = g.get('eva'); if (!e) return; const on = g.mode === 'eva' && e.active;
    if (!on && (this.out || this.daze > 0)) { this.out = false; this.daze = 0; e.locked = false; if (C.my.station === 'down') C.my.station = 'none'; }
    if (this.daze > 0) { this.daze -= dt; e.locked = true; if (this.daze <= 0) { this.daze = 0; e.locked = false; } }
    if (this.out) {
      e.locked = true; C.my.station = 'down'; this.left -= dt; let near: Member | null = null, nd = HELP.come as number; for (const m of C.members) { if (m.me || m.lost || !m.body || m.body.dive || m.station === 'down') continue; const d = m.body.pos.distanceTo(e.pos), was = this.lastD.get(m.slot) ?? d; this.lastD.set(m.slot, was + (d - was) * (1 - Math.exp(-2 * dt))); if (d < nd && (d < 3 || was - d > 0.12)) { nd = d; near = m; } } if (near) { this.come = near.name; this.comeT = 1.5; } else if ((this.comeT -= dt) < 0) this.come = '';
      /* selbst entscheiden, nicht warten zu wollen */ const give = g.input.held('interact') > 0.3 && !g.get('ui')?.menuOpen; this.wait = give ? this.wait + dt : 0; const gone = !C.active.some((m) => !m.me && m.body && !m.body.dive && m.station !== 'down'); if (this.left <= 0 || this.wait > 1.5 || gone) { this.wait = 0; this.out = false; C.my.station = 'none'; e.locked = false; void e.rescue(); } else if (e.o2 > 0.2) this.wake(); /* neben dem Schiff füllt sich der Anzug von selbst */
    }
    const w = this.out || this.daze > 0 ? 1 : 0; e.lie = damp(e.lie, w, w ? 4.2 : 3.4, dt); if (!w && e.lie < 0.01) e.lie = 0;
  }
  /** Bild dazu: Rand wird dunkel und atmet mit, Sekunden, wer kommt */
  private paint() {
    const ui = this.g.get('ui'), on = this.out; if (on !== this.shown) { this.shown = on; if (this.box) show(this.box, on); } ui?.prompt?.('liegen', on ? L('Von LOT zurückholen lassen', 'Let LOT bring you back') : null, on ? { key: 'F', progress: this.wait / 1.5 } : undefined); if (!on || !this.box) return;
    txt(this.who, this.come ? L(`${this.come} kommt`, `${this.come} is coming`) : L('Keine Luft. Warte auf die anderen', 'Out of air. Waiting for the others')); txt(this.secs, `${Math.max(0, Math.ceil(this.left))} s`); const e = this.g.get('eva'); css(this.box, '--b', (0.5 + 0.5 * Math.sin((e?.breathPhase ?? 0) * 6.283)).toFixed(2));
  }

  // ---------- Zur Gruppe ----------
  private others(): Member[] { const g = this.g, wet = g.mode === 'dive'; return g.crew.members.filter((m) => !m.me && !m.lost && !m.away && m.gap < 2 && !!m.body && m.body.dive === wet && m.station !== 'down'); }
  private can(): Member | null {
    const g = this.g, e = g.get('eva'), D = g.get('dive'), wet = g.mode === 'dive'; if (this.busy || this.out || this.daze > 0 || g.crew.quiet || g.get('story')?.cine || g.get('story')?.recovering || g.get('ui')?.menuOpen) return null; if (wet ? !D?.active || D.locked || D.phase !== 'water' : g.mode !== 'eva' || !e?.active || e.locked || e.state !== 'ground') return null;
    const p = wet ? D.pos : e.pos; let b: Member | null = null, bd = Infinity; for (const m of this.others()) { const d = m.body!.pos.distanceTo(p); if (d < bd) { bd = d; b = m; } } if (!b || bd < HELP.group || bd > 2e4) return null; if (!wet) for (const a of g.get('machines')?.list?.values() ?? []) if (a.placed && a.awake && !a.off && a.pos.distanceTo(p) < HELP.machine) return null; return b;
  }
  join(): boolean { const b = this.can(); if (!b) return false; void this.jump(b); return true; }
  private async jump(b: Member) {
    const g = this.g, e = g.get('eva'), D = g.get('dive'), wet = g.mode === 'dive', ui = g.get('ui'); this.busy = true; const mode = g.mode; if (!wet) e.locked = true; else D.locked = true; try {
      await (ui?.fade?.(0, 0.4) ?? e.tween(0.4)); const m = g.crew.members.find((x) => x === b), q = m?.body; if (q && g.mode === mode && q.dive === wet) { if (wet) { const f = _f.copy(q.fwd).setY(0).normalize(), d = Math.min(6, D.clear(q.pos, _a.copy(f).negate(), 7.5) - 1.5); if (d > 3) D.put(_b.copy(q.pos).addScaledVector(f, -d), Math.atan2(f.x, -f.z)); } else { const up = _a.copy(q.pos).normalize(), f = _f.copy(q.face).addScaledVector(up, -q.face.dot(up)).normalize(); e.setPose(_b.copy(q.pos).addScaledVector(f, -3)); e.fwd.copy(f); e.face.copy(f); e.pitch = -0.05; } g.pipeline.resetExposure = true; }
      await e.tween(0.25); } finally { if (!wet) e.locked = false; else D.locked = false; this.busy = false; } await (ui?.fade?.(1, 0.5) ?? null);
  }

  update(dt: number) {
    const g = this.g, i = g.input, ui = g.get('ui'); this.t += dt; if (dt <= 0) return; const e = g.get('eva'); /* der Ring reißt in eva.ts jeden um, hier zählt, dass er gelandet ist */ if (e?.active && g.mode === 'eva') { if (e.knocked) { e.knocked = false; this.standT = 0; } if (this.standT >= 0) { this.standT += dt; if (e.grounded && this.standT > 0.25) { this.standT = -1; if (!this.out && !e.locked && this.others().some((m) => m.body!.pos.distanceTo(e.pos) < 40)) this.hit(); } else if (this.standT > 8) this.standT = -1; } } else this.standT = -1;
    this.mine(dt); this.paint(); const far = this.can(); if (far && i.pressed('group')) this.join(); /* Hinweis nur, wenn man wirklich abgehängt ist */ const d = far ? far.body!.pos.distanceTo(g.mode === 'dive' ? g.get('dive').pos : e.pos) : 0, hint = d > 120; if (hint !== this.hinted) { this.hinted = hint; ui?.prompt?.('gruppe', hint ? L('Zur Gruppe', 'To the group') : null, hint ? { key: 'I' } : undefined); }
    /* wem die Luft ausgeht, der erfährt einmal, dass Freunde helfen können */ const low = !!e?.active && e.o2 < HELP.low && !this.out; if (low && !this.asked) { const f = this.others().filter((m) => m.o2 > e.o2 + 0.1 && m.body!.pos.distanceTo(e.pos) < 150)[0]; if (f && g.mode === 'eva') { this.asked = true; ui?.notify?.(L(`${f.name} kann mit dir teilen: Geht nah zusammen.`, `${f.name} can share air with you: stand close together.`)); } } else if (e && e.o2 > 0.4) this.asked = false;
  }
}
const _a = new Vector3(), _b = new Vector3(), _f = new Vector3();
