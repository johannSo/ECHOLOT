import type { Scale } from './types';
/** Zahlen nach Kopfzahl (docs/CREW.md 3.3): 1 bis 4 Aktive. Darf sofort sinken, steigt erst mit dem nächsten Kampf (das regelt, wer sie benutzt) */
export function scale(n: number): Scale { const i = Math.max(0, Math.min(3, Math.round(n) - 1)), p = (...a: number[]) => a[i]; return { moon: p(2, 3, 3, 4), mars: p(3, 4, 5, 5), free: p(3, 4, 5, 5), ice: p(11, 14, 18, 22), storm: p(40, 34, 28, 28), ropes: p(0, 2, 3, 3), beams: [1, 1.6, 2.1, 2.5] }; }
