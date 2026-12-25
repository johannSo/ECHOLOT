// Führt credits/*.md zu CREDITS.md zusammen: node tools/credits.mjs
import fs from 'node:fs';
const order = ['geo_rocky', 'geo_sky', 'gas', 'ship', 'ship_cockpit', 'astronaut', 'creatures', 'props', 'audio', 'voice', 'ui'], have = fs.readdirSync('credits').filter((f) => f.endsWith('.md')).map((f) => f.slice(0, -3));
const files = [...order.filter((x) => have.includes(x)), ...have.filter((x) => !order.includes(x)).sort()];
let out = `# Quellen und Lizenzen

Alles, was ECHOLOT ausliefert, mit Herkunft und Lizenz. Eigene Modelle, Texturen, Musik und Geräusche sind mit den Skripten in \`tools/\` erzeugt.
Die Sprachausgabe ist KI-erzeugt; keine reale Person wurde geklont. Marken, Logos und Abzeichen echter Organisationen kommen nicht vor.
Die Nennung von NASA, ESA, USGS und anderen bedeutet keine Unterstützung durch diese Einrichtungen.

Software im Spiel: three.js (MIT), three-mesh-bvh (MIT), Basis-Universal-Transcoder (Apache-2.0), meshoptimizer-Decoder (MIT). Schriften: Barlow, Barlow Condensed, B612 Mono (SIL OFL 1.1).
`;
for (const f of files) out += '\n---\n\n' + fs.readFileSync(`credits/${f}.md`, 'utf8').trim().replace(/^(#+) /gm, (m, h) => (h.length < 6 ? h + '# ' : m)) + '\n';
fs.writeFileSync('CREDITS.md', out); console.log(files.join(', '), out.length);
