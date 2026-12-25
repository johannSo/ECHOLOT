// icesites.json.gz: the places in Conamara Chaos, in Damascus Sulcus, on Verona Rupes and on the clear ice of Triton as the
// classes of the browser version build them, from the true height data and models: anchors, meshes, obstacles, circles without
// rocks, numbers of the materials, the fans and the choir with their state, how all of it answers the story, and walks of the suit.
import { AnimationClip, Color, type InstancedMesh, type Mesh, type Points, Texture, Vector3 } from 'three';
import { EncFan, TriChoir } from '../../../src/entities/creatures';
import Conamara from '../../../src/entities/sites/conamara';
import Damascus from '../../../src/entities/sites/damascus';
import { blocks, fbm, lump, noise, rnd, smooth } from '../../../src/entities/sites/icekit';
import TritonFeld from '../../../src/entities/sites/triton_feld';
import Verona from '../../../src/entities/sites/verona';
import { U } from '../../../src/render/shared';
import { v3, type Context, type Instance } from './common';
import { build, describePlace, loadModel, makeGame, measure, stand, walk, type Stage } from './sitekit';

const FRAME = 1 / 30, LIGHT = 0.013;

/** What the choir draws into its picture: x, y, x, y, width, red, green, blue of every stroke */
const strokes: number[][] = [];

export default async function (c: Context, me: Instance) {
  // The pictures of the creatures are only used by shaders.
  (EncFan as any).load = async (_: string, __: unknown, o: any) => {
    const scene = await loadModel('creatures/enc_fan.glb'), geometries: any = {};
    scene.updateMatrixWorld(true);
    scene.traverse((o) => {
      if ((o as Mesh).isMesh) geometries[o.name] = (o as Mesh).geometry.clone().applyMatrix4(o.matrixWorld);
    });
    return new EncFan(geometries, new Texture(), new Texture(), new Texture(), o);
  };
  (TriChoir as any).load = async (_: string, __: unknown, o: any) => new TriChoir(new Texture(), o);
  (document as any).createElement = () => {
    let from = [0, 0], to = [0, 0];
    const pen: any = { fillRect() {}, save() {}, restore() {}, beginPath() {}, rect() {}, clip() {}, moveTo: (x: number, y: number) => { from = [x, y]; }, lineTo: (x: number, y: number) => { to = [x, y]; } };
    pen.stroke = () => strokes.push([...from, ...to, pen.lineWidth, ...pen.strokeStyle.match(/\d+/g).map(Number)]);
    return { width: 0, height: 0, getContext: () => pen };
  };
  c.write('icesites.json.gz', { frame: FRAME, light: LIGHT, kit: me.run(kit), conamara: await conamara(me), damascus: await damascus(me), verona: await verona(me), triton_feld: await triton(me) });
}

async function stageFor(me: Instance, id: string): Promise<Stage> {
  const stage = await makeGame(me, id);
  Object.assign(stage.g.pipeline, { refLum: LIGHT, h: 1080, expMax: 1e9 });
  stage.g.view.fov = 62;
  return stage;
}

/** The noises and the generator from which everything is made */
function kit() {
  const r = rnd(41), at = Array.from({ length: 60 }, (_, i) => [(i * 7.37) % 23 - 11, (i * 3.91) % 17 - 8, (i * 5.3) % 9 - 4]);
  return {
    random: Array.from({ length: 20 }, r),
    noises: at.map(([x, y, z]) => [x, y, z, noise(x, y, z), fbm(x, y, z), fbm(x, y, z, 3), blocks(x, y, 7), blocks(x, y, 101, 0.09), blocks(x, y, 178, 0.22, 0.5), smooth(2, -3, x)]),
    lumps: [[1, 14, 18, 11], [8, 14, 10, 6]].map((o) => ({ options: o, ...measure((lump as any)(...o)) })),
  };
}

const steps = (seconds: number, every: number, each: () => void, note: () => void) => {
  for (let i = 1; i <= Math.round(seconds / FRAME); i++) {
    each();
    if (i % every === 0) note();
  }
};

async function conamara(me: Instance) {
  const stage = await stageFor(me, 'conamara'), site: any = me.run(() => new Conamara(stage.g, stage.place));
  await build(stage, site);
  return me.run(() => {
    const place = describePlace(stage, site), notes: any[] = [];
    const note = (what: string) => notes.push({ what, dome: site.dome.rotation.x, capsule: site.cap.visible, rope: site.rope.visible, gates: site.gates.map((o: any) => o.position.x), lights: site.lit.map((l: any) => l.m.emissiveIntensity), solid: [...stage.eva.colliders].some((q: any) => q.mesh === site.capCol) });
    const play = (what: string, seconds: number) => steps(seconds, 15, () => site.update(FRAME), () => note(what));
    play('closed', 1);
    const [cx, , cz] = place.anchors.capsule, [rx, , rz] = place.anchors.crack;
    const walks = [
      walk(stage, site, 'to the capsule', [0, 0], [{ to: [cx + 6, cz] }, { to: [cx, cz], stop: 1 }]),
      walk(stage, site, 'back from the capsule', [cx, cz, place.anchors.capsule[1] + 0.2], [{ to: [cx + 8, cz] }, { to: [0, 0], run: true }]),
      walk(stage, site, 'to the crack', [0, 0], [{ to: [-46, -9], run: true }, { to: [rx, rz] }, { to: [-66, -20] }]),
      walk(stage, site, 'back from the crack', [rx, rz], [{ to: [-46, -9] }, { to: [0, 0], run: true }]),
    ];
    site.api.openCapsule();
    play('open', 4);
    site.api.capsuleGone(true);
    play('gone', 2);
    site.api.capsuleGone(false);
    play('back', 2);
    return { ...place, notes, walks };
  });
}

async function damascus(me: Instance) {
  const stage = await stageFor(me, 'damascus'), site: any = me.run(() => new Damascus(stage.g, stage.place));
  await build(stage, site);
  return me.run(() => {
    const place = describePlace(stage, site), fan = site.fan, points = pointsOf(site);
    const fans = fan.items.map((i: any) => ({ matrix: [...i.m.elements], normal: v3(i.n), rhythm: i.f, variant: i.v })), notes: any[] = [], order: number[][] = [];
    const large = [0, 1, 2, 3, 4, 5, 6].map((i) => { const p = site.api.fan(i); return p ? v3(site.toLocal(p)) : null; });
    const sky = new Color(0.0021, 0.0016, 0.0009), crack = place.anchors.crack, view = place.anchors.fans, eye = new Vector3(), look = new Vector3(0.6, -0.3, -0.7).normalize();
    const play = (what: string, seconds: number, from: number[], to: number[]) => {
      let i = 0;
      const n = seconds / FRAME;
      steps(seconds, 15, () => {
        const k = ++i / n;
        eye.set(from[0] + (to[0] - from[0]) * k, from[1] + 1.7 + (to[1] - from[1]) * k, from[2] + (to[2] - from[2]) * k);
        stage.g.time += FRAME;
        U.uAmbSky.value.copy(sky);
        stand(stage, site, eye, look, false);
        site.late(FRAME);
      }, () => {
        const s = U.uAmbSky.value;
        notes.push({ what, eye: v3(eye), sky: [s.r, s.g, s.b], light: site.lum.value, glow: site.glow.value, boost: site.boost, visible: fan.object.visible, intensity: fan.intensity, fanGlow: fan.u.uGlow.value, beat: fan.u.uBeat.value, size: site.jet.uniforms.uPx.value });
        order.push(fan.items.map((q: any) => fans.findIndex((f: any) => f.rhythm === q.f)));
      });
    };
    play('down', 6, crack, view);
    site.api.pulse(2);
    play('pulse', 5, view, view);
    site.api.pulse(0);
    play('rest', 3, view, crack);
    play('far', 1, [0, 24000, 0], [0, 30000, 0]);
    // Into the crevice and along it to the pulpit before the colony, as the story leads, and out again
    const [ax, , az] = crack, [bx, , bz] = view;
    const inside = (k: number) => [ax + (bx - ax) * k, az + (bz - az) * k] as [number, number];
    const walks = [
      walk(stage, site, 'into the crevice', [0, 0], [{ to: [ax, az], run: true }, { to: inside(0.5) }, { to: inside(0.93), stop: 1.4 }]),
      walk(stage, site, 'out of the crevice', [...inside(0.93), place.anchors.fans[1] - 1], [{ to: inside(0.5) }, { to: [ax, az] }, { to: [0, 0], run: true }]),
    ];
    return { ...place, points, fans, large, notes, order, look: v3(look), sky: [sky.r, sky.g, sky.b], walks };
  });
}

/** What is drawn as points */
function pointsOf(site: any) {
  const found: any[] = [];
  site.root.traverse((o: any) => {
    if ((o as Points).isPoints) found.push({ name: o.name, order: o.renderOrder, ...measure(o.geometry) });
  });
  return found;
}

async function verona(me: Instance) {
  const stage = await stageFor(me, 'verona'), site: any = me.run(() => new Verona(stage.g, stage.place));
  await build(stage, site);
  return me.run(() => {
    const place = describePlace(stage, site), ground: number[][] = [];
    for (let x = -120; x <= 120; x += 13.7) for (let z = -120; z <= 120; z += 13.7) ground.push([x, z, site.ground(x, z)]);
    const [ex, , ez] = place.anchors.edge;
    const walks = [
      walk(stage, site, 'to the edge', [0, 0], [{ to: [ex, ez], stop: 1.4 }]),
      walk(stage, site, 'back from the edge', [ex * 0.97, ez * 0.97], [{ to: [0, 0], run: true }]),
      walk(stage, site, 'to the wall behind', [0, 0], [{ to: [-ex * 0.6, -ez * 0.6], run: true }, { to: [0, 0], run: true }]),
    ];
    return { ...place, points: pointsOf(site), lip: [-46, -20, -5, 0, 5, 20, 46].map((q) => [q, site.lip(q)]), ground, walks };
  });
}

async function triton(me: Instance) {
  const stage = await stageFor(me, 'triton_feld'), { g } = stage, plain = g.assets.model, knocks: number[] = [];
  g.assets.model = async (path: string) => ({ ...(await plain(path)), animations: path.includes('knocker') ? [new AnimationClip('knock', 1.600000023841858, []), new AnimationClip('switch_on', 0.20000000298023224, [])] : [] });
  strokes.length = 0;
  const site: any = me.run(() => new TritonFeld(g, stage.place));
  g.events.on('knock', () => knocks.push(g.time));
  await build(stage, site);
  return me.run(() => {
    const place = describePlace(stage, site), choir = site.choir, u = choir.uniforms, ice = site.ice.uniforms, notes: any[] = [], neptune = v3(g.world.bodyPos('neptune'));
    const rosettes = choir.near.map((n: any) => [n.x, n.y, n.z, n.s, n.rot, n.v, n.id]);
    const sum = new Array(8).fill(0);
    for (const s of strokes) s.forEach((x, i) => (sum[i] += x));
    const picture = { count: strokes.length, sum, some: strokes.filter((_, i) => i % 197 === 0) };
    U.uSunDir.value.copy(g.world.sunDir);
    U.uSunColor.value.setRGB(0.9, 0.8, 0.7);
    const [kx, ky, kz] = place.anchors.klareis, eye = new Vector3(), look = new Vector3(-0.5, -0.4, -0.7).normalize();
    const near = () => choir.nearMeshes.map((m: InstancedMesh) => [...(m.geometry.getAttribute('aA') as any).array.slice(0, (m.geometry as any).instanceCount * 4)]);
    const play = (what: string, seconds: number, lamp = false, away = 0) => steps(seconds, 15, () => {
      g.time += FRAME;
      eye.set(kx + 9 + away, ky + 1.7, kz - 2);
      stand(stage, site, eye, look, lamp);
      site.update(FRAME);
      site.late(FRAME);
    }, () => notes.push({
      what, time: g.time, choir: { light: u.uInt.value, body: u.uBody.value, lamp: u.uLampK.value, front: v3(u.uFront.value), glow: u.uGlow.value, answer: u.uAnswer.value, beat: u.uBeat.value, origin: u.uOrigin.value.toArray(), cam: v3(u.uCam.value), lampOn: u.uLampOn.value },
      ice: { light: ice.uLum.value, hit: ice.uHit.value.toArray(), soft: ice.uSoft.value, neptune: ice.uNep.value.toArray(), colour: [ice.uNepCol.value.r, ice.uNepCol.value.g, ice.uNepCol.value.b], haze: v3(site.haze.value) },
      exposure: g.pipeline.expMax, indicator: site.ind.emissiveIntensity, knocker: site.knock.visible,
      clips: Object.fromEntries(Object.entries(site.acts).map(([name, a]: any) => [name, a.isRunning() || a.paused ? a.time : null])),
      near: near(),
    }));
    play('calm', 2);
    site.api.mood('silent');
    play('silent', 3);
    play('lamp', 2, true);
    site.api.mood('calm');
    site.api.knocker(true);
    play('knocker', 5);
    site.api.mood('answer');
    site.api.wave();
    play('wave', 4);
    play('wave far', 24);
    site.api.packKnocker();
    play('packed', 2);
    play('away', 1, false, 4000);
    const [px, , pz] = place.anchors.klopfer, [lx, , lz] = place.anchors.landing;
    const walks = [
      walk(stage, site, 'onto the ice', [lx, lz], [{ to: [kx, kz], run: true }, { to: [px + 1.6, pz + 1.2], stop: 0.8 }]),
      walk(stage, site, 'back to the shore', [px + 1.6, pz + 1.2, ky + 0.2], [{ to: [kx, kz] }, { to: [lx, lz], run: true }]),
    ];
    const blocksOnIce = ice.uBl.value.map((v: any) => v.toArray()), colonies = ice.uKol.value.map((v: any) => v.toArray());
    return { ...place, neptune, clear: v3(u.uClear.value), rosettes, picture, colonies, blocksOnIce, lake: v3(ice.uLake.value), offset: v3(ice.uOff.value), sun: v3(g.world.sunDir), sunE: g.world.sunE(), look: v3(look), notes, knocks, walks };
  });
}
