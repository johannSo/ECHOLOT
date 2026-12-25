// Helpers for the exporters of places: a place of the browser version with its true ground, models and suit, but without pictures or a renderer.
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';
import { BufferAttribute, BufferGeometry, Group, Mesh, MeshStandardMaterial, Object3D, Quaternion, Scene, Texture, Vector3 } from 'three';
import { Events } from '../../../src/core/events';
import type { SiteBase } from '../../../src/entities/sites/common';
import { Eva } from '../../../src/game/eva';
import { ShipState } from '../../../src/game/shipState';
import { loadExtras, Terrain } from '../../../src/render/terrain';
import { BODY } from '../../../src/world/bodies';
import { LOOKS } from '../../../src/world/looks';
import { PLACES } from '../../../src/world/places';
import { World } from '../../../src/world/world';
import { heightInit, m16, q4, v3, type Instance } from './common';

export const DT = 1 / 60;

/** A model as GLTFLoader builds it: nodes with several surfaces become groups. Every picture is an empty texture. */
export async function loadModel(path: string): Promise<Group> {
  await MeshoptDecoder.ready;
  const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
  const document = await io.read(`public/assets/${path}`), materials = new Map<any, MeshStandardMaterial>();
  const material = (m: any) => {
    if (!materials.has(m)) {
      const picture = (t: any) => (t ? new Texture() : null);
      const made = new MeshStandardMaterial({ map: picture(m?.getBaseColorTexture()), normalMap: picture(m?.getNormalTexture()), roughnessMap: picture(m?.getMetallicRoughnessTexture()), aoMap: picture(m?.getOcclusionTexture()) });
      made.name = m?.getName() ?? '';
      materials.set(m, made);
    }
    return materials.get(m)!;
  };
  const NAMES: Record<string, string> = { POSITION: 'position', NORMAL: 'normal', TEXCOORD_0: 'uv', COLOR_0: 'color', _AFAN: '_afan' };
  const surface = async (p: any) => {
    const g = new BufferGeometry();
    for (const semantic of p.listSemantics()) {
      const a = p.getAttribute(semantic), size = a.getElementSize(), out = new Float32Array(a.getCount() * size), t: number[] = [];
      for (let i = 0; i < a.getCount(); i++) out.set(a.getElement(i, t), i * size);
      if (NAMES[semantic]) g.setAttribute(NAMES[semantic], new BufferAttribute(out, size));
    }
    if (p.getIndices()) g.setIndex(new BufferAttribute(Uint32Array.from(p.getIndices().getArray()), 1));
    return new Mesh(g, material(p.getMaterial()));
  };
  const node = async (n: any): Promise<Object3D> => {
    const surfaces: Mesh[] = [];
    for (const p of n.getMesh()?.listPrimitives() ?? []) surfaces.push(await surface(p));
    let o: Object3D;
    if (surfaces.length === 1) o = surfaces[0];
    else {
      o = surfaces.length ? new Group() : new Object3D();
      surfaces.forEach((s, i) => {
        s.name = `${n.getMesh().getName()}_${i}`;
        o.add(s);
      });
    }
    o.name = n.getName();
    o.position.fromArray(n.getTranslation());
    o.quaternion.fromArray(n.getRotation());
    o.scale.fromArray(n.getScale());
    for (const child of n.listChildren()) o.add(await node(child));
    return o;
  };
  const scene = new Group();
  for (const n of document.getRoot().listScenes()[0].listChildren()) scene.add(await node(n));
  return scene;
}

/** A game that stands on the body of a place, with the suit and the lamp of the helmet; nothing is drawn. */
export async function makeGame(me: Instance, placeId: string) {
  const place = PLACES.find((p) => p.id === placeId)!, body = BODY[place.body], init = await heightInit(body.id), look = LOOKS[body.style ?? 'ice'] ?? LOOKS.ice;
  const models = new Map<string, Promise<Group>>();
  const assets: any = {
    base: '/assets/', texture: async () => new Texture(), gltf: null,
    model: async (path: string) => {
      if (!models.has(path)) models.set(path, loadModel(path));
      return { scene: await models.get(path)!, animations: [] };
    },
  };
  const extras = await loadExtras(assets, body.id, look);
  return me.run(() => {
    const w = new World();
    w.setRef(body.id);
    const terrain = new Terrain(init, new Texture(), look, new Texture() as any, new Texture() as any, 2, extras);
    const virtual: Record<string, number> = {}, pressed = new Set<string>();
    const input = { virtual, held: (a: string) => virtual[a] ?? 0, axis: (a: string, z: string) => (virtual[z] ?? 0) - (virtual[a] ?? 0), pressed: (a: string) => pressed.has(a), look: () => ({ x: 0, y: 0 }), wheel: 0, mouseButtons: 0 };
    const lamp = () => ({ position: new Vector3(), target: { position: new Vector3(0, 0, -1) }, intensity: 0 });
    const rocks = { exclude: new Set<any>(), refresh() {} };
    const systems: Record<string, any> = { rocks };
    const g: any = {
      world: w, terrain, input, events: new Events(), ship: new ShipState(), pipeline: { passes: [], hurt: 0, fade: 1 }, settings: { fov: 62, quality: 'hoch' }, time: 0, assets,
      view: { pos: new Vector3(), quat: new Quaternion(), focus: new Vector3() }, lamps: [lamp(), lamp()], get: (n: string) => systems[n], mode: 'eva', scene: new Scene(), setMode() {},
      atmos: null, surfaceId: body.id, surfaceReady: true,
    };
    const eva = new Eva(g);
    systems.eva = eva;
    eva.init();
    g.events.emit('surface', { id: body.id });
    return { g, eva, virtual, pressed, rocks, place, body, terrain };
  });
}
export type Stage = Awaited<ReturnType<typeof makeGame>>;

/** Air around the suit, as the game has it; the places themselves must not see it, because their map of the sky needs a renderer. */
export const airOf = (body: any) => (body.atmo ? { body, density: (h: number) => Math.exp(-Math.max(0, h) / body.atmo.hR) } : null);

export async function build(stage: Stage, site: SiteBase) {
  site.locate(stage.terrain);
  await site.build();
  site.root.updateMatrixWorld(true);
  site.ready = true;
}

/** Points, triangles, sum and box of the positions, sums of all other attributes, and some points in full */
export function measure(geometry: BufferGeometry, samples = 12) {
  const p = geometry.attributes.position as BufferAttribute, min = [1e9, 1e9, 1e9], max = [-1e9, -1e9, -1e9], sums: Record<string, number[]> = {}, some: Record<string, number[][]> = {};
  const step = Math.max(1, Math.floor(p.count / samples)), at: number[] = [];
  for (let i = 0; i < p.count; i += step) at.push(i);
  for (const [name, attribute] of Object.entries(geometry.attributes)) {
    const a = attribute as BufferAttribute, sum = new Array(a.itemSize).fill(0);
    for (let i = 0; i < a.count; i++) for (let k = 0; k < a.itemSize; k++) sum[k] += a.getComponent(i, k);
    sums[name] = sum;
    if (samples) some[name] = at.filter((i) => i < a.count).map((i) => Array.from({ length: a.itemSize }, (_, k) => a.getComponent(i, k)));
  }
  for (let i = 0; i < p.count; i++) for (let k = 0; k < 3; k++) {
    min[k] = Math.min(min[k], p.getComponent(i, k));
    max[k] = Math.max(max[k], p.getComponent(i, k));
  }
  const index = geometry.index;
  let indexSum = 0;
  if (index) for (let i = 0; i < index.count; i++) indexSum = (indexSum * 31 + index.getX(i)) % 1000003;
  return { points: p.count, triangles: (index ?? p).count / 3, indexSum, min, max, sums, at, samples: samples ? some : undefined };
}

/** Uniforms of our own materials that hold the numbers of a place */
const NUMBERS: Record<string, string[]> = { 'site-rock': ['uR', 'uR2', 'uSf', 'uSt', 'uWet', 'uCl'], 'bruch-eis': ['uOld', 'uFresh', 'uFrost', 'uStain', 'uK', 'uS', 'uGl', 'uPit'], bruchwand: ['uCl', 'uCt'] };
/** Everything visible of a place, in the order in which it was added */
export function describe(site: SiteBase) {
  const meshes: any[] = [];
  site.root.traverse((o) => {
    const m = o as Mesh;
    if (!m.isMesh) return;
    const u = (m.material as any).uniforms, numbers: Record<string, number[]> = {};
    for (const k of NUMBERS[(m.material as any).name] ?? []) {
      const v = u[k].value;
      numbers[k] = typeof v === 'number' ? [v] : v.isColor ? [v.r, v.g, v.b] : v.toArray();
    }
    meshes.push({ name: m.name, parent: m.parent === site.root ? null : m.parent!.name, visible: m.visible, casts: m.castShadow, order: m.renderOrder, matrix: m16(m.matrix), material: (m.material as any).name, defines: (m.material as any).defines && Object.keys((m.material as any).defines), numbers, ...measure(m.geometry) });
  });
  return meshes;
}

export function describePlace(stage: Stage, site: SiteBase) {
  const anchors: Record<string, number[]> = {};
  for (const [name, at] of (site as any).anchors as Map<string, Vector3>) anchors[name] = v3(at);
  return {
    origin: v3(site.origin), quat: q4(site.quat), anchors, meshes: describe(site),
    colliders: ((site as any).cols as any[]).map((c) => ({ surface: c.surface, ...measure(c.mesh.geometry, 0) })),
    rocks: [...stage.rocks.exclude].map((q) => ({ center: v3(q.c), radius: q.r })),
  };
}

export interface Leg { to: [number, number]; run?: boolean; stop?: number }
/** Walks from a point [east, south] along others with the suit itself. Every half second the place of the suit in local axes. */
export function walk(stage: Stage, site: SiteBase, name: string, from: [number, number, number?], legs: Leg[], most = 120) {
  const { g, eva } = stage, start = site.toWorld(from[0], from[2] ?? site.ground(from[0], from[1]), from[1]);
  g.atmos = airOf(stage.body);
  eva.active = true;
  eva.vel.set(0, 0, 0);
  eva.setPose(start, 0);
  // setPose looks for the ground without the obstacles (snap() has already changed the position when it asks for the height).
  if (from[2] !== undefined) eva.pos.copy(start);
  const samples: number[][] = [], arrived: (number | null)[] = [];
  for (const leg of legs) {
    const goal = site.toWorld(leg.to[0], site.ground(leg.to[0], leg.to[1]), leg.to[1]);
    void eva.goTo(goal, { run: leg.run, stop: leg.stop });
    let i = 0;
    for (; i < most / DT && (eva as any).goal; i++) {
      eva.update(DT);
      if (i % 30 === 29) samples.push(v3(site.toLocal(eva.pos)));
    }
    const q = site.toLocal(eva.pos), off = Math.hypot(q.x - leg.to[0], q.z - leg.to[1]);
    arrived.push(off <= (leg.stop ?? 1.2) + 0.05 ? i : null);
  }
  const end = v3(site.toLocal(eva.pos));
  eva.active = false;
  g.atmos = null;
  return { name, from, legs, frames: arrived, end, samples };
}

/** Camera and suit stand at a point in local axes, the lamp shines from there in a direction. */
export function stand(stage: Stage, site: SiteBase, eye: Vector3, look: Vector3, lamp: boolean) {
  const { g, eva } = stage, L = g.lamps[0];
  g.view.pos.copy(site.toWorld(eye.x, eye.y, eye.z));
  g.world.camera.copy(g.view.pos);
  eva.pos.copy(site.toWorld(eye.x, eye.y - 1.7, eye.z));
  eva.active = true;
  L.position.set(0, 0, 0);
  L.target.position.copy(site.dirToWorld(look.clone()));
  L.intensity = lamp ? 1 : 0;
  site.frame();
}

