// bodies.json.gz: the processor side of render/gas.ts, rings.ts, aurora.ts, globe.ts and ring.ts (looks, structure field, fade
// into the volume, ring profiles, meshes, dust ring under a hammer)
import zlib from 'node:zlib';
import { DataUtils, Vector2, Vector3, type BufferGeometry, type Mesh } from 'three';
import { latLonToDir } from '../../../src/core/math';
import { Aurora } from '../../../src/render/aurora';
import { CloudSystem } from '../../../src/render/clouds';
import { DECK, GAS, GasView } from '../../../src/render/gas';
import { Globe } from '../../../src/render/globe';
import { DustRing } from '../../../src/render/ring';
import { jupiterRings, neptuneRings, Rings, saturnProfile, uranusRings, type RingProfile } from '../../../src/render/rings';
import { U } from '../../../src/render/shared';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

export default async function (c: Context, me: Instance) {
  // The browser reads the picture of the rings through a canvas; here its true values are used.
  Object.assign(globalThis, {
    createImageBitmap: async (blob: Blob) => readPng(new Uint8Array(await blob.arrayBuffer())),
    OffscreenCanvas: class {
      private image!: Pixels;
      getContext() { return { drawImage: (image: Pixels) => { this.image = image; }, getImageData: () => ({ data: this.image.data }) }; }
    },
  });
  const saturn = await me.run(() => saturnProfile({ base: '/assets/' } as any));
  me.run(() => {
    const profiles = { saturn, uranus: uranusRings(), neptune: neptuneRings(), jupiter: jupiterRings() };
    c.write('bodies.json.gz', {
      looks: GAS,
      deck: DECK,
      field: field(c.rng(11)),
      views: views(),
      rings: Object.entries(profiles).map(([id, p]) => ring(id, p)),
      ringMesh: mesh((new Rings(BODY.saturn, saturn).group.children[0] as Mesh).geometry),
      globeMesh: mesh(new Globe(BODY.earth, 1, '', {}).mesh.geometry),
      aurora: aurora(),
      dust: dust(),
    });
  });
}

// ---- Meshes ----
const hash = (values: ArrayLike<number>) => {
  const bytes = new Uint8Array((values as any).buffer, (values as any).byteOffset, (values as any).byteLength);
  let h = 0x811c9dc5;
  for (const b of bytes) h = Math.imul(h ^ b, 0x01000193) >>> 0;
  return h;
};

/** Every attribute with all its numbers would be megabytes: counts, sums, some points and all indices as a hash. */
function mesh(g: BufferGeometry) {
  const attributes = Object.fromEntries(Object.entries(g.attributes).map(([name, a]) => {
    const values = a.array as Float32Array, size = a.itemSize, step = Math.max(1, Math.floor(a.count / 60));
    const samples = [];
    for (let i = 0; i < a.count; i += step) samples.push([i, ...values.slice(i * size, i * size + size)]);
    return [name, { count: a.count, size, sum: values.reduce((s, x) => s + Math.abs(x), 0), samples }];
  }));
  return { attributes, indices: g.index!.count, indexHash: hash(Uint32Array.from(g.index!.array)) };
}

// ---- Gas ----
/** Coordinates of the tiles of structure: the copy on the processor in clouds.ts, which has the last two of the three scales. */
function field(random: () => number) {
  const clouds = Object.create(CloudSystem.prototype) as any;
  return Object.keys(GAS).flatMap((id) => Array.from({ length: 12 }, () => {
    const u = random(), v = random(), time = random() * 9000, brightness = random();
    U.uTime.value = time;
    clouds.Lum = brightness;
    const shift = clouds.gasShift(id, v, brightness * 2, new Vector2());
    const q1 = clouds.tileQ(id, { u, v }, 1, new Vector3()), q2 = clouds.tileQ(id, { u, v }, 2, new Vector3());
    return { id, u, v, time, brightness, shift: [shift.x, shift.y], q1: [q1.x, q1.y], q2: [q2.x, q2.y] };
  }));
}

/** What GasView.update hands to its shader at several heights. */
function views() {
  const rows: unknown[] = [];
  for (const id of Object.keys(GAS)) {
    const world = new World(), body = BODY[id], hR = body.atmo!.hR, strength = { value: 1 };
    world.setRef(id);
    const atmos = { body, set strength(k: number) { strength.value = k; } };
    const g = { world, atmos, assets: null, pipeline: { sceneGain: 1 }, get: () => null } as any, view = new GasView(g, id), u = view.globe.u;
    for (const [height, days, gain, time] of [[3e8, 0, 1, 100], [600 * hR, 1.7, 1, 4000], [400 * hR, 3.1, 40, 7000], [300 * hR, 8.3, 1, 9000], [150 * hR, 20, 3, 0], [1000, 33, 1, 77]]) {
      world.jd = 2480825.26 + days;
      world.camera.copy(latLonToDir(17, 40)).multiplyScalar(body.R + (DECK[id] ?? 0) + height);
      world.update(0);
      g.pipeline.sceneGain = gain;
      U.uTime.value = time;
      strength.value = 1;
      view.update(world);
      rows.push({
        id, days, camera: v3(world.camera), gain, time, visible: view.globe.mesh.visible, h: view.globe.h, strength: strength.value, uAir: u.uAir.value, uRayT: v3(u.uRayT.value), uNight: u.uNight.value,
        uT: u.uT.value, moons: u.uMoons.value.map((m: any) => [m.x, m.y, m.z, m.w]),
      });
    }
  }
  return rows;
}

// ---- Rings ----
function ring(id: string, p: RingProfile) {
  const half = (p.tex.image as any).data as Uint16Array, samples = [];
  for (let i = 0; i < p.n; i += 7) samples.push([i, half[i * 4], half[i * 4 + 1], half[i * 4 + 2], half[i * 4 + 3]]);
  const rings = new Rings(BODY[id], p), depth = [];
  for (let k = -2; k < 60; k++) {
    const r = p.r0 + ((p.r1 - p.r0) * k) / 57;
    depth.push([r, rings.tauAt(r)]);
  }
  let total = 0;
  for (let i = 0; i < p.n; i++) total += DataUtils.fromHalfFloat(half[i * 4 + 3]);
  return { id, r0: p.r0, r1: p.r1, n: p.n, total, samples, depth };
}

// ---- Aurora ----
function aurora() {
  const a = new Aurora(), poles = a.meshes.map((m) => { const u = (m.material as any).uniforms; return { pole: v3(u.uPole.value), p1: v3(u.uP1.value), p2: v3(u.uP2.value) }; });
  const seen = [];
  for (const [lat, lon, dist] of [[90, 0, 6.8e6], [66, 20, 6.38e6], [30, 0, 7e6], [0, 10, 7e6], [-10, 107, 6.9e6], [-70, 20, 1.2e7], [80, -72, 1.59e7], [80, -72, 1.61e7], [0, 0, 1.5e7]]) {
    const camera = latLonToDir(lat, lon).multiplyScalar(dist), globe = { dist, camB: camera, q: a.meshes[0].quaternion, u: { uSunB: { value: new Vector3() }, uE: { value: { r: 9.5 } } } } as any;
    a.update(globe);
    seen.push({ camera: v3(camera), north: a.meshes[0].visible, south: a.meshes[1].visible });
  }
  return { poles, seen, k: (a as any).u.uK.value, sun: 9.5, mesh: mesh(a.meshes[0].geometry) };
}

// ---- Dust ring ----
/** Three blows and the ring on waves of ground, in steps of uneven length. */
function dust() {
  const R = BODY.moon.R, ground = (d: Vector3) => { const n = d.clone().normalize(); return 3 * Math.sin(n.x * 4e5) + 2 * Math.cos(n.y * 3e5 + n.z * 1e5); };
  const world = new World();
  world.setRef('moon');
  const g = { world: { ref: world.ref, place() {} }, terrain: { R, heightAt: ground, sunLit: () => 0.75 }, scene: { add() {}, remove() {} }, pipeline: { h: 900 }, view: { fov: 62 } } as any;
  const ring = new DustRing(g, 9) as any, at = latLonToDir(12, 34);
  at.setLength(R + ground(at));
  const rows: unknown[] = [], plan: Record<number, () => void> = { 0: () => ring.prepare(at), 16: () => ring.blow(at, 1), 24: () => ring.blow(at, 2), 33: () => ring.blow(at, 3), 34: () => ring.launch(at), 100: () => ring.blow(at, 4) };
  let time = 100, sampled = null;
  for (let i = 0; i < 190; i++) {
    const dt = 0.016 + 0.004 * (i % 5);
    plan[i]?.();
    ring.late(dt, 1.62);
    time += dt;
    if (i === 3) sampled = { fill: ring.fill, heights: [...ring.h] };
    const u = ring.u;
    rows.push({
      dt, fill: ring.fill, wall: !!ring.wall?.visible, grains: !!ring.grains?.visible,
      ...(ring.grains?.visible ? { uR: u.uR.value, uFall: u.uFall.value, uK: u.uK.value, uT: u.uT.value, uB: [...u.uB.value], uCol: u.uCol.value.toArray(), uLit: u.uLit.value, uAir: u.uAir.value, uGrav: u.uGrav.value } : {}),
    });
  }
  const colours = ['moon', 'mars', 'titan', 'io', 'europa', 'callisto'].map((id) => {
    world.setRef(id);
    const far = { ...g, world: { ref: world.ref, place() {} } }, other = new DustRing(far, 9) as any;
    other.launch(latLonToDir(1, 2).multiplyScalar(world.ref.R));
    other.late(0.02, 1);
    return { id, uCol: other.u.uCol.value.toArray(), uAir: other.u.uAir.value };
  });
  const wall = ring.wall.geometry as BufferGeometry, q = ring.grains.geometry.attributes;
  return {
    at: v3(at), R, grav: 1.62, speed: 9, sampled, heights: [...ring.h], turn: q4(ring.wall.quaternion), rows, colours,
    wall: mesh(wall), grains: { count: q.aQ.count, sum: (q.aQ.array as Float32Array).reduce((s, x) => s + x, 0), first: [...(q.aQ.array as Float32Array).slice(0, 40)], last: [...(q.aQ.array as Float32Array).slice(-40)], kinds: [0, 1299, 1300, 1429, 1430, 1819].map((i) => [i, q.aK.array[i]]) },
  };
}

// ---- PNG, 8 bits, RGBA, not interlaced ----
interface Pixels { width: number; height: number; data: Uint8ClampedArray }
function readPng(file: Uint8Array): Pixels {
  const view = new DataView(file.buffer, file.byteOffset, file.byteLength), parts: Uint8Array[] = [];
  let width = 0, height = 0;
  for (let at = 8; at < file.length;) {
    const size = view.getUint32(at), kind = String.fromCharCode(...file.subarray(at + 4, at + 8));
    if (kind === 'IHDR') {
      [width, height] = [view.getUint32(at + 8), view.getUint32(at + 12)];
      if (file[at + 16] !== 8 || file[at + 17] !== 6 || file[at + 20] !== 0) throw new Error('unexpected kind of PNG');
    }
    if (kind === 'IDAT') parts.push(file.subarray(at + 8, at + 8 + size));
    at += size + 12;
  }
  const raw = zlib.inflateSync(Buffer.concat(parts)), row = width * 4, data = new Uint8ClampedArray(row * height);
  for (let y = 0; y < height; y++) {
    const filter = raw[y * (row + 1)];
    for (let x = 0; x < row; x++) {
      const left = x >= 4 ? data[y * row + x - 4] : 0, up = y ? data[(y - 1) * row + x] : 0, corner = x >= 4 && y ? data[(y - 1) * row + x - 4] : 0;
      const p = left + up - corner, a = Math.abs(p - left), b = Math.abs(p - up), d = Math.abs(p - corner);
      const guess = [0, left, up, (left + up) >> 1, a <= b && a <= d ? left : b <= d ? up : corner][filter];
      data[y * row + x] = (raw[y * (row + 1) + 1 + x] + guess) & 255;
    }
  }
  return { width, height, data };
}
