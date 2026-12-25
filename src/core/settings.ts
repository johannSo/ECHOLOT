import { LANG } from './i18n';
export interface Settings { quality: 'niedrig' | 'mittel' | 'hoch'; resolution: number; dynamicRes: boolean; master: number; music: number; sfx: number; voice: number; subtitles: boolean; sensitivity: number; invertY: boolean; fov: number; grain: boolean; /** Gegenwehr: ruhig = alles erscheint, nichts schadet */ resist: 'normal' | 'ruhig'; }
const DEF: Settings = { quality: 'mittel', resolution: 1, dynamicRes: true, master: 0.9, music: 0.7, sfx: 0.8, voice: 1, subtitles: true, sensitivity: 1, invertY: false, fov: 62, grain: true, resist: 'normal' };
const K = 'echolot.settings.v1', KS = 'echolot.save.v1';
export function loadSettings(): Settings { try { return { ...DEF, ...JSON.parse(localStorage.getItem(K) || '{}') }; } catch { return { ...DEF }; } }
export function storeSettings(s: Settings) { try { localStorage.setItem(K, JSON.stringify(s)); } catch { /* privat */ } }
/** Wo der Browser nichts speichern darf, reist der Spielstand hinter der Sprache in window.name mit: Sprachwechsel und „Zum Hauptmenü“ laden die Seite neu */
const NAME = /^echolot:(de|en)(?::([^]*))?$/, carry = (s: string) => { try { window.name = `echolot:${NAME.exec(window.name)?.[1] ?? LANG}${s && ':' + s}`; } catch { /* Node */ } };
export function loadSave<T>(): T | null { try { const s = localStorage.getItem(KS); if (s) return JSON.parse(s); } catch { /* privat */ } try { return JSON.parse(NAME.exec(window.name)?.[2] || 'null'); } catch { return null; } }
export function storeSave(s: unknown) { const t = JSON.stringify(s); try { localStorage.setItem(KS, t); } catch { carry(t); } }
export function clearSave() { try { localStorage.removeItem(KS); } catch { /* privat */ } try { if (NAME.exec(window.name)?.[2]) carry(''); } catch { /* Node */ } }
