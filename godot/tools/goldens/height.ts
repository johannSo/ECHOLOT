// height.json: HeightField.height at 500 points on each of the eleven landable bodies, at three spacings
import { eastNorth, latLonToDir } from '../../../src/core/math';
import { Vector3 } from 'three';
import { cubeDir, dirToCube, hash3, HeightField, noise3 } from '../../../src/world/height';
import { describeInit, heightInit, LANDABLE, v3, type Context, type Instance } from './common';

const POINTS = 500;
const SPACINGS = [0.3, 5, 100];

export default async function (c: Context, me: Instance) {
  const bodies: any[] = [];
  for (const body of LANDABLE) {
    const init = await heightInit(body.id);
    me.run(() => bodies.push(exportBody(c, init, body.R)));
  }
  const random = c.rng(99);
  const between = (a: number, b: number) => a + (b - a) * random();
  const integer = () => Math.floor(between(-2e6, 2e6));
  const helpers = {
    hash3: Array.from({ length: 40 }, () => [integer(), integer(), integer(), integer()]).map((a) => [...a, hash3(a[0], a[1], a[2], a[3])]),
    noise3: Array.from({ length: 40 }, (_, i) => [between(-1e4, 1e4), between(-1e4, 1e4), between(-1e4, 1e4), i % 5]).map((a) => [...a, noise3(a[0], a[1], a[2], a[3])]),
    cubeDir: Array.from({ length: 24 }, (_, i) => {
      const out = [0, 0, 0], u = between(-1, 1), v = between(-1, 1);
      cubeDir(i % 6, u, v, out);
      return { f: i % 6, u, v, dir: out, back: dirToCube(out[0], out[1], out[2]) };
    }),
  };
  c.write('height.json.gz', { spacings: SPACINGS, columns: ['x', 'y', 'z', ...SPACINGS.flatMap((s) => [`h@${s}`, `alb@${s}`, `rock@${s}`, `pad@${s}`])], bodies, helpers });
}

function exportBody(c: Context, init: Awaited<ReturnType<typeof heightInit>>, R: number) {
  const field = new HeightField(init);
  const points: Vector3[] = [];
  const kinds: string[] = [];
  const add = (kind: string, d: Vector3) => {
    points.push(d);
    kinds.push(kind);
  };
  // spiral in metres around a point: from half a metre out to `reach`, evenly spread over the magnitudes
  const around = (kind: string, lat: number, lon: number, reach: number, count: number, phase: number) => {
    const up = latLonToDir(lat, lon), { east, north } = eastNorth(up);
    for (let i = 0; i < count; i++) {
      const r = 0.5 * Math.pow(reach / 0.5, i / (count - 1)), a = phase + i * 2.399963229728653;
      add(kind, up.clone().addScaledVector(east, (Math.cos(a) * r) / R).addScaledVector(north, (Math.sin(a) * r) / R).normalize());
    }
  };
  const targets = [
    ...init.sites.map((s) => ({ kind: 'site ' + s.name, lat: s.lat, lon: s.lon, reach: s.sizeMeters * 0.75 })),
    ...init.pads.map((p, i) => {
      // additive pads sit beside the place; aim at their own centre
      const [e, n] = p.off ?? [0, 0], up = latLonToDir(p.lat, p.lon), { east, north } = eastNorth(up);
      const d = up.clone().addScaledVector(east, e / R).addScaledVector(north, n / R).normalize();
      return { kind: `pad ${i}`, lat: (Math.asin(d.y) * 180) / Math.PI, lon: (Math.atan2(-d.z, d.x) * 180) / Math.PI, reach: Math.max(p.hx ?? 0, p.hz ?? 0) + p.r1 * 1.3 };
    }),
  ];
  const near = targets.length ? 320 : 0;
  targets.forEach((t, i) => around(t.kind, t.lat, t.lon, t.reach, Math.floor(near / targets.length), i));
  // the rest evenly over the whole body, poles and the seam at 180° included
  for (const d of [[0, 1, 0], [0, -1, 0], [-1, 0, 0], [1, 0, 0], [0, 0, 1], [0, 0, -1]]) add('axis', new Vector3(d[0], d[1], d[2]));
  const rest = POINTS - points.length;
  for (let i = 0; i < rest; i++) {
    const y = 1 - (2 * (i + 0.5)) / rest, r = Math.sqrt(1 - y * y), a = i * 2.399963229728653;
    add('global', new Vector3(Math.cos(a) * r, y, Math.sin(a) * r).normalize());
  }
  // height() keeps crater wall roughness (WALL) in the module and only resets the octaves it looks at. A call at 0.3 m
  // spacing looks at every octave: with one before each measurement the values cannot depend on the order.
  const clear = (d: Vector3) => field.height(d.x, d.y, d.z, 0.3);
  const rows = points.map((d) => [...v3(d), ...SPACINGS.flatMap((s) => {
    clear(d);
    const h = field.height(d.x, d.y, d.z, s);
    return [h, field.alb, field.rock, field.pad];
  })]);
  clear(points[0]);
  // the same points in a row without clearing, as the terrain worker calls them
  let carried = 0, largest = 0;
  for (const [k, s] of SPACINGS.entries()) points.forEach((d, i) => {
    const e = Math.abs(field.height(d.x, d.y, d.z, s) - rows[i][3 + k * 4]);
    if (e > 0) carried++;
    largest = Math.max(largest, e);
  });
  clear(points[0]);
  if (carried) c.log(`${init.id} ${points.length} points, order matters for ${carried}, up to ${largest.toExponential(2)} m`);
  return { id: init.id, init: describeInit(init), groups: kinds.reduce<[string, number][]>((g, k) => { if (g.at(-1)?.[0] === k) g.at(-1)![1]++; else g.push([k, 1]); return g; }, []), rows };
}
