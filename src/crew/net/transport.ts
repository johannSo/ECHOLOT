import type { Net } from '../types'; import { hosted } from './hosted'; import { lan } from './lan'; import { tab } from './tab'; import Ticker from './ticker.worker.ts?worker';
export type { Link, Net, OpenShip, PeerInfo } from '../types';
/** Ohne I, L, O, 0 und 1 */ export const ALPHABET = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789', CODE = /^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{5}$/;
/** getRandomValues geht auch auf Seiten ohne https */ export function newCode(): string { let s = ''; const b = new Uint8Array(1); while (s.length < 5) { crypto.getRandomValues(b); if (b[0] < 248) s += ALPHABET[b[0] % 31]; } return s; }
export const roomOf = (code: string) => 'crew-' + code.toLowerCase();
/** Bester vorhandener Weg zu anderen: Seite auf claude.ai, eigenes Netz, Tabs. null = keiner. Einmal nach dem Start (main.ts), das Menü wartet nie darauf; jeder weitere Aufruf liefert dasselbe Ergebnis */
export function openNet(): Promise<Net | null> { return (net ??= find()); } let net: Promise<Net | null> | undefined;
async function find(): Promise<Net | null> { for (const f of [hosted, lan, tab]) try { const n = await f(); if (n) return n; } catch (e) { console.warn('Verbindung', e); } return null; }

const SLOW = 6000;
/** Verborgener Tab: Der Browser zeichnet dort nicht mehr, also läuft in einer Mannschaft die Simulation ohne Bild aus dem Takt des Workers weiter (3.7). Einmal je Seite einrichten, wirkt nur solange g.crew steht. `slow` = sechs Sekunden lang keine fünf Schritte je Sekunde: Ein Host gibt dann ab (7.4), einmal je Verbergen. Kürzer nicht: Eine Ankunft lädt Gelände, auch dabei stockt es, und danach geht es weiter. Gibt die Abmeldung zurück */
export function keepRunning(g: { crew: unknown; headless: boolean; tick(t: number, forced?: number): void }, slow: () => void, make: () => Pick<Worker, 'postMessage' | 'terminate' | 'onmessage'> = () => new Ticker()): () => void {
  let w: ReturnType<typeof make> | null = null, on = false, was = false, last = 0, begin = 0, told = false, times: number[] = [];
  const step = () => {
    if (!on) return; const t = performance.now(), dt = (t - last) / 1000; if (dt > 0.01) { last = t; times.push(t); try { g.tick(t, Math.min(0.1, dt)); } catch (e) { console.error(e); } while (times.length && t - times[0] > SLOW) times.shift(); if (!told && t - begin > SLOW && times.length < SLOW / 200) { told = true; slow(); } } w?.postMessage(0);
  }, check = () => {
    const want = document.hidden && !!g.crew; if (want === on) return; on = want;
    if (on) { was = g.headless; g.headless = true; last = begin = performance.now(); told = false; times = []; if (!w) try { w = make(); w.onmessage = step; } catch (e) { console.warn('Takt', e); on = false; g.headless = was; return; } w.postMessage(true); } else { g.headless = was; w?.postMessage(false); }
  };
  document.addEventListener('visibilitychange', check); check(); return () => { document.removeEventListener('visibilitychange', check); if (on) { on = false; g.headless = was; } w?.terminate(); w = null; };
}
