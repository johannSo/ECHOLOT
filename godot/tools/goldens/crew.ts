// crew.json.gz: single parts of src/crew, for the tests that cannot take them from the packets: numbers and texts as JavaScript
// writes them, content hash, names, clock, tracks, figures and ships shown, places, keys and state cards of solo save games
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { Quaternion, Vector3 } from 'three';
import * as CARD from '../../../src/crew/card';
import { cleanName, contentHash } from '../../../src/crew/check';
import { Clock } from '../../../src/crew/clock';
import { markOf } from '../../../src/crew/hash';
import { Keys, tidy } from '../../../src/crew/keys';
import { newBody, figureSample, shipSample, showFigure, showShip, takeShip } from '../../../src/crew/body';
import { newSample, Track } from '../../../src/crew/track';
import * as TYPES from '../../../src/crew/types';
import * as WIRE from '../../../src/crew/wire';
import { Game } from '../../../src/core/game';
import { ShipState } from '../../../src/game/shipState';
import { CREW } from '../../../src/story/crew/index';
import { FREE_POSTS, goodPost } from '../../../src/story/crew/posts';
import { SCANS } from '../../../src/story/crew/scans';
import { LINE_IDS } from '../../../src/story/lines';
import { World } from '../../../src/world/world';
import type { Context, Instance } from './common';
export { init, makeGame } from '../../../tests/storysim.ts';
export { CARD, WIRE };

const HERE = 'godot/goldens';
const SCENES = ['start', 'machine', 'dive', 'ice', 'storm', 'vote'];

export default async function (c: Context, me: Instance) {
  const golden = (name: string) => JSON.parse(zlib.gunzipSync(fs.readFileSync(path.join(c.home, HERE, name))).toString());
  const result = {
    about: ABOUT,
    ...me.run(() => ({ numbers: numbers(c.rng(1)), texts: texts(), hash: hash(), tables: { stages: Object.keys(CREW), scans: SCANS, lines: LINE_IDS, freePosts: FREE_POSTS }, names: names(), marks: ['Ab3dEf6hIj9k', 'Ab3dEf6hIj9m', 'x', ' ~!'].map((k) => [k, markOf(k)]) })),
    ...me.run(() => ({ clock: clock(c.rng(2)), track: track(c.rng(3)), figures: figures(c.rng(4)), ships: ships(c.rng(5)), places: places(c.rng(6)), keys: keys(c.rng(7)) })),
    again: me.run(() => again(golden)),
    cards: await cards(c, golden('story-normal-answer-de.json.gz')),
  };
  c.log(`${result.clock.steps.length} steps of the clock, ${result.track.length} of tracks, ${result.cards.length} cards, ${result.again.length} binary texts that change when encoded again`);
  c.write('crew.json.gz', result);
}

const ABOUT = {
  numbers: '[x as the 64 bits in hex, JSON.stringify(x), +x.toPrecision(11), +x.toFixed(3), +x.toFixed(7)]; null = infinite',
  texts: '[text as UTF-16 units, JSON.stringify(text)]',
  hash: 'value of contentHash() and the text it is taken from',
  names: '[text as UTF-16 units, cleanName(text)]',
  clock: 'host and guest(s) with a slow line: every step = [dt, question of the guest [n, ms], answer handed over or null, now of the host, now, offset, local and synced of the guest after it]; "reset" and "lead" name the step before which it happened',
  track: 'push = [now, t, ref, pos, vel, quat] of the states that came in before the step at t; out = [shown?, t, ref, pos, vel, quat, delay, k, a.t, b.t]',
  figures: 'pushes = [now, packet p], now, here, then member and body as showFigure leaves them',
  ships: 'pushes = [now, packet u], now, mode, what showShip returned and the ship after it; "take" = the ship after takeShip',
  places: '[numbers, body, place or null, radius or null, goodPost(…)]',
  keys: '[method, arguments…, then the state after it: claims per key, decisions, taken back, rev]',
  again: '[scene, packet, part, index, text]: binary parts of wire-<scene> that come out differently when decoded and encoded again (normalised directions). All others come out the same',
  cards: 'one per stage of story-normal-answer-de: index = number of the save there, card = encCard(readCard(…)), save = saveOf(…) of the decoded card, applied = flags, log and scanned things after the card was applied to the save game of the stage before',
};

function numbers(random: () => number) {
  const bits = (x: number) => { const v = new DataView(new ArrayBuffer(8)); v.setFloat64(0, x); return v.getBigUint64(0).toString(16).padStart(16, '0'); };
  const list = [0, -0, 1, -1, 0.1, 0.5, 1e-5, 1e-6, 1.5e-6, 1e-7, 1.25e-7, -1e-7, 1e20, 1e21, 123456789012345680000, 1.2e21, -1e21, 1e300, 5e-324, 1.7976931348623157e308, 2 ** 53, 2 ** 53 + 2, 2 ** 60, 2 ** 70, 1234567890.25, 1234567890.75, -1234567890.25, 0.0005, 0.0015, 1.0005, 0.125, 2.5, 1.00000000005, 1048576.0000005, 100, 1000000, 0.000001234, 4.35, 1.005, 98765.4325];
  for (let i = 0; i < 1500; i++) { const e = Math.floor(random() * 60) - 30; list.push((random() - 0.5) * 10 ** e, Math.round(random() * 1e6) / 2 ** Math.floor(random() * 20)); }
  for (let e = -40; e < 80; e += 3) list.push(2 ** e, 2 ** e * (1 + 2 ** -52));
  return list.map((x) => [bits(x), JSON.stringify(x), +x.toPrecision(11), +x.toFixed(3), +x.toFixed(7)]);
}

const units = (s: string) => Array.from({ length: s.length }, (_, i) => s.charCodeAt(i));

function texts() {
  return ['', 'Ümit 🚀', '"\\/', '\b\f\n\r\t\v\0\x1f\x7f\x80', '\u2028\u2029\ufeff', '\ud800', 'a\udc00b', '\ud83d\ude80\ud83d', '<>&\'+'].map((s) => [units(s), JSON.stringify(s)]);
}

function names() {
  const list = ['Lea', '  Jo  Smith ', 'Ümit', 'e\u0301', 'o\u0308\u0304', '\u202eabc', '\u0007', '', ' ', 'Ein viel zu langer Name', '🚀'.repeat(18), 'a\ud800b', '\ufeffx', '\u00a0x\u3000y\u2003', 'x\u2028y', 'x\ty', 'a'.repeat(200), 'a'.repeat(201), 'Fünfzehn Zeich x', '\u1112\u1161\u11ab', '\uac00\u11a8', '\u0958', '\u212b', 'q\u0323\u0307', 'q\u0307\u0323', '\u0344', '\u1e9b\u0323', 'ﬁ', '\ue000z', '\u{e0001}t', '\u0378u', '\ud834\udd5e', 'Ḋ\u0323', '\u0b47\u0b56\u0b3e', '<b>x</b>'];
  return list.map((s) => [units(s), cleanName(s)]);
}

/** contentHash() keeps its text to itself: JSON.stringify is watched while a fresh copy of it works */
function hash() {
  const real = JSON.stringify;
  let text = '';
  JSON.stringify = ((...a: [any]) => { const s = real(...a); if (s?.length > text.length) text = s; return s; }) as any;
  try { return { value: contentHash(), text }; } finally { JSON.stringify = real; }
}

function clock(random: () => number) {
  const host = new Clock(), guest = new Clock(), steps: unknown[] = [], wire: { t: number; q?: [number, number]; a?: [number, number] | null }[] = [];
  host.lead();
  host.update(312.5);
  guest.update(20.25);
  let q: [number, number] | null = null, t = 0;
  const events: Record<number, string> = { 1500: 'reset', 1560: 'lead' };
  for (let i = 0; i < 2400; i++, t += 0.02) {
    if (events[i] === 'reset') { host.reset(); guest.reset(); q = null; wire.length = 0; }
    if (events[i] === 'lead') host.lead();
    const dt = random() < 0.01 ? 0.3 : 0.02;
    host.update(0.02);
    guest.update(dt);
    let ask: [number, number] | null = null, answer: [number, number] | null = null;
    for (const w of wire.filter((x) => x.t <= t)) { if (w.q) { if (!q || w.q[0] >= q[0]) q = w.q; host.asked(1, q); } else answer = w.a ?? null; }
    for (let j = wire.length; j--;) if (wire[j].t <= t) wire.splice(j, 1);
    if (i % 5 === 0) { ask = guest.ask(); wire.push({ t: t + 0.04 + random() * 0.16, q: ask }, { t: t + 0.04 + random() * 0.16, a: host.answers()[1] }); }
    if (answer) guest.heard(answer);
    steps.push([dt, ask, answer, host.now(), guest.now(), guest.offset, guest.local, guest.synced]);
  }
  return { hostStart: 312.5, guestStart: 20.25, events, steps };
}

const arrays = (s: any) => [s.t, s.ref, s.pos.toArray(), s.vel.toArray(), s.quat.toArray()];

function track(random: () => number) {
  const tr = new Track<number>(), out = newSample(), steps: unknown[] = [], line: { at: number; s: any }[] = [];
  const at = (t: number) => new Vector3(80 * Math.sin(t * 0.25), 20 * Math.cos(t * 0.3), t * 6), vel = (t: number) => new Vector3(20 * Math.cos(t * 0.25), -6 * Math.sin(t * 0.3), 6);
  for (let i = 0; i < 1800; i++) {
    const t = i / 60, ref = t < 12 ? 'moon' : t < 13 ? null : 'earth', jump = t > 20 ? 500 : 0;
    // no packets for a while, then somewhere else
    if (i % 6 === 0 && random() > 0.08 && !(t > 16 && t < 17.5)) line.push({ at: t + 0.05 + random() * 0.12, s: { t, ref, pos: at(t).add(new Vector3(jump, 0, 0)), vel: vel(t).multiplyScalar(t > 24 ? 0.4 : 1), quat: new Quaternion().setFromAxisAngle(new Vector3(0, 1, 0), t * 0.3), data: i } });
    const push = line.filter((x) => x.at <= t).sort((a, b) => a.at - b.at).map((x) => { tr.push(x.s, t); return arrays(x.s); });
    for (let j = line.length; j--;) if (line[j].at <= t) line.splice(j, 1);
    if (i === 1700) tr.clear();
    const ok = tr.at(t, out);
    steps.push({ t, push, clear: i === 1700, out: ok ? [...arrays(out), tr.delay, tr.k, tr.a?.t ?? null, tr.b?.t ?? null, tr.age(t)] : null });
  }
  return steps;
}

const member = (): any => ({ slot: 1, body: null, aim: { yaw: 0, pitch: 0 }, o2: 1, level: 0, noise: 0, beam: 0, fill: 0, carry: 0, station: 'none', menu: false, hidden: false, away: false });

function figures(random: () => number) {
  const list: unknown[] = [], dir = () => new Vector3(random() - 0.5, random() - 0.5, random() - 0.5).normalize(), flat = (v: any) => JSON.parse(JSON.stringify(v, (_k, x) => (x?.isVector3 ? x.toArray() : x)));
  for (let n = 0; n < 24; n++) {
    const tr = new Track<any>(), m = member(), b = newBody(), where = ['mars', 'dive', 'board', 'moon'][n % 4], pushes: unknown[] = [], base = dir().multiplyScalar(where === 'dive' ? 300 : 3.39e6), v = dir().multiplyScalar(2);
    for (let i = 0; i < 5; i++) {
      const t = 10 + i * 0.1, f: any = { ref: where === 'mars' ? 'mars' : where === 'moon' ? 'moon' : null, dive: where === 'dive', out: where !== 'board', state: TYPES.CLIPS[0] && ['ground', 'air', 'slide', 'ladder'][Math.floor(random() * 4)], lamp: random() < 0.5, visor: random() < 0.5, receiver: random() < 0.5, menu: random() < 0.5, hidden: random() < 0.5, away: random() < 0.5, t, pos: base.clone().addScaledVector(v, i * 0.1), vel: v, fwd: i === 2 && n % 8 === 0 ? new Vector3(0, 0, 1) : dir(), face: dir(), pitch: random() - 0.5, gait: { phase: random(), right: random(), lope: random(), move: random(), speed: random() * 4, stride: random() * 3 }, footH: random(), o2: random(), gas: random(), clip: TYPES.CLIPS[Math.floor(random() * 18)], clipT: random() * 9, carry: Math.floor(random() * 4), station: TYPES.STATIONS[Math.floor(random() * 6)], beam: Math.floor(random() * 7), fill: random(), noise: random(), level: random() };
      const text = WIRE.encFigure(f), now = t + 0.07;
      tr.push(figureSample(WIRE.decFigure(text)!), now);
      pushes.push([now, text]);
    }
    for (const now of [10.21, 10.33, 10.37, 10.52, 11.4]) {
      const got = showFigure(tr, now, m, b, 'mars');
      list.push({ track: n, pushes: now === 10.21 ? pushes : null, now, got: !!got, body: m.body === null ? null : flat(b), member: flat({ ...m, body: undefined }) });
    }
  }
  return list;
}

function ships(random: () => number) {
  const list: unknown[] = [], dir = () => new Vector3(random() - 0.5, random() - 0.5, random() - 0.5).normalize(), quat = () => new Quaternion(random() - 0.5, random() - 0.5, random() - 0.5, random() - 0.5).normalize();
  const plain = (s: any) => ({ ref: s.g.world.ref.id, pos: s.pos.toArray(), vel: s.vel.toArray(), quat: s.quat.toArray(), rate: s.rate.toArray(), fuel: s.fuel, throttle: s.throttle, gear: s.gear, gearTarget: s.gearTarget, landed: s.landed, lights: s.lights, decoupled: s.decoupled, thrMain: s.thrMain, thrLift: s.thrLift, rcs: s.rcs.toArray(), rcsRot: s.rcsRot.toArray(), alt: s.alt });
  for (let n = 0; n < 12; n++) {
    // like GameCore without terrain, close to the Moon; every fourth pilot is already at the Earth
    const world: any = new World(), ship: any = new ShipState(), g: any = { world, ship, mode: n % 3 === 2 ? 'eva' : 'flight', terrain: null, get: () => undefined, altitude: Game.prototype.altitude, ellR: Game.prototype.ellR, setRef: (id: string) => world.setRef(id) };
    world.setRef('moon');
    const tr = new Track<any>(), pushes: unknown[] = [], ref = n % 4 === 3 ? 'mars' : 'moon', base = dir().multiplyScalar(3.5e6), v = dir().multiplyScalar(40), landing = n % 4 === 1;
    for (let i = 0; i < 5; i++) {
      const t = 10 + i * 0.1, bit = () => random() < 0.5, u: any = { ref, landed: landing && i > 1, lights: bit(), decoupled: bit(), auto: bit(), gearDown: bit(), hatch: bit(), cockpit: bit(), crashed: bit(), cruise: n === 8, t, seat: 1, seq: i, pos: base.clone().addScaledVector(v, i * 0.1), vel: v, quat: quat(), rate: dir(), fuel: random(), throttle: random(), gear: random(), thrMain: random(), thrLift: random(), rcs: dir(), rcsRot: dir(), shake: random(), noise: random(), autoDist: 0 };
      const text = WIRE.encShip(u), now = t + 0.07;
      tr.push(shipSample(WIRE.decShip(text)!), now);
      pushes.push([now, text]);
    }
    for (const now of [10.21, 10.33, 10.52, 11.4]) {
      const got = showShip(g, tr, now);
      list.push({ track: n, pushes: now === 10.21 ? pushes : null, mode: g.mode, now, got, ship: plain(Object.assign(Object.create(ship), { g })) });
    }
    takeShip(g, tr, 10.7);
    list.push({ track: n, pushes: null, mode: g.mode, now: 10.7, take: true, ship: plain(Object.assign(Object.create(ship), { g })) });
  }
  return list;
}

function places(random: () => number) {
  const list: [number[], string, any, number | null][] = [[[1e300, 0, 0, 0], 'mars', null, null], [[0, 0, 0], 'mars', null, null], [[], 'mars', null, null], [[10, 180, 0, 0], 'mars', { lat: 10, lon: -180 }, 1]];
  for (let i = 0; i < 60; i++) list.push([[10 + random() * 0.01, 20 + random() * 0.01, random() * 8 - 1, random() * 600 - 50], ['mars', 'moon', 'titan'][i % 3], { lat: 10, lon: 20 }, 300]);
  return list.map(([v, body, at, r]) => [v, body, at, r, goodPost(v, body, at, r ?? undefined)]);
}

function keys(random: () => number) {
  const k = new Keys(), list: unknown[] = [], int = (n: number) => Math.floor(random() * n), name = () => 'k' + int(11), v = () => Array.from({ length: int(4) }, () => (random() < 0.3 ? int(9) : (random() - 0.5) * 1000));
  const state = () => ({ claimed: [...k.claimed].map(([n, m]) => [n, [...m]]), done: [...k.done].map(([n, r]) => [n, r.slot, r.v]), undone: [...k.undone].sort(), rev: k.rev, open: Object.entries(k.open(1)), met: ['any', 'all', 'most'].map((by) => k.met('k1', by as any, [0, 1, 2])) });
  const recs = () => Object.fromEntries(Array.from({ length: int(5) }, () => [name(), { slot: int(4), v: tidy(v()) }]));
  for (let i = 0; i < 400; i++) {
    const n = name(), s = int(4), numbers = v(), what = int(20);
    if (what < 9) { k.claim(s as any, n, numbers); list.push(['claim', s, n, numbers, state()]); }
    else if (what < 11) { k.unclaim(s as any, n); list.push(['unclaim', s, n, state()]); }
    else if (what < 13) { const now = Object.fromEntries(Array.from({ length: int(4) }, () => [name(), v()])); k.sync(s as any, now); list.push(['sync', s, Object.entries(now), state()]); }
    else if (what < 16) { k.settle(n, { slot: s as any, v: numbers }); list.push(['settle', s, n, numbers, state()]); }
    else if (what < 17) { k.revoke(n); list.push(['revoke', n, state()]); }
    else if (what < 19) { const done = recs() as any, same = random() < 0.5, miss = k.adopt(done, same); list.push(['adopt', Object.entries(done), same, Object.entries(miss), state()]); }
    else if (random() < 0.3) { k.reset(); list.push(['reset', state()]); }
  }
  return list;
}

function again(golden: (name: string) => any) {
  const list: unknown[] = [];
  for (const scene of SCENES) golden(`wire-${scene}.json.gz`).packets.forEach((q: any, n: number) => {
    const d = q.data, put = (part: string, i: number, text: string, next: string) => { if (next !== text) list.push([scene, n, part, i, next]); };
    if (d.p && WIRE.decFigure(d.p)) put('p', 0, d.p, WIRE.encFigure(WIRE.decFigure(d.p)!));
    if (d.u) put('u', 0, d.u, WIRE.encShip(WIRE.decShip(d.u)!));
    (d.o ?? []).forEach((t: string, i: number) => put('o', i, t, WIRE.encMachine(WIRE.decMachine(t)!)));
    if (d.w) { const f = WIRE.decFight(d.w)!; put('w', 0, d.w, WIRE.encFight(f.storm, f.ice)); }
    if (d.i) put('i', 0, d.i, WIRE.encPieces(WIRE.decPieces(d.i)!));
    if (d.z) put('z', 0, d.z, WIRE.encCard(WIRE.decCard(d.z)!));
    if (d.m?.[4]) { const m = WIRE.decMore(d.m[4])!; put('m', 4, d.m[4], WIRE.encMore(m.scanned, m.log)); }
  });
  return list;
}

async function cards(c: Context, story: any) {
  const saves = story.runs[0].saves as [number, string, any][], last = new Map<string, number>();
  saves.forEach(([, stage], i) => last.set(stage, i));
  const game = async (d: any) => {
    const one = await c.fresh({ seed: 1, dom: true }), g = one.run(() => one.module.makeGame({ action: false }));
    await one.module.init(g);
    one.run(() => { const S = g.get('story'); S.flags = structuredClone(d.flags); g.get('log').restore(d.log); for (const i of d.scanned) g.get('scan').done.add(i); for (const i of d.heard) S.radio.heard.add(i); S.playTime = d.playTime; });
    return { one, g };
  };
  const list: unknown[] = [];
  let before: any = null;
  for (const [stage, index] of last) {
    const d = saves[index][2], { one, g } = await game(d), { CARD: C, WIRE: W } = one.module;
    const card = one.run(() => W.encCard(C.readCard(g, 'abcd2345'))), e = one.run(() => W.decCard(card));
    const save = one.run(() => C.saveOf(e, { run: 3, i: 2, j: 0, done: {}, jd: d.jd, old: null }, { ref: d.ship.ref, pos: new Vector3(...d.ship.pos), quat: new Quaternion(...d.ship.quat), fuel: 1, gear: 1, landed: true, lights: false }));
    one.free();
    let applied: unknown = null;
    if (before) {
      const other = await game(before), S = other.g.get('story');
      other.one.run(() => C.applyCard(other.g, e));
      applied = { flags: structuredClone(S.flags), log: other.g.get('log').list(), scanned: [...other.g.get('scan').done], heard: [...S.radio.heard], playTime: S.playTime };
      other.one.free();
    }
    list.push({ stage, index, card, save, applied });
    before = d;
  }
  return list;
}
