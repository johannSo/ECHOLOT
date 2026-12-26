// shipfx.json.gz: glow of the entry, rolling cloud of dust and light cones in haze as entities/shipView.ts hands them to its
// picture (late, effects, dust, called on a ship without models), and the noise of entities/ship/fx.ts
import { Color, Matrix4, Object3D, Quaternion, Vector3 } from 'three';
import { eastNorth, latLonToDir, lookQuat } from '../../../src/core/math';
import { ShipFx } from '../../../src/entities/ship/fx';
import { ShipView } from '../../../src/entities/shipView';
import { U } from '../../../src/render/shared';
import { BODY } from '../../../src/world/bodies';
import { v3, q4, type Context, type Instance } from './common';

const DT = 1 / 30, REF = 2.5;

export default async function (c: Context, me: Instance) {
  c.write('shipfx.json.gz', me.run(() => ({ dt: DT, refLum: REF, entry: ['mars', 'titan', 'jupiter', 'earth'].map(entry), landing: ['moon', 'mars', 'titan'].map(landing), haze: haze(), noise: noise() })));
}

/** A ship view without models, for one body. */
function view(id: string, extra: Record<string, unknown> = {}) {
  U.uSunColor.value.set(2, 1.8, 1.6);
  const up = latLonToDir(12, 40), b = BODY[id], { north } = eastNorth(up);
  const ship = { pos: up.clone().multiplyScalar(b.R + 3000), quat: lookQuat(north, up), vel: new Vector3(), feet: [0, 1, 2, 3].map(() => new Vector3()), alt: 3000, radarAlt: 3000, pressure: 0, landed: false, lights: false, hatch: 0, heatFlux: 0 };
  const g: any = {
    settings: { quality: 'mittel' }, renderer: { extensions: { has: () => true } }, pipeline: { refLum: REF }, mode: 'flight', time: 0, ship, surfaceId: id,
    lamps: [{ intensity: 0 }, { intensity: 0 }], get: () => undefined,
    terrain: { R: b.R, heightAt: () => 0 }, world: { ref: b, camera: ship.pos.clone(), place(o: Object3D, p: Vector3) { o.position.copy(p).sub(g.world.camera); }, rel: (p: Vector3, out: Vector3) => out.copy(p).sub(g.world.camera) }, ...extra,
  };
  const heatU = { shGlow: { value: new Color(0, 0, 0) }, shFlow: { value: new Vector3() }, shInv: { value: new Matrix4() } }, V: any = Object.create(ShipView.prototype), seen = { cockpit: 0 };
  Object.assign(V, {
    g, pos: ship.pos.clone(), systems: { hullT: 260, thrust: [0, 0, 0], lift: 0, nozzleT: 0, liftT: 0 }, ext: { ready: true, group: new Object3D(), heatU, update() {} }, cockpit: { ready: false, late: (_: number, h: number) => (seen.cockpit = h) },
    mark: { live: true, origin: ship.pos.clone(), update() {} }, fx: new ShipFx(g, []), look3: {}, inside: false, pow: 1, lampK: 0, body: '', hmOk: false, hmAt: -1, dustK: 0, cloud: { a: 0, r: 7, age: 0 }, hit: new Vector3(), nextA: new Vector3(), anchor: new Vector3(),
    frameE: new Vector3(), frameS: new Vector3(), frameU: new Vector3(0, 1, 0), hmNext: new Float32Array(32 * 32), lamps() {}, lights() {}, startMark() {},
  });
  return { g, V, F: V.fx, ship, seen, up, north };
}

function entry(id: string) {
  const { g, V, F, ship, seen, up, north } = view(id), samples = [];
  for (let i = 0; i < 40; i++) {
    const hullT = 700 + 45 * i, gas = 0.4 + 0.75 * Math.abs(Math.sin(i * 0.37));
    V.systems.hullT = hullT;
    ship.heatFlux = Math.pow(hullT * gas, 4) / 1.9e7;
    ship.vel.copy(north).multiplyScalar(i % 9 === 8 ? 0 : 4000).addScaledVector(up, -90 * i);
    ship.quat.copy(lookQuat(north, up)).multiply(new Quaternion().setFromAxisAngle(new Vector3(1, 0, 0), 0.03 * i)).multiply(new Quaternion().setFromAxisAngle(new Vector3(0, 0, 1), 0.02 * i));
    V.inside = i % 5 === 4;
    g.mode = i === 30 ? 'menu' : 'flight';
    ship.landed = i === 25;
    V.late(DT);
    const u = V.ext.heatU, H = F.hU;
    samples.push({
      hullT, heatFlux: ship.heatFlux, vel: v3(ship.vel), quat: q4(ship.quat), inside: V.inside, mode: g.mode, landed: ship.landed, cockpit: seen.cockpit, flow: v3(u.shFlow.value), glow: u.shGlow.value.toArray(), shown: F.heat.visible,
      gas: F.heat.visible ? { flow: v3(H.uFlow.value), heat: H.uHeat.value.toArray(), hot: H.uHot.value.toArray(), mid: H.uMid.value.toArray(), cool: H.uCool.value.toArray(), lum: H.uLum.value } : null,
    });
  }
  return { id, sun: U.uSunColor.value.toArray(), samples };
}

/** Down to the ground with the lift engines, touching down, engines off; every tenth frame. */
function landing(id: string) {
  const { V, F, ship, up } = view(id), p0 = BODY[id].atmo?.p0 ?? 0, samples = [];
  let touched = false;
  for (let i = 0; i < 900; i++) {
    const t = i * DT, alt = Math.max(0, 60 - 5 * t), lift = alt > 0 ? 0.55 + 0.3 * Math.sin(t) : Math.max(0, 0.4 - (t - 12) * 0.8);
    ship.pressure = p0;
    ship.alt = ship.radarAlt = alt;
    ship.pos.copy(up).multiplyScalar(BODY[id].R + alt + 3);
    V.pos.copy(ship.pos);
    V.g.world.camera.copy(ship.pos);
    V.systems.lift = lift;
    if (alt === 0 && !touched) {
      touched = ship.landed = true;
      // The handler of "touchdown" in init, which needs the models.
      if (ship.pressure > 60) V.cloud.a = Math.min(1, V.cloud.a + 0.1 * 1.4);
    }
    V.late(DT);
    if (i % 10) continue;
    const D = F.dU;
    samples.push({ i, alt, lift, a: V.cloud.a, r: V.cloud.r, age: V.cloud.age, shown: F.dust.visible, grains: F.grains.visible, uC: F.dust.visible ? D.uC.value.toArray() : null, uD: F.dust.visible ? D.uD.value.toArray() : null });
  }
  return { id, pressure: p0, touch: 1.4, samples };
}

function haze() {
  const all = [];
  for (const [id, pressure, clouds] of [['titan', 1.4e5, null], ['titan', 100, null], ['venus', 1e5, { id: 'venus', here: 0.5, visibility: 300 }], ['venus', 1e5, { id: 'venus', here: 0.5, visibility: 20 }], ['jupiter', 1e5, { id: 'saturn', here: 1, visibility: 300 }], ['jupiter', 1e5, { id: 'jupiter', here: 0.005, visibility: 300 }], ['moon', 0, null]] as const)
    for (const lamps of [0, 5]) {
      const { V, F, ship, g } = view(id, { get: (n: string) => (n === 'clouds' ? clouds ?? undefined : undefined) });
      ship.pressure = pressure;
      g.lamps[0].intensity = lamps;
      V.lampK = 1;
      V.late(DT);
      all.push({ id, pressure, clouds, lamps, shown: F.beam.visible, fog: F.beam.visible ? F.bU.uFog.value : 0 });
    }
  return all;
}

function noise() {
  const data = (view('moon').F.noise.image as { data: Uint8Array }).data;
  return { sum: data.reduce((s, x) => s + x, 0), every: 97, values: Array.from(data).filter((_, i) => i % 97 === 0) };
}
