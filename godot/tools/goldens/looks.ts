// looks.json: what the ground of every body one can land on hands to its shaders, by the classes of the game itself:
// all numbers of the material of the terrain, the look from a height, the tone of the picture and the set of rocks
import { PerspectiveCamera, Texture, Vector3 } from 'three';
import { Assets } from '../../../src/render/assets';
import { Rocks } from '../../../src/render/rocks';
import { loadExtras, Terrain } from '../../../src/render/terrain';
import { LOOKS } from '../../../src/world/looks';
import { heightInit, LANDABLE, type Context, type Instance } from './common';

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
  c.write('looks.json', { metres: METRES, radii: RADII, bodies });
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
