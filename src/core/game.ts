import { Color, PerspectiveCamera, Quaternion, Scene, SpotLight, Vector3, WebGLRenderer, DataArrayTexture, Texture } from 'three';
import { tier } from '../render/quality';
import { Input } from './input'; import { Events } from './events'; import { loadSettings, Settings } from './settings';
import { World } from '../world/world'; import { BODY, BodyDef } from '../world/bodies'; import { PLACES } from '../world/places'; import { LOOKS } from '../world/looks';
import { Pipeline } from '../render/pipeline'; import { Atmosphere } from '../render/atmosphere'; import { SunShadows, type ShadowView } from '../render/csm'; import { Sky } from '../render/sky'; import { Assets, OFFLINE } from '../render/assets'; import { BodiesView } from '../render/bodies'; import { loadExtras, Terrain } from '../render/terrain'; import { EnvProbe } from '../render/env'; import { U } from '../render/shared';
import { clamp, saturate, smoothstep } from './math';
import { ShipState } from '../game/shipState'; import { L } from './i18n'; import type { Crew } from '../crew/types';

export type Mode = 'boot' | 'menu' | 'flight' | 'cruise' | 'eva' | 'dive' | 'cinematic';
export interface GameSystem { name: string; init?(): Promise<void> | void; /** Simulation; setzt ggf. game.view */ update?(dt: number): void; /** nach Festlegung der Kamera: Objekte mit world.place() setzen */ late?(dt: number): void; onRef?(from: string, to: string): void }

export class Game {
  readonly renderer: WebGLRenderer; readonly scene = new Scene(); readonly camera = new PerspectiveCamera(62, 1, 0.05, 1e13); readonly world = new World(); readonly input: Input; readonly events = new Events(); readonly settings: Settings = loadSettings(); readonly assets: Assets; readonly pipeline: Pipeline; readonly sky = new Sky(); readonly bodies: BodiesView; readonly shadows: SunShadows; readonly env: EnvProbe; readonly ship = new ShipState();
  /** nur simulieren, nicht zeichnen (Tests: Gelände schnell nachladen) */ headless = false; mode: Mode = 'boot'; paused = false; timeScale = 1; frameNo = 0; time = 0;
  /** Kamera (wahre Position in Ref-Achsen). Von genau einem System pro Frame geschrieben. */
  readonly view = { pos: new Vector3(0, 0, 2e7), quat: new Quaternion(), fov: 62, near: 0.05, /** Fokus für Schatten (wahr) */ focus: new Vector3(), focusOn: false };
  terrain: Terrain | null = null; atmos: Atmosphere | null = null; surfaceId: string | null = null; private loadingId: string | null = null; surfaceReady = false;
  /** Zwei feste Scheinwerfer (Zahl bleibt konstant, sonst Shader-Neukompilierung) */ readonly lamps: SpotLight[] = [];
  /** gemeinsames Spiel (docs/CREW.md); allein immer null */ crew: Crew | null = null;
  readonly systems: GameSystem[] = []; private atmosCache = new Map<string, Atmosphere>(); private last = 0; fps = 60; frameMs = 16; cpuMs = 0; private resScale = 1; private slow = 0; private fast = 0;
  constructor(readonly canvas: HTMLCanvasElement) {
    this.renderer = new WebGLRenderer({ canvas, antialias: false, alpha: false, reversedDepthBuffer: true, powerPreference: 'high-performance', stencil: false }); if (!this.renderer.capabilities.reversedDepthBuffer) throw new Error(L('Dieser Browser unterstützt EXT_clip_control nicht. Bitte Chrome aktualisieren.', 'This browser does not support EXT_clip_control. Please update Chrome.'));
    this.assets = new Assets(this.renderer); this.input = new Input(canvas); this.pipeline = new Pipeline(this.renderer, this.settings); this.shadows = new SunShadows(this.scene, this.renderer, tier(this.settings).shadow);  this.bodies = new BodiesView(this.assets); this.env = new EnvProbe(this.renderer);
    this.scene.add(this.sky.group, this.bodies.group); for (let i = 0; i < 2; i++) { const s = new SpotLight(0xffffff, 0, 0, 0.5, 0.6, 2); this.lamps.push(s); this.scene.add(s, s.target); }
    addEventListener('resize', () => this.resize()); this.resize();
  }
  private applyTier() { const Q = tier(this.settings), T = this.terrain, S = this.shadows; S.midEvery = Q.mid; S.farEvery = Q.far; S.reach = Q.reach; S.thin = Q.micro ? 2 : 1; if (T) { T.lod = Q.lod; T.tol = Q.tol; T.castTol = Q.castTol; } }
  resize() { this.applyTier(); if (!this.settings.dynamicRes) { this.resScale = 1; this.slow = this.fast = 0; const A = this.dyn; A.from = A.steps = A.lock = A.wait = 0; A.cap = 1; A.pause = A.hold = 60; } const w = this.canvas.clientWidth || innerWidth, h = this.canvas.clientHeight || innerHeight; this.pipeline.resize(w, h, clamp(this.settings.resolution * tier(this.settings).scale * this.resScale, 0.36, 1)); this.camera.aspect = w / h; }
  add<T extends GameSystem>(s: T): T { this.systems.push(s); return s; }
  get<T = any>(name: string): T { return this.systems.find((s) => s.name === name) as any; }
  async init(on?: (i: number, n: number, name: string) => void) { on?.(0, 1, 'sky'); await this.sky.load(this.assets.base); let i = 0; for (const s of this.systems) { on?.(++i, this.systems.length, s.name); await s.init?.(); } }
  setMode(m: Mode) { if (m === this.mode) return; const from = this.mode; this.mode = m; this.events.emit('mode', { from, to: m }); }
  /** Bezugskörper wechseln; rechnet Schiff, Sicht und alle Systeme um */
  setRef(id: string) { const from = this.world.ref.id; if (from === id) return; const s = this.ship; this.world.convert(s.pos, s.quat, [s.vel], id); this.world.convert(this.view.pos, this.view.quat, [], id); this.world.convert(this.view.focus, null, [], id); for (const q of this.systems) q.onRef?.(from, id); this.world.setRef(id); this.events.emit('ref', { from, to: id }); }
  /** Gelände eines Körpers laden (Höhen, Karte, Detailtexturen). Altes wird freigegeben. */
  async loadSurface(id: string): Promise<void> {
    if (this.surfaceId === id || this.loadingId === id) return; const b = BODY[id]; if (b.kind !== 'rocky' || !b.landable) return; const F = this.retry; if (F.id !== id) { F.id = id; F.n = F.at = 0; } if (performance.now() < F.at) return; this.loadingId = id;
    try {
      const look = LOOKS[b.style ?? 'ice'] ?? LOOKS.ice; const [h, tex, det, ext] = await Promise.all([this.assets.bodyHeights(id), this.bodies.loadTex(id, true), this.detail([look.base, look.second, look.rock]), loadExtras(this.assets, id, look)]); if (this.loadingId !== id) return; if (!tex) throw new Error('Karte fehlt');
      this.dropSurface(); if (this.detPair && this.detPair[0] !== det[0]) for (const t of this.detPair) t?.dispose(); this.detPair = det; this.colorMap = tex; F.n = F.at = 0; const pads = PLACES.filter((p) => p.body === id).flatMap((p) => p.pads);
      this.terrain = new Terrain({ id, style: b.style ?? 'ice', R: b.R, global: h.global, sites: h.sites, pads, seaLevel: h.seaLevel }, tex, look, det[0], det[1], Math.min(3, Math.max(2, (navigator.hardwareConcurrency || 4) - 2)), ext); if (!tier(this.settings).micro) delete this.terrain.mat.defines!.MICRO; this.applyTier(); this.scene.add(this.terrain.mesh); this.surfaceId = id; this.surfaceReady = false; this.readyWait = 0; this.events.emit('surface', id);
    } catch (e) { console.error('Oberfläche', id, e); if (F.id === id) { F.at = performance.now() + Math.min(30000, 3000 * 2 ** F.n++); if (F.n === 2) this.get('ui')?.notify?.(OFFLINE, 'warn'); } } finally { if (this.loadingId === id) this.loadingId = null; }
  }
  /** Fehlversuche beim Laden der Oberfläche: nächster Versuch nach 3 bis 30 s (Echtzeit) */ private retry = { id: '', n: 0, at: 0 };
  /** Detailtexturen und große Farbkarte des geladenen Geländes, werden beim Wechsel freigegeben */ private detPair: [DataArrayTexture | null, DataArrayTexture | null] | null = null; private colorMap: Texture | null = null;
  private readyWait = 0; private fp = [new Vector3(), new Vector3()];
  /** Boden unter dem Schiff und dort, wo es in ein paar Sekunden ist, bevorzugt laden */
  private focusGround() { const T = this.terrain!, s = this.ship, F = T.focus, [a, b] = this.fp; F.length = 0; if (this.mode !== 'flight' && this.mode !== 'eva') return; const h = s.pos.length() - T.R; if (h > 60000) return; if (s.pos.distanceToSquared(this.view.pos) > 400) F.push(a.copy(s.pos)); const v = s.vel.length(); if (!s.landed && v > 3) F.push(b.copy(s.pos).addScaledVector(s.vel, Math.min(6, 0.8 * h / v + 1.5))); }
  private dropSurface() { if (!this.terrain) return; this.scene.remove(this.terrain.mesh); this.terrain.dispose(); this.terrain = null; this.surfaceId = null; this.bodies.terrainFor = null; this.colorMap?.dispose(); this.colorMap = null; /* bleibt im Hauptspeicher, three lädt sie bei Bedarf neu hoch */ }
  private detCache = new Map<string, Promise<[DataArrayTexture, DataArrayTexture]>>();
  private async detail(names: string[]): Promise<[DataArrayTexture | null, DataArrayTexture | null]> { try { const m = await this.assets.json('surface/manifest.json'), S = m.sets ?? m, k = names.join(), P = (n: string, f: string) => { const e = S[n], v = e?.[f] ?? (e && `${n}_${f}.webp`); if (!v) throw new Error('Oberflächensatz fehlt: ' + n); return v.includes('/') ? v : 'surface/' + v; }; let p = this.detCache.get(k); if (!p) { const sz = this.settings.quality === 'niedrig' ? 512 : 1024; p = Promise.all([this.assets.array(names.map((n) => P(n, 'albedo')), sz, true, names.map((n) => P(n, 'orm')), 2), this.assets.array(names.map((n) => P(n, 'normal')), sz, false)]).then((a) => a as any); this.detCache.clear(); this.detCache.set(k, p!); const q = p!; q.catch(() => { if (this.detCache.get(k) === q) this.detCache.delete(k); }); } return await p!; } catch (e) { console.warn('Detailtexturen:', e); return [null, null]; } }
  /** Abstand zur Oberfläche (Gelände oder Ellipsoid) */
  altitude(p: Vector3): number { if (this.terrain && this.surfaceId === this.world.ref.id) { const a = p.length() - this.world.ref.R; return a > 60000 ? a : this.terrain.altitude(p); } return p.length() - this.ellR(p); }
  ellR(p: Vector3, b: BodyDef = this.world.ref) { if (!b.flat) return b.R; const s = p.y / p.length(), q = 1 - b.flat; return b.R / Math.sqrt(1 + s * s * (1 / (q * q) - 1)); }

  // ---------- Licht ----------
  private lighting() {
    const w = this.world, c = w.camera, b = w.ref, raw = U.uSunRaw.value, sc = U.uSunColor.value, r = c.length(), up = _u.copy(c).divideScalar(Math.max(r, 1)); const toSun = _s.copy(w.bodyPos('sun')).sub(c); const sd = toSun.length(); toSun.divideScalar(sd); U.uSunDir.value.copy(toSun); const E = w.sunE(c); raw.setRGB(E, E * 0.985, E * 0.955); if (b.id === 'titan') { /* unter dem Dunst ist das Licht orange (Huygens), aus dem All stimmt die Farbe schon */ const k = 0.28 * (1 - smoothstep(1.2e5, 4e5, r - b.R)); raw.g *= 1 - k; raw.b *= 1 - k; } U.uUp.value.copy(up); U.uPlanet.value.set(-c.x, -c.y, -c.z, b.R);
    // Verdeckung durch andere Körper (Finsternis)
    let ecl = 1; for (const id of [b.parent, b.id === 'earth' ? 'moon' : null]) { if (!id || id === 'sun') continue; const o = _v.copy(w.bodyPos(id)).sub(c), t = o.dot(toSun); if (t <= 0) continue; const q = _w.copy(o).addScaledVector(toSun, -t).length(), R = BODY[id].R, pen = t * 0.00465 * (1.496e11 / sd); ecl *= smoothstep(R - pen, R + pen, q); }
    raw.multiplyScalar(Math.max(ecl, 1e-4)); const alt = Math.max(0, r - this.ellR(c)), mu = up.dot(toSun), sky = U.uAmbSky.value, gr = U.uAmbGround.value;
    const cosH = Math.sqrt(Math.max(0, 1 - (b.R / Math.max(r, b.R)) ** 2)); const at = this.atmos;
    if (at && b.id === at.body.id) { at.sunTransmittance(alt, mu, sc); sc.multiply(raw); at.skyIrradiance(alt, mu, sky); sky.multiply(raw); } else { const vis = smoothstep(-cosH - 0.004, -cosH + 0.004, mu); sc.copy(raw).multiplyScalar(vis); sky.setRGB(0, 0, 0); }
    // Licht vom Elternkörper (Erdschein, Jupiterschein) und Untergrund
    const sky0 = sky.g; U.uShine.value.w = 0; if (b.parent && b.parent !== 'sun') { const P = BODY[b.parent], o = _v.copy(w.bodyPos(P.id)).sub(c), d = o.length(); o.divideScalar(d); const ph = 0.5 - 0.5 * o.dot(toSun), e = P.geoAlbedo * (P.R / d) ** 2 * ph * w.sunE() * saturate(up.dot(o) * 1.5 + 0.35), m = Math.max(...P.albedo); sky.r += (e * P.albedo[0]) / m; sky.g += (e * P.albedo[1]) / m; sky.b += (e * P.albedo[2]) / m; U.uShine.value.set(o.x, o.y, o.z, sky.g > 0 ? 1 - sky0 / sky.g : 0); }
    const k = (b.R / Math.max(r, b.R)) ** 2, lit = Math.max(0, mu + 0.08) / 1.08, A = b.kind === 'star' ? [0, 0, 0] : b.albedo; gr.setRGB(A[0] * (raw.r * lit + sky.r) * k, A[1] * (raw.g * lit + sky.g) * k, A[2] * (raw.b * lit + sky.b) * k); const f = E * 0.00025; sky.r += f; sky.g += f; sky.b += f * 1.1; gr.r += f * 0.5; gr.g += f * 0.5; gr.b += f * 0.5;
    this.pipeline.refLum = Math.max(1e-6, E * 0.3); this.env.planetDir.copy(up).negate(); this.env.planetCos = cosH; 
    // Sonnenscheibe sichtbar? (für Blendstern)
    let v = r > 1 ? smoothstep(-cosH - 0.002, -cosH + 0.003, mu) * ecl : 1; if (at) v *= Math.min(1, (sc.r + sc.g + sc.b) / Math.max(1e-9, raw.r + raw.g + raw.b)); this.pipeline.sunVisible = v * this.sunOcclusion;
    this.lamps.forEach((l, i) => { U.uLampPos.value[i].copy(l.position); U.uLampDir.value[i].copy(l.target.position).sub(l.position).normalize(); U.uLampCol.value[i].copy(l.color).multiplyScalar(l.intensity); U.uLampCos.value[i].set(Math.cos(l.angle * (1 - l.penumbra)), Math.cos(l.angle)); });
  }
  /** 0 wenn die Sonne vom Cockpit/Gelände verdeckt ist (setzt das jeweilige System) */ sunOcclusion = 1;

  start() { this.last = performance.now(); const f = (t: number) => { requestAnimationFrame(f); this.tick(t); }; requestAnimationFrame(f); }
  /** fester Schritt für Tests: window.__echolot.step(dt) */
  tick(t: number, forced?: number) {
    const raw = forced ?? Math.min(0.1, Math.max(0.0005, (t - this.last) / 1000)); this.last = t; if (!forced) { this.fps += (1 / raw - this.fps) * 0.05; this.frameMs = raw * 1000; this.adapt(raw); } const t0 = performance.now(); this.step(raw); this.cpuMs += (performance.now() - t0 - this.cpuMs) * 0.1;
  }
  private step(real: number) {
    this.frameNo++; const dt = this.paused ? 0 : real * this.timeScale; this.time += dt; this.input.beginFrame(real);
    // Simulation in kurzen Teilschritten, damit niedrige Bildraten die Physik nicht verändern
    if (this.mode !== 'cruise') this.world.update(dt); for (const s of this.systems) s.update?.(dt);
    const v = this.view, w = this.world; w.camera.copy(v.pos); if (w.ref.id === 'sun') w.sunDir.copy(v.pos).negate().normalize();
    this.camera.position.set(0, 0, 0); this.camera.quaternion.copy(v.quat); this.camera.fov = v.fov; this.camera.near = v.near; this.camera.updateProjectionMatrix(); this.camera.updateMatrixWorld();
    this.lighting(); this.castShadows(); for (const s of this.systems) s.late?.(dt); this.surfaceLogic();
    const fovPx = this.pipeline.h / Math.tan((v.fov * Math.PI) / 360); this.sky.pixelScale = this.pipeline.h / 900; this.sky.gain = Math.max(1, this.pipeline.sceneGain) ** (w.ref.id === 'enceladus' ? -1.4 : -1); /* der Bodenton soll den Himmel nicht mit aufhellen */ this.sky.update(w, this.pipeline.refLum, fovPx); this.bodies.terrainFor = this.surfaceReady ? this.surfaceId : null; this.bodies.update(w, fovPx, dt);
    this.shadows.light(this.terrain && this.surfaceId === w.ref.id ? this.terrain.sunLit(v.focusOn ? v.focus : v.pos) : 1); if (!this.headless) this.env.update(this.scene, real, this.pipeline.resetExposure);
    if (!this.paused) this.pipeline.autoBias = this.pipeline.exposureBias; if (!this.headless) this.pipeline.render(this.scene, this.camera, w, this.atmos, real); this.input.endFrame();
  }
  /** Schattenkaskaden dieses Bilds festlegen: keine, wo keine Sonne scheint, keine ferne ohne Gelände in Reichweite */
  private castShadows() {
    const v = this.view, w = this.world, s = this.sv, raw = U.uSunRaw.value, sc = U.uSunColor.value; if (v.focusOn) { w.rel(v.focus, s.focus); s.forward.set(0, 0, 0); } else { s.focus.set(0, 0, 0); this.camera.getWorldDirection(s.forward); }
    s.camera.copy(v.pos); s.ref = w.ref.id; s.layers = this.camera.layers.mask; s.dark = this.mode === 'dive' || Math.max(sc.r, sc.g, sc.b) <= 2e-4 * Math.max(raw.r, raw.g, raw.b); s.high = !this.terrain || this.surfaceId !== w.ref.id || this.altitude(v.pos) > 2200; this.shadows.update(s);
  }
  private readonly sv: ShadowView = { focus: new Vector3(), forward: new Vector3(), camera: new Vector3(), ref: '', layers: 1, dark: false, high: false };
  private surfaceLogic() {
    if (this.mode === 'dive') { this.atmos = null; return; } // unter Europas Eis: Gelände bleibt geladen, ruht aber (game/dive.ts)
    const w = this.world, b = w.ref; const near = w.camera.length() / b.R; if (b.landable && (near < 9 || (this.mode === 'cruise' && this.get('cruise')?.target?.body === b.id))) void this.loadSurface(b.id); /* im Reiseflug schon ab halber Strecke laden */ else if (this.surfaceId && this.surfaceId !== b.id) this.dropSurface();
    if (this.terrain) { const on = this.surfaceId === b.id && near < 9; this.terrain.mesh.visible = on; if (on) { this.terrain.viewH = this.pipeline.h; this.focusGround(); this.terrain.update(w, this.camera, this.renderer, this.shadows.cascades); this.readyWait++; if (!this.surfaceReady && ((this.terrain.nearReady && this.terrain.pending < 40) || (this.readyWait > 600 && this.terrain.drawn > 0))) { this.surfaceReady = true; this.events.emit('surfaceReady', b.id); } if (!this.surfaceReady) this.terrain.mesh.visible = false; } }
    // Atmosphäre des nächstgelegenen Körpers mit Lufthülle
    let best: BodyDef | null = null, bd = 60; for (const id in BODY) { const q = BODY[id]; if (!q.atmo) continue; const d = _v.copy(w.bodyPos(id)).sub(w.camera).length() / q.R; if (d < bd) { bd = d; best = q; } }
    if (best?.id !== this.atmos?.body.id) { if (!best) this.atmos = null; else { let a = this.atmosCache.get(best.id); if (!a) { a = new Atmosphere(best); a.build(this.renderer); this.atmosCache.set(best.id, a); } this.atmos = a; } }
  }
  /** Dynamische Auflösung. Ein Schritt nach unten muss sich lohnen: Sind die Bilder nach zwei Schritten nicht mindestens 8 % kürzer, bremst etwas anderes (Prozessor, Energiesparmodus mit festen 30 Bildern/s). Dann kommt die alte Auflösung zurück und es ist Ruhe: 60 s, bei jedem weiteren Fehlversuch doppelt so lang, oder bis die Bilder deutlich länger werden. Eine zu teure Stufe wird erst nach einer Minute, dann immer seltener wieder versucht, damit das Bild nicht pendelt. */
  private adapt(dt: number) {
    if (!this.settings.dynamicRes || document.hidden) return; const A = this.dyn, lo = tier(this.settings).floor / tier(this.settings).scale; A.wait -= dt; A.lock -= dt; if (A.skip > 0) { A.skip--; return; } if (dt < 0.09) A.ms += (dt - A.ms) * 0.06;
    // Bildtakt der Anzeige: folgt kurzen Bildern schnell, langen kaum (50, 60, 120 Hz …)
    if (dt > 0.004) A.beat += (Math.min(dt, SLOW) - A.beat) * (dt < A.beat ? 0.1 : 0.001);
    const set = (v: number) => { this.resScale = v; this.slow = this.fast = 0; A.skip = 6; A.n = 0; this.resize(); };
    if (A.from && ++A.n === 60) { if (A.ms < SLOW || A.ms < A.before * 0.92) { A.from = A.steps = 0; A.pause = 60; } else if (A.steps > 1 || this.resScale <= lo + 0.01) { const v = A.from; A.from = A.steps = 0; A.lock = A.pause; A.pause = Math.min(900, A.pause * 2); A.stuck = A.ms; A.cap = 1; set(v); return; } }
    if (A.wait <= 0) A.cap = 1; if (A.lock > 0 && A.ms > A.stuck * 1.25) A.lock = 0;
    if (dt > SLOW) { this.slow++; this.fast = 0; } else { this.slow = Math.max(0, this.slow - 1); if (dt <= Math.max(1 / 57, A.beat * 1.08)) this.fast++; }
    if (this.slow > 40 && A.lock <= 0 && (!A.from || A.n >= 60) && this.resScale > lo + 0.01) { if (!A.from) { A.before = A.ms; A.from = this.resScale; } A.steps++; A.cap = Math.max(lo, this.resScale - 0.05); if (A.wait < -300) A.hold = 60; A.wait = A.hold; A.hold = Math.min(960, A.hold * 2); set(Math.max(lo, this.resScale - 0.15)); } else if (this.fast > 600 && this.resScale < A.cap - 0.01) set(Math.min(A.cap, this.resScale + 0.05));
  }
  private dyn = { /** gemittelte Bilddauer */ ms: 1 / 60, /** Bildtakt der Anzeige */ beat: 1 / 60, /** Bilddauer und Auflösung vor dem ersten Schritt, Schritte seither */ before: 0, from: 0, steps: 0, n: 0, skip: 0, /** zu teure Stufe: Obergrenze, Restzeit bis zum nächsten Versuch, nächste Dauer */ cap: 1, wait: 0, hold: 60, /** Sperre nach vergeblichen Schritten: Restzeit, nächste Dauer, Bilddauer dabei */ lock: 0, pause: 60, stuck: 0 };
}
/** ab dieser Bilddauer gilt ein Bild als langsam */ const SLOW = 1 / 46;
const _u = new Vector3(), _v = new Vector3(), _w = new Vector3(), _s = new Vector3(); void Color;
