// crewsound.json.gz: the sounds of the crew from the real classes src/crew/sound.ts and src/audio (director, foley, action) over a
// silent engine. waves: the calculated sounds, thinned out; scenes: tapes of what the game shows, asks and hears.
import { Quaternion, Vector3 } from 'three';
import { Sound } from '../../../src/audio/director';
import { Events } from '../../../src/core/events';
import { newBody } from '../../../src/crew/body';
import { CrewSound } from '../../../src/crew/sound';
import { ShipState } from '../../../src/game/shipState';
import { BODY } from '../../../src/world/bodies';
import type { Context, Instance } from './common';

const DT = 1 / 30, RATE = 48000;
/** Every so many samples of a calculated sound; its beginning, where it swells, is kept whole */
const THIN = 41, WHOLE = 600;
/** In the engine a loop is set in every frame. Only those that differ from the last time are written down, and all of them so often */
const AGAIN = 15;

const ABOUT = {
  waves: 'per id: bus, frames at 48 kHz, energy = sum of the squares, head = the first 600 samples, rest = every 41st from there on; 32-bit floats in base64',
  tape: 'in order. What the game does: ["t", n] frame n begins, time = n / 30 s, ["s", {…}] values that have changed since (names as in GameEar.cs, FakeCrew; one entry per member: [there, me, who, lost, gap, ready, body], body = [pos, vel, up, state, phase, right, move, speed, lope, dive] or null), ["c", name, pos, from] CrewSound.crew, ["i", holding] CrewSound.ignition, ["e", name, payload] event of the game, ["h", from, kind] event of a member, ["u", dt] CrewSound.update. '
    + 'What follows: ["p", id, {…}] play, ["l", key, id, [gain, rate, lowpass, pan, t]] a loop is set to something new, all of them every 15 frames, ["b", key, {…}] options a loop was made with, ["x", key, fade] a loop is stopped, ["sent", kind] own event for the others',
  random: 'the sound has a generator of its own, mulberry32(12345), new for each scene',
};

/** Ten digits are enough and pack better. The game gets the same number that is written down. */
const short = (x: number) => +x.toPrecision(10);
const list = (v: Vector3) => [v.x, v.y, v.z].map(short);
const plain = (p: any): any => (typeof p === 'number' ? short(p) : p?.isVector3 ? list(p) : p && typeof p === 'object' ? Object.fromEntries(Object.entries(p).filter(([, v]) => v !== undefined).map(([k, v]) => [k, plain(v)])) : p ?? null);

export default async function (c: Context, me: Instance) {
  const waves: Record<string, unknown> = {}, scenes: Record<string, unknown> = {};
  me.run(() => {
    const W = new Stage(me, c, waves);
    W.crew.sound.crew('mark');
  });
  for (const name in SCENES) {
    const own = await c.fresh();
    scenes[name] = own.run(() => own.module.play(c, own, name));
    own.free();
    c.log(`${name}: ${(scenes[name] as unknown[]).length} entries`);
  }
  c.write('crewsound.json.gz', { about: ABOUT, rate: RATE, thin: THIN, whole: WHOLE, waves, scenes });
}

/** Runs inside a fresh copy of the game code. */
export function play(c: Context, me: Instance, name: string) {
  const w = new Stage(me, c), { seconds, begin, frame, at } = SCENES[name];
  begin(w);
  w.show();
  for (let n = 0; n <= seconds / DT + 1e-6; n++) {
    w.n = n;
    w.time = n * DT;
    w.tape.push(['t', n]);
    for (const [t, f] of at) if (Math.round(t / DT) === n) f(w);
    frame?.(w, w.time);
    w.update();
  }
  return w.tape;
}

/** Only what the sound reads */
class Stage {
  tape: any[] = []; n = 0; time = 0; events = new Events(); ship = new ShipState(); mode = 'flight'; paused = false; running = true; speaks = false; settings = { master: 0.9, music: 0.7, sfx: 0.8, voice: 1 }; world: any = { ref: BODY.earth }; view = { pos: new Vector3(), quat: new Quaternion() }; assets = { base: '/assets/' };
  eva: any = { active: false, exertion: 0, o2: 1, jet: new Vector3(), footH: 0, floorSurface: 'regolith', surface: 'regolith' }; storm: any = { heat: 0, phase: 'aus', gust: 0, anchors: [], mast: new Vector3() }; story: any = { radio: { current: null }, mission: { id: '' } };
  crew: any; sound: Sound; seen: Record<string, string> = {}; lasting = new Map<string, any>(); held: Record<string, number[]> = {}; votes: any = { skip: new Map(), cruise: new Map() }; ears: any[] = [];

  constructor(me: Instance, c: Context, waves?: Record<string, unknown>) {
    me.env.gameRandom = c.rng(12345);
    this.sound = new Sound(this as any, this.engine(waves) as any);
    const C: any = (this.crew = {
      me: 0, quiet: false, fast: false, at: { quiet: false, launch: null }, lobby: { started: true }, now: () => this.time, members: [], get my() { return C.members[0]; }, claims: (k: string) => this.held[k] ?? [], signals: (k: string) => this.votes[k] ?? new Map(),
      onEvent: (f: any) => this.ears.push(f), event: (kind: string) => { this.tape.push(['sent', kind]); this.ears.forEach((f) => f(0, kind, [])); },
    });
    ['mika', 'kim', 'robin', 'sascha'].forEach((who, slot) => C.members.push({ slot, who, me: !slot, lost: false, gap: 0, ready: false, body: null }));
    C.sound = new CrewSound(this as any);
    C.sound.init();
  }
  get(n: string) { return (this as any)[n]; }

  // ---------- The silent engine ----------
  engine(waves?: Record<string, unknown>) {
    const w = this, nothing = () => { };
    return {
      get now() { return w.time; }, get running() { return w.running; }, epoch: 0, latency: 0, scenes: [], musicId: null, musicBar: 0, isVoicePlaying: () => w.speaks, playOneShotMusic: async () => { }, preload: async () => { },
      setVolumes: nothing, setMusic: nothing, setStem: nothing, setMix: nothing, setLayer: nothing, stopOneShots: nothing, prefetch: nothing, setMedium: nothing, setContact: nothing, setPaused: nothing,
      define(id: string, bus: string, make: (rate: number) => Float32Array) {
        if (!waves) return;
        const x = make(RATE), rest = Float32Array.from({ length: Math.ceil(Math.max(0, x.length - WHOLE) / THIN) }, (_, i) => x[WHOLE + i * THIN]), text = (a: Float32Array) => Buffer.from(a.buffer, a.byteOffset, a.byteLength).toString('base64');
        waves[id] = { bus, frames: x.length, energy: x.reduce((s, v) => s + v * v, 0), head: text(x.slice(0, WHOLE)), rest: text(rest) };
      },
      play(id: string, o: any) { w.tape.push(['p', id, plain(o)]); return { stop: nothing }; },
      loop(id: string, key = id, o?: any) {
        let l = w.lasting.get(key);
        if (l) return l;
        if (o) w.tape.push(['b', key, plain(o)]);
        l = {
          last: '',
          set(p: any) {
            const now = [p.gain, p.rate, p.lowpass, p.pan, p.t].map((x) => (x === undefined ? null : short(x))), text = JSON.stringify(now);
            if (text === this.last && w.n % AGAIN) return;
            this.last = text;
            w.tape.push(['l', key, id, now]);
          },
          stop(fade: number) { w.tape.push(['x', key, fade ?? null]); w.lasting.delete(key); },
        };
        w.lasting.set(key, l);
        return l;
      },
    };
  }

  // ---------- What the game shows ----------
  look() {
    const all: Record<string, unknown> = {
      mode: this.mode, paused: this.paused, body: this.world.ref.id, 'ship.pressure': this.ship.pressure, 'view.pos': list(this.view.pos), 'view.quat': this.view.quat.toArray(), outside: this.eva.active, floorSurface: this.eva.floorSurface, surface: this.eva.surface, anchors: this.storm.anchors.map(list), mast: list(this.storm.mast), who: this.story.radio.current?.who ?? null,
      running: this.running, speaks: this.speaks, quiet: this.crew.quiet, atQuiet: this.crew.at.quiet, launch: this.crew.at.launch, fast: this.crew.fast, started: this.crew.lobby.started, ignite: this.held.ignite ?? [], ignite2: this.held.ignite2 ?? [], skip: [...this.votes.skip], cruise: [...this.votes.cruise],
    };
    for (let slot = 0; slot < 4; slot++) {
      const m = this.crew.members.find((x: any) => x.slot === slot), b = m?.body, G = b?.gait;
      all['m' + slot] = m ? [1, m.me, m.who, m.lost, m.gap, m.ready, b ? [list(b.pos), list(b.vel), list(b.up), b.state, G.phase, G.right, G.move, G.speed, G.lope, b.dive] : null] : [0];
    }
    return all;
  }
  show() {
    const all = this.look(), changed: Record<string, unknown> = {};
    for (const k in all) {
      const text = JSON.stringify(all[k]);
      if (this.seen[k] !== text) changed[k] = all[k];
      this.seen[k] = text;
    }
    if (Object.keys(changed).length) this.tape.push(['s', changed]);
  }

  // ---------- What the scenes do ----------
  sign(name: string, pos: Vector3 | null = null, from?: number) { this.show(); this.tape.push(['c', name, pos ? list(pos) : null, from ?? null]); this.crew.sound.crew(name, pos, from); }
  ignition(n: number) { this.show(); this.tape.push(['i', n]); this.crew.sound.ignition(n); }
  emit(name: string, p?: any) { this.show(); this.tape.push(['e', name, plain(p)]); this.events.emit(name, p); }
  hear(from: number, kind: string) { this.show(); this.tape.push(['h', from, kind]); this.ears.forEach((f) => f(from, kind, [])); }
  update() { this.show(); const dt = this.paused ? 0 : DT; this.tape.push(['u', dt]); this.crew.sound.update(dt); }
  on(body: string, outside: boolean) { this.world.ref = BODY[body]; this.eva.active = outside; this.mode = outside ? 'eva' : 'flight'; this.ship.pressure = 0; this.crew.members[0].body = outside ? newBody() : null; }

  /** Walks with v m/s on a circle around a place; every three seconds a jump, if it jumps */
  walk(slot: number, x: number, z: number, v: number, t: number, o: { jump?: number; right?: number; pace?: number; lope?: boolean } = {}) {
    const m = this.crew.members[slot], b = (m.body ??= newBody()), a = o.jump ? (t + slot * 0.7) % 3 : -1, up = a >= 0 && a < 1.2, lift = o.jump ?? 0;
    b.dive = false;
    b.pos.set(short(x + Math.sin(t * 0.4)), short(up ? lift * a * (1.2 - a) : 0), short(z + Math.cos(t * 0.4)));
    b.vel.set(v, short(up ? lift * (1.2 - 2 * a) : 0), 0);
    b.state = up ? 'air' : 'ground';
    Object.assign(b.gait, { move: v > 0.1 && !up ? 1 : 0, speed: v, lope: o.lope ? 1 : 0, right: o.right ?? 0.5, phase: short((t * (o.pace ?? 0.8)) % 1) });
  }
  swim(slot: number, x: number, y: number, z: number, v: number) { const m = this.crew.members[slot], b = (m.body ??= newBody()); b.dive = true; b.state = 'air'; b.pos.set(short(x), short(y), short(z)); b.vel.set(short(v), 0, short(v / 3)); }
}

const V = (x: number, y: number, z: number) => new Vector3(x, y, z);
/** All signs but rope and line, see tests/audio_check.ts, and one nobody knows */
const SIGNS = ['join', 'leave', 'mark', 'vote', 'ready', 'offer', 'tick', 'tick_last', 'power_give', 'power_get', 'repair_hit', 'repair_miss', 'help', 'air', 'private', 'tap', 'pulse', ...[0, 1, 2, 3, 4, 5, 6, 7].map((i) => 'phrase_' + i)];
type Moment = [t: number, f: (w: Stage) => void];
/** The same moment for all signs, one after the other */
const all = (t: number, step: number, f: (w: Stage, sign: string, k: number) => void): Moment[] => SIGNS.map((n, k) => [t + step * k, (w) => f(w, n, k)]);
const member = (w: Stage, slot: number) => w.crew.members.find((m: any) => m.slot === slot);

const SCENES: Record<string, { seconds: number; begin(w: Stage): void; frame?(w: Stage, t: number): void; at: Moment[] }> = {
  /** Every sign: plain, from a place, twice at once, in quiet scenes, while catching up, before the game */
  signs: {
    seconds: 34, begin: (w) => { w.on('earth', false); w.view.quat.set(0, 0.6, 0, 0.8); },
    at: [
      ...all(0.5, 0.1, (w, n) => { w.sign(n); w.sign(n); }), ...all(4, 0.1, (w, n, k) => w.sign(n, V(k % 2 ? 40 * k : -40, 3, -60), k % 4)), ...all(8, 1 / 30, (w, n) => w.sign(n, V(0, 0, 0), 7)), ...all(8 + 1.9, 1 / 30, (w, n, k) => w.sign(n, V(1.2, 0, 0.3), k % 3)),
      [12, (w) => { w.crew.quiet = true; }], ...all(12.1, 0.1, (w, n) => w.sign(n)), [15, (w) => { w.crew.quiet = false; w.crew.at.quiet = true; }], ...all(15.1, 0.1, (w, n) => w.sign(n)), [18, (w) => { w.crew.at.quiet = false; w.crew.fast = true; }], ...all(18.1, 0.03, (w, n) => w.sign(n)), [19, (w) => { w.crew.fast = false; w.mode = 'boot'; }],
      ...all(19.1, 0.03, (w, n) => w.sign(n)), [20, (w) => { w.mode = 'flight'; w.running = false; }], ...all(20.1, 0.03, (w, n) => w.sign(n)), [21, (w) => { w.running = true; }],
      [22, (w) => w.emit('crew', { kind: 'join', slot: 1 })], [22.2, (w) => w.emit('crew', { kind: 'back', slot: 1 })], [22.5, (w) => w.emit('crew', { kind: 'lost', slot: 2 })], [22.6, (w) => w.emit('crew', { kind: 'host', slot: 2 })], [23.4, (w) => w.sign('join')], [23.6, (w) => w.sign('join')], [24.1, (w) => w.sign('leave')],
      // The same person taps faster than the ear can tell, two people at once
      ...[0, 1, 2, 3, 4, 5, 6, 7].map((k): Moment => [25 + k / 30, (w) => { w.sign('tap', null, 1); w.sign('tap', null, 2); w.sign('mark'); }]), [26, (w) => { member(w, 0).who = 'sascha'; w.sign('pulse'); }], [27, (w) => { w.crew.quiet = true; w.emit('story', { step: 'm9', stage: 'wahl', title: '' }); }], ...all(27.1, 0.1, (w, n) => w.sign(n)),
      [30, (w) => w.emit('step', { kind: 'walk', foot: 'L', surface: 'ice', power: 0.5 })], [30.5, (w) => { w.crew.quiet = false; w.emit('step', { kind: 'walk', foot: 'R', surface: 'ice', power: 0.5 }); }], [31, (w) => { w.crew.quiet = true; w.emit('story', { step: 'm9', stage: 'eis', title: '' }); w.emit('step', { kind: 'land', foot: 'R', surface: 'ice', power: 0.8 }); w.sign('pulse', null, 3); }],
    ],
  },
  /** Ready in the lobby, votes, the countdown */
  votes: {
    seconds: 26, begin: (w) => { w.on('moon', false); w.crew.lobby.started = false; w.crew.members.pop(); },
    at: [
      [1, (w) => { member(w, 1).ready = true; }], [2, (w) => { member(w, 2).ready = member(w, 0).ready = true; }], [2.1, (w) => { member(w, 1).ready = false; }], [2.2, (w) => { member(w, 1).ready = true; }], [2.6, (w) => { member(w, 1).lost = true; }], [3, (w) => { member(w, 1).lost = false; }], [3.5, (w) => { w.crew.lobby.started = true; }],
      [4, (w) => w.votes.cruise.set(1, [7])], [4.5, (w) => w.votes.cruise.set(1, [8])], [5, (w) => { w.votes.cruise.set(2, [8]); w.votes.skip.set(2, [1]); }], [5.1, (w) => w.votes.skip.set(0, [1])], [5.5, (w) => { w.votes.cruise.clear(); w.votes.skip.clear(); }], [6, (w) => w.votes.skip.set(1, [])], [6.5, (w) => w.votes.skip.set(1, [])],
      [7, (w) => { w.crew.at.launch = 17.02; }], [8, (w) => { w.paused = true; w.emit('paused', true); }], [9.5, (w) => { w.paused = false; w.emit('paused', false); }], [10, (w) => { w.votes.skip.set(2, [4]); w.sign('tick'); }], [18, (w) => { w.crew.at.launch = null; }], [19, (w) => { w.crew.at.launch = 23.5; }], [20.2, (w) => { w.crew.at.launch = null; }], [21, (w) => { w.crew.quiet = true; w.crew.at.launch = 24; }], [22.4, (w) => { w.crew.quiet = false; }],
    ],
  },
  /** Holding, igniting, letting go, holding for something else; and the line that has to be kept */
  engines: {
    seconds: 66, begin: (w) => w.on('earth', false),
    at: [
      [1, (w) => { w.held.ignite = [0]; }], [2, (w) => { w.held.ignite = [0, 2]; }], [3, (w) => { w.speaks = true; }], [3.5, (w) => { w.held.ignite = [0, 2, 1]; }], [5, (w) => { w.speaks = false; w.held.ignite = []; }], [5.2, (w) => w.ignition(3)], [6, (w) => w.emit('story', { step: 'm0', stage: 'kurs', title: '' })], [16, (w) => { w.held.ignite2 = [1, 0]; }], [17, (w) => { w.held.ignite2 = []; }],
      [19, (w) => w.emit('story', { step: 'm1', stage: 'anflug', title: '' })], [21, (w) => { w.held.ignite2 = [1]; }], [22, (w) => { w.held.ignite2 = []; }], [36, (w) => { w.crew.fast = true; w.ignition(2); w.crew.fast = false; }], [37, (w) => w.ignition(9)], [38, (w) => { w.paused = true; }], [38.5, (w) => { w.paused = false; }], [47.5, (w) => w.ignition(0)],
      [57, (w) => w.sign('line_noise')], [57.5, (w) => { w.story.radio.current = { who: 'falk' }; }], [58.5, (w) => { w.story.radio.current = { who: 'lot' }; }], [59, (w) => { w.story.radio.current = { who: 'falk' }; }], [59.5, (w) => w.sign('line_clear')], [60, (w) => w.sign('line_noise')], [60.5, (w) => { w.paused = true; }], [61, (w) => { w.paused = false; }], [61.5, (w) => { w.crew.fast = true; }], [62, (w) => { w.crew.fast = false; }], [62.5, (w) => w.emit('story', { step: 'm1', stage: 'station', title: '' })],
      [63, (w) => { w.running = false; w.sign('line_noise'); }], [63.5, (w) => { w.running = true; }], [64.5, (w) => { w.story.radio.current = null; }],
    ],
  },
  /** No air: only what is near and only through the ground */
  moon: {
    seconds: 32, begin: (w) => { w.on('moon', true); w.view.pos.set(0, 1.7, 0); },
    frame: (w, t) => {
      w.walk(1, t < 14 ? 2 : 5, -2, 1.2, t, { jump: t > 5 ? 1.6 : 0, right: 0.45 });
      w.walk(2, -3, 2, t < 9 ? 2.6 : t < 12 ? 0 : 1.6, t, { pace: 1.1, lope: true });
      w.walk(3, 30, 5, 2.6, t);
      if (t > 20 && t < 21) member(w, 1).body.state = 'slide';
      if (t > 25 && t < 26) member(w, 2).body = null;
    },
    at: [[10, (w) => { w.eva.floorSurface = 'metal'; w.eva.surface = 'rock'; }], [12, (w) => { w.eva.floorSurface = 'ice'; }], [16, (w) => { w.paused = true; }], [16.5, (w) => { w.paused = false; }], [18, (w) => { member(w, 2).gap = 1.5; }], [19, (w) => { member(w, 2).gap = 0.4; }], [22, (w) => { member(w, 1).lost = true; }], [23, (w) => { member(w, 1).lost = false; }], [24, (w) => { w.mode = 'flight'; }], [24.8, (w) => { w.mode = 'eva'; }], [27, (w) => { w.world.ref = BODY.phobos; }], [29, (w) => { member(w, 0).body = null; }], [30, (w) => { member(w, 0).body = newBody(); }]],
  },
  /** Thin air */
  mars: {
    seconds: 14, begin: (w) => { w.on('mars', true); w.eva.floorSurface = w.eva.surface = 'sand'; w.view.pos.set(1, 1.7, -2); w.view.quat.set(0, 0.28, 0, 0.96); },
    frame: (w, t) => { w.walk(1, 8, 0, 2.2, t, { jump: 2.4 }); w.walk(2, -40, 10, 1.4, t, { jump: 0.6 }); w.walk(3, 0, 57 + t * 0.5, 1.4, t, { pace: 1.3 }); }, at: [[6, (w) => { w.eva.floorSurface = w.eva.surface = 'rock'; }]],
  },
  /** Thick air, many feet, ropes, silence */
  titan: {
    seconds: 34, begin: (w) => { w.on('titan', true); w.eva.floorSurface = w.eva.surface = 'gravel'; w.view.pos.set(0, 1.7, 0); w.storm.mast.set(2, 0, -5); w.storm.anchors = [V(12, 0, -10), V(-9, 0, -10), V(2, 0, 7)]; },
    frame: (w, t) => { const crowd = t > 12 && t < 15; w.walk(1, 8, -6, 2.6, t, { pace: crowd ? 9 : 1.1 }); w.walk(2, -6, -4, 2.6, t, { jump: t > 8 ? 1.8 : 0, pace: crowd ? 8 : 1.1, lope: true }); w.walk(3, 2, 4.5, 1.2, t, { pace: crowd ? 7 : 0.8 }); },
    at: [
      ...[0, 1, 2].map((k): Moment => [1 + k, (w) => w.sign('creak', w.storm.anchors[k])]), [4, (w) => w.sign('creak')], [5, (w) => w.sign('creak', V(1, 0, 1))], [6, (w) => w.emit('storm', { kind: 'creak' })], [6.5, (w) => w.emit('storm', { kind: 'front' })], [17, (w) => w.emit('step', { kind: 'lope', foot: 'L', surface: 'gravel', power: 0.4 })],
      [18, (w) => { w.crew.quiet = true; }], [20, (w) => w.emit('story', { step: 'm9', stage: 'folge', title: '' })], [21, (w) => { w.sign('creak', w.storm.anchors[1]); w.emit('step', { kind: 'lope', foot: 'L', surface: 'gravel', power: 0.4 }); }], [23, (w) => w.ignition(2)], [24, (w) => { w.crew.quiet = false; }], [28, (w) => { w.crew.fast = true; }], [29, (w) => { w.crew.fast = false; }], [30, (w) => { w.storm.anchors = []; w.sign('creak', V(3, 0, 3)); }],
    ],
  },
  /** Capsules: motors and pings through the water */
  dive: {
    seconds: 30, begin: (w) => { w.on('europa', false); w.mode = 'dive'; w.crew.members[0].body = Object.assign(newBody(), { dive: true }); },
    frame: (w, t) => { const v = t < 12 ? 1 : 0; for (const m of w.crew.members) if (!m.me && !(m.slot === 2 && t > 18 && t < 19)) w.swim(m.slot, [0, 7, -9, 30][m.slot] + v * t, -2, -6 - t, [0, 1.6, 2.4 * Math.sin(t), 2][m.slot] * v); else if (m.slot === 2) m.body = null; },
    at: [
      [2, (w) => w.hear(1, 'sonar')], [2.5, (w) => w.hear(1, 'sonar')], [2.6, (w) => w.hear(3, 'sonar')], [3.2, (w) => w.hear(1, 'sonar')], [3.3, (w) => w.hear(2, 'ping')], [4, (w) => w.emit('dive:ping', { d: 120 })], [5, (w) => { member(w, 3).lost = true; w.hear(3, 'sonar'); }], [6, (w) => { member(w, 3).lost = false; }], [7, (w) => { w.crew.quiet = true; w.hear(1, 'sonar'); }], [8, (w) => { w.crew.quiet = false; w.crew.fast = true; }], [8.5, (w) => { w.crew.fast = false; }],
      [18.5, (w) => w.hear(2, 'sonar')], [20, (w) => { w.crew.members.splice(3, 1); }], [22, (w) => { w.mode = 'flight'; w.hear(1, 'sonar'); }], [23, (w) => { w.mode = 'dive'; }], [24, (w) => { w.crew.quiet = true; w.emit('story', { step: 'm9', stage: 'wahl', title: '' }); }], [25, (w) => { w.crew.quiet = false; }], [26, (w) => w.view.pos.set(950, 0, 0)], [27, (w) => w.hear(1, 'sonar')], [28, (w) => w.hear(4, 'sonar')],
    ],
  },
};
