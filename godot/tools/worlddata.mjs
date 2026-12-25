// Exports the pure data tables of the browser version (bodies, places, surface looks) to core/World/Data/*.json,
// which Echolot.Core embeds. Names are written in both languages. Run again after a change in src/world/{bodies,places,looks}.ts.
import { build } from 'vite';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const root = path.resolve(import.meta.dirname, '../..');
const outDir = path.join(root, 'godot/core/World/Data');
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'echolot-worlddata-'));
const entry = path.join(tmp, 'entry.ts');
const world = path.join(root, 'src/world');
fs.writeFileSync(entry, `export { BODIES } from '${world}/bodies'; export { PLACES } from '${world}/places'; export { LOOKS } from '${world}/looks';`);
await build({ configFile: false, root, publicDir: false, logLevel: 'error', build: { ssr: entry, outDir: tmp, emptyOutDir: false, minify: false } });

async function load(lang) {
  globalThis.localStorage = { getItem: (key) => (key === 'echolot.lang' ? lang : null) };
  const file = fs.readdirSync(tmp).find((name) => /^entry\.m?js$/.test(name));
  return import(pathToFileURL(path.join(tmp, file)).href + '?lang=' + lang);
}
const de = await load('de');
const en = await load('en');
const bilingual = (a, b) => a.map((item, i) => ({ ...item, name: { de: item.name, en: b[i].name } }));

fs.mkdirSync(outDir, { recursive: true });
const write = (name, data) => fs.writeFileSync(path.join(outDir, name), JSON.stringify(data, null, 1) + '\n');
write('bodies.json', bilingual(de.BODIES, en.BODIES));
write('places.json', bilingual(de.PLACES, en.PLACES));
write('looks.json', de.LOOKS);
fs.rmSync(tmp, { recursive: true });
console.log(`${de.BODIES.length} bodies, ${de.PLACES.length} places, ${Object.keys(de.LOOKS).length} looks`);
