// ephemeris.json: bodies and world model · rng.json: mulberry32 · math.json: helpers of core/math.ts and three.js operations
import { Euler, Matrix4, Quaternion, Vector3 } from 'three';
import * as math from '../../../src/core/math';
import { AU, BODIES, BODY } from '../../../src/world/bodies';
import { JD_START, raDecToInertial, World } from '../../../src/world/world';
import { m16, q4, v3, type Context, type Instance } from './common';

const DATES = [JD_START - 10957.5, JD_START - 3652.377, JD_START, JD_START + 3652.623, JD_START + 10957.5];
const REFS = ['earth', 'moon', 'mars', 'europa', 'titan', 'miranda', 'triton', 'sun'];

export default async function (c: Context, me: Instance) {
  me.run(() => {
    c.write('ephemeris.json', ephemeris(c.rng(777)));
    c.write('rng.json', { algorithm: 'mulberry32', seeds: [1, 12345].map((seed) => ({ seed, values: Array.from({ length: 1000 }, c.rng(seed)) })) });
  });
  const english = await c.fresh({ lang: 'en' });
  c.write('math.json', { ...me.run(() => mathSamples(c.rng(4242))), format: { de: format(), en: english.module.format() } });
}

function ephemeris(random: () => number) {
  const world = new World();
  const between = (a: number, b: number) => a + (b - a) * random();
  const vector = (size: number) => new Vector3(between(-size, size), between(-size, size), between(-size, size));
  const camera = new Vector3(1.2e11, -3.4e10, 5.6e10);
  const dates = DATES.map((jd) => {
    world.setRef('earth');
    world.jd = jd;
    world.update(0);
    const inertial = Object.fromEntries(BODIES.map((b) => [b.id, { pos: v3(world.inertialPos(b.id)), quat: q4(world.inertialQuat(b.id)) }]));
    const refs = REFS.map((id) => {
      world.camera.copy(camera); // only matters for sunDir while the reference body is the sun
      world.setRef(id);
      const at = vector(BODY[id].R * 3);
      return {
        ref: id,
        inertToRef: q4(world.inertToRef),
        sunDir: v3(world.sunDir),
        sunDist: world.sunDist,
        sunE: world.sunE(),
        at: v3(at),
        sunEAt: world.sunE(at),
        lightDelayToEarth: world.lightDelayToEarth(at),
        bodies: Object.fromEntries(BODIES.map((b) => [b.id, { pos: v3(world.bodyPos(b.id)), quat: q4(world.bodyQuat(b.id)) }])),
      };
    });
    const convert = [['earth', 'moon'], ['moon', 'earth'], ['earth', 'mars'], ['jupiter', 'europa'], ['europa', 'sun'], ['neptune', 'triton'], ['titan', 'miranda']].map(([from, to]) => {
      world.setRef(from);
      const pos = vector(BODY[from].R * 4);
      const quat = new Quaternion(between(-1, 1), between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
      const vecs = [vector(1), vector(3000)];
      const input = { pos: v3(pos), quat: q4(quat), vecs: vecs.map(v3) };
      world.convert(pos, quat, vecs, to);
      return { from, to, in: input, out: { pos: v3(pos), quat: q4(quat), vecs: vecs.map(v3) } };
    });
    return { jd, unixMs: world.date().getTime(), inertial, refs, convert };
  });
  // time passes through update(dt) in the game
  const stepping = new World();
  const steps = [];
  for (let i = 1; i <= 600; i++) {
    stepping.update(1 / 60);
    if (i % 200 === 0) steps.push({ step: i, jd: stepping.jd, moon: v3(stepping.inertialPos('moon')) });
  }
  const raDec = [[0, 90], [286.13, 63.87], [257.311, -15.175], [40.589, 83.537], [123.4, -56.7]].map(([ra, dec]) => ({ ra, dec, dir: v3(raDecToInertial(ra, dec)) }));
  return { jdStart: JD_START, AU, cameraForSunRef: v3(camera), bodies: BODIES, dates, stepping: { dt: 1 / 60, steps }, raDecToInertial: raDec };
}

/** Texts depend on the language, so this runs once per copy of the game code. */
export function format() {
  const metres = [0, 0.04, 3.14159, -7.25, 9.96, 12.5, 999.4, 1000, 12345.6, 99999, 123456, 999999, 1.5e6, 3.844e8, 1.2345e9, 7.4e9, 7.6e9, 1.495978707e11, 4.5e12, 2e15, 9.4607e15, 4.0e16, 2.5e17];
  const speeds = [0, 0.05, 3.14159, -7.25, 9.96, 12.5, 999.4, 1000, 7654.3, 99999, 123456, 2.9e8];
  return { fmtDist: metres.map((m) => [m, math.fmtDist(m)]), fmtSpeed: speeds.map((v) => [v, math.fmtSpeed(v)]) };
}

function mathSamples(random: () => number) {
  const between = (a: number, b: number) => a + (b - a) * random();
  const vector = (size = 1) => new Vector3(between(-size, size), between(-size, size), between(-size, size));
  const unit = () => vector().normalize();
  const quat = () => new Quaternion(between(-1, 1), between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
  const many = <T>(n: number, f: (i: number) => T) => Array.from({ length: n }, (_, i) => f(i));
  const axes = [new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, 1), new Vector3(-1, 0, 0), new Vector3(0, -1, 0), new Vector3(0, 0, -1)];

  const core = {
    clamp: [-2, -1, 0.3, 1, 5].map((x) => [x, -1, 1, math.clamp(x, -1, 1)]),
    lerp: many(8, () => { const a = between(-9, 9), b = between(-9, 9), t = between(-0.5, 1.5); return [a, b, t, math.lerp(a, b, t)]; }),
    saturate: [-1, 0, 0.4, 1, 3].map((x) => [x, math.saturate(x)]),
    smoothstep: many(16, () => { const a = between(-2, 2), b = between(-2, 2), x = between(-3, 3); return [a, b, x, math.smoothstep(a, b, x)]; }),
    damp: many(8, () => { const a = between(-9, 9), b = between(-9, 9), rate = between(0, 9), dt = between(0, 0.1); return [a, b, rate, dt, math.damp(a, b, rate, dt)]; }),
    dampVec: many(8, () => { const a = vector(9), b = vector(9), rate = between(0, 9), dt = between(0, 0.1); return { a: v3(a), b: v3(b), rate, dt, out: v3(math.dampVec(a.clone(), b, rate, dt)) }; }),
    wrapPi: [-10, -Math.PI, -3, 0, 3, Math.PI, 3.2, 7, 100].map((x) => [x, math.wrapPi(x)]),
    latLonToDir: [[0, 0], [90, 0], [-90, 12], [0, 90], [0, 180], ...many(12, () => [between(-90, 90), between(-180, 180)])].map(([lat, lon]) => ({ lat, lon, dir: v3(math.latLonToDir(lat, lon)) })),
    dirToLatLon: [...axes, ...many(12, () => vector(1e6))].map((d) => ({ dir: v3(d), ...math.dirToLatLon(d) })),
    eastNorth: [...axes, new Vector3(1e-9, 1, 0), ...many(10, unit)].map((up) => { const r = math.eastNorth(up); return { up: v3(up), east: v3(r.east), north: v3(r.north) }; }),
    lookQuat: [
      ...axes.flatMap((f) => axes.map((u) => [f, u])),
      ...many(24, () => [vector(5), unit()]),
    ].map(([fwd, up]) => ({ fwd: v3(fwd), up: v3(up), out: q4(math.lookQuat(fwd, up)) })),
  };

  const opposite = unit();
  const turned = quat();
  const three = {
    slerp: [
      ...many(16, () => [quat(), quat(), random()] as const),
      ...[0, 0.5, 1].map((t) => [quat(), quat(), t] as const),
      [turned, turned.clone(), 0.3] as const,
      [turned, turned.clone().set(-turned.x, -turned.y, -turned.z, -turned.w), 0.3] as const,
      [turned, turned.clone().multiply(new Quaternion().setFromAxisAngle(axes[0], 1e-5)), 0.4] as const,
      [turned, turned.clone().multiply(new Quaternion().setFromAxisAngle(axes[1], 0.03)), 0.7] as const,
      [turned, turned.clone().multiply(new Quaternion().setFromAxisAngle(axes[2], Math.PI)), 0.25] as const,
    ].map(([a, b, t]) => ({ a: q4(a), b: q4(b), t, out: q4(a.clone().slerp(b, t)) })),
    multiply: many(8, () => { const a = quat(), b = quat(); return { a: q4(a), b: q4(b), multiply: q4(a.clone().multiply(b)), premultiply: q4(a.clone().premultiply(b)), angleTo: a.angleTo(b), dot: a.dot(b) }; }),
    invert: many(4, () => { const a = quat(); return { a: q4(a), out: q4(a.clone().invert()) }; }),
    normalize: [new Quaternion(0, 0, 0, 0), new Quaternion(1, 2, 3, 4), new Quaternion(1e-9, 0, 0, 0)].map((a) => ({ a: q4(a), out: q4(a.clone().normalize()) })),
    setFromAxisAngle: many(12, () => { const axis = unit(), angle = between(-7, 7); return { axis: v3(axis), angle, out: q4(new Quaternion().setFromAxisAngle(axis, angle)) }; }),
    setFromUnitVectors: [
      ...many(12, () => [unit(), unit()]),
      ...axes.map((a) => [a, a.clone().negate()]),
      [opposite, opposite.clone().negate()],
      [opposite, opposite.clone()],
    ].map(([from, to]) => ({ from: v3(from), to: v3(to), out: q4(new Quaternion().setFromUnitVectors(from, to)) })),
    // The first four force the four branches (trace, x, y, z largest)
    setFromRotationMatrix: [new Quaternion(0.1, 0.1, 0.1, 1), new Quaternion(1, 0.1, 0.1, 0.05), new Quaternion(0.1, 1, 0.1, 0.05), new Quaternion(0.1, 0.1, 1, 0.05), ...many(12, quat)].map((q) => {
      const m = new Matrix4().makeRotationFromQuaternion(q.normalize());
      return { from: q4(q), matrix: m16(m), out: q4(new Quaternion().setFromRotationMatrix(m)) };
    }),
    euler: many(12, (i) => {
      const order = i % 2 ? 'YXZ' as const : 'XYZ' as const;
      const angles = [between(-1.5, 1.5), between(-3, 3), between(-3, 3)] as const;
      const q = new Quaternion().setFromEuler(new Euler(...angles, order));
      const back = new Euler().setFromQuaternion(q, order);
      return { order, angles, quat: q4(q), back: [back.x, back.y, back.z] };
    }),
    applyQuaternion: many(16, (i) => { const v = vector(i % 2 ? 1 : 1e9), q = quat(); return { v: v3(v), q: q4(q), out: v3(v.clone().applyQuaternion(q)) }; }),
    applyAxisAngle: many(8, () => { const v = vector(10), axis = unit(), angle = between(-4, 4); return { v: v3(v), axis: v3(axis), angle, out: v3(v.clone().applyAxisAngle(axis, angle)) }; }),
    vectors: many(8, () => {
      const a = vector(10), b = vector(10), t = random(), s = between(-3, 3);
      return {
        a: v3(a), b: v3(b), t, s,
        add: v3(a.clone().add(b)), sub: v3(a.clone().sub(b)), addScaledVector: v3(a.clone().addScaledVector(b, s)), cross: v3(a.clone().cross(b)), dot: a.dot(b),
        length: a.length(), distanceTo: a.distanceTo(b), angleTo: a.angleTo(b), lerp: v3(a.clone().lerp(b, t)), normalize: v3(a.clone().normalize()),
        setLength: v3(a.clone().setLength(2.5)), clampLength: v3(a.clone().clampLength(0, 4)), projectOnPlane: v3(a.clone().projectOnPlane(b.clone().normalize())), reflect: v3(a.clone().reflect(b.clone().normalize())),
      };
    }),
    zeroVector: { normalize: v3(new Vector3().normalize()), setLength: v3(new Vector3().setLength(2)), angleTo: new Vector3().angleTo(axes[0]) },
    // Matrix4.lookAt(eye, target, up): column-major elements, and the quaternion the game takes from it
    lookAt: [
      ...many(8, () => [vector(10), vector(10), unit()]),
      [new Vector3(1, 2, 3), new Vector3(1, 2, 3), axes[1]],
      [new Vector3(0, 5, 0), new Vector3(), axes[1]],
      [new Vector3(0, 0, 5), new Vector3(), axes[2]],
    ].map(([eye, target, up]) => {
      const m = new Matrix4().lookAt(eye, target, up);
      return { eye: v3(eye), target: v3(target), up: v3(up), matrix: m16(m), quat: q4(new Quaternion().setFromRotationMatrix(m)) };
    }),
    matrices: many(6, () => {
      const p = vector(10), q = quat(), scale = new Vector3(between(0.3, 3), between(0.3, 3), between(0.3, 3)), v = vector(5);
      const compose = new Matrix4().compose(p, q, scale), other = new Matrix4().compose(vector(4), quat(), new Vector3(1, 1, 1));
      const dp = new Vector3(), dq = new Quaternion(), ds = new Vector3();
      compose.decompose(dp, dq, ds);
      return {
        position: v3(p), quat: q4(q), scale: v3(scale), v: v3(v), other: m16(other), compose: m16(compose), invert: m16(compose.clone().invert()), multiply: m16(compose.clone().multiply(other)), premultiply: m16(compose.clone().premultiply(other)),
        extractRotation: m16(new Matrix4().extractRotation(compose)), applyMatrix4: v3(v.clone().applyMatrix4(compose)), transformDirection: v3(v.clone().transformDirection(compose)), decompose: { position: v3(dp), quat: q4(dq), scale: v3(ds) },
      };
    }),
    makeBasis: many(3, () => { const q = quat(), [x, y, z] = [axes[0], axes[1], axes[2]].map((a) => a.clone().applyQuaternion(q)); return { x: v3(x), y: v3(y), z: v3(z), matrix: m16(new Matrix4().makeBasis(x, y, z)) }; }),
  };
  return { core, three };
}
