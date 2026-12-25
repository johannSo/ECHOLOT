import { Vector3 } from 'three';
import type { Game } from '../core/game';
import type { AudioEngine, LoopHandle, Medium, PlayOpts, Shot } from './AudioEngine';
import { BAR } from './AudioEngine';
import { saturate, smoothstep } from '../core/math';
/**
 * Alles, was in der Welt klingt – und nur auf dem Weg, auf dem es dort klingen kann. Außen im Vakuum trägt nichts außer Boden, Stiefel und Anzug.
 * Dauergeräusche folgen den Messwerten von Schiff, Anzug und Kapsel; Einzelgeräusche kommen aus Ereignissen.
 */
const P = { gain: 0, rate: 1, lowpass: 20000 }, O: PlayOpts = {}, _v = new Vector3(), _r = new Vector3();
const WIND: Record<string, [id: string, ruhe: number]> = { mars: ['wind_mars_loop', 0.65], titan: ['wind_titan_loop', 0.34], venus: ['wind_venus_loop', 0.45], earth: ['wind_titan_loop', 0.3], jupiter: ['wind_jupiter_loop', 0.5], saturn: ['wind_jupiter_loop', 0.45], uranus: ['wind_jupiter_loop', 0.4], neptune: ['wind_jupiter_loop', 0.55] };
const rnd = (a: number, b: number) => a + Math.random() * (b - a);
interface Near { site: string; anchor: string; body: string; range: number; k: number; pos: Vector3 | null }

export class Foley {
  /** Bordstrom 0..1 */ power = 1; private powerTo = 1; private powerRate = 0.6; private medium: Medium = 'menu'; private air: [number, number] = [0, 0]; private airK = -1; private quant = 0;
  private wind = ''; private gustT = 0; private gust = 0.5; private gustTo = 0.5; private rcsT = 0; private creakT = 20; private gLast = 1; private stress = 0; private warnT = 0; private slowT = 0; private bubbleT = 3; private crackT = 12; private callT = 8; private choirAt = 0; private diving = false; private rising = false; private bar = -1; private scanning = false; private exert = 0; private dead = 0;
  private near: Near[] = [{ site: 'damascus', anchor: 'fans', body: 'enceladus', range: 30, k: 0, pos: null }, { site: 'ligeia', anchor: 'film', body: 'titan', range: 45, k: 0, pos: null }, { site: 'jupiter_wolken', anchor: 'schweber', body: 'jupiter', range: 1500, k: 0, pos: null }];
  constructor(private g: Game, private e: AudioEngine) { }

  private set(id: string, gain: number, rate = 1, lowpass = 20000, key = id) { const L = this.e.loop(id, key); this.apply(L, gain, rate, lowpass); }
  private apply(l: LoopHandle, gain: number, rate: number, lowpass: number) { P.gain = gain; P.rate = rate; P.lowpass = lowpass; l.set(P); }
  /** Einzelklang ohne neue Objekte */
  one(id: string, gain = 1, rate = 1, lowpass = 20000, pan = 0, at?: number, bus?: PlayOpts['bus']) { O.gain = gain; O.rate = rate; O.lowpass = lowpass; O.pan = pan; O.at = at; O.bus = bus; return this.e.play(id, O); }

  /** Kabine erwacht oder schläft ein (Handlung) */
  boot(on: boolean, sound = true) { this.powerTo = on ? 1 : 0; this.powerRate = on ? 0.14 : 0.8; if (!sound) { this.power = this.powerTo; return; } this.one(on ? 'spool_up' : 'spool_down', on ? 0.8 : 0.5); }

  /** Luftdruck am Ort. Die Flugtelemetrie steht beim Aussteigen still, nach Laden oder Sprung ist ihr Wert alt: draußen direkt aus der Atmosphäre lesen */
  /** für action.ts */ get pressure() { return this.pa(); }
  /** Strom weg für t Sekunden */ dark(t: number) { this.dead = Math.max(this.dead, t); }
  /** von den Füßen gerissen: Atem geht eine Weile schwer */ winded() { this.exert = Math.max(this.exert, 0.85); }
  /** 0..1: Strahl lädt an einem Gegner, das Suchgeräusch tritt zurück */ charging = 0; /** 0..1 Rauschen im Trägerbetrieb, −1 = Herzschlagbetrieb */ hiss = -1;
  private pa() { const g = this.g, s = g.ship; if (!g.get('eva')?.active) return s.pressure; const b = g.world.ref, at = g.atmos; return !b.atmo ? 0 : at && at.body.id === b.id ? at.pressure(s.alt) : b.atmo.p0; }

  private media() {
    const g = this.g, e = this.e; let m: Medium = 'cabin'; const p = this.pa(); if (g.mode === 'menu' || g.mode === 'boot') m = 'menu'; else if (g.get('eva')?.active) m = p > 100 ? 'suit_air' : 'suit_vacuum'; else if (g.get('dive')?.active || this.diving) m = 'water'; else if (g.get('flight')?.cam === 'chase' && g.mode !== 'cruise') m = p > 150 ? 'chase_air' : 'chase_vacuum';
    // Dichte Luft trägt mehr und höher; Marsluft (6 hPa CO₂) ist leise und verschluckt alles über 1–2 kHz, sehr dichte Luft wird wieder dumpf
    const k = Math.round(saturate((Math.log10(Math.max(p, 1)) - 1.7) / 3.3) * 12) / 12, need = m === 'suit_air' || m === 'chase_air'; if (m !== this.medium || (need && k !== this.airK)) { this.airK = k; let a: [number, number] | null = null; if (need) { a = this.air = [0.3 + 0.7 * k, p > 1e6 ? 3400 : p > 1.2e5 ? 5400 : 500 * Math.pow(18, k)]; } const was = this.medium; this.medium = m; e.setMedium(m, was === 'menu' ? 1.5 : m === 'water' || was === 'water' ? 2 : 0.7, a); }
  }

  update(dt: number, amb: number) {
    const g = this.g, e = this.e; if (!e.running) return; this.media(); if (dt <= 0) return; this.power += Math.sign(this.powerTo - this.power) * Math.min(Math.abs(this.powerTo - this.power), dt * this.powerRate); this.dead = Math.max(0, this.dead - dt); this.impulses(dt, amb);
    this.quant -= dt; if (this.quant > 0) return; const h = 0.05 - this.quant; this.quant = 0.05; this.loops(h, amb);
  }
  private loops(dt: number, amb: number) {
    const g = this.g, s = g.ship, eva = g.get('eva'), dive = g.get('dive'), cr = g.get('cruise'), on = g.mode !== 'menu' && g.mode !== 'boot', out = !!eva?.active, sub = on && !!(dive?.active || this.diving), ship = on && !sub ? 1 : 0, pw = this.power * (this.dead > 0 ? 0 : 1), body = g.world.ref.id, p = this.pa(), dens = saturate((Math.log10(Math.max(p, 1)) - 1.5) / 3.5);
    // Schiff: Lüftung, Elektronik, Pumpen
    const seat = ship * (out ? 0 : 1) * pw; this.set('cabin_loop', seat * (0.75 + 0.25 * amb) * amb, 0.8 + 0.2 * pw); this.set('avionics_loop', seat * 0.8 * amb, 0.7 + 0.3 * pw); this.set('pump_loop', seat * amb * (0.45 + 0.55 * smoothstep(-0.2, 0.5, Math.sin(this.e.now * 0.11) + 0.4 * Math.sin(this.e.now * 0.047))), 1);
    // Triebwerke: durch die Struktur, in Luft zusätzlich als Donner von außen
    const M = ship * saturate(s.thrMain), L = ship * saturate(s.thrLift), T = Math.max(M, L * 0.7); this.set('engine_main_loop', M > 0.01 ? 0.3 + 1.05 * Math.pow(M, 0.7) : 0, 0.82 + 0.28 * M, 420 + 9000 * M * M); this.set('engine_lift_loop', L > 0.01 ? 0.3 + 0.9 * Math.pow(L, 0.7) : 0, 0.88 + 0.2 * L, 600 + 7000 * L); this.set('engine_atmo_loop', T * dens * 0.8, 0.85 + 0.2 * T);
    const c = cr?.active ? saturate(cr.progress * 12) * saturate((1 - cr.progress) * 9) : 0; this.set('cruise_loop', ship * c * 0.62, 0.9 + 0.12 * c);
    // Luft an der Hülle: Staudruck, Böen, Glühen
    this.gustT -= dt; if (this.gustT <= 0) { this.gustT = rnd(1.5, 6); this.gustTo = Math.pow(Math.random(), 1.6); } this.gust += (this.gustTo - this.gust) * Math.min(1, dt * 0.7); const W = WIND[body], v = out ? 0 : s.speed, q = Math.log10(p * v * v + 1), press = saturate((q - 5.4) / 4.4), calm = W && p > 100 ? W[1] * dens * (0.35 + 0.65 * this.gust) : 0, w = Math.max(calm, Math.pow(press, 1.4)); if (this.wind && this.wind !== W?.[0]) this.set(this.wind, 0); this.wind = W?.[0] ?? ''; if (W) this.set(W[0], on && !sub ? w * (out || s.landed ? 0.9 : 1) : 0, 0.85 + 0.3 * press + 0.12 * this.gust, 900 + 9000 * Math.max(press, this.gust * 0.5));
    const heat = ship * smoothstep(0.03, 0.9, s.hullHeat); this.set('entry_loop', heat * 1.25, 0.8 + 0.35 * heat, 500 + 9000 * heat);
    // Anzug: Lüfter und Atem; der Atem folgt der Anstrengung und wird bei wenig Sauerstoff knapp
    const sv = out ? 1 : 0, low = out ? saturate((0.25 - eva.o2) * 5) : 0; this.exert += (Math.max(eva?.exertion ?? 0, low) - this.exert) * Math.min(1, dt * (0.25 + 0.5 * (eva?.exertion ?? 0))); const x = saturate(this.exert), breath = 0.3 + 0.7 * amb;
    this.set('suit_fan_loop', sv * (0.35 + 0.65 * amb) * amb); this.set('breath_calm_loop', sv * breath * Math.cos(x * 1.45) * 0.8, 0.94 + 0.3 * x); this.set('breath_exert_loop', sv * breath * Math.sin(x * 1.45) * 0.85, 0.82 + 0.35 * x); const jet = out ? saturate(eva.jet.length() / 3) : 0; this.set('geyser_loop', jet * 0.35, 1.5, 1400, 'suitjet');
    const plume = g.get('plumes')?.here ?? 0; this.set('geyser_loop', on ? saturate(plume * 3) * (out ? 0.8 : 0.5) : 0, 0.8, out ? 900 : 700, 'plume');
    // Kapsel unter dem Eis
    const vel = sub ? (dive?.vel?.length?.() ?? 0) : 0, free = sub && (dive?.phase ? dive.phase === 'water' : !!dive?.active), thr = dive?.thrust ?? saturate(vel * 0.4); this.set('underwater_loop', sub ? 0.22 + 0.4 * amb : 0); this.set('capsule_motor_loop', free ? (0.06 + 0.8 * saturate(thr)) * (0.35 + 0.65 * amb) : 0, 0.8 + 0.35 * saturate(thr) + Math.min(0.2, vel * 0.04)); this.set('melt_loop', sub && !free && !this.rising ? 0.65 : 0);
    // Lebewesen in der Nähe
    this.slowT -= dt; if (this.slowT <= 0) { this.slowT = 0.25; this.proximity(); } this.set('fan_shimmer_loop', this.near[0].k * 0.8); this.set('film_resonance_loop', this.near[1].k * 0.8);
    // Horcher: Grundrauschen, das hinter dem Signal zurücktritt
    const rx = g.get('receiver'); this.set('rx_loop', on && rx?.on ? (this.hiss < 0 ? 0.9 - 0.7 * rx.level : 0.95 * this.hiss) * (0.35 + 0.65 * amb) : 0, 1, 900 + 2200 * (rx?.level ?? 0)); this.set('scan_loop', this.scanning && on ? 0.55 * (1 - 0.7 * this.charging) : 0);
  }
  private proximity() {
    const g = this.g, sites = g.get('sites'); for (const n of this.near) { let k = 0; if (g.world.ref.id === n.body && g.mode !== 'cruise') { let q: any = null; try { q = sites?.site?.(n.site)?.anchor?.(n.anchor) ?? (n.site === 'jupiter_wolken' ? g.get('clouds')?.scene?.(n.site)?.anchor?.(n.anchor) : null); } catch { q = null; } if (q) { n.pos = q; const d = _v.copy(q).sub(g.view.pos).length() / n.range; k = 1 / (1 + d * d * d); if (k < 0.02) k = 0; } } n.k = k; }
  }
  private impulses(dt: number, amb: number) {
    const g = this.g, e = this.e, s = g.ship, eva = g.get('eva'), dive = g.get('dive'), out = !!eva?.active, sub = !!(dive?.active || this.diving), fly = g.mode === 'flight' && !out && !sub, bar = Math.floor((e.now - e.epoch) / BAR), newBar = bar !== this.bar; this.bar = bar;
    if (fly || g.mode === 'cruise') {
      // Steuerdüsen: Stöße, solange geregelt wird; Seite nach Schubrichtung
      const a = s.rcs.length() + s.rcsRot.length(); this.rcsT -= dt; if (a > 0.12 && this.rcsT <= 0) { this.rcsT = rnd(0.24, 0.5); this.one('rcs', 0.18 + 0.4 * Math.min(1, a), rnd(0.92, 1.08), 20000, Math.max(-0.7, Math.min(0.7, -s.rcs.x - s.rcsRot.y * 0.7))); }
      // Struktur: arbeitet bei Lastwechsel, Hitze, Druck; sonst selten
const gd = Math.max(-20, Math.min(20, s.gLoad - this.gLast || 0)); this.gLast += gd * Math.min(1, dt * 2.5); /* nur echte Lastwechsel, kein Zittern */ this.stress += (saturate((Math.abs(gd) - 0.35) * 0.9) + saturate(s.hullHeat) * 0.6 + saturate((s.pressure - 3e5) / 4e6) * 0.5 - this.stress) * Math.min(1, dt * 0.8); this.creakT -= dt * (1 + 6 * Math.min(1, this.stress)); if (this.creakT <= 0) { this.creakT = rnd(30, 85); this.one('creak', (0.22 + 0.5 * Math.min(1, this.stress)) * (0.4 + 0.6 * amb), rnd(0.8, 1.1), 20000, rnd(-0.6, 0.6)); }
      // Warntöne: Sinkrate dringlich, der Rest selten
      this.warnT -= dt; const w = s.warnings; if (w.length && this.warnT <= 0 && fly) { if (w.includes('SINKRATE')) { this.one('ui_warn', 0.5); this.warnT = 1.6; } else { this.one('ui_caution', 0.4); this.warnT = w.includes('FAHRWERK') ? 6 : 25; } } else if (!w.length) this.warnT = Math.min(this.warnT, 0.2);
    }
    if (sub) {
      this.bubbleT -= dt * (0.4 + (dive?.vel?.length?.() ?? 0)); if (this.bubbleT <= 0) { this.bubbleT = rnd(3, 10); this.one('bubbles', rnd(0.2, 0.5), rnd(0.8, 1.15), 20000, rnd(-0.6, 0.6)); }
      const near = this.anchor('singer'), ner = this.anchor('nereus'); this.callT -= dt; if (this.callT <= 0 && dive?.active) { this.callT = rnd(9, 26); const k = 1 / (1 + (near / 160) ** 2); if (k > 0.05) this.one('singer_call', (0.1 + 0.45 * k) * (0.35 + 0.65 * amb), rnd(0.94, 1.06), 700 + 9000 * k, rnd(-0.7, 0.7)); }
      if (newBar && bar % 3 === 0 && dive?.active) { const k = 1 / (1 + (ner / 60) ** 2); if (k > 0.04) this.one('nereus_ping', 0.7 * k * amb * amb, 1, 900 + 6000 * k); if (this.anchor('graze') < 45) this.one('grazer_scrape', 0.5, rnd(0.9, 1.1), 20000, rnd(-0.5, 0.5)); }
    }
    // Eis arbeitet: unter Wasser und beim Gehen auf Europa, Enceladus, Triton (durch die Stiefel)
    const ice = sub || (out && /europa|enceladus|triton/.test(g.world.ref.id)); if (ice) { this.crackT -= dt; if (this.crackT <= 0) { this.crackT = rnd(14, 45); this.one('ice_crack', (sub ? 0.5 : 0.35) * (0.3 + 0.7 * amb) * rnd(0.5, 1), rnd(0.75, 1.05), sub ? 2500 : 500, rnd(-0.8, 0.8), undefined, sub ? 'water' : 'suit'); } }
    if (newBar && this.near[2].k > 0) { const k = this.near[2].k; this.one('floater_breath', 0.9 * k, rnd(0.96, 1.03), 600 + 5000 * k, 0, undefined, 'structure'); }
    if (this.choir === 0 && this.sung.length) { for (const x of this.sung) x.stop(1.4); this.sung.length = 0; }
    if (this.choir > 0 && e.now > this.choirAt) { const at = e.nextBar(0.05) + (Math.random() < 0.5 ? 0 : 1.2); this.choirAt = at + rnd(0.8, 2.2); if (this.sung.length > 5) this.sung.shift(); this.sung.push(this.one(CHOIR[Math.floor(Math.random() * 5)], this.choir * rnd(0.2, 0.42), 1, 20000, rnd(-0.8, 0.8), at)); }
  }
  /** Lichtchor von Triton unter dem Eis (0..1), Tonvorrat A D E G A */ choir = 0; private sung: Shot[] = [];
  private anchor(n: string) { try { const d = this.g.get('dive'), p = d?.active ? d.anchor?.(n) : null; return p ? _r.copy(p).distanceTo(d.pos) : 1e9; } catch { return 1e9; } }

  // ------------------------------------------------------------------ Ereignisse
  /** Klang einer Sohle auf diesem Boden */
  sole(sf: string) { const body = this.g.world.ref.id; return sf === 'metal' ? 'step_rock' : sf === 'ice' || sf === 'snow' ? 'step_ice' : body === 'titan' ? 'step_titan' : body === 'mars' && sf !== 'rock' ? 'step_mars' : sf === 'rock' || sf === 'gravel' ? 'step_rock' : sf === 'sand' ? 'step_sand' : 'step_regolith'; }
  step(ev: { kind: string; foot: string; surface: string; power: number }) {
    const p = this.pa(), sf = ev.surface, id = this.sole(sf);
    // Im Vakuum kommt nur an, was durch Sohle, Bein und Anzug wandert: dumpfer Stoß ohne Knirschen
    const lp = p > 5e4 ? 6500 : p > 100 ? 1700 : 520, pan = ev.foot === 'L' ? -0.14 : 0.14, k = ev.power;
    if (ev.kind === 'scuff') { this.one(id, 0.25 + 0.3 * k, rnd(1, 1.2), lp, pan); return; } this.one(id, 0.35 + 0.75 * k, rnd(0.93, 1.07), sf === 'metal' ? lp * 1.6 : lp, pan); if (ev.kind === 'jump') this.one('jump', 0.35 + 0.4 * k, rnd(0.95, 1.05)); else if (ev.kind === 'land') this.one('land', 0.2 + 0.8 * k, rnd(0.94, 1.04), lp * 1.5); if (Math.random() < 0.55 || k > 0.5) this.one('suit_cloth', 0.35 + 0.5 * k, rnd(0.9, 1.1), 20000, -pan); if (sf === 'metal') this.one('switch', 0.25, 0.6, 1100, pan, undefined, 'suit');
  }
  touchdown(v: number, hard: boolean) { this.one('touchdown', Math.min(1, 0.3 + v * 0.14), rnd(0.96, 1.03)); if (hard) { this.one('impact_hull', 0.45); this.creakT = 0.4; } }
  crash() { this.one('impact_hull', 1.1, 0.95); this.dead = 6; }
  lightning(d: number, power: number) { if (d > 60000) return; this.one('impact_hull', Math.min(0.8, (0.2 + 0.6 * saturate(power)) / (1 + d / 9000)), rnd(0.4, 0.6), 90 + 900 / (1 + d / 3000), rnd(-0.5, 0.5), this.e.now + Math.min(12, d / 900), 'structure'); }
  /** Sonar der Kapsel; das Echo des nächsten Sängers kommt nach der echten Laufzeit (1,48 km/s) */
  sonar(d: number) { this.one('sonar_ping', 0.7); if (d < 900) this.one('sonar_ping', 0.3 / (1 + d / 120), 0.97, 1500, rnd(-0.4, 0.4), this.e.now + 0.05 + (2 * d) / 1480); }
  /** Durchbruch durch die Eisdecke bzw. Auftauchen */ breach() { this.one('bubbles', 1, 0.7); this.one('ice_crack_1', 0.8, 0.7, 2500, 0, undefined, 'water'); this.one('impact_hull', 0.25, 0.7, 700, 0, undefined, 'water'); }
  /** Aufstieg: keine Schmelzfahrt mehr */ ascend(on: boolean) { this.rising = on; if (on) this.one('bubbles', 0.8, 0.85); }
  scan(on: boolean) { this.scanning = on; }
  /** Schmelzfahrt: Kapsel schon zu, dive.active noch nicht */ descend(on: boolean) { this.diving = on; }
}
const CHOIR = ['choir_1', 'choir_2', 'choir_3', 'choir_4', 'choir_5'];
