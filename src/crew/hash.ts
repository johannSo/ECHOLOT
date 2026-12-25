/** Kennzeichen eines Wiederkehr-Schlüssels (docs/CREW.md 7.4): die ersten 70 Bit von SHA-256, 12 Zeichen. Eigene Rechnung, weil crypto.subtle auf einer http-Adresse im eigenen Netz fehlt */
const ABC = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz0123456789', PRIME = (() => { const p: number[] = []; for (let n = 2; p.length < 64; n++) if (p.every((q) => n % q)) p.push(n); return p; })(), frac = (x: number) => ((x - Math.floor(x)) * 4294967296) | 0, K = PRIME.map((p) => frac(Math.cbrt(p))), H0 = PRIME.slice(0, 8).map((p) => frac(Math.sqrt(p)));
/** SHA-256 eines Textes bis 55 Byte (ein Block, nur ASCII), acht Zahlen */
export function sha(t: string): number[] {
  if (t.length > 55) throw new Error('zu lang'); const w = new Int32Array(64), r = (x: number, n: number) => (x >>> n) | (x << (32 - n)); for (let i = 0; i <= t.length; i++) w[i >> 2] |= (i < t.length ? t.charCodeAt(i) & 255 : 0x80) << (24 - 8 * (i & 3)); w[15] = t.length * 8;
  for (let i = 16; i < 64; i++) { const a = w[i - 15], b = w[i - 2]; w[i] = w[i - 16] + (r(a, 7) ^ r(a, 18) ^ (a >>> 3)) + w[i - 7] + (r(b, 17) ^ r(b, 19) ^ (b >>> 10)); } let [a, b, c, d, e, f, g, h] = H0;
  for (let i = 0; i < 64; i++) { const x = (h + (r(e, 6) ^ r(e, 11) ^ r(e, 25)) + ((e & f) ^ (~e & g)) + K[i] + w[i]) | 0, y = ((r(a, 2) ^ r(a, 13) ^ r(a, 22)) + ((a & b) ^ (a & c) ^ (b & c))) | 0; h = g; g = f; f = e; e = (d + x) | 0; d = c; c = b; b = a; a = (x + y) | 0; } return [a, b, c, d, e, f, g, h].map((x, i) => (x + H0[i]) >>> 0);
}
/** 12 Zeichen aus zufälligen oder gehashten Bytes */ export const word = (b: ArrayLike<number>) => Array.from({ length: 12 }, (_, i) => ABC[b[i] % ABC.length]).join('');
let last = '', was = ''; /** Kennzeichen zu einem Schlüssel */ export function markOf(key: string): string { if (key === last) return was; const h = sha('echolot|' + key); last = key; return (was = word(Array.from({ length: 12 }, (_, i) => (h[i >> 1] >>> (i & 1 ? 0 : 16)) & 0xffff))); }
