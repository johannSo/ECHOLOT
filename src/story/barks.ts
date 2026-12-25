import type { Game } from '../core/game'; import type { Story } from './story';
import { eastNorth, latLonToDir } from '../core/math'; import { PLACE } from '../world/places'; import { BODY } from '../world/bodies'; import { floorAlt } from '../game/flight'; import { Vector3 } from 'three';
const ICE = new Set(['europa', 'ganymede', 'callisto', 'enceladus', 'triton', 'miranda']);
const FIRST: Record<string, string> = { mercury: 'bark_mercury', io: 'bark_io', ganymede: 'bark_ganymede', callisto: 'bark_callisto', miranda: 'bark_miranda' };
/** Beiläufige Bemerkungen des Bordrechners – reagieren auf das Spielgeschehen, nie über die Handlung hinweg. Dazu Nachtanken auf Eis. */
export class Barks {
  /** gemeinsames Spiel: LOT nimmt gerade auf oder alle sollen still sein. Dann schweigt auch LOT (crew/ctx.ts hush) */ hush = 0;
  /** wer fehlt oder wieder da ist, noch nicht gesagt */ private news: { id: string; t: number } | null = null; /** wer liegt */ private down = new Set<number>();
  private refuel = false; private dark = false; private jumped = false; private scanN = 0; private low = false; private t = 0;
  constructor(private g: Game, private s: Story) { }
  init() {
    const e = this.g.events, b = (id: string, cd?: number, ttl?: number, wait?: number) => this.s.radio.bark(id, cd, ttl, wait), g = this.g;
    e.on('crew', (p) => { if (g.crew?.lobby.started && (p.kind === 'lost' || p.kind === 'back')) this.news = { id: p.kind === 'lost' ? 'bark_c_leave' : 'bark_c_back', t: g.time }; }); /* nur im gemeinsamen Spiel */
    e.on('touchdown', (p) => { this.dark = false; b(p?.hard ? 'bark_hard' : 'bark_touch', p?.hard ? 20 : 240, 5, 1); }); e.on('bump', (p) => b(p?.reason === 'gear' ? 'bark_gear' : 'bark_slope', 25)); e.on('liftoff', () => { this.dark = false; this.refuel = false; });
    e.on('floor', (id) => { const a = g.ship.alt; if (this.s.recovering || (id === 'venus' ? a > 48500 : id === 'earth' ? a > 1.9e5 : id === 'sun' ? a > 7.6e9 : a > floorAlt(BODY[id]) + 5000)) return; b(id === 'venus' ? 'bark_venus' : id === 'earth' ? 'bark_earth' : id === 'sun' ? 'bark_sun' : 'bark_gas', 90); });
    e.on('cruiseStart', () => b('bark_cruise', 400, 6, 1.2)); e.on('cruiseEnd', (t) => { const id = FIRST[t?.body]; if (id && !this.s.flags['seen_' + t.body]) { this.s.flags['seen_' + t.body] = 1; void this.s.radio.say(id); } else b('bark_arrive', 300, 5, 1.6); });
    e.on('scanned', (p) => { this.scanN++; b(p?.life ? 'bark_scan_life' : this.scanN % 2 ? 'bark_scan' : 'bark_scan2', p?.life ? 200 : 50, 4, 0.5); }); e.on('eva:exit', () => { this.jumped = false; b('bark_eva', 500, 5, 0.8); }); e.on('eva:enter', () => b('bark_hatch', 500, 4, 0.4)); e.on('eva:o2', (p) => { if (p.level >= 2) b('bark_o2', 60, 8, 0.3); }); e.on('photo', () => b('bark_photo', 180));
    /* einmal im ganzen Spiel, und nur wenn LOT dann auch zu Wort kommt */ e.on('machine', (p) => { const id = p.kind === 'struck' ? 'bark_struck' : p.kind === 'jam' ? 'bark_jam' : null; if (id && !this.s.flags[id] && b(id, 20, 6, 0.3)) this.s.flags[id] = 1; });
  }
  /** jemand geht, kommt oder liegt am Boden */
  private people() {
    const C = this.g.crew!, r = this.s.radio; if (!C.lobby.started) return; 
    /* session.ts meldet, wer fehlt oder wieder da ist. Sagen darf es der Host; ging gerade der, sagt es sein Nachfolger */ const n = this.news; if (n && (C.quiet || C.at.quiet || this.hush)) { /* mitten in der Stille sagt LOT das nicht */ n.t = this.g.time; } else if (n) { if (C.host) { this.news = null; r.shout(n.id); } else if (this.g.time - n.t > 12 || C.feed('l')?.id === n.id) this.news = null; }
    const e = this.g.get('eva'); for (const m of C.members) { const d = m.station === 'down' && !m.lost; if (d && !this.down.has(m.slot)) { this.down.add(m.slot); if (!m.me && m.body && e?.active && m.body.pos.distanceTo(e.pos) < 60) r.bark('bark_c_down', 120, 6, 0.3); } else if (!d) this.down.delete(m.slot); }
  }
  update(dt: number) {
    const g = this.g, s = g.ship, b = g.world.ref, r = this.s.radio;
    if (g.crew) this.people(); if (s.landed && ICE.has(b.id) && (g.mode === 'flight' || g.mode === 'eva')) { if (s.fuel < 0.85) this.refuel = true; if (s.fuel < 1 || (g.crew && this.refuel)) { if (!g.crew || g.crew.pilot) /* sonst kommt der Stand vom Piloten */ s.fuel = Math.min(1, s.fuel + dt / 70); if (s.fuel >= 1 && this.refuel) { this.refuel = false; r.bark('bark_fuel_ok', 60, 20); } } }
    if ((this.t += dt) < 0.25) return; this.t = 0; if (this.s.recovering) return;
    if (g.mode === 'flight' && !s.landed) {
      if (s.fuel < 0.2 && !this.low) { this.low = true; r.bark('bark_fuel', 200, 20); } else if (s.fuel > 0.4) this.low = false; if (!b.landable) return; const auto = !!g.get('flight')?.auto;
      if (!auto && s.radarAlt < 700 && s.vSpeed < -(s.radarAlt * 0.6 + 7)) r.bark('bark_fast', 40, 1.5, 0.1); if (s.warnings.includes('FAHRWERK')) r.bark('bark_gear', 45, 2, 1.5);
      if (s.alt < 7000 && s.vSpeed < 0 && !this.dark && _u.copy(s.pos).normalize().dot(g.world.sunDir) < -0.06) { this.dark = true; r.bark('bark_dark', 120, 12); if (!s.lights && (!g.crew || g.crew.pilot)) { s.lights = true; g.events.emit('lights', true); } }
    } else if (g.mode === 'eva') {
      const p = g.get('eva')?.pos as Vector3 | undefined; if (!p) return; const d = p.distanceTo(s.pos); if (d > 520) r.bark('bark_far', 300, 8);
      if (b.id === 'miranda' && !this.jumped) { const v = PLACE.verona, c = latLonToDir(v.lat, v.lon); eastNorth(c); if (p.angleTo(c) * b.R < 1500 && d > 25) { this.jumped = true; r.bark('bark_jump', 600, 20); } }
    }
  }
}
const _u = new Vector3();
