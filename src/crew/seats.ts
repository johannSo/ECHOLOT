import type { CrewGame, Member, SeatsApi, Slot } from './types'; import { HEADS } from './types'; import { L } from '../core/i18n';
/** Zahlen des Sitzwechsels (docs/CREW.md 5.6) */ export const SEAT = { /** m über Grund, ab denen in der Luft getauscht werden darf */ alt: 300, /** s nach einem Eistreffer */ hit: 6, /** s für eine Antwort */ ask: 8, /** s hält F */ hold: 0.6, /** s, die ein angebotenes Steuer wartet */ give: 20, /** s, die der Host das Steuer eines Verlorenen nur verwahrt */ keep: 30, /** s ohne einen Griff ans Steuer, nach denen Schweigen Ja heißt */ asleep: 45 };
/** Bedeutung von signal('seat'): 0 und 1 wertet der Host (session.ts), 2 = gebe das Steuer ab, 3 = verwahre es für einen Verlorenen. signal('rot'): [1, Nächster] Vorschlag des Piloten, [2] so lassen, [3, Nächster] jetzt */
const GIVE = 2, KEEP = 3;
/** Pilotensitz: Wunsch, Tausch, Reihum, verlorener Pilot. Wer fliegt, entscheidet der Host; hier wird nur gefragt und geantwortet */
export class Seats implements SeatsApi {
  name = 'seats'; private hitAt = -99; private wishT = -1; private no = new Set<Slot>(); private asked: Slot | null = null; private flew: boolean | null = null; private last: Slot | null = null; private offerT = 0; private keepT = 0; private told = new Set<string>(); private touched = 0; private pending = 0; private step = ''; private rot: { next: Slot; t: number; go: boolean } | null = null; private seenRot = ''; private waiters: (() => void)[] = []; private then: number | null = null;
  constructor(readonly g: CrewGame) { }
  init() { const e = this.g.events; e.on('ice', (p: any) => { if (p?.kind === 'hit') this.hitAt = this.g.time; }); e.on('crew', (p: any) => { if (p?.kind === 'pilot_lost' && this.g.crew.pilot) this.guard(p.slot); }); }
  private get holder(): Member | null { return this.g.crew.members.find((m) => m.station === 'pilot' && !m.lost) ?? null; }
  /** warum gerade nicht; null = erlaubt */
  private bar(): string | null { const g = this.g, s = g.ship; if (g.get('story')?.recovering) return L('Gleich. Erst fängt sich das Schiff', 'In a moment. The ship is recovering first'); const p = this.holder; if (!p || p.away || p.gap >= 3) return null; if (g.time - this.hitAt < SEAT.hit) return L('Gleich. Erst das Eis', 'In a moment. The ice first'); return s.landed || g.mode === 'cruise' || Math.min(s.radarAlt, s.alt) > SEAT.alt ? null : L(`Tauschen geht ab ${SEAT.alt} m Höhe oder am Boden`, `You can swap above ${SEAT.alt} m or on the ground`); }
  get free(): boolean { const g = this.g; return (g.mode === 'flight' || g.mode === 'cruise') && this.bar() === null; }
  private note(t: string, warn = false) { this.g.get('ui')?.notify?.(t, warn ? 'warn' : 'info'); }
  /** Taste 1: Wunsch anmelden; noch einmal nimmt ihn zurück */
  wish(): void {
    const g = this.g, C = g.crew; if (C.my.body || g.mode !== 'flight' && g.mode !== 'cruise') return; if (C.pilot) { if (C.signals('seat').get(C.me)?.[0] === GIVE) { C.signal('seat', null); this.then = null; this.note(L('Du bleibst am Steuer', 'You stay at the controls')); } return; }
    if (this.wishT >= 0) { this.drop(); return; } const no = this.bar(); if (no) { this.note(no); return; } const p = this.holder; C.takeSeat(); this.wishT = 0; if (p && !p.away && C.signals('seat').get(p.slot)?.[0] !== GIVE && C.signals('seat').get(p.slot)?.[0] !== KEEP) this.note(L(`Du möchtest fliegen. ${p.name} entscheidet`, `You would like to fly. It is up to ${p.name}`));
  }
  private drop() { this.wishT = -1; if (!this.g.crew.pilot) this.g.crew.leaveSeat(); }

  update(dt: number) {
    const g = this.g, C = g.crew, i = g.input; if (dt <= 0) return; const on = (g.mode === 'flight' || g.mode === 'cruise') && !C.my.body && !g.get('ui')?.menuOpen; if (on && i.pressed('seat1')) this.wish(); this.changes();
    if (C.pilot) this.steering(dt, on); else { this.asked = null; this.no.clear(); this.offerT = this.keepT = 0; this.rot = null; if (this.wishT >= 0 && (this.wishT += dt) > SEAT.ask + 1.5) { const p = this.holder; this.drop(); if (p) this.note(L(`${p.name} fliegt weiter`, `${p.name} keeps flying`)); } this.others(on); }
    this.turn(dt);
  }
  /** neuer Sitz: Bild und ein Satz für alle */
  private changes() {
    const g = this.g, C = g.crew, fl = g.get('flight'); if (this.flew !== null && this.flew !== C.pilot) { this.close(); this.done(); this.wishT = -1; this.touched = 0; if (C.pilot) { if (fl && !C.my.body) { fl.cam = 'cockpit'; fl.resetHead(); g.events.emit('camera', 'cockpit'); } C.heads.cut(); } else if (!C.my.body) { const h = this.then; this.then = null; if (h !== null) C.heads.go(HEADS[h]); else if (fl) fl.cam = 'cockpit'; } } this.flew = C.pilot;
    const p = this.holder; if (p && p.slot !== this.last) { if (this.last !== null && !C.fast && C.n > 1 && !(p.me && this.keepT > 0)) this.note(p.me ? L('Du fliegst', 'You are flying') : L(`${p.name} fliegt jetzt`, `${p.name} is flying now`)); this.last = p.slot; }
  }

  // ---------- am Steuer ----------
  private steering(dt: number, on: boolean) {
    const g = this.g, C = g.crew, i = g.input, sig = C.signals('seat'), mine = sig.get(C.me)?.[0], l = i.look(); this.touched = i.held('forward') + i.held('back') + i.held('up') + i.held('down') + i.held('left') + i.held('right') + i.held('brake') > 0 || Math.abs(l.x) + Math.abs(l.y) > 0.02 || i.pressed('autoland') || i.pressed('cruise') || g.mode === 'cruise' || !!g.get('flight')?.auto ? 0 : this.touched + dt;
    if (on && C.n > 1 && !C.heads.locked) for (let k = 0; k < 3; k++) if (i.pressed('seat' + (k + 2))) { if (mine === GIVE) { this.then = k; continue; } const no = this.bar(); if (no) { this.note(no); continue; } this.then = k; this.offerT = SEAT.give; C.signal('seat', GIVE); this.note(L('Du gibst das Steuer ab, sobald jemand 1 drückt. 1  behalten', 'You hand over the controls as soon as someone presses 1. 1  keep them')); }
    if (mine === GIVE && this.offerT > 0 && (this.offerT -= dt) <= 0) { C.signal('seat', null); this.then = null; this.note(L('Niemand wollte fliegen. Du bleibst am Steuer', 'Nobody wanted to fly. You stay at the controls')); } if (this.keepT > 0) { if ((this.keepT -= dt) > 0) { if (mine !== KEEP) C.signal('seat', KEEP); } else if (mine === KEEP) C.signal('seat', null); }
    const want = [...sig].filter(([s, v]) => v[0] === 1 && s !== C.me && C.members.some((m) => m.slot === s && !m.lost)).map(([s]) => s); for (const s of this.no) if (!want.includes(s)) this.no.delete(s); const w = want[0]; if (this.asked !== null && this.asked !== w) this.close();
    if (w === undefined) return; if (mine === GIVE || mine === KEEP || (this.rot?.go && this.rot.next === w)) { this.yield(); return; } if (this.no.has(w) || this.asked !== null) return; const name = C.members.find((m) => m.slot === w)!.name; this.asked = w; C.sound.crew('offer');
    void this.ask('seat_swap', L(`${name} möchte fliegen: tauschen`, `${name} would like to fly: swap`), SEAT.ask, SEAT.hold).then((yes) => { if (this.asked !== w) return; this.asked = null; if (!C.pilot || C.signals('seat').get(w)?.[0] !== 1) return; if (yes || this.touched > SEAT.asleep || g.get('story')?.bord?.stuck > 90 /* das Schiff kommt nicht voran: bord.ts */) this.yield(); else this.no.add(w); });
  }
  /** aufstehen: der Host gibt den Platz dem ersten Wunsch */ private yield() { this.close(); this.offerT = this.keepT = 0; this.g.crew.leaveSeat(); }
  /** Pilot im Flug verloren: Ich verwahre das Steuer nur, bis jemand 1 drückt */
  private guard(slot: Slot) { const C = this.g.crew; if (C.n < 2) return; const m = C.members.find((x) => x.slot === slot); this.keepT = SEAT.keep; this.note(m && !m.me ? L(`${m.name} ist weg. Du hältst das Steuer`, `${m.name} is gone. You have the controls`) : L('Du hältst das Steuer', 'You have the controls'), true); }

  // ---------- die anderen ----------
  private others(on: boolean) {
    const C = this.g.crew, p = this.holder, v = p ? C.signals('seat').get(p.slot)?.[0] : undefined, k = v === GIVE || v === KEEP ? `${p!.slot}|${v}` : ''; if (!k) { if (this.told.size) C.ui.withdraw('seat_free'); this.told.clear(); return; } if (this.told.has(k) || !on) return; this.told.add(k); if (this.wishT >= 0) return;
    if (v === KEEP) { /* ein Angebot mit Taste und Zeit statt einer Ortstafel: Man soll es tun, nicht nur lesen */ C.sound.crew('offer'); void C.ui.offer({ id: 'seat_free', text: L('Der Pilotensitz ist frei: Steuer übernehmen', "The pilot's seat is free: take the controls"), key: '1', sec: SEAT.keep }).then((ok) => { if (ok && !C.pilot && this.wishT < 0) this.wish(); }); } else { this.note(L(`${p!.name} gibt das Steuer ab. 1  übernehmen`, `${p!.name} is handing over the controls. 1  take them`)); C.sound.crew('offer'); }
  }
  /** Frage mit F über das Angebot der Oberfläche */ private ask(id: string, text: string, sec: number, hold: number): Promise<boolean> { return this.g.crew.ui.offer({ id, text, key: 'F', sec, hold }); }
  private close() { this.asked = null; this.g.crew.ui.withdraw('seat_swap'); }

  // ---------- Reihum nach jeder Mission ----------
  rotate(): Promise<void> { if (this.g.crew.n < 2 || this.g.crew.fast) return Promise.resolve(); this.pending = 90; return new Promise((r) => this.waiters.push(r)); }
  private get following(): Slot | null { const C = this.g.crew, p = this.holder; if (!p) return null; for (let k = 1; k < 4; k++) { const s = (p.slot + k) % 4, m = C.active.find((x) => x.slot === s); if (m && !m.body && !m.away && !m.menu && m.gap < 3 && m.slot !== p.slot) return m.slot; } return null; }
  private done() { this.pending = 0; this.rot = null; for (const f of this.waiters.splice(0)) f(); }
  private turn(dt: number) {
    const g = this.g, C = g.crew, S = g.get('story'), sig = C.signals('rot'), step = S?.step ?? ''; if (step !== this.step) { if (this.step && step && !C.fast && C.n > 1 && !S.done) this.pending = 90; this.step = step; } const p = this.holder, v = p ? sig.get(p.slot) : undefined;
    if (!C.pilot) { /* Vorschlag des Piloten lesen, widersprechen, übernehmen */
      if (this.pending > 0 && (this.pending -= dt) <= 0) this.done(); const k = v && (v[0] === 1 || v[0] === 3) ? `${p!.slot}|${v[1]}` : ''; if (!k) { if (this.seenRot) { this.seenRot = ''; g.crew.ui.withdraw('seat_keep'); this.done(); } if (sig.has(C.me)) C.signal('rot', null); return; }
      if (k !== this.seenRot) { this.seenRot = k; this.propose(v![1] as Slot); } if (v![0] === 3 && v![1] === C.me && this.wishT < 0 && !C.my.body) { this.wishT = 0; C.takeSeat(); } return;
    }
    this.seenRot = ''; if (this.rot) { const R = this.rot; R.t -= dt; const no = [...sig].some(([s, x]) => s !== C.me && x[0] === 2); if (no || !C.members.some((m) => m.slot === R.next && !m.lost && !m.body)) { this.keep(); return; } if (R.t <= 0) { if (R.go) this.keep(); else { R.go = true; R.t = 5; C.signal('rot', [3, R.next]); C.ui.withdraw('seat_keep'); } } return; }
    if (v && (v[0] === 1 || v[0] === 3)) C.signal('rot', null); if (this.pending <= 0) return; if ((this.pending -= dt) <= 0) { this.done(); return; } const n = this.following; if (n === null || !this.free || C.quiet || C.at.quiet || S?.cine || S?.radio?.busy || g.get('flight')?.auto || g.get('flight')?.locked || C.heads.locked || g.get('ice')?.state === 'läuft' || this.asked !== null) return; this.pending = 0; this.rot = { next: n, t: SEAT.ask, go: false }; C.signal('rot', [1, n]); this.propose(n);
  }
  /** alles bleibt, wie es ist */ private keep() { const C = this.g.crew; C.signal('rot', null); if (this.rot && !this.rot.go) this.note(L('Es bleibt, wie es ist', 'It stays as it is')); C.ui.withdraw('seat_keep'); this.done(); }
  private propose(next: Slot) { const C = this.g.crew, m = C.members.find((x) => x.slot === next); if (!m) return; C.sound.crew('offer'); this.note(m.me ? L('Tauschen? Du fliegst weiter', 'Swap round? You fly next') : L(`Tauschen? ${m.name} fliegt weiter`, `Swap round? ${m.name} flies next`)); void this.ask('seat_keep', L('So lassen', 'Keep it as it is'), SEAT.ask, 0.3).then((yes) => { if (!yes) return; if (C.pilot) this.keep(); else C.signal('rot', [2]); }); }
}
