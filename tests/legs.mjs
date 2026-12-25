// Wegstrecken aus einem Durchlauf auswerten: node tests/legs.mjs <playlog.json> [Sekunden, ab denen eine Strecke zu lang ist]
// Zeigt je Ziel Entfernung, Dauer, Zeit ohne Ereignis (Funkspruch, Szene, Landung …) und ob eine Marke am Ziel stand.
import fs from 'node:fs';
const L = JSON.parse(fs.readFileSync(process.argv[2], 'utf8')), max = +(process.argv[3] ?? 45), EV = new Set(['say', 'cue', 'touchdown', 'cruiseStart', 'cruiseEnd', 'eva:exit', 'eva:enter', 'scanned', 'interact', 'stage', 'goal']); let bad = 0;
const go = L.map((e, i) => [e, i]).filter(([e]) => e.k === 'goal');
for (let n = 0; n < go.length; n++) {
  const [g, i] = go[n], j = go[n + 1]?.[1] ?? L.length - 1, end = L[j].t, kind = String(g.a).split('/')[2]; let last = g.t, quiet = 0, mk = ''; for (let k = i + 1; k <= j; k++) { if (L[k].k === 'marke') mk = L[k].a; if (EV.has(L[k].k) || k === j) { quiet = Math.max(quiet, L[k].t - last); last = L[k].t; } }
  if (['wait', 'travel', 'still', 'choice', 'exit', 'aim', 'quiet', 'receiver'].includes(kind)) continue; const flag = (quiet > max ? 'ZU LANG ' : '') + (mk === 'NEIN' ? 'OHNE MARKE' : ''); if (flag) bad++; console.log(String(g.a).padEnd(34), String(g.b ?? '').padStart(9) + ' m', (end - g.t).toFixed(0).padStart(5) + ' s', 'still ' + quiet.toFixed(0).padStart(3) + ' s', (mk || '-').padEnd(9), flag);
}
console.log(bad ? `${bad} auffällig` : 'alles im Rahmen');
