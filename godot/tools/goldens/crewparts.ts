// crewparts.json.gz: the geometry of the co-op parts from the real classes in src/crew, without graphics and network. heads: what
// the sensor heads see past the hull, and a script of 700 frames at them; capsules: arc and light under the ice of Europa;
// cabin: who sits where; mark: verdicts about landing places; pings: way of a look to the ground.
import { Quaternion, Vector3 } from 'three';
import { CabinCrew } from '../../../src/crew/cabincrew';
import { Capsules } from '../../../src/crew/capsules';
import { dirOf, Heads, PORTS } from '../../../src/crew/heads';
import { Mark } from '../../../src/crew/mark';
import { Pings } from '../../../src/crew/pings';
import { DEG } from '../../../src/core/math';
import { RY, STAGE } from '../../../src/entities/dive/layout';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

const DT = 1 / 30, HEADS = ['mast', 'belly', 'stern'] as const, X = new Vector3(1, 0, 0), Y = new Vector3(0, 1, 0), Z = new Vector3(0, 0, 1);
const PLACE = new Vector3(0.36, 0.48, 0.8);

export default async function (c: Context, me: Instance) {
  const rnd = c.rng(7);
  c.write('crewparts.json.gz', me.run(() => ({ clear: clear(), heads: heads(), capsules: capsules(rnd), cabin: cabin(), mark: mark(rnd), pings: pings(rnd) })));
}

/** A game with nothing in it but what the parts ask for */
function game(stations: string[], own: number) {
  const world = new World(), heard: ((from: number, kind: string, v: number[]) => void)[] = [], on = new Map<string, ((p: any) => void)[]>(), sent: unknown[] = [], notes: string[] = [];
  world.setRef('moon');
  const members = stations.map((station, slot) => ({ slot, me: slot === own, name: 'P' + slot, who: ['mika', 'robin', 'kim', 'sascha'][slot], station, body: null as any, lost: false, away: false, gap: 0, aim: { yaw: 0, pitch: 0 }, beam: 0, color: '#fff' }));
  const parts: Record<string, any> = { ui: { notify: (t: string) => notes.push(t), marker() {}, prompt() {} } };
  const crew = {
    me: own, members, get active() { return members; }, get my() { return members[own]; }, get n() { return members.length; }, get pilot() { return members[own].station === 'pilot'; }, quiet: false,
    now: () => g.time, figure: () => null, onEvent: (f: any) => (heard.push(f), () => {}), event: (kind: string, ...v: number[]) => sent.push([kind, ...v]), sound: { crew() {} }, mark: { take: () => false },
  };
  const g = {
    world, crew, time: 0, mode: 'flight', settings: { fov: 62 }, pipeline: { resetExposure: false }, view: { pos: new Vector3(), quat: new Quaternion(), fov: 62, near: 0.05, focus: new Vector3(), focusOn: false },
    ship: { pos: new Vector3(), quat: new Quaternion(), alt: 1e6, radarAlt: 1e6, gear: 0, hullHeat: 0, landed: false }, events: { on: (n: string, f: any) => { on.set(n, [...(on.get(n) ?? []), f]); }, emit: (n: string, p?: any) => on.get(n)?.forEach((f) => f(p)) },
    get: (n: string) => parts[n], terrain: null as any, surfaceId: null as string | null, input: {} as any,
  };
  return { g: g as any, parts, members, sent, notes };
}

/** One row per head and position of the gear: '1' where the hull leaves the view free */
function clear() {
  const { g } = game(['pilot', 'mast'], 1), H = new Heads(g), yaws: number[] = [], pitches: number[] = [], rows: string[] = [];
  for (let y = -180; y <= 180; y += 6.5) yaws.push(y);
  for (let p = -88; p <= 88; p += 3.3) pitches.push(p);
  for (const h of HEADS) for (const gear of [0, 1]) { g.ship.gear = gear; rows.push(yaws.flatMap((y) => pitches.map((p) => (H.clear(h, dirOf(y * DEG, p * DEG, new Vector3())) ? '1' : '0'))).join('')); }
  return { yaws, pitches, rows };
}

/** At the heads: turning ship, all heads, zoom, eighths of a turn, a target that wanders, change of the body, a cruise */
function heads() {
  const { g, parts, members, sent } = game(['pilot', 'none', 'belly', 'stern'], 1), H = new Heads(g), w = g.world as World, s = g.ship, rows: unknown[] = [], said: unknown[] = [];
  const flight = { cam: 'cockpit', shakeOff: new Vector3(), resetHead() {}, auto: null }, ext = { mast: 0 };
  Object.assign(parts, { flight, shipView: { ext, pos: s.pos } });
  H.init();
  for (let i = 0; i < 700; i++) {
    const keys: Record<string, number> = {}, press: string[] = [], look = [0, 0], R = () => w.ref.R;
    if (i === 40) press.push('seat3');
    if (i === 90) press.push('seat2');
    if (i === 100) press.push('rollLeft');
    if (i === 130) press.push('rollRight', 'rollRight');
    if (i === 300) press.push('seat4');
    if (i === 340) press.push('view');
    if (i === 350) press.push('view');
    if (i === 520) press.push('seat3');
    if (i > 10 && i < 38) look[0] = 0.03, look[1] = -0.02;
    if (i > 50 && i < 85) look[0] = -0.05, look[1] = 0.03;
    if (i > 150 && i < 200) keys.forward = 1;
    if (i > 200 && i < 230) keys.back = 1;
    if (i > 305 && i < 335) look[0] = 0.06, look[1] = 0.01;
    if (i > 640) look[0] = -0.02, look[1] = -0.05;
    if (i === 240) H.target(() => w.bodyPos('sun'), 'Sonne');
    if (i === 290) H.target(null);
    H.chase = i >= 240 && i < 270 ? w.bodyPos('sun').clone() : i >= 560 && i < 600 ? w.bodyPos('earth').clone() : null;
    const alt = i < 230 ? 9e5 : i < 400 ? 9e6 : 3000;
    if (i === 400) { H.onRef('moon', 'mars'); w.setRef('mars'); }
    const cruise = i >= 450 && i < 620, mode = cruise ? 'cruise' : 'flight';
    if (mode !== g.mode) { g.mode = mode; g.events.emit('mode', {}); }
    s.alt = alt;
    s.pos.copy(PLACE).multiplyScalar(R() + alt).applyAxisAngle(Y, i * 1e-4);
    s.quat.setFromAxisAngle(X, 0.3 + i * 0.004).multiply(new Quaternion().setFromAxisAngle(Z, i > 100 && i < 480 ? (Math.min(i, 260) - 100) * 0.01 : 0)).normalize();
    s.gear = i >= 400 ? 1 : 0;
    ext.mast = i >= 90 && i < 150 ? 0.6 : 0;
    flight.shakeOff.set(Math.sin(i) * 0.02, Math.cos(i * 1.7) * 0.02, 0);
    members[2].aim = { yaw: 0.4 + i * 0.002, pitch: -0.5 };
    members[3].aim = { yaw: Math.PI - i * 0.001, pitch: 0.2 };
    g.input = { held: (k: string) => keys[k] ?? 0, pressed: (k: string) => press.includes(k), padTap: () => false, look: () => ({ x: look[0], y: look[1] }), wheel: i === 210 ? 1 : 0 };
    g.time += DT;
    if (!cruise) w.update(DT);
    const before = sent.length;
    H.update(DT);
    for (const e of sent.slice(before)) said.push([i, ...(e as unknown[])]);
    if (i % 5 === 0) {
      const a = { pos: new Vector3(), quat: new Quaternion() }, b = { pos: new Vector3(), quat: new Quaternion() };
      H.pose(2, a);
      H.pose(3, b);
      const rel = (p: Vector3) => v3(p.clone().sub(s.pos));
      rows.push({ i, station: members[1].station, on: H.on, view: H.on ? [...rel(g.view.pos), ...q4(g.view.quat), g.view.fov] : null, zoom: H.zoom, shutter: H.shutter, aim: [members[1].aim.yaw, members[1].aim.pitch], blocked: H.blocked, others: [...rel(a.pos), ...q4(a.quat), ...rel(b.pos), ...q4(b.quat)], seer: H.seer(w.bodyPos('sun')), sees: HEADS.map((h) => H.sees(w.bodyPos('sun'), h)) });
    }
  }
  return { rows, said };
}

function capsules(rnd: () => number) {
  const arcs: unknown[] = [], ahead: unknown[] = [];
  for (let n = 1; n <= 4; n++) for (let own = 0; own < n; own++) for (const [center, radius] of [[[120, RY - 5, -914], 6], [[118, RY - 4, -910], 2], [[90, RY - 20, -880], 12]] as [number[], number][]) {
    const { g, parts, members } = game(Array(n).fill('none'), own), D = { berth: null as Vector3 | null, pos: new Vector3() };
    parts.dive = D;
    g.mode = 'dive';
    for (const m of members) if (!m.me) m.body = { dive: true, pos: new Vector3() };
    const C = new Capsules(g);
    C.arc(new Vector3(...center), radius);
    arcs.push({ n, own, center, radius, berth: v3(D.berth!) });
  }
  const { g, parts, members } = game(['none', 'none', 'none'], 0), C = new Capsules(g);
  parts.dive = { active: true, phase: 'water', pos: new Vector3(0, RY, 0) };
  g.mode = 'dive';
  for (let i = 0; i < 80; i++) {
    const at = [1, 2].map((k) => (members[k].body = { dive: true, pos: new Vector3((rnd() - 0.5) * 12, RY - 3 + (rnd() - 0.5) * 6, -rnd() * 24) }).pos), dir = new Vector3((rnd() - 0.5) * 0.6, (rnd() - 0.5) * 0.4, -1).normalize(), from = new Vector3(0, RY - 3, 0);
    ahead.push([...v3(from), ...v3(dir), ...v3(at[0]), ...v3(at[1]), C.ahead(from, dir, 26)]);
  }
  return { stage: v3(STAGE), arcs, ahead };
}

/** seats[pilot + 1][lost + 1] = seat of the slots 0 to 3; −1 = nobody */
function cabin() {
  const rows: unknown[] = [];
  for (let n = 1; n <= 4; n++) for (let pilot = -1; pilot < n; pilot++) for (let lost = -1; lost < n; lost++) {
    const { g, members } = game(Array.from({ length: n }, (_, i) => (i === pilot ? 'pilot' : 'mast')), 0);
    if (lost >= 0) members[lost].lost = true;
    const C = new CabinCrew(g);
    rows.push([n, pilot, lost, ...[0, 1, 2, 3].map((s) => C.seat(s as any))]);
  }
  return rows;
}

/** Hills whose slope lies around the limit; the tests know the formula */
const relief = (R: number) => {
  const height = (p: Vector3) => { const l = p.length(); return 13 * Math.sin((p.x / l) * R / 60) * Math.cos((p.z / l) * R / 75); };
  return {
    heightAt: height, altitude: (p: Vector3) => p.length() - R - height(p),
    normalAt: (p: Vector3, eps: number, out: Vector3) => {
      const up = p.clone().normalize(), e = new Vector3().crossVectors(Y, up).normalize(), n = new Vector3().crossVectors(up, e), at = (v: Vector3, k: number) => height(up.clone().addScaledVector(v, k / R));
      return out.copy(up).addScaledVector(e, -(at(e, eps) - at(e, -eps)) / (2 * eps)).addScaledVector(n, -(at(n, eps) - at(n, -eps)) / (2 * eps)).normalize();
    },
  };
};

function near(rnd: () => number, R: number, wide: number) { return PLACE.clone().addScaledVector(new Vector3(rnd() - 0.5, rnd() - 0.5, rnd() - 0.5), wide / R).setLength(R); }

function mark(rnd: () => number) {
  const { g, parts, notes } = game(['pilot', 'belly'], 1), M = new Mark(g), rows: unknown[] = [], R = g.world.ref.R;
  Object.assign(g, { terrain: relief(R), surfaceId: 'moon' });
  g.ship.pos.copy(PLACE).setLength(R + 900);
  parts.story = { landTarget: () => null, goal: { kind: 'land' } };
  for (let i = 0; i < 200; i++) { const p = near(rnd, R, 900), ok = M.take(1, p); rows.push([...v3(p), ok ? 1 : 0, notes.at(-1), ...(ok ? v3(M.landing()!()!) : [])]); }
  return rows;
}

function pings(rnd: () => number) {
  const { g } = game(['pilot', 'belly'], 1), P = new Pings(g) as any, R = g.world.ref.R, ground: unknown[] = [], ball: unknown[] = [];
  const look = () => { const up = PLACE.clone().normalize(), o = near(rnd, R, 600).setLength(R + 20 + rnd() * 1500), f = up.negate().multiplyScalar(0.05 + rnd()).add(new Vector3(rnd() - 0.5, rnd() - 0.5, rnd() - 0.5)).normalize(); return [o, f] as const; };
  Object.assign(g, { terrain: relief(R), surfaceId: 'moon' });
  for (let i = 0; i < 120; i++) { const [o, f] = look(); ground.push([...v3(o), ...v3(f), P.cast(o, f)]); }
  g.terrain = null;
  for (let i = 0; i < 40; i++) { const [o, f] = look(); o.setLength(R * (1.05 + rnd())); ball.push([...v3(o), ...v3(f), P.cast(o, f)]); }
  return { ground, ball, ports: HEADS.map((h) => v3(PORTS[h].pos)) };
}
