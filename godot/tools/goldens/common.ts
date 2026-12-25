// Small helpers shared by the exporters.
import type { Matrix4, Quaternion, Vector3 } from 'three';
import { Assets } from '../../../src/render/assets';
import { BODY } from '../../../src/world/bodies';
import type { HeightInit } from '../../../src/world/height';
import { PLACES } from '../../../src/world/places';

export interface Instance {
  env: any;
  module: any;
  run<T>(f: () => T): T;
  free(): void;
}
export interface Context {
  home: string;
  part: string | null;
  log(...a: unknown[]): void;
  macro(): Promise<void>;
  rng(seed: number): () => number;
  /** further options go to makeEnv in tests/baseline/env.mjs */
  fresh(o?: { seed?: number; lang?: 'de' | 'en'; name?: string; store?: Map<string, string>; dom?: boolean; hash?: string }): Promise<Instance>;
  write(file: string, data: unknown): void;
}

export const v3 = (v: Vector3) => [v.x, v.y, v.z];
export const q4 = (q: Quaternion) => [q.x, q.y, q.z, q.w];
export const m16 = (m: Matrix4) => [...m.elements];

/** The eleven bodies one can land on, in the order of BODIES. */
export const LANDABLE = Object.values(BODY).filter((b) => b.landable && b.style);

/** Height data exactly as Game.loadSurface puts it together, read by the game's own loader. */
export async function heightInit(id: string): Promise<HeightInit> {
  const assets: Assets = Object.assign(Object.create(Assets.prototype), { base: '/assets/', cache: new Map() });
  const heights = await assets.bodyHeights(id);
  const body = BODY[id];
  const pads = PLACES.filter((p) => p.body === id).flatMap((p) => p.pads);
  return { id, style: body.style ?? 'ice', R: body.R, global: heights.global, sites: heights.sites, pads, seaLevel: heights.seaLevel };
}

/** What a test needs to rebuild a HeightInit: everything except the raw height data, plus a sum to check the loading. */
export function describeInit(init: HeightInit) {
  const sum = (a: Int16Array) => a.reduce((s, x) => s + x, 0);
  const { global, sites, ...rest } = init;
  return {
    ...rest,
    seaLevel: init.seaLevel ?? null,
    global: { w: global.w, h: global.h, scale: global.scale, offset: global.offset, sum: sum(global.data) },
    sites: sites.map((s) => ({ name: s.name, lat: s.lat, lon: s.lon, sizeMeters: s.sizeMeters, res: s.res, scale: s.scale, offset: s.offset, sum: sum(s.data) })),
  };
}
