// displays.json.gz: everything the six displays of the cockpit draw, recorded call by call with a canvas that only listens,
// and the formats of their numbers. Curves only once: they do not depend on the language.
import { CockpitScreens, fmtDist, fmtSpeed, fmtTime, type ShipTelemetry } from '../../../src/entities/cockpitScreens';
import { LANG } from '../../../src/core/i18n';
import LINES from '../../../src/story/lines';
import { BODY } from '../../../src/world/bodies';
import type { Context, Instance } from './common';

const NUMBERS = [0, -0.04, 0.05, 1.25, 9.96, 99.94, 99.96, 100, 999.5, 1234.5, -1500, 9999.4, 1e4, 54321, 99999, 1e5, 1234567, 9.9e6, 3.844e8, 9.9e8, 1.2e9, 7.4e10, 7.6e10, 4.5e12, -12345678];
const TIMES = [-1, 0, 59.9, 60, 3599, 3600, 86399, 172799, 172800, 1e7, Infinity];

export default async function (c: Context) {
  const de = await c.fresh(), en = await c.fresh({ lang: 'en' });
  const one = (i: Instance, curves: boolean) => i.run(() => i.module.pages(curves));
  c.write('displays.json.gz', { numbers: NUMBERS, times: TIMES.map((t) => (Number.isFinite(t) ? t : null)), cases: cases('en').map(({ mode, altitudeRef, targetName, missionDate, signal, ...t }) => t), de: one(de, true), en: one(en, false) });
}

const round = (x: number) => Math.round(x * 1e3) / 1e3;

/** #rrggbbaa of what the page wrote */
function colour(s: string) {
  const rgb = /^rgb\((\d+),(\d+),(\d+)\)$/.exec(s);
  if (rgb) return rgb.slice(1).map((x) => Number(x).toString(16).padStart(2, '0')).join('') + 'ff';
  const h = s.slice(1), full = h.length === 3 ? [...h].map((x) => x + x).join('') : h;
  return full.length === 6 ? full + 'ff' : full;
}

/** Listens like a canvas. Coordinates are recorded in pixels, after all turns and shifts. */
class Listener {
  texts: unknown[] = []; strokes: unknown[] = []; fills: unknown[] = []; shades: unknown[] = [];
  m = [1, 0, 0, 1, 0, 0]; saved: any[] = []; path: (string | number)[] = []; dash: number[] = [];
  font = ''; textAlign = 'left'; textBaseline = ''; fillStyle: any = '#000'; strokeStyle = '#000'; lineWidth = 1; globalAlpha = 1; lineJoin = ''; lineCap = '';
  at(x: number, y: number) { const m = this.m; return [round(m[0] * x + m[2] * y + m[4]), round(m[1] * x + m[3] * y + m[5])]; }
  get k() { return Math.hypot(this.m[0], this.m[1]); }
  setTransform(...m: number[]) { this.m = m; }
  transform(a: number, b: number, c: number, d: number, e: number, f: number) { const m = this.m; this.m = [m[0] * a + m[2] * b, m[1] * a + m[3] * b, m[0] * c + m[2] * d, m[1] * c + m[3] * d, m[0] * e + m[2] * f + m[4], m[1] * e + m[3] * f + m[5]]; }
  translate(x: number, y: number) { this.transform(1, 0, 0, 1, x, y); }
  rotate(a: number) { this.transform(Math.cos(a), Math.sin(a), -Math.sin(a), Math.cos(a), 0, 0); }
  save() { const { m, font, textAlign, fillStyle, strokeStyle, lineWidth, globalAlpha } = this; this.saved.push({ m, font, textAlign, fillStyle, strokeStyle, lineWidth, globalAlpha }); }
  restore() { Object.assign(this, this.saved.pop()); }
  setLineDash(d: number[]) { this.dash = d; }
  beginPath() { this.path = []; }
  moveTo(x: number, y: number) { this.path.push('M', ...this.at(x, y)); }
  lineTo(x: number, y: number) { this.path.push(this.path.length ? 'L' : 'M', ...this.at(x, y)); }
  closePath() {}
  arc(x: number, y: number, r: number) { this.path.push('A', ...this.at(x, y), round(r * this.k)); }
  rect() { this.path.push('R'); }
  clip() {}
  createLinearGradient() { return { addColorStop() {} }; }
  createRadialGradient(x0: number, y0: number, r0: number, x1: number, y1: number, r1: number) {
    const shade: unknown[] = [...this.at(x0, y0), round(r0 * this.k), ...this.at(x1, y1), round(r1 * this.k)];
    this.shades.push(shade);
    return { addColorStop: (_: number, s: string) => shade.push(colour(s)) };
  }
  fill() { if (typeof this.fillStyle === 'string') this.fills.push([colour(this.fillStyle), ...this.path]); }
  fillRect(x: number, y: number, w: number, h: number) { if (typeof this.fillStyle === 'string') this.fills.push([colour(this.fillStyle), 'R', ...this.at(x, y), ...this.at(x + w, y + h)]); }
  strokeRect(x: number, y: number, w: number, h: number) { this.strokes.push([colour(this.strokeStyle), round(this.lineWidth * this.k), 1, 0, 'M', ...this.at(x, y), 'L', ...this.at(x + w, y), 'L', ...this.at(x + w, y + h), 'L', ...this.at(x, y + h)]); }
  stroke() { this.strokes.push([colour(this.strokeStyle), round(this.lineWidth * this.k), this.globalAlpha, this.dash.length, ...this.path]); }
  /** B612 Mono: every sign is 0.65 em wide, except for those it lacks (Canvas2D.cs) */
  measureText(s: string) { const size = Number(/ ([\d.]+)px/.exec(this.font)![1]); return { width: [...s].reduce((w, z) => w + (z === '₂' || z === '₄' ? 0.65 * 0.62 : z === '∞' ? 0.8 : z === '\u2009' ? 0.2 : 0.65), 0) * size }; }
  fillText(s: string, x: number, y: number) { const f = /^(\d+) ([\d.]+)px/.exec(this.font)!; this.texts.push([s, ...this.at(x, y), round(Number(f[2]) * this.k), this.textAlign, f[1] === '700', colour(this.fillStyle)]); }
}

/** Moments of a flight: on the ground, landing, in orbit, travelling, entering, far too much of everything. */
function cases(lang: string): any[] {
  const L = (de: string, en: string) => (lang === 'de' ? de : en);
  const sys = { lox: 0.92, ch4: 0.91, cabinP: 1.013, ppO2: 21.2, co2: 0.31, cabinT: 21.4, busA: 28.2, busB: 28.1, load: 3.4, soc: 0.97, thrust: [0, 0, 0], chamber: [0, 0, 0], lift: 0, liftChamber: 0, nozzleT: 280, liftT: 281 };
  const signal = Array.from({ length: 96 }, (_, i) => round(Math.sin(i * 0.41) * Math.exp(-(((i - 50) / 22) ** 2)) * 1.2));
  const rest = { speed: 0, vSpeed: 0, hSpeed: 0, altitude: 3.2, altitudeRef: L('über Grund', 'alt ground'), radarAlt: 0, fuel: 0.93, throttle: 0, mode: L('Gelandet', 'Landed'), heading: 0.6, pitch: 0.02, roll: -0.03, targetName: null, targetDistance: null, targetEta: null, targetDir: null, body: 'moon', gravity: 1.62, pressure: 0, outsideTemp: 250, gear: 1, lights: false, cruise: false, timeWarp: 1, missionDate: L('16. März 2080', '16 March 2080'), missionDay: 3, lightDelay: 1.28, heartRate: 62, o2: 1, signal: null, signalStrength: 0, signalBearing: null, warnings: [], velocityDir: null, gLoad: 0.165, slope: 0.03, hullTemp: 262, sys };
  return [
    rest,
    { ...rest, speed: 23.4, vSpeed: -21.2, hSpeed: 9.9, altitude: 412.7, radarAlt: 388, throttle: 0.42, mode: L('Landeanflug', 'Landing approach'), pitch: 0.14, roll: 0.35, heading: 4.4, targetName: L('Landeplatz', 'Landing site'), targetDistance: 1543, targetEta: 71, targetDir: { az: 0.4, el: -0.6 }, gear: 0.5, lights: true, heartRate: 96, signal, signalStrength: 0.62, signalBearing: { az: -0.62, el: 0.21 }, warnings: ['SINKRATE'], velocityDir: { az: -0.3, el: -1.1 }, gLoad: 1.24, slope: undefined, sys: { ...sys, lox: 0.4, ch4: 0.38, lift: 0.7, liftChamber: 61, liftT: 1420, thrust: [0.1, 0.42, 0.1], chamber: [9, 48, 9], nozzleT: 900 }, fuel: 0.39 },
    { ...rest, body: 'mars', speed: 3412, vSpeed: 120, hSpeed: 3409.9, altitude: 212000, radarAlt: null, mode: L('Flugregelung', 'Flight control'), pitch: -0.4, roll: 2.6, heading: 1.52, targetName: 'Phobos', targetDistance: 5.9e6, targetEta: 1890, targetDir: { az: 2.6, el: 0.2 }, gravity: 3.31, gear: 0, lightDelay: 760, velocityDir: { az: 0.1, el: 0.05 }, gLoad: 0, slope: undefined },
    { ...rest, body: 'jupiter', altitudeRef: L('über 1 bar', 'alt 1 bar'), speed: 4.2e7, vSpeed: 0, hSpeed: 0, altitude: 8.4e10, radarAlt: null, throttle: 1, mode: L('Reiseflug', 'Cruise'), heading: 6.1, targetName: 'Enceladus', targetDistance: 1.31e12, targetEta: 31000, targetDir: { az: -0.05, el: 0.02 }, gravity: 0.0001, outsideTemp: 3, gear: 0, cruise: true, timeWarp: 100000, missionDate: L('24. September 2081', '24 September 2081'), missionDay: 558, lightDelay: 4520, slope: undefined, signal, signalStrength: 1.4, signalBearing: { az: 3.1, el: -1.5 } },
    { ...rest, body: 'titan', speed: 1893, vSpeed: -880, hSpeed: 1676, altitude: 5911, radarAlt: 5870, throttle: 0.05, mode: L('Entkoppelt', 'Decoupled'), pitch: 1.2, roll: -1.4, heading: 3.1, pressure: 146700, outsideTemp: 94, gear: 0, fuel: 0.08, hullTemp: 1410, heartRate: 143, o2: 0.42, warnings: ['TREIBSTOFF', 'FAHRWERK'], velocityDir: { az: 0.02, el: -0.4 }, gLoad: 3.8, slope: undefined, targetName: L('Kraken Mare, Forschungsplattform', 'Kraken Mare, research platform'), targetDistance: 48211, targetEta: 25, targetDir: { az: 0, el: -0.02 }, sys: { ...sys, lox: 0.09, ch4: 0.07, ppO2: 16.2, co2: 0.9, soc: 0.08, load: 12.75, nozzleT: 2950, thrust: [1, 1, 1], chamber: [118, 119, 117] } },
    { ...rest, body: 'earth', altitudeRef: L('über Normalnull', 'alt datum'), speed: 12890, vSpeed: 9100, hSpeed: 9129, altitude: 6.4e6, radarAlt: null, mode: L('Zeitraffer', 'Time-lapse'), pitch: -1.5, roll: 0, heading: 5.2, gravity: 2.4, pressure: 0.004, gear: 0, lightDelay: 0.02, velocityDir: { az: 1, el: 0.6 }, slope: undefined, hullTemp: 990 },
  ];
}

/** Longest radio message, in the language of the instance */
const longest = () => LINES.reduce((a, b) => (b.text.length > a.text.length ? b : a)).text;

export function pages(curves: boolean) {
  const lang = LANG;
  (document as any).createElement = () => { const x = new Listener(); return { width: 0, height: 0, getContext: () => x }; };
  const shown = cases(lang).map((c, n) => {
    const { body, signal, ...rest } = c, t = { ...rest, bodyName: BODY[body].name, signal: signal ? Float32Array.from(signal) : null } as ShipTelemetry;
    const screens = new CockpitScreens(1);
    const objective = n === 0 ? ['', ''] : lang === 'de' ? ['Lande die Kormoran auf dem Feld neben dem Turm von Daedalus und steig aus', 'G  Fahrwerk   ·   L  Scheinwerfer   ·   X  Landeautomatik einschalten'] : ['Land the Kormoran on the field next to the tower of Daedalus and get out', 'G  Gear   ·   L  Lights   ·   X  Switch on the autoland computer'];
    screens.setObjective(objective[0], objective[1]);
    const radio = n % 2 ? ['falk · Darmstadt', longest()] : ['', ''];
    if (radio[1]) screens.setRadio(radio[0], radio[1]);
    for (let i = 0; i < 40; i++) screens.update(0.26, { ...t, radarAlt: t.radarAlt === null ? null : t.radarAlt + (40 - i) * 3 + 12 * Math.sin(i), altitude: t.altitude + (40 - i) * 3.5 });
    const record = () => {
      for (const p of screens.pages) Object.assign(p.ctx, { texts: [], strokes: [], fills: [], shades: [] });
      screens.update(0, t, true);
      return screens.pages.map((p) => { const { texts, strokes, fills, shades } = p.ctx as any; return curves ? { texts, strokes, fills, shades } : { texts }; });
    };
    const full = record();
    screens.power = 0.6;
    return { objective, radio, mode: t.mode, altitudeRef: t.altitudeRef, targetName: t.targetName, missionDate: t.missionDate, signal: signal ?? null, pages: full, boot: n ? undefined : record() };
  });
  return { shown, dist: NUMBERS.map(fmtDist), speed: NUMBERS.map(fmtSpeed), time: TIMES.map(fmtTime) };
}
