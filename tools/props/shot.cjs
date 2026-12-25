// node shot.cjs shots.json [filter]  -> renders each entry {out, ...} with view.html
const { chromium } = require('playwright'), http = require('http'), fs = require('fs'), path = require('path');
const root = path.resolve(__dirname, '../..'); const mime = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.glb': 'model/gltf-binary', '.wasm': 'application/wasm' };
(async () => {
  const srv = http.createServer((q, r) => { const f = path.join(root, decodeURIComponent(q.url.split('?')[0])); fs.readFile(f, (e, b) => { r.writeHead(e ? 404 : 200, { 'content-type': mime[path.extname(f)] || 'application/octet-stream' }); r.end(b); }); }).listen(0);
  await new Promise(r => srv.on('listening', r)); const port = srv.address().port;
  const shots = JSON.parse(fs.readFileSync(process.argv[2])); let b, p; const open = async () => { if (b) await b.close().catch(() => {}); b = await chromium.launch({ args: ['--disable-dev-shm-usage'] }); p = await b.newPage({ viewport: { width: 1280, height: 720 } });
  p.on('console', m => { const t = m.text(); if (!/GPU stall|GL Driver/.test(t)) console.log('[page]', t); }); p.on('pageerror', e => console.log('[err]', e.message));
  await p.goto(`http://127.0.0.1:${port}/tools/props/view.html`); await p.waitForFunction('window.ready', null, { timeout: 90000 }); }; await open();
  for (const s of shots) { if (process.argv[3] && !new RegExp(process.argv[3]).test(s.out)) continue; const t = Date.now(); s.models = s.models.map(m => typeof m === 'string' ? { url: m } : m).map(m => ({ ...m, url: m.url.startsWith('/') ? m.url : '/public/assets/props/' + m.url }));
    let i; for (let k = 0; k < 4; k++) { try { i = await p.evaluate(s => shot(s), s); const d = await p.evaluate(() => document.querySelector('canvas').toDataURL('image/png')); fs.writeFileSync(s.out, Buffer.from(d.split(',')[1], 'base64')); break; } catch (e) { console.log('retry', e.message.split('\n')[0]); await open(); } } console.log(path.basename(s.out), (Date.now() - t) + 'ms', JSON.stringify(i)); }
  await b.close(); srv.close();
})().catch(e => { console.error(e); process.exit(1); });
