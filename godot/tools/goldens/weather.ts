// weather.json.gz: the processor side of render/squall.ts, bolt.ts, sparks.ts, tracks.ts and icechunks.ts (meshes, attributes of
// the instances, state over time)
import { Color, Quaternion, Vector3, type BufferGeometry } from 'three';
import { latLonToDir } from '../../../src/core/math';
import { Bolt } from '../../../src/render/bolt';
import { IceChunks, type Chunk } from '../../../src/render/icechunks';
import { U } from '../../../src/render/shared';
import { Sparks } from '../../../src/render/sparks';
import { SQ, Squall } from '../../../src/render/squall';
import { Tracks } from '../../../src/render/tracks';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

export const parts = { bolt, sparks, tracks, ice, squall };

/** Every part gets its own copy of the game, so that each begins with the first random number of its seed. */
export default async function (c: Context) {
  const data: Record<string, unknown> = {};
  for (const name of Object.keys(parts)) {
    const one = await c.fresh();
    data[name] = one.run(() => one.module.parts[name]());
    one.free();
  }
  c.write('weather.json.gz', data);
}

const sum = (a: ArrayLike<number>) => Array.from(a).reduce((s, x) => s + Math.abs(x), 0);
/** Counts, sum, and every so many-th item with all its numbers. */
function sample(a: Float32Array, size: number, most = 40) {
  const count = a.length / size, step = Math.max(1, Math.floor(count / most)), samples = [];
  for (let i = 0; i < count; i += step) samples.push([i, ...a.slice(i * size, i * size + size)]);
  return { count, sum: sum(a), samples };
}
const attribute = (g: BufferGeometry, name: string, most = 40) => sample(g.getAttribute(name).array as Float32Array, g.getAttribute(name).itemSize, most);

function bolt() {
  const g = { scene: { add() {}, remove() {} }, get: () => null, pipeline: { refLum: 3 }, world: { rel() {} } } as any, up = latLonToDir(20, 70), at = up.clone().multiplyScalar(7e7);
  return [0, 1].map(() => {
    const b = new Bolt(g, at, up);
    b.set(0.4);
    const G = b.mesh.geometry;
    return { at: v3(at), up: v3(up), position: attribute(G, 'position'), aD: attribute(G, 'aD'), aK: attribute(G, 'aK'), uL: b.mesh.material.uniforms.uL.value };
  });
}

function sparks() {
  const camera = new Vector3(1.7e6, 20, -30), g = { scene: { add() {}, remove() {} }, world: { camera }, pipeline: { refLum: 2.5, h: 900 }, view: { fov: 62 } } as any, s = new Sparks(g) as any, up = latLonToDir(4, 90), rows: unknown[] = [];
  for (let i = 0; i < 130; i++) {
    const dt = i % 9 === 0 ? 0.03 : 0.016, on = (i > 4 && i < 30) || (i > 50 && i < 60), p = camera.clone().add(new Vector3(1 + i * 0.01, 2, -5));
    if (i === 20) s.burst(p);
    if (i === 22) s.burst(p.clone().addScalar(0.2));
    if (i === 24 || i === 26) s.burst(p.clone().addScalar(-0.2));
    if (i === 55) s.broke();
    if (i === 40) s.k = 0.55;
    if (i > 45 && i < 70) s.glow(0, p, new Color(1, 0.15, 0), 0.5 + i * 0.001, 0.4);
    if (i === 60) s.glow(2, camera.clone().addScalar(1), new Color(0.32, 0.86, 1), 1.6, 0.05);
    if (i === 70) s.clear();
    s.late(dt, up, 1.62, on, new Vector3(0.16, -0.24, -0.5), p, Math.min(1, i / 40));
    const u = s.u;
    rows.push({ dt, on, visible: !!s.mesh?.visible, ...(s.mesh?.visible ? { uA: v3(u.uA.value), uE: v3(u.uE.value), uBeam: u.uBeam.value.toArray(), tint: u.uBC.value.toArray(), uO: u.uO.value.map(v3), uT0: [...u.uT0.value], uT: u.uT.value, uPix: u.uPix.value, uSpark: u.uSpark.value.x, uC: u.uC.value.map((x: any) => x.toArray()), uS: [...u.uS.value], uP: u.uP.value.map(v3) } : {}) });
  }
  return { camera: v3(camera), up: v3(up), rows, iA: attribute(s.mesh.geometry, 'iA', 200), iK: attribute(s.mesh.geometry, 'iK', 200) };
}

function tracks() {
  const world = new World(), R = BODY.moon.R, wave = (d: Vector3) => { const n = d.clone().normalize(); return 3 * Math.sin(n.x * 4e5) + 2 * Math.cos(n.y * 3e5 + n.z * 1e5); };
  world.setRef('moon');
  const terrain = { R, heightAt: wave, normalAt: (p: Vector3, _e: number, o: Vector3) => o.copy(p).normalize().addScaledVector(new Vector3(0.1, 0.2, 0.05), wave(p) * 0.1).normalize() };
  const g = { world: Object.assign(world, { place() {} }), terrain, surfaceReady: true, scene: { add() {} } } as any, t = new Tracks(g) as any, rows: unknown[] = [];
  const p = latLonToDir(12, 34).multiplyScalar(R + 2), dir = new Vector3(0.3, 0.5, -0.4).normalize();
  let way = 0;
  const snap = (what: string) => {
    world.camera.copy(p).addScalar(20);
    t.late();
    rows.push({ what, n: t.n, head: t.head, at: v3(t.at), visible: t.mesh.visible, buffers: Object.fromEntries(['iP', 'iD', 'iN', 'iS'].map((k) => [k, attribute(t.geo, k, 12)])) });
  };
  const roll = (count: number) => { for (let i = 0; i < count; i++) { way += 0.16; p.addScaledVector(dir, 0.16); t.add(p, dir, way, 0.9); } };
  const start = v3(p);
  roll(5); snap('five');
  roll(400); snap('wrapped');
  p.addScaledVector(dir, 400); roll(3); snap('far away');
  g.surfaceReady = false; snap('ground gone'); g.surfaceReady = true;
  return { start, dir: v3(dir), rows };
}

function ice() {
  const ship = { pos: new Vector3(5e7, 1e6, 2e6), quat: new Quaternion(0.1, 0.2, -0.3, 0.9).normalize() }, camera = ship.pos.clone().add(new Vector3(0, 2, 1));
  const g = { ship, scene: { add() {}, remove() {} }, pipeline: { refLum: 1.7 }, world: { rel: (p: Vector3, o: Vector3) => o.copy(p).sub(camera) } } as any;
  U.uSunDir.value.set(0.3, 0.6, 0.5).normalize();
  const chunks: Chunk[] = Array.from({ length: 10 }, (_, i) => ({ live: i !== 2, big: i % 3 === 0, off: new Vector3(20 - i * 5, i * 3 - 8, -150 + i * 20), vel: new Vector3(-1, 0.5, 30), r: 1.5 + i * 0.3, q: new Quaternion(i, 1, 2, 3).normalize(), seed: i * 7.3, crack: i * 0.1, glow: i === 4 ? 1 : 0 }));
  const x = new IceChunks(g) as any, body = x.body.geometry as BufferGeometry, bits = x.bits.geometry as BufferGeometry, mist = x.mist.geometry as BufferGeometry, rows: unknown[] = [];
  for (let i = 0; i < 90; i++) {
    const dt = 0.016 + 0.002 * (i % 4);
    if (i === 10) x.burst(chunks[3], false), chunks[3].live = false;
    if (i === 30) x.burst(chunks[7], true), chunks[7].live = false;
    if (i === 45) x.burst(chunks[5], true);
    for (const c of chunks) c.off.addScaledVector(c.vel, dt);
    x.update(dt, chunks);
    x.late(chunks, i < 40 ? chunks[4] : null, dt);
    if (i % 15 !== 14) { rows.push({ dt }); continue; }
    rows.push({
      dt, t: x.t, busy: x.busy, ray: x.ray.visible, uK: x.u.uK.value, uA: v3(x.u.uA.value), uB: v3(x.u.uB.value), body: (body as any).instanceCount, bits: (bits as any).instanceCount,
      bodies: ['iP', 'iQ', 'iA'].map((a) => attribute(body, a)), splinters: ['iP', 'iQ', 'iA'].map((a) => [...(bits.getAttribute(a).array as Float32Array).slice(0, (bits as any).instanceCount * 4)]), mist: ['iP', 'iV', 'iC'].map((a) => attribute(mist, a, 30)),
    });
  }
  return { ship: v3(ship.pos), quat: q4(ship.quat), camera: v3(camera), rows, meshes: { body: attribute(body, 'position', 100), bits: attribute(bits, 'position', 100), ray: attribute(x.ray.geometry, 'position', 200) } };
}

function squall() {
  const world = new World(), R = BODY.titan.R;
  world.setRef('titan');
  const g = { world, camera: { fov: 62, near: 0.05 }, renderer: null } as any, s = new Squall(g) as any, mid = latLonToDir(76, 60).multiplyScalar(R + 3), up = mid.clone().normalize(), wind = new Vector3(0.4, 0.3, -0.7).addScaledVector(up, -new Vector3(0.4, 0.3, -0.7).dot(up)).normalize(), rows: unknown[] = [];
  U.uUp.value.copy(up);
  U.uSunDir.value.set(0.4, 0.8, 0.3).normalize();
  U.uAmbSky.value.setRGB(0.05, 0.04, 0.02);
  U.uSunColor.value.setRGB(0.02, 0.015, 0.006);
  world.camera.copy(mid).addScaledVector(up, 1.7);
  for (let i = 0; i < 40; i++) {
    const a = -16 + i, dt = 0.02 + 0.001 * (i % 5);
    if (i === 30) s.reset();
    Object.assign(s, { front: -a * 22, length: 264, k: Math.min(1, i / 9), wind: 11 * (0.1 + 0.02 * i), rain: i / 40, spray: 0.02 * i });
    world.camera.addScaledVector(wind, i === 12 ? 50 : 0.01 * (i % 4));
    s.update(mid, wind, R - 1, dt);
    rows.push({ dt, camera: v3(world.camera), front: s.front, k: s.k, wind: s.wind, rain: s.rain, spray: s.spray, dark: s.dark, on: s.enabled, drift: v3(s.drift), vel: v3(s.vel), w: v3(SQ.uSqW.value), x: v3(SQ.uSqX.value), a: SQ.uSqA.value.toArray(), c: v3(SQ.uSqC.value), t: SQ.uSqT.value.toArray(), s: SQ.uSqS.value.toArray() });
  }
  s.build({ invProjRot: null });
  return { mid: v3(mid), up: v3(up), dir: v3(wind), sea: R - 1, sun: v3(U.uSunDir.value), rows, drops: attribute(s.rs.children[0].geometry, 'aR', 100) };
}
