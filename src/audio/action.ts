import { Vector3 } from 'three';
import type { Game } from '../core/game';
import type { AudioEngine, LoopHandle, LoopSet, PlayOpts, Shot } from './AudioEngine';
import { damp, saturate, smoothstep } from '../core/math';
import type { Foley } from './foley';
/**
 * Kampf, Bauen, Spannung (docs/ACTION.md). Hängt nur an Ereignissen und am Zustand der Systeme; die Systeme rufen selbst keinen Ton.
 * Was in der Welt steht, klingt auf zwei Wegen: durch Boden und Stiefel (dumpf, überall, aber nur solange man steht) und durch die Luft, wo es welche gibt
 * (Mars dünn und dumpf, Titan dicht und klar; Pegel und Grenzfrequenz setzt das Medium der Engine). Messstrahl und Zähler klingen im Helm.
 */
/** Ring: Der Klang ist eine Uhr, die Front geht 10 m / 9 m/s nach Dateianfang vorbei (tools/audio/action.py). Näher dran steigt er später ein */
const RING_AT = 10 / 9, RING_V = 9;
/** Schallgeschwindigkeit draußen (m/s) */ const C: Record<string, number> = { mars: 240, titan: 194, venus: 410 };
const PAN_G = { bus: 'ground', pan: true } as const, PAN_A = { bus: 'air', pan: true } as const, FLAT = {}; const S: LoopSet = {}, O: PlayOpts = {}, _d = new Vector3(), _r = new Vector3(), rnd = (a: number, b: number) => a + Math.random() * (b - a);

export class Action {
  private open: Shot[] = []; private hit: Shot[] = []; private fall: Shot[] = []; private hitT = -1e9; private jamT = -1e9; private fellT = -1e9; private clickT = 0; private creakT = 3; private prev = 0; private chargeT = -1e9; private charge = 0; private drive = 0; private tone = 0; private gust = 0; private contact = 1; private at = new Vector3(); private grp = 0;
  /** Strahl lädt gerade (0..1): das Suchgeräusch tritt zurück */ get charging() { return this.charge; }
  /** laufendes Gefecht 0..1 für die Musik */ get heat() { const g = this.g; let h = 0; for (const n of ['machines', 'ice', 'storm']) { const v = g.get(n)?.heat; if (v > h) h = v; } return Math.min(1, h); }
  constructor(private g: Game, private e: AudioEngine, private f: Foley) { }

  // ------------------------------------------------------------------ Ort
  /** Richtung (−1..1) und Entfernung eines wahren Punkts zum Ohr */
  private bearing(p: Vector3 | null | undefined) { const v = this.g.view; if (!p) { this.d = 6; this.pan = 0.001; return; } _d.copy(p).sub(v.pos); this.d = _d.length(); _r.set(1, 0, 0).applyQuaternion(v.quat); this.pan = (0.8 * _d.dot(_r)) / Math.max(this.d, 1.5) || 0.001; } private d = 6; private pan = 0;
  private get pa() { return this.f.pressure; }
  /** Klang an einem Ort. reach = Entfernung, in der er auf die Hälfte fällt; ground/air = Anteil der Wege */
  world(id: string, pos: Vector3 | null | undefined, gain = 1, reach = 14, o: { rate?: number; from?: number; ground?: number; air?: number; delay?: number } = {}): Shot[] {
    this.bearing(pos); const d = this.d, p = this.pa, k = gain / (1 + (d / reach) ** 1.5), now = this.e.now + (o.delay ?? 0), out: Shot[] = []; O.rate = o.rate ?? 1; O.from = o.from ?? 0; O.pan = this.pan;
    if ((o.ground ?? 1) > 0) { O.gain = k * (o.ground ?? 1); O.lowpass = 900 / (1 + d / 45); O.bus = 'ground'; O.at = now; out.push(this.e.play(id, O)); }
    if (p > 100 && (o.air ?? 1) > 0) { O.gain = k * (o.air ?? 1); O.lowpass = p > 5e4 ? 14000 / (1 + d / 70) : 2600 / (1 + d / 14); O.bus = 'air'; O.at = now + d / (C[this.g.world.ref.id] ?? 340); out.push(this.e.play(id, O)); }
    O.from = 0; O.at = undefined; return out;
  }
  private cut(a: Shot[], fade = 0.12) { for (const s of a) s.stop(fade); a.length = 0; }
  private loop(id: string, key: string, o: Parameters<AudioEngine['loop']>[2], gain: number, rate = 1, lowpass = 20000, pan?: number, t = 0.25) { const L: LoopHandle = this.e.loop(id, key, o); S.gain = gain; S.rate = rate; S.lowpass = lowpass; S.pan = pan; S.t = t; L.set(S); }
  /** Drei ferne Schläge durch den Fels, bevor die Maschine zu sehen ist (Mars) */
  knocks(pos?: Vector3 | null, gain = 1) { for (let i = 0; i < 3; i++) this.world(`schuerfer_blow_${i + 1}`, pos, gain * (i === 2 ? 1 : 0.8), 60, { delay: [0, 0.3, 0.65][i], air: 0.25 }); }

  // ------------------------------------------------------------------ Ereignisse
  listen(on: (n: string, h: (p: any) => void) => void) {
    const e = this.e, f = this.f;
    on('machine', (p) => { if (p) this.machine(p.kind, p.n, p.pos); }); on('scan:jam', () => this.jam());
    /* Last in der Hand (story/carry.ts) */ on('prop', (p) => { this.fresh('build'); f.one('suit_cloth', 0.45, 0.95); if (p?.kind === 'take') f.one('post_take', 0.6, 1.1); else if (p?.pos) this.world('post_set', p.pos, 0.7, 10, { ground: 0.5 }); });
    on('post', (p) => { if (p?.kind === 'start') { this.fresh('build'); f.one('suit_cloth', 0.5, 0.9); } else if (p?.kind === 'placed') { f.one('post_set', 0.85); this.world('post_set', p.pos, 0.5, 10, { ground: 0.6 }); } else if (p?.kind === 'taken') f.one('post_take', 0.8); });
    on('ice', (p) => this.ice(p?.kind, !!p?.big, p?.pos, p?.calm)); on('storm', (p) => this.storm(p?.kind, p?.n));
    on('jolt', () => { f.one('bolt_near', 1, rnd(0.94, 1.04), 20000, 0, undefined, 'structure'); f.dark(1.5); f.one('switch', 0.7, 0.8, 20000, 0, e.now + 1.5, 'cabin'); f.one('spool_up', 0.3, 1.7, 20000, 0, e.now + 1.52, 'cabin'); });
    on('mode', () => { this.cut(this.open); this.cut(this.fall, 0.5); }); on('ref', () => { this.cut(this.open); this.cut(this.fall, 0.5); });
  }
  private fresh(group: string) { if (this.e.running) void this.e.preload(group); }
  private jam() { if (this.e.now - this.jamT < 0.25) return; this.jamT = this.e.now; this.charge = 0; for (const n of ['beam_hit_loop', 'scan_loop']) this.loop(n, n, FLAT, 0, 1, 20000, undefined, 0.02); this.f.one('beam_jam', 0.9, rnd(0.97, 1.03)); }
  private machine(kind: string, n: number | undefined, pos?: Vector3) {
    const f = this.f, t = this.e.now;
    switch (kind) {
      case 'wake': this.fresh('machine'); this.world('schuerfer_anchor', pos, 0.45, 18, { rate: 1.12 }); break;
      case 'anchor': this.world('schuerfer_anchor', pos, 0.8, 12); break;
      case 'blow': { const i = Math.max(1, Math.min(3, n ?? 1)); this.world(`schuerfer_blow_${i}`, pos, [0.85, 0.95, 1.15][i - 1], 16); break; }
      case 'ring': { this.bearing(pos); const s = this.d / RING_V; if (this.d < 14) this.world('schuerfer_ring', pos, this.d < 10.5 ? 1.1 : 0.5, 30, { from: Math.max(0, RING_AT - s), delay: Math.max(0, s - RING_AT), air: 0.8 }); break; }
      case 'listen': this.cut(this.open); this.open = this.world('schuerfer_open', pos, 1.25, 14); break;
      case 'close': this.cut(this.open); this.world('schuerfer_close', pos, 0.8, 12, { delay: t - this.hitT < 0.1 ? 0.4 : 0 }); break;
      case 'hit': this.cut(this.open, 0.05); this.hitT = t; this.charge = 0; f.one('beam_confirm', 0.85, 1 + 0.06 * Math.min(2, Math.max(0, (n ?? 1) - 1))); this.hit = this.world('schuerfer_hit', pos, 1, 14); break;
      case 'off': this.cut(this.open, 0.05); if (t - this.hitT < 0.1) this.cut(this.hit, 0.05); this.world('schuerfer_off', pos, 1.1, 18); break;
      case 'struck': f.one('knock_suit', 1); f.winded(); break;
      case 'jam': this.jam(); break;
    }
  }
  /** Eis im freien Raum ist stumm. Der Messstrahl liest aber das Zittern der Oberfläche mit wie ein Lasermikrofon: Bersten klingt im Cockpit, nur ein Treffer kommt durch den Rumpf */
  private ice(kind: string, big: boolean, pos?: Vector3, calm = false) {
    const f = this.f, t = this.e.now; this.bearing(pos); const p = this.pan, d = this.d, k = pos ? 1 / (1 + d / 900) : 0.7;
    if (kind === 'wave') { this.fresh('ice'); f.one('creak', 0.5, 0.75, 20000, rnd(-0.4, 0.4)); } else if (kind === 'spawn') f.one('ui_caution', big ? 0.4 : 0.26, big ? 0.7937 : 1.0595, 20000, p, undefined, 'ui');
    else if (kind === 'crack') f.one('ice_shatter_2', 0.28 * k, 1.7, 5000, p, undefined, 'ui');
    else if (kind === 'break') { f.one('ice_shatter', (big ? 0.95 : 0.7) * k, (big ? 0.78 : 1.05) * rnd(0.95, 1.05), 20000, p, undefined, 'ui'); if (d < 170) for (let i = 0; i < 4; i++) f.one('dust_hit', rnd(0.3, 0.8), rnd(0.6, 1), 20000, p * 0.6 + rnd(-0.3, 0.3), t + d / 75 + rnd(0, 0.5)); }
    else if (kind === 'hit') { f.one('ice_hull', (big ? 1.1 : 0.8) * (calm ? 0.5 : 1), (big ? 0.86 : 1.1) * rnd(0.96, 1.04), 20000, p * 0.7); if (!calm) f.one('ui_warn', 0.35, 1, 20000, 0, t + 0.35); } else if (kind === 'done') f.one('scan_confirm', 0.6);
  }
  private storm(kind: string, n?: number) {
    const s = this.g.get('storm'), f = this.f, m: Vector3 | undefined = s?.mast?.lengthSq?.() > 1 ? s.mast : s?.anchors?.[0], t = this.e.now;
    switch (kind) {
      case 'start': this.fresh('storm'); this.creakT = 5; break; case 'anchor': this.world('anchor_set', s?.anchors?.[n ?? 0] ?? m, 0.9, 14); break;
      case 'creak': this.world('mast_creak', m, this.g.crew ? 0.3 : 1, 16); /* zu mehreren knarrt das Seil selbst: crew/sound.ts */ this.creakT = rnd(1, 1.8); break; case 'front': this.world('mast_creak', m, 0.8, 16, { delay: 0.8 }); this.creakT = 2.5; break;
      case 'fall': this.fall = this.world('mast_fall', m, 1.1, 20); this.fellT = t; break;
      case 'impact': { const first = this.fall.length > 0; this.cut(this.fall, 0.06); this.world('mast_hit', m, first ? 1.1 : 0.4, 20, { rate: first ? 1 : 1.3 }); break; }
      case 'raise': this.world('mast_creak', m, 0.7, 14, { rate: 1.25 }); f.one('suit_cloth', 0.8, 0.85); this.world('post_set', m, 0.8, 14, { delay: 0.7 }); break;
    }
  }

  // ------------------------------------------------------------------ Dauerklänge
  /** je Bild: Bodenkontakt und Zählrohr */
  frame(dt: number) {
    const g = this.g, e = this.e, E = g.get('eva'), up = E?.active ? (E.footH ?? 0) > 0.03 : !g.ship.landed; const c = up ? 0 : 1; if (c !== this.contact) { this.contact = c; e.setContact(c); }
    // Zufällige Abstände wie beim echten Zerfall, etwas im Voraus geplant
    const r = g.get('jolts')?.geiger ?? 0; if (!(r > 0) || dt <= 0) { this.clickT = 0; return; } const out = !!E?.active; if (this.clickT < e.now) this.clickT = e.now - Math.log(1 - Math.random()) / r;
    for (let i = 0; i < 6 && this.clickT < e.now + 0.05; i++) { this.f.one('geiger', (out ? 0.75 : 0.45) * rnd(0.6, 1), rnd(0.96, 1.05), 20000, 0.25, this.clickT); this.clickT += Math.max(0.012, -Math.log(1 - Math.random()) / r); } if (this.clickT > e.now + 1.5 / r + 3) this.clickT = 0;
  }
  /** 20-mal je Sekunde */
  update(dt: number, amb: number) {
    const g = this.g, e = this.e, E = g.get('eva'), out = !!E?.active, body = g.world.ref.id, M = g.get('machines'), m = M?.active;
    if ((this.grp -= dt) <= 0) { this.grp = 1; if (out || m) this.need('machine'); if (out) this.need('build'); if (body === 'jupiter' && g.mode === 'flight') this.need('bolt'); if (g.get('ice')?.state && g.get('ice').state !== 'aus') this.need('ice'); if (body === 'titan') this.need('storm'); }
    // Schürfer rollt: Getriebe und sechs Räder, über Boden und Luft
    const dr = m && !m.off && m.awake !== false && m.phase === 'fahrt' ? (m.v === undefined ? 1 : smoothstep(0.02, 0.9, Math.abs(m.v)) * 0.85 + Math.min(0.35, Math.abs(m.turn ?? 0) * 0.5)) : 0; this.drive = damp(this.drive, Math.min(1, dr), dr > this.drive ? 6 : 9, dt); if (this.drive < 0.004) this.drive = 0; if (this.drive > 0 && m) this.at.copy(m.pos);
    if (this.drive > 0 || this.rolling) { this.rolling = this.drive > 0; this.bearing(this.at); const k = this.drive / (1 + (this.d / 9) ** 1.5), q = 0.72 + 0.32 * this.drive, p = this.pa; this.loop('schuerfer_drive_loop', 'drive_ground', PAN_G, k * 1.5, q, 900 / (1 + this.d / 45), this.pan); this.loop('schuerfer_drive_loop', 'drive_air', PAN_A, p > 100 ? k * 1.1 : 0, q, p > 5e4 ? 14000 / (1 + this.d / 70) : 2600 / (1 + this.d / 14), this.pan); }
    // Messstrahl auf Gegner: steigt mit dem Fortschritt, schweigt, sobald nichts mehr zunimmt
    const sc = g.get('scan'), on = !!sc?.active && !sc.jammed && !!sc.current?.beam, pr = on ? sc.progress : 0; if (on && pr > this.prev + 1e-4) this.chargeT = e.now; this.prev = pr; this.charge = on && e.now - this.chargeT < 0.16 ? 0.25 + 0.75 * saturate(pr) : 0; this.loop('beam_hit_loop', 'beam_hit_loop', FLAT, this.charge > 0 ? 0.35 + 0.75 * pr : 0, 0.75 * Math.pow(2, 1.35 * pr), 1400 + 9000 * pr, undefined, this.charge > 0 ? 0.1 : 0.06);
    // Trägerton: oben setzt sich der Ton durch, das Rauschen verschwindet wie bei einem UKW-Empfänger erst ganz am Schluss (foley.ts)
    const rx = g.get('receiver'), tone = rx?.tone && g.mode !== 'menu' ? rx.level : 0, v = e.isVoicePlaying() ? 0.45 : 1, fl = 1 - 0.4 * (1 - tone) * (0.5 + 0.25 * Math.sin(e.now * 1.45) + 0.25 * Math.sin(e.now * 2.31 + 1)); /* langsamer, unregelmäßiger Schwund, nichts, was nach Schlag klingt */ this.tone = tone; this.loop('carrier_loop', 'carrier_loop', FLAT, tone > 0.01 ? 1.25 * (0.05 + 0.95 * tone * tone) * fl * v * (0.4 + 0.6 * amb) : 0, 1, 520 + 5500 * tone * tone, undefined, 0.12);
    // Böenfront: erst fernes, dumpfes Rollen, dann bricht sie herein
    const s = g.get('storm'), ph = s?.phase, near = ph === 'zieht auf' ? 0.1 + 0.4 * saturate(((s.heat ?? 0) - 0.18) * 2) : 0, w = ph === undefined || (ph === 'aus' && !(s.gust > 0.01)) ? 0 : Math.max(near, s.gust ?? (ph === 'da' ? 1 : 0)); this.gust = damp(this.gust, w, 3, dt); if (this.gust < 0.004) this.gust = 0; const inn = ph === 'da' || (s?.gust ?? 0) > near ? 1 : 0;
    this.loop('gust_loop', 'gust_loop', FLAT, this.gust * 1.35, 0.86 + 0.26 * this.gust, inn ? 1200 + 9000 * this.gust : 260 + 900 * near); if (this.gust > 0.25 && inn && s.anchors?.length && !s.fallen && (this.creakT -= dt * (0.6 + this.gust)) <= 0) { this.creakT = s.loose != null || s.fixed?.includes?.(false) ? rnd(1.6, 3) : rnd(4, 7); this.world('mast_creak', s.mast?.lengthSq?.() > 1 ? s.mast : s.anchors[0], 0.35 + 0.6 * this.gust, 16, { rate: rnd(0.9, 1.12) }); }
    if (this.fall.length && e.now - this.fellT > 6) this.cut(this.fall, 0.5);
  }
  private rolling = false; private have = new Set<string>(); private need(group: string) { if (this.have.has(group) || !this.e.running) return; this.have.add(group); void this.e.preload(group); }
  /** Rauschen des Empfängers im Trägerbetrieb: fern alles, am besten Platz still */ get hiss() { return Math.pow(1 - saturate(this.tone), 0.75); }
}
