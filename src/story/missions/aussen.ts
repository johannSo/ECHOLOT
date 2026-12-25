import { Vector3 } from 'three';
import type { Mission } from '../story'; import { smoothstep } from '../../core/math'; import { L } from '../../core/i18n';
const _a = new Vector3(), _b = new Vector3(), _p = new Vector3(), _f = new Vector3(), _z = new Vector3(), _q = new Vector3();
/** Uranus: alles abschalten und das Echo vorbeiziehen lassen. Johannas Brief. */
export const m8: Mission = { id: 'm8', title: L('Stille', 'Silence'), stages: [
  { id: 'anflug', async run(c) { await c.travel('uranus', undefined, { text: L('Dem Echo nach: Kurs auf den Uranus', 'Follow the echo: course for Uranus') }); c.title(L('Stille', 'Silence'), L('Uranus · 19,8 Astronomische Einheiten', 'Uranus · 19.8 astronomical units'), 5); await c.delay(2.5); await c.say('m8_01'); await c.delay(2); } },
  { id: 'horchen', at: { body: 'uranus' }, async run(c) {
    const g = c.g, s = g.ship; await c.travel('uranus'); void c.talk('m8_02'); c.cue('m8_silence'); c.goal({ kind: 'quiet' }); c.objective(L('Alles abschalten, was brummt', 'Switch off everything that hums'), () => (s.throttle > 0.05 ? L('X  Triebwerke aus', 'X  engines off') : s.lights ? L('L  Scheinwerfer aus', 'L  floodlights off') : L('Nichts anfassen', "Don't touch anything"))); await c.hold(() => s.throttle < 0.05 && !s.lights && Math.abs(s.rate.x) + Math.abs(s.rate.y) < 0.5, 4, L('Stille', 'Silence'), 60); await c.spoken();
    // Das Echo wandert von der Sonnenseite nach außen über den Himmel, wird lauter und wieder leiser
    _a.set(0, 0.12, -1).applyQuaternion(s.quat).normalize(); _b.copy(_a).cross(_p.set(0, 1, 0).applyQuaternion(s.quat)).normalize(); let t = 0; const src = { voices: 4, strength: 0.3, pos: () => _p.copy(_a).multiplyScalar(Math.cos(ang())).addScaledVector(_b, Math.sin(ang())).multiplyScalar(1e11).add(g.view.pos) }, ang = () => -0.75 + 1.5 * smoothstep(0, 85, t); const tick = c.until(() => { t = Math.min(80, t + c.s.dt); src.strength = 0.35 + 0.6 * smoothstep(0, 40, t); return false; }).catch(() => { });
    await c.listen(src, 16, L('Den Horcher auf dem Signal halten', 'Keep the Listener on the signal'), { label: L('Vier Stimmen', 'Four voices'), cone: 0.22, timeout: 130, hint: L('Es bewegt sich. Folge dem stärksten Ausschlag.', "It's moving. Follow the strongest reading.") }); c.cue('m8_echo'); await c.say('m8_03'); await c.delay(4); src.strength = 0; void tick; c.flags.voices = 4;
  } },
  { id: 'brief', async run(c) { await c.delay(3); c.cue('m8_johanna'); await c.cine(null, async () => { await c.say('m8_04'); await c.delay(1.2); await c.say('m8_05'); await c.delay(3); }); c.unlock('pers_johanna_brief'); await c.say('m8_06'); await c.delay(1.5); c.notify(L('Freiwillig: Der Mond Miranda ist landbar. Die Klippe Verona Rupes ist markiert.', 'Optional: you can land on the moon Miranda. The cliff Verona Rupes is marked.')); } },
] };

/** Triton: das letzte Echo und die Entscheidung. */
export const m9: Mission = { id: 'm9', title: L('Das letzte Echo', 'The Last Echo'), place: 'triton_feld', stages: [
  { id: 'neptun', async run(c) { await c.travel('neptune', undefined, { text: L('Das Echo einholen: Kurs auf den Neptun', 'Catch up with the echo: course for Neptune') }); c.title(L('Das letzte Echo', 'The Last Echo'), L('Neptun · 30 Astronomische Einheiten', 'Neptune · 30 astronomical units'), 5); await c.delay(3); await c.say('m9_01'); await c.delay(3); } },
  { id: 'landung', async run(c) { await c.travel('triton', 'triton_feld', { text: L('Weiter zum Mond Triton', 'On to the moon Triton') }); c.cue('m9_arrival'); void c.talk('m9_02'); await c.land('triton_feld', { text: L('Am Klareis-Feld landen', 'Land at the Clear Ice Field') }); c.unlock('ort_klareis'); } },
  { id: 'eis', async run(c) {
    const S = c.site('triton_feld'), ice = S.at('klareis', 20, 40, 0.1), e = c.eva, g = c.g; S.api('mood', 'calm'); await c.onFoot('triton_feld'); void c.talk('m9_03'); await c.goTo('triton_feld', ice, 5, L('Hinaus auf das klare Eis gehen', 'Walk out onto the clear ice'), L('Klares Eis', 'Clear ice')); c.goal({ kind: 'lampOff' }); if (e) { c.objective(L('Die Lampe ausmachen', 'Turn off the lamp'), L('L  Helmlampe', 'L  helmet lamp')); await c.until(() => !e.lamp, 90); if (e.lamp) e.lamp = false; } c.objective(null); c.cue('m9_dark'); await c.spoken(); await c.delay(2.5); await c.say('m9_04');
    c.goal({ kind: 'lookDown' }); c.objective(L('Nach unten sehen', 'Look down')); await c.until(() => _f.set(0, 0, -1).applyQuaternion(g.view.quat).dot(_p.copy(g.view.pos).normalize()) < -0.5, 60); c.objective(null); c.goal({ kind: 'wait' }); c.cue('m9_choir'); await c.delay(5); await c.say('m9_05'); c.unlock('leben_lichtchor'); await c.delay(9);
    // Das Echo kommt an: eine Lichtfront bis zum Horizont, alle Stimmen
    await c.receiverOn(); const src = { pos: () => _z, voices: 5, strength: 1, omni: true }; c.source(src); c.cue('m9_echo'); // Der Blick hebt sich dabei zum Horizont zwischen Neptun und der großen Kolonie, sonst sieht man die Front nur unter den Füßen
    const far = () => { const up = _p.copy(g.view.pos).normalize(); _f.copy(g.world.bodyPos('neptune')).sub(g.view.pos).normalize(); _f.addScaledVector(up, -_f.dot(up)).normalize(); const k = ice(); if (k) { _q.copy(k).addScaledVector(_f, 11).sub(g.view.pos); _q.addScaledVector(up, -_q.dot(up)); if (_q.dot(_f) > 3) _f.add(_q.normalize()).normalize(); } _f.addScaledVector(up, -0.12); return _f.multiplyScalar(1e4).add(g.view.pos); };
    await c.cine(far, async () => { S.api('wave'); S.api('mood', 'answer'); await c.delay(5); await c.say('m9_06'); await c.delay(12); src.strength = 0; c.cue('m9_last'); S.api('mood', 'silent'); await c.delay(7); }, { w: 0.9, fov: 0.95 }); await c.say('m9_07'); await c.delay(2.5);
  } },
  { id: 'wahl', async run(c) {
    const S = c.site('triton_feld'), K = S.at('klopfer', 26, 46, 1), g = c.g; S.api('mood', 'silent'); await c.onFoot('triton_feld'); await c.goTo('triton_feld', K, 6, L('Zum Klopfer gehen', 'Walk to the knocker'), L('Klopfer', 'Knocker')); await c.say('m9_08'); await c.use('triton_feld', 'klopfer', K, L('Entscheiden', 'Decide'), { hold: 0.8, radius: 3.5, text: L('Am Klopfer entscheiden', 'Decide at the knocker'), mark: L('Klopfer', 'Knocker') }); c.goal({ kind: 'choice' }); c.s.choosing = true; let pick: string = c.s.debug.bot?.choice ?? 'answer';
    try { const p = c.ui?.choice?.(L('Der Klopfer ist bereit.', 'The knocker is ready.'), [{ id: 'answer', label: L('Antworten', 'Answer'), detail: L('Deinen eigenen Puls ins Eis senden.', 'Send your own pulse into the ice.') }, { id: 'listen', label: L('Lauschen', 'Listen'), detail: L('Den Klopfer einpacken. Hören, was ohne uns geschieht.', 'Pack up the knocker. Hear what happens without us.') }]); if (p) { void Promise.resolve(p).then((x) => { pick = x; c.s.choosing = false; }); await c.until(() => !c.s.choosing); } } finally { c.s.choosing = false; }
    c.flags.branch = pick === 'listen' ? 'listen' : 'answer'; if (!c.ui?.choice) g.events.emit('choice', { id: c.flags.branch }); c.s.save('folge');
  } },
  { id: 'folge', async run(c) {
    const S = c.site('triton_feld'), ans = c.flags.branch !== 'listen'; await c.onFoot('triton_feld'); if (!c.rx?.on) c.rx?.toggle(true); const src = { pos: () => _z, voices: 1, strength: 0, omni: true }; c.source(src); c.goal({ kind: 'wait' });
    if (ans) { void c.eva?.playClip?.('kneel_scan'); await c.delay(2.5); S.api('knocker', true); src.strength = 0.8; c.cue('m9_answer'); await c.delay(3); await c.say('m9_a1'); await c.delay(3); await c.cine(null, async () => { S.api('mood', 'answer'); S.api('wave'); src.voices = 5; src.strength = 1; await c.delay(3); await c.say('m9_a2'); await c.delay(16); }, { fov: 0.96 }); }
    else { S.api('packKnocker'); await c.delay(1.5); await c.say('m9_b1'); c.cue('m9_listen'); await c.delay(13); S.api('mood', 'calm'); src.voices = 5; src.strength = 0.4; await c.delay(2.5); await c.cine(null, async () => { await c.say('m9_b2'); S.api('wave'); src.strength = 0.8; await c.delay(15); }, { fov: 0.96 }); }
    c.flags.voices = 5; chorus(c, true);
  } },
] };

/** Auf dem Rückweg über das Eis hört der Horcher den Chor weiter */
export const chorus = (c: any, on: boolean) => { if (c.rx) c.rx.ambient = on ? { pos: () => _z, voices: 5, strength: 0.35, omni: true } : null; };
/** Heimflug und Schluss. */
export const m10: Mission = { id: 'm10', title: L('Heimkehr', 'Homecoming'), stages: [
  { id: 'aufbruch', async run(c) { chorus(c, true); await c.aboard(L('Zurück an Bord', 'Back on board')); chorus(c, false); await c.delay(1); await c.later(L('Acht Stunden später', 'Eight hours later'), 8.4); c.cue('m10_home'); await c.say('m10_01'); await c.travel('earth', undefined, { text: L('Nach Hause: Kurs auf die Erde', 'Home: course for Earth'), depart: ['m10_02'], near: ['m10_03'] }); } },
  { id: 'erde', async run(c) {
    const g = c.g; await c.travel('earth'); c.cue('m10_earth'); c.title(L('Heimkehr', 'Homecoming'), L('Erde', 'Earth'), 5); await c.spoken(); await c.cine(() => (g.world.ref.id === 'earth' ? _z.set(0, 0, 0) : null), async () => { await c.delay(4); await c.say(c.flags.branch === 'listen' ? 'm10_b' : 'm10_a'); await c.delay(4); await c.say('m10_04'); await c.delay(5); await c.say('m10_05'); c.cue('m10_end'); await c.delay(3); await c.ext(c.s.fade(0, 3), 6); /* Breitbild bis ins Schwarz */ }, { w: 0.4, fov: 0.9 });
    const p = c.ui?.credits?.(); if (p) await c.ext(p, 400); await c.ext(c.s.fade(1, 2), 5); c.unlock('wis_danach'); c.notify(L('Freies Erkunden: Alle Welten stehen offen.', 'Free exploration: all worlds are open.'));
  } },
] };
