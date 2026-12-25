// story-<style>-<ending>-<lang>.json.gz: the whole story played by the bot · story-m0-m1.json.gz: only the first two missions
import { init, makeGame } from '../../../tests/storysim.ts';
import { clamp, lookQuat } from '../../../src/core/math';
import { Vector3 } from 'three';
import type { Context, Instance } from './common';

const DT = 1 / 30;
const TRACK_EVERY = 300; // ticks: 10 s
const SAVE_KEY = 'echolot.save.v1';
/** Sent every few frames, of no use for comparing the story */
const LEFT_OUT = new Set<string>(['step']);
const UI_CALLS = ['objective', 'notify', 'title', 'choice', 'fade', 'letterbox', 'hud', 'credits', 'openMap', 'openLog'];

type Style = 'normal' | 'auto' | 'ruhig' | 'eilig';
interface Options { style: Style; ending: 'answer' | 'listen'; lang: 'de' | 'en'; brave: boolean; until: string | null }

export default async function (c: Context) {
  if (c.part === 'm0-m1') {
    const runs = [];
    for (const style of ['normal', 'auto'] as const) for (const lang of ['de', 'en'] as const) for (const brave of [false, true]) runs.push(await play(c, { style, ending: 'answer', lang, brave, until: 'm2' }));
    c.write('story-m0-m1.json.gz', { about: ABOUT, runs });
    return;
  }
  const [style, ending, lang] = c.part!.split('-') as [Style, 'answer' | 'listen', 'de' | 'en'];
  c.write(`story-${c.part}.json.gz`, { about: ABOUT, runs: [await play(c, { style, ending, lang, brave: true, until: null })] });
}

const ABOUT = {
  dt: DT, seed: 12345,
  events: '[tick, name, payload]: everything sent through g.events in this order, except: ' + [...LEFT_OUT].join(', ') + '. Vectors are arrays, functions "fn", undefined is left out.',
  ui: '[tick, method, arguments] of the calls the story makes to the user interface',
  track: 'every 10 s after the tick; draws = random numbers used so far by the game code (three.js uuids do not count)',
  saves: '[tick, step/stage, content of ' + SAVE_KEY + '] at every "save" event',
  terrain: 'R = radius of the body, d = normalize(p): h = 40 sin(d.x R / 9000) cos(d.z R / 7000) + 1.2 sin(d.x R / 60); heightAt(p) = h, altitude(p) = |p| - R - h, normalAt(p) = d (NOT the slope), pending 0. Exists while the reference body is landable and the camera is closer than 9 R; surface and surfaceReady are sent in the tick it appears.',
  diveAutopilot: 'The stand-in for the dive in tests/storysim.ts has no autopilot, so the styles auto and eilig would get stuck there. Added here, in front of its update, while g.mode is dive and guide.auto is set: quat = lookQuat(guide.pos - dive.pos, (0,1,0)); for this one update input.virtual.forward = clamp(guide.dist / 22, 0.35, 1).',
  loop: 'bench tests/storysim.ts: time += dt, input.beginFrame, world.update unless cruising, all systems update, camera, terrain, all systems late, input.endFrame; then all waiting continuations run until none is left',
};

/** Plain copy with full precision, as in tests/baseline/solo.mjs */
function plain(p: any, depth = 0): any {
  if (typeof p === 'function') return 'fn';
  if (p === undefined) return null;
  if (typeof p === 'number') return Number.isFinite(p) ? p : String(p);
  if (!p || typeof p !== 'object') return p;
  if (typeof p.toArray === 'function') return p.toArray().map((x: any) => plain(x));
  if (depth > 6) return '…';
  if (Array.isArray(p)) return p.map((x) => plain(x, depth + 1));
  return Object.fromEntries(Object.keys(p).sort().filter((k) => p[k] !== undefined).map((k) => [k, plain(p[k], depth + 1)]));
}

async function play(c: Context, o: Options) {
  const me = await c.fresh({ seed: 12345, lang: o.lang });
  const result = await me.module.record(c, me, o);
  me.free();
  return result;
}

/** See ABOUT.diveAutopilot; the real capsule does the same more softly (game/dive.ts, look and swim). */
function addDiveAutopilot(g: any) {
  const dive = g.dive, update = dive.update.bind(dive), up = new Vector3(0, 1, 0), way = new Vector3();
  dive.update = (dt: number) => {
    const guide = g.get('guide');
    if (g.mode !== 'dive' || !guide.auto) return update(dt);
    const keys = g.input.virtual;
    lookQuat(way.copy(guide.pos).sub(dive.pos), up, dive.quat);
    g.input.virtual = { ...keys, forward: clamp(guide.dist / 22, 0.35, 1) };
    update(dt);
    g.input.virtual = keys;
  };
}

/** Runs inside the fresh copy of the game code, so that its language and random numbers apply. */
export async function record(c: Context, me: Instance, o: Options) {
  const { env } = me, g = me.run(() => makeGame());
  addDiveAutopilot(g);
  await init(g);
  g.ui.pick = o.ending;
  let tick = 0;
  const events: any[] = [], ui: any[] = [], saves: any[] = [], track: any[] = [];
  const emit = g.events.emit.bind(g.events);
  g.events.emit = (name: string, payload: any) => {
    if (!LEFT_OUT.has(name)) events.push([tick, name, plain(payload)]);
    if (name === 'save') saves.push([tick, `${payload.step}/${payload.stage ?? ''}`, JSON.parse(env.store.get(SAVE_KEY) ?? 'null')]);
    return emit(name, payload);
  };
  for (const name of UI_CALLS) {
    const call = g.ui[name].bind(g.ui);
    g.ui[name] = (...a: any[]) => {
      ui.push([tick, name, plain(a)]);
      return call(...a);
    };
  }
  let done: any = null;
  void g.get('story').debug.autoplay({ choice: o.ending, style: o.style, brave: o.brave, until: o.until, limit: 240 }).then((r: any) => (done = r));
  while (!done && g.time < 9000) {
    me.run(() => {
      env.tick(DT);
      g.tick(DT);
    });
    await c.macro();
    if (++tick % TRACK_EVERY === 0) {
      const s = g.ship, e = g.get('eva'), v = (x: any) => x.toArray();
      track.push({ tick, mode: g.mode, ref: g.world.ref.id, jd: g.world.jd, draws: env.draws, landed: s.landed, ship: { pos: v(s.pos), vel: v(s.vel), quat: v(s.quat), fuel: s.fuel }, eva: { active: e.active, pos: v(e.pos) }, view: v(g.view.pos) });
    }
  }
  const result = done?.result ?? 'TIME';
  if (result !== 'ok' || done.errors.length) throw new Error(`${JSON.stringify(o)}: ${result} ${JSON.stringify(done?.errors)}`);
  const count: Record<string, number> = {};
  for (const e of events) count[e[1]] = (count[e[1]] ?? 0) + 1;
  c.log(`${o.style} ${o.ending} ${o.lang}${o.brave ? ' brave' : ''}: ${(tick * DT / 60).toFixed(1)} min, ${events.length} events, ${env.draws} draws, ${saves.length} saves`);
  return { options: o, result, ticks: tick, systems: g.systems.map((s: any) => s.name), counts: count, events, ui, saves, track };
}
