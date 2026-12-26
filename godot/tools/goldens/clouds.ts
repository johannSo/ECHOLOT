// clouds.json.gz: the processor side of render/clouds.ts (density, streaks of Venus, light inside the clouds, lightning, every
// number the shaders get) and of entities/cloudlife.ts (gusts, threads, herd). creatures.json.gz: meshes and poses of the animals.
// The tests cannot read WebP, so most of it uses tiles made up here (tile); "real" holds densities with the pictures of the game.
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { Matrix4, PerspectiveCamera, Quaternion, SpotLight, Texture, Vector3, type BufferGeometry, type InstancedMesh, type Mesh } from 'three';
import { latLonToDir } from '../../../src/core/math';
import { CloudLife } from '../../../src/entities/cloudlife';
import { JupFloater } from '../../../src/entities/creatures/jup_floater';
import { pulse, beatPhase } from '../../../src/entities/creatures/rhythm';
import { VenusFilament } from '../../../src/entities/creatures/venus_filament';
import { CloudSystem, VOL } from '../../../src/render/clouds';
import { U } from '../../../src/render/shared';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

const WORLDS = ['jupiter', 'saturn', 'uranus', 'neptune', 'venus'];
const HOME = process.cwd();

interface Pixels { data: Uint8Array; width: number }
let tiles: { turb: Pixels; clouds: Pixels };

export default async function (c: Context, me: Instance) {
  Object.assign(globalThis, {
    OffscreenCanvas: class {
      private image!: Pixels;
      getContext() { return { drawImage: (image: Pixels) => { this.image = image; }, getImageData: () => ({ data: this.image.data }) }; }
    },
    document: { createElementNS: () => picture() },
  });
  const part = async <T>(seed: number, name: string, ...args: unknown[]): Promise<T> => {
    const instance = await c.fresh({ seed });
    return instance.run(() => instance.module[name](...args)) as Promise<T>;
  };
  c.write('clouds.json.gz', {
    looks: VOL,
    ...(await part<object>(12345, 'fields')),
    real: await part(12345, 'photographed'),
    late: await part(12345, 'late'),
    storm: await part(12345, 'storm'),
    herd: await part(12345, 'herd', c.macro),
    threads: await part(12345, 'threads', c.macro),
  });
  c.write('creatures.json.gz', await part(12345, 'creatures'));
  void me;
}

// ---- Tiles ----
/** An element that has "loaded" as soon as it gets an address. */
function picture() {
  const on: Record<string, (e: unknown) => void> = {}, image = {
    addEventListener: (name: string, f: (e: unknown) => void) => { on[name] = f; },
    removeEventListener() {},
    set src(_: string) { queueMicrotask(() => on.load?.call(image, {})); },
  };
  return image;
}

/** Random numbers on a grid with straight lines in between, whole numbers only: CloudTests.Tile makes the same. */
function tile(seed: number, n: number, rows: number): Pixels {
  let a = seed >>> 0;
  const random = () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return (t ^ (t >>> 14)) >>> 24;
  };
  const cells = 32, k = n / cells, data = new Uint8Array(n * rows * 4);
  const grid = Array.from({ length: cells * cells * 3 }, random);
  for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) for (let ch = 0; ch < 3; ch++) {
    const i = Math.floor(x / k), j = Math.floor(y / k), fx = x % k, fy = y % k, at = (p: number, q: number) => grid[((q % cells) * cells + (p % cells)) * 3 + ch];
    const v = Math.floor((at(i, j) * (k - fx) * (k - fy) + at(i + 1, j) * fx * (k - fy) + at(i, j + 1) * (k - fx) * fy + at(i + 1, j + 1) * fx * fy) / (k * k));
    // Clouds come as three grey pictures one below the other.
    if (rows > n) data[((y + ch * n) * n + x) * 4] = v;
    else data[(y * n + x) * 4 + ch] = v;
  }
  return { data, width: n };
}

async function real() {
  const { default: sharp } = await import('sharp'), read = async (name: string) => {
    const { data, info } = await sharp(path.join(HOME, 'public/assets/gas', name)).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    return { data: new Uint8Array(data), width: info.width, height: info.height };
  };
  const turb = await read('turb.webp'), row = turb.width * 4, flipped = new Uint8Array(turb.data.length);
  // The game shows it upside down (flipY).
  for (let y = 0; y < turb.height; y++) flipped.set(turb.data.subarray(y * row, (y + 1) * row), (turb.height - 1 - y) * row);
  return { turb: { data: flipped, width: turb.width }, clouds: await read('clouds.webp') };
}

const assets = {
  base: '/assets/',
  texture: async (name: string) => (name.includes('turb') ? { image: tiles.turb } : { image: tiles.clouds, dispose() {} }),
  gunzip: async (name: string) => {
    const raw = zlib.gunzipSync(fs.readFileSync(path.join(HOME, 'public/assets', name)));
    return raw.buffer.slice(raw.byteOffset, raw.byteOffset + raw.byteLength);
  },
};

// ---- As much of a game as the clouds ask for ----
interface Drawn { name: string; u: Record<string, any> }
async function make(id: string) {
  tiles ??= { turb: tile(1, 1024, 1024), clouds: tile(2, 1024, 3072) };
  const world = new World(), views: Record<string, any> = {}, systems: Record<string, any> = {}, events: unknown[] = [];
  world.setRef(id);
  world.update(0);
  for (const w of WORLDS) views[w] = { map: { image: { width: w === 'jupiter' ? 8192 : 2048 } }, globe: { mesh: { userData: {} } } };
  systems.gas = { views };
  systems.flight = { cam: 'cockpit', shake: 0 };
  const lamp = new SpotLight();
  lamp.intensity = 0;
  const g = {
    world, assets, mode: 'flight', time: 0, settings: { quality: 'mittel' }, shadows: { lights: [] }, lamps: [lamp],
    scene: { add() {} }, camera: new PerspectiveCamera(60, 16 / 9, 0.05, 1e7), renderer: { compileAsync: async () => {} },
    view: { pos: new Vector3(), quat: new Quaternion() },
    ship: { pos: new Vector3(), vel: new Vector3(), quat: new Quaternion(), rate: new Vector3(), alt: 0, speed: 0, landed: false, warnings: [] as string[] },
    events: { emit: (name: string, data: unknown) => events.push({ name, data }) },
    get: (name: string) => systems[name],
    altitude: (p: Vector3) => p.length() - g.ellR(p),
    // Game.ellR in src/core/game.ts
    ellR: (p: Vector3) => {
      const b = world.ref;
      if (!b.flat) return b.R;
      const s = p.y / p.length(), q = 1 - b.flat;
      return b.R / Math.sqrt(1 + s * s * (1 / (q * q) - 1));
    },
    pipeline: { passes: [], w: 1280, h: 720, exposureBias: 1, invProjRot: new Matrix4(), draw: (m: any) => drawn.push({ name: names.get(m) ?? '', u: m.uniforms }) },
  } as any;
  const drawn: Drawn[] = [], names = { get: (m: any) => Object.entries(clouds.m).find(([, x]) => x === m)?.[0] };
  const clouds = new CloudSystem(g) as any;
  systems.clouds = clouds;
  clouds.load();
  while (!clouds.cC) await new Promise((r) => setImmediate(r));
  return { g, world, clouds, systems, events, drawn, views };
}

/** A direction and its frame: up, along the ground towards an angle. */
function look(dir: Vector3, angle: number, pitch = 0) {
  const east = new Vector3(dir.z, 0, -dir.x).normalize(), north = new Vector3().crossVectors(dir, east);
  const f = east.multiplyScalar(Math.cos(angle)).addScaledVector(north, Math.sin(angle)).multiplyScalar(Math.cos(pitch)).addScaledVector(dir, Math.sin(pitch));
  return new Quaternion().setFromRotationMatrix(new Matrix4().lookAt(new Vector3(), f, dir));
}

const mulberry = (seed: number) => () => {
  seed = (seed + 0x6d2b79f5) | 0;
  let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
};

// ---- Density and streaks ----
async function densities(random: () => number, perWorld: number) {
  const density: unknown[] = [];
  for (const id of WORLDS) {
    const { g, clouds } = await make(id), V = VOL[id];
    for (let i = 0; i < perWorld; i++) {
      const dir = latLonToDir(-80 + 160 * random(), 360 * random());
      const p = dir.clone().multiplyScalar(1e8), h = V.floor - 8e3 + (V.top - V.floor + 11e3) * random();
      p.setLength(g.ellR(p) + h);
      U.uTime.value = 9000 * random();
      clouds.wind = 1e5 * random();
      clouds.clearing.r = id === 'jupiter' && i % 4 === 0 ? 11000 : 0;
      clouds.clearing.pos.copy(p).add(new Vector3(random() - 0.5, random() - 0.5, random() - 0.5).multiplyScalar(4e4));
      density.push({ id, p: v3(p), h, time: U.uTime.value, wind: clouds.wind, r: clouds.clearing.r, at: v3(clouds.clearing.pos), d: clouds.density(p) });
    }
  }
  return density;
}

/** With the pictures of the game: loadTiles keeps the first ones it gets, so this needs a copy of the game for itself. */
export async function photographed() {
  tiles = await real();
  return densities(mulberry(78), 40);
}

export async function fields() {
  const random = mulberry(77), density = await densities(random, 100);
  const { clouds } = await make('venus'), S = clouds.venusStreaks, streaks: unknown[] = [];
  for (let i = 0; i < 30; i++) {
    const p = latLonToDir(-70 + 140 * random(), 360 * random()).multiplyScalar(BODY.venus.R + 53200 + 2000 * (random() - 0.5));
    const near: Vector3[] = S.nearest(p), metres = 6000 * (random() - 0.5), along = S.along(near[0], metres), beside = near[0].clone().add(new Vector3(random() - 0.5, random() - 0.5, random() - 0.5).multiplyScalar(1500));
    streaks.push({ p: v3(p), near: near.map(v3), metres, along: v3(along), beside: v3(beside), strength: [p, near[0], beside, along].map((q) => S.strength(q)), density: clouds.density(beside) });
  }
  return { density, streaks };
}

// ---- What late and render hand over ----
const colour = (c: any) => [c.r, c.g, c.b];
const plain = (v: any): any => (v == null || typeof v === 'number' ? v : Array.isArray(v) ? v.map(plain) : v.isTexture || v instanceof Texture ? undefined : v.toArray ? v.toArray() : undefined);

function light(id: string, sun: Vector3, strength: number) {
  const raw = [strength, strength * 0.985, strength * 0.955];
  U.uSunDir.value.copy(sun);
  U.uSunRaw.value.setRGB(raw[0], raw[1], raw[2]);
  U.uSunColor.value.setRGB(raw[0] * 0.8, raw[1] * 0.75, raw[2] * 0.6);
  U.uAmbSky.value.setRGB(strength * 0.02, strength * 0.03, strength * 0.04);
  U.uAmbGround.value.setRGB(strength * 0.05, strength * 0.04, strength * 0.03);
}

export async function late() {
  const runs: unknown[] = [];
  const cases: { id: string; quality?: string; mode?: string; sun?: number; fov?: number; alts: number[]; dt?: number }[] = [
    { id: 'jupiter', alts: [2e6, 5e5, 3e5, 1.5e5, 7e4, 5e4, 3e4, 8e3, 0, -1.2e4, -2.4e4, 6e4, 7e5] },
    { id: 'jupiter', quality: 'hoch', sun: 100, fov: 40, alts: [3e5, 2e4, -5e3] },
    { id: 'jupiter', quality: 'niedrig', mode: 'eva', sun: 88, alts: [4e4, 1e3] },
    { id: 'saturn', sun: 60, alts: [3e5, 5e4, 1e4, -2e4] },
    { id: 'uranus', sun: 20, alts: [2e5, 2e4, -1e4] },
    { id: 'neptune', quality: 'hoch', sun: 95, alts: [2e5, 4e4, -8e3] },
    { id: 'venus', sun: 40, alts: [3e5, 1.2e5, 8e4, 6.6e4, 5.6e4, 5.3e4, 4.9e4] },
    { id: 'venus', quality: 'niedrig', sun: 93, alts: [9e4, 5.2e4] },
    { id: 'venus', mode: 'menu', alts: [6e4] },
    { id: 'earth', alts: [4e5, 1.4e5, 2e8], dt: 0.4 },
    { id: 'moon', alts: [1e4] },
  ];
  for (const { id, quality = 'mittel', mode = 'flight', sun = 35, fov = 60, alts, dt = 0.05 } of cases) {
    const { g, world, clouds, drawn, events, views } = await make(id), dir = latLonToDir(12, 40), rows: unknown[] = [];
    g.settings.quality = quality;
    g.mode = mode;
    g.camera.fov = fov;
    g.camera.updateProjectionMatrix();
    if (id === 'jupiter') {
      clouds.clearing.r = 9000;
      clouds.clearing.pos.copy(dir).multiplyScalar(BODY.jupiter.R + 4e3);
    }
    clouds.drawOverlay = (_p: unknown, _d: unknown, _t: unknown, sig: number) => drawn.push({ name: 'over', u: { uSig: { value: sig }, uFarZ: { value: clouds.overlayZ } } });
    // The sun so many degrees from the zenith
    const zenith = dir.clone(), toSun = zenith.clone().applyAxisAngle(new Vector3(0.3, 0.8, -0.2).normalize().cross(zenith).normalize(), (sun * Math.PI) / 180);
    let step = 0;
    for (const alt of alts) for (let i = 0; i < 3; i++, step++) {
      const p = dir.clone().multiplyScalar(1e8);
      p.setLength(g.ellR(p) + alt + i * 2).addScaledVector(new Vector3(-dir.z, 0, dir.x), step * 40);
      world.camera.copy(p);
      g.view.pos.copy(p);
      g.view.quat.copy(look(p.clone().normalize(), 0.4 + step * 0.01, -0.1));
      g.camera.quaternion.copy(g.view.quat);
      g.camera.updateMatrixWorld(true);
      U.uTime.value = 100 + step * dt;
      light(id, toSun, 0.4);
      drawn.length = 0;
      clouds.late(dt);
      if (clouds.enabled) clouds.render(g.pipeline, new Texture(), new Texture(), null);
      const f = clouds.flurry;
      rows.push({
        p: v3(p), quat: q4(g.view.quat), sunDir: v3(toSun), time: U.uTime.value, dt,
        bias: g.pipeline.exposureBias, id: clouds.id, enabled: clouds.enabled, fade: clouds.fade, here: clouds.here, visibility: clouds.visibility, streakHere: clouds.streakHere,
        hide: views[id]?.globe.mesh.userData.hide ?? null, wind: clouds.wind, sun: v3(clouds.sun), sky: v3(clouds.sky), up: v3(clouds.up), east: v3(clouds.east), north: v3(clouds.north),
        light: [U.uSunColor, U.uAmbSky, U.uAmbGround].map((u) => colour(u.value)),
        flurry: f.mesh.visible ? { uOff: v3(f.u.uOff.value), uVel: v3(f.u.uVel.value), uK: f.u.uK.value, uCol: colour(f.u.uCol.value) } : null,
        warmth: clouds.warm, size: clouds.cur ? [clouds.cur.width, clouds.cur.height, clouds.hist[0].width, clouds.hist[0].height] : null,
        passes: drawn.map(({ name, u }) => ({ name, ...Object.fromEntries(Object.entries(u).filter(([k, x]) => k !== 'uInvProjRot' && plain(x.value) !== undefined && plain(x.value) !== null).map(([k, x]) => [k, plain(x.value)])) })),
      });
    }
    runs.push({ id, quality, mode, fov, storm: clouds.storm, defines: Object.entries(clouds.m).filter(([k]) => k.startsWith('march')).map(([, m]: any) => m.defines), rows, events: [...events] });
  }
  return runs;
}

/** Lightning by night on two worlds and by day on one. */
export async function storm() {
  const runs: unknown[] = [];
  for (const [id, sun, storm] of [['jupiter', 130, 1], ['saturn', 110, 2.5], ['jupiter', 30, 1]] as const) {
    const { g, world, clouds, events } = await make(id), dir = latLonToDir(-8, 200), rows: unknown[] = [];
    const p = dir.clone().multiplyScalar(1e8);
    p.setLength(g.ellR(p) + 9e3);
    world.camera.copy(p);
    g.view.pos.copy(p);
    g.view.quat.copy(look(dir, 1.1));
    const toSun = dir.clone().applyAxisAngle(new Vector3(0, 1, 0), (sun * Math.PI) / 180);
    clouds.storm = storm;
    U.uTime.value = 50;
    for (let i = 0; i < 900; i++) {
      light(id, toSun, 0.4);
      clouds.late(0.05);
      if (i % 9 === 0) rows.push(clouds.flashes.map((f: any) => [f.w, f.t, f.amp, f.seed, ...v3(f.pos)]));
    }
    runs.push({ id, storm, p: v3(p), quat: q4(g.view.quat), sunDir: v3(toSun), rows, events });
  }
  return runs;
}

// ---- Life ----
async function living(id: string, lat: number, lon: number, alt: number, heading: number) {
  const made = await make(id), { g, systems } = made, points: any[] = [];
  systems.scan = { add: (p: any) => points.push(p) };
  const life = new CloudLife(g) as any;
  systems.cloudlife = life;
  life.init();
  const dir = latLonToDir(lat, lon), s = g.ship, toSun = dir.clone().applyAxisAngle(new Vector3(0, 1, 0), 0.7);
  s.pos.copy(dir).multiplyScalar(1e8);
  s.pos.setLength(g.ellR(s.pos) + alt);
  s.quat.copy(look(dir, heading));
  const step = (dt: number) => {
    g.time += dt;
    s.warnings.length = 0;
    systems.flight.shake = 0;
    s.pos.addScaledVector(s.vel, dt);
    s.alt = g.altitude(s.pos);
    s.speed = s.vel.length();
    g.view.pos.copy(s.pos);
    g.view.quat.copy(s.quat);
    light(id, toSun, 0.4);
    U.uTime.value = 20 + g.time;
    life.update(dt);
    made.world.camera.copy(g.view.pos);
    made.clouds.late(dt);
    life.late(dt);
  };
  return { ...made, life, points, step, start: { p: v3(s.pos), quat: q4(s.quat), sunDir: v3(toSun) } };
}

const context = (c: any) => ({ time: c.time, pulse: c.pulse, beatPhase: c.beatPhase, playerPos: v3(c.playerPos), mood: c.mood ?? null });

export async function herd(macro: () => Promise<void>) {
  const { g, clouds, life, step, start, systems } = await living('jupiter', 7, 20, 9000, 0.6), H = life.jupiter, s = g.ship, rows: unknown[] = [], none = [H.anchor('schweber')];
  H.api.begin();
  step(0.05);
  while (!H.ready) await macro();
  const herd = () => H.c.herd;
  const note = (i: number) => rows.push({
    i, ship: v3(s.pos), vel: v3(s.vel), rate: v3(s.rate), shake: systems.flight.shake, gust: life.gust, stress: life.stress, warnings: [...s.warnings], placed: H.placed, ...(H.c && H.placed ? {
      pos: v3(H.pos), quat: q4(H.quat), distance: H.distance, synced: H.synced, clearing: [clouds.clearing.r, ...v3(clouds.clearing.pos)], overlayZ: clouds.overlayZ,
      herd: [0, 1, 6, 15].map((k) => [...v3(herd()[k].position), herd()[k].delay]), push: v3(H.push[0]),
      anchors: ['schweber', 'schweber_ziel', 'schweber_2', 'schweber_klein', 'nichts'].map((n) => { const a = H.anchor(n); return a ? v3(a) : null; }),
      object: [...v3(H.c.object.position), ...q4(H.c.object.quaternion)], ctx: context(H.ctx), u: { uBeat: H.c.u.uBeat.value, uVoice: H.c.u.uVoice.value }, counts: [H.c.hi.count, H.c.lo.count],
    } : {}),
  });
  const heading = new Vector3();
  for (let i = 0; i < 1500; i++) {
    // To the largest animal, against its skin, on to the others; then far away, so that the herd moves.
    const a = i < 900 ? H.anchor('schweber') : null;
    if (a) heading.copy(a).sub(s.pos).normalize();
    if (i % 10 === 0 && i < 900) s.vel.copy(heading).multiplyScalar(i < 500 ? 290 : 60);
    if (i === 600) H.api.sync();
    if (i === 900) H.api.end();
    if (i === 1000) {
      const up = s.pos.clone().normalize();
      s.pos.addScaledVector(new Vector3(up.z, 0, -up.x), 3.2e4);
      s.pos.setLength(g.ellR(s.pos) + 1.2e4);
    }
    if (i === 1200) s.pos.setLength(g.ellR(s.pos) - 1.75e4);
    if (i === 1200 || i === 1400) s.vel.set(0, 0, 0);
    if (i === 1400) s.pos.setLength(g.ellR(s.pos) + 7e5);
    step(0.05);
    if (i % 25 === 0 || i === 1001) note(i);
  }
  return { start, none, rows };
}

export async function threads(macro: () => Promise<void>) {
  const { g, clouds, life, step, start, points, systems } = await living('venus', -20, 30, 53200, 0.2), s = g.ship, rows: unknown[] = [];
  const target = clouds.venusStreaks.nearest(s.pos)[0].clone();
  // The first step switches the clouds on, the second one loads.
  step(0.05);
  step(0.05);
  while (!life.fil) await macro();
  for (let i = 0; i < 900; i++) {
    if (i % 20 === 0) s.vel.copy(target).sub(s.pos).normalize().multiplyScalar(i < 500 ? 260 : i < 700 ? 25 : 900);
    if (i === 300) systems.flight.cam = 'chase';
    if (i === 450) systems.flight.cam = 'cockpit';
    if (i === 700) s.pos.setLength(BODY.venus.R + 4.8e4);
    if (i === 800) s.pos.setLength(BODY.venus.R + 1.4e5);
    step(0.05);
    const f = life.fil, w = points[0].pos();
    if (i % 20 === 0) rows.push({
      i, ship: v3(s.pos), vel: v3(s.vel), rate: v3(s.rate), shake: systems.flight.shake, gust: life.gust, stress: life.stress, warnings: [...s.warnings], threads: life.threads, streak: clouds.streakHere, overlayZ: clouds.overlayZ, scan: w ? v3(w) : null, enabled: points[0].enabled(),
      ...(f ? { visible: f.object.visible, object: [...v3(f.object.position), ...q4(f.object.quaternion)], flow: v3(life.flow), amount: f.amount, near: f.u.uNear.value, droplets: f.meshes[1].visible, extinction: v3(life.haze.extinction), inscatter: colour(life.haze.inscatter), ctx: context(life.ctx), drift: v3(f.u.uDrift.value), player: v3(f.u.uP.value) } : { visible: null }),
    });
  }
  const { id, label, log, life: alive, radius, range } = points[0];
  return { start, target: v3(target), point: { id, label, log, life: alive, radius, range }, rows };
}

// ---- Meshes and poses ----
const hash = (values: ArrayLike<number>) => {
  const bytes = new Uint8Array((values as any).buffer, (values as any).byteOffset, (values as any).byteLength);
  let h = 0x811c9dc5;
  for (const b of bytes) h = Math.imul(h ^ b, 0x01000193) >>> 0;
  return h;
};

function mesh(g: BufferGeometry) {
  const attributes = Object.fromEntries(Object.entries(g.attributes).map(([name, a]) => {
    const values = a.array as Float32Array, size = a.itemSize, step = Math.max(1, Math.floor(a.count / 40)), samples = [];
    for (let i = 0; i < a.count; i += step) samples.push([i, ...values.slice(i * size, i * size + size)]);
    return [name, { count: a.count, size, sum: values.reduce((s, x) => s + Math.abs(x), 0), samples }];
  }));
  return { attributes, groups: g.groups, indices: g.index?.count ?? 0, indexHash: g.index ? hash(Uint32Array.from(g.index.array)) : 0 };
}

export async function creatures() {
  const threads = [[1700, 26, 28, 700], [800, 26, 28, 700]].map(([count, box, tangles, droplets]) => {
    const f = new VenusFilament(new Texture(), { count, box, tangles, droplets, wind: new Vector3(0.7, 0.05, 0.25) }) as any;
    return { count, box, tangles, droplets, meshes: f.meshes.map((m: Mesh) => mesh(m.geometry)) };
  });
  const { g } = await make('jupiter'), life = new CloudLife(g) as any;
  await life.jupiter.load();
  const c = life.jupiter.c, rows: unknown[] = [], names = ['hi', 'lo', 'arms'];
  for (const [time, x, y, z, mood] of [[0, 0, 0, 7000, 'calm'], [11.3, 60, -40, 300, 'answer'], [47.9, 380, 200, -300, 'calm'], [312.6, 1250, -300, -900, 'silent'], [900.1, -3000, 0, -6500, 'answer']] as const) {
    c.update(0.05, { time, pulse: pulse(time), beatPhase: beatPhase(time), playerPos: new Vector3(x, y, z), lampPos: new Vector3(), lampDir: new Vector3(), lampOn: false, mood });
    rows.push({ time, player: [x, y, z], mood, u: { uTime: c.u.uTime.value, uBeat: c.u.uBeat.value, uVoice: c.u.uVoice.value }, meshes: names.map((n) => {
      const m = c[n] as InstancedMesh;
      return { count: m.count, visible: m.visible, radius: (m as any).boundingSphere.radius, matrices: [...m.instanceMatrix.array.slice(0, m.count * 16)], inst: [...(m.geometry.getAttribute('aInst').array as Float32Array).slice(0, m.count * 4)] };
    }) });
  }
  const free = await JupFloater.load('/', undefined, { seed: 4, count: 7, sinkers: 40 }) as any;
  return {
    threads,
    herd: c.herd.map((h: any) => ({ position: v3(h.position), diameter: h.diameter, yaw: h.yaw, seed: h.seed, ribs: h.ribs, delay: h.delay, age: h.age })),
    free: free.herd.map((h: any) => ({ position: v3(h.position), diameter: h.diameter, yaw: h.yaw, seed: h.seed, ribs: h.ribs, delay: h.delay, age: h.age })),
    meshes: Object.fromEntries([...names, 'sink'].map((n) => [n, mesh((c[n] as Mesh).geometry)])),
    rows,
  };
}
