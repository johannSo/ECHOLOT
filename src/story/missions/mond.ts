import { Quaternion, Vector3 } from 'three';
import type { Mission } from '../story'; import { eastNorth, saturate } from '../../core/math'; import { duelHint, schuerfer } from '../schuerfer'; import type { Ctx } from '../ctx'; import { L, dec } from '../../core/i18n';
const _d = new Vector3(), _e = new Vector3(), _f = new Vector3();
/** Erdorbit: das Schiff wecken, Lage und Schub ausprobieren, Kurs setzen. */
export const m0: Mission = { id: 'm0', title: L('Guten Morgen', 'Good Morning'), stages: [
  { id: 'boot', async run(c) {
    const g = c.g, f = g.get('flight'), power = (k: number) => g.get('shipView')?.power?.(k); if (f) f.locked = true; g.pipeline.fade = 0; power(0); c.cue('cockpit_off');
    try {
      await c.delay(2.2); c.title('ECHOLOT', L('1. März 2080 · 412 km über dem Pazifik', '1 March 2080 · 412 km above the Pacific'), 6); void c.s.fade(1, 5); await c.delay(3.2); void c.talk('m0_01'); await c.delay(1.5);
      c.objective(L('Bordsysteme hochfahren', "Power up the ship's systems"), L('F  gedrückt halten', 'F  hold')); await c.press('boot', L('Bordsysteme hochfahren', "Power up the ship's systems"), 1.3); c.objective(null); c.cue('cockpit_boot'); let k = 0; await c.until(() => { k += c.s.dt / 3.2; power(saturate(k)); return k >= 1; }); await c.spoken();
    } finally { if (f) f.locked = false; power(1); }
    c.unlock('tech_kormoran', 'pers_lot'); await c.say('m0_02'); c.unlock('pers_falk'); await c.delay(0.6); await c.say('m0_03', 'm0_04');
  } },
  { id: 'lage', async run(c) {
    const g = c.g; void c.talk('m0_05'); c.goal({ kind: 'align', pos: () => _d.set(0, 0, 0) }); c.marker('goal', () => (g.world.ref.id === 'earth' ? _e.set(0, 0, 0) : null), L('Erde', 'Earth'), 'goal'); c.objective(L('Die Erde ins Fenster drehen', 'Turn until Earth is in the window'), L('MAUS  Nicken und Gieren   ·   Q  oder E  Rollen', 'MOUSE  pitch and yaw   ·   Q  or E  roll')); const face = () => _f.set(0, 0, -1).applyQuaternion(g.ship.quat).dot(_d.copy(g.ship.pos).normalize()) < -0.8;
    await c.hold(face, 1.4, L('Erde im Fenster', 'Earth in the window'), 150); c.marker('goal', null); c.cue('m0_free'); await c.spoken();
  } },
  { id: 'schub', async run(c) {
    const s = c.g.ship; void c.talk('m0_06'); c.goal({ kind: 'thrust' }); c.objective(L('Schub geben', 'Apply thrust'), L('W  vorwärts   ·   S  zurück   ·   X  Bremse', 'W  forward   ·   S  back   ·   X  brake')); let v0 = s.speed; await c.hold(() => s.throttle > 0.3 && s.speed > v0 + 20, 2.2, L('Schub', 'Thrust'), 120, 0); await c.spoken(); v0 = 0;
  } },
  { id: 'kurs', async run(c) { void c.talk('m0_07'); await c.travel('moon', 'daedalus', { text: L('Kurs auf den Mond setzen', 'Set course for the Moon'), depart: ['m0_08'] }); } },
] };

/** Lampe am offenen Empfängerschrank: Der Schrank liegt im Schatten, der Spieler meist nicht, darum hilft die Automatik hier nach. Von Hand geschaltet bleibt von Hand. */
let rackLamp = false; export const lampOn = (g: any) => { const e = g.get('eva'); if (e && e.lampAuto && !rackLamp) { rackLamp = true; e.lampAuto = false; if (!e.lamp) { e.lamp = true; g.events.emit('lights', true); } } }, lampOff = (g: any) => { const e = g.get('eva'); if (e && rackLamp && e.lamp) e.lampAuto = true; rackLamp = false; };
/** Umgekippte Antenne: liegt auf zwei Dipolarmen und zwei Füßen, der Mast zeigt 24° nach oben */ export const LIE = { heading: 2.3, lie: new Quaternion().setFromAxisAngle(new Vector3(1, 0, 0), 1.15), up: 0.21 };
/** Mitte zwischen Schrank und Leiter, 3 m neben dem Weg: erst nach der Landung bekannt, das Schiff darf bis zu 450 m entfernt stehen */
export const beside = (c: Ctx) => { const rack = c.site('daedalus').at('rack', 22, 14), h = new Vector3(), p = new Vector3(), d = new Vector3(); return () => { const g = c.g, e = c.eva, r = rack(); if (!e || !r || !g.ship.landed || g.world.ref.id !== 'moon') return null; e.hatchPos(h); d.copy(r).sub(h); p.copy(h).addScaledVector(d, 0.5); return p.addScaledVector(d.cross(_e.copy(p).normalize()).normalize(), 3); }; };
/** Blick beim ersten Hören */
export function skyward(c: Ctx) { const g = c.g, w = g.world, jup = () => _d.copy(w.bodyPos('jupiter')); return () => { /* Jupiter steht oft unter dem Horizont, fast im Zenit oder neben der Sonne; dann geht der Blick übers offene Feld in den schwarzen Himmel im Südwesten */ const p = jup().sub(g.view.pos).normalize(), u = _f.copy(g.view.pos).normalize(), h = p.dot(u); if (h > 0.1 && h < 0.55 && p.dot(w.sunDir) < 0.8) return w.bodyPos('jupiter'); const { east, north } = eastNorth(u); return p.copy(u).multiplyScalar(0.24).addScaledVector(north, -0.82).addScaledVector(east, -0.57).multiplyScalar(1e6).add(g.view.pos); }; }
/** Daedalus: Antenne aufrichten, Speicherkern bergen, das Signal zum ersten Mal hören. */
export const m1: Mission = { id: 'm1', title: L('Rückseite', 'The Far Side'), place: 'daedalus', stages: [
  { id: 'anflug', async run(c) { await c.travel('moon', 'daedalus'); c.title(L('Rückseite', 'The Far Side'), L('Mond · Krater Daedalus', 'Moon · Daedalus crater'), 5); void c.talk('m1_01', 'm1_02'); await c.land('daedalus', { low: 'm1_03', text: L('Bei der Station Daedalus landen', 'Land at Daedalus station') }); await c.say('m1_04'); } },
  { id: 'station', built: 'moon', async run(c) {
    rackLamp = false; const S = c.site('daedalus'), rack = S.at('rack', 22, 14), P = c.g.get('posts'), keys = L('WASD  gehen   ·   LEER  springen   ·   L  Lampe', 'WASD  walk   ·   LEER  jump   ·   L  lamp'), walk = L('Zur Radiostation gehen', 'Walk to the radio telescope');
    // Antenne: liegt am Weg, der beste Platz ist gut zwanzig Meter weiter im offenen Feld. Die Maschine steht schon da und schläft bis zum Rückweg
    const flat = S.at('antenne_boden', 9, 2, 0), lies = S.at('antenne', 9, 2, 0.5), field = S.at('antenne_feld', 9, 2, 0), best = () => { const m = field(); return m ? P?.spot(m, 3) ?? null : null; }, todo = !!P && !P.has('moon'), prop = todo ? c.prop('antenne', flat, LIE) : null; schuerfer(c.g, 'moon', beside(c), { near: undefined }); if (todo) c.dark(best);
    await c.onFoot('daedalus'); c.unlock('tech_anzug'); void c.talk('m1_05'); c.cue('m1_station');
    if (todo) {
      void c.talk('m1_b1'); await c.goTo('daedalus', flat, 9, L('Zur umgefallenen Antenne gehen', 'Walk to the fallen antenna'), L('Umgefallene Antenne', 'Fallen antenna'), keys); await c.use('daedalus', 'post_antenne', lies, L('Antenne aufnehmen', 'Pick up the antenna'), { hold: 0.9, radius: 3, text: L('Die umgefallene Antenne aufnehmen', 'Pick up the fallen antenna'), mark: L('Umgefallene Antenne', 'Fallen antenna') }); prop?.hide(); c.s.carry.take('antenne'); c.on('post', (p) => { if (p.kind === 'placed') c.s.carry.drop(); });
      await c.placeByEar('daedalus', { id: 'moon', body: 'moon', kind: 'antenne', best, src: { voices: 1, tone: true }, text: L('Den besten Platz für die Antenne finden', 'Find the best spot for the antenna'), label: L('Klarer Empfang', 'Clear reception') }); void c.talk('m1_b2');
    }
    await c.goTo('daedalus', rack, 7, todo ? L('Zum Empfängerschrank gehen', 'Walk to the receiver cabinet') : walk, L('Empfängerschrank', 'Receiver cabinet'), keys); c.unlock('tech_daedalus'); await c.spoken(); void c.talk('m1_06');
    await c.use('daedalus', 'rack_door', rack, L('Klappe öffnen', 'Open the hatch'), { hold: 0.9, text: L('Klappe öffnen', 'Open the hatch'), mark: L('Empfängerschrank', 'Receiver cabinet') }); S.api('openRack'); lampOn(c.g); await c.delay(1.6); await c.use('daedalus', 'rack_core', rack, L('Speicherkern ziehen', 'Pull the memory core'), { hold: 1.6, text: L('Speicherkern entnehmen', 'Remove the memory core'), mark: L('Speicherkern', 'Memory core'), clip: 'interact' }); S.api('takeCore');
  } },
  { id: 'signal', async run(c) {
    const S = c.site('daedalus'), g = c.g, w = g.world; S.api('state', 2); lampOn(g); await c.say('m1_07'); await c.receiverOn(); c.cue('signal_first'); const jup = () => _d.copy(w.bodyPos('jupiter')), above = skyward(c);
    c.source({ pos: jup, voices: 1, strength: 0.95, omni: true }); await c.cine(above, async () => { await c.delay(9.5); await c.say('m1_08'); await c.delay(3); await c.say('m1_09'); c.unlock('wis_signal'); }, { w: 0.9 });
  } },
  { id: 'bericht', async run(c) {
    const g = c.g; lampOff(g); // Der Schürfer am Rückweg: Wer will, schaltet ihn ab; Ziel bleibt die Leiter
    if (c.eva?.active) { let talks = false; const M = schuerfer(g, 'moon', beside(c), { /* erst die Erklärung, dann der erste Schlag */ wait: () => talks }); if (M && !M.off) { const mine = (p: any, k: string) => p.id === 'moon' && p.kind === k; c.on('machine', (p) => { if (mine(p, 'wake') && !c.s.radio.heard.has('m1_f1')) { talks = true; void c.talk('m1_f1').then(() => { talks = false; }); } if (mine(p, 'off')) { c.unlock('tech_schuerfer'); void c.talk('m1_f2'); } }); c.on('say:end', (p) => { if (p.id === 'm1_f1') c.unlock('tech_schuerfer'); }); } await c.aboard(undefined, () => (M?.awake && M.placed && M.pos.distanceTo(c.eva.pos) < 20 ? duelHint(g, M) : null)); }
    await c.delay(1); const up = () => g.world.ref.id !== 'moon' || g.ship.alt > 30000; c.goal({ kind: 'alt', min: 32000 }); c.objective(L('Aufsteigen, bis der Relaissatellit uns hört', 'Climb until the relay satellite can hear us'), () => (g.ship.landed ? L('LEER  Abheben und steigen', 'LEER  lift off and climb') : L(`Höhe ${dec(g.ship.alt / 1000)} von 30 km   ·   LEER  steigen`, `Altitude ${dec(g.ship.alt / 1000)} of 30 km   ·   LEER  climb`))); await c.until(up); c.objective(null);
    await c.say('m1_10', 'm1_11'); c.unlock('tech_nereus', 'pers_johanna'); await c.delay(1.2); await c.say('m1_12'); c.unlock('tech_horcher'); c.notify(L('Das innere Sonnensystem ist freigegeben. Umwege sind erlaubt.', 'You are cleared for the inner solar system. Detours are allowed.'));
  } },
] };
