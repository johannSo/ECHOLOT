// lake.json.gz: everything the picture of the dive is made of: bent tiles of ice, shaft, lake bed, chimneys, blocks, reef, booms of
// the capsule, snow, choir, meshes of the singers, the flock of grazers, and what the two screens of the cabin draw.
import { Group, Matrix4, Texture, Vector3, type BufferGeometry, type InstancedMesh, type Mesh } from 'three';
import { LANG } from '../../../src/core/i18n';
import { pulse, beatPhase } from '../../../src/entities/creatures/rhythm';
import { EurGrazer } from '../../../src/entities/creatures/eur_grazer';
import { EurSinger } from '../../../src/entities/creatures/eur_singer';
import { Cabin, type PanelData } from '../../../src/entities/dive/cabin';
import { Ceiling, Shaft } from '../../../src/entities/dive/ceiling';
import { Floor } from '../../../src/entities/dive/floor';
import { A } from '../../../src/entities/dive/layout';
import { Nereus } from '../../../src/entities/dive/nereus';
import { Choir } from '../../../src/entities/dive/singers';
import { Snow } from '../../../src/entities/dive/snow';
import { m16, v3, type Context, type Instance } from './common';
import { Listener } from './listener';
import { loadModel } from './sitekit';

export default async function (c: Context, me: Instance) {
  const models = new Map<string, Group>();
  for (const name of ['ice_ceiling_a', 'ice_ceiling_b', 'rocks_ice', 'nereus', 'nereus_reef', 'capsule_interior', 'capsule']) models.set(`props/${name}.glb`, await loadModel(`props/${name}.glb`));
  const animals = [await loadModel('creatures/eur_grazer_hi.glb'), await loadModel('creatures/eur_grazer_lo.glb')];
  const de = await me.run(() => me.module.scene(models, animals)) as object;
  const en = await c.fresh({ lang: 'en' }), drawn = (i: Instance) => i.run(() => i.module.screens(models));
  c.write('lake.json.gz', { ...de, panels: PANELS, screensDe: await drawn(me), screensEn: await drawn(en) });
}

const hash = (values: Int32Array) => {
  const bytes = new Uint8Array(values.buffer, values.byteOffset, values.byteLength);
  let h = 0x811c9dc5;
  for (const b of bytes) h = Math.imul(h ^ b, 0x01000193) >>> 0;
  return h;
};

/** Attributes with their sums and some values, and the triangles as a hash. Whole numbers of packed attributes come out as fractions. */
function mesh(g: BufferGeometry, some = 40, skip: string[] = []) {
  const attributes = Object.fromEntries(Object.entries(g.attributes).filter(([name]) => !skip.includes(name)).map(([name, a]) => {
    const size = a.itemSize, step = Math.max(1, Math.floor(a.count / some)), samples = [];
    const at = (i: number) => Array.from({ length: size }, (_, k) => a.getComponent(i, k));
    let sum = 0;
    for (let i = 0; i < a.count; i++) for (const x of at(i)) sum += Math.abs(x);
    for (let i = 0; i < a.count; i += step) samples.push([i, ...at(i)]);
    return [name, { count: a.count, size, sum, samples }];
  }));
  return { attributes, groups: g.groups, indices: g.index?.count ?? 0, indexHash: g.index ? hash(Int32Array.from(g.index.array)) : 0 };
}

const game = (models: Map<string, Group>): any => ({ assets: { model: async (url: string) => ({ scene: models.get(url)! }), texture: async () => new Texture() } });
const ball = (g: BufferGeometry) => [...v3(g.boundingSphere!.center), g.boundingSphere!.radius];

export async function scene(models: Map<string, Group>, animals: Group[]) {
  const g = game(models), ice = new Ceiling(), any = ice as any;
  await ice.load(g);

  // Tiles as the browser version bends them: the one with the shaft, the one with the wreck, one on the way, one far away
  const slot = (full: boolean) => any.slot(full), tiles = [];
  for (const [i, j, full] of [[0, 0, true], [2, -15, true], [1, -3, true], [0, 0, false], [2, -15, false], [-3, 4, false]] as const) {
    const s = slot(full);
    any.bake(s, i, j, full);
    tiles.push({ i, j, full, kind: s.kind, meshes: s.meshes.map((m: Mesh) => ({ ...mesh(m.geometry, 60, ['uv', 'color']), ball: ball(m.geometry) })) });
  }
  const low = ['a', 'b'].map((_, k) => mesh(any.kinds[k].low, 20));
  const way = [], cam = new Vector3();
  for (let n = 0; n < 60; n++) {
    // Down the shaft, then a loop with a jump to the wreck
    if (n < 5) cam.set(0, 2 - n, 0);
    else if (n < 40) cam.set(Math.sin(n * 0.3) * 6 * (n - 5), -8, -(n - 5) * 9);
    else cam.set(115 - (n - 40) * 5, -4, -900 + (n - 40) * 2);
    ice.update(cam, n === 0 || n === 40);
    const list = (slots: any[]) => slots.map((s) => [s.i, s.j, s.kind, s.group.visible ? 1 : 0]);
    way.push({ cam: v3(cam), sync: n === 0 || n === 40, full: list(any.full), low: list(any.low) });
  }

  const shaft = new Shaft(ice, new Texture(), new Texture());
  const tube = (shaft.group.children[0] as Mesh).geometry;

  const floor = new Floor(), bed = floor as any;
  await floor.load(g);
  const seen = [];
  for (const at of [[0, -10, 0], [0, -70, 0], [10, -100, -200], [90, -30, -800], [90, -30, -800], [90, -30, -800], [120, -5, -905]]) {
    cam.fromArray(at);
    floor.update(cam);
    seen.push({ cam: at, shown: [...bed.chunks].filter(([, m]: any) => m.visible).map(([k]: any) => k), chunks: bed.chunks.size });
  }
  cam.set(120, -5, -905);
  floor.update(cam, true);
  floor.place(cam);
  const chunk = bed.chunks.get('1/-15') as Mesh, m = new Matrix4();
  const blocks = bed.blocks.map(({ o, p }: { o: InstancedMesh; p: Vector3 }) => ({
    at: v3(p), points: o.geometry.attributes.position.count, some: [0, 13, 29].map((i) => { o.getMatrixAt(i, m); return m16(m); }),
  }));

  const wreck = new Nereus();
  await wreck.load(g, ice);
  const reef: Record<string, object> = {};
  wreck.group.traverse((o) => { const q = o as Mesh; if (q.isMesh && /reef/.test(q.name)) reef[q.name] = mesh(q.geometry, 60, ['uv', 'normal']); });

  const cabin = new Cabin();
  await cabin.load(g);
  const booms = (cabin.arms.children[0] as Mesh).geometry;

  const snow = new Snow(0.7).group.children.map((o) => mesh((o as Mesh).geometry));
  const singer = new EurSinger(new Texture(), new Texture(), { count: 5, home: A.singer.clone().setY(-44), radius: 34, minY: -110, maxY: -3, autopilot: false, seed: 11 });
  const body = singer.individuals[0], NAMES = ['innards', 'left', 'shell', 'right', 'soft'];
  const meshes = (list: Mesh[]) => Object.fromEntries(list.map((q, i) => [NAMES[i], mesh(q.geometry)]));

  return {
    tiles, low, way,
    shaft: { bottom: shaft.bottom, top: shaft.top, mesh: mesh(tube, 80) },
    floor: { chunk: { ...mesh(chunk.geometry, 60), ball: ball(chunk.geometry) }, seen, spires: [0, 1, 2].map((v) => mesh(bed.spires[v].o.geometry, 80)), stands: bed.spires.map(({ o }: { o: Mesh }) => [...v3(o.scale), o.rotation.y]), blocks },
    reef, arms: mesh(booms, 1, ['position', 'normal', 'uv']),
    snow, choir: mesh(new Choir(170).mesh.geometry, 60), singer: { hi: meshes(body.near), lo: meshes(body.far) },
    grazers: grazers(ice, wreck, animals),
  };
}

/** The flock below its patch of ice; the player comes closer, so that the fine meshes take over. */
function grazers(ice: Ceiling, _: Nereus, animals: Group[]) {
  const parts = (root: Group) => Object.fromEntries(root.children.map((o) => [o.name, (o as Mesh).geometry]));
  const y = Math.min(...[[0, 0], [2, 0], [-2, 0], [0, 2], [0, -2]].map(([x, z]) => ice.heightAt(A.graze.x + x, A.graze.z + z)));
  const flock = new EurGrazer(parts(animals[0]), parts(animals[1]), new Texture(), new Texture(), {
    count: 14, radius: 3.9, minSize: 0.7, maxSize: 1.5, seed: 21, ceiling: (x, z) => ice.heightAt(A.graze.x + x, A.graze.z + z) - y + 0.02,
  }) as any;
  const rows = [], state = () => flock.flock.map((q: any) => [q.x, q.z, q.heading, q.target.x, q.target.y, q.size, q.seed, q.gait, q.act, q.curl, q.rest]);
  const start = state(), m = new Matrix4();
  for (let i = 0; i < 1500; i++) {
    const time = i * 0.1, k = i / 1500, player = new Vector3(9 * (1 - k), -3 + 1.5 * k, 7 * (1 - k));
    flock.update(0.1, { time, pulse: pulse(time), beatPhase: beatPhase(time), playerPos: player });
    if (i % 250 !== 249) continue;
    const shown = (q: InstancedMesh) => Array.from({ length: q.count }, (_, n) => { q.getMatrixAt(n, m); const a = q.geometry.getAttribute('aG'); return [...m16(m), a.getX(n), a.getY(n), a.getZ(n), a.getW(n)]; });
    rows.push({ i, time, player: v3(player), state: state(), hi: shown(flock.hi), gut: shown(flock.gut), lo: shown(flock.lo), gutLo: shown(flock.gutLo) });
  }
  return { y, start, rows };
}

const PANELS: (Omit<PanelData, 'target'> & { target: number[] | null })[] = [
  { depth: 1530.4, x: 0, z: 0, yaw: 0.4, v: 24.4, ceil: 99, floor: 120.2, lamp: true, ping: 0, target: null, echoes: [], heading: 22.9 },
  { depth: 2797.6, x: 12.3, z: -40.7, yaw: -0.8, v: 1.34, ceil: 7.62, floor: 113.4, lamp: true, ping: 0, target: [46, -1, -196], echoes: [], heading: -45.8 },
  { depth: 2801.2, x: 40, z: -180, yaw: 7.1, v: 2.05, ceil: 2.4, floor: 118.9, lamp: false, ping: 61, target: [46, -1, -196], echoes: [{ x: -30, z: -300, k: 0.8 }, { x: 60, z: -240, k: -90 }, { x: 80, z: -100, k: 0.31 }], heading: 406.8 },
  { depth: 2841.9, x: -160, z: -500, yaw: -9, v: 0, ceil: 51.3, floor: 22.2, lamp: true, ping: 188, target: [120, -4, -914], echoes: [{ x: -150, z: -480, k: 1 }], heading: -515.7 },
];

/** Both screens of the cabin, drawn once per state */
export async function screens(models: Map<string, Group>) {
  const listeners: Listener[] = [];
  (document as any).createElement = () => { const x = new Listener(); listeners.push(x); return { width: 0, height: 0, getContext: () => x }; };
  const cabin = new Cabin();
  await cabin.load(game(models));
  return PANELS.map((p) => {
    for (const l of listeners) Object.assign(l, { texts: [], strokes: [], fills: [], shades: [] });
    cabin.update(1, 1, { ...p, target: p.target && new Vector3().fromArray(p.target) });
    return listeners.map(({ texts, strokes, fills }) => (LANG === 'de' ? { texts, strokes, fills } : { texts }));
  });
}
