// Records reference data for the sound (plan tasks E2 and E3) from the real WebAudio. Needs a browser, but no graphics card.
//
//   node godot/tools/audioweb.mjs [nodes] [engine] [loudness]      without a name: all three
//   --twice                                                        records nodes and engine two times and compares
//
//   nodes      goldens/webaudio.json.gz       filters, ramps, panner, sources, limiter and rooms one by one
//   engine     goldens/audioengine.json.gz    a scene of 11 s with src/audio/AudioEngine.ts and calculated sounds
//   loudness   goldens/loudness.json          the scenes of tests/audio_check.ts (whole sound direction, real recordings):
//                                             loudness, peaks and pieces of music. Math.random is seeded.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';
import { createServer } from 'vite';
import { playwright, ROOT } from './webscene.mjs';

const args = process.argv.slice(2);
const names = args.filter((a) => !a.startsWith('--'));
const wanted = (name) => !names.length || names.includes(name);
const GOLDENS = path.join(ROOT, 'godot/goldens');

const cache = fs.mkdtempSync(path.join(os.tmpdir(), 'echolot-vite-'));
const server = await createServer({
  root: ROOT, logLevel: 'error', cacheDir: cache, server: { port: 0, host: '127.0.0.1', hmr: false, watch: null },
  optimizeDeps: { entries: ['godot/tools/audioweb/index.html', 'tests/audio_check.html'] },
});
await server.listen();
const url = `http://127.0.0.1:${server.httpServer.address().port}`;
const browser = await playwright().chromium.launch({ args: ['--autoplay-policy=no-user-gesture-required'] });
let failed = false;

async function open(at, before) {
  const page = await browser.newPage({ locale: 'de-DE' });
  page.on('pageerror', (e) => {
    failed = true;
    console.error('page: ' + e.message);
  });
  if (before) await page.addInitScript(before);
  await page.goto(url + at, { timeout: 90000 });
  await page.waitForFunction('window.ready', null, { timeout: 60000 });
  return page;
}

async function record(name, file) {
  const once = async () => {
    const page = await open('/godot/tools/audioweb/index.html');
    const text = JSON.stringify(await page.evaluate(`window.${name}()`)) + '\n';
    await page.close();
    return text;
  };
  const text = await once();
  if (args.includes('--twice')) console.log(`${name}: ${(await once()) === text ? 'identical' : 'DIFFERENT'} the second time`);
  const bytes = zlib.gzipSync(text, { level: 9 });
  fs.writeFileSync(path.join(GOLDENS, file), bytes);
  console.log(`${file} ${(bytes.length / 1024).toFixed(0)} kB`);
}

/** The scenes for one player */
async function loudness() {
  // Two generators in a row, so that the first values of neighbouring seeds have nothing in common
  const seeded = `{ let s = 12345; Math.random = () => { s = (s + 0x6d2b79f5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }`;
  const first = await open('/tests/audio_check.html', seeded);
  const scenes = (await first.evaluate('scenes')).filter((s) => !s.startsWith('mannschaft_'));
  await first.close();
  const out = {};
  const worker = async () => {
    while (scenes.length) {
      const name = scenes.shift();
      const page = await open('/tests/audio_check.html', seeded);
      const r = await page.evaluate((n) => window.run(n), name);
      await page.close();
      out[name] = { realVoice: r.realVoice, lufs: r.lufs, maxMomentary: r.maxMomentary, truePeak: r.truePeak, clipped: r.clipped, bands: r.bands, silent: r.silent, voiceOverRest: r.voiceOverRest, track: r.track, beatErrMs: r.beatErrMs, clicks: r.clicks, problems: r.problems, seg: r.seg };
      console.log(`${name.padEnd(12)} LUFS ${r.lufs.join(' / ')}, peak ${r.truePeak} dBTP${r.problems.length ? ', ' + r.problems : ''}`);
    }
  };
  const order = [...scenes];
  await Promise.all([worker(), worker()]);
  const about = 'Results of tests/audio_check.ts, one player, German voices, Math.random = mulberry32(12345). lufs: gated loudness of the sum, music, sounds (with interface), voice; seg: the same from each event to the next (-120 = silence); truePeak in dBTP; bands: 31 Hz to 16 kHz in dB; silent: quieter than -62 LUFS for more than 1.5 s; voiceOverRest: distance of each line from everything else in dB, weighted by speech band; track: pieces of music';
  const rows = order.map((n) => ` ${JSON.stringify(n)}: ${JSON.stringify(out[n])}`);
  fs.writeFileSync(path.join(GOLDENS, 'loudness.json'), `{\n "about": ${JSON.stringify(about)},\n "scenes": {\n${rows.join(',\n')}\n }\n}\n`);
}

try {
  if (wanted('nodes')) await record('nodes', 'webaudio.json.gz');
  if (wanted('engine')) await record('engine', 'audioengine.json.gz');
  if (wanted('loudness')) await loudness();
} finally {
  await browser.close();
  await server.close();
  fs.rmSync(cache, { recursive: true, force: true });
}
process.exit(failed ? 1 : 0);
