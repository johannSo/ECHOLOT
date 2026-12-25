import { Quaternion, Vector3 } from 'three';
import type { CrewGame, Head, HeadsApi, IceCrewApi, IcePacket, IcePiece, Member } from './types'; import { HEADS } from './types';
import { ICE, type IceFight, type Piece } from '../game/ice'; import { clamp } from '../core/math'; import { L } from '../core/i18n';
/** Zahlen des Eiskampfs zu mehreren (s, m, rad) */
export const TEAM = { /** Verlust je Treffer */ cost: 0.15, /** so lange zählt ein Strahl noch, nachdem das Stück da ist: So viel braucht die Leitung */ late: 0.3, /** so lange wartet ein Schütze höchstens auf die Bestätigung des Hosts */ wait: 0.8, /** drei Wellen: Beginn der ersten, Abstand, Dauer */ first: 2.5, every: 12.2, span: 8.8, /** wie weit neben der Nase Eis auftaucht: zu zweit, ab drei */ two: (70 * Math.PI) / 180, more: (110 * Math.PI) / 180, /** so weit steht das nächste Stück für denselben höchstens vom letzten entfernt */ turn: (95 * Math.PI) / 180 } as const;
/** ein Platz für ein Stück */
interface Slab { t0: number; /** seit wann frei */ free: number; readonly from: Vector3; readonly by: number[]; own: number; /** eigener Strahl zuletzt */ shot: number; /** hier schon zerlegt, der Host weiß es noch nicht: seit */ claim: number; /** Host: am Rumpf, Frist läuft bis */ due: number }
/** Eiskampf zu mehreren (docs/CREW.md 4, 6.2). Der Host wirft das Eis und urteilt; die Bahnen folgen überall aus derselben Uhr. Jeder füllt seinen eigenen Strahl, zusammen geht es schneller. Zerlegt oder am Rumpf zerplatzt sieht jeder sofort, was es kostet, sagt der Host */
export class IceCrew implements IceCrewApi {
  name = 'icecrew'; /** Strahlen der anderen */ readonly rays: { from: Vector3; to: Piece }[] = []; /** woher mein Strahl kommt, relativ zum Schiff; null = Bug */ get muzzle(): Vector3 | null { const v = this.g.view; return this.heads.on ? _m.copy(v.pos).addScaledVector(_a.set(0, -0.5, 0).applyQuaternion(v.quat), 1).sub(this.g.ship.pos) : null; } plan: [number, 0 | 1][] = ICE.plan; private s: Slab[] = Array.from({ length: 6 }, () => ({ t0: 0, free: 0, from: new Vector3(), by: [0, 0, 0, 0], own: 0, shot: 0, claim: 0, due: 0 })); private given: (number | null)[] = [null, null, null, null]; private last = Array.from({ length: 4 }, () => new Vector3()); private seen: IcePacket | null = null; private lead = false; private end: { p: IcePacket; till: number } | null = null; private side = 1; private pool = Array.from({ length: 4 }, () => new Vector3());
  constructor(readonly g: CrewGame) { }
  private get I(): IceFight { return this.g.get('ice'); } private get heads(): HeadsApi { return this.g.crew.heads; }
  fill(slot: number): number { const p = this.I?.pieces[slot - 1]; return p?.live ? p.crack : 0; }

  // ---------- Anfang und Ablauf ----------
  /** drei Wellen für so viele, wie gerade mitspielen. In jeder kommt das Eis in Salven, für jeden ein Stück, eins davon ein Block: erst hat jeder zu tun, dann hilft man sich. Danach weiter in ruhigerem Takt, falls noch Probe fehlt */
  private course(): [number, 0 | 1][] { const C = this.g.crew, n = (this.size = C.scale.ice), m = clamp(C.n, 1, 4), a: [number, 0 | 1][] = []; for (let w = 0; w < 3; w++) { const k = Math.floor(n / 3) + (w < n % 3 ? 1 : 0), v = Math.max(2, Math.round(k / m)); for (let j = 0; j < k; j++) { const r = Math.floor((j * v) / k), at = j - Math.ceil((r * k) / v); a.push([TEAM.first + w * TEAM.every + (r * TEAM.span) / Math.max(1.5, v - 1) + at * 0.55, at === 1 && (w > 0 || r > 0) ? 1 : 0]); } } for (let t = 42, j = 0; t < 63; t += 40 / n, j++) a.push([t, j % 3 === 2 ? 1 : 0]); return a; }
  begin(I: IceFight) { this.plan = this.course(); this.spare = 0; this.given.fill(null); this.seen = null; this.lead = false; this.end = null; const now = this.g.crew.now(); for (const s of this.s) { s.t0 = s.own = s.shot = s.claim = s.due = 0; s.free = now - 9; s.by.fill(0); } for (const v of this.last) v.set(0, 0, 0); /* wer später dazukommt oder neu lädt, steigt mitten ein */ const q = this.g.crew.feed('ice'); if (this.g.crew.host && q && q.state !== 'fertig' && q.state !== 'aus') this.adopt(I, q); }
  private adopt(I: IceFight, p: IcePacket) { I.t = p.t; I.sample = p.sample; I.hits = p.hits; I.broken = p.broken; this.seen = p; }
  private wave(i: number) { const n = this.size; return i >= n ? 3 : i >= Math.ceil(n / 3) + Math.ceil((n - 1) / 3) ? 3 : i >= Math.ceil(n / 3) ? 2 : 1; }

  /** je Bild aus game/ice.ts, solange der Kampf läuft oder wartet */
  step(I: IceFight, dt: number) {
    const C = this.g.crew, now = C.now(); if (C.host && !this.lead) { /* neuer Host: Was schon am Rumpf war, kostet nichts */ this.lead = true; while (I.next < this.plan.length && this.plan[I.next][0] <= I.t) I.next++; for (const s of this.s) s.due = 0; } else if (!C.host) this.lead = false;
    if (!C.host) this.hear(I); if (I.state !== 'läuft') return;
    I.t += dt; I.sample = Math.min(1, I.sample + (dt / ICE.fill) * (I.tail ? ICE.rush : 1)); if (C.host) this.throw(I); else while (I.next < this.plan.length && this.plan[I.next][0] <= I.t) I.next++;
    this.rays.length = 0; I.urgent = I.hot = null; let best = 1e9; I.pieces.forEach((p, k) => {
      const s = this.s[k]; if (s.due && C.host) this.judge(I, p, s, k, now); if (!p.live) return; const age = now - s.t0; p.age = Math.max(0, age); p.left = ICE.eta - age; p.off.copy(s.from).addScaledVector(p.vel, age); p.q.setFromAxisAngle(p.spin, p.w * (age + 9)); this.sum(p, s, k);
      if (p.glow > 0.99 && now - s.shot < 0.1) I.hot = p; p.glow = Math.max(0, p.glow - dt * 3.5); this.friends(p, k); if (C.host && p.crack >= 1) { this.broke(I, p, s, now); return; } if (p.off.length() < I.hull(p.off) + p.r * 0.7 || p.left < -0.5) { this.land(I, p, s, k, now); return; }
      const w = p.left + this.far(p, k) - (p === this.was ? 0.6 : 0); if (w < best) { best = w; I.urgent = p; }
    });
    this.was = I.urgent; I.target = I.urgent ? I.pos(I.urgent) : null; I.setFight(true); I.steer(dt); I.frame(dt); if (C.host && (I.sample >= 1 || I.t >= ICE.cap)) I.finish();
  }
  private was: Piece | null = null; /** so viele Stücke sind geplant; Anteil, der wegfällt */ private size = 11; private spare = 0;

  // ---------- Strahl ----------
  /** eigener Strahl liegt an. Zerlegt ist, was hier voll ist: Der Host hört es gleich */
  shoot(I: IceFight, p: Piece, dt: number) { const C = this.g.crew, k = I.pieces.indexOf(p), s = this.s[k], now = C.now(); s.shot = now; s.own = Math.min(1, s.own + (dt / (p.big ? ICE.big : ICE.small)) * C.heads.boost('beam', C.me)); this.sum(p, s, k); if (!p.half && p.crack >= 0.5) { p.half = true; I.emit('crack', p); } if (p.crack >= 1) { s.claim = now; this.broke(I, p, s, now); } }
  /** der stärkste Strahl zählt ganz, jeder weitere mit dem, was er dazutut (scale.beams) */
  private sum(p: Piece, s: Slab, k: number) { const C = this.g.crew, B = C.scale.beams; for (const m of C.members) s.by[m.slot] = m.me ? s.own : m.beam === k + 1 && !m.lost && C.now() - s.t0 > 0.5 ? Math.max(s.by[m.slot], m.fill) : s.by[m.slot]; let f = 0; [...s.by].sort((a, b) => b - a).forEach((x, i) => { f += x * (B[i] - (B[i - 1] ?? 0)); }); p.crack = Math.min(1, f); }
  private friends(p: Piece, k: number) { const C = this.g.crew; for (const m of C.members) { if (m.me || m.lost || m.beam !== k + 1 || !C.figure(m.slot)?.scanning) continue; p.glow = Math.max(p.glow, 0.9); const h = this.heads.pose(m.slot, _pose), v = this.pool[this.rays.length]; if (v) this.rays.push({ from: h ? v.copy(_pose.pos).addScaledVector(_a.set(0, -0.5, 0).applyQuaternion(_pose.quat), 1).sub(this.g.ship.pos) : v.set(0, -1.7, -7.6).applyQuaternion(this.g.ship.quat), to: p }); } }

  // ---------- Was aus einem Stück wird ----------
  private leave(p: Piece, s: Slab, now: number) { p.live = false; s.free = now; }
  private broke(I: IceFight, p: Piece, s: Slab, now: number) { this.leave(p, s, now); s.due = 0; if (this.g.crew.host) I.broken++; I.fx?.burst(p, false); I.emit('break', p); }
  /** am Rumpf: zerplatzt überall im selben Augenblick. Lag gerade noch ein Strahl darauf, wartet der Host, was er ausgerichtet hat */
  private land(I: IceFight, p: Piece, s: Slab, k: number, now: number) { if (now - s.t0 > ICE.eta + 2) { this.leave(p, s, now); return; } /* war weg: kostet nichts */ I.fx?.burst(p, true); this.leave(p, s, now); if (!this.g.crew.host) return; s.due = now + (this.g.crew.members.some((m) => (m.me ? now - s.shot < 0.3 : m.beam === k + 1 || s.by[m.slot] > 0.05)) ? TEAM.late : 0); this.judge(I, p, s, k, now); }
  private judge(I: IceFight, p: Piece, s: Slab, k: number, now: number) { this.sum(p, s, k); if (p.crack >= 1) { s.due = 0; I.broken++; } else if (now >= s.due) { s.due = 0; I.hits++; const calm = this.g.settings.resist === 'ruhig', was = I.sample; if (!calm && !I.shield) I.sample = Math.max(0, I.sample - TEAM.cost); this.struck(I, p, was - I.sample); } }
  /** Treffer: der Schreck ist Sache des Einzelnen (Gegenwehr „ruhig“), der Verlust Sache des Hosts */
  private struck(I: IceFight, p: Piece, lost: number) {
    const g = this.g, s = g.ship, calm = g.settings.resist === 'ruhig', fl = g.get('flight'); I.lost = lost; I.loss = 1.8; fl?.addShake?.(calm ? 0.18 : p.big ? 1.1 : 0.7); if (g.crew.pilot && !calm) { const k = p.big ? 0.16 : 0.09; _a.copy(p.off).normalize().applyQuaternion(_q.copy(s.quat).invert()); s.rate.x += k * (_a.y > 0 ? -1 : 1); s.rate.z += k * (_a.x > 0 ? 1 : -1); } I.emit('hit', p, { calm });
    /* wer in diese Richtung sah, hat jetzt Eis auf der Scheibe */ if (!calm && this.heads.on && _a.set(0, 0, -1).applyQuaternion(g.view.quat).angleTo(p.off) < 1.1) g.crew.repair.offer('eis', [g.crew.me]);
  }

  // ---------- Host wirft ----------
  private throw(I: IceFight) { while (I.next < this.plan.length && I.t >= this.plan[I.next][0]) { const i = I.next, no = I.over, late = I.t - this.plan[i][0] > 1.5; I.next++; if (no || late) continue; /* einer weniger an Bord: gleich weniger Eis */ this.spare += Math.max(0, 1 - this.g.crew.scale.ice / this.size); if (this.spare >= 1) this.spare--; else this.toss(I, !!this.plan[i][1]); } }
  /** Jedes Stück gilt jemandem: reihum allen, die wach an Bord sind, und zwar da, wo dieser Kopf es sehen kann */
  private toss(I: IceFight, big: boolean) {
    const g = this.g, C = g.crew, now = C.now(); let k = -1; this.s.forEach((s, i) => { if (!I.pieces[i].live && !s.due && now - s.free > 1 && (k < 0 || s.free < this.s[k].free)) k = i; }); if (k < 0) return; const all = C.active.filter((m) => !m.body), low = Math.min(...all.map((m) => this.given[m.slot] ?? 1e9)); let who: Member | null = null; for (const m of all) { const n = (this.given[m.slot] ??= low > 1e8 ? 0 : low); if (!who || n < this.given[who.slot]!) who = m; } if (who) this.given[who.slot]!++;
    const d = this.aim(who), r = (big ? ICE.rb : ICE.rs) * (0.9 + 0.2 * Math.random()), off = _b.copy(d).multiplyScalar(ICE.far), end = I.hull(d) + r * 0.6, vel = _c.copy(d).multiplyScalar(end).add(_a.set(Math.random() - 0.5, Math.random() - 0.5, Math.random() - 0.5).multiplyScalar(2.4)).sub(off).divideScalar(ICE.eta); this.fresh(I, { slot: k, big, seed: Math.floor(Math.random() * 65535), t0: now, off, vel, r });
  }
  /** Richtung (Ref-Achsen) für ein Stück, das m abwehren soll */
  private aim(m: Member | null): Vector3 {
    const g = this.g, s = g.ship, C = g.crew, h = m && HEADS.includes(m.station as Head) ? (m.station as Head) : null, max = C.n <= 2 ? TEAM.two : TEAM.more, dip = -Math.sqrt(Math.max(0, 1 - (g.world.ref.R / s.pos.length()) ** 2)), was = this.last[m?.slot ?? 0], up = _a.copy(s.pos).normalize(), d = _d; this.side = -this.side;
    for (let i = 0; i < 14; i++) {
      if (!h) { /* am Steuer: vor der Nase wie allein */ const a = 0.08 + (ICE.cone - 0.08) * Math.random(), u = -0.12 + 0.87 * Math.random(); d.set(Math.cos(u) * this.side, Math.sin(u), 0).multiplyScalar(Math.sin(a)); d.z = -Math.cos(a); }
      else { const [lo, hi, from] = h === 'mast' ? [0.2, 1.05, 0.3] : h === 'belly' ? [-0.8, -0.03, 0.3] : [-0.3, 0.6, max * 0.6], y = (from + (max - from) * Math.random()) * (Math.random() < 0.5 ? -1 : 1), p = lo + (hi - lo) * Math.random(); d.set(-Math.sin(y) * Math.cos(p), Math.sin(p), -Math.cos(y) * Math.cos(p)); if (Math.acos(clamp(-d.z, -1, 1)) > max + 0.02) continue; }
      d.applyQuaternion(s.quat); if (h && !this.heads.sees(_e.copy(s.pos).addScaledVector(d, ICE.far), h)) continue; /* lieber vor schwarzem Himmel als vor dem hellen Mond, lieber nicht ganz auf der anderen Seite */ if (i < 7 && (d.dot(up) < dip + 0.03 || (was.lengthSq() && was.angleTo(d) > TEAM.turn))) continue; break;
    } was.copy(d); return d;
  }
  /** neues Stück, beim Host geworfen oder von ihm gehört */
  private fresh(I: IceFight, q: IcePiece) {
    const p = I.pieces[q.slot], s = this.s[q.slot], r = (n: number) => { const x = Math.sin((q.seed + 1) * 12.9898 + n * 78.233) * 43758.5453; return x - Math.floor(x); }; this.seed[q.slot] = q.seed; s.t0 = q.t0; s.from.copy(q.off); s.by.fill(0); s.own = s.shot = s.claim = s.due = 0; p.live = true; p.big = q.big; p.half = false; p.r = q.r; p.seed = 1 + (q.seed % 5000) / 100; p.crack = p.glow = 0; p.age = 0; p.left = ICE.eta; p.off.copy(q.off); p.vel.copy(q.vel); p.spin.set(r(1) - 0.5, r(2) - 0.5, r(3) - 0.5).normalize(); p.w = (q.big ? 0.35 : 0.8) + 0.8 * r(4);
    let i = 0; while (i < this.plan.length && this.plan[i][0] <= I.t + 0.5) i++; const w = this.wave(i - 1); if (w > I.wave) I.emit('wave', undefined, { n: (I.wave = w) }); I.emit('spawn', p);
  }

  // ---------- Die anderen hören zu ----------
  private hear(I: IceFight) {
    const C = this.g.crew, q = C.feed('ice'), now = C.now(); if (!q || q === this.seen) return; const old = this.seen; if (q.state === 'fertig') { if (I.t > 3 || !old) { I.sample = q.sample; I.hits = q.hits; I.broken = q.broken; this.seen = q; I.finish(); } return; } if (q.state === 'aus') return; this.seen = q; if (q.state === 'pause') { if (I.state === 'läuft') I.pause(); } else if (I.state === 'pause' && this.g.mode === 'flight') I.state = 'läuft';
    if (Math.abs(I.t - q.t) > 0.5) I.t = q.t; const lost = I.sample - q.sample, more = q.hits - I.hits; I.hits = q.hits; I.broken = q.broken; if (lost > 0.03 || q.sample > I.sample) I.sample = q.sample; if (I.state !== 'läuft') return;
    if (old && more > 0) { /* das Stück, das hier zuletzt am Rumpf zerplatzte oder gerade ankommt */ let j = -1; I.pieces.forEach((p, k) => { const s = this.s[k]; if (s.t0 && !(s.claim && !p.live) && (j < 0 || Math.abs(now - s.t0 - ICE.eta) < Math.abs(now - this.s[j].t0 - ICE.eta))) j = k; }); if (j >= 0) { const p = I.pieces[j]; if (p.live && p.left < 0.6) { I.fx?.burst(p, true); this.leave(p, this.s[j], now); } this.struck(I, p, Math.max(0, lost)); } }
    for (const x of C.feed('i') ?? []) { const s = this.s[x.slot]; if (q.live & (1 << x.slot) && Math.abs(x.t0 - s.t0) > 0.05 && Math.abs(now - x.t0) < ICE.eta) this.fresh(I, x); } I.pieces.forEach((p, k) => { const s = this.s[k], on = !!(q.live & (1 << k)); if (p.live && !on && now - s.t0 > 0.6 && p.left > 0.15) { this.broke(I, p, s, now); } if (!on && s.claim) s.claim = 0; });
  }

  // ---------- Wer nimmt was ----------
  /** Zuschlag in s auf ein Stück, das eher ein anderer nimmt */
  private far(p: Piece, k: number): number { const g = this.g, C = g.crew, h = this.heads.head; let w = 0; _e.copy(p.off).applyQuaternion(_q.copy(g.ship.quat).invert()).normalize(); if (h) { if (!this.heads.sees(_a.copy(g.ship.pos).add(p.off), h)) w += 7; if (h === 'mast' ? _e.y < 0.05 : h === 'belly' ? _e.y > 0.05 : -_e.z > 0.6) w += 2.5; } else if (_e.z > -0.6) w += 6; if (C.members.some((m) => !m.me && !m.lost && m.beam === k + 1)) w += p.big ? 0.5 : 2; return w; }
  /** Richtung vom Schiff aus, für alle dieselbe: so kann man es den anderen zurufen */
  where(p: Piece): string { _e.copy(p.off).applyQuaternion(_q.copy(this.g.ship.quat).invert()).normalize(); const y = Math.atan2(_e.x, -_e.z), a = Math.abs(y), v = _e.y > 0.22 ? L('oben', 'high') : _e.y < -0.22 ? L('unten', 'low') : '', s = a < 0.35 ? L('Voraus', 'Ahead') : a > 2.7 ? L('Achtern', 'Astern') : y > 0 ? L('Steuerbord', 'Starboard') : L('Backbord', 'Port'); return v ? `${s}, ${v}` : s; }
  get free(): Head | null { const C = this.g.crew, h = this.heads.head; if (!h || !this.mate(h)) return null; return HEADS.find((x) => x !== h && !C.members.some((m) => !m.me && !m.lost && m.station === x)) ?? null; }
  /** wer vor mir am selben Kopf sitzt: Der bleibt, der andere wechselt */ private mate(h: Head): Member | undefined { const C = this.g.crew; return C.members.find((m) => !m.me && !m.lost && !m.away && m.station === h && m.slot < C.me); }
  sky(): string | null {
    const h = this.heads.head, f = this.free, k = f ? 2 + HEADS.indexOf(f) : 0; if (!h) return null; if (f) { const n = this.mate(h)!.name; return f === 'mast' ? L(`${n} sitzt schon hier. Oben ist noch frei: ${k}`, `${n} is already here. The top is still free: ${k}`) : f === 'belly' ? L(`${n} sitzt schon hier. Unten ist noch frei: ${k}`, `${n} is already here. The belly is still free: ${k}`) : L(`${n} sitzt schon hier. Hinten ist noch frei: ${k}`, `${n} is already here. The stern is still free: ${k}`); }
    return h === 'mast' ? L('Dein Himmel: alles oben', 'Your sky: everything above') : h === 'belly' ? L('Dein Himmel: alles unten', 'Your sky: everything below') : L('Dein Himmel: alles hinten', 'Your sky: everything behind');
  }
  /** Tastenzeile am Kopf, der Himmel dazu steht darunter (sky); null = wie allein */
  hint(I: IceFight): string | null { const C = this.g.crew, h = this.heads.head; if (C.pilot || !h || I.state !== 'läuft') return null; const pad = this.g.input.onPad, k = pad ? L('X  auf das Eis halten', 'X  hold on the ice') : L('R  auf das Eis halten', 'R  hold on the ice'); return k; }

  // ---------- Senden ----------
  update(dt: number) {
    const I = this.I, C = this.g.crew, my = C.my; if (dt <= 0 || !I) return; const now = C.now(), on = I.state === 'läuft'; let beam = 0, fill = 0, at = -1; if (on) this.s.forEach((s, k) => { /* erst melden, was zerlegt ist, bis der Host es weiß */ if (s.claim && now - s.claim < TEAM.wait && !C.host) { if (at < 0 || s.claim < this.s[at].claim || !this.s[at].claim) { at = k; beam = k + 1; fill = 1; } } else if (now - s.shot < 0.15 && I.pieces[k].live && !(at >= 0 && this.s[at].claim)) { at = k; beam = k + 1; fill = s.own; } }); if (beam) { my.beam = beam; my.fill = fill; } else if (my.beam > 0 && my.beam <= 6) my.beam = my.fill = 0;
    if (!on) this.rays.length = 0; if (!C.host) { this.end = null; return; } const pack = (state: IcePacket['state']): IcePacket => ({ state, live: I.pieces.reduce((a, p, k) => a | (p.live || this.s[k].due ? 1 << k : 0), 0), t: Math.min(600, I.t), sample: I.sample, hits: Math.min(255, I.hits), crack: I.pieces.map((p) => (p.live ? p.crack : 0)), broken: I.broken });
    if (I.state === 'aus') { if (this.end && now < this.end.till) C.put('ice', this.end.p); else { this.end = null; C.put('ice', null); } C.put('i', null); return; } const p = pack(I.state); if (I.state === 'fertig') this.end = { p, till: now + 3 }; C.put('ice', p); const a: IcePiece[] = []; I.pieces.forEach((q, k) => { if (q.live) a.push({ slot: k, big: q.big, seed: this.seed[k] ?? 0, t0: this.s[k].t0, off: this.s[k].from, vel: q.vel, r: q.r }); }); C.put('i', on && a.length ? a : null);
  }
  private seed: number[] = [];
}
const _m = new Vector3(), _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _d = new Vector3(), _e = new Vector3(), _q = new Quaternion(), _pose = { pos: new Vector3(), quat: new Quaternion() };
