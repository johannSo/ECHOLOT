// wire-<scene>.json.gz: packets of three simulated players, as sent and as decoded by the receiver's check
// wire-records.json.gz: single records of the binary formats, encoded and decoded
import { LoopHub } from '../../../src/crew/net/loop';
import * as WIRE from '../../../src/crew/wire';
import { check, cleanName, contentHash } from '../../../src/crew/check';
import { markOf, sha } from '../../../src/crew/hash';
import { PHASES } from '../../../src/crew/types';
import { Quaternion, Vector3 } from 'three';
import type { Context, Instance } from './common';
export { bot, join } from '../../../tests/crewsim.ts';

const DT = 1 / 30;
const SAVE_KEY = 'echolot.save.v1';
/** Where the three set off (null = new game), for how long, and which parts have to turn up there (see Packet in src/crew/types.ts) */
const SCENES: Record<string, { from: string | null; seconds: number; needs: string[] }> = {
  start: { from: null, seconds: 80, needs: ['h', 'p', 'm', 'a', 'u', 'r', 's', 'l', 'z', 'T', 't'] },
  machine: { from: 'm3/schuerfer', seconds: 110, needs: ['o'] },
  dive: { from: 'm5/kapsel', seconds: 130, needs: ['p', 'c'] },
  ice: { from: 'm6/fontaene', seconds: 90, needs: ['w', 'i'] },
  storm: { from: 'm7/mast', seconds: 150, needs: ['w'] },
  vote: { from: 'm9/wahl', seconds: 40, needs: ['m'] },
};
const KEEP_EVERY = 2; // seconds between two packets kept per player …
const ALWAYS = ['c', 'o', 'w', 'i', 'l', 'e']; // … and one more whenever one of these parts appears or changes its shape

export default async function (c: Context, me: Instance) {
  if (c.part === 'records') {
    const tables = { logs: WIRE.LOGS, posts: WIRE.POSTS, props: WIRE.PROPS, letters: WIRE.LETTERS, flags: WIRE.FLAGS, counts: WIRE.COUNTS, size: WIRE.SIZE, cap: WIRE.CAP, card: WIRE.CARD };
    c.write('wire-records.json.gz', { about: ABOUT, contentHash: contentHash(), tables, records: me.run(() => records(c)) });
    return;
  }
  const s = SCENES[c.part!], result = await scene(c, s), parts: Record<string, number> = {};
  for (const p of result.packets) for (const k of Object.keys(p.data)) parts[k] = (parts[k] ?? 0) + 1;
  c.log(`${result.packets.length} packets, ${result.packets.filter((p) => !p.decoded).length} refused, ends at ${result.endsAt}, parts ${Object.entries(parts).map(([k, n]) => `${k} ${n}`).join(', ')}`);
  const missing = s.needs.filter((k) => !parts[k]);
  if (missing.length) throw new Error('never sent: ' + missing.join(', '));
  c.write(`wire-${c.part}.json.gz`, { about: ABOUT, ...result });
}

const ABOUT = {
  packets: 'data = the whole object a player shows the others (JSON; null parts are absent), decoded = result of check(data, from) with the rights the sender really had at that moment; null = refused. Vectors and quaternions are arrays. from = {slot, host, seat, owns}.',
  records: 'in = value given to the encoder, text = its result (base64), out = value from the decoder. "rejected" lists texts the decoder must refuse (null).',
};

/** Vectors as arrays, Maps and class instances as plain data, everything else unchanged */
function plain(v: any): any {
  if (v === null || v === undefined || typeof v !== 'object') return v ?? null;
  if (typeof v.toArray === 'function') return v.toArray();
  if (Array.isArray(v)) return v.map(plain);
  return Object.fromEntries(Object.entries(v).filter(([, x]) => x !== undefined && typeof x !== 'function').map(([k, x]) => [k, plain(x)]));
}

/** Save file of a solo game that has just begun this stage */
async function saveAt(c: Context, stage: string) {
  const solo = await c.fresh({ seed: 5, dom: true });
  const { makeGame, init } = solo.module;
  const g = solo.run(() => makeGame());
  await init(g);
  let save: string | null = null;
  g.events.on('save', (e: any) => {
    if (`${e.step}/${e.stage ?? ''}` === stage) save ??= solo.env.store.get(SAVE_KEY);
  });
  const [step, id] = stage.split('/');
  void solo.run(() => g.get('story').go(step, id));
  for (let i = 0; i < 300 && !save; i++) {
    solo.run(() => {
      solo.env.tick(DT);
      g.tick(DT);
    });
    await c.macro();
  }
  solo.free();
  if (!save) throw new Error('no save at ' + stage);
  return save as string;
}
export { init, makeGame } from '../../../tests/storysim.ts';

async function scene(c: Context, s: (typeof SCENES)[string]) {
  const save = s.from ? await saveAt(c, s.from) : null, code = 'ABCDEFGH', hub = new LoopHub({ seed: 1 }), players: any[] = [], packets: any[] = [];
  let time = 0;
  for (const [i, who] of (['mika', 'robin', 'kim'] as const).entries()) {
    const store = new Map<string, string>(save && i === 0 ? [[SAVE_KEY, save]] : []);
    const me = await c.fresh({ seed: 100 + i, lang: i === 1 ? 'en' : 'de', name: 'p' + i, store, dom: true, hash: '#crew=' + code });
    me.env.t = 20 + i * 7.5; // every computer has its own clock
    const p: any = { i, who, me, last: -99, shape: '' };
    const net = { net: () => ({ join: async (k: string) => {
      const link = await hub.net().join(k), set = link.set;
      link.set = (patch: any) => {
        set(patch);
        const data = Object.fromEntries(Object.entries(patch).filter(([, x]) => x !== null)), shape = ALWAYS.map((k2) => (data[k2] === undefined ? '-' : k2 === 'e' || k2 === 'l' ? JSON.stringify(data[k2]) : String(JSON.stringify(data[k2]).length))).join();
        if (time - p.last < KEEP_EVERY && shape === p.shape) return;
        p.last = time;
        p.shape = shape;
        packets.push({ t: time, player: i, data: JSON.parse(JSON.stringify(data)), sender: p });
      };
      return link;
    } }) };
    Object.assign(p, await me.run(() => me.module.join(net, code, ['Lea', 'Jo', 'Ümit'][i], i === 0, true, `Sim0${String(i).padStart(8, '0')}`)));
    p.g.ui.pick = 'answer';
    me.run(() => me.module.bot(p.g, 'normal', 'answer', { brave: true }));
    players.push(p);
  }

  const decodeNew = () => {
    for (const q of packets) {
      if (q.from) continue;
      const crew = q.sender.crew, m = crew.members.find((x: any) => x.me), u = crew.pilot ? crew.session.roster.seat : null;
      const from = { slot: m && crew.session.begun ? m.slot : null, host: crew.host, seat: u };
      delete q.sender;
      q.from = { ...from, owns: 'all' };
      q.decoded = plain(check(q.data, { ...from, owns: () => true }));
    }
  };
  const step = async () => {
    time += DT;
    hub.tick(DT);
    for (const p of players) {
      p.me.run(() => {
        p.me.env.tick(DT);
        p.g.tick(DT);
      });
      await c.macro();
    }
    decodeNew();
  };
  const until = async (what: string, f: () => boolean) => {
    for (const end = time + 40; !f();) {
      if (time > end) throw new Error(`${s.from ?? 'new game'}: ${what}`);
      await step();
    }
  };
  // the lobby, as in tests/crewsim.mjs
  await until('players do not see each other', () => players.every((p) => p.crew.members.length === 3 && !p.crew.lobby.waiting));
  for (const p of players) p.me.run(() => p.crew.lobby.pick(p.who));
  await until('roles are not taken', () => players.every((p) => players.every((q) => p.crew.who(q.who)?.name === q.g.crew.my.name)));
  for (const p of players) p.me.run(() => p.crew.lobby.ready(true));
  await until('nobody is ready', () => players[0].crew.members.every((m: any) => m.ready));
  players[0].me.run(() => players[0].crew.lobby.castOff(save ? 'solo' : 'new'));
  await until('the story does not start', () => players.every((p) => p.g.get('story').running));
  const begun = time;
  while (time < begun + s.seconds) await step();
  for (const q of packets) if (!q.decoded) c.log('refused:', q.t.toFixed(2), JSON.stringify(q.data).slice(0, 700), JSON.stringify(plain(WIRE.decFigure(q.data.p))).slice(0, 300));
  for (const p of players) p.me.free();
  const S = players[0].g.get('story');
  return { ...s, endsAt: `${S.step}/${S.stage?.id}`, players: players.map((p) => ({ who: p.who, peer: p.link.me })), packets };
}

function records(c: Context) {
  const random = c.rng(31), between = (a: number, b: number) => a + (b - a) * random(), int = (n: number) => Math.floor(random() * n), bit = () => random() < 0.5;
  const pick = <T>(a: readonly T[]) => a[int(a.length)], vec = (k: number) => new Vector3(between(-k, k), between(-k, k), between(-k, k)), dir = () => vec(1).normalize(), quat = () => new Quaternion(between(-1, 1), between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
  const many = <T>(n: number, f: (i: number) => T) => Array.from({ length: n }, (_, i) => f(i));
  const pair = <T>(value: T, encode: (v: T) => string, decode: (s: string) => unknown) => {
    const text = encode(value);
    return { in: plain(value), text, out: plain(decode(text)) };
  };
  const figure = (i: number): any => ({
    ref: i % 3 ? pick(['moon', 'mars', 'europa', 'triton']) : null, dive: i % 6 === 3, out: i % 3 !== 0 || i % 6 === 3, state: pick(['ground', 'air', 'slide', 'ladder']), lamp: bit(), visor: bit(), receiver: bit(), scanning: bit(), locked: bit(), menu: bit(), hidden: bit(), loading: bit(), backward: bit(), third: bit(), hold: bit(), cabin: bit(), away: bit(),
    t: between(0, 9000), pos: vec(1e6), vel: vec(4), fwd: dir(), face: dir(), pitch: between(-1.3, 1.3), gait: { phase: between(-0.5, 1.5), right: random(), lope: random(), move: random(), speed: between(0, 5), stride: between(0, 5) }, footH: between(0, 6), o2: random(), gas: random(), clip: null, clipT: between(0, 9), carry: int(4), station: pick(['none', 'pilot', 'mast', 'belly', 'stern', 'down']), beam: int(7), fill: random(), noise: random(), level: random(),
  });
  const ship = (): any => ({
    ref: pick(['earth', 'moon', 'saturn', 'miranda']), landed: bit(), lights: bit(), decoupled: bit(), auto: bit(), gearDown: bit(), hatch: bit(), cockpit: bit(), crashed: bit(), cruise: bit(), t: between(0, 9000), seat: int(70000), seq: int(70000), pos: vec(1e8), vel: vec(5000), quat: quat(), rate: vec(1), fuel: random(), throttle: random(), gear: random(), thrMain: random(), thrLift: random(), rcs: vec(1), rcsRot: vec(1), shake: random(), noise: random(), autoDist: between(0, 4000),
  });
  const machine = (i: number): any => ({ id: pick(['moon', 'mars', 'callisto', 'ganymede', 'zwei']), phase: PHASES[i % PHASES.length], awake: bit(), off: bit(), open: bit(), battery: bit(), held: bit(), hits: int(9), need: int(9), target: i % 3 ? int(4) : null, t: between(0, 9000), ring: i % 2 ? between(0, 9000) : null, pos: vec(2e6), fwd: dir(), horn: between(-3, 3), fill: random(), speed: between(0, 2.5), listen: between(0, 60) });
  const storm = (): any => ({ phase: pick(['aus', 'zieht auf', 'da', 'vorbei']), fixed: [bit(), bit(), bit()], loose: bit() ? int(3) : null, state: int(8), t: between(0, 9000), lean: between(-1, 1), fall: [between(-1, 1), between(-1, 1)], creak: bit() ? int(3) : null, missed: int(9), creakT: between(0, 600) });
  const ice = (): any => ({ state: pick(['aus', 'läuft', 'pause', 'fertig']), live: int(64), t: between(0, 600), sample: random(), hits: int(9), crack: many(6, random), broken: int(99) });
  const pieces = (n: number): any => many(n, (slot) => ({ slot, big: bit(), seed: int(65536), t0: between(0, 9000), off: vec(900), vel: vec(60), r: between(1, 20) }));
  const card = (i: number): any => ({
    id: 'abcd234' + 'efgh'[i], posts: Object.fromEntries(WIRE.POSTS.filter(() => bit()).map((k, n) => [k, n % 3 ? { k: int(3), lat: between(-90, 90), lon: between(-180, 180), h: between(-3, 3), ...(n % 2 ? { y: between(-900, 900) } : {}) } : { k: int(3) }])),
    machines: Object.fromEntries(['moon', 'mars'].filter(() => bit()).map((k) => [k, { lat: between(-90, 90), lon: between(-180, 180), heading: between(-3, 3), hits: int(9), off: bit(), battery: bit() }])), props: Object.fromEntries(WIRE.PROPS.filter(() => bit()).map((k) => [k, { lat: between(-90, 90), lon: between(-180, 180), h: between(-3, 3), wire: bit() }])),
    storm: i % 2 ? { p: 'titan', m: [1.1e6, 2.2e6, -0.9e6], a: many(3, () => [1.1e6 + between(-50, 50), 2.2e6 + between(-50, 50), -0.9e6 + between(-50, 50)]), s: [1, 0, 1], o: 1 } : null,
    flags: { ...Object.fromEntries(WIRE.FLAGS.filter(() => bit()).map((k) => [k, 1])), ...(i % 2 ? { branch: 'listen', voices: 4 } : { probe: 88 }) }, log: WIRE.LOGS.filter(() => bit()), scanned: ['body_moon'], heard: [], crew: { who: null, names: { mika: 'Lea', kim: 'Ümit 🚀' }, hands: i % 2 ? { robin: 'answer' } : {}, shared: [] }, playTime: int(9e5), fuel: random(), receiver: bit(),
  });
  const good = { figure: many(12, (i) => pair(figure(i), WIRE.encFigure, WIRE.decFigure)), ship: many(8, () => pair(ship(), WIRE.encShip, WIRE.decShip)), machine: many(8, (i) => pair(machine(i), WIRE.encMachine, WIRE.decMachine)), pieces: [0, 1, 6].map((n) => pair(pieces(n), WIRE.encPieces, WIRE.decPieces)), card: many(4, (i) => pair(card(i), WIRE.encCard, WIRE.decCard)) };
  const fight = many(6, (i) => {
    const value = { storm: i % 3 === 1 ? null : storm(), ice: i % 3 === 2 ? null : ice() }, text = WIRE.encFight(value.storm, value.ice);
    return { in: value, text, out: plain(WIRE.decFight(text)) };
  });
  const more = { in: { scanned: ['body_moon', 'body_mars'], log: WIRE.LOGS.slice(2, 5) }, text: '', out: null as any };
  more.text = WIRE.encMore(more.in.scanned, more.in.log);
  more.out = plain(WIRE.decMore(more.text));
  // damaged on purpose: wrong version, unknown body, cut off, too long, not base64
  const damage = (text: string, at: number, value: number) => {
    const b = WIRE.unb64(text, 1, 1200)!;
    b[at] = value;
    return WIRE.b64(b);
  };
  const f = good.figure[1].text, u = good.ship[0].text, o = good.machine[0].text, z = good.card[0].text;
  const rejected = { figure: [damage(f, 0, 2), damage(f, 1, 200), f.slice(4), f + 'AAAA', '§' + f.slice(1), ''], ship: [damage(u, 0, 2), damage(u, 1, 99), damage(u, 3, 255), u.slice(4)], machine: [damage(o, 0, 9), damage(o, 1, 99), damage(o, 2, 255), damage(o, 5, 7)], card: [damage(z, 0, 2), z.slice(4), damage(z, 3, 33)] };
  const decoders: Record<string, (s: string) => unknown> = { figure: WIRE.decFigure, ship: WIRE.decShip, machine: WIRE.decMachine, card: WIRE.decCard };
  for (const [k, list] of Object.entries(rejected)) list.forEach((t, i) => { if (decoders[k](t) !== null) throw new Error(`${k} ${i} should be refused`); });
  for (const [k, list] of Object.entries(good)) list.forEach((q: any, i) => { if (q.out === null) throw new Error(`${k} ${i} is not readable`); });
  return {
    ...good, fight, more, rejected,
    octahedron: many(16, (i) => { const v = i < 6 ? new Vector3().setComponent(i % 3, i < 3 ? 1 : -1) : dir(), [x, y] = WIRE.oct(v); return { v: v.toArray(), oct: [x, y], back: WIRE.unoct(x, y).toArray() }; }),
    marks: ['Sim000000000', 'abc', 'Kormoran2080'].map((key) => ({ key, sha: sha(key), mark: markOf(key) })),
    names: ['Lea', '  Jo  Smith ', 'Ümit', 'e\u0301', '\u202eabc', '\u0007', '', 'Ein viel zu langer Name', '🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀🚀'].map((n) => [n, cleanName(n)]),
  };
}
