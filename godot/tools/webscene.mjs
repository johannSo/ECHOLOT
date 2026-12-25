// Shared by shots.mjs and webperf.mjs: starts the browser version on the real GPU and sets up scenes in it.
//
// The game is driven by hand (`?manual`): nothing moves unless `E.run` or `E.load` calls `game.tick`.
// Everything inside `inPage` runs in the browser and is available to scene code as `E`.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const GAME_URL = process.env.URL0 || 'http://127.0.0.1:5173/?manual&dev';
const SETTINGS = { quality: 'mittel', resolution: 1, dynamicRes: false, grain: false, master: 0 };

/** Playwright is not in package.json: take it from the repository, or from a global installation. */
export function playwright() {
  const places = [ROOT + '/package.json', '/usr/lib/node_modules/x.js', '/usr/local/lib/node_modules/x.js', path.join(path.dirname(process.execPath), '../lib/node_modules/x.js')];
  for (const place of places) {
    for (const name of ['playwright', 'playwright-core']) {
      try { return createRequire(place)(name); } catch { /* next place */ }
    }
  }
  throw new Error('Playwright is missing. Install it once with:  npm install --no-save playwright && npx playwright install chromium');
}

async function answers(url) {
  try { return (await fetch(url, { signal: AbortSignal.timeout(3000) })).ok; } catch { return false; }
}

/** Uses the running dev server, or starts one for as long as this script runs. Returns a function that stops it again. */
export async function ensureServer() {
  if (await answers(GAME_URL)) return () => {};
  if (process.env.URL0) throw new Error('No answer from ' + GAME_URL);
  const vite = ROOT + '/node_modules/vite/bin/vite.js';
  if (!fs.existsSync(vite)) throw new Error('Dependencies are missing. Run once in ' + ROOT + ':  npm install');
  console.log('Starting the browser version …');
  const server = spawn(process.execPath, [vite, '--host', '127.0.0.1', '--port', '5173', '--strictPort'], { cwd: ROOT, stdio: 'ignore' });
  const stop = () => server.kill();
  process.on('exit', stop);
  for (let i = 0; i < 60; i++) {
    if (await answers(GAME_URL)) return stop;
    await new Promise((r) => setTimeout(r, 500));
  }
  stop();
  throw new Error('The dev server did not start. Try "npm run dev" in ' + ROOT + ' to see why.');
}

const isSoftware = (gpu) => !gpu || /swiftshader|llvmpipe|softpipe|software|basic render/i.test(gpu);

/** Name of the graphics card the browser really uses, asked on an empty page */
async function gpuOf(browser) {
  const page = await browser.newPage();
  try {
    return await page.evaluate(() => {
      const gl = document.createElement('canvas').getContext('webgl2'), info = gl?.getExtension('WEBGL_debug_renderer_info');
      return info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : null;
    });
  } finally { await page.close(); }
}

async function start(flags) {
  const pw = playwright(), options = { headless: false, args: flags, timeout: 30000 };
  try { return await pw.chromium.launch(options); } catch (error) {
    // Without Playwright's own browser (usual on Arch) an installed Chromium or Chrome does as well
    const found = ['/usr/bin/chromium', '/usr/bin/google-chrome-stable', '/usr/bin/google-chrome', '/usr/bin/chromium-browser'].find((f) => fs.existsSync(f));
    if (!found || !/Executable doesn't exist/i.test(error.message)) throw error;
    return pw.chromium.launch({ ...options, executablePath: found });
  }
}

/**
 * Starts the browser and makes sure that it draws with the graphics card.
 * `offscreen`: started through offscreen.sh. Otherwise an ordinary window on the desktop, where the first setting that works is taken.
 */
export async function launch({ offscreen = true, args = [] } = {}) {
  const flags = ['--ignore-gpu-blocklist', '--mute-audio', '--autoplay-policy=no-user-gesture-required', '--hide-scrollbars', ...args];
  const egl = ['--ozone-platform=wayland', '--use-angle=gl-egl'], ways = offscreen ? [egl] : [];
  if (!offscreen && process.env.WAYLAND_DISPLAY) ways.push(egl);
  if (!offscreen && process.env.DISPLAY) ways.push(['--ozone-platform=x11', '--use-angle=gl'], ['--ozone-platform=x11']);
  const tried = [];
  for (const way of ways) {
    let browser = null;
    try {
      browser = await start([...flags, ...way]);
      const gpu = await gpuOf(browser);
      if (!isSoftware(gpu)) return browser;
      tried.push(`${way.join(' ')}: ${gpu ?? 'no WebGL 2'}`);
    } catch (error) { tried.push(`${way.join(' ')}: ${error.message.split('\n')[0]}`); }
    await browser?.close().catch(() => {});
  }
  throw new Error('The browser does not draw with the graphics card.\n  ' + (tried.join('\n  ') || 'There is no display (neither WAYLAND_DISPLAY nor DISPLAY is set).'));
}

/** Opens the game in a page of its own and returns { page, gpu, errors }. Refuses software rendering. */
export async function openGame(browser, { width = 1280, height = 720, quality = 'mittel', seed = 12345, threads = 0 } = {}) {
  const context = await browser.newContext({ locale: 'de-DE', viewport: { width, height }, deviceScaleFactor: 1 });
  const page = await context.newPage();
  const errors = new Set();
  page.on('console', (m) => {
    if (['error', 'warning'].includes(m.type()) && !/GPU stall|willReadFrequently/.test(m.text())) errors.add(m.type() + ': ' + m.text().slice(0, 400));
  });
  page.on('pageerror', (e) => errors.add('page error: ' + e.stack?.slice(0, 500)));
  await page.addInitScript(({ settings, seed, threads }) => {
    localStorage.setItem('echolot.settings.v1', JSON.stringify(settings));
    localStorage.setItem('echolot.lang', 'de');
    // mulberry32, as in tests/baseline/env.mjs
    let state = seed >>> 0;
    window.__seed = (s) => { state = s >>> 0; };
    Math.random = () => {
      state = (state + 0x6d2b79f5) | 0;
      let t = Math.imul(state ^ (state >>> 15), 1 | state);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
    if (threads) Object.defineProperty(navigator, 'hardwareConcurrency', { get: () => threads });
  }, { settings: { ...SETTINGS, quality }, seed, threads });
  await page.goto(GAME_URL);
  await page.waitForFunction(() => window.__ready, null, { timeout: 120000 });
  const gpu = await page.evaluate(inPage);
  if (isSoftware(gpu)) throw new Error('Refusing to measure software rendering: ' + gpu);
  return { page, gpu, errors, close: () => context.close() };
}

/** Runs in the page: defines window.E and returns the name of the GPU. */
async function inPage() {
  const g = window.__echolot;
  const { U } = await import('/src/render/shared.ts');
  const { BODY } = await import('/src/world/bodies.ts');
  const { eastNorth, dirToLatLon, lookQuat } = await import('/src/core/math.ts');
  const DEG = Math.PI / 180;
  const STILL = 1e-9; // a time step that only lets loading go on
  const w = g.world;
  const v3 = (x = 0, y = 0, z = 0) => new V3(x, y, z);

  /** Gives the browser a turn. A message is not slowed down like nested timeouts are. */
  const channel = new MessageChannel();
  const waiting = [];
  channel.port1.onmessage = () => waiting.shift()?.();
  const turn = () => new Promise((r) => { waiting.push(r); channel.port2.postMessage(0); });
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

  const files = new Set();
  let open = 0, lastFile = 0;

  const E = {
    g, U, BODY, DEG, v3, turn, sleep, latLonToDir, dirToLatLon, eastNorth,

    /** n steps of dt seconds */
    async run(n, dt = 1 / 30, draw = true) {
      g.headless = !draw;
      for (let i = 0; i < n; i++) {
        g.tick(performance.now(), dt);
        if (draw && i % 6 === 5) E.exposure(); // reading back keeps the graphics card from falling behind
        await turn();
      }
      g.headless = false;
    },

    /** Every file asked for so far has arrived, and nothing new was asked for in the last 0.3 s */
    quiet() {
      const now = performance.now();
      for (const p of g.assets.cache.values()) {
        if (!files.has(p)) {
          files.add(p);
          open++;
          const done = () => { open--; lastFile = performance.now(); };
          p.then(done, done);
        }
      }
      if (open) lastFile = now;
      return now - lastFile > 300;
    },

    /** Lets loading go on without game time passing, until `done` has held for a few steps. */
    async load(done, what, seconds = 90, dt = STILL) {
      const end = performance.now() + seconds * 1000;
      let held = 0;
      g.headless = true;
      while (held < 6) {
        if (performance.now() > end) throw new Error('Timeout while loading: ' + what);
        g.tick(performance.now(), dt);
        held = E.quiet() && done() ? held + 1 : 0;
        await sleep(25); // most of the work happens in other threads: leave them the processor
      }
      g.headless = false;
    },

    /** Ground complete under and around the camera, scattered rocks included */
    settle: () => E.load(() => {
      if (!w.ref.landable || g.mode === 'dive') return true;
      if (w.camera.length() > 9 * w.ref.R) return true;
      const near = g.get('sites').slots.filter((s) => s.body === w.ref.id && latLonToDir(PLACE[s.id].lat, PLACE[s.id].lon).multiplyScalar(w.ref.R).distanceTo(g.view.pos) < 39000);
      if (near.some((s) => !s.site?.ready)) return false;
      return g.terrain && g.surfaceId === w.ref.id && g.surfaceReady && g.terrain.pending === 0 && !g.get('rocks')?.pending;
    }, 'ground of ' + w.ref.id),

    /** Everything random and everything that depends on the clock starts from the same point. */
    clock(seconds = 100, jd = w.jd) {
      window.__seed(4711);
      g.time = seconds;
      U.uTime.value = seconds;
      w.jd = jd;
      w.update(0);
      const clouds = g.get('clouds');
      if (clouds) clouds.wind = seconds * 14;
    },

    // ---------- where ----------
    body(id) { if (w.ref.id !== id) g.setRef(id); },

    /** Free camera without ship, figure and interface */
    free() {
      g.setMode('cinematic');
      g.get('ui')?.hud?.(false);
      g.view.focusOn = false;
      g.view.near = 0.05;
    },
    /** Ship out of the picture: behind the body */
    hideShip(up) { g.ship.pos.copy(up).multiplyScalar(-(w.ref.R + 3e6)); g.ship.vel.set(0, 0, 0); },

    /** Sun height and direction (degrees, 0 = north, 90 = east) at a place */
    sunAt(up) {
      const { east, north } = eastNorth(up);
      return { el: Math.asin(Math.max(-1, Math.min(1, w.sunDir.dot(up)))) / DEG, az: (Math.atan2(w.sunDir.dot(east), w.sunDir.dot(north)) / DEG + 360) % 360 };
    },
    /** Searches one local day for the moment at which the sun stands as wanted. Moments in the shadow of the parent planet don't count. */
    sunFor(up, el, az = null) {
      const b = w.ref, day = b.locked ? 360 / b.orbit.n : 360 / Math.abs(b.Wd), jd0 = w.jd;
      const spin = b.id === 'mercury' ? 176 : day;
      let best = jd0, bestScore = 1e9;
      const look = (from, to, n) => {
        for (let i = 0; i <= n; i++) {
          w.jd = from + ((to - from) * i) / n;
          w.update(0);
          const s = E.sunAt(up);
          let score = Math.abs(s.el - el) + (az === null ? 0 : 0.05 * Math.abs(((s.az - az + 540) % 360) - 180));
          if (b.parent && b.parent !== 'sun') {
            const p = w.bodyPos(b.parent), along = p.dot(w.sunDir);
            if (along > 0 && p.clone().addScaledVector(w.sunDir, -along).length() < BODY[b.parent].R * 1.15) score += 500;
          }
          if (score < bestScore) { bestScore = score; best = w.jd; }
        }
      };
      look(jd0, jd0 + spin, 720);
      look(best - spin / 720, best + spin / 720, 60);
      w.jd = best;
      w.update(0);
    },

    /** Camera looks from `pos` along `dir`, `up` upwards */
    aim(pos, dir, up, fov = 60) {
      const z = dir.clone().normalize().negate(), x = v3().crossVectors(up, z).normalize(), y = v3().crossVectors(z, x);
      g.view.pos.copy(pos);
      g.view.quat.setFromRotationMatrix(g.camera.matrixWorld.clone().makeBasis(x, y, z));
      g.view.fov = fov;
    },
    /** Direction from compass heading and pitch (degrees) at a place */
    heading(up, head, pitch) {
      const { east, north } = eastNorth(up), h = head * DEG, p = pitch * DEG;
      return v3().addScaledVector(north, Math.cos(h) * Math.cos(p)).addScaledVector(east, Math.sin(h) * Math.cos(p)).addScaledVector(up, Math.sin(p));
    },

    /** Nearest spot (within about 3 km) that lies in the sun and from which one can see at least 300 m along `head` */
    openSpot(up, head) {
      const T = g.terrain, R = w.ref.R, { east, north } = eastNorth(up), p = v3(), h = (dir) => T.heightAt(dir);
      const sees = (spot, dir, eye, distances) => distances.every((d) => {
        p.copy(spot).multiplyScalar(R + eye).addScaledVector(dir, d);
        const r = p.length();
        return r - R > h(p.divideScalar(r));
      });
      const steps = (from, to, factor) => { const a = []; for (let d = from; d < to; d *= factor) a.push(d); return a; };
      const toSun = steps(2, 60000, 1.18), toView = steps(4, 300, 1.4); // fine enough not to step over a crater rim
      for (let i = 0; i < 700; i++) {
        const r = 3000 * Math.sqrt(i / 700), a = i * 2.399963;
        const spot = up.clone().addScaledVector(east, (Math.cos(a) * r) / R).addScaledVector(north, (Math.sin(a) * r) / R).normalize(), ground = h(spot);
        if (!sees(spot, w.sunDir, ground + 0.3, toSun)) continue;
        const ahead = E.heading(spot, head, 0);
        if (!sees(spot, ahead, ground + 1.2, toView)) continue;
        const front = p.copy(spot).multiplyScalar(R).addScaledVector(ahead, 25).normalize().clone();
        if (sees(front, w.sunDir, h(front) + 0.3, toSun)) return spot;
      }
      throw new Error('No open spot in the sun near here');
    },

    /** Camera over a place. alt in metres above ground (from 200 km, and on bodies without ground: above the flattened reference surface), sun = [height, direction] */
    async over(id, { lat, lon, alt, head = 0, pitch = -90, sun = null, fov = 60 }) {
      E.free();
      E.body(id);
      const up = latLonToDir(lat, lon);
      if (sun) E.sunFor(up, sun[0], sun[1] ?? null);
      E.hideShip(up);
      const dir = E.heading(up, head, Math.max(-89.9, pitch));
      E.aim(up.clone().multiplyScalar(g.ellR(up) + alt + (w.ref.landable && alt < 2e5 ? 9000 : 0)), dir, up, fov);
      await E.settle();
      if (w.ref.landable && alt < 2e5) {
        const spot = alt < 10 ? E.openSpot(up, head) : up;
        E.aim(spot.clone().multiplyScalar(w.ref.R + g.terrain.heightAt(spot) + alt), E.heading(spot, head, Math.max(-89.9, pitch)), spot, fov);
        await E.settle();
      }
    },

    /** Camera in open space: position relative to the body in radii along sun, side and pole; looks at the body's centre plus an offset in radii */
    space(id, { sun, side, pole, look = [0, 0, 0], fov = 50, roll = 0 }) {
      E.free();
      E.body(id);
      const y = v3(0, 1, 0), s = w.sunDir.clone().addScaledVector(y, -w.sunDir.y).normalize(), x = v3().crossVectors(y, s).normalize();
      const at = (a, b, c) => v3().addScaledVector(s, a).addScaledVector(x, b).addScaledVector(y, c).multiplyScalar(w.ref.R);
      const pos = at(sun, side, pole);
      E.hideShip(pos.clone().normalize());
      E.aim(pos, at(...look).sub(pos), y.clone().applyAxisAngle(pos.clone().normalize(), roll * DEG), fov);
    },

    /** Loads a site of the story, with the sun as on arrival. Returns it. */
    async site(id) {
      const P = PLACE[id];
      E.free();
      E.body(P.body);
      w.jd = g.get('cruise').arrivalTime(w.jd, { body: P.body, place: id });
      w.update(0);
      const up = latLonToDir(P.lat, P.lon);
      E.hideShip(up);
      E.aim(up.clone().multiplyScalar(w.ref.R + 3000), up.clone().negate(), E.heading(up, 0, 0));
      let S = null;
      g.get('sites').whenReady(id).then((s) => { S = s; });
      await E.load(() => S, 'site ' + id);
      E.S = S;
      return S;
    },
    /** Point at a site: anchor name, [east, north, height above ground], or { anchor, towards, distance, up }: that far from one anchor towards another */
    point(p) {
      if (typeof p === 'string') return E.S.anchor(p).clone();
      if (p.anchor) {
        const a = E.point(p.anchor), d = E.point(p.towards).sub(a), n = a.clone().normalize();
        return a.addScaledVector(d.addScaledVector(n, -d.dot(n)).normalize(), p.distance).addScaledVector(n, p.up ?? 0);
      }
      const [e, n, h] = p;
      return E.S.toWorld(e, E.S.ground(e, -n) + h, -n, v3());
    },
    /** Camera at a site. `to` is a point to look at, or { head, pitch } in degrees */
    async siteView(from, to, fov = 60) {
      const a = E.point(from), up = a.clone().normalize();
      const dir = to.head === undefined ? E.point(to).sub(a) : E.heading(up, to.head, to.pitch);
      E.free();
      E.aim(a, dir, up, fov);
      await E.settle();
    },
    /** Puts the figure at a site. view 'first' or 'third' */
    async walk([e, n], head, { pitch = 0, lamp = false, view = 'first' } = {}) {
      const eva = g.get('eva');
      if (g.mode !== 'eva') g.setMode('eva');
      g.get('ui')?.hud?.(false);
      eva.view = view;
      eva.setPose(E.point([e, n, 1.2]), head * DEG);
      eva.pitch = pitch * DEG;
      eva.lampAuto = false;
      eva.lamp = lamp;
      await E.settle();
    },

    /** Ship over a place, cockpit view */
    ship(up, alt, head = 0) {
      const f = g.get('flight');
      g.get('ui')?.hud?.(false);
      g.setMode('flight');
      f.cam = 'cockpit';
      f.resetHead();
      f.place(up, alt, head * DEG);
    },

    /** Start of the story: 412 km above the Pacific, morning. The nose points further down and away from the sun than in the story, so that Earth fills half the window */
    async cockpitOrbit(pitch = -0.36, turn = -1.1) {
      E.body('earth');
      const up = latLonToDir(8, -166), f = g.get('flight');
      E.ship(up, 4.12e5);
      const sun = w.sunDir.clone().addScaledVector(up, -w.sunDir.dot(up)).normalize().applyAxisAngle(up, turn), p = pitch;
      g.ship.quat.copy(lookQuat(sun.multiplyScalar(Math.cos(p)).addScaledVector(up, Math.sin(p)).normalize(), up));
      f.locked = true;
      await E.settle();
    },
    /** Hovering above the landing place of the Daedalus station, gear and lights out */
    async cockpitMoon(height = 45) {
      const S = await E.site('daedalus'), landing = S.anchor('landing').clone();
      const up = landing.clone().addScaledVector(E.heading(landing.clone().normalize(), 200, 0), 60).normalize();
      E.ship(up, height, 20);
      g.ship.gear = g.ship.gearTarget = 1;
      g.ship.lights = true;
      await E.settle();
    },
    /** Among the floaters of Jupiter: loads them. Then `E.meetFloaters` gives them their place and the camera its own. */
    async floaters() {
      const herd = g.get('clouds').scene('jupiter_wolken');
      herd.api.begin();
      await E.over('jupiter', { lat: 7, lon: 20, alt: 7500, head: 80, pitch: 0, sun: [38, 150] });
      E.arrival = { pos: g.view.pos.clone(), quat: g.view.quat.clone() };
      // A herd that finds no place tries again after half a second of game time, so time has to pass here
      await E.load(() => herd.anchor('schweber'), 'floaters', 60, 0.02);
    },
    /** Returns the camera's starting point and the direction away from the herd */
    async meetFloaters(distance) {
      const herd = g.get('clouds').scene('jupiter_wolken');
      g.view.pos.copy(E.arrival.pos);
      g.view.quat.copy(E.arrival.quat);
      await E.run(1, STILL, false);
      herd.placed = false; // look for a place again, now with the clouds as the fixed clock puts them
      herd.wait = 0;
      await E.run(1, STILL, false);
      const at = herd.anchor('schweber').clone(), up = at.clone().normalize(), back = E.heading(up, 260, 0);
      const eye = at.clone().addScaledVector(back, distance).addScaledVector(up, -70);
      E.aim(eye, at.clone().addScaledVector(up, -30).sub(eye), up, 60);
      return { eye, back };
    },
    /** Goes down through the ice until the capsule can be steered */
    async dive() {
      const dive = g.get('dive');
      await E.site('conamara');
      g.setMode('eva');
      await E.settle();
      let failed = null;
      dive.preload().catch((e) => { failed = e; });
      await E.load(() => { if (failed) throw failed; return dive.ready; }, 'dive');
      E.clock();
      dive.begin().catch((e) => { failed = e; });
      for (let i = 0; i < 200 && dive.phase === 'off'; i++) await E.run(1, 1 / 30, false);
      await E.load(() => { if (failed) throw failed; return dive.tweens.length > 0; }, 'dive materials');
      for (let i = 0; i < 1200 && dive.phase !== 'water'; i++) await E.run(1, 1 / 30, false);
      if (dive.phase !== 'water') throw new Error('The dive did not start');
      g.get('ui').hud(false);
    },
    /** Places the capsule at an offset from an anchor and turns it towards the anchor */
    async capsule(anchor, [x, y, z], frames) {
      const dive = g.get('dive'), a = dive.anchor(anchor).clone(), p = a.clone().add(v3(x, y, z)), d = a.clone().sub(p);
      dive.put(p, Math.atan2(d.x, -d.z));
      dive.pitch = dive.cPitch = Math.atan2(d.y, Math.hypot(d.x, d.z));
      await E.run(frames, 1 / 30, false);
    },

    // ---------- what the picture shows ----------
    exposure() {
      const px = new Float32Array(4);
      g.renderer.readRenderTargetPixels(g.pipeline.exp[0], 0, 0, 1, 1, px);
      return { value: px[0], unprotected: px[1], highlight: px[2] };
    },

    /** All values needed to build the same picture without the browser */
    state() {
      const plain = (x) => {
        if (x === null || ['number', 'string', 'boolean'].includes(typeof x)) return x;
        if (x?.isColor) return [x.r, x.g, x.b];
        if (x?.isQuaternion) return [x.x, x.y, x.z, x.w];
        if (x?.toArray) return x.toArray();
        if (Array.isArray(x)) return x.map(plain);
        return undefined;
      };
      const pick = (o, names) => Object.fromEntries(names.split(' ').map((n) => [n, plain(o[n])]).filter(([, x]) => x !== undefined));
      const b = w.ref, p = g.view.pos, up = p.clone().normalize(), P = g.pipeline, s = g.ship, eva = g.get('eva'), f = g.get('flight'), clouds = g.get('clouds'), dive = g.get('dive'), S = E.S;
      const out = {
        body: b.id, jd: w.jd, time: g.time, mode: g.mode, language: 'de',
        camera: {
          pos: plain(p), quat: plain(g.camera.quaternion), fov: g.camera.fov, near: g.camera.near, aspect: g.camera.aspect,
          ...dirToLatLon(p), altitude: g.mode === 'dive' ? null : g.altitude(p), focus: g.view.focusOn ? plain(g.view.focus) : null,
        },
        sun: { dir: plain(U.uSunDir.value), irradiance: w.sunE(p), ...E.sunAt(up) },
        exposure: E.exposure(),
        pipeline: pick(P, 'exposureBias autoBias sceneGain contrast refLum expMin expMax adaptRate protect bloomK vignette saturation lift gain keepGrain aberration fade fadeColor hurt sunVisible flareK w h scale'),
        uniforms: Object.fromEntries(Object.entries(U).map(([k, u]) => [k, plain(u.value)])),
        lamps: g.lamps.map((l) => ({ ...pick(l, 'position color intensity angle penumbra distance decay castShadow'), target: plain(l.target.position) })),
        shadows: { extents: plain(g.shadows.extents) },
        atmosphere: g.atmos?.body.id ?? null,
        environmentIntensity: g.scene.environmentIntensity,
        ship: { ...pick(s, 'pos quat vel rate gear gearTarget lights landed decoupled hatch hatchTarget thrMain thrLift throttle rcs rcsRot fuel alt radarAlt speed vSpeed hSpeed warp pressure hullHeat heatFlux'), visible: g.mode === 'flight' || g.mode === 'cruise' || (g.mode === 'eva' && s.pos.distanceTo(p) < 5e4), cam: f.cam, head: { ...f.head }, chase: { ...f.chase } },
        terrain: g.terrain && g.surfaceId === b.id && g.terrain.mesh.visible ? { tiles: g.terrain.drawn, rocks: g.get('rocks')?.count } : null,
        passes: P.passes.filter((q) => q.enabled).map((q) => q.order),
        settings: { ...g.settings },
      };
      if (eva.active) out.eva = pick(eva, 'pos quat fwd face pitch yaw view lamp visor state o2 tilt normal');
      if (clouds?.enabled) out.clouds = { ...pick(clouds, 'wind fade here visibility streakHere storm warmth'), clearing: { pos: plain(clouds.clearing.pos), r: clouds.clearing.r }, flashes: clouds.flashes.map((q) => ({ pos: plain(q.pos), w: q.w })) };
      if (dive.active) out.dive = { ...pick(dive, 'phase pos vel quat lamp view depth ceilDist floorDist thrust'), revealTime: dive.revealT, singers: dive.singers.state, lead: plain(dive.singers.lead) };
      if (S?.ready && S.place.body === b.id) out.site = { id: S.place.id, origin: plain(S.origin), quat: plain(S.quat), cameraLocal: plain(S.toLocal(p, v3())), indoor: S.indoor };
      return out;
    },

    /** Draws one more frame and returns it. Reading in the same turn is needed: the drawing buffer is not kept. */
    grab(dt) {
      g.renderer.info.autoReset = false;
      g.renderer.info.reset();
      g.tick(performance.now(), dt);
      const { calls, triangles } = g.renderer.info.render;
      g.renderer.info.autoReset = true;
      return { png: g.canvas.toDataURL('image/png').split(',')[1], cost: { calls, triangles } };
    },
  };
  window.E = E;
  const gl = g.renderer.getContext(), info = gl.getExtension('WEBGL_debug_renderer_info');
  return info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : null;
}
