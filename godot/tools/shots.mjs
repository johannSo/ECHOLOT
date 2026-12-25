// Takes the reference views of the browser version (plan task A3) and writes down how to build each of them again.
//
//   SIZE=1400x900 godot/tools/gpu-lock.sh godot/tools/offscreen.sh node godot/tools/shots.mjs [view …] [--twice] [--jobs 3] [--cpus 9-11] [--png folder] [--out folder]
//
// Without names it takes all views. With names it replaces only those in views.json.
//   --twice  takes every view a second time in a fresh page and records the difference
//   --cpus   processors to use; three by default, because other agents work on the same machine
//   --png    also keeps lossless pictures there (default /tmp/echolot-shots)
//   --out    writes to this folder instead of godot/goldens (for trying things out)
//
// Every view gets a page of its own, so no view depends on another. Loading happens while game time stands still. Then the clock and
// the random numbers are set to fixed values, a fixed number of frames is drawn (exposure, shadows and clouds settle), and the last one is kept.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import { createRequire } from 'node:module';
import { ensureServer, launch, openGame, ROOT } from './webscene.mjs';
import { VIEWS } from './views.mjs';

const sharp = createRequire(ROOT + '/package.json')('sharp');
const args = process.argv.slice(2);
const option = (name, fallback) => { const i = args.indexOf('--' + name); return i < 0 ? fallback : args.splice(i, 2)[1]; };
const flag = (name) => { const i = args.indexOf('--' + name); return i >= 0 && !!args.splice(i, 1); };
const jobs = +option('jobs', 3), cpus = option('cpus', '9-11'), pngDir = option('png', '/tmp/echolot-shots'), out = option('out', ROOT + '/godot/goldens'), twice = flag('twice');
const names = args.length ? args : Object.keys(VIEWS);
for (const n of names) if (!VIEWS[n]) throw new Error('Unknown view: ' + n);
fs.mkdirSync(pngDir, { recursive: true });
fs.mkdirSync(out + '/shots', { recursive: true });

const FRAMES = 120, DT = 1 / 30;

/** Runs in the page */
async function shoot({ scene, frames, dt, ship }) {
  const { g } = E, marks = [performance.now()], mark = () => marks.push(performance.now());
  const act = await new Function('E', 'g', `return (async () => { ${scene} })()`)(E, g);
  E.clock();
  if (!ship) { g.view.focusOn = false; g.get('ui').hud(false); }
  mark();
  if (act) { await act(); await E.settle(); }
  mark();
  g.pipeline.resetExposure = true;
  await E.run(4, dt);
  g.pipeline.resetExposure = true;
  const beat = Math.round(2.4 / dt), seen = []; // creatures pulse once per heartbeat, and the exposure follows them
  await E.run(frames - beat - 5, dt);
  for (let i = 0; i < beat; i += 6) {
    await E.run(6, dt);
    seen.push(E.exposure().value);
  }
  const picture = E.grab(dt), state = E.state();
  mark();
  return { ...picture, times: marks.slice(1).map((t, i) => (t - marks[i]) / 1000), state: { ...state, exposure: { ...state.exposure, lastBeat: [Math.min(...seen), Math.max(...seen)] } } };
}

const linear = new Float64Array(256).map((_, i) => { const x = i / 255; return x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4; });
async function measure(png) {
  const { data, info } = await sharp(png).removeAlpha().raw().toBuffer({ resolveWithObject: true });
  const n = info.width * info.height, lin = [0, 0, 0], enc = [0, 0, 0];
  for (let i = 0; i < data.length; i += 3) for (let c = 0; c < 3; c++) { lin[c] += linear[data[i + c]]; enc[c] += data[i + c] / 255; }
  const mean = (a) => a.map((x) => x / n), lum = ([r, g, b]) => 0.2126 * r + 0.7152 * g + 0.0722 * b;
  return { data, size: [info.width, info.height], luminance: { linear: lum(mean(lin)), srgb: lum(mean(enc)), linearRgb: mean(lin) } };
}
function difference(a, b) {
  let sum = 0, big = 0;
  for (let i = 0; i < a.data.length; i++) { const d = Math.abs(a.data[i] - b.data[i]); sum += d; if (d > 8) big++; }
  return { meanLevels: sum / a.data.length, changedPercent: (100 * big) / a.data.length, luminanceRatio: b.luminance.linear / a.luminance.linear };
}
const round = (x) => JSON.parse(JSON.stringify(x, (_, v) => (typeof v === 'number' && !Number.isInteger(v) ? +v.toPrecision(17) : v)));

execFileSync('taskset', ['-cp', cpus, String(process.pid)], { stdio: 'ignore' }); // the browser inherits this
const stopServer = await ensureServer(), browser = await launch(), started = Date.now();
const results = {}, failed = [], problems = new Set();
let gpu = '';
async function take(name) {
  const view = VIEWS[name], t = Date.now();
  const game = await openGame(browser, { threads: 3 });
  gpu = game.gpu;
  if (/^(?!.*GTX 1080)/.test(gpu)) problems.add('not the usual graphics card: ' + gpu);
  try {
    const limit = new Promise((_, no) => setTimeout(() => no(new Error('Time limit')), 240000).unref());
    const r = await Promise.race([game.page.evaluate(shoot, { scene: view.scene, ship: !!view.ship, frames: view.frames ?? FRAMES, dt: DT }), limit]);
    for (const e of game.errors) problems.add(name + ': ' + e);
    return { png: Buffer.from(r.png, 'base64'), cost: r.cost, state: r.state, times: r.times, seconds: (Date.now() - t) / 1000 };
  } finally { await game.close().catch(() => {}); }
}
const queue = names.flatMap((n) => (twice ? [[n, 0], [n, 1]] : [[n, 0]]));
async function worker() {
  for (let job; (job = queue.shift());) {
    const [name, k] = job;
    try {
      const r = await take(name), m = await measure(r.png);
      (results[name] ??= [])[k] = { ...r, ...m };
      if (k) fs.writeFileSync(`${pngDir}/${name}.second.png`, r.png);
      else {
        fs.writeFileSync(`${pngDir}/${name}.png`, r.png);
        await sharp(r.png).webp({ quality: 92, effort: 5 }).toFile(`${out}/shots/${name}.webp`);
      }
      console.log(`${name}${k ? ' (again)' : ''}: ${r.seconds.toFixed(1)} s (load, act, draw: ${r.times.map((x) => x.toFixed(1)).join(', ')}), luminance ${m.luminance.linear.toFixed(4)}, exposure ${r.state.exposure.value.toPrecision(4)} (± ${(50 * (r.state.exposure.lastBeat[1] / r.state.exposure.lastBeat[0] - 1)).toFixed(2)} % in the last beat), ${(r.cost.triangles / 1e6).toFixed(2)} M triangles`);
    } catch (e) { failed.push(name); console.log(`${name}: FAILED ${e.message.slice(0, 600)}`); }
  }
}
await Promise.all(Array.from({ length: Math.min(jobs, queue.length) }, worker));
await browser.close();
stopServer();

const file = out + '/views.json', old = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, 'utf8')).views : {};
const views = {};
for (const name of Object.keys(VIEWS)) {
  const [a, b] = results[name] ?? [];
  if (!a) { if (old[name]) views[name] = old[name]; continue; }
  views[name] = round({ picture: `shots/${name}.webp`, size: a.size, luminance: a.luminance, ...a.state, cost: a.cost });
  if (b) {
    views[name].repeat = round(difference(a, b));
    const d = views[name].repeat;
    console.log(`${name.padEnd(20)} second run: ${d.meanLevels.toFixed(3)} levels of 255 on average, ${d.changedPercent.toFixed(2)} % of values off by more than 8, luminance × ${d.luminanceRatio.toFixed(4)}`);
  } else if (old[name]?.repeat) views[name].repeat = old[name].repeat;
}
const about = {
  source: 'godot/tools/shots.mjs, scenes in godot/tools/views.mjs', gpu, framesPerView: FRAMES, moreFrames: Object.fromEntries(Object.entries(VIEWS).filter(([, v]) => v.frames).map(([n, v]) => [n, v.frames])), dt: DT,
  units: 'Positions in metres from the centre of the reference body, in its body-fixed axes (docs/ENGINE.md). Lamps and uniforms are relative to the camera. Quaternions are x, y, z, w. Colours are linear.',
  exposure: 'value = settled automatic exposure as the final stage used it, before exposureBias and sceneGain. lastBeat = its lowest and highest value during the last 2.4 s: far apart only where glowing creatures pulse',
  luminance: 'Rec. 709 luminance of the finished picture: linear = mean after decoding sRGB, srgb = mean of the encoded values',
};
fs.writeFileSync(file, JSON.stringify({ about, views }, null, 1) + '\n');
if (problems.size) console.log([...problems].slice(0, 20).join('\n'));
console.log(`${names.length - new Set(failed).size} of ${names.length} views in ${((Date.now() - started) / 1000).toFixed(0)} s on ${gpu}${failed.length ? ', failed: ' + failed.join(', ') : ''}`);
process.exit(failed.length ? 1 : 0);
