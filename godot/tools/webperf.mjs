// Measures frame times of the browser version (plan task A3 and Gate 1).
//
// On your own computer, in a normal window (about a minute per scene on the build machine, longer on a slow one):
//
//   node godot/tools/webperf.mjs --visible --scenes cockpit,landing,moon,station --out ~/web-perf.json
//
// Plug the laptop in, close other programs, and leave the window in front until the numbers appear.
// Needed once: npm install && npm install --no-save playwright && npx playwright install chromium
//
// On the build machine, without a window:
//   SIZE=1400x900 godot/tools/gpu-lock.sh godot/tools/offscreen.sh node godot/tools/webperf.mjs
//
//   --scenes a,b   some of: cockpit landing moon station cave jupiter dive triton (default: all)
//   --seconds 20   measuring time per scene
//   --quality      niedrig, mittel (default) or hoch
//   --out file     default godot/goldens/web-perf.json. Scenes measured earlier on the same computer are kept
//   --note text    stored with the numbers
//   --provisional  marks the numbers as provisional
//   --pictures dir saves what the scene shows at the start and at the end
//   --check        measures every scene in two other ways as well (below)
//
// HOW IT IS MEASURED. The Godot version has to be measured in the same way.
//   - 1280x720, resolution 1, dynamic resolution and film grain off.
//   - Game time follows real time, so every computer sees the same 20 seconds, however fast it is.
//   - Frames are drawn as fast as possible, without waiting for the display. At most two frames are under way at once.
//     That is Godot's default as well (frame_queue_size = 2).
//   - Frame time = time between the moments at which the graphics card finishes two successive frames (WebGL fences).
//     In Godot: V-sync off, time between two calls of _Process.
//   - "cpu" is the time the game's own code takes per frame, "gpu" the graphics card's time (timer query). They overlap, so the
//     frame time is close to the larger of the two, not to their sum.
// Not used, because they mislead: the interval of requestAnimationFrame (follows the display even with V-sync switched off), and
// gl.finish (Chrome only flushes there and does not wait).
// --check compares, with a fixed time step, with (1) blocks of 60 frames that end in readPixels, which has to wait for the graphics card: total time / 60 must
// agree with the mean frame time; and (2) readPixels after every frame: an upper limit, since processor and graphics card then take turns.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { ensureServer, launch, openGame, ROOT } from './webscene.mjs';

// `load` prepares the scene. `start` puts everything in its starting place; it runs before warming up and again before measuring.
const SCENES = {
  cockpit: {
    title: 'Cockpit in orbit', about: '412 km above the Pacific, ship at rest, Earth in the lower half of the window',
    load: 'await E.cockpitOrbit();', start: '',
  },
  landing: {
    title: 'Moon landing', about: 'Cockpit, autopilot lands at the Daedalus station from 500 m; it touches down shortly before the end',
    load: 'await E.cockpitMoon(500);',
    start: `const f = g.get('flight'), at = E.S.anchor('landing').clone(), up = at.clone().normalize();
      f.cancelAuto(); f.locked = false; E.ship(up, 500, 20); g.ship.gear = g.ship.gearTarget = 1; g.ship.lights = true; f.startAuto(at);`,
  },
  moon: {
    title: 'Moon on foot', about: 'Running north over open ground, 1.2 km south-west of the station, first person',
    load: `await E.site('daedalus'); await E.walk([-850, -850], 0);`,
    start: `await E.walk([-850, -850], 0); const goal = E.point([-850, -700, 0]); g.get('eva').goTo(goal, { run: true });`,
  },
  station: {
    title: 'Daedalus station', about: 'Walking up to the station and stopping in front of it, first person',
    load: `await E.site('daedalus'); await E.walk([0, -12], 38);`,
    start: `await E.walk([0, -12], 38); g.get('eva').goTo(E.point([19, 9, 0]), { stop: 1.2 });`,
  },
  cave: {
    title: 'Mars cave', about: 'In the cave of Candor Chasma with the lamp on, turning slowly once around',
    load: `await E.site('candor'); await E.walk([-69, 58], 0, { lamp: true });`,
    start: `await E.walk([-69, 58], 0, { lamp: true }); return (t) => { g.get('eva').yaw = (t / 20) * 2 * Math.PI; };`,
  },
  jupiter: {
    title: 'Jupiter clouds', about: 'Among the floaters at about 1 bar, camera moving forward at 20 m/s',
    load: 'await E.floaters();',
    start: `const { eye, back } = await E.meetFloaters(900);
      return (t) => { g.view.pos.copy(eye).addScaledVector(back, -20 * t); };`,
  },
  dive: {
    title: 'Europa dive', about: 'Capsule under the ice, moving towards the grazers and past them',
    load: 'await E.dive();',
    start: `await E.capsule('graze', [-6, -7, 40], 1); g.input.virtual.forward = 0.5;`,
  },
  triton: {
    title: 'Triton ice', about: 'Walking over the clear ice field, first person',
    load: `await E.site('triton_feld'); await E.walk([-10, 40], 270, { pitch: -14 });`,
    start: `await E.walk([-10, 40], 270, { pitch: -14 }); g.get('eva').goTo(E.point([-34, 40, 0]), { stop: 1 });`,
  },
};

const args = process.argv.slice(2);
const flag = (name) => { const i = args.indexOf('--' + name); return i >= 0 && !!args.splice(i, 1); };
const option = (name, fallback) => {
  const i = args.indexOf('--' + name);
  if (i < 0) return fallback;
  if (i + 1 >= args.length) fail(`--${name} needs a value`);
  return args.splice(i, 2)[1];
};
function fail(text) { console.error(text); process.exit(2); }
const visible = flag('visible'), check = flag('check'), provisional = flag('provisional');
const names = option('scenes', Object.keys(SCENES).join()).split(','), seconds = +option('seconds', 20), quality = option('quality', 'mittel');
const out = path.resolve(option('out', ROOT + '/godot/goldens/web-perf.json')), note = option('note', null), pictures = option('pictures', null);
if (args.length) fail('Unknown: ' + args.join(' '));
for (const n of names) if (!SCENES[n]) fail(`Unknown scene "${n}". There are: ${Object.keys(SCENES).join(' ')}`);
if (!['niedrig', 'mittel', 'hoch'].includes(quality)) fail('Quality is niedrig, mittel or hoch');
if (!(seconds > 0)) fail('--seconds needs a number');

/** Runs in the page */
async function measure({ load, start, seconds, check }) {
  const { g } = E, gl = g.renderer.getContext(), timer = gl.getExtension('EXT_disjoint_timer_query_webgl2');
  const code = (text) => new Function('E', 'g', `return (async () => { ${text} })()`);
  const statistics = (a) => {
    const s = [...a].sort((x, y) => x - y), at = (q) => s[Math.min(s.length - 1, Math.floor(q * s.length))];
    return s.length ? { median: at(0.5), p95: at(0.95), mean: s.reduce((x, y) => x + y, 0) / s.length, max: s.at(-1) } : null;
  };
  const pixel = new Uint8Array(4), waitForGpu = () => gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
  let path = null, began = 0, last = 0, fixed = 0, steps = 0;
  const begin = async () => {
    E.clock();
    path = await code(start)(E, g);
    g.pipeline.resetExposure = true;
    waitForGpu();
    began = last = performance.now();
    steps = 0;
  };
  const step = () => {
    const now = performance.now(), dt = fixed || Math.min(0.1, Math.max(0.0005, (now - last) / 1000));
    last = now;
    path?.(fixed ? steps++ * fixed : (now - began) / 1000);
    g.tick(now, dt);
    return performance.now() - now;
  };

  /** Two frames under way at most; returns the intervals between finished frames */
  const flow = async (duration) => {
    const frames = [], cpu = [], gpu = [], fences = [], queries = [];
    let finished = 0;
    const collect = () => {
      while (fences.length && gl.getSyncParameter(fences[0], gl.SYNC_STATUS) === gl.SIGNALED) {
        gl.deleteSync(fences.shift());
        const now = performance.now();
        if (finished) frames.push(now - finished);
        finished = now;
      }
      while (queries.length && gl.getQueryParameter(queries[0], gl.QUERY_RESULT_AVAILABLE)) {
        const q = queries.shift();
        if (!gl.getParameter(timer.GPU_DISJOINT_EXT)) gpu.push(gl.getQueryParameter(q, gl.QUERY_RESULT) / 1e6);
        gl.deleteQuery(q);
      }
    };
    while (performance.now() - began < duration * 1000) {
      const q = timer && gl.createQuery();
      if (q) gl.beginQuery(timer.TIME_ELAPSED_EXT, q);
      cpu.push(step());
      if (q) { gl.endQuery(timer.TIME_ELAPSED_EXT); queries.push(q); }
      fences.push(gl.fenceSync(gl.SYNC_GPU_COMMANDS_COMPLETE, 0));
      gl.flush();
      do { await E.turn(); collect(); } while (fences.length >= 2);
    }
    waitForGpu();
    return { frames, cpu, gpu };
  };

  const t0 = performance.now();
  await code(load)(E, g);
  await begin(); // once for warming up: materials are compiled, tiles along the way are loaded
  await flow(Math.min(seconds, 8));
  await begin();
  const loaded = (performance.now() - t0) / 1000, from = E.state(), size = [g.pipeline.w, g.pipeline.h], first = E.grab(1 / 60).png;
  await begin();
  const { frames, cpu, gpu } = await flow(seconds);
  const to = E.state();
  if (g.pipeline.w !== size[0] || g.pipeline.h !== size[1]) throw new Error('The picture size changed while measuring');
  const { png: final, cost: { calls, triangles } } = E.grab(1 / 60);
  const result = { frames: frames.length, seconds, frame: statistics(frames), cpu: statistics(cpu), gpu: statistics(gpu), size, loaded, cost: { calls, triangles }, start: from, end: { camera: to.camera, ship: to.ship, eva: to.eva, dive: to.dive } };

  if (check) {
    // A fixed time step for all methods: the cockpit displays, for example, are redrawn every so many milliseconds of game time,
    // so the methods are comparable only if game time passes equally from frame to frame.
    fixed = 1 / 120;
    const part = Math.min(6, seconds), blocks = [], single = [];
    await begin();
    const again = (await flow(part)).frames;
    await begin();
    while (performance.now() - began < part * 1000) {
      const t = performance.now();
      for (let i = 0; i < 60; i++) { step(); await E.turn(); }
      waitForGpu();
      blocks.push((performance.now() - t) / 60);
    }
    await begin();
    while (performance.now() - began < part * 1000) {
      const t = performance.now();
      step();
      waitForGpu();
      single.push(performance.now() - t);
      await E.turn();
    }
    result.check = { fences: statistics(again), blocksOf60: statistics(blocks), readEveryFrame: statistics(single) };
  }
  return { result, pictures: { start: first, end: final } };
}

const ms = (x) => (x === undefined || x === null ? '    –' : x.toFixed(1).padStart(5));
const round = (x) => JSON.parse(JSON.stringify(x, (_, v) => (typeof v === 'number' && !Number.isInteger(v) ? +v.toPrecision(17) : v)));
const stopServer = await ensureServer().catch((e) => fail(e.message));
const browser = await launch({
  offscreen: !visible,
  args: ['--disable-gpu-vsync', '--disable-frame-rate-limit', '--disable-backgrounding-occluded-windows', '--disable-renderer-backgrounding', '--disable-background-timer-throttling', '--window-size=1300,860'],
}).catch((e) => { stopServer(); fail(e.message); });
const machine = { name: os.hostname(), cpu: os.cpus()[0].model.trim(), os: `${os.type()} ${os.release()}`, browser: browser.version() };
const scenes = {};
let gpu = '', failed = 0;
for (const name of names) {
  const s = SCENES[name];
  process.stdout.write(`${s.title} …`);
  try {
    const game = await openGame(browser, { quality });
    gpu = game.gpu;
    if (visible) await game.page.bringToFront();
    const limit = new Promise((_, no) => setTimeout(() => no(new Error('Time limit')), (240 + 4 * seconds) * 1000).unref());
    const load = os.loadavg()[0], { result: r, pictures: shown } = await Promise.race([game.page.evaluate(measure, { load: s.load, start: s.start, seconds, check }), limit]);
    await game.close();
    if (pictures) {
      fs.mkdirSync(pictures, { recursive: true });
      for (const [when, png] of Object.entries(shown)) fs.writeFileSync(path.join(pictures, `${name}_${when}.png`), Buffer.from(png, 'base64'));
    }
    scenes[name] = round({ title: s.title, about: s.about, measured: new Date().toISOString(), provisional, ...(note && { note }), loadAverageBefore: load, ...r });
    console.log(`\r${s.title.padEnd(18)} ${ms(r.frame.median)} ms (${Math.round(1000 / r.frame.median)} fps)   95 %: ${ms(r.frame.p95)} ms   cpu ${ms(r.cpu.median)}   gpu ${ms(r.gpu?.median)}   ${r.frames} frames`);
    if (r.check) console.log(`  check, mean ms: fences ${ms(r.check.fences.mean)}   blocks of 60 ${ms(r.check.blocksOf60.mean)}   read every frame ${ms(r.check.readEveryFrame.mean)}`);
    for (const e of game.errors) console.log('  ' + e);
  } catch (e) { failed++; console.log(`\n  FAILED: ${e.message.slice(0, 700)}`); }
}
await browser.close();
stopServer();

if (Object.keys(scenes).length) {
  let old = null;
  try { old = JSON.parse(fs.readFileSync(out, 'utf8')); } catch { /* first run */ }
  const same = old && old.machine?.name === machine.name && old.gpu === gpu && old.quality === quality;
  const all = { ...(same ? old.scenes : {}), ...scenes }, sorted = Object.fromEntries(Object.keys(SCENES).filter((n) => all[n]).map((n) => [n, all[n]]));
  fs.mkdirSync(path.dirname(out), { recursive: true });
  fs.writeFileSync(out, JSON.stringify({ about: 'Frame times in milliseconds. Method: godot/tools/webperf.mjs', machine, gpu, resolution: [1280, 720], quality, window: visible ? 'visible' : 'offscreen', scenes: sorted }, null, 1) + '\n');
  console.log(`\n${gpu}\n1280x720, quality "${quality}", ${machine.cpu}\nSaved: ${out}`);
}
process.exit(failed ? 1 : 0);
