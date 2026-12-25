// tiles.json.gz: terrain tiles, rock cells and far shadow maps, made by the message handler of the terrain worker
import fs from 'node:fs';
import { eastNorth, latLonToDir } from '../../../src/core/math';
import { cubeDir, dirToCube, HeightField, ROCK_CLASSES, ROCK_STRIDE, type HeightInit } from '../../../src/world/height';
import { LOOKS } from '../../../src/world/looks';
import { PLACES } from '../../../src/world/places';
import { NRM_N, POS_N, TILE_Q } from '../../../src/world/terrain.worker';
import { describeInit, heightInit, LANDABLE, v3, type Context, type Instance } from './common';

const LOWEST_SPACING = 0.3;
const NORMAL_STEP = 2; // every second normal in both directions
const ROCKS_KEPT = 40;

const worker = globalThis as any;
let answers: any[] = [];
worker.postMessage = (m: any) => answers.push(m);
function ask(message: any) {
  answers = [];
  worker.onmessage({ data: message });
  return answers[0];
}

export default async function (c: Context, me: Instance) {
  const bodies: any[] = [];
  for (const body of LANDABLE) {
    const init = await heightInit(body.id);
    me.run(() => bodies.push(exportBody(c, init)));
    if (body.id === 'moon' || body.id === 'mars') bodies.at(-1).shade = await shade(init);
  }
  c.write('tiles.json.gz', { tileQuads: TILE_Q, posN: POS_N, nrmN: NRM_N, normalStep: NORMAL_STEP, rockStride: ROCK_STRIDE, rockClasses: ROCK_CLASSES, bodies });
}

function target(init: HeightInit) {
  const place = PLACES.find((p) => p.body === init.id);
  if (place) return { name: place.id, lat: place.lat, lon: place.lon };
  if (init.sites[0]) return { name: init.sites[0].name, lat: init.sites[0].lat, lon: init.sites[0].lon };
  return { name: 'free', lat: 12, lon: 40 };
}

function exportBody(c: Context, init: HeightInit) {
  const field = new HeightField(init), at = target(init), dir = latLonToDir(at.lat, at.lon), cube = dirToCube(dir.x, dir.y, dir.z);
  // a call at the finest spacing clears what coarser calls leave behind in the module (see height.ts)
  const clear = () => field.height(dir.x, dir.y, dir.z, LOWEST_SPACING);
  ask({ t: 'init', init });

  const face = (init.R * Math.PI) / 2;
  const levelFor = (spacing: number) => Math.max(0, Math.round(Math.log2(face / (TILE_Q * 2) / spacing)));
  const cell = (level: number) => {
    const n = 1 << level, index = (u: number) => Math.min(n - 1, Math.floor(((u + 1) / 2) * n));
    return { ix: index(cube.u), iy: index(cube.v) };
  };
  const tiles = [['coarse', 3], ['middle', levelFor(12)], ['site', levelFor(0.5)]].map(([name, level]) => {
    const job = { t: 'tile', key: String(name), f: cube.f, level: Number(level), ...cell(Number(level)) };
    clear();
    const tile = ask(job);
    const carried = carriedOver(field, job, clear);
    if (carried.count) c.log(`${init.id} ${name} level ${level}: ${carried.count} of ${(NRM_N + 2) ** 2} heights depend on the sample before, up to ${carried.largest.toExponential(2)} m`);
    const normals: number[] = [];
    for (let b = 0; b < NRM_N; b += NORMAL_STEP) for (let a = 0; a < NRM_N; a += NORMAL_STEP) normals.push(...tile.nrm.subarray((b * NRM_N + a) * 4, (b * NRM_N + a) * 4 + 4));
    return {
      name, f: job.f, level: job.level, ix: job.ix, iy: job.iy, spacing: face / (1 << job.level) / (TILE_Q * 2),
      center: [tile.cx, tile.cy, tile.cz], hc: tile.hc, hmin: tile.hmin, hmax: tile.hmax, br: tile.br, box: tile.box, err: tile.err,
      // nine digits give back exactly the same 32-bit number
      pos: [...tile.pos].map((x: number) => Number(x.toPrecision(9))), nrmHalf: normals,
    };
  });

  const rocks = LOOKS[init.style].rocks!, variants = rockVariants(c, rocks.glb);
  let seed = 17;
  for (const ch of init.id) seed = (seed * 31 + ch.charCodeAt(0)) | 0;
  const cells = ROCK_CLASSES.map((size, cls) => {
    const level = Math.max(1, Math.round(Math.log2(face / size.cell)));
    const job = { t: 'rocks', key: String(cls), f: cube.f, level, ...cell(level), cls, k: rocks.k, exp: rocks.exp, clump: rocks.clump, variants, seed };
    clear();
    const data: Float64Array = ask(job).data;
    const sums = Array.from({ length: ROCK_STRIDE }, (_, k) => data.reduce((s, x, i) => (i % ROCK_STRIDE === k ? s + x : s), 0));
    const { t, key, ...rest } = job;
    return { job: rest, count: data.length / ROCK_STRIDE, sums, first: Array.from({ length: Math.min(ROCKS_KEPT, data.length / ROCK_STRIDE) }, (_, i) => [...data.subarray(i * ROCK_STRIDE, (i + 1) * ROCK_STRIDE)]) };
  });
  clear();
  return { id: init.id, init: describeInit(init), at, tiles, rocks: cells };
}

/** Compares the order of the worker (row by row) with independent calls. */
function carriedOver(field: HeightField, j: { f: number; level: number; ix: number; iy: number }, clear: () => void) {
  const size = 2 / (1 << j.level), spacing = (((size * Math.PI) / 4) * field.R) / (TILE_Q * 2), n = NRM_N + 2, d = [0, 0, 0];
  const each = (f: (i: number) => void) => {
    for (let b = 0; b < n; b++) for (let a = 0; a < n; a++) {
      cubeDir(j.f, -1 + j.ix * size + (size * (a - 1)) / (NRM_N - 1), -1 + j.iy * size + (size * (b - 1)) / (NRM_N - 1), d);
      f(b * n + a);
    }
  };
  const inOrder: number[] = [];
  clear();
  each(() => inOrder.push(field.height(d[0], d[1], d[2], spacing)));
  let count = 0, largest = 0;
  each((i) => {
    clear();
    const e = Math.abs(field.height(d[0], d[1], d[2], spacing) - inOrder[i]);
    if (e > 0) count++;
    largest = Math.max(largest, e);
  });
  return { count, largest };
}

/** Rocks.load counts the meshes that are not the coarse version. */
function rockVariants(c: Context, glb: string) {
  const file = fs.readFileSync(`${c.home}/public/assets/${glb}`), json = JSON.parse(file.subarray(20, 20 + file.readUInt32LE(12)).toString('utf8'));
  return json.nodes.filter((n: any) => n.mesh !== undefined && !/lod1/.test(n.name ?? '') && !/lod1/.test(json.meshes[n.mesh].name ?? '')).length;
}

/** Two shadow maps, coarse then fine: the finer one asks the coarser one at its border. */
async function shade(init: HeightInit) {
  const at = target(init), up = latLonToDir(at.lat, at.lon), { east, north } = eastNorth(up);
  const sun = up.clone().multiplyScalar(Math.sin(0.15)).addScaledVector(east, Math.cos(0.15) * 0.8).addScaledVector(north, Math.cos(0.15) * 0.6).normalize();
  const maps = [];
  for (const [k, half] of [[2, 40000], [1, 9000]]) {
    const job = { t: 'shade', k, id: k, n: 48, half, u: v3(up), e: v3(east), nn: v3(north), sun: v3(sun) };
    ask(job);
    while (!answers.length) await new Promise((r) => setImmediate(r));
    const { t, ...rest } = job;
    maps.push({ job: rest, data: [...answers[0].data].map((x: number) => Number(x.toPrecision(9))) });
  }
  return maps;
}
