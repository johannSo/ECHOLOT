// flight.json: ship physics on the real Moon terrain (scripted input, autoland) and the cruise from the Earth to the Moon
import { Terrain } from '../../../src/render/terrain';
import { HeightField } from '../../../src/world/height';
import { PLACE } from '../../../src/world/places';
import { latLonToDir } from '../../../src/core/math';
import { makeGame } from '../../../tests/storysim.ts';
import { heightInit, q4, v3, type Context, type Instance } from './common';

const DT = 1 / 60;
const EVERY = 30; // frames between two samples: 0.5 s

/** From this time on (s): actions held down, and actions pressed in the first frame only. `aim` is input.virtual.pitch / yaw (rad/s). */
interface Step { t: number; hold?: Record<string, number>; aim?: { pitch?: number; yaw?: number }; press?: string[] }
const SCRIPT: Step[] = [
  { t: 0, hold: { forward: 1 } },
  { t: 5, hold: { forward: 1 }, aim: { yaw: 0.35 } },
  { t: 9, hold: { forward: 0.6 }, aim: { pitch: -0.15 } },
  { t: 11, hold: { forward: 1 }, aim: { pitch: 0.2 } },
  { t: 14, hold: { forward: 1, boost: 1 } },
  { t: 17, hold: { brake: 1 } },
  { t: 20, hold: { right: 1 } },
  { t: 22, hold: { left: 1, up: 1 } },
  { t: 24, hold: { rollLeft: 1, forward: 0.5 } },
  { t: 27, press: ['horizon'] },
  { t: 31, press: ['decouple'], hold: { forward: 0.5, up: 0.3 } },
  { t: 34, press: ['decouple'], hold: { back: 0.6 } },
  { t: 37, press: ['gear'], hold: { down: 1 } },
];

export default async function (c: Context, me: Instance) {
  const init = await heightInit('moon');
  const result = {
    dt: DT, sampleSeconds: EVERY * DT,
    scripted: me.run(() => scripted(init)),
    autoland: me.run(() => autoland(init)),
    cruise: { toMoon: me.run(() => cruise(me, { body: 'moon' })), toDaedalus: me.run(() => cruise(me, { body: 'moon', place: 'daedalus' })) },
  };
  c.log(`scripted: ${result.scripted.events.map((e: any) => `${e.t.toFixed(1)} ${e.name}`).join(', ')}`);
  c.log(`autoland: touchdown after ${result.autoland.seconds.toFixed(1)} s; cruise ${result.cruise.toMoon.seconds.toFixed(1)} s, ${result.cruise.toMoon.days.toFixed(3)} days`);
  c.write('flight.json', result);
}

/** Game of the story test with only the systems named here, standing over the real Moon. */
function moonGame(init: Awaited<ReturnType<typeof heightInit>>) {
  const g = makeGame({ eva: false, dive: false, action: false });
  g.systems = g.systems.filter((s: any) => s.name === 'flight' || s.name === 'cruise');
  // the terrain class of the game without its graphics: heightAt, altitude and normalAt only need these two fields
  g.terrain = Object.assign(Object.create(Terrain.prototype), { R: init.R, field: new HeightField(init) });
  g.surfaceId = 'moon';
  g.world.setRef('moon');
  g.setMode('flight');
  return g;
}

const shipState = (g: any, t: number) => {
  const s = g.ship;
  return { t, pos: v3(s.pos), vel: v3(s.vel), quat: q4(s.quat), rate: v3(s.rate), throttle: s.throttle, thrMain: s.thrMain, thrLift: s.thrLift, rcs: v3(s.rcs), gear: s.gear, fuel: s.fuel, alt: s.alt, radarAlt: s.radarAlt, landed: s.landed, decoupled: s.decoupled };
};
function listen(g: any) {
  const events: any[] = [];
  for (const name of ['gear', 'decouple', 'autoland', 'touchdown', 'bump', 'crash', 'liftoff']) g.events.on(name, (data: any) => events.push({ t: g.time, name, data: data ?? null }));
  return events;
}
/** One frame as in Game.step, with nothing but the systems that move the ship. */
function frame(g: any, hold: Record<string, number> = {}, press: string[] = []) {
  g.time += DT;
  g.input.beginFrame(DT);
  for (const k of Object.keys(g.input.virtual)) delete g.input.virtual[k];
  Object.assign(g.input.virtual, hold);
  for (const k of press) g.input.press(k);
  if (g.mode !== 'cruise') g.world.update(DT);
  for (const s of g.systems) s.update(DT);
  g.world.camera.copy(g.view.pos);
  g.input.endFrame();
}

function scripted(init: Awaited<ReturnType<typeof heightInit>>) {
  const g = moonGame(init), events = listen(g), at = PLACE.daedalus, start = { lat: at.lat + 0.02, lon: at.lon - 0.03, alt: 500, heading: 0.7 };
  g.get('flight').place(latLonToDir(start.lat, start.lon), start.alt, start.heading);
  const samples = [shipState(g, 0)];
  let next = 0, now: Step = SCRIPT[0];
  for (let i = 0; i < 60 / DT; i++) {
    let press: string[] = [];
    while (next < SCRIPT.length && i >= Math.round(SCRIPT[next].t / DT)) {
      now = SCRIPT[next++];
      press = press.concat(now.press ?? []);
    }
    frame(g, { ...now.hold, ...now.aim }, press);
    if ((i + 1) % EVERY === 0) samples.push(shipState(g, (i + 1) * DT));
  }
  return { start, script: SCRIPT, events, samples };
}

function autoland(init: Awaited<ReturnType<typeof heightInit>>) {
  const g = moonGame(init), events = listen(g), at = PLACE.daedalus, start = { lat: at.lat + 0.01, lon: at.lon - 0.05, alt: 2000, heading: 1.2 };
  const target = latLonToDir(at.lat, at.lon).multiplyScalar(init.R);
  g.get('flight').place(latLonToDir(start.lat, start.lon), start.alt, start.heading);
  if (!g.get('flight').startAuto(target)) throw new Error('autoland did not start');
  const samples = [shipState(g, 0)];
  let i = 0;
  while (!g.ship.landed && i < 400 / DT) {
    frame(g);
    if (++i % EVERY === 0) samples.push(shipState(g, i * DT));
  }
  if (!g.ship.landed) throw new Error('autoland did not touch down');
  const up = g.ship.pos.clone().normalize(), aim = target.clone().normalize();
  return { start, target: v3(target), seconds: i * DT, missMetres: up.distanceTo(aim) * init.R, events, final: shipState(g, i * DT), samples };
}

function cruise(me: Instance, target: { body: string; place?: string }) {
  const g = makeGame({ eva: false, dive: false, action: false });
  g.systems = g.systems.filter((s: any) => s.name === 'flight' || s.name === 'cruise');
  g.setMode('flight');
  g.get('flight').place(latLonToDir(10, -120), 4e5, 0.5);
  const events: any[] = [];
  for (const name of ['cruiseStart', 'cruiseEnd', 'mode']) g.events.on(name, (data: any) => events.push({ t: g.time, name, data: data && { ...data } }));
  g.events.on('ref', (e: any) => {
    events.push({ t: g.time, name: 'ref', data: { ...e } });
    // the ground of the target counts as loaded as soon as the ship belongs to it, so the end is not stretched
    g.surfaceReady = true;
    g.surfaceId = e.to;
  });
  const estimate = g.get('cruise').estimate(target.body), days = g.get('cruise').daysTo(target.body, target.place), start = shipState(g, 0), jd0 = g.world.jd;
  if (!g.get('cruise').start(target)) throw new Error('cruise did not start');
  const C = g.get('cruise');
  const state = (t: number) => ({ t, ref: g.world.ref.id, jd: g.world.jd, progress: C.progress, remaining: C.remaining, speed: C.speed, warp: C.warp, pos: v3(g.ship.pos), quat: q4(g.ship.quat) });
  const samples = [state(0)];
  let i = 0;
  while (C.active && i < 200 / DT) {
    me.env.tick(DT);
    frame(g);
    if (++i % EVERY === 0) samples.push(state(i * DT));
  }
  if (C.active) throw new Error('cruise did not arrive');
  return { target, start: { lat: 10, lon: -120, alt: 4e5, heading: 0.5, state: start }, jd0, estimate, daysTo: days, days: C.days, distance: C.distance, duration: C.duration, seconds: i * DT, events, final: state(i * DT), samples };
}
