// crewfigures.json.gz: the figures of the others from the real classes src/crew/figures.ts and figure.ts, without a picture.
// tracks: one friend each, driven by a made-up state per frame (input and result are both recorded); sit: in the cabin.
import { Group, Object3D, Quaternion, Vector3 } from 'three';
import { eastNorth, latLonToDir } from '../../../src/core/math';
import { Fig, kit } from '../../../src/crew/figure';
import { Figures } from '../../../src/crew/figures';
import { U } from '../../../src/render/shared';
import { figureData, world } from './eva';
import { q4, v3, type Context, type Instance } from './common';

const DT = 1 / 60;
const BONES = ['spine', 'chest', 'neck', 'head', 'thigh_L', 'shin_L', 'foot_L', 'thigh_R', 'shin_R', 'foot_R', 'upperarm_L', 'forearm_L', 'hand_L', 'upperarm_R', 'forearm_R', 'hand_R', 'tether_R'];

/** What the other one does at this moment. Numbers per second; everything else stays as it was. */
interface Act { t: number; speed?: number; turn?: number; lope?: number; pitch?: number; look?: number; back?: boolean; jump?: number; fall?: number; ladder?: boolean; clip?: string; play?: string; down?: boolean; carry?: number; beam?: number; scanning?: boolean; lamp?: boolean; visor?: boolean; gap?: number; far?: number; body?: boolean; cine?: boolean; near?: number }
const WALK: Act[] = [
  { t: 0, lamp: true }, { t: 0.7, speed: 1.1 }, { t: 2.2, turn: 0.8, look: 0.5, pitch: 0.2 }, { t: 3, turn: 0, speed: 2.4, lope: 1, look: 0 }, { t: 4.5, jump: 1.6 }, { t: 7, speed: 0, lope: 0 }, { t: 7.4, turn: 1.4 }, { t: 8.2, turn: -1.4 },
  { t: 9, turn: 0, speed: 0.9, back: true }, { t: 10.5, speed: 0, back: false },
];
const HANDS: Act[] = [
  { t: 0, carry: 1 }, { t: 0.5, speed: 1.2 }, { t: 2, carry: 2, pitch: -0.3 }, { t: 3, speed: 0, carry: 0, scanning: true, look: 0.6 }, { t: 4, beam: 16 }, { t: 5.5, beam: 0, scanning: false }, { t: 6, play: 'kneel_scan' }, { t: 14.4, carry: 3 }, { t: 15, clip: 'interact' }, { t: 16.5, clip: '' },
];
const REST: Act[] = [
  { t: 0, visor: true }, { t: 0.5, ladder: true, speed: 0.5 }, { t: 3, ladder: false, speed: 0, fall: 1.2 }, { t: 5, down: true, lamp: true }, { t: 7.5, down: false, visor: false }, { t: 8.5, gap: 2, speed: 1 }, { t: 9.5, gap: 0, speed: 0 }, { t: 10, far: 60, speed: 1 }, { t: 11, far: 140 }, { t: 12, far: 5, speed: 0 }, { t: 12.5, cine: true, near: 2 }, { t: 13.5, cine: false, near: 0.3 }, { t: 14, near: 3 }, { t: 14.6, body: false }, { t: 15.2, body: true },
];

export default async function (c: Context, me: Instance) {
  const data = await figureData(), tracks = [];
  for (const [body, flat, acts, seconds] of [['mars', false, WALK, 11.5], ['moon', true, WALK, 11.5], ['enceladus', true, WALK, 11.5], ['mars', true, HANDS, 17.5], ['moon', false, REST, 16]] as const) tracks.push(await track(me, { body, lat: -5, lon: 40, flat }, acts, seconds, data, c.macro));
  c.write('crewfigures.json.gz', { dt: DT, bones: BONES, tracks, sit: await sit(me, data) });
}

function assets(data: Awaited<ReturnType<typeof figureData>>) {
  return { json: async () => data.clips, model: (url: string): any => (/props/.test(url) ? { then: (f: any) => (f(things()), { catch() { } }) } /* at once, not one frame later */ : load(url)) };
  async function load(url: string) {
    if (/shade|seat/.test(url)) throw 0;
    if (/scanner/.test(url)) return { scene: new Group(), animations: [] };
    return data.model();
  }
}
function things() { const scene = new Group(); for (const n of ['quelle', 'antenne', 'batterie']) { const o = new Object3D(); o.name = n; scene.add(o); } return { scene }; }

/** Same beginning for both sides: nothing left to chance but the eyes, which are not compared */
function calm(f: any) { f.tIdle = 1; f.blink = 2; f.breath = 0.25; f.sacT = 0.5; }

const result = (f: any) => ({ pos: v3(f.pos), quat: q4(f.quat), model: [...v3(f.model.position), ...q4(f.model.quaternion)], bones: BONES.flatMap((n) => q4(f.b[n].quaternion)), hips: v3(f.b.pelvis?.position ?? f.bones[0].position), lie: f.lie, plant: f.legs.map((l: any) => l.plant), gold: f.goldA, blink: f.blink });

async function track(me: Instance, s: { body: string; lat: number; lon: number; flat: boolean }, acts: readonly Act[], seconds: number, data: Awaited<ReturnType<typeof figureData>>, macro: () => Promise<void>) {
  const { g, eva, R } = me.run(() => world(s)), steps: any[] = [], frames: any[] = [], prints: any[] = [];
  const horn = new Vector3(), story = { cine: false }, body: any = { pos: new Vector3(), vel: new Vector3(), up: new Vector3(), fwd: new Vector3(), face: new Vector3(), pitch: 0, grounded: true, footH: 0, lamp: false, visor: false, receiver: false, state: 'ground', clip: null, clipT: 0, gait: { phase: 0, right: 0.5, lope: 0, move: 0, speed: 0, stride: 1.6 }, dive: false };
  const friend: any = { slot: 2, me: false, who: 'kim', name: 'Cem', color: '#9DB08A', body, lost: false, gap: 0, beam: 0, fill: 0.4, carry: 0, o2: 0.8, picked: true }, own = { slot: 1, me: true, who: 'robin', body: null, color: '#C9875A' };
  let down = false, figure: any = { backward: false, scanning: false };
  Object.assign(g, { surfaceId: s.body, assets: assets(data), camera: { position: new Vector3(), quaternion: g.view.quat, fov: 62, aspect: 1280 / 720, near: 0.05 }, time: 0, crew: { me: 1, members: [own, friend], my: own, figure: () => figure, help: { fallen: () => down } } });
  Object.assign(g.view, { fov: 62 }); Object.assign(g.pipeline, { refLum: 3, w: 1280, h: 720 });
  const parts: Record<string, any> = { eva, story, machines: { active: { placed: true, horn: () => horn } }, footprints: { friend: (e: any) => prints.push(e.kind) } };
  g.get = (n: string) => parts[n];
  g.events.on('crew:step', (e: any) => steps.push([frame, e.slot, e.step.kind, e.step.foot, e.step.power, e.step.surface, ...v3(e.step.pos)]));
  const F: any = me.run(() => new Figures(g));
  me.run(() => F.init());
  await kit(g); await macro();
  let frame = 0;
  const last: Record<string, string> = {}, a: Required<Pick<Act, 'speed' | 'turn' | 'lope' | 'look' | 'far'>> & { near: number | null } = { speed: 0, turn: 0, lope: 0, look: 0, far: 5, near: null };
  const up = latLonToDir(s.lat, s.lon).normalize(), at = up.clone().multiplyScalar(R), { east, north } = eastNorth(up) as any;
  let heading = 0, h = 0, v = 0, air = false, next = 0, clipT = 0, ladder = 0;
  const sun = up.clone().multiplyScalar(-0.02).add(east).normalize();
  for (; frame < Math.round(seconds / DT); frame++) {
    while (next < acts.length && frame >= Math.round(acts[next].t / DT)) {
      const n = acts[next++];
      for (const k of ['speed', 'turn', 'lope', 'look'] as const) if (n[k] !== undefined) a[k] = n[k]!;
      if (n.far !== undefined) { a.far = n.far; a.near = null; } if (n.near !== undefined) a.near = n.near;
      if (n.pitch !== undefined) body.pitch = n.pitch; if (n.back !== undefined) figure = { ...figure, backward: n.back }; if (n.scanning !== undefined) figure = { ...figure, scanning: n.scanning };
      if (n.jump) { air = true; v = n.jump; } if (n.fall) { air = true; h = n.fall; v = 0; }
      if (n.ladder !== undefined) ladder = n.ladder ? 1 : 0; if (n.clip !== undefined) { body.clip = n.clip || null; clipT = 0; } if (n.play) me.run(() => F.play(2, n.play)); if (n.down !== undefined) down = n.down;
      for (const k of ['carry', 'beam', 'gap'] as const) if (n[k] !== undefined) friend[k] = n[k];
      for (const k of ['lamp', 'visor'] as const) if (n[k] !== undefined) body[k] = n[k]; if (n.body !== undefined) friend.body = n.body ? body : null; if (n.cine !== undefined) story.cine = n.cine;
    }
    const grav = g.world.ref.mu / (R * R), G = body.gait;
    heading += a.turn * DT;
    const face = north.clone().multiplyScalar(Math.cos(heading)).addScaledVector(east, Math.sin(heading)), way = (figure.backward ? -1 : 1) * a.speed;
    if (!ladder) at.addScaledVector(face, way * DT);
    const u = at.clone().normalize(); face.addScaledVector(u, -face.dot(u)).normalize();
    const ground = R + g.terrain.heightAt(at);
    if (air) { v -= grav * DT; h += v * DT; if (h <= -0.02) { h = 0; v = 0; air = false; } }
    if (ladder) h = 1 + 0.3 * Math.sin(frame * 0.01);
    else if (!air) h = 0;
    body.pos.copy(u).multiplyScalar(ground + h); body.up.copy(u); body.face.copy(face); body.fwd.copy(face).applyAxisAngle(u, a.look); body.vel.copy(face).multiplyScalar(way).addScaledVector(u, v);
    body.grounded = !air && !ladder; body.state = ladder ? 'ladder' : air ? 'air' : 'ground'; if (body.clip) body.clipT = clipT += DT; else body.clipT = 0;
    G.speed = a.speed; G.lope = a.lope; G.stride = a.lope ? 2.2 : 1.3; G.right = a.lope ? 0.3 : 0.5; G.move += ((a.speed > 0.1 ? 1 : 0) - G.move) * 0.12; G.phase = (G.phase + (a.speed / G.stride) * DT * (figure.backward ? -1 : 1) + 1) % 1;
    // The camera looks at the figure from behind, or stands close to it
    const d = a.near ?? a.far;
    g.view.pos.copy(body.pos).addScaledVector(u, 1.6).addScaledVector(face, -d); g.world.camera.copy(g.view.pos);
    g.view.quat.setFromUnitVectors(new Vector3(0, 0, -1), face);
    horn.copy(body.pos).addScaledVector(face, 12).addScaledVector(east, 6).addScaledVector(u, 2);
    U.uSunDir.value.copy(sun); U.uSunRaw.value.setRGB(4, 4, 4);
    g.time = frame * DT;
    const input = { pos: v3(body.pos), vel: v3(body.vel), up: v3(u), fwd: v3(body.fwd), face: v3(face), pitch: body.pitch, grounded: body.grounded, state: body.state, clip: body.clip, clipT: body.clipT, lamp: body.lamp, visor: body.visor, gait: [G.phase, G.right, G.lope, G.move, G.speed, G.stride], backward: figure.backward, scanning: figure.scanning, gap: friend.gap, carry: friend.carry, beam: friend.beam, down, body: !!friend.body, cine: story.cine, view: v3(g.view.pos), quat: q4(g.view.quat), horn: v3(horn), play: acts.find((q) => q.play && Math.round(q.t / DT) === frame)?.play ?? null };
    for (const k of Object.keys(input) as (keyof typeof input)[]) { const j = JSON.stringify(input[k]); if (last[k] === j) delete (input as any)[k]; else last[k] = j; /* only what has changed */ }
    me.run(() => F.update(DT));
    const o = F.ones.get('kim');
    if (frame === 0) { calm(o.fig); o.fig.badge = { draw() {} }; /* no canvas here */ /* once more from the beginning, with the settled start */ o.fig.reset(); o.fig.step(body, figure, DT, false, false, null, 0); }
    me.run(() => F.late(DT));
    const f = o.fig, light = F.light;
    /* the state on every frame, the result on every seventh */ frames.push(frame % 7 ? { in: input } : { in: input, out: { ...result(f), show: o.show, clear: o.clear, visible: f.group.visible, muzzle: v3(f.muzzle), lens: f.lens.flatMap(v3), scanner: f.scanner.visible, cargo: f.cargo ? [f.cargo.visible ? 1 : 0, ...v3(f.cargo.position), ...q4(f.cargo.quaternion)] : null, spots: f.contactM.visible ? f.contactM.material.uniforms.uC.value.flatMap((x: any) => [x.x, x.y, x.z, x.w]) : null, lights: [f.suit.uCg.value, f.suit.uCf.value, f.suit.uCv.value], cones: light.p.map((x: any) => x.toArray()), glows: light.h.map((x: any) => x.toArray()), ray: o.ray ? [o.ray.pow, o.ray.mesh?.visible ? 1 : 0] : null } });
  }
  return { ...s, sun: v3(sun), steps, prints: prints.length, frames };
}

async function sit(me: Instance, data: Awaited<ReturnType<typeof figureData>>) {
  const g: any = { assets: assets(data) }, K = await kit(g, true), f: any = me.run(() => new Fig(g, K, 'robin')), eyes = me.run(() => v3(f.eyes(new Vector3()))), rows = [], felt = new Vector3(), hold = [new Vector3(-0.4, 0.85, -0.3), new Vector3(0.41, 0.9, -0.3)] as const;
  calm(f);
  for (let i = 0; i < 240; i++) {
    const yaw = 1.5 * Math.sin(i * 0.03), pitch = 0.5 * Math.cos(i * 0.021);
    felt.set(4 * Math.sin(i * 0.05), 9, -8 * Math.cos(i * 0.04));
    me.run(() => f.sit(yaw, pitch, felt, DT, i < 160 ? hold : null));
    rows.push({ yaw, pitch, felt: v3(felt), hold: i < 160, bones: i % 7 ? null : BONES.flatMap((n) => q4(f.b[n].quaternion)) });
  }
  return { eyes, hold: hold.map(v3), rows };
}
