import { Vector3 } from 'three';
import type { BrawlApi, CrewGame, MachinePacket, Member, Part, Scale, Slot } from './types'; import { MACHINES } from './types'; import { newSample, Track } from './track';
import { NUM, type Machine, type Machines, type Phase, type Prospector } from '../game/machines'; import type { Eva } from '../game/eva'; import { clamp, eastNorth, lookQuat, wrapPi } from '../core/math'; import { L } from '../core/i18n';
/** Zahlen des Kampfes zu mehreren (s, m) */
export const BRAWL = { /** so weit weg darf der Besitzer sein; hat er die Maschine schon, etwas weiter */ near: NUM.far, keep: NUM.far + 30, /** so lange rechnet niemand, bis der Nächste übernimmt */ vacant: 0.35, /** Treffer zählen noch so lange, nachdem sich der Trichter geschlossen hat: So viel braucht die Leitung */ late: 0.3,
  /** Gehör: Lärm klingt so schnell ab (1/s), Grundwert der Stille, Abstand dazu; so viel lauter muss ein anderer sein; weiter weg hört sie niemanden */ calm: 0.4, still: 0.05, ear: 6, louder: 1.3, range: 60,
  /** so weit bleiben zwei auseinander */ arm: 0.75, /** von hinten festhalten: Reichweite, Dauer, so viel länger horcht sie */ grip: 2, hold: 1.2, plus: 1.6, /** so weit reicht die Verteilung der Rollen */ team: 40 } as const;
const NEXT: Partial<Record<Phase, Phase>> = { fahrt: 'anker', anker: 'schlag', schlag: 'horcht' }, LEN: Partial<Record<Phase, number>> = { fahrt: NUM.drive, anker: NUM.anchor, schlag: NUM.hammer }, NEED: Record<string, (s: Scale) => number> = { moon: (s) => s.moon, mars: (s) => s.mars, zwei: () => 2 };
/** was dieser Rechner über eine Maschine weiß */
interface Fight { /** Platz des Besitzers */ owner: Slot | null; mine: boolean; /** s ohne Besitzer */ none: number; p: MachinePacket | null; at: number; readonly track: Track<MachinePacket>; target: Slot | null; readonly ear: number[]; readonly o2: number[]; /** Phase, zu der zuletzt gehorcht wurde */ ph: Phase | ''; /** eigener Füllstand; so viele Bilder gilt der Strahl noch als anliegend */ f: number; lit: number; /** Rest der Nachfrist */ late: number; /** der letzte Ring hatte jemanden in Reichweite */ reach: boolean; ringing: boolean; /** diese Füllstände galten schon für den letzten Treffer, der Absender weiß es nur noch nicht */ readonly spent: number[]; /** diesen Durchgang schon festgehalten */ held: boolean; /** Rolle je Platz, einmal je Durchgang verteilt */ parts: (Part | null)[]; /** Durchgang, zu dem sie gehören */ round: number; dealt: string }
/** Schürfer gegen mehrere (docs/CREW.md 4, 6.1). Einer rechnet die Maschine (Besitzer), die anderen laufen nach der gemeinsamen Uhr mit: Fahren, Ankern und Hämmern dauern immer gleich lange, darum kommen Schlag und Ring überall im selben Augenblick, wie träge die Leitung auch ist. Ob der Ring jemanden erwischt, entscheidet dessen eigener Rechner. Den Strahl füllt jeder für sich, der Besitzer zählt zusammen */
export class Brawl implements BrawlApi {
  name = 'brawl'; private m = new Map<string, Fight>(); constructor(readonly g: CrewGame) { }
  private get M(): Machines { return this.g.get('machines'); } private code(id: string) { return id === 'zwei' ? 17 : 16; }
  private of(id: string): Fight { let F = this.m.get(id); if (!F) { this.m.set(id, (F = { owner: null, mine: false, none: 0, p: null, at: -1, track: new Track(), target: null, ear: [0, 0, 0, 0], o2: [1, 1, 1, 1], ph: '', f: 0, lit: 0, late: 0, reach: false, ringing: false, spent: [0, 0, 0, 0], held: false, parts: [null, null, null, null], round: 0, dealt: '' })); this.handle(id, F); } return F; }
  target(id: string): Slot | null { const F = this.m.get(id), x = this.M?.get(id); return F && x?.awake && !x.off ? F.target : null; } owns(id: string): boolean { const F = this.m.get(id); return !F || F.owner === null ? this.g.crew.host : F.mine; } fill(id: string): number { return this.M?.get(id)?.fill ?? 0; } part(id: string): Part | null { return this.m.get(id)?.parts[this.g.crew.me] ?? null; }

  // ---------- Wer rechnet ----------
  /** draußen, zu hören und so nahe */ private out(m: Member | undefined, x: Prospector, r: number): boolean { return !!m && !m.lost && !m.loading && m.gap < 3 && !!m.body && !m.body.dive && m.body.pos.distanceTo(x.pos) < r; } private crowd(x: Prospector, r: number) { return this.g.crew.members.filter((m) => this.out(m, x, r)); }
  /** der Host, wenn er draußen in der Nähe ist, sonst der Nächste */ private heir(x: Prospector): Slot | null { const a = this.crowd(x, BRAWL.near); if (a.some((m) => m.slot === this.g.crew.boss)) return this.g.crew.boss; let b: Member | null = null, d = Infinity; for (const m of a) { const l = m.body!.pos.distanceTo(x.pos); if (l < d) { d = l; b = m; } } return b?.slot ?? null; }
  /** kein Schiff hebt gleich ab */ private calm() { const l = this.g.crew.at.launch; return l === null || l - this.g.crew.now() > 5; } live(x: Prospector) { const F = this.m.get(x.id); return !!F && (F.mine || !!F.p); }
  close(x: Prospector) { if (!this.of(x.id).mine || !this.calm()) return Infinity; let d = Infinity; for (const m of this.crowd(x, BRAWL.near)) d = Math.min(d, m.body!.pos.distanceTo(x.pos)); return d; }
  start(x: Prospector) { const F = this.of(x.id), C = this.g.crew, k = 'wach_' + x.id; if (F.mine) { x.many = Math.max(x.hits + 1, this.need(x)); x.told = null; x.plus = 0; F.ph = ''; return true; } if (!C.claims(k).includes(C.me)) C.claim(k); return false; }
  private need(x: Prospector) { const s = this.g.crew.scale; return (NEED[x.id] ?? ((q: Scale) => q.free))(s); }
  sync(x: Prospector, dt: number, here: boolean) {
    if (!MACHINES.includes(x.id)) return; const C = this.g.crew, F = this.of(x.id), q = C.rivals(x.id)[0] ?? null, rank = (s: Slot) => (s === C.boss ? -1 : s);
    if (F.mine) { if (q) this.learn(x, F, q.m); /* zwei rechnen: der höhere Rang bleibt dabei, die Treffer beider zählen */ if ((q && rank(q.slot) < rank(C.me)) || !here || !this.out(C.my, x, BRAWL.keep)) { F.mine = false; F.owner = null; F.none = 0; } }
    if (!F.mine) {
      if (q) { F.owner = q.slot; F.none = 0; if (q.at !== F.at) { if (q.at < F.at) F.track.clear(); F.at = q.at; F.p = q.m; F.target = q.m.target; F.track.push({ t: q.at, ref: x.o.body, pos: q.m.pos, vel: q.m.fwd.clone().multiplyScalar(q.m.speed), quat: lookQuat(q.m.fwd, _u.copy(q.m.pos).normalize()), data: q.m }, C.now()); } this.learn(x, F, q.m); if (here) this.settle(x, q.m); }
      else { F.none += dt; if (F.none > 1) { F.owner = F.p = null; F.track.clear(); } if (here && F.none > BRAWL.vacant && this.heir(x) === C.me) { F.mine = true; F.owner = C.me; F.ph = x.phase; F.late = 0; F.reach = true; x.told = x.phase === 'horcht' ? F.p?.listen ?? null : null; for (const m of C.members) F.o2[m.slot] = m.o2; } }
    }
    const k = 'wach_' + x.id, h = 'halt_' + x.id, mine = (n: string) => C.claims(n).includes(C.me); if ((x.awake || x.off) && mine(k)) C.unclaim(k); if ((x.plus > 0 || !x.awake || x.phase === 'fahrt') && mine(h)) C.unclaim(h); if (F.mine && here && x.placed && !x.awake && !x.off && C.claims(k).length && this.calm()) this.M.wake(x.id);
  }
  /** Treffer, Abschalten und Batterie wachsen nur: Was ein anderer weiß, gilt auch hier */
  private learn(x: Prospector, F: Fight, p: MachinePacket) { let news = false; if (!F.mine) x.many = p.need; while (x.hits < p.hits && x.hits < 20) { x.hits++; news = true; F.f = 0; if (!x.off) this.M.emit(x, 'hit', x.hits); } if (p.off && !x.off) { this.M.shut(x); news = true; } if (!p.battery && x.battery) x.battery = false; if (news) this.M.save(x, true); }
  /** ruht sie oder steht sie hier noch nicht: genau dahin, wo der Besitzer sie sieht */
  private settle(x: Prospector, p: MachinePacket) {
    if (!p.awake && x.awake) this.M.sleep(x.id); if (p.awake && !x.awake && !x.off) { x.awake = true; this.M.enter(x, 'fahrt', -NUM.start); this.M.emit(x, 'wake'); }
    const t = this.g.terrain; if (!t || (p.awake && x.placed)) return; _u.copy(p.pos).normalize(); if (x.placed && _v.copy(x.pos).normalize().distanceTo(_u) * this.g.world.ref.R < 0.05) return; const { east, north } = eastNorth(_u, _e, _n); x.pos.copy(p.pos); this.M.stand(x, t.heightAt(_u), Math.atan2(p.fwd.dot(east), p.fwd.dot(north))); this.M.save(x);
  }

  // ---------- Je Bild ----------
  step(x: Prospector, dt: number, E: Eva) {
    const F = this.of(x.id); if (F.lit > 0) F.lit--; const was = x.phase; if (F.mine) this.rule(x, F, dt, E); else this.follow(x, F, dt, E);
    if (x.phase !== was && x.phase === 'fahrt') { F.held = false; F.round++; } if (x.phase !== 'horcht' && F.late <= 0) F.f = 0; else if (!F.lit && x.fill < 1 && x.open) F.f = Math.max(0, F.f - NUM.fall * dt); this.deal(x, F);
  }
  /** Füllstände aller, der stärkste ganz, jeder weitere mit dem Anteil, den er dazutut (scale.beams) */
  private sum(x: Prospector, F: Fight): number { const C = this.g.crew, k = this.code(x.id), B = C.scale.beams, a = C.members.filter((m) => m.me || (m.beam === k && !m.lost && m.body && !F.spent[m.slot])).map((m) => (m.me ? F.f : m.fill)).sort((p, q) => q - p); let s = 0; a.forEach((f, i) => { s += f * (B[i] - (B[i - 1] ?? 0)); }); return Math.min(1, s); }
  private beamed(x: Prospector, F: Fight): boolean { const C = this.g.crew, k = this.code(x.id); return F.lit > 0 || C.members.some((m) => !m.me && m.beam === k && !!C.figure(m.slot)?.scanning); }
  /** Besitzer: Regeln des Alleinspiels gegen den, den sie hört */
  private rule(x: Prospector, F: Fight, dt: number, E: Eva) {
    const C = this.g.crew, M = this.M, n = this.need(x); if (x.many === null || n < x.many) x.many = Math.max(1, n); if (x.hits >= x.many) { x.hits--; M.hit(x); return; } /* einer weniger an Bord: es reicht schon */
    for (const m of C.members) { const s = m.slot; if (F.spent[s] && (m.fill < F.spent[s] - 0.02 || !m.beam)) F.spent[s] = 0; F.ear[s] = Math.max(m.lost ? 0 : m.noise, F.ear[s] - BRAWL.calm * dt); /* bei den anderen am Sauerstoff zu sehen: umgeworfen */ if (!m.me) { if (F.o2[s] - m.o2 > 0.6 * NUM.o2 && m.body && x.phase !== 'fahrt') x.struck++; F.o2[s] = m.o2 < F.o2[s] - 0.6 * NUM.o2 || m.o2 > F.o2[s] ? m.o2 : F.o2[s] - 0.03 * Math.min(1, dt); } }
    if (F.ph !== x.phase) { F.ph = x.phase; if (x.phase !== 'horcht') x.told = null; if (x.phase === 'fahrt') x.plus = 0; if (x.phase === 'fahrt' || x.phase === 'anker') this.choose(x, F); }
    if (!x.plus && x.phase !== 'fahrt' && C.claims('halt_' + x.id).length) { x.plus = BRAWL.plus; if (x.told !== null) x.told += BRAWL.plus; } if (x.ring >= 0) { if (!F.ringing) F.reach = false; if (!F.reach && this.crowd(x, 60).some((m) => _v.copy(m.body!.pos).sub(x.ringAt).addScaledVector(x.up, -_v.dot(x.up)).length() < NUM.ringR + 0.3)) F.reach = true; } F.ringing = x.ring >= 0; if (x.phase === 'horcht') x.missed = !F.reach && (x.ring < 0 || x.ring * NUM.ringV >= NUM.ringR);
    if (x.open && this.beamed(x, F)) x.beamed = 2; const T = C.members.find((m) => m.slot === F.target), was = x.phase; M.step(x, dt, E, T && T.body && !T.body.dive ? (T.me ? E.pos : T.body.pos) : null); if (was === 'horcht' && x.phase === 'fahrt') F.late = BRAWL.late;
    if (x.open) { x.fill = this.sum(x, F); if (x.fill >= 1) this.score(x, F); } else if (F.late > 0) { F.late -= dt; if (this.sum(x, F) >= 1) this.score(x, F); }
  }
  /** Treffer. Wird sie gerade von hinten festgehalten, kann sie den Trichter nicht zuziehen: noch ein Treffer im selben Durchgang ist möglich */
  private score(x: Prospector, F: Fight) { F.late = F.f = 0; if (x.plus > 0 && x.open && x.hits + 1 < x.need && x.listen - x.t > 0.5) { for (const m of this.g.crew.members) F.spent[m.slot] = m.me ? 0 : m.fill; x.hits++; x.fill = 0; this.M.emit(x, 'hit', x.hits); this.M.save(x, true); } else this.M.hit(x); }
  /** hört auf den Lautesten; wechselt nur, bevor sie losfährt oder sich verankert, und nur, wenn ein anderer deutlich lauter ist */
  private choose(x: Prospector, F: Fight) { let a = this.crowd(x, BRAWL.range).filter((m) => m.station !== 'down'); if (a.some((m) => !m.away)) a = a.filter((m) => !m.away); const loud = (m: Member) => (BRAWL.still + F.ear[m.slot]) / (BRAWL.ear + m.body!.pos.distanceTo(x.pos)); let b: Member | null = null; for (const m of a) if (!b || loud(m) > loud(b)) b = m; const c = a.find((m) => m.slot === F.target); if (b && (!c || loud(b) > BRAWL.louder * loud(c))) F.target = b.slot; else if (!b) F.target = null; }
  /** Mitläufer: Phase und Zeit aus dem letzten Paket und der gemeinsamen Uhr, der Ort weich nachgeführt */
  private follow(x: Prospector, F: Fight, dt: number, E: Eva) {
    const p = F.p, g = this.g, M = this.M; if (!p || !p.awake || x.off) return; let ph = p.phase, t = g.crew.now() - p.t; for (let D = LEN[ph]; D !== undefined && t >= D; D = LEN[ph]) { t -= D; ph = NEXT[ph]!; }
    x.told = p.listen; x.plus = p.held ? BRAWL.plus : 0; if (ph !== x.phase) this.jump(x, ph, t, E); x.t = t; x.mute = ph === 'fahrt' && t < 0 && !!x.o.wait?.(); if (ph === 'schlag') M.blows(x, E); if (ph === 'horcht') { x.open = t < p.listen + NUM.grace + 1; x.fill = this.sum(x, F); if (x.open && this.beamed(x, F)) x.beamed = 2; }
    if (!F.track.at(g.crew.now(), _s) || !g.terrain) return; const old = _o.copy(x.pos), R = g.world.ref.R; _u.copy(_s.pos).normalize(); x.pos.copy(_u).multiplyScalar(R + g.terrain.heightAt(_u)); x.up.copy(_u); const f = _v.set(0, 0, -1).applyQuaternion(_s.quat); f.addScaledVector(x.up, -f.dot(x.up)).normalize(); const a = Math.atan2(_c.crossVectors(x.fwd, f).dot(x.up), x.fwd.dot(f)), way = clamp(_o.subVectors(x.pos, old).dot(f), -0.1, 0.1), v0 = x.v; x.fwd.copy(f); x.way[0] += way - a * 0.505; x.way[1] += way + a * 0.505;
    if (dt > 0) { x.v = clamp(way / dt, 0, 1.5) < 0.02 ? 0 : clamp(way / dt, 0, 1.5); x.turn = Math.abs(a) / dt < 0.01 ? 0 : clamp(a / dt, -1, 1); if (x.v > 0.05 && v0 <= 0.05 && ph === 'fahrt') M.emit(x, 'drive'); } if (x.v || x.turn) { g.terrain.normalAt(x.pos, 0.9, _n); x.nrm.lerp(_n, 1 - Math.exp(-6 * dt)).normalize(); } x.hornYaw = wrapPi(x.hornYaw + wrapPi(p.horn - x.hornYaw) * (1 - Math.exp(-8 * dt)));
  }
  /** Phase wechselt: dieselben Ereignisse wie beim Besitzer. Wer erst mittendrin davon erfährt, wird für das Verpasste nicht bestraft */
  private jump(x: Prospector, ph: Phase, t: number, E: Eva) {
    const M = this.M, was = x.phase, n = NUM.blows.length; if (was === 'schlag' && ph === 'horcht' && t < 0.4) { x.t = NUM.hammer; M.blows(x, E); } M.enter(x, ph, t); if (ph !== 'fahrt') x.v = x.turn = 0;
    if (ph === 'anker') M.emit(x, 'anchor'); else if (ph === 'horcht') M.emit(x, 'listen'); else if (ph === 'fahrt' && was === 'horcht') { M.emit(x, 'close'); M.save(x); } else if (ph === 'schlag') { while (x.blow < n && t - NUM.blows[x.blow] > 0.25) x.blow++; if (x.blow === n) { x.ring = t - NUM.blows[n - 1]; x.ringAt.copy(x.pos).addScaledVector(x.fwd, 0.275); x.passed = true; } }
  }
  shoot(x: Prospector, dt: number) { const F = this.of(x.id), C = this.g.crew; F.lit = 2; F.f = Math.min(1, F.f + (dt / NUM.beam) * C.heads.boost('beam', C.me)); } spill() { for (const F of this.m.values()) F.f = 0; }

  // ---------- Rollen ----------
  /** hinter ihr und nah genug */ private behind(x: Prospector, p: Vector3) { const d = _v.copy(p).sub(x.pos); return d.length() < BRAWL.grip && d.dot(x.fwd) < -0.35; }
  /** Griff am Heck: einmal je Durchgang, solange die Füße stehen */
  private handle(id: string, F: Fight) { const g = this.g, q = new Vector3(); g.get('interact')?.add({ id: 'halten_' + id, radius: BRAWL.grip + 0.4, hold: BRAWL.hold, label: L('Von hinten festhalten', 'Hold it from behind'), pos: () => { const x = this.M?.get(id); return x?.placed ? q.copy(x.pos).addScaledVector(x.fwd, -0.8).addScaledVector(x.up, 0.8) : null; }, enabled: () => { const x = this.M?.get(id); return !!x && x.awake && !x.off && !F.held && !x.plus && ['anker', 'schlag', 'horcht'].includes(x.phase) && this.behind(x, g.get('eva').pos); }, use: () => { F.held = true; g.crew.claim('halt_' + id); g.crew.sound.crew('tap', this.M.get(id)?.pos); } }); }
  /** Einmal je Durchgang und bei neuem Ziel: Wen sie hört, der macht Krach; wer am nächsten hinter ihr steht, hält fest; die anderen zielen. Folgt nur aus dem, was alle sehen */
  private deal(x: Prospector, F: Fight) { const k = `${F.round}|${F.target}`; if (k === F.dealt) return; F.dealt = k; F.parts.fill(null); const a = this.crowd(x, BRAWL.team).filter((m) => !m.away && m.station !== 'down'); if (a.length < 2) return; const rest = a.filter((m) => m.slot !== F.target); for (const m of a) F.parts[m.slot] = m.slot === F.target ? 'krach' : 'strahl'; if (rest.length < 2) return; const q = _o.copy(x.pos).addScaledVector(x.fwd, -1.4); let b = rest[0]; /* fast gleich nah: der kleinere Platz, damit sich alle Rechner einig sind */ for (const m of rest) if (m.body!.pos.distanceTo(q) < b.body!.pos.distanceTo(q) - 1) b = m; F.parts[b.slot] = 'griff'; }
  hint(m: Machine): string {
    const x = m as Prospector, E = this.g.get('eva') as Eva, d = x.pos.distanceTo(E.pos), r = this.part(x.id), F = this.of(x.id), aim = x.open && x.horn().distanceTo(E.eye) < NUM.reach; if (!r || x.off || x.phase === 'schlag' || x.rolling || (x.phase === 'anker' && d < 11 && r !== 'griff')) return x.open && !x.rolling && !aim ? L('Bis auf 8 m heran, der Trichter ist offen', 'Get within 8 m, the horn is open') : m.hint;
    if (r === 'griff' && !F.held && !x.plus) return L('Von hinten festhalten: F', 'Hold it from behind: F'); if (aim) return m.hint; if (r === 'krach') return L('Krach machen: hüpfen', 'Make a racket: hop'); return x.open ? L('Bis auf 8 m heran, der Trichter ist offen', 'Get within 8 m, the horn is open') : L('Auf den Trichter zielen, sobald er aufgeht', 'Aim for the horn as soon as it opens');
  }
  label(x: Prospector): string { const t = this.target(x.id), C = this.g.crew, m = t === null ? null : C.members.find((q) => q.slot === t); return x.plus > 0 ? L('Schürfer · festgehalten', 'Prospector · held fast') : !m || C.n < 2 ? L('Schürfer', 'Prospector') : m.me ? L('Schürfer · hört dich', 'Prospector · hears you') : L(`Schürfer · hört ${m.name}`, `Prospector · hears ${m.name}`); }

  /** Niemand steht im anderen: Wer näher als eine Armlänge kommt, weicht von selbst ein Stück; jeder schiebt nur sich */
  private apart(dt: number) {
    const g = this.g, E = g.get('eva') as Eva, C = g.crew; if (g.mode !== 'eva' || !E?.active || E.locked || E.clip || !E.grounded || E.state !== 'ground' || C.my.station === 'down') return;
    for (const m of C.members) { const b = m.me || m.lost || m.gap > 1 || m.station === 'down' ? null : m.body; if (!b || b.dive || b.state !== 'ground' || b.clip) continue; const d = _o.copy(E.pos).sub(b.pos), h = d.dot(E.up); if (Math.abs(h) > 1.2 || d.lengthSq() > 2) continue; d.addScaledVector(E.up, -h); let l = d.length(); if (l > BRAWL.arm) continue; if (l < 0.02) { d.copy(E.face).cross(E.up).multiplyScalar(C.me < m.slot ? 1 : -1); l = d.length() || 1; } const r = E.pos.length(); E.pos.addScaledVector(d, Math.min((BRAWL.arm - l) * 0.5, 0.8 * dt) / l).setLength(r); }
  }

  // ---------- Senden ----------
  update(dt: number) {
    if (dt <= 0 || !this.M) return; this.apart(dt); const C = this.g.crew, now = C.now(), my = C.my, a: Prospector[] = []; let f = 0, beam = 0; for (const [id, F] of this.m) { const x = this.M.get(id); if (!x) continue; if (F.mine && x.placed && (!x.off || x.dead < 5)) a.push(x); if ((F.f > 0 || F.lit) && F.f >= f) { f = F.f; beam = this.code(id); } } if (beam) { my.beam = beam; my.fill = f; } else if (my.beam > 6) my.beam = my.fill = 0;
    if (!a.length) { C.put('o', null); return; } if (a.length > 2 && my.body) a.sort((p, q) => p.pos.distanceTo(my.body!.pos) - q.pos.distanceTo(my.body!.pos)); C.put('o', a.slice(0, 2).map((x): MachinePacket => ({ id: x.id, phase: x.phase, awake: x.awake, off: x.off, open: x.open, battery: x.battery, held: x.plus > 0, hits: x.hits, need: x.need, target: this.of(x.id).target, t: Math.max(0, now - x.t), ring: x.ring >= 0 ? Math.max(0, now - x.ring) : null, pos: x.pos, fwd: x.fwd, horn: x.hornYaw, fill: x.fill, speed: x.v, listen: x.listen })));
  }
}
const _s = newSample(), _u = new Vector3(), _v = new Vector3(), _o = new Vector3(), _c = new Vector3(), _e = new Vector3(), _n = new Vector3();
