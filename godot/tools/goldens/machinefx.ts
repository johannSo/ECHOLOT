// machinefx.json.gz: how the parts of a prospector stand on bumpy ground through all its phases, moved by the real MachineFx
// with the nodes of schuerfer.glb and no meshes, what it tells the ring of dust, and the way of cables over the same ground.
import fs from 'node:fs';
import path from 'node:path';
import { Object3D, Quaternion, Vector3 } from 'three';
import { latLonToDir, lookQuat } from '../../../src/core/math';
import { MachineFx } from '../../../src/entities/schuerfer';
import { NUM, Prospector } from '../../../src/game/machines';
import { Carry } from '../../../src/story/carry';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

/** Bumps of a few centimetres, from the direction alone */
export const height = (p: Vector3) => 0.05 * Math.sin((p.x / p.length()) * 2.2e6) + 0.04 * Math.cos((p.z / p.length()) * 2.9e6);

export default async function (c: Context, me: Instance) {
  const file = fs.readFileSync(path.join(c.home, 'public/assets/props/schuerfer.glb')), nodes = JSON.parse(file.subarray(20, 20 + file.readUInt32LE(12)).toString()).nodes;
  c.write('machinefx.json.gz', me.run(() => ({ rules: { ...NUM }, moving: run(nodes, false), found: run(nodes, true), cables: [cable(4, 0.3), cable(17.3, 2.2), cable(0.9, 4)] })));
}

/** The nodes of the model with their places, without meshes */
function model(nodes: any[]) {
  const made = nodes.map((n) => {
    const o = new Object3D();
    o.name = n.name;
    if (n.translation) o.position.fromArray(n.translation);
    if (n.rotation) o.quaternion.fromArray(n.rotation);
    return o;
  }), root = new Object3D();
  nodes.forEach((n, i) => (n.children ?? []).forEach((k: number) => made[i].add(made[k])));
  for (const o of made) if (!o.parent) root.add(o);
  return root;
}

/** found: it was switched off long ago */
function run(nodes: any[], found: boolean) {
  const world = new World(), R = BODY.moon.R, up = latLonToDir(-31, 78), east = new Vector3(up.z, 0, -up.x).normalize(), north = new Vector3().crossVectors(up, east);
  world.setRef('moon');
  const terrain = { R, heightAt: height, normalAt: (p: Vector3, _e: number, o: Vector3) => o.copy(p).normalize() }, view = { pos: up.clone().multiplyScalar(R + 1.7), quat: new Quaternion(), fov: 62 };
  const g = { world: Object.assign(world, { place() {} }), terrain, surfaceReady: true, mode: 'eva', view, scene: { add() {}, remove() {} }, pipeline: { refLum: 2.5, h: 900 }, events: { on() {} }, get: () => undefined } as any;
  const fx = new MachineFx(g) as any, x = new Prospector({ id: 'm', body: 'moon', at: () => null, need: 3, fixed: true } as any) as any, rows: unknown[] = [], calls: unknown[] = [];
  let i = 0;
  const call = (kind: string) => (p: Vector3, n?: number) => { if (kind !== 'prepare') calls.push([i, kind, n ?? 0, ...v3(p)]); };
  fx.dust = { warm() {}, late() {}, prepare: call('prepare'), blow: call('blow'), launch: call('ring') };
  fx.tpl = model(nodes);
  x.placed = true;
  x.nrm.copy(up).addScaledVector(east, 0.05).normalize();
  x.fwd.copy(north).addScaledVector(east, 0.3).normalize();
  x.pos.copy(up).multiplyScalar(R).addScaledVector(north, 5);
  x.battery = !found;
  if (found) x.phase = 'aus', x.off = true, x.dead = 50, x.hits = 3;
  world.camera.copy(view.pos);
  for (; i < (found ? 60 : 1500); i++) {
    const dt = i === 700 ? 0 : 1 / 60 + (i % 7 === 0 ? 0.02 : 0);
    if (!found) {
      const phase = i < 60 ? 'schlaf' : i < 420 ? 'fahrt' : i < 480 ? 'anker' : i < 560 ? 'schlag' : i < 900 ? 'horcht' : i < 1000 ? 'fahrt' : i < 1040 ? 'anker' : i < 1100 ? 'schlag' : i < 1200 ? 'horcht' : 'aus';
      if (phase !== x.phase) x.phase = phase, x.t = i === 60 ? -0.6 : 0, x.blow = 0;
      x.t += dt;
      x.awake = i >= 60;
      const v = phase === 'fahrt' && x.t > 0 ? 0.9 * Math.min(1, x.t) : 0;
      x.v = v;
      x.turn = v ? 0.4 * Math.sin(i * 0.02) : 0;
      x.pos.addScaledVector(x.fwd, v * dt);
      x.way[0] += (v - x.turn * 0.505) * dt;
      x.way[1] += (v + x.turn * 0.505) * dt;
      x.hornYaw = Math.sin(i * 0.02);
      x.lit = i > 650 && i < 800;
      x.fill = x.lit ? (i - 650) / 150 : 0;
      x.open = phase === 'horcht';
      if (i === 760) x.hits = 1;
      if (i === 1200) x.hits = 3, x.off = true, x.dead = 0;
      if (x.off) x.dead += dt;
      while (phase === 'schlag' && x.blow < NUM.blows.length && x.t >= NUM.blows[x.blow]) { x.blow++; fx.blow(x, x.blow); if (x.blow === NUM.blows.length) fx.ring(x); }
    }
    x.pose();
    fx.late(dt, new Map([['m', x]]), x);
    const w = fx.views.get(x), P = (p: any) => [...v3(p.o.position), ...q4(p.o.quaternion)];
    rows.push({
      dt, phase: x.phase, t: x.t, pos: v3(x.pos), way: [...x.way], v: x.v, turn: x.turn, yaw: x.hornYaw, lit: x.lit, fill: x.fill, hits: x.hits, dead: x.dead, awake: x.awake, listen: x.listen,
      ...(i % 12 === 0 ? { body: P(w.body), hammer: P(w.hammer), horn: P(w.horn), wheels: w.wheels.map(P), feet: w.feet.map(P), leaves: w.leaves.map(P), foot: w.contact.material.uniforms.uF.value, battery: w.batt.visible } : {}),
    });
  }
  return { nrm: v3(x.nrm), fwd: v3(x.fwd), view: v3(view.pos), rows, calls };
}

/** A thing and, so many metres away, the post its cable leads to */
function cable(length: number, turn: number) {
  const R = BODY.moon.R, up = latLonToDir(-31, 78), east = new Vector3(up.z, 0, -up.x).normalize(), north = new Vector3().crossVectors(up, east);
  const on = (p: Vector3) => p.normalize().multiplyScalar(R + height(p)), pos = on(up.clone()), post = on(pos.clone().addScaledVector(east, length));
  const quaternion = lookQuat(north.clone().multiplyScalar(Math.cos(turn)).addScaledVector(east, Math.sin(turn)), up), view: any = { rec: { wire: 'p' }, pos, root: { quaternion } };
  const carry = Object.assign(Object.create(Carry.prototype), { cable: null, g: { terrain: { R, heightAt: height }, surfaceId: 'moon', world: { ref: BODY.moon, place() {} }, scene: { add() {} }, get: (n: string) => (n === 'posts' ? { at: () => post } : undefined) } });
  carry.lay(view);
  return { pos: v3(pos), post: v3(post), quat: q4(quaternion), way: view.wire.geometry.parameters.path.points.map(v3) };
}
