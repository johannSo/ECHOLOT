// Records the Daedalus station and the figure of the browser version, as a reference for game/Entities (plan tasks B6, B7).
//
//   SIZE=1400x900 godot/tools/gpu-lock.sh godot/tools/offscreen.sh node godot/tools/siteweb.mjs [--numbers] [--views a,b] [--out /tmp/echolot-site/web]
//
//   --numbers  writes godot/goldens/site-daedalus.json.gz: place, anchors, meshes, obstacles, circles without rocks, walks against the station
//   --views    pictures of the scenes in site_scenes.json: <name>.png, and <name>.json with the state of the game and what the picture costs
//
// Without options it does both. The page is driven by hand, see webscene.mjs.
import fs from 'node:fs';
import zlib from 'node:zlib';
import { ensureServer, launch, openGame, ROOT } from './webscene.mjs';

const args = process.argv.slice(2);
const option = (name, fallback) => { const i = args.indexOf('--' + name); return i < 0 ? fallback : args[i + 1]; };
const out = option('out', '/tmp/echolot-site/web');
const both = !args.includes('--numbers') && !args.includes('--views');
const { scenes } = JSON.parse(fs.readFileSync(ROOT + '/godot/tools/site_scenes.json', 'utf8'));
fs.mkdirSync(out, { recursive: true });

/** Runs in the page: builds a scene, plays its frames, returns the last one. */
async function shoot(c) {
  const { g } = E, P = g.pipeline, DT = 1 / 30, eva = g.get('eva'), carry = g.get('story').carry;
  const S = await E.site('daedalus'), up = S.origin.clone().normalize();
  if (c.sun !== undefined) E.sunFor(up, c.sun);
  S.api.state(c.state ?? 0);
  carry.held = c.carry ?? null;
  if (c.stand) carry.stand('scene', c.stand.kind, E.point([...c.stand.at, 0]), E.point([...c.stand.face, 0]));
  if (c.walker) {
    eva.visor = !!c.visor;
    await E.walk(c.walker, c.head, { pitch: c.pitch, lamp: !!c.lamp, view: c.view });
    await E.load(() => g.get('astronaut').ready, 'figure');
  } else {
    await E.siteView(c.at, c.look, c.fov);
  }
  if (c.post) {
    const p = E.point([...c.post.at, 0]), { lat, lon } = E.dirToLatLon(p);
    (g.get('story').flags.posts ??= {}).moon = { body: 'moon', lat, lon, h: c.post.heading, k: c.post.kind };
    await E.load(() => g.get('posts').views.get('moon')?.model, 'post', 30, 1 / 30);
  }
  E.clock();
  if (c.walker) { eva.setPose(E.point([...c.walker, 1.2]), c.head * E.DEG); eva.pitch = c.pitch * E.DEG; }
  g.get('ui').hud(false);
  Object.assign(g.input.virtual, c.hold ?? {});
  const frames = c.frames ?? 40;
  for (let i = 0; i < frames - 14; i++) {
    for (const k in c.press ?? {}) if (c.press[k] === i) g.input.press(k);
    await E.run(1, DT);
  }
  P.resetExposure = true;
  await E.run(4, DT);
  P.resetExposure = true;
  await E.run(9, DT);
  const picture = E.grab(DT), state = E.state();
  for (const k in c.hold ?? {}) g.input.virtual[k] = 0;
  // The distant shadow maps are drawn in some frames only: average over a whole round of them.
  const { info } = g.renderer;
  info.autoReset = false;
  info.reset();
  await E.run(48, 1e-9);
  const cost = { calls: info.render.calls / 48, triangles: info.render.triangles / 48 };
  info.autoReset = true;
  return { png: picture.png, state, cost, most: picture.cost };
}

/** Runs in the page: everything that is a number and not a picture. */
async function numbers() {
  const { g, v3 } = E, S = await E.site('daedalus'), list = (v) => v.toArray();
  g.get('rocks').enabled = false;
  /** Number of points and triangles, sum of all positions and box, in the axes of the place */
  const measure = (geometry, matrix) => {
    const p = geometry.attributes.position, sum = [0, 0, 0], min = [1e9, 1e9, 1e9], max = [-1e9, -1e9, -1e9], q = v3();
    for (let i = 0; i < p.count; i++) {
      q.fromBufferAttribute(p, i).applyMatrix4(matrix);
      list(q).forEach((x, k) => { sum[k] += x; min[k] = Math.min(min[k], x); max[k] = Math.max(max[k], x); });
    }
    return { points: p.count, triangles: (geometry.index ?? p).count / 3, sum, min, max };
  };
  S.root.updateMatrixWorld(true);
  const toSite = S.root.matrixWorld.clone().invert(), local = (m) => toSite.clone().multiply(m.matrixWorld);
  const meshes = {};
  S.root.traverse((o) => {
    if (!o.isMesh || o.geometry.isInstancedBufferGeometry || (o.parent?.isMesh && o.parent.name === o.name)) return;
    const m = measure(o.geometry, o.isInstancedMesh ? toSite.clone().multiply(o.matrixWorld) : local(o));
    meshes[o.name] = { ...m, shadow: o.castShadow, chunks: o.children.filter((x) => x.name === o.name).length, matrices: o.isInstancedMesh ? [...o.instanceMatrix.array] : undefined };
  });
  const old = S.root.getObjectByName('alte_spuren').geometry;
  const prints = Object.fromEntries(['iPos', 'iDir', 'iNrm', 'iPar'].map((k) => [k, [...old.attributes[k].array]]));
  const anchors = Object.fromEntries(['landing', 'rack', 'view'].map((n) => [n, list(S.anchor(n))]));
  const colliders = S.cols.map((c) => ({ surface: c.surface, ...measure(c.mesh.geometry, local(c.mesh)) }));
  const rocks = S.rocks.map((r) => ({ center: list(r.c), radius: r.r }));

  // Walks with fixed keys against and around the station, on real ground without loose rocks
  const walks = [], eva = g.get('eva'), DT = 1 / 60;
  const starts = [
    ['front', [21.75, 5], 0], ['front_left', [17, 5], 20], ['west', [8, 15.8], 90], ['east', [36, 15.8], 270], ['north', [21.75, 30], 180], ['corner', [13, 6], 42],
    ['stairs', [22.5, 4], 0, { boost: 1 }], ['mast', [62, 40], 60, { boost: 1 }], ['field', [44, 52], 50], ['wall', [16, 40], 215], ['jump', [21.75, 5], 0, {}, true], ['along', [14, 19.5], 90],
  ];
  for (const [name, at, head, keys = {}, jump = false] of starts) {
    E.free();
    await E.walk(at, head);
    E.clock();
    eva.setPose(E.point([...at, 0]), head * E.DEG);
    eva.vel.set(0, 0, 0);
    Object.assign(g.input.virtual, { forward: 1, ...keys });
    const samples = [];
    for (let i = 0; i < 12 * 60; i++) {
      // Halfway the walker turns by a third and goes on, so that it slides along walls.
      if (i === 360) eva.yaw = head * E.DEG + 1.0;
      if (jump && i % 90 === 60) g.input.press('up');
      await E.run(1, DT, false);
      if (i % 15 === 14) samples.push({ pos: list(S.toLocal(eva.pos, v3())), state: eva.state, surface: eva.floorSurface });
    }
    for (const k of ['forward', 'boost']) g.input.virtual[k] = 0;
    walks.push({ name, at, head, keys, jump, samples });
  }
  // The way of the story: from the landing place to the rack
  await E.walk([0, -88], 10);
  let arrived = null, frames = 0;
  eva.goTo(S.anchor('rack').clone(), { stop: 1.2, run: true }).then((r) => { arrived = r; });
  while (arrived === null && frames < 60 * 120) { await E.run(1, DT, false); frames++; }
  const goTo = { arrived, seconds: frames * DT, pos: list(S.toLocal(eva.pos, v3())) };
  return { origin: list(S.origin), quat: list(S.quat), anchors, meshes, colliders, rocks, prints, walks, goTo };
}

const stopServer = await ensureServer(), browser = await launch(), problems = new Set();
let failed = 0;
async function inOwnPage(name, work) {
  const game = await openGame(browser, { threads: 3 });
  try { await work(game.page); } catch (error) { failed++; console.log(`${name}: FAILED ${error.message.slice(0, 800)}`); }
  for (const e of game.errors) problems.add(name + ': ' + e);
  await game.close();
}
if (both || args.includes('--numbers')) {
  await inOwnPage('numbers', async (page) => {
    const data = await page.evaluate(numbers), file = ROOT + '/godot/goldens/site-daedalus.json.gz';
    fs.writeFileSync(file, zlib.gzipSync(JSON.stringify(data), { level: 9 }));
    console.log(`numbers: ${data.walks.length} walks, ${data.colliders.length} obstacles, ${Object.keys(data.meshes).length} meshes, ${fs.statSync(file).size} bytes, walk to the rack ${JSON.stringify(data.goTo)}`);
  });
}
if (both || args.includes('--views')) {
  const names = option('views', '')?.split(',').filter((n) => n && !n.startsWith('--')) ?? [];
  const queue = names.length ? names : Object.keys(scenes);
  const worker = async () => {
    for (let name; (name = queue.shift());) {
      const start = Date.now();
      await inOwnPage(name, async (page) => {
        const r = await page.evaluate(shoot, scenes[name]);
        fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.png, 'base64'));
        fs.writeFileSync(`${out}/${name}.json`, JSON.stringify({ state: r.state, cost: r.cost, most: r.most }));
        console.log(`${name}: ${((Date.now() - start) / 1000).toFixed(1)} s, ${r.cost.calls.toFixed(0)} draw calls, ${(r.cost.triangles / 1e6).toFixed(2)} M triangles, exposure ${r.state.exposure.value.toFixed(4)}`);
      });
    }
  };
  await Promise.all([worker(), worker(), worker()]);
}
await browser.close();
stopServer();
if (problems.size) console.log([...problems].slice(0, 20).join('\n'));
process.exit(failed ? 1 : 0);
