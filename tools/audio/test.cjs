/* node tools/audio/test.cjs [-v]   (own static server, no dev server needed; --serve keeps it open for listening) – decodes every file in Chromium, checks loop seams after decoding, exercises the engine API */
const http = require('http'), fs = require('fs'), path = require('path'), { stripTypeScriptTypes } = require('module');
const ROOT = path.resolve(__dirname, '../..'), MIME = { '.html': 'text/html', '.webm': 'audio/webm' };
const server = http.createServer((q, r) => {
  const u = decodeURIComponent(new URL(q.url, 'http://x').pathname), f = [path.join(ROOT, u), path.join(ROOT, 'public', u), path.join(ROOT, u + '.ts')].find((x) => x.startsWith(ROOT + path.sep) && fs.existsSync(x) && fs.statSync(x).isFile());
  if (!f) { r.writeHead(404); return r.end(); }
  const e = path.extname(f), js = (t) => { r.writeHead(200, { 'content-type': 'text/javascript' }); r.end(t); };
  if (e === '.ts') return js(stripTypeScriptTypes(fs.readFileSync(f, 'utf8'), { mode: 'transform' }));
  if (e === '.json') return js('export default ' + fs.readFileSync(f, 'utf8'));
  r.writeHead(200, { 'content-type': MIME[e] || 'application/octet-stream' }); fs.createReadStream(f).pipe(r);
});
(async () => {
  await new Promise((r) => server.listen(process.argv.includes('--serve') ? 5198 : 0, '127.0.0.1', r)); const url = `http://127.0.0.1:${server.address().port}`;
  if (process.argv.includes('--serve')) { console.log(url + '/tools/audio/test.html'); return; }
  const { chromium } = require('playwright'), b = await chromium.launch({ args: ['--autoplay-policy=no-user-gesture-required'] }), p = await b.newPage(); const errs = [];
  p.on('console', (m) => { if (['error', 'warning'].includes(m.type())) errs.push(m.text()); }); p.on('pageerror', (e) => errs.push('PAGEERROR ' + e.message));
  await p.goto(url + '/tools/audio/test.html', { waitUntil: 'load', timeout: 90000 }); await p.waitForFunction('window.ready', null, { timeout: 60000 });
  const files = await p.evaluate(() => [...Object.entries(M.music).flatMap(([k, d]) => Object.entries(d.stems).map(([s, c]) => ['music', k + ':' + s, c])), ...Object.entries(M.sfx).map(([k, c]) => ['sfx', k, c]), ...Object.entries(M.layers).map(([k, c]) => ['music', 'layer:' + k, c])]);
  await p.evaluate(() => A.unlock()); let bad = 0; const rows = [];
  for (const [dir, id, c] of files) {
    const r = await p.evaluate(async ([dir, c]) => {
      const res = await fetch(`/assets/audio/${dir}/${c.file}`); const ab = await res.arrayBuffer(), kb = ab.byteLength / 1024; const b = await A.load(`/assets/audio/${dir}/${c.file}`, c); A.cache.clear(); if (!b) return { err: 'decode', kb };
      const x = b.getChannelData(0); let peak = 0, sum = 0; for (let i = 0; i < x.length; i++) { const a = Math.abs(x[i]); if (a > peak) peak = a; sum += a * a; }
      let seam = null; if (c.loop) { const s = Math.round(c.start * 48000), e = Math.round(c.end * 48000); let d = 0, q = 0; for (let i = -1200; i < 1200; i++) { const u = x[s + i], v = x[e + i]; d += (u - v) ** 2; q += u * u + v * v; } seam = 10 * Math.log10(d / (q / 2 + 1e-12) + 1e-9); const st = Math.abs(x[e - 1] - x[s]), nb = Math.max(...Array.from({ length: 400 }, (_, i) => Math.abs(x[s + i + 1] - x[s + i]))); return { kb, dur: b.duration, ch: b.numberOfChannels, peak, rms: Math.sqrt(sum / x.length), seam, step: st < 0.0015 ? 0 : st / (nb + 1e-9) }; }
      return { kb, dur: b.duration, ch: b.numberOfChannels, peak, rms: Math.sqrt(sum / x.length) };
    }, [dir, c]);
    const want = c.loop ? c.end + 0.45 : c.dur - 0.03, ok = !r.err && r.dur >= want && r.peak > 0.005 && r.peak <= 1.0 && (r.step === undefined || r.step < 1.6); if (!ok) bad++; rows.push([ok ? 'ok ' : 'BAD', id, JSON.stringify(r, (k, v) => typeof v === 'number' ? +v.toFixed(3) : v)]);
  }
  for (const r of rows) if (process.argv.includes('-v') || r[0] === 'BAD') console.log(...r);
  console.log(`${files.length} files, ${bad} bad`);
  const api = await p.evaluate(async () => {
    const o = {}; setInterval(() => A.tick(), 30); const wait = (s) => new Promise((r) => setTimeout(r, s * 1000)); await A.unlock(); const c = A.ctx; const an = c.createAnalyser(); an.fftSize = 32768; A.master.connect(an); const buf = new Float32Array(32768); const lvl = async (t = 0.8) => { await wait(t); an.getFloatTimeDomainData(buf); return +(10 * Math.log10(buf.reduce((a, v) => a + v * v, 0) / buf.length + 1e-12)).toFixed(1); };
    A.setMedium('cabin', 0.1); await A.preload('ship'); await A.preload('stinger'); const h = A.loop('engine_main_loop'); h.set({ gain: 1 }); o.engine_cabin = await lvl(1.5); A.setMedium('suit_vacuum', 0.1); o.engine_vacuum = await lvl(1.5); h.stop(0.1);
    const w = A.loop('wind_mars_loop'); w.set({ gain: 1 }); o.wind_vacuum = await lvl(1.5); A.setMedium('suit_air', 0.1); o.wind_air = await lvl(1.5); w.stop(0.1); await wait(0.6); o.silence = await lvl(1);
    A.setMusic('cruise', { fade: 0.5, stems: { tension: 0 } }); await wait(6); o.cruise = await lvl(); A.setStem('tension', 1, 0.3); o.cruise_tension = await lvl(2); o.stems = [...A.track.stems.keys()]; A.setMusic('moon', { fade: 0.5 }); await wait(6); o.moon = await lvl(); o.track = A.track.id;
    const t0 = performance.now(); const pr = A.playOneShotMusic('objective'); await wait(1); o.duck = +A.shotDuck.gain.value.toFixed(2); await pr; o.objective_s = +((performance.now() - t0) / 1000).toFixed(1);
    for (const id of Object.keys(M.variants)) A.play(id, { gain: 0.1, pan: 0.3 }); A.play('gibt_es_nicht'); A.setMusic('gibt_es_auch_nicht'); o.voiceMissing = await A.voice('gibt_es_nicht'); o.pulse = A.pulse(); A.loop('signal_3_loop').set({ gain: 0.5, rate: 1, lowpass: 900 }); await wait(0.5); A.stopAllLoops(0.1); A.setMusic(null, { fade: 0.2 }); A.setVolumes({ master: 0.5 }); A.suspend(); await wait(0.2); A.resume(); A.dispose(); return o;
  });
  console.log(JSON.stringify(api, null, 1)); console.log('console:', errs.length ? errs.join('\n') : 'clean'); await b.close(); process.exit(bad ? 1 : 0);
})();
