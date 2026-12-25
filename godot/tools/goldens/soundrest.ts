// The script of the scene "alles" of sound.ts: everything the sound direction reacts to and that no scene of tests/audio_check.ts shows.
import { Vector3 } from 'three';

/** Starting at `from`, one of the list every `every` seconds */
const row = <T>(from: number, every: number, list: T[], f: (x: T) => void): [number, () => void][] => list.map((x, i) => [from + i * every, () => f(x)]);

/** @param w the game of the scenes (class W in tests/audio_check.ts) */
export function everythingElse(w: any) {
  const emit = (n: string, p?: any) => w.events.emit(n, p);
  const say = (id: string | null) => (w.story.radio.current = id ? { id } : null);
  w.sites = { site: (n: string) => ({ anchor: (a: string) => (n === 'damascus' && a === 'fans' ? new Vector3(8, 0, -20) : n === 'ligeia' && a === 'film' ? new Vector3(-20, 0, 12) : null) }) };
  w.clouds = { scene: (n: string) => ({ anchor: (a: string) => (n === 'jupiter_wolken' && a === 'schweber' ? new Vector3(300, 40, -600) : null) }) };
  w.body('earth', 0);
  w.setMode('boot');

  const plan: [number, () => void][] = [
    // ---------- Menu and ship ----------
    [1, () => w.setMode('menu')],
    [4, () => { w.setMode('flight'); w.stage('m0', ''); w.cue('new_game'); w.ship.alt = 4e5; w.ship.radarAlt = 4e5; }],
    [5, () => w.cue('m0_free')],
    [6, () => emit('lights', true)], [6.4, () => emit('autoland', true)], [6.8, () => emit('autoland', false)], [7.2, () => emit('decouple')], [7.6, () => emit('receiver', true)], [8, () => emit('receiver', false)],
    [8.4, () => emit('gear', 0)], [8.8, () => emit('liftoff')], [9.2, () => emit('bump', { reason: 'steep', v: 3 })], [9.5, () => emit('bump', { reason: 'steep', v: 30 })],
    [10, () => (w.ship.warnings = ['FAHRWERK'])], [11, () => (w.ship.warnings = ['SINKRATE'])], [15, () => (w.ship.warnings = ['TREIBSTOFF'])], [17, () => (w.ship.warnings = [])],
    [17.5, () => emit('touchdown', { v: 6, hard: true })],
    ...row(18, 0.5, ['ship_door', 'post_moon', 'anker_1', 'core_1', 'capsule_in', 'dive_out', 'lamp'], (id) => emit('interact', { id })),
    ...row(22, 1.5, ['Fly to the Moon', 'Fly to the Moon, 1,200 km', 'Land', null, 'Land at 3.5 m/s'], (text) => emit('objective', { text, hint: null })),
    [30, () => emit('objective', { text: 'Get out', hint: null })], [30.5, () => emit('photo', { size: 1 })],
    [31, () => emit('scan:start', { id: 'x' })], [33, () => emit('scan:stop', { id: 'x' })], [33.5, () => emit('scan:start', { id: 'x' })], [35, () => emit('scanned', { id: 'x', life: false })], [36, () => emit('scanned', { id: 'y', life: true })],
    [37, () => { w.story.cine = true; emit('scanned', { id: 'z', life: true }); emit('objective', { text: 'Not now', hint: null }); }], [38, () => (w.story.cine = false)],
    [39, () => emit('lightning', { distance: 90000, power: 1 })], [39.5, () => emit('lightning', { distance: 20000, power: 0.4 })],
    [40, () => { Object.assign(w.settings, { master: 0.5, music: 0.2, sfx: 1, voice: 0.6 }); emit('settings', w.settings); }],
    [41, () => { w.story.recovering = true; emit('crash', { v: 80 }); w.cue('crash'); }], [44, () => (w.story.recovering = false)],
    // ---------- On foot, with and without air ----------
    [46, () => { w.body('moon'); w.walk(); w.eva.jet.set(0, 2, 1); }], [48, () => w.eva.jet.set(0, 0, 0)],
    [48.2, () => emit('lights', true)], [48.6, () => emit('visor', true)], [49, () => emit('eva:hardland', { v: 5 })], [49.4, () => emit('interact', { id: 'lamp' })],
    [50, () => (w.eva.o2 = 0.1)], [56, () => (w.eva.o2 = 1)],
    ...row(50, 0.3, ['jump', 'land', 'scuff', 'walk'].flatMap((kind) => ['regolith', 'metal', 'ice', 'snow', 'rock', 'gravel', 'sand'].map((surface, i) => ({ kind, foot: i % 2 ? 'R' : 'L', surface, power: 0.2 + i * 0.13 }))), (p) => emit('step', p)),
    [59, () => w.body('mars')], ...row(59.5, 0.4, ['sand', 'rock', 'ice', 'metal'], (surface) => emit('step', { kind: 'walk', foot: 'L', surface, power: 0.7 })),
    [61, () => w.sound.action.knocks(new Vector3(40, -10, -60))],
    [62, () => emit('prop', { kind: 'take', n: 'core' })], [62.6, () => emit('prop', { kind: 'set', n: 'core', pos: new Vector3(1, -1.6, -2) })],
    [63.2, () => emit('post', { id: 'mars', kind: 'start', pos: null })], [64, () => emit('post', { id: 'mars', kind: 'placed', pos: new Vector3(2, -1.6, -2) })], [65, () => emit('post', { id: 'mars', kind: 'taken', pos: null })],
    [66, () => emit('machine', { id: 'x', kind: 'listen', pos: new Vector3(5, -1.6, -5) })], [66.5, () => emit('ref', { from: 'mars', to: 'venus' })], [67, () => emit('machine', { id: 'x', kind: 'ring', pos: new Vector3(0, -1.6, -12.5) })],
    [67.3, () => emit('machine', { id: 'x', kind: 'ring', pos: new Vector3(0, -1.6, -40) })], [67.6, () => emit('machine', { id: 'x', kind: 'jam', pos: new Vector3() })],
    [68, () => w.body('titan')], [72, () => w.body('enceladus')], [76, () => w.body('triton')], [78, () => w.cue('m9_choir')], [90, () => w.stage('free', '')],
    // ---------- Seen from outside ----------
    [91, () => { w.walk(false); w.ship.landed = false; w.flight.cam = 'chase'; w.ship.thrMain = 0.9; w.ship.speed = 900; w.ship.radarAlt = 2000; }],
    ...row(92, 2, ['venus', 'mars', 'jupiter', 'saturn', 'uranus', 'neptune', 'ganymede'], (id) => w.body(id)),
    [108, () => { w.flight.cam = 'cockpit'; w.ship.thrMain = 0; w.body('jupiter', 1e5); w.view.pos.set(0, 0, 0); }], [116, () => (w.ship.speed = 0)],
    // ---------- Capsule ----------
    [118, () => { w.body('europa'); w.cue('m5_descent'); }], [121, () => { w.dive.active = true; w.dive.phase = 'descent'; w.setMode('dive'); }], [124, () => { emit('dive:breakthrough'); w.dive.phase = 'water'; emit('dive:water'); w.cue('m5_water'); w.singer = 40; }],
    [126, () => emit('dive:bump', { v: 0.4 })], [127, () => emit('dive:bump', { v: 9 })], [128, () => emit('dive:ping', { d: 2000 })], [130, () => emit('dive:ping', { d: 60 })], [132, () => emit('dive:answer', { pos: new Vector3() })],
    [134, () => { w.dive.anchor = (n: string) => new Vector3(n === 'graze' ? 20 : 70, 0, 0); }], [146, () => { emit('dive:end'); w.dive.phase = 'ascent'; }], [149, () => { emit('dive:surface'); w.dive.active = false; w.setMode('flight'); w.cue('m5_surface'); }],
    // ---------- Every cue and stage that is left ----------
    ...row(152, 1, ['m9_listen', 'm9_answer', 'm5_ping', 'm9_last', 'm8_echo', 'm8_johanna', 'm3_cave', 'm6_rings', 'm7_silence', 'free'], (id) => w.cue(id)),
    [163, () => { say('m8_06'); w.cue('m8_johanna'); }], [164, () => { say(null); emit('say:end', { id: 'm8_06' }); }],
    ...row(165, 1, ['m9/wahl', 'm9/folge', 'm8/brief', 'm10/aufbruch', 'm10/erde', 'm1/signal', 'm1/bericht'], (x) => w.stage(...(x.split('/') as [string, string]))),
    [173, () => { w.story.done = true; w.cue('cockpit_boot'); }], [175, () => { w.paused = true; emit('paused', true); }], [176, () => emit('lights', true)], [178, () => { w.paused = false; emit('paused', false); }],
    [180, () => { w.setMode('menu'); w.cue('cockpit_off'); }],
  ];
  plan.sort((a, b) => a[0] - b[0]);
  let i = 0;
  return {
    length: 184,
    step(t: number) {
      while (i < plan.length && plan[i][0] <= t) plan[i++][1]();
      // Hanging at the lowest height sends this in every frame
      if (t > 112 && t < 114) emit('floor');
      if (t > 98 && t < 104) w.ship.rcs.set(0.5 * Math.sin(t * 3), 0, 0.2);
      else w.ship.rcs.set(0, 0, 0);
      w.ship.gLoad = t > 100 && t < 106 ? 6 : 1;
    },
  };
}
