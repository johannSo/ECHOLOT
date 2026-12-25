// ui.json.gz: texts, numbers and marker positions of the HUD, taken from the classes of src/ui themselves
import fs from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import path from 'node:path';
import { Quaternion, Vector3 } from 'three';
import { lookQuat, latLonToDir } from '../../../src/core/math';
import { Events } from '../../../src/core/events';
import { LANG } from '../../../src/core/i18n';
import * as F from '../../../src/ui/fmt';
import { Hud } from '../../../src/ui/hud';
import { Markers } from '../../../src/ui/markers';
import { stack } from '../../../src/ui/stack';
import { BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { ShipState } from '../../../src/game/shipState';
import { q4, v3, type Context, type Instance } from './common';

const SCREENS = [[1280, 720], [1920, 1080], [2560, 1080]];

export default async function (c: Context) {
  const de = await c.fresh({ dom: true });
  const en = await c.fresh({ dom: true, lang: 'en' });
  const one = (i: Instance) => i.run(() => i.module.texts(c.home));
  const result = {
    de: one(de), en: one(en),
    stack: de.run(() => de.module.stacks(c.rng(7))),
    markers: SCREENS.flatMap(([w, h], i) => de.run(() => de.module.scenes(w, h, c.rng(100 + i)))),
    gauges: SCREENS.flatMap(([w, h], i) => de.run(() => de.module.gauges(w, h, c.rng(200 + i)))),
    dive: { de: de.run(() => de.module.dives(c.rng(400))), en: en.run(() => en.module.dives(c.rng(400))) },
    ice: SCREENS.flatMap(([w, h], i) => de.run(() => de.module.ice(w, h, c.rng(300 + i)))),
  };
  de.free();
  en.free();
  c.log(`${result.de.pages.length} texts, ${result.stack.length} stacks, ${result.markers.length} marker scenes, ${result.gauges.length} gauges, ${result.ice.length} times ice`);
  c.write('ui.json.gz', result);
}

/** Two private functions of src/ui/ui.ts, cut out because the file itself needs a style sheet. */
function privates(home: string) {
  const text = fs.readFileSync(path.join(home, 'src/ui/ui.ts'), 'utf8');
  const cut = (from: string, to: string) => text.slice(text.indexOf(from), text.indexOf(to, text.indexOf(from)));
  const code = stripTypeScriptTypes(cut('function split(', '/** „F  Öffnen"') + cut('export function rich(', 'export type { Vector3 }').replace('export ', ''));
  const h = (_tag: string, a: { class: string }, ...kids: unknown[]) => ({ class: a.class, kids });
  const doc = { createTextNode: (t: string) => t };
  return new Function('h', 'L', 'document', code + '; return { split, rich };')(h, (d: unknown, e: unknown) => (LANG === 'en' ? e : d), doc);
}

export function texts(home: string) {
  const { split, rich } = privates(home);
  const lines: { de: string; en: string }[] = Object.values(JSON.parse(fs.readFileSync(path.join(home, 'src/story/lines.json'), 'utf8')) as any).flat() as any;
  const spoken = lines.map((l: any) => (LANG === 'en' ? l.en ?? l.text_en : l.text ?? l.de)).filter((t: unknown): t is string => typeof t === 'string' && t.length > 90);
  const hints = LANG === 'en'
    ? ['M  Open the system map, choose a destination. Then T  cruise.', 'LEER  lift off, SHIFT  faster', 'No keys here.', 'No way back? F  hold: LOT steers the suit to the ship.']
    : ['M  Systemkarte öffnen, Ziel wählen. Danach T  Reiseflug.', 'LEER  abheben, SHIFT  schneller', 'Keine Taste hier.', 'Kein Weg zurück? F  halten: LOT steuert den Anzug zum Schiff.'];
  const metres = [0, 0.04, 0.05, 3.3, 9.949, 9.95, 12.5, 994.9, 995, 1000, 1250, 12640, 99499, 99500, 367900000, 431000, 999499, 999500, 9.99e6, 1.0001e7, 367912345, 9.994e8, 9.996e8, 1.234e9, 9.99e9, 1.5e10, 7.39e10, 7.4e10, 7.7e11, 4.5e12, 2e15, 9.4607e16, -3.3];
  const speeds = [0, 0.04, 2.25, 5.4, 9.949, 9.95, 212.4, 999.4, 999.5, 1234, 12640, 99949, 99950, -4.2];
  const pascals = [0, 0.009, 0.01, 3.14, 9.96, 10, 99.9, 100, 610, 9999, 1e4, 101325, 9.2e6, 1.234e6];
  const kelvins = [2.7, 40, 93.7, 250, 272.65, 273.15, 288.15, 737];
  const jds = [2480824.5, 2480825.26, 2480829.9, 2481021.2, 2481300.77, 2482000.5];
  return {
    pages: spoken.flatMap((t) => [44, 71, 96, 104].map((max) => ({ t, max, out: split(t, max) }))),
    rich: hints.map((t) => ({ t, out: rich(t) })),
    num: [0, 0.4, 0.5, -0.4, 1.25, 2.5, 999.5, 1000, 12345.678, -1234.5, 1e6].flatMap((v) => [0, 1, 2, 3].map((d) => [v, d, F.num(v, d)])),
    dist: metres.map((m) => [m, ...F.dist(m)]),
    speed: speeds.map((v) => [v, ...F.speed(v)]),
    press: pascals.map((p) => [p, F.press(p)]),
    temp: kelvins.map((k) => [k, F.temp(k)]),
    date: jds.map((j) => [j, F.day(j), F.date(j)]),
  };
}

export function stacks(next: () => number) {
  const out = [];
  for (let k = 0; k < 60; k++) {
    const tags = Array.from({ length: 2 + Math.floor(next() * 6) }, () => ({ x: (next() - 0.5) * 400, y: (next() - 0.5) * 300, w: 50 + next() * 90, h: 18 + next() * 20, gap: 48, up: 0 }));
    const before = tags.map((t) => [t.x, t.y, t.w, t.h, t.gap]);
    stack(tags, 6.4, -360, 192);
    out.push({ in: before, out: tags.map((t) => [t.x, t.y, t.up]) });
  }
  return out;
}

/** Random cameras and markers over the Moon and near the Earth; every element as the browser would place it. */
export function scenes(W: number, H: number, next: () => number) {
  const rem = Math.min(44, Math.max(14, 6 + Math.min(0.0078 * W, 0.0139 * H)));
  Object.assign(globalThis, { innerWidth: W, innerHeight: H, getComputedStyle: () => ({ fontSize: rem + 'px' }), Node: document.createElement('i').constructor });
  const out: any[] = [];
  const between = (a: number, b: number) => a + (b - a) * next();
  for (let k = 0; k < 24; k++) {
    const world = new World();
    const ship = new ShipState();
    const kind = ['foot', 'low', 'orbit', 'earth'][k % 4];
    const body = kind === 'earth' ? 'earth' : 'moon';
    if (body !== 'earth') world.setRef(body);
    const R = BODY[body].R;
    const up = latLonToDir(between(-60, 60), between(-180, 180));
    const height = { foot: 1.7, low: between(40, 9000), orbit: between(3e4, 3e6), earth: between(3e5, 5e7) }[kind]!;
    const view = { pos: up.clone().multiplyScalar(R + height), quat: new Quaternion(), fov: k % 5 === 4 ? 42 : 62 };
    const dir = new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
    if (kind === 'foot') dir.addScaledVector(up, -dir.dot(up) * 0.9).normalize();
    lookQuat(dir, up, view.quat);
    ship.pos.copy(kind === 'foot' ? up.clone().multiplyScalar(R).add(new Vector3(between(-90, 90), between(-90, 90), between(-90, 90))) : view.pos);
    ship.vel.set(between(-900, 900), between(-900, 900), between(-900, 900));
    if (k % 3 === 0) ship.vel.copy(dir).multiplyScalar(800).add(new Vector3(between(-90, 90), between(-90, 90), 0));
    ship.speed = ship.vel.length();
    ship.alt = kind === 'foot' ? 0 : height;
    ship.landed = kind === 'foot';
    const nav = k % 4 === 1 ? { body: 'moon', place: 'daedalus' } : k % 8 === 3 ? { body: 'moon' } : k % 8 === 7 ? { body: 'jupiter' } : null;
    const parts: any = { flight: { cam: k % 2 ? 'chase' : 'cockpit' }, receiver: { shown: k % 3 === 1 }, story: { nav } };
    const g: any = { world, ship, view, mode: kind === 'foot' ? 'eva' : 'flight', events: new Events(), terrain: null, surfaceId: null, crew: null, get: (n: string) => parts[n], camera: { quaternion: view.quat, fov: view.fov } };
    const talking = k % 5 === 1;
    const m = new Markers({ g, talking } as any);
    const forward = new Vector3(0, 0, -1).applyQuaternion(view.quat);
    const scale = { foot: 60, low: 3000, orbit: 2e5, earth: 1e7 }[kind]!;
    const defs = (['goal', 'ship', 'poi', 'life', 'target', 'goal'] as const).map((type, i) => {
      const p = view.pos.clone().addScaledVector(forward, scale * between(0.1, 1)).add(new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).multiplyScalar(scale * (i % 2 ? 0.25 : 1.2)));
      return { id: `n${i}`, pos: v3(p), label: ['Daedalus', 'Kormoran', 'Felsblock', 'Biofilm', 'Ziel', 'Empfängerschrank'][i], kind: type, minDist: i === 1 ? scale * 0.6 : i === 2 ? 0 : 0, edge: i === 2 && k % 2 ? true : undefined, bare: i === 4 };
    });
    for (const d of defs) { const p = new Vector3(...(d.pos as [number, number, number])); m.set(d.id, { ...d, pos: () => p } as any); }
    const use = kind === 'foot' && k % 8 === 0 ? defs[0].pos : null;
    parts.interact = { current: use ? { pos: () => new Vector3(...(use as [number, number, number])) } : null };
    const frames: any[] = [];
    world.camera.copy(view.pos);
    for (let f = 0; f < 8; f++) { m.update(); if (f === 0 || f === 7) frames.push(read(m)); }
    out.push({ w: W, h: H, rem, body, mode: g.mode, talking, cam: parts.flight.cam, receiver: parts.receiver.shown, nav, use, view: { pos: v3(view.pos), quat: q4(view.quat), fov: view.fov }, ship: { pos: v3(ship.pos), vel: v3(ship.vel), speed: ship.speed, alt: ship.alt, landed: ship.landed }, defs, frames });
  }
  return out;
}

function read(m: any) {
  const numbers = (t: string) => (t.match(/-?[\d.]+(?=px)/g) ?? []).map(Number);
  const nodes: any = {};
  for (const [k, n] of m.nodes) {
    if (n.op <= 0) continue;
    const st = n.el.style;
    nodes[k] = {
      at: numbers(st.transform), op: n.op, edge: n.edge, quiet: !!n.quiet, name: n.nm._t, dist: n.ds._t ?? '',
      turn: n.edge ? Number(/rotate\((.*)rad/.exec(n.ar.style.transform)![1]) : 0,
      up: parseFloat(st['--u']) || 0, r: parseFloat(st['--r']) || 0, target: n.el.classList.contains('target') || n.el.className.includes('target'),
    };
  }
  return { nodes, pro: m.pro._s ? numbers(m.pro.style.transform) : null };
}

function screen(W: number, H: number) {
  const rem = Math.min(44, Math.max(14, 6 + Math.min(0.0078 * W, 0.0139 * H)));
  Object.assign(globalThis, { innerWidth: W, innerHeight: H, getComputedStyle: () => ({ fontSize: rem + 'px' }), Node: document.createElement('i').constructor });
  return rem;
}

/** The ring of a prospector in front of, beside and behind the camera, together with two other markers near it. */
export function gauges(W: number, H: number, next: () => number) {
  const rem = screen(W, H);
  const between = (a: number, b: number) => a + (b - a) * next();
  return Array.from({ length: 24 }, (_, k) => {
    const world = new World();
    world.setRef('moon');
    const up = latLonToDir(between(-60, 60), between(-180, 180));
    const view = { pos: up.clone().multiplyScalar(BODY.moon.R + 1.7), quat: new Quaternion(), fov: k % 5 === 4 ? 42 : 62 };
    const dir = new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
    dir.addScaledVector(up, -dir.dot(up)).normalize();
    lookQuat(dir, up, view.quat);
    const parts: any = { flight: { cam: 'chase' }, receiver: { shown: false }, story: { nav: null } };
    const g: any = { world, ship: new ShipState(), view, mode: 'eva', events: new Events(), terrain: null, surfaceId: null, crew: null, get: (n: string) => parts[n], camera: { quaternion: view.quat, fov: view.fov } };
    const m = new Markers({ g, talking: false } as any);
    const distance = [0.2, 1, 3, 8, 30][k % 5];
    const at = view.pos.clone().addScaledVector(dir, k % 6 === 5 ? -distance : distance).add(new Vector3(between(-0.4, 0.4), between(-0.4, 0.4), between(-0.4, 0.4)).multiplyScalar(distance));
    const gauge = { p: next(), on: k % 2 === 0, n: k % 4, of: 3 + (k % 2), r: 0.2 };
    const near = at.clone().addScaledVector(dir, distance * 0.05);
    m.set('ring', { pos: () => at, label: 'Schürfer', kind: 'gauge', edge: true, gauge: () => gauge });
    m.set('poi', { pos: () => near, label: 'Felsblock', kind: 'poi' });
    m.set('ship', { pos: () => near, label: 'Kormoran', kind: 'ship' });
    world.camera.copy(view.pos);
    for (let f = 0; f < 8; f++) m.update();
    const n = (m as any).nodes.get('m:ring');
    return {
      w: W, h: H, rem, view: { pos: v3(view.pos), quat: q4(view.quat), fov: view.fov }, at: v3(at), near: v3(near), gauge, out: read(m).nodes,
      ring: { g: parseFloat(n.el.style['--g']), p: Number(n.el.style['--p']), open: n.el.classList.contains('open'), pips: n.pips.children.map((x: any) => x.classList.contains('on')) },
    };
  });
}

/** Instruments of the capsule. The plumb line is drawn on a canvas; its place on the scale is taken from the call. */
export function dives(next: () => number) {
  screen(1280, 720);
  const between = (a: number, b: number) => a + (b - a) * next();
  return Array.from({ length: 24 }, (_, k) => {
    const g: any = { mode: 'dive', view: { quat: new Quaternion() }, events: new Events() };
    const hud: any = new Hud({ g, hudEl: document.createElement('div') } as any);
    let lead = -1;
    hud.drawLead = (_c: unknown, v: number, deep: boolean, max: number) => {
      if (!deep) throw new Error('scale of heights');
      lead = Math.min(1, Math.max(0, v / max));
    };
    const quat = new Quaternion(between(-1, 1), between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
    // The first ones on the way down through the ice.
    const depth = k < 6 ? [2, 16, 100, 500, 2000, 2768][k] : between(2780, 2960), iceDepth = 2790, floorDepth = 2790 + between(60, 160);
    const vel = new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).multiplyScalar(k % 5 === 0 ? 0 : 4), lamp = k % 3 !== 1;
    hud.diveTick({ depth, quat, vel, lamp, iceDepth, floorDepth });
    const text = (e: any) => e._t ?? e.textContent;
    return {
      in: { depth, quat: q4(quat), speed: vel.length(), lamp, iceDepth, floorDepth },
      out: { depth: text(hud.dN), unit: text(hud.dU), pressure: text(hud.dp), water: text(hud.dt), heading: text(hud.dh), speed: text(hud.dv), lamp: text(hud.dl), lead },
    };
  });
}

/** Display of the ice sample with the ring to aim with and the ring around the piece in the beam. */
export function ice(W: number, H: number, next: () => number) {
  const rem = screen(W, H);
  const between = (a: number, b: number) => a + (b - a) * next();
  return Array.from({ length: 16 }, (_, k) => {
    const view = { pos: new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).multiplyScalar(3e5), quat: new Quaternion(), fov: k % 3 ? 62 : 75 };
    const dir = new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
    lookQuat(dir, new Vector3(0, 1, 0), view.quat);
    const g: any = { mode: k === 15 ? 'eva' : 'flight', view, world: { camera: view.pos }, events: new Events(), camera: { quaternion: view.quat, fov: view.fov } };
    const hudEl = document.createElement('div');
    const hud: any = new Hud({ g, hudEl } as any);
    const place = (d: number) => view.pos.clone().addScaledVector(dir, d).add(new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).multiplyScalar(d * 0.4));
    const label = k === 14 ? null : `Eisprobe ${k} %`;
    const sight = k % 7 === 6 ? null : { at: v3(place(k % 5 === 4 ? -80 : between(60, 450))), r: between(8, 60) };
    const held = k % 2 ? { at: v3(place([1.5, 20, 200, 440][k % 4])), r: k % 4 === 1 ? 8 : 4, crack: next() } : null;
    const sample = next(), note = k % 3 === 0 ? 'Treffer' : '', chase = k % 4 < 2;
    hud.ice({
      label, note, sample, ring: (out: Vector3) => (sight ? (out.fromArray(sight.at as number[]), sight.r) : 0),
      held: held && { pos: new Vector3(...(held.at as [number, number, number])), r: held.r, crack: held.crack },
    }, chase);
    const on = (e: any) => e.classList.contains('on');
    const ring = (e: any) => (on(e) ? { d: parseFloat(e.style['--d']), at: (e.style.transform.match(/-?[\d.]+(?=px)/g) ?? []).map(Number) } : null);
    return {
      w: W, h: H, rem, mode: g.mode, chase, view: { pos: v3(view.pos), quat: q4(view.quat), fov: view.fov }, in: { label, note, sample, sight, held },
      out: { on: on(hud.probe), note: on(hud.pbN), inside: hud.probe.classList.contains('in'), y: chase || !label ? null : parseFloat(hud.probe.style['--y']), p: label ? Number(hud.pbB.style['--p']) : null, sight: ring(hud.sight), hit: hud.sight.classList.contains('hit'), lock: ring(hud.lock), arc: on(hud.lock) ? Number(hud.arc.style.strokeDashoffset) : null },
    };
  });
}
