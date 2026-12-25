// node capture.mjs <scene> <outdir> '<json array of shots {name,...}>' [WxH] ; shots may carry `js` (evaluated before) and `follow`
import { createRequire } from 'node:module'; import { writeFileSync } from 'node:fs';
const require = createRequire('/opt/node-tools/'); const { chromium } = require('playwright');
const [,, scene, out, json, size = '960x540'] = process.argv; const [w, h] = size.split('x').map(Number);
const b = await chromium.launch({ args: ['--renderer-process-limit=1', '--disable-dev-shm-usage'] }); const p = await b.newPage({ viewport: { width: w, height: h } });
p.on('console', (m) => { if (['error', 'warning'].includes(m.type()) && !/GPU stall|swiftshader|software WebGL/i.test(m.text())) console.log('[' + m.type() + ']', m.text().slice(0, 1800)); });
p.on('pageerror', (e) => console.log('[pageerror]', e.message));
await p.goto(`http://127.0.0.1:5371/tools/creatures/viewer.html?auto&c=${scene}`); console.log('load ms', Math.round(await p.evaluate(() => window.ready)));
for (const s of JSON.parse(json)) {
  if (s.js) { const r = await p.evaluate((c) => window.eval_(c), s.js); if (r && typeof r === 'object') Object.assign(s, r); }
  const t0 = Date.now(); const info = await p.evaluate((x) => window.shot(x), s);
  const url = await p.evaluate(() => document.getElementById('c').toDataURL('image/png')); writeFileSync(`${out}/${s.name}.png`, Buffer.from(url.split(',')[1], 'base64')); console.log(s.name, JSON.stringify(info), Date.now() - t0, 'ms');
}
await b.close();
