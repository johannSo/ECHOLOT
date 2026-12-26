// plumes.json.gz: the processor side of render/plumes.ts (density, sources, single jets, exposure over bright moons, what the
// shaders get) and of render/flurry.ts, which it drives
import { Quaternion, Vector3 } from 'three';
import { latLonToDir } from '../../../src/core/math';
import { Flurry } from '../../../src/render/flurry';
import { IO_PLUMES, Plumes, STRIPES, TRITON_GEYSERS } from '../../../src/render/plumes';
import { U } from '../../../src/render/shared';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { v3, type Context, type Instance } from './common';

const DAYS = [0, 0.6, 3.3];

export default async function (c: Context, me: Instance) {
  me.run(() => {
    c.write('plumes.json.gz', { stripes: STRIPES, io: IO_PLUMES, triton: TRITON_GEYSERS, ...sources(), density: density(c.rng(5)), late: late(), flurry: flurry() });
  });
}

/** As much of a game as the plumes ask for. */
function make(id: string) {
  const world = new World();
  world.setRef(id);
  world.update(0);
  const g = {
    world, mode: 'flight', settings: { quality: 'hoch' }, view: { fov: 62 }, scene: { add() {} }, get: (name: string) => (name === 'flight' ? { cam: 'cockpit' } : null),
    pipeline: { passes: [], w: 1280, h: 720, refLum: 3, sceneGain: 1, expMax: 1e9, rt: () => ({ dispose() {} }) },
  } as any;
  return { g, world, plumes: new Plumes(g) as any };
}

function sources() {
  const { plumes } = make('enceladus');
  return {
    jets: plumes.jetList.map((j: any) => ({ s: j.s, i: j.i, k: j.k, p: v3(j.p), a: v3(j.a), H: j.H })),
    sources: ['enceladus', 'io', 'triton', 'moon'].map((id) => ({ id, list: plumes.sources(id).map((s: any) => ({ name: s.name, dir: v3(s.dir) })) })),
    nearest: [[-90, 0], [-80, 20], [-75, 200], [-85, 130], [-60, 90], [10, 10]].map(([lat, lon]) => {
      const p = latLonToDir(lat, lon).multiplyScalar(BODY.enceladus.R + 500);
      return { p: v3(p), dir: v3(plumes.nearestJet(p)) };
    }),
  };
}

/** Points all around, and many inside jets, curtains, umbrellas, columns and the flag of the wind. */
function density(random: () => number) {
  const rows: unknown[] = [], R = (id: string) => BODY[id].R;
  const ball = () => new Vector3(random() - 0.5, random() - 0.5, random() - 0.5).normalize();
  const add = (id: string, m: any, p: Vector3, wind = true) => rows.push({ id, wind, p: v3(p), d: m.plumes.density(p) });
  const enc = make('enceladus');
  for (const j of enc.plumes.jetList) {
    for (const v of [0.02, 0.4 + random() * 3, 5 + random() * 40, 60 + random() * 150]) add('enceladus', enc, j.p.clone().addScaledVector(j.a, v).addScaledVector(ball(), v * 0.05 * random()).multiplyScalar(1e3));
  }
  STRIPES.forEach((s) => {
    for (let n = 0; n < 40; n++) add('enceladus', enc, enc.plumes.stripeDir(s.off + (random() - 0.5) * 12, s.s0 - 8 + random() * (s.s1 - s.s0 + 16)).multiplyScalar(R('enceladus') + random() ** 3 * 340e3));
  });
  for (let n = 0; n < 30; n++) add('enceladus', enc, ball().multiplyScalar(R('enceladus') + random() * 100e3));
  const io = make('io');
  for (const q of io.plumes.io) {
    for (let n = 0; n < 50; n++) add('io', io, q.dir.clone().addScaledVector(ball(), (2.6 * random() * q.H * 1e3) / R('io')).normalize().multiplyScalar(R('io') + random() * 1.2 * q.H * 1e3));
    for (const h of [0, 0.2, 0.6, 0.97, 1.02]) add('io', io, q.dir.clone().multiplyScalar(R('io') + h * q.H * 1e3));
  }
  add('io', io, new Vector3(0, 0, R('io') + 4.1e5));
  const tri = make('triton');
  // Before the first picture the winds are zero in the browser version.
  for (const q of tri.plumes.tri) add('triton', tri, q.dir.clone().multiplyScalar(R('triton') + 3000), false);
  tri.world.camera.copy(latLonToDir(-17, 77)).multiplyScalar(R('triton') + 2000);
  tri.plumes.late(0.02);
  tri.plumes.tri.forEach((q: any, i: number) => {
    const w = tri.plumes.W[i], wind = new Vector3(w.x, w.y, w.z), side = new Vector3().crossVectors(q.dir, wind);
    for (let n = 0; n < 30; n++) {
      const h = random() * 9000;
      add('triton', tri, q.dir.clone().multiplyScalar(R('triton') + h).addScaledVector(wind, h * 0.035 + (random() - 0.5) * 900).addScaledVector(side, (random() - 0.5) * 900));
    }
    for (let n = 0; n < 40; n++) {
      const x = random() * 1.35e5 - 2000, p = q.dir.clone().multiplyScalar(R('triton')).addScaledVector(wind, x).addScaledVector(side, (random() - 0.5) * 8000);
      add('triton', tri, p.setLength(R('triton') + 7900 + (random() - 0.5) * 1800));
    }
  });
  add('triton', tri, new Vector3(0, 0, R('triton') + 1.2e4));
  add('moon', make('moon'), new Vector3(0, 0, R('moon') + 100));
  return rows;
}

/** What late hands to the shaders and to the rest of the picture, for cameras near and far. */
function late() {
  const rows: unknown[] = [];
  const cases: { ref: string; mode?: string; fov?: number; gain?: number; quality?: string; cams: [number, number, number][] }[] = [
    { ref: 'enceladus', cams: [[-89, 10, 60], [-80, 20, 3e3], [-70, 90, 2e4], [-85, 200, 9e4], [-60, 40, 3e5], [20, 100, 5e5], [-89, 0, 9e5], [-75, 270, 2e6], [-30, 180, 5e6]] },
    { ref: 'enceladus', mode: 'eva', gain: 2.4, cams: [[-85, 10, 2], [-88, 60, 1.8]] },
    { ref: 'enceladus', mode: 'cruise', fov: 40, gain: 1.7, cams: [[-60, 90, 1e5], [10, 300, 4e5]] },
    { ref: 'europa', cams: [[10, 20, 1e4], [10, 20, 2e5], [40, 120, 6e5], [-10, 240, 3e6], [0, 0, 2.5e7]] },
    { ref: 'io', cams: [[-1.5, 206.1, 3e4], [20, 60, 5e5], [-18.7, 104.7, 2e5], [60, 236, 3e6]] },
    { ref: 'triton', cams: [[-17.466, 77.198, 40], [-18.8, 75.5, 4000], [-50, 10, 1e5], [0, 180, 3e6]] },
    { ref: 'saturn', cams: [[5, 30, 1.75e8], [0, 200, 1.8e8]] },
    { ref: 'moon', cams: [[0, 0, 1000]] },
  ];
  for (const { ref, mode = 'flight', fov = 62, gain = 1, cams } of cases) {
    for (const day of DAYS) {
      const { g, world, plumes } = make(ref);
      world.jd += day;
      world.update(0);
      g.mode = mode;
      g.view.fov = fov;
      for (const [lat, lon, alt] of cams) {
        world.camera.copy(latLonToDir(lat, lon)).multiplyScalar(BODY[ref].R + alt);
        g.pipeline.sceneGain = gain;
        U.uAmbSky.value.setRGB(0.01, 0.02, 0.03);
        U.uAmbGround.value.setRGB(0.3, 0.2, 0.1);
        U.uSunColor.value.setRGB(0.5, 0.4, 0.3);
        plumes.late(0.02);
        const u = plumes.u, on = plumes.enabled, fl = plumes.flurry, f = fl.u;
        rows.push({
          ref, mode, fov, gain, day, camera: v3(world.camera), expMax: g.pipeline.expMax, sky: U.uAmbSky.value.toArray(), here: plumes.here, id: plumes.id,
          ...(on ? { uCamB: v3(u.uCamB.value), uSunB: v3(u.uSunB.value), uInvRot: [...u.uInvRot.value.elements], uR: u.uR.value, uE: v3(u.uE.value), uH0: u.uH0.value } : {}),
          ...(on && plumes.id !== 'enceladus' ? { uSrcP: u.uSrcP.value.map((v: any) => v.toArray()), uSrcK: u.uSrcK.value.map((v: any) => v.x) } : {}),
          ...(plumes.id === 'triton' ? { uWind: u.uWind.value.map((v: any) => v.toArray()) } : {}),
          ...(plumes.id === 'enceladus' ? { uJP: [0, 7, 55].map((i) => u.uJP.value[i].toArray()), uJA: [0, 7, 55].map((i) => u.uJA.value[i].toArray()) } : {}),
          flurry: fl.mesh.visible, ...(fl.mesh.visible ? { uOff: v3(f.uOff.value), uVel: v3(f.uVel.value), uK: f.uK.value, uCol: f.uCol.value.toArray(), uMin: f.uMin.value } : {}),
        });
      }
    }
  }
  return rows;
}

function flurry() {
  const f = new Flurry(1100, 70) as any, p = f.mesh.geometry.attributes.position.array as Float32Array, e = f.mesh.geometry.attributes.aEnd.array as Float32Array;
  const cam = new Vector3(1e6, 2e6, -3e6), wind = new Vector3(3, -300, 120), g = { mode: 'eva', get: () => ({ cam: 'aussen' }) } as any, rows: unknown[] = [];
  const turn = new Quaternion().setFromAxisAngle(new Vector3(0.6, 0, 0.8), 0.3);
  for (let i = 0; i < 14; i++) {
    const dt = i === 6 ? 0 : 0.01 + 0.005 * (i % 3), amount = i === 8 ? 0.003 : 0.1 * i;
    if (i === 11) g.mode = 'flight', g.get = () => ({ cam: 'cockpit' });
    f.update(g, cam, amount, 2 + i, wind, dt, [0.9, 0.8, 0.7], i > 9 ? 0.7 : undefined);
    rows.push({ cam: v3(cam), wind: v3(wind), dt, amount, visible: f.mesh.visible, uOff: v3(f.u.uOff.value), uVel: v3(f.u.uVel.value), uK: f.u.uK.value, uCol: f.u.uCol.value.toArray(), uMin: f.u.uMin.value });
    cam.addScaledVector(wind, 0.02 * i);
    wind.applyQuaternion(turn);
  }
  return { count: p.length / 3, sum: p.reduce((s, x) => s + x, 0), first: [...p.slice(0, 30)], last: [...p.slice(-30)], ends: [...e.slice(0, 6)], rows };
}
