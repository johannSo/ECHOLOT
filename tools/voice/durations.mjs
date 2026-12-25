// Dauer jeder Zeile in Sekunden für src/story/durations.json: {id: [deutsch, englisch]}. Aufruf nach neuen Aufnahmen: node tools/voice/durations.mjs
// Gemessen wird jede Aufnahme selbst (letztes Paket im WebM, sonst ffprobe); ohne Aufnahme geschätzt wie im Funk (Zeichen / 14 + 1,1), englisch zuerst über enVoice. Weicht index.json um mehr als 0,1 s ab, steht es in der Ausgabe
import fs from 'node:fs'; import path from 'node:path'; import { execFileSync } from 'node:child_process';
const root = path.resolve(import.meta.dirname, '../..'), J = (p) => JSON.parse(fs.readFileSync(path.join(root, p), 'utf8')), r = (x) => Math.round(x * 100) / 100, est = (t) => t.length / 14 + 1.1;
/** Zahl veränderlicher Länge (EBML); keep = Kennung mit Längenbit. Liefert [Wert, Byte], −1 = Länge unbekannt */
function vint(b, i, keep) { let n = 1, m = 0x80; while (n < 9 && !(b[i] & m)) { m >>= 1; n++; } if (n > 8) return null; let v = keep ? b[i] : b[i] & (m - 1), full = !keep && v === m - 1; for (let k = 1; k < n; k++) { v = v * 256 + b[i + k]; full &&= b[i + k] === 255; } return [full ? -1 : v, n]; }
const uint = (b, i, n) => { let v = 0; for (let k = 0; k < n; k++) v = v * 256 + b[i + k]; return v; };
/** Dauer aus dem Kopf (Info/Duration) oder aus der Zeit des letzten Blocks plus 20 ms Opus */
function webm(f) {
  const b = fs.readFileSync(f); let scale = 1e6, dur = 0, last = -1, cl = 0;
  const walk = (i, end) => { while (i < end) { const id = vint(b, i, true); if (!id) return; const len = vint(b, i + id[1], false); if (!len) return; const at = i + id[1] + len[1], n = len[0] < 0 ? end - at : len[0], stop = Math.min(end, at + n); switch (id[0]) { case 0x18538067: case 0x1549a966: case 0x1f43b675: case 0xa0: walk(at, stop); break; case 0x2ad7b1: scale = uint(b, at, n); break; case 0x4489: dur = n === 4 ? b.readFloatBE(at) : b.readDoubleBE(at); break; case 0xe7: cl = uint(b, at, n); break; case 0xa3: case 0xa1: { const t = vint(b, at, false); last = Math.max(last, cl + b.readInt16BE(at + t[1])); break; } } i = stop; } };
  walk(0, b.length); return (dur > 0 ? dur * scale : last < 0 ? 0 : last * scale + 2e7) / 1e9;
}
const probe = (f) => { try { return +execFileSync('ffprobe', ['-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', f], { encoding: 'utf8' }) || 0; } catch { return 0; } };
const odd = [], dir = (d) => { const ix = J(`${d}/index.json`), out = {}; for (const id in ix) { const f = path.join(root, d, ix[id].file ?? `${id}.webm`); if (!fs.existsSync(f)) continue; let t = 0; try { t = webm(f); } catch { /* fremdes Format */ } if (!(t > 0.2)) t = probe(f); if (!(t > 0.2)) continue; out[id] = t; if (Math.abs(t - ix[id].duration) > 0.1) odd.push(`${d}/${id}: gemessen ${r(t)}, Verzeichnis ${ix[id].duration}`); } return out; };
const de = dir('public/assets/voice'), en = dir('public/assets/voice-en'), miss = { de: [], en: [] };
const rows = J('src/story/lines.json').map((l) => { const d = de[l.id], e = en[l.id] ?? en[l.enVoice]; if (!d) miss.de.push(l.id); if (!e) miss.en.push(l.id); return ` ${JSON.stringify(l.id)}: [${r(d ?? est(l.text))}, ${r(e ?? est(l.en))}]`; });
fs.writeFileSync(path.join(root, 'src/story/durations.json'), `{\n${rows.join(',\n')}\n}\n`); for (const o of odd) console.log(o); console.log(`${rows.length} Zeilen, gemessen: deutsch ${rows.length - miss.de.length}, englisch ${rows.length - miss.en.length}; geschätzt: deutsch ${miss.de.length}, englisch ${miss.en.length}`);
