// Records how the browser version shows the ship, as a reference for game/Entities/ShipView (plan task B5).
//
//   SIZE=1400x900 godot/tools/gpu-lock.sh godot/tools/offscreen.sh node godot/tools/shipweb.mjs [--numbers] [--views a,b] [--out /tmp/echolot-b5/web]
//
//   --numbers  writes godot/goldens/shipview.json.gz: ports, bones in several poses, collider, lamps, chase camera, suspension
//   --views    pictures: <name>.png as on the screen, <name>.rgba16f with the scene in linear light before all post effects
//              (1280 x 720 half floats, first row at the bottom), <name>.json with everything needed to build the scene again
//
// Without options it does both. The page is driven by hand, see webscene.mjs.
import fs from 'node:fs';
import zlib from 'node:zlib';
import { ensureServer, launch, openGame, ROOT } from './webscene.mjs';

const args = process.argv.slice(2);
const option = (name, fallback) => { const i = args.indexOf('--' + name); return i < 0 ? fallback : args[i + 1]; };
const out = option('out', '/tmp/echolot-b5/web');
const both = !args.includes('--numbers') && !args.includes('--views');
fs.mkdirSync(out, { recursive: true });

/** Scenes. Each is the body of an async function with E and g. */
const CHASE = `const f = g.get('flight'); f.cam = 'chase'; f.locked = true;`;
const VIEWS = {
  // Outside in orbit, day side
  orbit_front: `await E.cockpitOrbit(); ${CHASE} Object.assign(f.chase, { yaw: 2.5, pitch: 0.15, dist: 20 });`,
  orbit_back: `await E.cockpitOrbit(); ${CHASE} Object.assign(f.chase, { yaw: 0.6, pitch: 0.22, dist: 24 }); g.ship.gear = g.ship.gearTarget = 1;`,
  orbit_belly: `await E.cockpitOrbit(); ${CHASE} Object.assign(f.chase, { yaw: 2.0, pitch: -0.6, dist: 20 }); g.ship.gear = g.ship.gearTarget = 0.5;`,
  // Night side: the flood lamps on the fins
  orbit_night: `await E.cockpitOrbit(); E.ship(E.latLonToDir(8, 90), 4.12e5); ${CHASE} Object.assign(f.chase, { yaw: 0.8, pitch: 0.3, dist: 24 });`,
  // Landed on the Moon
  landed_sun: `await E.shipLanded(); ${CHASE} Object.assign(f.chase, { yaw: 2.4, pitch: 0.12, dist: 22 }); g.ship.hatch = g.ship.hatchTarget = 1;`,
  landed_shade: `await E.shipLanded(); ${CHASE} Object.assign(f.chase, { yaw: -0.7, pitch: 0.2, dist: 22 });`,
  landed_night: `await E.shipLanded(true); g.ship.lights = true; ${CHASE} Object.assign(f.chase, { yaw: 2.4, pitch: 0.2, dist: 24 });`,
  // Engines and dust
  plume_orbit: `await E.cockpitOrbit(); ${CHASE} Object.assign(f.chase, { yaw: 1.2, pitch: 0.1, dist: 34 }); E.hold = () => { g.ship.thrMain = 1; };`,
  dust_moon: `await E.cockpitMoon(7); ${CHASE} Object.assign(f.chase, { yaw: 2.4, pitch: 0.2, dist: 34 }); E.hold = () => { g.ship.thrLift = 0.6; };`,
  // Cockpit
  cockpit_orbit: `await E.cockpitOrbit();`,
  cockpit_moon: `await E.cockpitMoon();`,
  cockpit_night: `await E.cockpitOrbit(); E.ship(E.latLonToDir(8, 90), 4.12e5); g.get('flight').locked = true;`,
  cockpit_left: `await E.cockpitOrbit(); const f = g.get('flight'); f.freeLook = true; f.head.yaw = 1.0; f.head.pitch = -0.25;`,
  cockpit_down: `await E.cockpitOrbit(); const f = g.get('flight'); f.freeLook = true; f.head.yaw = -0.35; f.head.pitch = -0.6;`,
  cockpit_boot: `await E.cockpitOrbit(); g.get('shipView').power(0.5);`,
  cockpit_off: `await E.cockpitOrbit(); g.get('shipView').power(0);`,
};

/** Runs in the page: scenes that only the ship needs. */
function more() {
  const { g } = E;
  /** Stands beside the Daedalus station; with `night` the sun is 25 degrees below the horizon. */
  E.shipLanded = async (night = false) => {
    await E.cockpitMoon(12);
    const s = g.ship, f = g.get('flight');
    s.lights = false;
    if (night) E.sunFor(s.pos.clone().normalize(), -25);
    s.landed = true;
    const up = s.pos.clone().normalize();
    s.pos.addScaledVector(up, -Math.min(...s.feet.map((p) => g.terrain.altitude(p.clone().applyQuaternion(s.quat).add(s.pos)))));
    s.vel.set(0, 0, 0);
    f.locked = true;
    await E.settle();
    await E.run(90, 1 / 30, false);
  };
}

async function shoot(scene) {
  const { g } = E, P = g.pipeline;
  E.hold = null;
  g.settings.fov = 62;
  await new Function('E', 'g', `return (async () => { ${scene} })()`)(E, g);
  E.clock();
  g.get('ui').hud(false);
  if (E.hold) { const flight = g.get('flight'), was = flight.update; flight.update = function (dt) { was.call(this, dt); E.hold(); }; }
  P.resetExposure = true;
  await E.run(4);
  P.resetExposure = true;
  await E.run(110);
  const picture = E.grab(1 / 30), state = E.state();
  const half = new Uint16Array(P.w * P.h * 4);
  g.renderer.readRenderTargetPixels(P.main, 0, 0, P.w, P.h, half);
  const bytes = new Uint8Array(half.buffer);
  let text = '';
  for (let i = 0; i < bytes.length; i += 32768) text += String.fromCharCode.apply(null, bytes.subarray(i, i + 32768));
  const v = g.get('shipView');
  const sv = { sink: v.sink, comp: [...v.ext.comp], power: v.cockpit.power, felt: v.cockpit.felt.toArray(), systems: { ...v.systems, g: undefined }, env: { planetCos: g.env.planetCos } };
  return { ...picture, hdr: btoa(text), state, sv };
}

/** Everything that is a number and not a picture. */
async function numbers() {
  const { g, v3 } = E, view = g.get('shipView'), X = view.ext, s = g.ship, f = g.get('flight');
  const arr = (x) => x.toArray();
  const result = { anchors: {}, ports: {}, feet: s.feet.map(arr), footY: s.footY, eye: arr(f.eye) };
  for (const [k, p] of Object.entries(view.anchors)) result.anchors[k] = arr(p);
  for (const [k, p] of Object.entries(X.ports)) result.ports[k] = { pos: arr(p.pos), dir: arr(p.dir) };

  // Bones in ship axes, fine and coarse model
  await E.cockpitOrbit();
  f.locked = true;
  X.group.position.set(0, 0, 0);
  X.group.quaternion.identity();
  X.group.updateMatrixWorld(true);
  const place = v3(), turn = X.group.quaternion.clone(), size = v3();
  const bones = (set) => {
    set.root.updateMatrixWorld(true);
    const all = {};
    set.root.traverse((o) => { if (o.isBone) { o.matrixWorld.decompose(place, turn, size); all[o.name] = [...arr(place), turn.x, turn.y, turn.z, turn.w]; } });
    return all;
  };
  result.poses = [];
  for (const [gear, hatch, capsule] of [[0, 0, 0], [1, 0, 0], [0.13, 0.2, 0.5], [0.5, 0.5, 1], [0.77, 0.85, 0.25], [1, 1, 0]]) {
    X.comp.fill(0);
    X.tilt.forEach((q) => q.identity());
    if (hatch === 1) { X.comp.splice(0, 4, 0.1, -0.2, 0.3, 0.05); X.tilt[2].setFromAxisAngle(v3(1, 0, 0), 0.2); }
    X.pose(gear, hatch, capsule);
    X.apply();
    result.poses.push({ gear, hatch, capsule, comp: [...X.comp], tilt: X.tilt.map((q) => [q.x, q.y, q.z, q.w]), hi: bones(X.hi), lo: bones(X.lo) });
  }

  X.comp.fill(0);
  X.tilt.forEach((q) => q.identity());

  // Collider: size, sums of the corners and questions to it
  const body = [...g.get('eva').colliders].find((c) => c.surface === 'metal')?.mesh ?? g.get('eva').ship?.mesh ?? X.collider();
  const geometry = X.collider().geometry, P = geometry.attributes.position.array, I = geometry.index.array;
  const { MeshBVH } = await import('/node_modules/.vite/deps/three-mesh-bvh.js').catch(() => import('/@id/three-mesh-bvh'));
  const sums = [0, 0, 0], corners = [0, 0, 0];
  for (let i = 0; i < P.length; i++) sums[i % 3] += P[i];
  for (const i of I) for (let c = 0; c < 3; c++) corners[c] += P[i * 3 + c];
  const triangles = I.length / 3, vertices = P.length / 3, tree = new MeshBVH(geometry), points = [];
  window.__seed(99);
  for (let i = 0; i < 300; i++) {
    const p = v3((Math.random() - 0.5) * 12, -3.2 + Math.random() * 5.4, (Math.random() - 0.5) * 24), hit = tree.closestPointToPoint(p);
    points.push([...arr(p), ...arr(hit.point), hit.distance]);
  }
  result.collider = { vertices, triangles, sums, corners, points, registered: !!body };

  // Lamps in every situation the rules know. `state` holds what the rules look at.
  result.lamps = [];
  const lamp = async (name, scene, frames = 60) => {
    await scene();
    await E.run(frames, 1 / 30, false);
    result.lamps.push({ name, inside: f.cam === 'cockpit', power: view.pow, mast: X.mast, flood: X.flood, sink: view.sink, state: E.state() });
  };
  await lamp('orbit day, off', async () => { await E.cockpitOrbit(); s.lights = false; });
  await lamp('orbit day, on', async () => { s.lights = true; });
  await lamp('orbit night, outside', async () => { s.lights = false; E.ship(E.latLonToDir(8, 90), 4.12e5); f.cam = 'chase'; });
  await lamp('moon, cockpit, 45 m', async () => { await E.cockpitMoon(); });
  await lamp('moon, outside, 45 m', async () => { f.cam = 'chase'; });
  await lamp('landed, day, outside', async () => { await E.shipLanded(); f.cam = 'chase'; s.lights = true; });
  await lamp('landed, night, outside', async () => { await E.shipLanded(true); f.cam = 'chase'; s.lights = true; }, 200);
  await lamp('landed, night, cockpit', async () => { f.cam = 'cockpit'; });
  const eva = g.get('eva');
  const stand = (d) => { const up = s.pos.clone().normalize(), side = v3(-1, 0, 0).applyQuaternion(s.quat); eva.setPose(s.pos.clone().addScaledVector(side, d).addScaledVector(up, 1), 0); eva.lampAuto = false; };
  await lamp('on foot, night, near, helmet off', async () => { g.setMode('eva'); stand(12); eva.lamp = false; });
  await lamp('on foot, night, near, helmet on', async () => { eva.lamp = true; });
  await lamp('on foot, night, 75 m, helmet on', async () => { stand(75); });
  await lamp('on foot, night, 120 m, helmet on', async () => { stand(120); });
  g.setMode('flight');

  // Chase camera: a scripted flight in open space, everything the camera reads is recorded.
  await E.cockpitOrbit();
  f.cam = 'chase';
  f.locked = false;
  Object.assign(f.chase, { yaw: 0.6, pitch: 0.22, dist: 34 });
  g.time = 100;
  result.chase = [];
  for (let i = 0; i < 120; i++) {
    const I0 = g.input.virtual;
    I0.yaw = i > 20 && i < 60 ? 0.5 : 0;
    I0.pitch = i > 50 && i < 80 ? -0.4 : 0;
    I0.forward = i > 30 && i < 90 ? 1 : 0;
    f.chase.yaw = 0.6 + i * 0.01;
    await E.run(1, 1 / 30, false);
    result.chase.push({ frame: i, time: g.time, pos: arr(s.pos), quat: s.quat.toArray(), rate: arr(s.rate), accel: arr(f.accel), thrMain: s.thrMain, alt: s.alt, landed: s.landed, shakeOff: arr(f.shakeOff), chase: { ...f.chase }, sink: view.sink, view: { pos: arr(g.view.pos), quat: g.view.quat.toArray(), fov: g.view.fov, near: g.view.near, focus: arr(g.view.focus) } });
  }
  for (const k of ['yaw', 'pitch', 'forward']) delete g.input.virtual[k];

  // Suspension: the ship touches down; heights and normals under the feet are recorded, so no terrain is needed to repeat it
  await E.cockpitMoon(12);
  f.locked = true;
  const up = s.pos.clone().normalize(), foot = (p) => p.clone().applyQuaternion(s.quat).add(s.pos);
  s.pos.addScaledVector(up, -Math.min(...s.feet.map((p) => g.terrain.altitude(foot(p)))));
  s.vel.set(0, 0, 0);
  s.landed = true;
  const n = v3();
  result.suspension = { body: g.world.ref.id, pos: arr(s.pos), quat: s.quat.toArray(), gaps: s.feet.map((p) => g.terrain.altitude(foot(p))), normals: s.feet.map((p) => arr(g.terrain.normalAt(foot(p), 0.4, n))), touchdown: 1.4, frames: [] };
  g.events.emit('touchdown', { v: 1.4, hard: false });
  for (let i = 0; i < 90; i++) {
    await E.run(1, 1 / 30, false);
    result.suspension.frames.push({ sink: view.sink, comp: [...X.comp], tilt: X.tilt.map((q) => q.toArray()) });
  }
  return result;
}

const stopServer = await ensureServer(), browser = await launch();
let failed = false;
const page = async (name, work) => {
  const game = await openGame(browser, { threads: 3 });
  try {
    await game.page.evaluate(more);
    await work(game.page);
    for (const e of game.errors) console.log(`${name}: ${e}`);
  } catch (e) {
    failed = true;
    console.log(`${name}: FAILED ${e.message.slice(0, 900)}`);
  } finally { await game.close().catch(() => {}); }
};

if (both || args.includes('--numbers')) {
  await page('numbers', async (p) => {
    const r = await p.evaluate(numbers);
    fs.writeFileSync(ROOT + '/godot/goldens/shipview.json.gz', zlib.gzipSync(JSON.stringify(r), { level: 9 }));
    console.log(`numbers: ${Object.keys(r.ports).length} ports, collider ${r.collider.triangles} triangles, ${r.lamps.length} lamp situations`);
  });
}
if (both || args.includes('--views')) {
  const names = option('views', '') && !option('views', '').startsWith('--') ? option('views').split(',') : Object.keys(VIEWS);
  for (const name of names) {
    await page(name, async (p) => {
      const r = await p.evaluate(shoot, VIEWS[name]);
      fs.writeFileSync(`${out}/${name}.png`, Buffer.from(r.png, 'base64'));
      fs.writeFileSync(`${out}/${name}.rgba16f`, Buffer.from(r.hdr, 'base64'));
      fs.writeFileSync(`${out}/${name}.json`, JSON.stringify({ ...r.state, sv: r.sv, cost: r.cost }, null, 1));
      console.log(`${name}: ${r.cost.calls} calls, ${r.cost.triangles} triangles, exposure ${r.state.exposure.value.toPrecision(4)}`);
    });
  }
}
await browser.close();
stopServer();
process.exit(failed ? 1 : 0);
