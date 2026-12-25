// weather.json.gz: the processor side of render/squall.ts, bolt.ts, sparks.ts, tracks.ts and icechunks.ts (meshes, attributes of
// the instances, state over time), and how entities/schuerfer.ts drives sparks and tracks
import { Color, Object3D, Quaternion, Vector3, type BufferGeometry } from 'three';
import { latLonToDir } from '../../../src/core/math';
import { MachineFx } from '../../../src/entities/schuerfer';
import { Prospector } from '../../../src/game/machines';
import { Bolt } from '../../../src/render/bolt';
import { IceChunks, type Chunk } from '../../../src/render/icechunks';
import { U } from '../../../src/render/shared';
import { Sparks } from '../../../src/render/sparks';
import { SQ, Squall } from '../../../src/render/squall';
import { Tracks } from '../../../src/render/tracks';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

export const parts = { bolt, sparks, tracks, machine, ice, squall };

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
  s.clear(); // as MachineFx does before every frame: a new Vector4 has w = 1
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

/** One prospector through all its phases, seen by the real MachineFx with an empty model: lamp, beam, glow, bursts, tracks. */
function machine() {
  const world = new World(), R = BODY.moon.R;
  world.setRef('moon');
  const terrain = { R, heightAt: () => 0, normalAt: (p: Vector3, _e: number, o: Vector3) => o.copy(p).normalize() };
  const up = latLonToDir(12, 34), east = new Vector3(up.z, 0, -up.x).normalize(), north = new Vector3().crossVectors(up, east), eva = { active: true, grav: 1.62, up }, scan = { active: false, fight: true, current: null as { id: string } | null };
  const view = { pos: up.clone().multiplyScalar(R + 1.7), quat: new Quaternion(0.2, 0.5, -0.1, 0.8).normalize(), fov: 62 }, events: Record<string, () => void> = {};
  const g = { world: Object.assign(world, { place() {} }), terrain, surfaceReady: true, mode: 'eva', view, scene: { add() {}, remove() {} }, pipeline: { refLum: 2.5, h: 900 }, events: { on: (n: string, f: () => void) => { events[n] = f; } }, get: (n: string) => (n === 'eva' ? eva : n === 'scan' ? scan : null) } as any;
  const fx = new MachineFx(g) as any, x = new Prospector({ id: 'm', body: 'moon', at: () => null, need: 3 }), tpl = new Object3D(), lamp = new Object3D(), rows: unknown[] = [];
  lamp.name = 'a_lampe';
  tpl.add(lamp);
  fx.tpl = tpl;
  x.placed = true;
  x.up.copy(up);
  x.nrm.copy(up).addScaledVector(east, 0.05).normalize();
  x.fwd.copy(north).addScaledVector(east, 0.3).normalize();
  x.pos.copy(up).multiplyScalar(R).addScaledVector(north, 5);
  const list = new Map([['m', x]]);
  world.camera.copy(view.pos);
  for (let i = 0; i < 400; i++) {
    const dt = 0.03 + 0.01 * (i % 3), phase = i < 30 ? 'schlaf' : i < 120 ? 'fahrt' : i < 150 ? 'anker' : i < 180 ? 'schlag' : i < 300 ? 'horcht' : 'aus';
    if (phase !== x.phase) x.phase = phase, x.t = phase === 'fahrt' ? -0.6 : 0;
    x.t += dt;
    x.mute = i > 40 && i < 48;
    if (i >= 45 && i < 45 + 8) x.t = -0.3;
    if (phase === 'fahrt') x.pos.addScaledVector(x.fwd, 0.9 * dt), x.way[0] += 0.9 * dt, x.way[1] += 0.8 * dt;
    x.hornYaw = Math.sin(i * 0.02);
    x.lit = i > 200 && i < 260;
    x.fill = x.lit ? (i - 200) / 60 : 0;
    x.open = phase === 'horcht';
    if (i === 240) x.hits = 1;
    if (i === 300) x.hits = 3, x.off = true, x.dead = 0;
    if (x.off) x.dead += dt;
    x.pose();
    scan.active = (i > 190 && i < 265) || (i > 160 && i < 166);
    scan.current = i > 195 && i < 262 ? { id: 'schuerfer_m' } : null;
    if (i === 163) events['scan:jam']();
    view.quat.multiply(new Quaternion(0, 0.002, 0, 1).normalize());
    fx.late(dt, list, i > 100 ? x : null);
    const s = fx.sparks, u = s.u;
    rows.push({
      dt, phase: x.phase, t: x.t, pos: v3(x.pos), way: [...x.way], yaw: x.hornYaw, lit: x.lit, fill: x.fill, hits: x.hits, dead: x.dead, mute: x.mute, active: scan.active, current: !!scan.current, seen: i > 100, view: q4(view.quat),
      tracks: fx.tracks.n, ...(i % 5 === 0 || i === 163 ? { visible: s.mesh.visible, next: s.next, uC: s.gc.map((c: any) => c.toArray()), uP: s.gp.map(v3), uS: [...s.gs], ...(s.mesh.visible ? { uA: v3(u.uA.value), uE: v3(u.uE.value), uBeam: u.uBeam.value.toArray(), uT0: [...u.uT0.value] } : {}) } : {}),
    });
  }
  return { camera: v3(world.camera), up: v3(up), nrm: v3(x.nrm), fwd: v3(x.fwd), rows, tracks: ['iP', 'iD', 'iN', 'iS'].map((k) => attribute(fx.tracks.geo, k, 20)), anchor: v3(fx.tracks.at) };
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
