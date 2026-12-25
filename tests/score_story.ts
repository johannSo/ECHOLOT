/** Die ganze Handlung mit der echten Tonregie auf einer stummen Engine: wann spielt was? Aufruf: node tests/score_story.mjs [--choice listen] */
export * from './storysim';
import { Sound } from '../src/audio/director'; import { trackBars } from '../src/audio/AudioEngine';
export function listenIn(g: any, log: (s: string) => void) {
  const shots: { id: string; end: number; r: () => void }[] = [], state = { music: null as string | null, since: 0, used: new Map<string, number>(), played: new Map<string, number>(), silent: 0, longest: 0, longestAt: '' };
  const step = () => `${g.get('story')?.step ?? '-'}/${g.get('story')?.stage?.id ?? ''}`;
  const E: any = { running: true, get now() { return g.time; }, epoch: 0, get beat() { return g.time % 2.4; }, latency: 0, nextBar: (m = 0.06) => Math.ceil((g.time + m) / 2.4) * 2.4, musicId: null, memory: {}, unlock: async () => true,
    setMusic(id: string | null, o: any = {}) { if (id === state.music) return; log(`${state.music ?? '–'} → ${id ?? '–'}  (${(o.fade ?? 0).toFixed(1)} s${o.from ? ', ab Takt ' + o.from : ''})`); if (id === null) state.silent = g.time; else { const d = g.time - state.silent; if (state.music === null && d > state.longest) { state.longest = d; state.longestAt = step(); } } state.music = id; },
    playOneShotMusic(id: string, o: any = {}) { log(`   * ${id}${o.gain && o.gain !== 1 ? ' ×' + o.gain : ''}`); return new Promise<void>((r) => shots.push({ id, end: g.time + trackBars(id) * 2.4, r })); }, stopOneShots() { for (const s of shots.splice(0)) { if (s.end - g.time > 1) log(`   * ${s.id} abgebrochen, ${(s.end - g.time).toFixed(0)} s vor Schluss`); s.r(); } },
    play(id: string) { state.used.set(id, (state.used.get(id) ?? 0) + 1); return { stop() { } }; }, loop(id: string) { return { set(p: any) { if (p.gain > 0.02) state.played.set(id, (state.played.get(id) ?? 0) + 1); }, stop() { } }; }, setMedium(m: string) { log(`   [${m}]`); }, voice: () => 0 };
  const e = new Proxy(E, { get: (t, k) => (k in t ? t[k] : () => undefined), set: (t, k, v) => ((t[k] = v), true) }), s = new Sound(g, e as any); g.systems.splice(g.systems.findIndex((x: any) => x.name === 'interact'), 0, s); g.events.on('cue', (c: any) => log(`— ${c.id}`));
  return { state, tick() { for (let i = shots.length - 1; i >= 0; i--) if (g.time > shots[i].end) { const x = shots.splice(i, 1)[0]; x.r(); } } };
}
