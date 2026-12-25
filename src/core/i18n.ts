/** Sprache des Spiels. Beide Fassungen stehen im Code nebeneinander: L('deutsch', 'english').
 *  Die Sprache steht fest, bevor irgendein Modul Texte auswertet; ein Wechsel lädt die Seite neu. */
export type Lang = 'de' | 'en';
const K = 'echolot.lang', ok = (x: unknown): x is Lang => x === 'de' || x === 'en';
function detect(): Lang {
  try { const q = new URLSearchParams(location.search).get('lang'); if (ok(q)) return q; } catch { /* Node */ }
  try { const s = localStorage.getItem(K); if (ok(s)) return s; } catch { /* privat */ }
  try { const w = /^echolot:(de|en)(?::|$)/.exec(window.name)?.[1]; if (ok(w)) return w; } catch { /* Node */ }
  const n = typeof document !== 'undefined' && typeof navigator !== 'undefined' ? navigator.languages?.[0] ?? navigator.language : 'de'; return /^de\b/i.test(n ?? 'de') ? 'de' : 'en';
}
export const LANG: Lang = detect(), EN = LANG === 'en', LOCALE = EN ? 'en-GB' : 'de-DE';
/** deutsche und englische Fassung eines Textes (oder einer Liste, Vorlage, Funktion) */
export const L = <T>(de: T, en: T): T => (EN ? en : de);
/** Zahl mit festen Nachkommastellen im Format der Sprache, ohne Tausendertrennung */
export const dec = (v: number, d = 1) => (EN ? v.toFixed(d) : v.toFixed(d).replace('.', ','));
/** Sprache merken und neu laden. window.name überlebt das Neuladen auch dort, wo der Browser nichts speichern darf. */
export function setLang(l: Lang) {
  if (l === LANG) return; try { localStorage.setItem(K, l); } catch { try { localStorage.removeItem(K); /* Speicher voll: der alte Wert ginge sonst vor */ } catch { /* privat */ } } try { window.name = 'echolot:' + l + (/^echolot:(?:de|en)(:[^]*)$/.exec(window.name)?.[1] ?? ''); /* dahinter kann der Spielstand stehen, siehe settings.ts */ } catch { /* egal */ }
  const u = new URL(location.href); if (u.searchParams.has('lang')) { u.searchParams.delete('lang'); location.replace(u.href); } else location.reload();
}
if (typeof document !== 'undefined' && document.documentElement) document.documentElement.lang = LANG; // Prüfstände in Node haben kein documentElement
