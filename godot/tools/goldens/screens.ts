// screens.json.gz: contents of the map, logbook, menus, credits and photo mode, taken from the classes of src/ui themselves
import { Quaternion, Vector3 } from 'three';
import { latLonToDir, lookQuat } from '../../../src/core/math';
import { Events } from '../../../src/core/events';
import { loadSettings } from '../../../src/core/settings';
import { Cruise } from '../../../src/game/cruise';
import { ShipState } from '../../../src/game/shipState';
import LINES from '../../../src/story/lines';
import LOG from '../../../src/story/log';
import { runCredits, sourcesPane, endScreen } from '../../../src/ui/credits';
import { ABOUT, dayLength, kindOf, landText } from '../../../src/ui/facts';
import * as F from '../../../src/ui/fmt';
import { openLogbook } from '../../../src/ui/logbook';
import { MapScreen } from '../../../src/ui/map';
import { Menus } from '../../../src/ui/menus';
import { PhotoMode } from '../../../src/ui/photo';
import { Shell } from '../../../src/ui/shell';
import { BODIES, BODY } from '../../../src/world/bodies';
import { World } from '../../../src/world/world';
import { q4, v3, type Context, type Instance } from './common';

export default async function (c: Context) {
  const de = await c.fresh({ dom: true });
  const en = await c.fresh({ dom: true, lang: 'en' });
  const each = async (f: (i: Instance) => any) => {
    const out: any = {};
    for (const [k, i] of [['de', de], ['en', en]] as const) out[k] = await i.run(() => f(i));
    return out;
  };
  const result = {
    texts: await each((i) => i.module.texts()),
    menus: await each((i) => i.module.menus()),
    log: await each((i) => i.module.log()),
    credits: await each((i) => i.module.credits(c)),
    info: await each((i) => i.module.info()),
    map: de.run(() => de.module.pictures(c.rng(11))),
    photo: de.run(() => de.module.photos(c.rng(12))),
  };
  de.free();
  en.free();
  c.log(`${result.map.length} pictures of the map, ${result.photo.length} runs of the camera`);
  c.write('screens.json.gz', result);
}

/** Every text of an element from top to bottom; a tag in front of those that matter for the look. */
function read(e: any, out: string[] = []): string[] {
  if (e == null) return out;
  if (typeof e === 'string') {
    if (e.trim()) out.push(e.trim());
    return out;
  }
  const own = e.innerHTML ? e.innerHTML.replace(/<[^>]*>/g, '') : e._t ?? e.textContent;
  if (own?.trim()) out.push(own.trim());
  for (const k of e.children) read(k, out);
  return out;
}

const drawn: any[] = [];
const paint: any = { font: '', textAlign: 'center', globalAlpha: 1 };
const context = new Proxy(paint, {
  get(t, k: string) {
    if (k in t) return t[k];
    if (k === 'measureText') return (s: string) => ({ width: s.length * parseFloat(/([\d.]+)px/.exec(t.font)![1]) * 0.5 });
    if (k === 'createRadialGradient') return () => ({ addColorStop() {} });
    if (k === 'fillText') return (s: string, x: number, y: number) => drawn.push(['text', s, x, y, t.textAlign, t.globalAlpha ?? 1]);
    if (k === 'drawImage') return (_i: any, x: number, y: number, w: number) => drawn.push(['image', x, y, w]);
    if (k === 'quadraticCurveTo') return (a: number, b: number, x: number, y: number) => drawn.push(['course', a, b, x, y]);
    if (k === 'arc') return (x: number, y: number, r: number) => drawn.push(['arc', x, y, r]);
    return () => {};
  },
  set(t, k: string, v) {
    t[k] = v;
    return true;
  },
});

function screen(W: number, H: number) {
  const rem = Math.min(44, Math.max(14, 6 + Math.min(0.0078 * W, 0.0139 * H)));
  const El = document.createElement('i').constructor as any;
  El.prototype.getContext = () => context;
  // An input takes its value from the attribute it is built with.
  El.prototype.setAttribute = function (k: string, v: any) {
    this.attrs.set(k, String(v));
    if (k === 'value') this.value = String(v);
  };
  Shell.prototype.place = () => {};
  Object.assign(globalThis, {
    innerWidth: W, innerHeight: H, devicePixelRatio: 1, getComputedStyle: () => ({ fontSize: rem + 'px' }), Node: El, HTMLInputElement: El,
    Image: class { complete = true; naturalWidth = 1; src = ''; },
  });
  return rem;
}

/** Just enough of the game for the screens. */
function game(o: { ref?: string; mode?: string; landed?: boolean; story?: any; jd?: number } = {}) {
  const world = new World();
  if (o.jd) world.jd = o.jd;
  world.update(0);
  if (o.ref && o.ref !== 'earth') world.setRef(o.ref);
  const ship = new ShipState();
  ship.pos.copy(latLonToDir(12, 34)).multiplyScalar(BODY[world.ref.id].R + 4e5);
  ship.landed = !!o.landed;
  const parts: any = { flight: { cam: 'cockpit' }, story: o.story ?? {} };
  const g: any = {
    world, ship, mode: o.mode ?? 'flight', events: new Events(), crew: null, settings: loadSettings(), terrain: null, surfaceId: null, systems: [],
    view: { pos: ship.pos.clone(), quat: new Quaternion(), fov: 62, near: 0.05 }, pipeline: { exposureBias: 1, fade: 1 }, input: { lock() {} }, assets: { manager: {} },
    get: (n: string) => parts[n], setMode(m: string) { g.mode = m; }, setRef(id: string) { world.setRef(id); }, parts,
  };
  parts.cruise = new Cruise(g);
  return g;
}
function interfaceOf(g: any) {
  const ui: any = { g, stack: [], root: document.createElement('div'), menuOpen: false, push(x: any) { ui.stack.push(x); }, pop() {}, popAll() {}, move() {}, applySettings() {}, openMap() {}, openLog() {}, openPhoto() {} };
  return ui;
}

export function texts() {
  const jds = [2480824.5, 2480825.26, 2480829.9, 2481021.2];
  return {
    sig: [0, 0.5, 1.234, 12.34, 99.99, 123.4, -5].map((v) => [v, F.sig(v)]),
    distS: [3.3, 1250, 4.5e12].map((v) => [v, F.distS(v)]),
    speedS: [2.25, 12640].map((v) => [v, F.speedS(v)]),
    press: [0, 3.14, 610, 9999, 101325, 9.2e6, 1.234e6, 1e7, 9.999e5].map((v) => [v, F.press(v)]),
    span: [0.4, 1, 59.6, 89.9, 90, 300, 5399, 5400, 7200, 7260, 86000, 200000].map((v) => [v, F.span(v)]),
    days: [0.35, 1 / 24, 0.9, 1.49, 1.5, 2.4, 400.2].map((v) => [v, F.days(v)]),
    rot: [0.41, 0.9973, 2.99, 3, 27.32, 99.96, 243.02].map((v) => [v, F.rot(v)]),
    latlon: [[1.23, 4.56], [-1.25, -170.04], [0, 0]].map(([a, b]) => [a, b, F.latlon(a, b)]),
    clock: jds.map((v) => [v, F.clock(v)]),
    bodies: BODIES.map((b) => [b.id, ABOUT[b.id] ?? '', kindOf(b), landText(b), dayLength(b)]),
  };
}

const SAVE = { title: 'Mond', date: '2030-02-03T04:05:06.000Z', done: false };

export function menus() {
  screen(1280, 720);
  const open = (g: any, f: (m: any) => void) => {
    const ui = interfaceOf(g);
    const m: any = new Menus(ui);
    m.boarding.start = () => {};
    f(m);
    return ui.stack.at(-1);
  };
  const items = (sh: any) => sh.items.map((i: any) => ({ id: i.id, label: i.label, hint: i.hint ?? null, disabled: !!i.disabled }));
  const confirm = (save: any, id: string) => {
    const sh = open(game({ story: { hasSave: () => save } }), (m) => m.buildMain());
    sh.items.find((i: any) => i.id === id).go();
    return read(sh.pane);
  };
  const saves: Record<string, any> = { none: null, running: SAVE, done: { ...SAVE, done: true } };
  const main: any = {};
  for (const k in saves) main[k] = items(open(game({ story: { hasSave: () => saves[k] } }), (m) => m.buildMain()));
  const pauses = [
    { mode: 'flight' }, { mode: 'cruise' }, { mode: 'dive', ref: 'europa' }, { mode: 'eva', ref: 'moon', landed: true }, { mode: 'flight', ref: 'enceladus', landed: true }, { mode: 'flight', ref: 'venus' }, { mode: 'flight', ref: 'sun' },
  ].map((o) => {
    const sh = open(game(o), (m) => m.pause());
    return { ...o, head: read(sh.el.children.find((x: any) => x.attrs?.get('class') === 'head')), items: items(sh) };
  });
  const quit = open(game(), (m) => m.pause());
  quit.items.at(-1).go();
  const any = new Menus(interfaceOf(game())) as any;
  return {
    main, pauses, quit: read(quit.pane), settings: read(any.settingsPane(false)), controls: read(any.controlsPane()),
    confirm: { newRunning: confirm(SAVE, 'new'), newDone: confirm({ ...SAVE, done: true }, 'new'), freeNone: confirm(null, 'free'), freeRunning: confirm(SAVE, 'free') },
  };
}

export function log() {
  screen(1280, 720);
  const entries = LOG as any[];
  const show = (has: (e: any, i: number) => boolean, heard: string[], done: boolean) => {
    const got = new Set(entries.filter(has).map((e) => e.id));
    const g = game({ story: { done, radio: { heard: new Set(heard) } } });
    g.parts.log = { entries, has: (id: string) => got.has(id) };
    const ui = interfaceOf(g);
    openLogbook(ui, undefined);
    const sh = ui.stack.at(-1);
    const tabs = sh.el.children.find((x: any) => x.attrs?.get('class') === 'logtabs').children;
    return {
      got: [...got], heard, done,
      tabs: tabs.map((b: any) => {
        b.click();
        const list = sh.items.map((i: any) => [i.id, i.label, i.small ?? null]);
        const pages = sh.items.map((_: any, i: number) => {
          sh.cur = -1;
          sh.select(i);
          return read(sh.pane);
        });
        return { tab: b.dataset.tab ?? b.attrs.get('data-tab'), title: read(b)[0], list, pages, none: sh.rail.children.filter((x: any) => x.attrs?.get('class') === 'none').flatMap((x: any) => read(x)) };
      }),
    };
  };
  const heard = (LINES as any[]).filter((l) => !l.crew && !l.id.startsWith('m2_')).map((l) => l.id);
  return [show(() => false, [], false), show(() => false, [], true), show((_e, i) => i % 3 === 0, heard.slice(0, 1), false), show(() => true, heard, true)];
}

export async function credits(c: Context) {
  screen(1280, 720);
  const pane = sourcesPane();
  for (let i = 0; i < 60; i++) await c.macro();
  const ui = interfaceOf(game());
  void runCredits(ui);
  const roll = read(ui.stack.at(-1).el);
  const end = (story: any, s: any, log: any) => {
    const g = game({ story });
    if (log) g.parts.log = log;
    const u = interfaceOf(g);
    void endScreen(u, s);
    const sh = u.stack.at(-1);
    return { head: read(sh.el.children.find((x: any) => x.attrs?.get('class') === 'head')), items: sh.items.map((i: any) => [i.id, i.label]), pane: read(sh.pane) };
  };
  const book = (n: number) => ({ list: () => Array(n), entries: Array(63) });
  return { sources: read(pane), roll, ends: [end({ playTime: 12345 }, { answered: true }, book(40)), end({ playTime: 0 }, { answered: false }, book(63)), end({}, {}, book(1))] };
}

const STORY = (o: any) => ({ nav: o.nav ?? null, done: !!o.done, canTravel: () => o.no ? { ok: false, reason: o.no } : { ok: true }, canLaunch: () => ({ ok: !o.ground }) });

/** The panel beside the map for every body, from three places. */
export function info() {
  screen(1280, 720);
  const out: any[] = [];
  const cases: any[] = [
    { ref: 'earth', mode: 'flight' },
    { ref: 'moon', mode: 'eva', landed: true, ground: true, nav: { body: 'venus' }, done: true, posts: ['moon', 'mars'] },
    { ref: 'saturn', mode: 'cruise', posts: ['moon'] },
    { ref: 'europa', mode: 'flight', landed: true, ground: true, no: 'So nicht.' },
  ];
  for (const k of cases) {
    const g = game({ ref: k.ref, mode: k.mode, landed: k.landed, story: STORY(k) });
    if (k.posts) g.parts.posts = { count: k.posts.length, total: 11, has: (id: string) => k.posts.includes(id) };
    const ui = interfaceOf(g);
    const m: any = new MapScreen(ui);
    const top = m.el.children.find((x: any) => x.attrs?.get('class') === 'top');
    const row: any = { ...k, top: read(top), legend: read(m.leg), level: m.lv.id, selected: m.sel, place: m.place, bodies: {} };
    for (const b of BODIES) {
      m.pick(b.id);
      const all = read(m.info);
      const choices: any[] = [];
      const dest = m.info.children[0].children.find((x: any) => x.attrs?.get('class') === 'dest');
      for (const x of dest.children) {
        x.click();
        choices.push([x.attrs.get('data-place'), !!m.info.children[1].children[0].disabled, read(m.info.children[1].children[1]).join(' ')]);
      }
      row.bodies[b.id] = { all, choices };
    }
    out.push(row);
  }
  return out;
}

/** What the map draws: bodies, labels, ship and course, after some steps of its camera. */
export function pictures(next: () => number) {
  const out: any[] = [];
  const refs = ['earth', 'moon', 'saturn', 'titan', 'jupiter', 'triton', 'sun', 'mars'];
  for (let k = 0; k < 24; k++) {
    const [w, h] = [[1280, 720], [1920, 1080], [2560, 1080]][k % 3];
    const rem = screen(w, h);
    const ref = refs[k % refs.length];
    const nav = k % 5 === 2 ? { body: 'titan', place: 'ligeia' } : k % 5 === 4 ? { body: 'ariel' } : null;
    const jd = 2480824.5 + Math.floor(next() * 900);
    const g = game({ ref, jd, story: STORY({ nav }) });
    g.parts.posts = { count: 2, total: 11, has: (id: string) => id === 'moon' || id === 'mars' };
    const m: any = new MapScreen(interfaceOf(g));
    Object.defineProperty(m.info, 'offsetWidth', { value: 23 * rem });
    const steps: any[] = [];
    const shoot = (what: string, id: string | null, dt: number, n: number) => {
      for (let i = 0; i < n; i++) {
        drawn.length = 0;
        m.tick(dt);
      }
      steps.push({ what, id, dt, n, level: m.lv.id, selected: m.sel, yaw: m.yaw, tilt: m.tilt, zoom: m.zoom, hits: m.hits.map((q: any) => [q.id, q.x, q.y, q.r]), drawn: drawn.filter((d) => d[0] === 'text' || d[0] === 'course' || d[0] === 'image') });
    };
    shoot('open', null, 1 / 60, 1);
    const pick = BODIES[Math.floor(next() * BODIES.length)].id;
    m.pick(pick);
    shoot('pick', pick, 1 / 60, 3);
    m.enter(pick);
    shoot('enter', pick, 1 / 60, 10);
    m.yawT += 0.8;
    m.tiltT = 1.1;
    m.zoomT = 1.7;
    shoot('turn', null, 1 / 30, 40);
    const code = ['ArrowRight', 'ArrowLeft', 'ArrowDown', 'ArrowUp'][k % 4];
    m.key({ code });
    shoot('key', code, 1 / 60, 1);
    m.back();
    shoot('back', null, 1 / 60, 50);
    out.push({ w, h, rem, info: 23 * rem, ref, jd, nav, steps });
  }
  return out;
}

/** The free camera around ship, person and capsule. */
export function photos(next: () => number) {
  const between = (a: number, b: number) => a + (b - a) * next();
  const out: any[] = [];
  screen(1280, 720);
  for (let k = 0; k < 12; k++) {
    const mode = ['flight', 'eva', 'dive', 'flight'][k % 4];
    const g = game({ ref: mode === 'dive' ? 'europa' : 'moon', mode });
    const cam = k % 8 < 4 ? 'cockpit' : 'chase';
    const view = k % 8 < 4 ? 'first' : 'third';
    g.parts.flight.cam = cam;
    const up = g.ship.pos.clone().normalize();
    const eva = { pos: g.ship.pos.clone().add(new Vector3(20, 4, 9)), view };
    if (mode === 'eva') g.parts.eva = eva;
    const away = new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).normalize();
    if (mode === 'dive') g.view.pos.set(between(-90, 90), -40, between(-90, 90));
    else if (mode === 'eva') g.view.pos.copy(eva.pos).addScaledVector(up, 1.7).addScaledVector(away, view === 'third' ? 5 : 0.02);
    else g.view.pos.copy(g.ship.pos).addScaledVector(away, cam === 'chase' ? 38 : 0.8);
    lookQuat(new Vector3(between(-1, 1), between(-1, 1), between(-1, 1)).normalize(), up, g.view.quat);
    g.view.fov = between(40, 75);
    const start = { pos: v3(g.view.pos), quat: q4(g.view.quat), fov: g.view.fov, ship: v3(g.ship.pos), eva: v3(eva.pos) };
    const p: any = new PhotoMode(interfaceOf(g), () => {});
    const frames: any[] = [];
    const keys = [['KeyW', 'KeyD'], ['KeyE', 'ArrowLeft'], ['KeyS', 'KeyA', 'ArrowUp'], ['KeyQ', 'ArrowRight', 'ArrowDown']][k % 4];
    const focal = Math.round(between(14, 200));
    const ev = Math.round(between(-30, 30)) / 10;
    const tilt = Math.round(between(-45, 45));
    const wheel = between(-900, 900);
    const mouse = [between(-300, 300), between(-300, 300)];
    const shoot = (what: string, n: number) => {
      for (let i = 0; i < n; i++) p.tick(1 / 60);
      frames.push({ what, n, pos: v3(g.view.pos), quat: q4(g.view.quat), fov: g.view.fov, near: g.view.near, bias: g.pipeline.exposureBias });
    };
    shoot('open', 1);
    for (const c of keys) p.key({ code: c });
    shoot('keys', 20);
    p.keys.clear();
    const fire = (type: string, e: any) => { for (const f of p.el.on.get(type) ?? []) f(e); };
    p.el.setPointerCapture = () => {};
    fire('pointerdown', { target: p.el, pointerId: 1 });
    fire('pointermove', { movementX: mouse[0], movementY: mouse[1] });
    fire('pointerup', {});
    fire('wheel', { deltaY: wheel });
    shoot('mouse', 15);
    p.fov = (2 * Math.atan(12 / focal)) / (Math.PI / 180);
    p.ev = ev;
    p.roll = (tilt * Math.PI) / 180;
    shoot('sliders', 5);
    p.closed();
    out.push({ mode, cam, view, start, keys, focal, ev, tilt, wheel, mouse, first: Math.round(12 / Math.tan((start.fov * Math.PI) / 360)), during: null, texts: read(p.el), frames, after: { bias: g.pipeline.exposureBias, cam: g.parts.flight.cam, view: g.parts.eva?.view ?? null } });
  }
  return out;
}
