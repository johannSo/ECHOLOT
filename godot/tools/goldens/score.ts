// score.json.gz: what the sound director does over the whole story (after tests/score_story.ts): music, one-shots, sounds, loops, voices.
// score-fights.json.gz: the same with the other ending, and the bot also accepts the fight on the Moon that one may walk past
import { init, makeGame } from '../../../tests/storysim.ts';
import { trackBars } from '../../../src/audio/AudioEngine';
import { Sound } from '../../../src/audio/director';
import type { Context, Instance } from './common';

const DT = 1 / 30;
const BAR = 2.4; // seconds

export default async function (c: Context, me: Instance) {
  const { env } = me, g = me.run(() => makeGame()), log: any[] = [], loops = new Map<string, boolean>();
  let tick = 0;
  const note = (what: string, ...a: any[]) => log.push([tick, what, ...a]);
  me.run(() => listenIn(g, note, loops));
  g.events.on('story', (e: any) => note('stage', `${e.step}/${e.stage}`));
  g.events.on('cue', (e: any) => note('cue', e.id));
  await init(g);
  const brave = c.part === 'fights', choice = brave ? 'listen' : 'answer';
  g.ui.pick = choice;
  let done: any = null;
  void g.get('story').debug.autoplay({ choice, brave, limit: 240 }).then((r: any) => (done = r));
  while (!done && g.time < 9000) {
    me.run(() => {
      env.tick(DT);
      g.tick(DT);
      g.oneShotsEnd();
    });
    await c.macro();
    tick++;
  }
  if (done?.result !== 'ok' || done.errors.length) throw new Error(`story: ${done?.result} ${JSON.stringify(done?.errors)}`);
  const count: Record<string, number> = {};
  for (const e of log) count[e[1]] = (count[e[1]] ?? 0) + 1;
  c.log(`${(tick * DT / 60).toFixed(1)} min: ` + Object.entries(count).map(([k, n]) => `${k} ${n}`).join(', '));
  c.write(brave ? 'score-fights.json.gz' : 'score.json.gz', { about: ABOUT, choice, brave, dt: DT, barSeconds: BAR, seed: 12345, ticks: tick, counts: count, log });
}

const ABOUT = {
  log: '[tick, what, …]: stage (step/stage) · cue (id) · music (id or null, options of setMusic) only when it changes · oneShot (id, options), oneShotEnd (id), oneShotsStop · medium (name) · play (id, options) · loop (id, true or false) when a loop gets louder than 0.02 or quieter',
  engine: 'silent engine: running, now = game time, beat = now % 2.4, nextBar(m) = ceil((now + m) / 2.4) * 2.4, a one-shot lasts bars * 2.4 s, voices have length 0. The sound system runs in front of "interact". Style normal, German; choice = ending, brave = the machine on the Moon is accepted.',
};

const options = (o: any) => (o && typeof o === 'object' ? Object.fromEntries(Object.entries(o).filter(([, v]) => v !== undefined && typeof v !== 'function').map(([k, v]: any) => [k, v && typeof v === 'object' ? (typeof v.toArray === 'function' ? v.toArray() : JSON.parse(JSON.stringify(v))) : v])) : o ?? null);

function listenIn(g: any, note: (what: string, ...a: any[]) => void, loops: Map<string, boolean>) {
  const shots: { id: string; end: number; done: () => void }[] = [];
  let music: string | null = null;
  const engine: any = {
    running: true, get now() { return g.time; }, epoch: 0, get beat() { return g.time % BAR; }, latency: 0, musicId: null, memory: {},
    nextBar: (m = 0.06) => Math.ceil((g.time + m) / BAR) * BAR,
    unlock: async () => true,
    setMusic(id: string | null, o: any) {
      if (id === music) return;
      music = id;
      note('music', id, options(o));
    },
    playOneShotMusic(id: string, o: any) {
      note('oneShot', id, options(o));
      return new Promise<void>((done) => shots.push({ id, end: g.time + trackBars(id) * BAR, done }));
    },
    stopOneShots() {
      if (shots.length) note('oneShotsStop');
      for (const s of shots.splice(0)) s.done();
    },
    play(id: string, o: any) {
      note('play', id, options(o));
      return { stop() { } };
    },
    loop(id: string) {
      return {
        set(p: any) {
          const on = p.gain > 0.02;
          if (on !== (loops.get(id) ?? false)) {
            loops.set(id, on);
            note('loop', id, on);
          }
        },
        stop() { },
      };
    },
    setMedium: (m: string) => note('medium', m),
    voice: () => 0,
  };
  // everything else the director asks of the engine has no effect
  const silent = new Proxy(engine, { get: (t, k) => (k in t ? t[k] : () => undefined), set: (t, k, v) => ((t[k] = v), true) });
  g.systems.splice(g.systems.findIndex((s: any) => s.name === 'interact'), 0, new Sound(g, silent));
  g.oneShotsEnd = () => {
    for (let i = shots.length - 1; i >= 0; i--) if (g.time > shots[i].end) {
      const [s] = shots.splice(i, 1);
      note('oneShotEnd', s.id);
      s.done();
    }
  };
}
