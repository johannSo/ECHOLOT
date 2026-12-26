// dive.json.gz: the lake below Europa: shapes of ice and lake bed, and two scripted dives of the real src/game/dive.ts
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';
import { BufferAttribute, BufferGeometry, Color, Group, Mesh, MeshStandardMaterial, PerspectiveCamera, Quaternion, SpotLight, Texture, Vector3 } from 'three';
import { Events } from '../../../src/core/events';
import { EurGrazer } from '../../../src/entities/creatures/eur_grazer';
import { EurSinger } from '../../../src/entities/creatures/eur_singer';
import { A, ceilLarge, floorY, nearRoute, routeAt, RY, SPIRES, spireR } from '../../../src/entities/dive/layout';
import { W } from '../../../src/entities/dive/water';
import { Dive } from '../../../src/game/dive';
import { Guide } from '../../../src/game/guide';
import { U } from '../../../src/render/shared';
import { q4, v3, type Context } from './common';

const DT = 1 / 30;
const EVERY = 40;

/** From this second on, counted from the moment the capsule can be steered (before: false = from the start of begin()). */
interface Cue {
  t: number;
  hold?: Record<string, number>;
  press?: string[];
  /** rad per second */
  look?: { x: number; y: number };
  /** goal of the story: an anchor of the dive, or a point in local axes */
  goal?: { anchor?: string; at?: number[]; r: number } | null;
  /** wide picture of the story; what the script looks at (anchor), or null */
  cine?: boolean;
  lookAt?: string | null;
  api?: string[];
  cue?: string;
  end?: boolean;
}

const STORY: Cue[] = [
  { t: 0, goal: { anchor: 'graze', r: 28 } },
  { t: 2, hold: { forward: 1 }, look: { x: 0.05, y: 0 } },
  { t: 6, press: ['view'], hold: { forward: 1, boost: 1 } },
  { t: 12, press: ['view', 'lights'], hold: { left: 1, up: 1 } },
  { t: 17, press: ['lights', 'rollRight'], hold: { brake: 1 } },
  { t: 22, press: ['cruise'] },
  { t: 40, goal: { anchor: 'singer', r: 24 }, press: ['cruise'] },
  { t: 41, press: ['cruise'] },
  { t: 72, api: ['approach'] },
  { t: 100, api: ['procession'], goal: { anchor: 'nereus', r: 14 } },
  { t: 101, press: ['cruise'] },
  { t: 150, api: ['lightNereus'] },
  { t: 152, cine: true, lookAt: 'nereus' },
  { t: 158, cue: 'm5_reveal' },
  { t: 160, api: ['reveal'], lookAt: 'nereus' },
  { t: 186, cine: false, lookAt: null, cue: 'm5_answer' },
  { t: 190, press: ['rollRight'], hold: { back: 1 } },
  { t: 196, end: true },
];
const ROUGH: Cue[] = [
  { t: 0, look: { x: 0.9, y: 0.9 }, hold: { forward: 1, boost: 1 } },
  { t: 2, hold: { up: 1, right: 1, boost: 1 } },
  { t: 12, look: { x: 0, y: -0.8 }, hold: { forward: 1, boost: 1 } },
  { t: 14, hold: { forward: 1, down: 1, boost: 1 } },
  { t: 40, hold: { right: 1, boost: 1 } },
  { t: 75, hold: {} },
  // To a point behind the first chimney, then into the reef
  { t: 80, goal: { at: [A.nereus.x - 17, -40, A.nereus.z - 40], r: 1 }, press: ['cruise'] },
  { t: 175, goal: { at: [A.nereus.x, -1, A.nereus.z], r: 0.1 }, press: ['cruise'] },
  { t: 176, press: ['cruise'] },
  { t: 200, press: ['rollRight'], api: ['reveal'] },
  { t: 215, end: true },
];

export default async function (c: Context) {
  const tiles = await models();
  const dives = [];
  for (const [name, seed, say, script] of [['story', 12345, 12, STORY], ['rough', 99, 0, ROUGH]] as const) {
    const me = await c.fresh({ seed });
    dives.push(await me.module.dive(c, me, tiles, { name, seed, say, script }));
    me.free();
  }
  c.write('dive.json.gz', { about: ABOUT, shapes: await shapes(c, tiles), dives });
}

const ABOUT = {
  dt: DT, sampleTicks: EVERY,
  loop: 'time += dt, guide.update, dive.update, dive.late, input cleared, then all waiting continuations. Before the first tick: "say" m5_04 with the given length if it is not 0, begin(). t of a script counts from the tick after dive:water. No other systems; the display completes every fade at once.',
  numbers: 'depth, thrust, ceilDist, floorDist, lampK, aimD, intensity of lamp 0, of the halo light (bio), of the wreck light; fov; uAwake; glow and closest of the singers; random numbers used so far',
};

async function models() {
  await MeshoptDecoder.ready;
  const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
  const out: Record<string, Record<string, { position: Float32Array; normal: Float32Array; index: Uint32Array }>> = {};
  for (const name of ['a', 'b']) {
    const document = await io.read(`public/assets/props/ice_ceiling_${name}.glb`), parts: any = (out[name] = {});
    for (const node of document.getRoot().listNodes()) {
      const p = node.getMesh()?.listPrimitives()[0];
      if (!p || !['ceiling', 'collider', 'brinicles', 'platelets'].includes(node.getName())) continue;
      const floats = (key: string) => { const a = p.getAttribute(key)!, v = new Float32Array(a.getCount() * 3), t: number[] = []; for (let i = 0; i < a.getCount(); i++) v.set(a.getElement(i, t), i * 3); return v; };
      parts[node.getName()] = { position: floats('POSITION'), normal: floats('NORMAL'), index: Uint32Array.from(p.getIndices()!.getArray()!) };
    }
  }
  return out;
}

/** What Ceiling.load needs of the two models */
function scene(parts: Awaited<ReturnType<typeof models>>[string]) {
  const root = new Group(), ice = new MeshStandardMaterial({ name: 'ice_underside' }), plate = new MeshStandardMaterial({ name: 'ice_platelet' });
  for (const [name, p] of Object.entries(parts)) {
    const g = new BufferGeometry();
    g.setAttribute('position', new BufferAttribute(p.position, 3));
    g.setAttribute('normal', new BufferAttribute(p.normal, 3));
    g.setAttribute('uv', new BufferAttribute(new Float32Array((p.position.length / 3) * 2), 2));
    g.setIndex(new BufferAttribute(p.index, 1));
    const m = new Mesh(g, name === 'platelets' ? plate : ice);
    m.name = name;
    root.add(m);
  }
  return root;
}

function game(tiles: Awaited<ReturnType<typeof models>>) {
  EurSinger.load = async (_base: string, _gltf: unknown, opts: any) => new EurSinger(new Texture(), new Texture(), opts);
  EurGrazer.load = (async () => ({ object: new Group(), update() { }, dispose() { } })) as any;
  const systems: Record<string, any> = {}, notes: string[] = [], held: Record<string, number> = {}, pressed = new Set<string>(), look = { x: 0, y: 0 };
  const input = {
    held: (a: string) => held[a] ?? 0, axis: (a: string, z: string) => (held[z] ?? 0) - (held[a] ?? 0), pressed: (a: string) => pressed.has(a),
    look: () => ({ x: look.x * DT, y: look.y * DT }), padTap: () => false, take: (a: string) => pressed.delete(a),
  };
  const story: any = { goal: { kind: 'wait' }, cine: false, choosing: false, recovering: false, done: false, lookPos: null };
  Object.defineProperty(story, 'activeGoal', { get: () => story.goal });
  systems.story = story;
  systems.ui = { menuOpen: false, fade: async () => { }, notify: (t: string) => notes.push(t), prompt() { } };
  const g: any = {
    time: 0, mode: 'eva', settings: { quality: 'niedrig' }, events: new Events(), input, scene: new Group(), env: { planetCos: 0.5 }, world: { ref: { id: 'europa', landable: true } }, ship: { landed: true },
    pipeline: { passes: [], fade: 1, h: 720, expMin: 0, expMax: 1e9, vignette: 0.42, saturation: 1.12, bloomK: 0.045, exposureBias: 1, adaptRate: 1.1, sunVisible: 0, refLum: 3 },
    lamps: [new SpotLight(), new SpotLight()], camera: new PerspectiveCamera(), view: { pos: new Vector3(0, 1.56e6, 0), quat: new Quaternion(), fov: 62, near: 0.05, focus: new Vector3(), focusOn: false },
    renderer: { compileAsync: async () => { } },
    assets: { base: '/assets/', gltf: null, texture: async () => new Texture(), model: async (url: string) => ({ scene: /ice_ceiling_(.)/.test(url) ? scene(tiles[/ice_ceiling_(.)/.exec(url)![1]]) : new Group() }) },
    get: (n: string) => systems[n],
    setMode(m: string) { if (m === g.mode) return; const from = g.mode; g.mode = m; g.events.emit('mode', { from, to: m }); },
  };
  systems.guide = new Guide(g);
  systems.dive = new Dive(g);
  systems.dive.init();
  return { g, story, held, pressed, look, notes, guide: systems.guide as Guide, dive: systems.dive as any };
}

async function shapes(c: Context, tiles: Awaited<ReturnType<typeof models>>) {
  const me = await c.fresh(), out = await me.module.shapeData(c, me, tiles);
  me.free();
  return out;
}

export async function shapeData(c: Context, me: any, tiles: Awaited<ReturnType<typeof models>>) {
  const { dive } = me.run(() => game(tiles)), r = c.rng(5);
  await dive.preload();
  const points = Array.from({ length: 500 }, (_, i) => i < 100 ? [A.nereus.x + (r() - 0.5) * 30, A.nereus.z + (r() - 0.5) * 30] : [(r() - 0.5) * 500, -950 + r() * 1100]);
  return {
    columns: ['x', 'z', 'heightAt', 'ceilLarge', 'floorY', 'nearRoute d, s, x, z'],
    points: points.map(([x, z]) => { const n = nearRoute(x, z); return [x, z, dive.ceiling.heightAt(x, z), ceilLarge(x, z), floorY(x, z), n.d, n.s, n.x, n.z]; }),
    route: Array.from({ length: 21 }, (_, i) => [i * 52, ...v3(routeAt(i * 52, new Vector3()))]),
    spires: SPIRES.map((s) => [s.x, s.z, s.y, s.h, s.r, s.v, s.rot, spireR(s, s.y + 3), spireR(s, s.y + s.h * 0.9)]),
    grazeY: dive.grazeY, nereus: v3(dive.nereus.pos), middle: v3(dive.nereus.mid),
  };
}

export async function dive(c: Context, me: any, tiles: Awaited<ReturnType<typeof models>>, o: { name: string; seed: number; say: number; script: readonly Cue[] }) {
  const { g, story, held, pressed, look, notes, guide, dive } = me.run(() => game(tiles)), events: any[] = [], samples: any[] = [], done: any[] = [];
  let tick = 0, water = -1, next = 0;
  const plain = (p: any): any => p === undefined ? null : typeof p?.toArray === 'function' ? p.toArray() : p && typeof p === 'object' ? Object.fromEntries(Object.entries(p).map(([k, v]) => [k, plain(v)])) : p;
  for (const name of ['mode', 'camera', 'lights', 'guide', 'dive:begin', 'dive:breakthrough', 'dive:water', 'dive:approach', 'dive:procession', 'dive:beacon', 'dive:ping', 'dive:answer', 'dive:wave', 'dive:bump', 'dive:end', 'dive:surface']) {
    g.events.on(name, (p: any) => { events.push([tick, name, plain(p)]); if (name === 'dive:water') water = tick; });
  }
  const sample = () => {
    const S = dive.singers, l = g.lamps[0], color = (x: Color) => [x.r, x.g, x.b];
    samples.push({
      tick, phase: dive.phase, pos: v3(dive.p), vel: v3(dive.vel), quat: q4(dive.quat), viewPos: [g.view.pos.x, g.view.pos.y - RY, g.view.pos.z], viewQuat: q4(g.view.quat),
      numbers: [dive.depth, dive.thrust, dive.ceilDist, dive.floorDist, dive.lampK, dive.aimD, l.intensity, dive.bio.intensity, dive.nereus.light.intensity, g.view.fov, W.uAwake.value, S.c.glow, S.closest, me.env.draws],
      lamp: [...v3(l.position), ...v3(l.target.position)], sky: color(U.uAmbSky.value), bio: v3(dive.bio.position), drift: v3(dive.snow.drift),
      singing: S.state, singers: S.c.individuals.map((a: any) => [...v3(a.position), a.spine[11].x, a.spine[11].y, a.spine[11].z, a.spine[31].w, a.u.uVeil.value, a.finPhase, a.near[0].visible ? 1 : 0]),
      halos: W.uBioC.value.slice(0, 6).map(color), shells: W.uShellC.value.map((x: Color, i: number) => [...color(x), W.uShell.value[i].w]),
      bubbles: [dive.bubbles.S.reduce((s: number, x: number) => s + x, 0), dive.bubbles.P.reduce((s: number, x: number) => s + x, 0)],
    });
  };
  me.run(() => {
    if (o.say) g.events.emit('say', { id: 'm5_04', duration: o.say });
    void dive.begin().then(() => done.push(['begin', tick]));
  });
  await c.macro();
  let ended = false;
  for (tick = 1; tick < 9000 && !ended; tick++) {
    me.run(() => {
      while (water >= 0 && next < o.script.length && tick - water - 1 >= Math.round(o.script[next].t / DT)) {
        const q = o.script[next++];
        for (const k of Object.keys(held)) delete held[k];
        Object.assign(held, q.hold);
        look.x = q.look?.x ?? 0;
        look.y = q.look?.y ?? 0;
        for (const k of q.press ?? []) pressed.add(k);
        if (q.goal) { const { anchor, at, r } = q.goal, p = at && new Vector3(at[0], at[1] + RY, at[2]); story.goal = { kind: 'dive', r, pos: () => p ?? dive.anchor(anchor!)?.clone() ?? null }; }
        if (q.cine !== undefined) story.cine = q.cine;
        if (q.lookAt !== undefined) story.lookPos = q.lookAt ? () => dive.anchor(q.lookAt!) : null;
        for (const a of q.api ?? []) dive.api[a]();
        if (q.cue) g.events.emit('cue', { id: q.cue });
        if (q.end) void dive.end().then(() => done.push(['end', tick]));
      }
      g.time += DT;
      guide.update(DT);
      dive.update(DT);
      dive.late(DT);
      pressed.clear();
    });
    await c.macro();
    if (tick % EVERY === 0 && dive.phase !== 'off') sample();
    ended = done.some((d) => d[0] === 'end');
  }
  if (!ended) throw new Error(`${o.name}: the dive has not ended`);
  c.log(o.name, tick, 'ticks', JSON.stringify(events.filter((e) => e[1] !== 'dive:wave')).slice(0, 1800));
  return { name: o.name, seed: o.seed, say: o.say, script: o.script, water, events, notes, done, samples };
}
