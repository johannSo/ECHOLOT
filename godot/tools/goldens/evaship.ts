// evaship.json.gz: what eva.json does not cover: the hull of the ship, camera, lamps, getting out and in, footprints
import { Matrix4, Vector3 } from 'three';
import { Astronaut } from '../../../src/entities/astronaut';
import { Footprints } from '../../../src/entities/footprints';
import { U } from '../../../src/render/shared';
import { q4, v3, type Context, type Instance } from './common';
import { figureData, world } from './eva';

const DT = 1 / 60;

export default async function (c: Context, me: Instance) {
  const figure = await figureData();
  const walks = [];
  for (let i = 0; i < 8; i++) walks.push(await walk(c, i, figure));
  c.write('evaship.json.gz', { dt: DT, walks, sequence: await sequence(c), shipBody: me.run(() => shipBody()) });
}

/** One run in its own copy of the game code (own random numbers): a landed ship 13 m north of the start, frames in the order of Game.step. */
export async function play(s: { body: string; flat: boolean; third: boolean; heading: number; look: number; run: number; seconds: number; mode: string }, figure: any, macro: () => Promise<void>) {
  const { g, eva, virtual, pressed, look } = world({ body: s.body, lat: 12, lon: 40, flat: s.flat });
  const R = g.world.ref.R, start = eva.pos.clone(), up = start.clone().normalize(), east = new Vector3(up.z, 0, -up.x).normalize(), north = up.clone().cross(east);
  const at = start.clone().addScaledVector(north, 13).normalize(), ship = g.ship;
  ship.pos.copy(at).multiplyScalar(R + g.terrain.heightAt(at) + 3);
  const e = new Vector3(at.z, 0, -at.x).normalize(), z = at.clone().cross(e).negate();
  ship.quat.setFromRotationMatrix(new Matrix4().makeBasis(e, at, z));
  ship.landed = true;
  const V = () => new Vector3();
  g.lamps = [0, 1].map(() => ({ intensity: 0, color: { setRGB() { } }, position: V(), target: { position: V(), updateMatrixWorld() { } }, updateMatrixWorld() { } }));
  g.time = 0; g.surfaceReady = true; g.pipeline.h = 720; g.pipeline.refLum = 3; g.mode = s.mode;
  g.setMode = (to: string) => { const from = g.mode; if (from === to) return; g.mode = to; g.events.emit('mode', { from, to }); };
  const systems: any[] = [eva];
  g.get = (n: string) => systems.find((x) => x.name === n);
  let person: any = null;
  if (figure) {
    g.assets = { model: async (url: string) => { if (/scanner/.test(url)) throw 0; return figure.model(); }, json: async () => figure.clips };
    systems.push((person = new Astronaut(g)));
    person.init();
    await person.load();
    if (!person.ready) throw new Error('figure not loaded');
  }
  const prints: any = new Footprints(g);
  systems.push(prints);
  prints.init();
  if (s.mode === 'flight') eva.active = false;
  else {
    // From the start towards a point of the hull, or past it.
    eva.setPose(start, s.heading);
    eva.view = s.third ? 'third' : 'first';
  }
  const events: any[] = [], samples: any[] = [];
  let frame = 0;
  for (const n of ['hatch', 'mode', 'eva:exit', 'eva:enter', 'lights', 'step']) g.events.on(n, (p: any) => events.push([frame, n, n === 'step' ? `${p.kind} ${p.foot}` : n === 'mode' ? `${p.from}>${p.to}` : p ?? null]));
  const step = async () => {
    frame++;
    g.time += DT;
    g.world.update(DT);
    for (const x of systems) x.update?.(DT);
    g.world.camera.copy(g.view.pos);
    U.uSunDir.value.copy(g.world.sunDir);
    for (const x of systems) x.late?.(DT);
    pressed.clear();
    await macro();
  };
  const sample = () => {
    const spots = person?.contactM.material.uniforms;
    samples.push({
      frame, state: eva.state, pos: v3(eva.pos), vel: v3(eva.vel), view: v3(g.view.pos), viewQuat: q4(g.view.quat), near: g.view.near, eye: v3(eva.eye), focus: g.view.focusOn ? v3(g.view.focus) : null,
      numbers: [eva.dip, eva.visOff, eva.tilt, eva.turn, eva.exertion, eva.headLag.x, eva.headLag.y, eva.o2, eva.breathPhase, eva.pass.fog, eva.pass.gold, g.pipeline.fade, ship.hatch, g.lamps[0].intensity],
      lamps: g.lamps.flatMap((l: any) => [v3(l.position), v3(l.target.position)]),
      spots: spots && person.contactM.visible ? spots.uC.value.map((q: any, i: number) => [q.x, q.y, q.z, q.w, ...v3(spots.uN.value[i])]) : null,
    });
  };
  if (s.mode === 'flight') {
    void eva.exit();
    for (let i = 0; i < 480; i++) { await step(); if (frame % 10 === 0) sample(); }
    eva.gas = 0.5;
    void eva.enter();
    for (let i = 0; i < 240; i++) { await step(); if (frame % 10 === 0) sample(); }
  } else {
    virtual.forward = 1;
    virtual.boost = s.run;
    look.x = s.look * DT;
    look.y = 0.02 * DT;
    pressed.add('lights');
    pressed.add('visor');
    for (let i = 0; i < s.seconds * 60; i++) { if (i === 200) pressed.add('up'); await step(); if (frame % 10 === 0) sample(); }
  }
  const sums = (a: any) => { const o = new Array(a.itemSize).fill(0); for (let i = 0; i < a.array.length; i++) if (a.array[i] !== -1000) o[i % a.itemSize] += a.array[i]; return o; };
  const D = prints.dGeo.attributes;
  return {
    ...s, ship: { pos: v3(ship.pos), quat: q4(ship.quat) }, samples, events,
    prints: { count: prints.count, anchor: v3(prints.anchor), sums: [prints.aPos, prints.aDir, prints.aNrm, prints.aPar].map(sums), dustAnchor: v3(prints.dAnchor), dust: [D.position, D.aVel, D.aA, D.aB].map(sums) },
  };
}

async function walk(c: Context, i: number, figure: any) {
  const me = await c.fresh();
  const s = { body: i % 4 === 3 ? 'mars' : 'moon', flat: i < 6, third: i % 2 === 1, heading: [0, 0.2, -0.2, 0.35, -0.35, 0.1, -0.1, 0.3][i], look: [0, 0.05, 0, -0.1, 0.1, 0, 0.05, 0][i], run: i % 3 === 0 ? 0 : 1, seconds: 14, mode: 'eva' };
  return me.run(() => me.module.play(s, i > 1 ? figure : null, c.macro));
}

async function sequence(c: Context) {
  const me = await c.fresh();
  return me.run(() => me.module.play({ body: 'moon', flat: true, third: false, heading: 0, look: 0, run: 0, seconds: 0, mode: 'flight' }, null, c.macro));
}

/** The simplified hull after three-mesh-bvh has sorted its triangles. */
function shipBody() {
  const { eva, g } = world({ body: 'moon', lat: 12, lon: 40, flat: true });
  g.ship.landed = true;
  g.ship.pos.copy(eva.pos);
  eva.update(DT);
  const geometry = (eva as any).shipCol.mesh.geometry;
  if (!geometry.boundsTree) throw new Error('no tree');
  return { vertices: [...geometry.attributes.position.array], indices: [...geometry.index.array] };
}
