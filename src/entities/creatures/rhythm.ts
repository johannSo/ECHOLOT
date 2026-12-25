/**
 * The one rhythm of ECHOLOT: lub - dub - pause. Everything that beats (creatures, audio, UI) uses this file.
 * Every world that passes the song on adds a voice.
 */
export const BEAT_PERIOD = 2.4;
export const LUB = 0;
export const DUB = 0.4;

export interface Voice { at: number; attack: number; release: number; gain: number; from: number }

/** `from`: number of voices needed until this one is heard. 1 heart/Jupiter/Europa, 2 Enceladus, 3 Titan, 4 Uranus, 5 Triton */
export const VOICES: readonly Voice[] = [
  { at: LUB, attack: 0.05, release: 0.2, gain: 1.0, from: 1 },
  { at: DUB, attack: 0.045, release: 0.17, gain: 0.72, from: 1 },
  { at: 1.6, attack: 0.09, release: 0.24, gain: 0.34, from: 2 },
  { at: 2.0, attack: 0.3, release: 0.42, gain: 0.26, from: 3 },
  { at: 1.0, attack: 0.03, release: 0.06, gain: 0.2, from: 4 },
  { at: 1.14, attack: 0.03, release: 0.08, gain: 0.16, from: 4 },
  { at: 0.2, attack: 0.7, release: 0.9, gain: 0.2, from: 5 },
];

/** Ist die Stimme, die ab `from` dazukommt, zu hören? Eine Zahl unter 0 wählt einzelne aus: −(1 Herz + 2 Enceladus + 4 Titan + 8 Uranus + 16 Triton). So hat im gemeinsamen Spiel jeder Helm seine eigene (docs/CREW.md 6.2) */
export const sounds = (voices: number, from: number): boolean => (voices < 0 ? !!((-voices >> (from - 1)) & 1) : from <= voices);

const norm = (v: Voice) => {
  // peak of (1-e^{-x/a}) e^{-x/r} is at x = a ln(1 + r/a)
  const x = v.attack * Math.log(1 + v.release / v.attack);
  return 1 / ((1 - Math.exp(-x / v.attack)) * Math.exp(-x / v.release));
};
const NORM = VOICES.map(norm);

/** Set by the sound director only: `shift` (s) slides the visible beat onto the bar grid of the music, `loose` scales the drift. */
export const sync = { shift: 0, loose: 1 };

/** Living hearts are never exact: the beat drifts by a few percent. Phase in beats (not wrapped). */
export function beatCount(t: number): number {
  return (t + sync.shift) / BEAT_PERIOD + sync.loose * (0.021 * Math.sin(t * 0.37) + 0.013 * Math.sin(t * 0.83 + 1.3));
}

/** Position inside the current beat, 0..1. */
export function beatPhase(t: number): number {
  const b = beatCount(t);
  return b - Math.floor(b);
}

/** Envelope 0..1 for a given phase in beats. */
export function pulseAtPhase(phase: number, voices = 1): number {
  const s = (phase - Math.floor(phase)) * BEAT_PERIOD;
  let sum = 0;
  for (let i = 0; i < VOICES.length; i++) {
    const v = VOICES[i];
    if (!sounds(voices, v.from)) continue;
    let x = s - v.at;
    if (x < 0) x += BEAT_PERIOD;
    sum += v.gain * NORM[i] * (1 - Math.exp(-x / v.attack)) * Math.exp(-x / v.release);
  }
  return Math.min(1, sum);
}

/** Heartbeat envelope 0..1 at time t (seconds). */
export function pulse(t: number, voices = 1): number {
  return pulseAtPhase(beatCount(t), voices);
}

const f = (n: number) => n.toFixed(5);
/** GLSL twin: `float crPulse(float phaseInBeats)`, compiled for a fixed number of voices. */
export function pulseGLSL(voices: number): string {
  const body = VOICES.map((v, i) => v.from > voices ? '' :
    `x = s - ${f(v.at)}; x += x < 0.0 ? ${f(BEAT_PERIOD)} : 0.0; r += ${f(v.gain * NORM[i])} * (1.0 - exp(-x * ${f(1 / v.attack)})) * exp(-x * ${f(1 / v.release)});`).join('\n');
  return `float crPulse(float phase){ float s = fract(phase) * ${f(BEAT_PERIOD)}; float r = 0.0; float x;\n${body}\nreturn min(r, 1.0); }`;
}
