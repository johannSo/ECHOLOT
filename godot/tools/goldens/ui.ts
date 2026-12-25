// ui.json.gz: texts, numbers and marker positions of the HUD, taken from the classes of src/ui themselves
import fs from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import path from 'node:path';
import { Quaternion, Vector3 } from 'three';
import { lookQuat, latLonToDir } from '../../../src/core/math';
import { Events } from '../../../src/core/events';
import { LANG } from '../../../src/core/i18n';
import * as F from '../../../src/ui/fmt';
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
  };
  de.free();
  en.free();
  c.log(`${result.de.pages.length} texts, ${result.stack.length} stacks, ${result.markers.length} marker scenes`);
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
