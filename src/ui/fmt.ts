import { L, LOCALE } from '../core/i18n';
/** Zahlen- und Datumsformate der Spielsprache für Anzeigen. Geschütztes Leerzeichen vor Einheiten. */
const N = ' ', cache = new Map<number, Intl.NumberFormat>();
export function num(v: number, d = 0): string { let f = cache.get(d); if (!f) cache.set(d, (f = new Intl.NumberFormat(LOCALE, { minimumFractionDigits: d, maximumFractionDigits: d }))); if (Math.abs(v) < 0.5 * 10 ** -d) v = 0; return f.format(v).replace('-', '−'); }
/** etwa drei gültige Ziffern */
export const sig = (v: number) => { const a = Math.abs(v); return num(v, a >= 100 || a === 0 ? 0 : a >= 10 ? 1 : 2); };
/** Strecke als [Zahl, Einheit] */
export function dist(m: number): [string, string] {
  const a = Math.abs(m); if (a < 995) return [num(m, a < 9.95 ? 1 : 0), 'm']; if (a < 999.5e3) return [num(m / 1e3, a < 99.5e3 ? 1 : 0), 'km']; if (a < 9.995e8) return [num(Math.round(m / 1e3 / (a > 1e7 ? 100 : 1)) * (a > 1e7 ? 100 : 1)), 'km'];
  if (a < 7.4e10) return [num(m / 1e9, a < 1e10 ? 2 : 1), L('Mio. km', 'M km')]; if (a > 1e15) return [num(m / 9.4607e15, a < 9.4607e16 ? 1 : 0), L('Lichtjahre', 'light years')]; return [num(m / 1.495978707e11, 2), L('AE', 'AU')];
}
export const distS = (m: number) => dist(m).join(N);
export function speed(v: number): [string, string] { const a = Math.abs(v); if (a < 999.5) return [num(v, a < 9.95 ? 1 : 0), 'm/s']; return [num(v / 1e3, a < 99.95e3 ? 2 : 0), 'km/s']; }
export const speedS = (v: number) => speed(v).join(N);
export const temp = (K: number) => num(K - 273.15) + N + '°C';
export function press(pa: number): string { if (pa < 0.01) return L('Vakuum', 'Vacuum'); if (pa < 100) return num(pa, pa < 10 ? 1 : 0) + N + 'Pa'; if (pa < 1e4) return num(pa / 100, 1) + N + 'mbar'; const b = pa / 1e5; return num(b, b < 10 ? 2 : b < 100 ? 1 : 0) + N + 'bar'; }
export function span(sec: number): string { if (sec < 1) return L(`unter 1${N}s`, `under 1${N}s`); if (sec < 90) return num(sec) + N + 's'; if (sec < 5400) return num(sec / 60) + N + 'min'; const h = Math.floor(sec / 3600), m = Math.round((sec % 3600) / 60); return m ? `${h}${N}h ${m}${N}min` : `${h}${N}h`; }
export function days(d: number): string { return d < 1.5 ? num(d * 24) + N + L('Stunden', num(d * 24) === '1' ? 'hour' : 'hours') : num(d) + N + L('Tage', 'days'); }
/** Rotationsdauer */
export function rot(d: number): string { return d < 3 ? span(Math.round(d * 1440) * 60) : num(d, d < 100 ? 1 : 0) + N + L('Tage', 'days'); }
const DF = new Intl.DateTimeFormat(LOCALE, { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' });
export const date = (jd: number) => DF.format(new Date((jd - 2440587.5) * 864e5));
export const clock = (jd: number) => new Date((jd - 2440587.5) * 864e5).toISOString().slice(11, 16);
export const JD0 = 2480824.5;
/** Missionstag, beginnt mit Tag 1 */
export const day = (jd: number) => Math.max(1, Math.floor(jd - JD0) + 1);
export const latlon = (lat: number, lon: number) => `${num(Math.abs(lat), 1)}° ${lat < 0 ? 'S' : 'N'}, ${num(Math.abs(lon), 1)}° ${lon < 0 ? 'W' : L('O', 'E')}`;
