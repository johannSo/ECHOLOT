/** Raumantworten, im Browser errechnet (keine Dateien): frühe Rückwürfe plus Rauschfahne, deren Höhen schneller sterben. Energie 1 = 0 dB. */
export type SpaceId = 'none' | 'cabin' | 'helmet' | 'water' | 'open' | 'cave';
/** Nachhall (s), Vorlauf (ms), Tiefpass am Anfang/Ende der Fahne (Hz), frühe Rückwürfe [ms, Pegel] */
interface Def { rt: number; pre: number; hi: number; lo: number; early: [number, number][]; tail: number }
const DEF: Record<Exclude<SpaceId, 'none'>, Def> = {
  cabin: { rt: 0.24, pre: 3, hi: 5200, lo: 1200, tail: 0.6, early: [[3.1, 0.5], [4.9, -0.42], [7.3, 0.34], [10.6, 0.25], [15.1, -0.2]] }, // gepolsterte, vollgestellte Kabine
  helmet: { rt: 0.07, pre: 0.6, hi: 7000, lo: 2500, tail: 0.35, early: [[0.8, 0.6], [1.45, -0.5], [2.2, 0.42], [3.3, -0.3], [4.6, 0.2]] }, // Kugelschale 15 cm vor dem Gesicht
  water: { rt: 2.9, pre: 18, hi: 2400, lo: 260, tail: 1, early: [[22, 0.35], [41, 0.28], [67, -0.2]] }, // Eisdecke und Grund werfen zurück, Höhen verschwinden
  open: { rt: 1.5, pre: 45, hi: 1800, lo: 300, tail: 1, early: [[60, 0.2], [130, -0.14]] }, // weite Landschaft: nur ferne, dumpfe Streuung
  cave: { rt: 1.1, pre: 7, hi: 2600, lo: 500, tail: 0.9, early: [[9, 0.4], [14, -0.35], [23, 0.3], [31, 0.2]] },
};
export function impulse(c: BaseAudioContext, id: Exclude<SpaceId, 'none'>): AudioBuffer {
  const d = DEF[id], sr = c.sampleRate, n = Math.ceil((d.pre / 1000 + d.rt * 1.15) * sr), b = c.createBuffer(2, n, sr); let seed = 7 + id.length * 131; const rnd = () => (seed = (seed * 16807) % 2147483647) / 1073741823.5 - 1;
  for (let ch = 0; ch < 2; ch++) {
    const x = b.getChannelData(ch), p = Math.round((d.pre / 1000) * sr); let y1 = 0, y2 = 0, e = 0;
    for (let i = p; i < n; i++) { const t = (i - p) / sr, u = Math.min(1, t / d.rt), k = 1 - Math.exp((-2 * Math.PI * d.hi * Math.pow(d.lo / d.hi, u)) / sr); y1 += (rnd() - y1) * k; y2 += (y1 - y2) * k; const v = y2 * Math.pow(10, -3 * u * (t / d.rt > 1 ? t / d.rt : 1)) * Math.min(1, t / (0.004 + d.rt * 0.03)); x[i] = v; e += v * v; }
    const g = d.tail / Math.sqrt(e || 1), f = Math.round(0.02 * sr); for (let i = p; i < n; i++) x[i] *= g * Math.min(1, (n - i) / f); for (const [ms, a] of d.early) { const o = Math.round((ms * (ch ? 1.07 : 1) / 1000) * sr); for (let i = 0; i < 24 && o + i < n; i++) x[o + i] += (a * (1 - Math.cos((2 * Math.PI * i) / 24))) / 24; }
  }
  return b;
}
