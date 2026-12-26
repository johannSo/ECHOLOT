// sound-<n>.json.gz: the scenes of tests/audio_check.ts (fights, storm, dive, story) and one of our own with everything they leave
// out. Each is a tape: what the game showed the sound direction, and what that asked of the engine for it.
// The engine is silent: Node has no WebAudio.
import fs from 'node:fs';
import path from 'node:path';
import '../../../tests/audio_check.ts';
import { AudioEngine, trackBars } from '../../../src/audio/AudioEngine';
import { Sound } from '../../../src/audio/director';
import { Score } from '../../../src/audio/score';
import { sync } from '../../../src/entities/creatures/rhythm';
import type { Context, Instance } from './common';
import { everythingElse } from './soundrest';

const RATE = 48000, STEP = 1 / 30, BAR = 2.4, EPOCH = 0.05;
/** Seconds of game time between two entries about lasting sounds */
const SAMPLE = 2;
/** Events nobody in src/audio listens to */
const UNHEARD = ['pulse', 'cruiseStart'];
/** Order of the scenes in the files, so that all are of about the same size */
const FILES: Record<string, string[]> = {
  story: ['beginn', 'mond', 'landung', 'venus', 'mars', 'jupiter', 'tauchen', 'wendepunkt', 'ringe', 'titan', 'uranus', 'triton', 'heimkehr', 'reise', 'atempause', 'pause'],
  action: ['kampf_mond', 'kampf_mars', 'kampf_titan', 'antenne', 'eiskampf', 'sturm', 'blitz', 'zaehlrohr', 'alles'],
};

export default async function (c: Context) {
  const scenes: Record<string, unknown> = {};
  for (const name of FILES[c.part!]) {
    const me = await c.fresh();
    const r = await me.module.record(c, me, name);
    me.free();
    scenes[name] = r;
    c.log(`${name}: ${r.tape.length} entries`);
  }
  c.write(`sound-${c.part}.json.gz`, { about: ABOUT, scenes });
}

const ABOUT = {
  tape: 'in order. What the scene does: ["t", blocks, steps] audio time in blocks of 128 samples and game time in steps of 1/30 s, ["start"] the sound direction is made, ["s", {…}] values that have changed since (names as in GameEar.cs; ship.*, view.*, mode, paused, body), ["e", name, payload] event, ["u"] Sound.update, ["p", voices, level] Sound.pulse, ["n", pos] Sound.action.knocks, ["v", id] a line is spoken, ["o", id] a one-shot has come to its end, ["k", playTo, restTo, echoAt] the scene sets the breaks of the score. '
    + 'What follows from it: ["c", method, …] calls of the engine: preload, prefetch, music, oneShot, stopOneShots, medium, contact, volumes, paused, play, stop (of a sound); prefetch, stem, contact only when they change. ["l", {…}] every 2 s the last [gain, rate, lowpass, pan, t] of each loop that is not silent, layers [gain, s], mix [level, open, s], beat [shift, loose]',
  engine: 'silent: 48 kHz, now = begin of the block of 128 samples, epoch 0.05, latency 0, a one-shot lasts bars * 2.4 s or 1.6 times the fade after stopOneShots, lines as long as in voice/index.json (they wait in the pause)',
  random: 'the sound direction has a generator of its own, mulberry32(12345)',
};

/** What the sound direction reads, as one flat list */
function look(w: any): Record<string, unknown> {
  const s = w.ship, v = w.view, d = w.dive, st = w.story, rx = w.receiver, m = w.machines.active, storm = w.storm, scan = w.scan, xyz = (p: any) => (p ? [p.x, p.y, p.z].map(short) : null);
  const place = (site: string, anchor: string) => xyz(w.sites?.site?.(site)?.anchor?.(anchor) ?? w.clouds?.scene?.(site)?.anchor?.(anchor));
  const all: Record<string, unknown> = {
    mode: w.mode, paused: w.paused, body: w.world.ref.id,
    'ship.pressure': s.pressure, 'ship.speed': s.speed, 'ship.hullHeat': s.hullHeat, 'ship.gLoad': s.gLoad, 'ship.thrMain': s.thrMain, 'ship.thrLift': s.thrLift, 'ship.rcs': xyz(s.rcs), 'ship.rcsRot': xyz(s.rcsRot),
    'ship.warnings': [...s.warnings], 'ship.landed': s.landed, 'ship.radarAlt': s.radarAlt, 'ship.alt': s.alt, 'view.pos': xyz(v.pos), 'view.quat': [v.quat.x, v.quat.y, v.quat.z, v.quat.w],
    outside: w.eva.active, o2: w.eva.o2, exertion: w.eva.exertion, jet: w.eva.jet.length(), footHeight: w.eva.footH, chase: w.flight.cam === 'chase', cruising: w.cruise.active, cruiseProgress: w.cruise.progress, cruiseTarget: w.cruise.target?.body ?? null,
    diving: d.active, inWater: d.phase === 'water', diveSpeed: d.vel.length(), diveThrust: d.thrust, divePos: xyz(d.pos), 'dive.singer': xyz(d.anchor('singer')), 'dive.nereus': xyz(d.anchor('nereus')), 'dive.graze': xyz(d.anchor('graze')),
    mission: st.mission?.id ?? null, storyDone: st.done, cine: st.cine, recovering: st.recovering, line: st.radio.current?.id ?? null, listenerOn: rx.on, tone: !!rx.tone, level: rx.level, voices: rx.voices, plume: w.plumes.here, geiger: w.jolts.geiger,
    'place.damascus.fans': place('damascus', 'fans'), 'place.ligeia.film': place('ligeia', 'film'), 'place.jupiter_wolken.schweber': place('jupiter_wolken', 'schweber'),
    heat: Math.max(w.machines.heat, w.ice.heat, w.storm.heat), machine: m ? { pos: xyz(m.pos), drives: !m.off && m.awake !== false && m.phase === 'fahrt', v: short(m.v), turn: short(m.turn ?? 0) } : null, iceAround: w.ice.state !== 'aus',
    stormPhase: storm.phase, stormHeat: storm.heat, gust: storm.gust, mast: xyz(storm.mast), mastFallen: storm.fallen, anchors: storm.anchors.map(xyz), anchorMissing: storm.loose != null || !!storm.fixed?.includes(false), beaming: scan.active && !scan.jammed && !!scan.current?.beam, beamProgress: scan.progress,
  };
  for (const k in all) if (typeof all[k] === 'number') all[k] = short(all[k] as number);
  return all;
}

/** Ten digits are enough and pack better */
const short = (x: number) => (Number.isFinite(x) ? +x.toPrecision(10) : String(x)) as number;
const plain = (p: any): any => (typeof p === 'number' ? short(p) : p === undefined || typeof p === 'function' ? null : !p || typeof p !== 'object' ? p : typeof p.toArray === 'function' ? p.toArray().map(short) : Array.isArray(p) ? p.map(plain) : Object.fromEntries(Object.entries(p).filter(([, v]) => v !== undefined).map(([k, v]) => [k, plain(v)])));

/** Runs inside a fresh copy of the game code. */
export async function record(c: Context, me: Instance, name: string) {
  const env = me.env, tape: any[] = [], own = c.rng(12345), other = c.rng(1);
  const index = JSON.parse(fs.readFileSync(path.join(c.home, 'public/assets/voice/index.json'), 'utf8'));
  let w: any = null, sound: any = null, now = 0, seen: Record<string, string> = {}, shown = [-1, -1], breaks = '', inside = 0;
  const waits: { t: number; go: () => void }[] = [], shots: { id: string; end: number; done: () => void }[] = [];
  let line: { id: string; left: number } | null = null, held = false;
  env.gameRandom = () => (inside ? own() : other());

  // ---------- What the game shows ----------
  const clock = () => {
    const steps = w ? Math.round(w.time / STEP) : 0;
    if (shown[0] === now && shown[1] === steps) return;
    shown = [now, steps];
    tape.push(['t', Math.round((now * RATE) / 128), steps]);
  };
  const show = () => {
    clock();
    const all = look(w), changed: Record<string, unknown> = {};
    let any = false;
    for (const k in all) {
      const text = JSON.stringify(all[k]);
      if (seen[k] === text) continue;
      seen[k] = text;
      changed[k] = all[k];
      any = true;
    }
    if (any) tape.push(['s', changed]);
    const b = sound.score, text = JSON.stringify([b.playTo, b.restTo, b.echoAt]);
    if (breaks && text !== breaks) tape.push(['k', ...JSON.parse(text)]);
  };
  /** Something that makes the sound direction work */
  const enter = (entry: any[], f: () => any) => {
    if (inside) return f();
    show();
    tape.push(entry);
    inside++;
    try {
      return f();
    } finally {
      inside--;
      breaks = JSON.stringify([sound.score.playTo, sound.score.restTo, sound.score.echoAt]);
    }
  };

  // ---------- The silent engine ----------
  const call = (what: string, ...a: any[]) => tape.push(['c', what, ...a.map(plain)]);
  const E: any = AudioEngine.prototype, last: Record<string, string> = {}, loops = new Map<string, any>(), layers = new Map<string, number[]>();
  let mix: number[] = [];
  const onChange = (what: string, ...a: any[]) => {
    const key = what === 'stem' ? `stem ${a[0]}` : what, text = JSON.stringify(a);
    if (last[key] === text) return;
    last[key] = text;
    call(what, ...a);
  };
  const get = (k: string, f: () => any) => Object.defineProperty(E, k, { get: f, configurable: true });
  get('running', () => true);
  get('now', () => now);
  get('beat', () => (now - EPOCH + BAR) % BAR);
  get('latency', () => 0);
  get('busy', () => 0);
  get('memory', () => ({ music: 0, sfx: 0, files: 0, loops: 0 }));
  Object.assign(E, {
    async unlock() {
      this.epoch = EPOCH;
      this.index = index;
      return true;
    },
    tick() { }, dispose() { }, preloadVoice: async () => { }, stopVoice: () => (line = null), isVoicePlaying: () => !!line && !held, getVoiceLevel: () => 0,
    setVolumes: (v: any) => call('volumes', v.master, v.music, v.sfx, v.voice),
    preload: async (group: string) => call('preload', group),
    prefetch: (id: string | null) => onChange('prefetch', id),
    setMusic: (id: string | null, o: any = {}) => call('music', id, o),
    setStem: (stem: string, gain: number, fade: number) => onChange('stem', stem, gain, fade),
    setMix: (...a: number[]) => (mix = a),
    setLayer: (id: string, ...a: number[]) => layers.set(id, a),
    setMedium: (m: string, fade: number, air: number[] | null) => call('medium', m, fade, air),
    setContact: (v: number) => onChange('contact', v),
    setPaused(on: boolean) {
      held = on;
      call('paused', on);
    },
    playOneShotMusic(id: string, o: any = {}) {
      call('oneShot', id, o);
      return new Promise<void>((done) => shots.push({ id, end: now + trackBars(id) * BAR, done }));
    },
    stopOneShots(fade: number) {
      call('stopOneShots', fade);
      for (const s of shots) s.end = Math.min(s.end, now + fade * 1.6);
    },
    play(id: string, o: any) {
      call('play', id, o);
      return { stop: (fade: number) => call('stop', id, fade) };
    },
    loop(id: string, key = id) {
      return { set: (p: any) => loops.set(key, { ...(loops.get(key) ?? {}), ...Object.fromEntries(Object.entries(p).filter(([, v]) => v !== undefined)) }), stop() { } };
    },
    async voice(id: string) {
      tape.push(['v', id]);
      if (!index[id]) throw new Error('no recording of ' + id);
      line = { id, left: index[id].duration };
      return index[id].duration;
    },
  });
  /** The state of everything that lasts */
  const lasting = () => {
    const l: any = {};
    for (const [k, p] of loops) if (p.gain > 0) l[k] = [p.gain, p.rate ?? null, p.lowpass ?? null, p.pan ?? null, p.t ?? null].map((x) => (x === null ? null : +x.toPrecision(7)));
    tape.push(['l', { loops: l, layers: Object.fromEntries([...layers].map(([k, a]) => [k, a.map((x) => +x.toPrecision(7))])), mix: mix.map((x) => +x.toPrecision(7)), beat: [sync.shift, sync.loose].map((x) => +x.toFixed(9)) }]);
  };

  // ---------- Who makes the sound direction work ----------
  const P: any = Sound.prototype, S: any = Score.prototype, update = P.update, pulse = P.pulse, unlock = P.unlock, direct = S.direct;
  P.update = function (dt: number) { enter(['u'], () => update.call(this, dt)); };
  P.pulse = function (voices: number, level: number) { enter(['p', voices, short(level)], () => pulse.call(this, voices, level)); };
  // What follows after a scene of the music runs by itself, but draws random numbers
  S.direct = function (d: any, cut: number) {
    inside++;
    try {
      direct.call(this, d, cut);
    } finally {
      inside--;
      if (!inside) breaks = JSON.stringify([this.playTo, this.restTo, this.echoAt]);
    }
  };
  P.unlock = function () {
    const before = tape.splice(0);
    sound = this;
    w = this.g;
    w.sound = this;
    const emit = w.events.emit.bind(w.events), knocks = this.action.knocks.bind(this.action);
    w.events.emit = (n: string, p: any) => (UNHEARD.includes(n) ? emit(n, p) : enter(['e', n, plain(p)], () => emit(n, p)));
    this.action.knocks = (p: any, k?: number) => enter(['n', plain(p)], () => knocks(p, k));
    show();
    tape.push(['start'], ...before);
    return unlock.call(this);
  };

  // ---------- Time ----------
  const node = (): any => new Proxy(() => { }, { get: (_t, k) => (k === 'then' ? undefined : node()), apply: () => node(), set: () => true });
  (globalThis as any).OfflineAudioContext = class {
    constructor() { return new Proxy(this, { get: (t: any, k) => (k in t ? t[k] : k === 'then' ? undefined : node()), set: () => true }); }
    suspend(t: number) { return new Promise<void>((go) => waits.push({ t, go })); }
    async resume() { done = true; }
    startRendering() {
      done = true;
      return new Promise(() => { });
    }
  };
  // idle() opens one of these in every step, and thousands of real ones make Node crawl
  (globalThis as any).MessageChannel = class {
    port1: any = {};
    port2 = { postMessage: () => setImmediate(() => this.port1.onmessage?.()) };
  };
  let failed: unknown = null, done = false;
  /** Its class is not exported, but a scene that has begun shows it. */
  const gameOfTheScenes = async () => {
    const unlock = P.unlock;
    let W: any = null;
    P.unlock = function () {
      W = this.g.constructor;
      return new Promise(() => { });
    };
    void me.run(() => env.run('beginn'));
    while (!W) await c.macro();
    P.unlock = unlock;
    tape.length = 0;
    return new W();
  };
  const begin = async (t: number) => {
    now = (Math.ceil((t * RATE) / 128 - 1e-6) * 128) / RATE;
    for (let i = shots.length - 1; i >= 0; i--) if (now > shots[i].end) {
      const [s] = shots.splice(i, 1);
      clock();
      tape.push(['o', s.id]);
      s.done();
      await c.macro();
    }
    if (line && !held && (line.left -= STEP) <= 0) {
      const id = line.id;
      line = null;
      sound.engine.onVoiceEnd?.(id);
    }
  };
  /** run() goes on with rendering when a step is over */
  const stepped = async () => {
    while (!done && !failed) await c.macro();
    if (failed) throw failed;
  };
  if (name === 'alles') {
    const game = await gameOfTheScenes(), s: any = new Sound(game, new AudioEngine('/assets/audio/', '', { ctx: new OfflineAudioContext(8, 1, RATE) }));
    await s.unlock();
    const script = everythingElse(game);
    for (let n = 0; n * STEP < script.length; n++) {
      if (n) await begin(n * STEP);
      if (!game.paused) game.time += STEP;
      script.step(n * STEP);
      s.update(game.paused ? 0 : STEP);
      if (n % (SAMPLE / STEP) === 0) lasting();
      await c.macro();
    }
  } else {
    let n = 0;
    me.run(() => env.run(name)).catch((e: unknown) => (failed = e));
    // run() makes its first step by itself
    await stepped();
    lasting();
    while (waits.length) {
      const next = waits.shift()!;
      n++;
      await begin(next.t);
      done = false;
      next.go();
      await stepped();
      if (n % (SAMPLE / STEP) === 0) lasting();
    }
  }
  return { tape };
}
