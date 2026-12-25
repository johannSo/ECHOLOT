// eva.json: scripted walks of the suit controller (after tests/eva_sim.ts) · astronaut.json: feet of the figure (after tests/astro_sim.ts)
import { readFileSync } from 'node:fs';
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';
import { AnimationClip, Bone, BoxGeometry, Group, Matrix4, Mesh, Object3D, Quaternion, QuaternionKeyframeTrack, Vector3, VectorKeyframeTrack } from 'three';
import { Events } from '../../../src/core/events';
import { latLonToDir } from '../../../src/core/math';
import { Astronaut } from '../../../src/entities/astronaut';
import { Eva } from '../../../src/game/eva';
import { ShipState } from '../../../src/game/shipState';
import { BODY } from '../../../src/world/bodies';
import { HeightField, type HeightInit } from '../../../src/world/height';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

const DT = 1 / 60;
const EVERY = 30;

/** From this second on: actions held, actions pressed once, and how far the view turns per second (rad, as input.look()). */
interface Step { t: number; hold?: Record<string, number>; press?: string[]; look?: { x: number; y: number } }
const FLAT: Step[] = [
  { t: 0 },
  { t: 0.5, press: ['up'] },
  { t: 10, hold: { forward: 1 } },
  { t: 18 },
  { t: 21, hold: { forward: 1, boost: 1 } },
  { t: 29 },
  { t: 33, hold: { right: 1 } },
  { t: 36, hold: { back: 1 } },
  { t: 39, hold: { forward: 1, boost: 1 }, look: { x: 0.6, y: 0.05 } },
  { t: 42, hold: { forward: 1, boost: 1 }, press: ['up'] },
  { t: 48 },
];
const ROUGH: Step[] = [
  { t: 0, hold: { forward: 1, boost: 1 } },
  { t: 20, hold: { forward: 1, boost: 1 }, look: { x: -0.4, y: 0 } },
  { t: 24, hold: { forward: 1 } },
  { t: 34, hold: { forward: 1, boost: 1 } },
  { t: 50 },
];

export interface Setup { body: string; lat: number; lon: number; flat: boolean }

export default async function (c: Context, me: Instance) {
  const flat = ['mercury', 'mars', 'moon', 'titan', 'europa', 'triton', 'enceladus', 'miranda'].map((body) => ({ body, lat: 12, lon: 40, flat: true }));
  const rough = ([['moon', -5, 170], ['mars', -6.3, -70], ['miranda', 5, 5], ['enceladus', -70, 20]] as const).map(([body, lat, lon]) => ({ body, lat, lon, flat: false }));
  const walks = me.run(() => [...flat.map((s) => walk(s, FLAT, 52)), ...rough.map((s) => walk(s, ROUGH, 55))]);
  const boxes = me.run(() => ['moon', 'mars', 'enceladus'].flatMap((body) => [0.15, 0.25, 0.35, 0.5, 2.4].map((h) => box({ body, lat: 12, lon: 40, flat: true }, h))));
  c.write('eva.json.gz', { dt: DT, sampleSeconds: EVERY * DT, scripts: { flat: FLAT, rough: ROUGH }, terrain: TERRAIN_NOTE, walks, boxes });

  const figure = await figureData();
  const figures = [];
  for (const [body, isFlat] of [['mars', true], ['moon', true], ['moon', false], ['mars', false], ['titan', true], ['enceladus', true]] as const) for (const run of [0, 1]) {
    figures.push(await feet(me, { body, lat: -5, lon: 40, flat: isFlat }, run, figure));
  }
  c.write('astronaut.json.gz', { dt: DT, figures });
}

const TERRAIN_NOTE = 'HeightField without real data: global grid 4x2 of zeros (scale 1, offset 0), no sites; when flat one pad at lat/lon with r0 4000, r1 4400, rough 0. Heights at spacing 0.3; normalAt as in normal() of eva.ts (positions moved along east/north, central differences).';

function heightField(s: Setup) {
  const b = BODY[s.body];
  const init: HeightInit = { id: s.body, style: b.style!, R: b.R, global: { w: 4, h: 2, scale: 1, offset: 0, data: new Int16Array(8) }, sites: [], pads: s.flat ? [{ lat: s.lat, lon: s.lon, r0: 4000, r1: 4400, rough: 0 }] : [] };
  return new HeightField(init);
}

export function world(s: Setup) {
  const w = new World(), b = BODY[s.body], field = heightField(s);
  w.setRef(s.body);
  const heightAt = (p: Vector3) => {
    const l = p.length();
    return field.height(p.x / l, p.y / l, p.z / l, 0.3);
  };
  const normalAt = (p: Vector3, eps = 0.5, out = new Vector3()) => {
    const up = p.clone().normalize(), e = new Vector3(up.z, 0, -up.x).normalize(), n = up.clone().cross(e);
    const h = (x: number, y: number) => heightAt(p.clone().addScaledVector(e, x).addScaledVector(n, y));
    return out.copy(up).addScaledVector(e, -(h(eps, 0) - h(-eps, 0)) / 2 / eps).addScaledVector(n, -(h(0, eps) - h(0, -eps)) / 2 / eps).normalize();
  };
  const terrain = { R: b.R, field, heightAt, altitude: (p: Vector3) => p.length() - b.R - heightAt(p), normalAt };
  const virtual: Record<string, number> = {}, pressed = new Set<string>(), look = { x: 0, y: 0 };
  const input = { virtual, held: (a: string) => virtual[a] ?? 0, axis: (a: string, z: string) => (virtual[z] ?? 0) - (virtual[a] ?? 0), pressed: (a: string) => pressed.has(a), look: () => ({ ...look }), wheel: 0, mouseButtons: 0 };
  const atmos = b.atmo ? { body: b, density: (h: number) => Math.exp(-Math.max(0, h) / b.atmo!.hR) } : null;
  const g: any = {
    world: w, terrain, input, events: new Events(), ship: new ShipState(), pipeline: { passes: [], hurt: 0, fade: 1 }, settings: { fov: 62, quality: 'hoch' },
    view: { pos: new Vector3(), quat: new Quaternion(), focus: new Vector3() }, lamps: [], get: () => undefined, mode: 'eva', atmos, scene: new Group(), setMode() { },
  };
  const eva = new Eva(g);
  eva.init();
  eva.surface = 'regolith';
  eva.active = true;
  eva.setPose(latLonToDir(s.lat, s.lon).multiplyScalar(b.R), 0);
  return { g, eva, virtual, pressed, look, R: b.R };
}

function walk(s: Setup, script: Step[], seconds: number) {
  const { g, eva, virtual, pressed, look } = world(s);
  const steps: any[] = [], samples: any[] = [];
  let frame = 0;
  g.events.on('step', (e: any) => steps.push([frame, e.kind, e.foot, e.power, ...v3(e.pos)]));
  const sample = () => samples.push({ t: frame * DT, state: eva.state, pos: v3(eva.pos), vel: v3(eva.vel), quat: q4(eva.quat), fwd: v3(eva.fwd), pitch: eva.pitch, gas: eva.gas, o2: eva.o2, gait: { ...eva.gait } });
  sample();
  let next = 0;
  for (frame = 1; frame <= Math.round(seconds / DT); frame++) {
    while (next < script.length && frame - 1 >= Math.round(script[next].t / DT)) {
      const now = script[next++];
      for (const k of Object.keys(virtual)) delete virtual[k];
      Object.assign(virtual, now.hold);
      look.x = (now.look?.x ?? 0) * DT;
      look.y = (now.look?.y ?? 0) * DT;
      for (const k of now.press ?? []) pressed.add(k);
    }
    eva.update(DT);
    pressed.clear();
    if (frame % EVERY === 0) sample();
  }
  return { ...s, script: s.flat ? 'flat' : 'rough', gravityAtStart: BODY[s.body].mu / BODY[s.body].R ** 2, stepColumns: ['frame', 'kind', 'foot', 'power', 'x', 'y', 'z'], samples, steps };
}

/** A box 6 m wide and 1 m deep stands 3 m ahead; low ones are climbed, high ones stop the figure. */
function box(s: Setup, height: number) {
  const { g, eva, virtual, R } = world(s);
  for (let i = 0; i < 30; i++) eva.update(DT);
  const up = eva.pos.clone().normalize(), ahead = eva.fwd.clone(), x = ahead.clone().cross(up), start = eva.pos.clone();
  const mesh = new Mesh(new BoxGeometry(6, height * 2, 1)), at = eva.pos.clone().addScaledVector(ahead, 3);
  at.setLength(R + g.terrain.heightAt(at));
  mesh.quaternion.setFromRotationMatrix(new Matrix4().makeBasis(x, up, x.clone().cross(up)));
  mesh.position.copy(at);
  mesh.updateMatrixWorld(true);
  eva.colliders.add({ mesh, origin: at.clone() } as any);
  virtual.forward = 1;
  const samples: any[] = [];
  let highest = 0;
  for (let i = 1; i <= 480; i++) {
    eva.update(DT);
    highest = Math.max(highest, eva.pos.length() - start.length());
    if (i % EVERY === 0) samples.push({ t: i * DT, state: eva.state, pos: v3(eva.pos), vel: v3(eva.vel) });
  }
  return { ...s, height, settleFrames: 30, box: { size: [6, height * 2, 1], center: v3(at), quat: q4(mesh.quaternion) }, start: v3(start), distance: eva.pos.distanceTo(start), highest, samples };
}

// ---------- Figure ----------
export async function figureData() {
  await MeshoptDecoder.ready;
  const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
  const document = await io.read('public/assets/astronaut/astronaut.glb'), clips = JSON.parse(readFileSync('public/assets/astronaut/clips.json', 'utf8'));
  const node = (n: any): Object3D => {
    const o = /^(suit|face|eyes|visor|lamp|tool|view|helmet)/.test(n.getName()) ? new Object3D() : new Bone();
    o.name = n.getName();
    o.position.fromArray(n.getTranslation());
    o.quaternion.fromArray(n.getRotation());
    o.scale.fromArray(n.getScale());
    for (const child of n.listChildren()) o.add(node(child));
    return o;
  };
  const values = (accessor: any) => {
    const out: number[] = [], t: number[] = [];
    for (let i = 0; i < accessor.getCount(); i++) out.push(...accessor.getElement(i, t));
    return out;
  };
  const model = () => {
    const scene = new Group();
    for (const n of document.getRoot().listScenes()[0].listChildren()) scene.add(node(n));
    const animations = document.getRoot().listAnimations().map((a) => new AnimationClip(a.getName(), -1, a.listChannels().filter((ch) => ch.getTargetPath() !== 'weights').map((ch) => {
      const sampler = ch.getSampler()!, name = ch.getTargetNode()!.getName(), times = values(sampler.getInput()), keys = values(sampler.getOutput());
      return ch.getTargetPath() === 'rotation' ? new QuaternionKeyframeTrack(name + '.quaternion', times, keys) : new VectorKeyframeTrack(name + '.position', times, keys);
    })));
    return { scene, animations };
  };
  return { model, clips };
}

async function feet(me: Instance, s: Setup, run: number, data: Awaited<ReturnType<typeof figureData>>) {
  const { g, eva, virtual } = me.run(() => world(s));
  g.assets = { model: async (url: string) => { if (/scanner/.test(url)) throw 0; return data.model(); }, json: async () => data.clips };
  const figure: any = me.run(() => new Astronaut(g));
  g.get = (n: string) => (n === 'astronaut' ? figure : n === 'eva' ? eva : undefined);
  me.run(() => figure.init());
  await figure.load();
  if (!figure.ready) throw new Error('figure not loaded');
  return me.run(() => {
    const step = (n: number, each?: (i: number) => void) => { for (let i = 1; i <= n; i++) { eva.update(DT); each?.(i); } };
    const frames: any[] = [], p = new Vector3();
    const point = (o: Object3D) => v3(p.setFromMatrixPosition(o.matrixWorld)); // in the axes of the figure
    step(60);
    virtual.forward = 1;
    virtual.boost = run;
    step(240);
    step(600, (i) => {
      if (i % 6) return;
      frames.push({
        frame: 300 + i, pos: v3(eva.pos), quat: q4(eva.quat), phase: eva.gait.phase, grounded: eva.grounded, pelvis: figure.pel, head: v3(figure.headDelta),
        feet: figure.legs.map((l: any) => ({ foot: point(l.foot), toe: point(l.toe), plant: l.plant })), weights: { ...figure.w },
      });
    });
    return { ...s, run, script: '60 frames standing, then forward (boost = run) for 840 frames; every 6th frame of the last 600', frames };
  });
}
