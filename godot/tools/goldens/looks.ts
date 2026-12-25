// looks.json: what the ground of every body one can land on hands to its shaders, by the classes of the game itself:
// all numbers of the material of the terrain, the look from a height, the tone of the picture and the set of rocks; and a small volume of cave light, whose data are made up
import { Matrix4, PerspectiveCamera, Quaternion, Texture, Vector3 } from 'three';
import { OccVolume } from '../../../src/entities/sites/common';
import { Assets } from '../../../src/render/assets';
import { Rocks } from '../../../src/render/rocks';
import { loadExtras, Terrain } from '../../../src/render/terrain';
import { LOOKS } from '../../../src/world/looks';
import { heightInit, LANDABLE, m16, q4, v3, type Context, type Instance } from './common';

/** Heights above the reference radius, in m or (ending in R) in radii */
const METRES = [2, 250, 600, 1500, 3000, 5000, 60000];
const RADII = [0.3, 0.6, 1, 1.4, 2, 2.5, 3];

// No tile is ever finished here (run.mjs gives an idle Worker), so nothing is drawn or uploaded.
const renderer = { properties: { get: () => ({ __webglTexture: true }) }, initTexture() {} };

export default async function (c: Context, me: Instance) {
  const assets: any = Object.assign(Object.create(Assets.prototype), { base: '/assets/', cache: new Map() });
  const pictures: string[] = [];
  assets.texture = async (path: string) => {
    pictures.push(path);
    return new Texture();
  };
  const bodies: any[] = [];
  for (const body of LANDABLE) {
    const init = await heightInit(body.id), look = LOOKS[body.style ?? 'ice'] ?? LOOKS.ice;
    pictures.length = 0;
    const extras = await loadExtras(assets, body.id, look);
    me.run(() => bodies.push({ id: body.id, style: body.style, relief: pictures[0], look, extras: { ...extras, relief: undefined }, ...measure(init, look, extras) }));
  }
  const cave = me.run(() => caveLight(c));
  c.write('looks.json', { metres: METRES, radii: RADII, bodies, cave });
}

/** Light inside of a cave: OccVolume with random bytes, tilted in a tilted place */
function caveLight(c: Context) {
  const next = c.rng(5), grid: [number, number, number] = [4, 3, 5], data = Uint8Array.from({ length: 4 * 3 * 5 * 8 }, () => Math.floor(next() * 256));
  const min = new Vector3(-28, -2, -26), max = new Vector3(28, 19, 18);
  const matrix = new Matrix4().compose(new Vector3(12, -3, 40), new Quaternion().setFromAxisAngle(new Vector3(1, 2, -0.5).normalize(), 0.7), new Vector3(1.2, 1.2, 1.2));
  const place = new Quaternion().setFromAxisAngle(new Vector3(-1, 0.3, 2).normalize(), 1.9), volume = new OccVolume(data, { min, max, grid, matrix }, place);
  const points = Array.from({ length: 200 }, () => {
    const p = new Vector3(...([0, 1, 2].map((i) => min.getComponent(i) + (next() * 1.2 - 0.1) * (max.getComponent(i) - min.getComponent(i))) as [number, number, number])).applyMatrix4(matrix);
    return [p.x, p.y, p.z, volume.open(p)];
  });
  return {
    grid, data: [...data], min: v3(min), max: v3(max), matrix: m16(matrix), place: q4(place), points,
    uOv: [...volume.u.uOv.value.elements], uOn: [...volume.u.uOn.value.elements], uO0: v3(volume.u.uO0.value), uO1: v3(volume.u.uO1.value),
    uOs: [...volume.u.uOs.value.image.data], uOg: [...volume.u.uOg.value.image.data],
  };
}

/** Plain numbers of a uniform, null for a picture */
function plain(value: any): number | number[] | null {
  if (typeof value === 'number') return value;
  return value?.isVector2 || value?.isVector3 || value?.isVector4 ? value.toArray() : null;
}

function measure(init: any, look: any, extras: any) {
  const terrain = new Terrain(init, new Texture(), look, new Texture() as any, new Texture() as any, 2, extras), un = terrain.mat.uniforms;
  const uniforms: Record<string, unknown> = {};
  for (const name of ['uMapGain', 'uSizes', 'uMeans', 'uRange', 'uSea', 'uL1', 'uL2', 'uL3', 'uTint', 'uBright', 'uDark', 'uTintA', 'uTintB', 'uSkyTint', 'uStrata', 'uCast', 'uSalt', 'uWet']) {
    if (!un[name]) throw new Error(`the terrain has no ${name}`);
    uniforms[name] = plain(un[name].value);
  }
  const camera = new PerspectiveCamera(60, 16 / 9, 0.05, 1e13), at = new Vector3();
  const world: any = { camera: at, sunDir: new Vector3(0, 1, 0), sunDist: 1.496e11, ref: { id: init.id } };
  const game: any = {
    terrain, world, mode: 'flight', surfaceId: init.id, surfaceReady: false, settings: { quality: 'mittel' },
    pipeline: {}, scene: { add() {} }, events: { on() {} },
  };
  const rocks = new Rocks(game);
  const heights = [...METRES, ...RADII.map((r) => r * init.R)].map((height) => {
    at.set(0, init.R + height, 0);
    terrain.update(world, camera, renderer);
    rocks.late(1 / 60);
    const { sceneGain, contrast, keepGrain } = game.pipeline;
    return { height, fern: plain(un.uFern.value), fern2: plain(un.uFern2.value), hue: plain(un.uFernC.value), tone: [sceneGain, contrast, keepGrain] };
  });
  return { uniforms, heights };
}
