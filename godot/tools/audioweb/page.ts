// Runs in the browser, started by ../audioweb.mjs: reference data from the real WebAudio and the real AudioEngine.
// Sounds are calculated (see `sound`), so that the port can make the same ones and compare sample by sample.
import { AudioEngine } from '../../../src/audio/AudioEngine';
import manifest from '../../../src/audio/manifest.json';
import { impulse, type SpaceId } from '../../../src/audio/spaces';

const RATE = 48000;

/** Numbers as base64 of 32-bit floats */
function pack(x: ArrayLike<number>): string {
  const bytes = new Uint8Array(Float32Array.from(x).buffer);
  let s = '';
  for (let i = 0; i < bytes.length; i += 32768) s += String.fromCharCode(...bytes.subarray(i, i + 32768));
  return btoa(s);
}

const every = (x: Float32Array, step: number, from = 0) => {
  const out: number[] = [];
  for (let i = from; i < x.length; i += step) out.push(x[i]);
  return out;
};

/** White noise, Lehmer generator */
function noise(n: number, seed: number): Float32Array {
  const x = new Float32Array(n);
  let s = seed;
  for (let i = 0; i < n; i++) {
    s = (s * 16807) % 2147483647;
    x[i] = s / 1073741823.5 - 1;
  }
  return x;
}

interface Sound { frames: number; channels: number; hz: number; tone: number; noise: number; seed: number }
/** Each channel: tone * sin(2 pi (hz + 10 * channel) t) + noise * white noise */
function sound(c: BaseAudioContext, d: Sound): AudioBuffer {
  const b = c.createBuffer(d.channels, d.frames, RATE);
  for (let ch = 0; ch < d.channels; ch++) {
    const x = b.getChannelData(ch), n = noise(d.frames, d.seed + ch);
    for (let i = 0; i < d.frames; i++) x[i] = d.tone * Math.sin((2 * Math.PI * (d.hz + 10 * ch) * i) / RATE) + d.noise * n[i];
  }
  return b;
}

function source(c: BaseAudioContext, b: AudioBuffer): AudioBufferSourceNode {
  const s = c.createBufferSource();
  s.buffer = b;
  return s;
}

// ---------------------------------------------------------------- single nodes

type Step = [method: string, ...args: any[]];
/** ['value', v] sets the value; everything else is a method of AudioParam */
function automate(p: AudioParam, steps: Step[]) {
  for (const [method, ...a] of steps) {
    if (method === 'value') p.value = a[0];
    else if (method === 'curve') p.setValueCurveAtTime(SIN, a[0], a[1]);
    else (p as any)[method](...a);
  }
}
const SIN = Float32Array.from({ length: 64 }, (_, i) => Math.sin(((i / 63) * Math.PI) / 2));

const FILTERS: [type: BiquadFilterType, hz: number, q: number, gain: number][] = [
  ['lowpass', 20000, 0.5, 0], ['lowpass', 20000, 0.4, 0], ['lowpass', 950, 0.5, 0], ['lowpass', 210, 0.5, 0], ['lowpass', 320, 0.3, 0], ['lowpass', 5200, 0.4, 0],
  ['highpass', 20, 0.5, 0], ['highpass', 170, 0.5, 0], ['peaking', 1500, 0.55, -6], ['peaking', 1500, 0.55, 0], ['peaking', 140, 0.8, 6], ['peaking', 140, 0.8, 3],
];
const HZ = [50, 200, 1000, 5000, 15000];

async function filters() {
  const out = [];
  for (const [type, hz, q, gain] of FILTERS) {
    const c = new OfflineAudioContext(1, 2048, RATE), f = c.createBiquadFilter(), b = c.createBuffer(1, 2048, RATE);
    b.copyToChannel(noise(2048, 5), 0);
    f.type = type;
    f.frequency.value = hz;
    f.Q.value = q;
    f.gain.value = gain;
    const s = source(c, b);
    s.connect(f).connect(c.destination);
    s.start();
    const mag = new Float32Array(HZ.length);
    f.getFrequencyResponse(Float32Array.from(HZ), mag, new Float32Array(HZ.length));
    out.push({ type, hz, q, gain, mag: [...mag], out: pack((await c.startRendering()).getChannelData(0).subarray(0, 1024)) });
  }
  // The frequency moves: 20000 Hz to 620 Hz, then the gain of a peaking filter
  const c = new OfflineAudioContext(2, 9600, RATE), m = c.createChannelMerger(2), b = c.createBuffer(1, 9600, RATE), lp = c.createBiquadFilter(), pk = c.createBiquadFilter();
  b.copyToChannel(noise(9600, 5), 0);
  lp.type = 'lowpass';
  lp.Q.value = 0.5;
  lp.frequency.value = 20000;
  lp.frequency.setTargetAtTime(620, 0.02, 0.05);
  pk.type = 'peaking';
  pk.Q.value = 0.55;
  pk.frequency.value = 1500;
  pk.gain.setTargetAtTime(-6, 0.02, 0.05);
  const s = source(c, b);
  s.connect(lp).connect(m, 0, 0);
  s.connect(pk).connect(m, 0, 1);
  m.connect(c.destination);
  s.start();
  const r = await c.startRendering();
  return { hz: HZ, fixed: out, later: await later(), moving: { lowpass: pack(every(r.getChannelData(0), 7)), peaking: pack(every(r.getChannelData(1), 7)), step: 7 } };
}

/** The frequency begins to move while nothing goes through the filter; the sound comes `at` a later time */
async function later() {
  const out = [];
  for (const [type, from, to, constant, at] of [['highpass', 20, 1700, 0.2, 0.1], ['lowpass', 20000, 900, 0.2, 0.1], ['lowpass', 20000, 900, 0.004, 0.15]] as [BiquadFilterType, number, number, number, number][]) {
    const c = new OfflineAudioContext(1, 9600, RATE), b = c.createBuffer(1, 2000, RATE), f = c.createBiquadFilter(), s = source(c, b);
    b.copyToChannel(noise(2000, 5), 0);
    f.type = type;
    f.Q.value = 0.5;
    f.frequency.value = from;
    f.frequency.setTargetAtTime(to, 0.02, constant);
    s.connect(f).connect(c.destination);
    s.start(at);
    out.push({ type, from, to, constant, at, step: 3, out: pack(every((await c.startRendering()).getChannelData(0).subarray(at * RATE, at * RATE + 1900), 3)) });
  }
  return out;
}

/** Each list is carried out before the start, except those behind an `at` (time of a multiple of 128 samples) */
const AUTOMATION: Record<string, { at: number; do: Step[] }[]> = {
  target: [{ at: 0, do: [['value', 0.2], ['setTargetAtTime', 1, 0.01, 0.02]] }],
  retarget: [{ at: 0, do: [['value', 0], ['cancelScheduledValues', 0], ['setTargetAtTime', 1, 0, 0.03]] }, { at: 0.032, do: [['cancelScheduledValues', 0.032], ['setTargetAtTime', 0, 0.032, 0.01]] }],
  late: [{ at: 0, do: [['value', 0.5], ['setTargetAtTime', 1, 0, 0.03]] }, { at: 0.032, do: [['cancelScheduledValues', 0.05], ['setTargetAtTime', 0.1, 0.05, 0.01]] }],
  fadeIn: [{ at: 0, do: [['value', 0], ['setValueAtTime', 0, 0.0103], ['linearRampToValueAtTime', 0.8, 0.0403], ['setValueAtTime', 0.8, 0.06], ['linearRampToValueAtTime', 0, 0.08]] }],
  cutInFadeIn: [{ at: 0, do: [['value', 0], ['setValueAtTime', 0, 0.01], ['linearRampToValueAtTime', 0.8, 0.07]] }, { at: 0.032, do: [['cancelScheduledValues', 0.032], ['setTargetAtTime', 0, 0.032, 0.02]] }],
  cutBeforeStart: [{ at: 0, do: [['value', 1], ['setValueAtTime', 0, 0.06], ['linearRampToValueAtTime', 0.8, 0.064]] }, { at: 0.032, do: [['cancelScheduledValues', 0.032], ['setTargetAtTime', 0, 0.032, 0.02]] }],
  curve: [{ at: 0, do: [['value', 0], ['setValueAtTime', 0, 0.0102], ['curve', 0.0102, 0.07]] }],
  jump: [{ at: 0, do: [['value', 0], ['setValueAtTime', 0, 0.02], ['setValueAtTime', 1, 0.02], ['setTargetAtTime', 0.3, 0.05, 0.004]] }],
  past: [{ at: 0, do: [['value', 1]] }, { at: 0.032, do: [['setTargetAtTime', 0, 0.01, 0.02]] }],
};

async function automation() {
  const out: Record<string, unknown> = {}, n = 4800;
  for (const name in AUTOMATION) {
    const c = new OfflineAudioContext(1, n, RATE), s = c.createConstantSource(), g = c.createGain();
    s.connect(g).connect(c.destination);
    s.start();
    for (const part of AUTOMATION[name]) {
      if (part.at) void c.suspend(part.at).then(() => { automate(g.gain, part.do); void c.resume(); });
      else automate(g.gain, part.do);
    }
    out[name] = { parts: AUTOMATION[name], out: pack(every((await c.startRendering()).getChannelData(0), 11)) };
  }
  return { step: 11, cases: out };
}

async function panner() {
  const rows = [];
  for (const channels of [1, 2]) for (const pan of [-1, -0.5, -0.12, 0, 0.18, 0.7, 1]) {
    const c = new OfflineAudioContext(2, 256, RATE), b = c.createBuffer(channels, 256, RATE), p = c.createStereoPanner();
    b.getChannelData(0).fill(0.8);
    if (channels > 1) b.getChannelData(1).fill(-0.3);
    p.pan.value = pan;
    const s = source(c, b);
    s.connect(p).connect(c.destination);
    s.start();
    const r = await c.startRendering();
    rows.push([channels, pan, r.getChannelData(0)[200], r.getChannelData(1)[200]]);
  }
  const c = new OfflineAudioContext(2, 4800, RATE), p = c.createStereoPanner(), s = c.createConstantSource();
  p.pan.value = -0.8;
  p.pan.setTargetAtTime(0.9, 0.01, 0.02);
  s.connect(p).connect(c.destination);
  s.start();
  const r = await c.startRendering();
  return { about: 'rows: channels, pan, left, right; input 0.8 and -0.3', rows, moving: { step: 11, left: pack(every(r.getChannelData(0), 11)), right: pack(every(r.getChannelData(1), 11)) } };
}

interface Play { at: number; offset?: number; rate?: number; loop?: [number, number]; stop?: number; target?: [number, number, number] }
/** The speed only moves per block, and Chromium lets it begin with the block after the event. The engine always starts ramps with a block. */
const PLAYS: Record<string, Play> = {
  plain: { at: 0 }, later: { at: 0.02 }, between: { at: 0.0100104 }, offset: { at: 0.005, offset: 0.0123 }, offsetBetween: { at: 0.005, offset: 0.01230729 }, fast: { at: 0.005, rate: 1.37 }, slow: { at: 0.005, rate: 0.61 },
  loop: { at: 0.003, loop: [0, 0.02] }, loopFast: { at: 0.003, loop: [0, 0.02], rate: 1.13, offset: 0.0151 }, loopSlow: { at: 0.003, loop: [0, 0.02], rate: 0.73 }, loopOffset: { at: 0.003, loop: [0, 0.02], offset: 0.0151 }, fastOffset: { at: 0.005, rate: 1.37, offset: 0.0123 }, lateRate: { at: 0.005, offset: 0.0123, target: [1.2, 0.012, 0.004] },
  stop: { at: 0.003, stop: 0.0157 }, moving: { at: 0.003, loop: [0, 0.02], target: [1.8, 1024 / RATE, 0.02] },
};
const TONE: Sound = { frames: 960, channels: 1, hz: 700, tone: 0.5, noise: 0.05, seed: 9 };

async function sources() {
  const out: Record<string, unknown> = {};
  for (const name in PLAYS) {
    const c = new OfflineAudioContext(1, 4096, RATE), d = PLAYS[name], s = source(c, sound(c, TONE));
    if (d.rate) s.playbackRate.value = d.rate;
    if (d.target) s.playbackRate.setTargetAtTime(...d.target);
    if (d.loop) { s.loop = true; [s.loopStart, s.loopEnd] = d.loop; }
    s.connect(c.destination);
    s.start(d.at, d.offset ?? 0);
    if (d.stop) s.stop(d.stop);
    const x = (await c.startRendering()).getChannelData(0);
    out[name] = { ...d, out: pack(d.loop ? x : x.subarray(0, 2560)) };
  }
  return { sound: TONE, cases: out };
}

function limiterOf(c: BaseAudioContext) {
  // As in AudioEngine.build()
  const lim = c.createDynamicsCompressor(), clip = c.createWaveShaper(), cv = new Float32Array(2049), makeup = c.createGain();
  lim.threshold.value = -5;
  lim.knee.value = 4;
  lim.ratio.value = 16;
  lim.attack.value = 0.002;
  lim.release.value = 0.14;
  for (let i = 0; i < 2049; i++) {
    const x = i / 1024 - 1, a = Math.abs(x);
    cv[i] = Math.sign(x) * (a < 0.7 ? a : 0.7 + 0.22 * Math.tanh((a - 0.7) / 0.22));
  }
  clip.curve = cv;
  makeup.gain.value = 0.77;
  return { lim, clip, makeup };
}

/** Input: noise (seeds 21, 22) plus tone, times a level that changes every 4800 samples */
const LEVELS = [0.05, 0.3, 0.9, 2.2, 0.1, 0.6, 3.5, 0.02, 1.2, 0.4];
async function limiter() {
  const n = LEVELS.length * 4800, c = new OfflineAudioContext(4, n, RATE), m = c.createChannelMerger(4), b = c.createBuffer(2, n, RATE), { lim, clip, makeup } = limiterOf(c);
  for (let ch = 0; ch < 2; ch++) {
    const x = b.getChannelData(ch), r = noise(n, 21 + ch);
    for (let i = 0; i < n; i++) x[i] = LEVELS[Math.floor(i / 4800)] * (0.6 * Math.sin((2 * Math.PI * 110 * i) / RATE) + 0.4 * r[i]);
  }
  const s = source(c, b), one = c.createChannelSplitter(2), two = c.createChannelSplitter(2);
  c.destination.channelInterpretation = 'discrete';
  s.connect(lim).connect(makeup).connect(clip).connect(two);
  lim.connect(one);
  one.connect(m, 0, 0);
  one.connect(m, 1, 1);
  two.connect(m, 0, 2);
  two.connect(m, 1, 3);
  m.connect(c.destination);
  s.start();
  const r = await c.startRendering();
  const shape = [];
  for (const v of [-1.4, -1, -0.83, -0.7, -0.3, 0, 0.0004, 0.5, 0.71, 0.9, 1, 1.7]) {
    const d = new OfflineAudioContext(1, 128, RATE), q = d.createConstantSource(), w = limiterOf(d).clip;
    q.offset.value = v;
    q.connect(w).connect(d.destination);
    q.start();
    shape.push([v, (await d.startRendering()).getChannelData(0)[64]]);
  }
  return { levels: LEVELS, step: 13, compressed: [0, 1].map((i) => pack(every(r.getChannelData(i), 13))), out: [2, 3].map((i) => pack(every(r.getChannelData(i), 13))), shape };
}

const SPACES: Exclude<SpaceId, 'none'>[] = ['cabin', 'helmet', 'water', 'open', 'cave'];
async function rooms() {
  const out: Record<string, unknown> = {};
  for (const id of SPACES) {
    const c = new OfflineAudioContext(2, 120000, RATE), ir = impulse(c, id), b = c.createBuffer(2, 4800, RATE), v = c.createConvolver(), s = source(c, b);
    b.copyToChannel(noise(4800, 31), 0);
    b.copyToChannel(noise(4800, 32), 1);
    v.normalize = false;
    v.buffer = ir;
    s.connect(v).connect(c.destination);
    s.start(0.001);
    const r = await c.startRendering(), step = ir.length > 40000 ? 157 : 41;
    out[id] = { length: ir.length, step, impulse: [0, 1].map((i) => pack(every(ir.getChannelData(i), step))), out: [0, 1].map((i) => pack(every(r.getChannelData(i).subarray(0, Math.min(120000, ir.length + 5000)), step))) };
  }
  return out;
}

// ---------------------------------------------------------------- the whole engine

/** Clips of the scene; the port makes the same ones */
const SOUNDS: Record<string, Sound> = {
  'music/tune.webm': { frames: 230400, channels: 2, hz: 220, tone: 0.2, noise: 0.03, seed: 41 },
  'music/tune_tension.webm': { frames: 230400, channels: 2, hz: 330, tone: 0.15, noise: 0, seed: 43 },
  'music/other.webm': { frames: 115200, channels: 2, hz: 165, tone: 0.2, noise: 0.02, seed: 45 },
  'music/scene.webm': { frames: 144000, channels: 2, hz: 262, tone: 0.2, noise: 0.02, seed: 47 },
  'music/hit.webm': { frames: 67200, channels: 2, hz: 523, tone: 0.2, noise: 0.01, seed: 49 },
  'music/layer.webm': { frames: 115200, channels: 2, hz: 440, tone: 0.1, noise: 0, seed: 51 },
  'sfx/knock_1.webm': { frames: 9000, channels: 1, hz: 120, tone: 0.3, noise: 0.2, seed: 61 },
  'sfx/knock_2.webm': { frames: 11000, channels: 1, hz: 150, tone: 0.3, noise: 0.2, seed: 62 },
  'sfx/knock_3.webm': { frames: 7000, channels: 1, hz: 180, tone: 0.3, noise: 0.2, seed: 63 },
  'sfx/chirp.webm': { frames: 24000, channels: 2, hz: 900, tone: 0.2, noise: 0.02, seed: 64 },
  'sfx/wind.webm': { frames: 60000, channels: 2, hz: 90, tone: 0.05, noise: 0.15, seed: 65 },
  'sfx/hum.webm': { frames: 48000, channels: 1, hz: 100, tone: 0.2, noise: 0.01, seed: 67 },
  'sfx/tick.webm': { frames: 115200, channels: 1, hz: 600, tone: 0.1, noise: 0, seed: 68 },
  'voice/one.webm': { frames: 67200, channels: 1, hz: 310, tone: 0.3, noise: 0.05, seed: 71 },
  'voice/two.webm': { frames: 120000, channels: 1, hz: 270, tone: 0.3, noise: 0.05, seed: 72 },
  'voice/three.webm': { frames: 96000, channels: 1, hz: 240, tone: 0.3, noise: 0.05, seed: 73 },
};
const clip = (file: string, loop: boolean, gain = 1) => {
  const dur = SOUNDS[Object.keys(SOUNDS).find((k) => k.endsWith('/' + file))!].frames / RATE;
  return { file, start: 0, end: dur, dur, loop, gain };
};
const MANIFEST = {
  music: {
    tune: { loop: true, bars: 2, duck: 0, stems: { base: clip('tune.webm', true), tension: clip('tune_tension.webm', true) } },
    other: { loop: true, bars: 1, duck: 0, stems: { base: clip('other.webm', true) } },
    scene: { loop: false, bars: 1, duck: 0, stems: { base: clip('scene.webm', false) } },
    hit: { loop: false, bars: 1, duck: 0.35, stems: { base: clip('hit.webm', false) } },
  },
  layers: { haze: { ...clip('layer.webm', true), bars: 1 } },
  sfx: {
    knock_1: { ...clip('knock_1.webm', false, 0.9), bus: 'structure', group: 'test' },
    knock_2: { ...clip('knock_2.webm', false, 0.8), bus: 'structure', group: 'test' },
    knock_3: { ...clip('knock_3.webm', false, 1.1), bus: 'structure', group: 'test' },
    chirp: { ...clip('chirp.webm', false, 0.7), bus: 'suit', group: 'test' },
    wind: { ...clip('wind.webm', true, 0.8), bus: 'air', group: 'test' },
    hum: { ...clip('hum.webm', true, 0.6), bus: 'cabin', group: 'test' },
    tick: { ...clip('tick.webm', true, 0.7), bus: 'signal', group: 'signal' },
  },
  variants: { knock: ['knock_1', 'knock_2', 'knock_3'] },
};
const VOICES: Record<string, { file: string; duration: number }> = Object.fromEntries(['one', 'two', 'three'].map((id) => [id, { file: id + '.webm', duration: SOUNDS[`voice/${id}.webm`].frames / RATE }]));

/** [step, call, arguments]; a step is 1280 samples = 10 blocks. `loop` is [id, key, options, set]; `play` returns a shot that `stopShot` ends. */
const STEP = 1280;
const SCRIPT: [number, string, ...any[]][] = [
  [0, 'setVolumes', { master: 0.9, music: 0.7, sfx: 0.8, voice: 1 }],
  [0, 'setMedium', 'cabin', 0.6, null],
  [1, 'setMusic', 'tune', { fade: 1.2, stems: { tension: 0.4 } }],
  [2, 'loop', 'hum', 'hum', {}, { gain: 0.5, rate: 1, lowpass: 20000 }],
  [3, 'loop', 'wind', 'wind', { phase: 0.25 }, { gain: 0.7, rate: 1.1, lowpass: 4000 }],
  [10, 'play', 'knock', { gain: 0.8, pan: -0.4 }],
  [16, 'play', 'knock', { gain: 0.8, rate: 1.21, pan: 0.6, lowpass: 1800 }],
  [22, 'play', 'knock_2', { gain: 1, bus: 'ground' }],
  [30, 'loop', 'tick', 'tick', { pan: true }, { gain: 0.8, pan: -0.5 }],
  [40, 'setLayer', 'haze', 0.5, 0.8],
  [44, 'loop', 'tick', 'tick', { pan: true }, { gain: 0.6, pan: 0.7, t: 0.1 }],
  [50, 'voice', 'one', {}],
  [70, 'play', 'chirp', { gain: 1, delay: 0.1, pan: 0.3 }],
  [72, 'loop', 'wind', 'wind', { phase: 0.25 }, { gain: 0.3, rate: 0.8, lowpass: 900, t: 0.4 }],
  [100, 'setStem', 'tension', 1, 0.5],
  [118, 'setMix', 0.6, 0.5, 0.6],
  [120, 'setMedium', 'suit_vacuum', 0.6, null],
  [126, 'play', 'knock_3', { gain: 1, bus: 'ground' }],
  [128, 'setContact', 0.2],
  [132, 'setContact', 1],
  [134, 'voice', 'two', { gain: 0.8 }],
  [150, 'setPaused', true],
  [170, 'setPaused', false],
  [215, 'stopVoice'],
  [226, 'playOneShotMusic', 'hit', { gain: 0.9 }],
  [240, 'setMedium', 'water', 0.8, null],
  [246, 'play', 'knock_1', { gain: 1, bus: 'water', from: 0.05 }],
  [250, 'play', 'chirp', { gain: 1, bus: 'water' }],
  [256, 'stopShot'],
  [262, 'setLayer', 'haze', 0, 0.6],
  [270, 'setMusic', 'other', { fade: 0.9, from: 0 }],
  [300, 'setMedium', 'suit_air', 0.5, [0.6, 1800]],
  [306, 'loop', 'hum', 'hum', {}, { gain: 0 }],
  [312, 'playOneShotMusic', 'scene', {}],
  [330, 'setVolumes', { master: 1, music: 0.4, sfx: 1, voice: 0.8 }],
  [340, 'voice', 'three', {}],
  [380, 'stopOneShots', 0.6],
  [384, 'setMusic', null, { fade: 1 }],
  [390, 'setMedium', 'chase_vacuum', 0.6, null],
  [400, 'stopAllLoops', 0.5],
  [430, 'end'],
];

/** mulberry32, as in tests/baseline/env.mjs */
function random(seed: number) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

async function engine() {
  const steps = SCRIPT.at(-1)![0], n = steps * STEP, c = new OfflineAudioContext(8, n, RATE), merger = c.createChannelMerger(8);
  c.destination.channelInterpretation = 'discrete';
  merger.connect(c.destination);
  const tap = (i: number) => {
    const s = c.createChannelSplitter(2), g = c.createGain();
    g.channelCount = 2;
    g.channelCountMode = 'explicit';
    g.connect(s);
    s.connect(merger, 0, i);
    s.connect(merger, 1, i + 1);
    return g;
  };
  Math.random = random(7);
  const m = manifest as any, base = '/none/';
  for (const kind of ['music', 'layers', 'sfx', 'variants'] as const) Object.assign(m[kind], MANIFEST[kind]);
  const e: any = new AudioEngine(base, base + 'voice/', { ctx: c, master: tap(0), music: tap(2), sfx: tap(4), voice: tap(6) });
  for (const k in SOUNDS) {
    const buf = sound(c, SOUNDS[k]);
    e.cache.set(base + k, { p: Promise.resolve(buf), buf, bytes: buf.length * 4, used: 0, music: true });
  }
  await e.unlock();
  await e.indexP;
  e.index = VOICES;
  // Lines and pieces are dropped from the cache after use, but the scene has them only here
  e.cache.delete = () => true;
  // Chromium stops calculating a node when its last source has ended; a ramp that runs on it then stands still and goes on with the
  // next sound. When exactly depends on the main thread, so it is not the same twice. It also begins filters anew when the first
  // stereo sound arrives. A source of zeros in stereo keeps the nodes awake and in stereo.
  const zero = c.createConstantSource(), zeros = c.createChannelMerger(2);
  zero.offset.value = 0;
  zero.connect(zeros, 0, 0);
  zero.connect(zeros, 0, 1);
  for (const node of [e.voiceHp, e.shotBus, e.layerBus, e.openLp, ...[...e.cats.values()].map((k: any) => k.input)]) zeros.connect(node);
  zero.start();
  const notes: [number, string, any?][] = [], levels: number[] = [];
  let step = 0, shot: any = null;
  e.onVoiceEnd = (id: string) => notes.push([step, 'voiceEnd', id]);
  const idle = async () => {
    for (let k = 0; k < 3; k++) {
      await new Promise((r) => {
        const x = new MessageChannel();
        x.port1.onmessage = r;
        x.port2.postMessage(0);
      });
    }
  };
  const run = async () => {
    e.tick();
    for (const [at, call, ...a] of SCRIPT) {
      if (at !== step || call === 'end') continue;
      if (call === 'loop') e.loop(a[0], a[1], a[2]).set(a[3]);
      else if (call === 'play') shot = e.play(a[0], a[1]);
      else if (call === 'stopShot') shot.stop(0.2);
      else if (call === 'voice') void e.voice(a[0], a[1]).then((d: number) => notes.push([step, 'voice', d]));
      else if (call === 'playOneShotMusic') { const s = step; void e.playOneShotMusic(a[0], a[1]).then(() => notes.push([step, 'oneShotEnd', a[0]])); void s; } else e[call](...a);
    }
    await idle();
    if (step % 10 === 0) levels.push(+e.getVoiceLevel().toFixed(6), +e.musicBar.toFixed(6));
  };
  const hook = (k: number) => {
    if (k >= steps) return;
    void c.suspend((k * STEP) / RATE).then(async () => {
      step = k;
      await idle();
      hook(k + 1);
      await run();
      await c.resume();
    });
  };
  hook(1);
  await run();
  const b = await c.startRendering();
  const EVERY = 331;
  return {
    about: 'the real AudioEngine with calculated sounds: `script` are calls [step, name, arguments] at step * stepFrames, before that tick(). `out`: every `every`-th sample of master, music, sfx (with ui) and voice, left and right. `levels`: getVoiceLevel and musicBar every 10 steps. Math.random is mulberry32(7). `notes`: [step, what, value]',
    stepFrames: STEP, every: EVERY, sounds: SOUNDS, manifest: MANIFEST, voices: VOICES, script: SCRIPT, notes, levels, epoch: e.epoch,
    out: [0, 1, 2, 3, 4, 5, 6, 7].map((i) => pack(every(b.getChannelData(i), EVERY))),
  };
}

Object.assign(window, { nodes: async () => ({ filters: await filters(), automation: await automation(), panner: await panner(), sources: await sources(), limiter: await limiter(), rooms: await rooms() }), engine, ready: true });
