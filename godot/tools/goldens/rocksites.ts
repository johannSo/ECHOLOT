// rocksites.json.gz: the places in Candor Chasma and at Ligeia Mare as the classes of the browser version build them, from the
// true height data and models: anchors, meshes, obstacles, circles without rocks, light in the cave, the veil on its wall, the
// rafts on the methane, how both answer lamp, beat and storm, and walks of the suit through the cave and along the shore.
import { readFileSync } from 'node:fs';
import { gunzipSync } from 'node:zlib';
import { type InstancedBufferAttribute, type Mesh, Texture, Vector3 } from 'three';
import { MarsMat, TitFilm } from '../../../src/entities/creatures';
import Candor from '../../../src/entities/sites/candor';
import { OccVolume, type VolOpts } from '../../../src/entities/sites/common';
import Ligeia from '../../../src/entities/sites/ligeia';
import { SQ } from '../../../src/render/squall';
import { v3, type Context, type Instance } from './common';
import { build, describePlace, makeGame, stand, walk, type Stage } from './sitekit';

const FRAME = 1 / 30;

export default async function (c: Context, me: Instance) {
  // Their pictures are only used by shaders.
  (MarsMat as any).load = async (_: string, __: unknown, o: any) => new MarsMat(new Texture(), new Texture(), o);
  (TitFilm as any).load = async (_: string, __: unknown, o: any) => new TitFilm(new Texture(), new Texture(), o);
  (Candor.prototype as any).volume = async function (_: string, o: VolOpts) {
    return this.own(new OccVolume(new Uint8Array(gunzipSync(readFileSync('src/entities/sites/data/candor_occ.bin'))), o, this.quat));
  };
  c.write('rocksites.json.gz', { frame: FRAME, candor: await candor(me), ligeia: await ligeia(me) });
}

/** Attributes of a mesh with one entry per copy */
const copies = (m: Mesh, name: string) => [...(m.geometry.getAttribute(name) as InstancedBufferAttribute).array];

async function candor(me: Instance) {
  const stage = await makeGame(me, 'candor'), site: any = me.run(() => new Candor(stage.g, stage.place));
  await build(stage, site);
  return me.run(() => {
    const place = describePlace(stage, site), film = site.film as Vector3, out = site.out as Vector3, mat = site.mat;
    const open: number[][] = [], p = new Vector3();
    for (let z = -84; z <= -36; z += 1.5) for (const x of [-90, -84, -76, -70, -64, -56]) for (const h of [0.5, 1.7, 4]) {
      p.set(x, site.oy + h, z);
      open.push([p.x, p.y, p.z, site.vol.open(p)]);
    }
    const knobs = mat.object.children[1] as Mesh, veil = { pts: [...mat.pts].filter((_: number, i: number) => i % 300 < 3), nrm: [...mat.nrm].filter((_: number, i: number) => i % 300 < 3), knobs: { aA: copies(knobs, 'aA'), aN: copies(knobs, 'aN'), aU: copies(knobs, 'aU') } };

    // The lamp on the veil, then darkness, then the answer the story asks for
    const eye = film.clone().addScaledVector(out, 2.4).add(new Vector3(0.6, 0.2, 0.3)), look = film.clone().sub(eye).normalize(), steps: any[] = [];
    const play = (what: string, seconds: number, lamp: boolean) => {
      for (let i = 1; i <= Math.round(seconds / FRAME); i++) {
        stage.g.time += FRAME;
        stand(stage, site, eye, look, lamp);
        site.update(FRAME);
        site.late(FRAME);
        if (i % 30) continue;
        const val: number[] = [...mat.val];
        steps.push({ what, exposure: mat.exposure, boost: site.boost, indoor: site.indoor, values: val.filter((_, k) => k % 97 === 0), bytes: [...mat.state].reduce((s, x) => s + x, 0) });
      }
    };
    play('lamp', 6, true);
    play('dark', 4, false);
    site.api.react();
    play('react', 11, false);

    const indoor: number[][] = [];
    for (const [x, y, z] of [[-71, 1.7, -61], [-70, 1.7, -66], [-71, 1.7, -69], [-69, 1.9, -56], [-60, 1.7, -64], [0, 1.7, 0], [-30, 1.7, -30]]) {
      stand(stage, site, p.set(x, site.ground(x, z) + y, z), look, false);
      site.late(FRAME);
      indoor.push([x, y, z, site.indoor, +mat.object.visible]);
    }

    const [ox, , oz] = place.anchors.overhang, [fx, , fz] = place.anchors.biofilm, inside = (d: number) => [fx + out.x * d, fz + out.z * d] as [number, number];
    const walks = [
      walk(stage, site, 'in', [0, 0], [{ to: [ox, oz], stop: 3, run: true }, { to: inside(1.6), stop: 0.8 }]),
      walk(stage, site, 'out', inside(1.6), [{ to: [ox, oz], stop: 1.2 }, { to: [-24, -14], run: true }, { to: [0, 0], run: true }]),
      walk(stage, site, 'along the walls', [ox, oz], [{ to: [-80, -66] }, { to: [-76, -71] }, { to: [-64, -71] }, { to: [-60, -66] }, { to: [ox, oz] }]),
    ];
    return { ...place, oy: site.oy, seep: null, film: v3(film), out: v3(out), filmOpen: site.filmOpen, open, veil, eye: v3(eye), look: v3(look), steps, indoor, walks };
  });
}

async function ligeia(me: Instance) {
  const stage: Stage = await makeGame(me, 'ligeia'), site: any = me.run(() => new Ligeia(stage.g, stage.place));
  await build(stage, site);
  return me.run(() => {
    const place = describePlace(stage, site), film = site.film, rafts = film.rafts.map((q: any) => ({ ...q })), aB = copies(film.mesh, 'aB'), p = new Vector3();
    const next = Array.from({ length: 400 }, (_, i) => [20 + ((i * 37.7) % 80), -80 + ((i * 53.3) % 90)]);
    const free = next.map(([x, z]) => [x, z, +site.api.free(site.toWorld(x, 0, z), 0.45)]);
    const steps: any[] = [], eye = p.set(place.anchors.shore[0], place.anchors.shore[1] + 1.7, place.anchors.shore[2]).clone(), look = new Vector3(0.7, -0.2, -0.7).normalize();
    const play = (what: string, seconds: number, each?: (i: number) => void) => {
      for (let i = 1; i <= Math.round(seconds / FRAME); i++) {
        stage.g.time += FRAME;
        each?.(i);
        stand(stage, site, eye, look, false);
        site.late(FRAME);
        if (i % 20) continue;
        const u = film.u;
        steps.push({ what, time: stage.g.time, uT: site.u.uT.value, measure: site.u.uF.value.z, beat: site.u.uBeat.value, wind: site.u.uWd.value.toArray(), amps: u.uSwell.value.map((s: any) => s.w), y: film.object.position.y, visible: film.object.visible, aA: copies(film.mesh, 'aA') });
      }
    };
    play('calm', 4);
    site.api.measure(true);
    play('measure', 4);
    site.api.measure(false);
    // The gust front comes nearer, passes, and is gone again.
    const wind = site.dirToWorld(new Vector3(-0.8, 0, 0.6));
    SQ.uSqW.value.copy(wind);
    play('storm', 6, (i) => SQ.uSqA.value.set(300 - i * 3, SQ.uSqA.value.y, Math.min(1, i / 40), 500));
    const storm = { wind: v3(wind), distance: '300 - 3 i', strength: 'min(1, i / 40)', length: 500 };
    SQ.uSqA.value.set(0, 0, 0, 0);
    play('after', 3);
    const [sx, , sz] = place.anchors.shore;
    const walks = [walk(stage, site, 'to the shore', [0, 0], [{ to: [sx, sz], run: true }]), walk(stage, site, 'along the shore', [sx, sz], [{ to: [sx - 20, sz - 14] }, { to: [40, -20], run: true }])];
    return { ...place, sea: site.fy, big: site.big, rafts, aB, free, steps, storm, walks };
  });
}
