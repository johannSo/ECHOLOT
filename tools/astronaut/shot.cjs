// usage: node shot.cjs <glb url> <out dir> <json file: [{name, clip, t, ...shot opts}]>
const { chromium } = require('playwright'); const http = require('http'), fs = require('fs'), path = require('path');
const ROOT = path.resolve(__dirname, '../..'), SC = process.env.ASTRO_SCRATCH || '/tmp/echolot_astronaut';
const mt = { '.html': 'text/html', '.js': 'text/javascript', '.glb': 'model/gltf-binary', '.wasm': 'application/wasm' };
(async () => {
  const srv = http.createServer((q, r) => { let u = decodeURIComponent(q.url.split('?')[0]); const f = u.startsWith('/scratch/') ? SC + u.slice(8) : ROOT + u; fs.readFile(f, (e, d) => { if (e) { r.writeHead(404); r.end(); } else { r.writeHead(200, { 'content-type': mt[path.extname(f)] || 'application/octet-stream' }); r.end(d); } }); }).listen(0);
  const port = srv.address().port, b = await chromium.launch({ args: ["--disable-dev-shm-usage"] }), p = await b.newPage({ viewport: { width: 1200, height: 1000 } }); p.setDefaultTimeout(600000);
  p.on('console', m => { if (/error|warn/i.test(m.type())) console.log(m.type(), m.text().slice(0, 600)); }); p.on('pageerror', e => console.log('PAGEERR', e.message));
  await p.goto(`http://localhost:${port}/tools/astronaut/viewer/index.html`); await p.waitForFunction('window.ready', { timeout: 120000 });
  console.log(JSON.stringify(await p.evaluate(u => load(u), process.argv[2]))); if (process.argv[5]) await p.evaluate(u => attach(u), process.argv[5]); const L = JSON.parse(fs.readFileSync(process.argv[4]));
  for (const s of L) { const i = await p.evaluate(s => { pose(s.clip, s.t || 0); return shot(s); }, s); const d = await p.evaluate(() => document.getElementById('c').toDataURL('image/png')); fs.writeFileSync(`${process.argv[3]}/${s.name}.png`, Buffer.from(d.split(',')[1], 'base64')); if (s === L[0]) console.log(JSON.stringify(i)); }
  await b.close(); srv.close();
})().catch(e => { console.log(String(e)); process.exit(1); });
