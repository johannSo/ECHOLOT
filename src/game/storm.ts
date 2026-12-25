import { BufferAttribute, BufferGeometry, CustomBlending, DoubleSide, DynamicDrawUsage, Group, Mesh, Object3D, OneFactor, OneMinusSrcAlphaFactor, Quaternion, ShaderMaterial, Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game';
import { clamp, damp, eastNorth, lookQuat, saturate, smoothstep } from '../core/math';
import { U } from '../render/shared';
import { Squall } from '../render/squall'; import { warmMaterial } from '../render/warm';

/** Alle Zahlen des Sturms */
export const STORM = { /** Sekunden bis die Front da ist */ wait: 40, /** Durchzug */ pass: 12, /** sitzen alle drei Anker, läuft die Uhr so viel schneller, bis nur noch `soon` Sekunden fehlen */ haste: 6, soon: 4, /** Zuggeschwindigkeit der Front (m/s) */ speed: 22, /** Wind am Boden (m/s) */ wind: 11, /** Abstand der Anker vom Mast (m) */ ring: 12, /** erst Ächzen, dann nachgeben (s nach Ankunft) */ creak: 0.5, yield: 3.4, /** Aufrichten nach F (s) */ raise: 1.8, /** Mastlänge ohne Modell (m) */ tip: 5.1, /** Höhe der Seile am Mast (m) */ eye: 4.4, /** Schub auf die Figur (m/s²) */ push: 1.5 };
/** Haltung des Masts, Index geht über das Netz */ export const STATES = ['steht', 'kippt', 'liegt', 'hebt'] as const;
/** Hier steht der Mast der Handlung */ const POST = 'titan', N = 24;
interface Save { p: string; m: number[]; a: number[][]; s: number[]; o: number }

/** Böenfront auf Titan gegen einen Mast mit drei Ankern. Vertrag: docs/ACTION.md. Zählt nur, solange der Spieler draußen ist. */
export class Storm implements GameSystem {
  name = 'storm'; /** 0..1 Musik */ heat = 0; phase: 'aus' | 'zieht auf' | 'da' | 'vorbei' = 'aus'; /** Sekunden bis zur Front, danach 0 */ left = 0; fallen = false; /** Anker, der nach dem Sturz neu sitzen muss */ loose: number | null = null; /** Bodenpunkte der drei Anker (wahr) */ anchors: Vector3[] = []; /** Anker sitzt */ readonly fixed = [false, false, false];
  /** Wind am Mast 0..1 (Ton, Bild) */ gust = 0; /** Neigung des Masts (rad) */ lean = 0;
  readonly mast = new Vector3(); /** Windrichtung, wahr, waagerecht: vom Meer zum Land */ readonly dir = new Vector3(); readonly look: Squall;
  private id = POST; private t = 0; private wait = STORM.wait; private fell = false; private creaked = false; private state: (typeof STATES)[number] = 'steht'; private rise = 0; private from = 0; private av = 0; private max = 1.5; private readonly fallDir = new Vector3(); private readonly sway = new Vector3(); private readonly swayV = new Vector3(); private seaR = 0; private out = 0; private clock = 0; private seen = 0;
  private rig: Rig | null = null; /** Programme angestoßen */ private warmed = false; /** Neigung des Masts, wahr; posts.tilt() bekommt immer dieses Objekt */ readonly lq = new Quaternion();
  constructor(private g: Game) { this.look = new Squall(g); }
  init() { this.g.pipeline.passes.push(this.look); this.g.events.on('post', (e: any) => { if (e?.kind === 'taken' && e.id === this.id && this.phase === 'aus') { this.drop(); const f = this.flags; if (f) delete f.storm; } else if (e?.kind === 'placed') this.seen = 2.2; /* Seile erst, wenn der Mast ausgefahren ist */ else if (e?.kind === 'moved' && e.id === this.id && this.anchors.length) this.move(e.pos); }); }
  private get flags(): Record<string, any> | null { return this.g.get('story')?.flags ?? null; }
  /** Sturm durch, Mast steht, kein loser Anker */ get done() { return this.phase === 'vorbei' && !this.fallen && this.loose === null && this.state === 'steht' && (this.g.crew?.ropes.creak() ?? null) === null; }
  /* für crew/ropes.ts */ get pose() { return this.state; } /** ist in diesem Sturm schon gefallen */ get toppled() { return this.fell; } /** s seit Ankunft der Front, davor negativ */ get since() { return this.t - this.wait; } time(a: number) { this.t = Math.max(0, a + this.wait); } /** steht wieder, ohne Aufrichten */ stand() { this.fallen = this.fell = false; this.state = 'steht'; this.lean = this.av = 0; this.store(); } /** Ruck am Mast */ jerk(k: number) { this.swayV.addScaledVector(this.dir, 0.5 * k); } /** Fallrichtung längs und quer zum Wind */ get falling(): [number, number] { return [this.fallDir.dot(this.dir), this.fallDir.dot(_x.crossVectors(_u.copy(this.mast).normalize(), this.dir))]; }

  // ---------- Handlung ----------
  /** Mast steht: Uhr läuft. Erneuter Aufruf (Laden mitten im Sturm) beginnt sauber von vorn, mit denselben Ankerplätzen */
  begin(o: { mast: Vector3; seconds?: number; /** Kennung des Postens */ post?: string }) {
    const old = this.flags?.storm as Save | undefined; this.drop(); this.id = o.post ?? POST; this.mast.copy(o.mast); this.dir.copy(windFrom(this.g, o.mast)); const near = old?.p === this.id && old.a?.length === 3 && _a.fromArray(old.m).distanceTo(o.mast) < 0.5;
    this.anchors = near ? old!.a.map((a) => new Vector3().fromArray(a)) : anchorSpots(this.g, o.mast, this.dir); this.fixed.fill(false); this.wait = o.seconds ?? STORM.wait; this.left = this.wait; this.t = 0; this.fell = this.creaked = this.fallen = false; this.loose = null; this.state = 'steht'; this.rush = this.lean = this.av = this.rise = this.out = this.seen = 0; this.sway.set(0, 0, 0); this.swayV.set(0, 0, 0); this.setSea(); this.look.reset(); this.phase = 'zieht auf'; this.g.crew?.ropes.begin(); this.store(0); this.emit('start');
  }
  /** Anker i sitzt. Liegt der Mast, hält noch nichts */
  set(i: number): boolean { if (!this.anchors[i] || this.fixed[i] || this.fallen) return false; this.fixed[i] = true; if (this.loose === i) this.loose = null; this.store(); this.emit('anchor', i); return true; }
  /** Mast wieder auf: Beim Hochziehen greifen die übrigen Anker, nur der lose muss neu gesetzt werden */
  raise(): boolean { if (!this.fallen) return false; this.fallen = false; this.state = 'hebt'; this.rise = 0; this.from = this.lean; for (let i = 0; i < 3; i++) if (i !== this.loose) this.fixed[i] = true; this.store(); this.emit('raise'); return true; }
  /** Handlung ist fertig: Der Sturm klingt weich aus, Mast, Anker und Seile bleiben stehen */
  end() { if (this.phase === 'aus') return; this.phase = 'aus'; this.left = 0; this.out = 1; this.fallen = false; this.loose = null; if (this.state !== 'steht') { this.state = 'steht'; this.lean = 0; } this.fixed.fill(true); this.store(1); }
  /** Mast musste einem Schiff ausweichen: neue Ankerplätze um ihn herum. Mitten im Sturm beginnt die Uhr von vorn */
  private move(to: Vector3) { if (this.phase !== 'aus') { this.begin({ mast: to, seconds: this.wait, post: this.id }); return; } this.drop(); this.mast.copy(to); this.dir.copy(windFrom(this.g, to)); this.anchors = anchorSpots(this.g, to, this.dir); this.setSea(); this.store(); }
  private emit(kind: 'start' | 'anchor' | 'creak' | 'front' | 'fall' | 'impact' | 'raise' | 'over', n?: number) { this.g.events.emit('storm', { kind, n }); }
  private store(over?: number) { const f = this.flags; if (!f) return; const r = (v: Vector3) => [v.x, v.y, v.z].map((x) => Math.round(x * 1000) / 1000); f.storm = { p: this.id, m: r(this.mast), a: this.anchors.map(r), s: this.fixed.map(Number), o: over ?? (f.storm?.o ?? 0) } satisfies Save; this.g.get('story')?.autosave?.(); }
  private setSea() { const T = this.g.terrain, R = this.g.world.ref.R; this.seaR = R + (T?.field?.seaLevel ?? (T ? T.heightAt(_a.copy(this.mast).normalize()) - 2 : 0)); }
  /** Posten steht schon (geladener Stand, Rückkehr): Anker und Seile wieder hinstellen */
  private restore() {
    const g = this.g, T = g.terrain, f = this.flags; if (!T || !f || g.world.ref.id !== 'titan' || !g.surfaceReady) return; const P = g.get('posts'), s = f.storm as Save | undefined, k = f.posts?.[s?.p ?? POST]?.k; if (k && k !== 'mast') return; /* nur ein Mast hat Seile */ if (s) { if (_a.fromArray(s.m).distanceTo(g.view.pos) > 500) return; this.id = s.p; this.mast.fromArray(s.m); this.anchors = s.a.map((a) => new Vector3().fromArray(a)); for (let i = 0; i < 3; i++) this.fixed[i] = !!(s.o || s.s[i]); this.dir.copy(windFrom(g, this.mast)); this.setSea(); const q = P?.at?.(s.p) as Vector3 | null; if (q && q.distanceTo(this.mast) > 0.5) this.move(q); /* älterer Stand: Posten musste einem Schiff ausweichen */ return; }
    const at = P?.has?.(POST) && g.get('story')?.mission?.id !== 'm7' ? (P.at(POST) as Vector3 | null) : null; if (!at || at.distanceTo(g.view.pos) > 500) return; this.id = POST; this.mast.copy(at); this.dir.copy(windFrom(g, at)); this.anchors = anchorSpots(g, at, this.dir); this.fixed.fill(true); this.setSea(); this.store(1); // geschenkter Posten aus einem alten Spielstand
  }
  private drop() { this.rig?.dispose(); this.rig = null; this.g.get('posts')?.tilt?.(this.id, null); this.anchors = []; this.lean = 0; this.state = 'steht'; }
  onRef() { this.phase = 'aus'; this.left = this.heat = this.gust = this.out = 0; this.fallen = false; this.loose = null; this.drop(); this.look.reset(); }

  // ---------- Ablauf ----------
  update(dt: number) {
    if (dt <= 0) return; const g = this.g; if (!this.warmed && g.world.ref.id === 'titan' && g.surfaceReady) { this.warmed = true; this.look.warm(g.pipeline); warmMaterial(g, WIRE); } if (this.phase === 'aus') { this.gust = damp(this.gust, 0, 0.8, dt); this.heat = 0; this.clock += dt; if (this.out > 0) this.t += dt; if (!this.anchors.length && (this.seen -= dt) < 0) { this.seen = 1; this.restore(); } this.body(dt); return; }
    const C = g.crew, led = !!C && C.ropes.sync(this, dt), out = C ? C.anyOut() : g.mode === 'eva', calm = g.settings.resist === 'ruhig'; this.clock += dt; const all = this.fixed[0] && this.fixed[1] && this.fixed[2]; this.rush = damp(this.rush, all && this.phase === 'zieht auf' ? STORM.haste * smoothstep(STORM.soon, STORM.soon + 7, this.left) : 0, 4, dt); if (out && !led) this.t += dt * (1 + this.rush); const a = this.t - this.wait; this.left = Math.max(0, -a);
    if (this.phase === 'zieht auf' && a >= 0) { this.phase = 'da'; this.emit('front'); } if (this.phase === 'da' && a >= STORM.pass) { this.phase = 'vorbei'; this.emit('over'); }
    // Böen: steiler Anstieg mit der Front, zwei unregelmäßige Takte, danach langes Nachlassen
    const env = a < 0 ? 0.07 * smoothstep(-14, -1, a) : smoothstep(-0.4, 1.3, a) * (1 - 0.8 * smoothstep(8.5, STORM.pass + 0.5, a)) * (1 - smoothstep(STORM.pass, STORM.pass + 16, a)), c = this.clock; this.gust = env * (0.76 + 0.16 * Math.sin(c * 1.9 + Math.sin(c * 0.7) * 2) + 0.08 * Math.sin(c * 5.3 + 1.1)); this.heat = this.phase === 'zieht auf' ? 0.18 + 0.5 * (1 - this.left / this.wait) ** 1.5 : this.phase === 'da' ? 1 : this.fallen || this.loose !== null ? 0.35 : 0;
    if (out) { const miss = !this.fixed.every(Boolean); if (this.phase === 'da' && miss && !this.creaked && a > STORM.creak) { this.creaked = true; this.emit('creak'); } if (this.phase === 'da' && miss && !this.fell && !calm && a > STORM.yield && this.state === 'steht' && (!C || C.host)) this.topple(); if (C?.host && this.phase !== 'zieht auf') C.ropes.rule(this, a, dt); if (!calm) this.push(dt); }
    this.body(dt);
  }
  topple(at?: { loose: number | null; fall: [number, number]; lean: number; /** liegt schon */ down: boolean }) {
    this.fell = this.fallen = true; this.state = at?.down ? 'liegt' : 'kippt'; this.av = 0; if (at) { if (at.loose !== null) this.fixed[at.loose] = false; } this.loose = at ? at.loose : this.fixed.indexOf(false); this.fallTo(at?.fall); this.lean = at?.down ? clamp(at.lean, 0.05, 1.95) : Math.max(0.05, this.sway.dot(this.fallDir)); this.sway.addScaledVector(this.fallDir, -this.sway.dot(this.fallDir)); this.store(); this.emit('fall', this.loose ?? undefined);
  }
  /** Mit dem Wind, aber nur dorthin, wo kein gesetztes Seil gegenhält */
  private fallTo(told?: [number, number]) {
    const u = _u.copy(this.mast).normalize(), x = _x.crossVectors(u, this.dir).normalize(); let best = -9; const ship = this.g.ship.landed ? _s.copy(this.g.ship.pos).sub(this.mast) : null;
    if (told && Math.hypot(...told) > 0.3) this.fallDir.copy(this.dir).multiplyScalar(told[0]).addScaledVector(x, told[1]).normalize(); else for (let i = 0; i < 48; i++) { const f = (i / 48) * Math.PI * 2, d = _d.copy(this.dir).multiplyScalar(Math.cos(f)).addScaledVector(x, Math.sin(f)); let s = d.dot(this.dir); for (let k = 0; k < 3; k++) if (this.fixed[k]) s -= 6 * Math.max(0, 0.25 - _w.copy(this.anchors[k]).sub(this.mast).normalize().dot(d)); if (ship && ship.length() < 14 && ship.dot(d) > 0.4 * ship.length()) s -= 2; if (s > best) { best = s; this.fallDir.copy(d); } }
    const T = this.g.terrain, R = this.g.world.ref.R, H = this.tip(); this.max = 1.5; if (T) for (this.max = 1.05; this.max < 1.95; this.max += 0.01) { let c = 9; for (const [s, r] of REST) { const l = Math.min(s, H), p = _w.copy(this.mast).addScaledVector(this.fallDir, Math.sin(this.max) * l).addScaledVector(u, this.lift(this.max) + Math.cos(this.max) * l); c = Math.min(c, p.length() - R - T.heightAt(_d.copy(p).normalize()) - r); } if (c < 0) { this.max -= 0.01; break; } }
  }
  /** Der Fuß kippt über den Tellerrand: so weit hebt sich die Mitte */ lift(lean = this.lean) { return 0.2 * Math.sin(Math.min(lean, Math.PI / 2)); }
  private tip() { return this.rig?.tipH ?? STORM.tip; }
  /** Mast: gefedertes Schwanken, Sturz als Stab um den Fuß (1,35 m/s², dichte Luft bremst), Aufrichten */
  private body(dt: number) {
    const held = this.fixed[0] && this.fixed[1] && this.fixed[2], st = this.state, n = Math.max(1, Math.ceil(dt / 0.02)), h = dt / n, G = this.gust, c = this.clock, x = this.anchors.length ? _x.crossVectors(_u.copy(this.mast).normalize(), this.dir) : null; if (!x) return;
    const crew = this.g.crew?.ropes, stiff = held ? 60 : 9, free = (held ? 0.28 : 0.95) * (crew ? (crew.steady ? 0.5 : 1) * (crew.creak() !== null ? 1.8 : 1) : 1); for (let i = 0; i < n; i++) {
      if (st === 'steht' || st === 'hebt') { const soft = st === 'steht' && !this.fell && this.phase === 'da' && !held ? 1 + 0.9 * smoothstep(STORM.creak, STORM.yield, this.t - this.wait) : 1; _w.copy(this.dir).multiplyScalar(G * free * soft).addScaledVector(x, G * free * 0.45 * Math.sin(c * 2.3 + 1)).addScaledVector(this.sway, -stiff).addScaledVector(this.swayV, held ? -2.4 : -1.1); this.swayV.addScaledVector(_w, h); this.sway.addScaledVector(this.swayV, h); }
      else { this.sway.multiplyScalar(Math.exp(-2 * h)); if (st === 'kippt') { this.av += (1.5 * GRAV / this.tip() * Math.sin(this.lean) + 0.13 * G * Math.cos(this.lean) - 0.2 * this.av * Math.abs(this.av)) * h; this.lean += this.av * h; if (this.lean >= this.max && this.av > 0) { const v = this.av; this.lean = this.max; this.av = v > 0.25 ? -0.24 * v : 0; if (v > 0.5) this.emit('impact'); if (!this.av) { this.state = 'liegt'; break; } } } }
    }
    if (st === 'hebt') { this.rise += dt / STORM.raise; const k = saturate(this.rise); this.lean = this.from * (1 - k * k * (3 - 2 * k)); if (k >= 1) { this.lean = 0; this.state = 'steht'; } }
    this.tilt(this.lq); this.g.get('posts')?.tilt?.(this.id, this.lq, this.lift());
  }
  /** Der Wind schiebt ein wenig; wer etwas festhält, steht fest */
  private push(dt: number) {
    const E = this.g.get('eva'); if (!E?.active || E.locked || E.goal || this.gust < 0.15 || this.g.get('interact')?.progress > 0 || this.g.get('story')?.cine) return; const G = this.gust * (0.65 + 0.35 * Math.sin(this.clock * 3.1)); E.vel.addScaledVector(this.dir, STORM.push * G * dt * (E.grounded ? 1 : 0.5));
    if (E.view === 'first') { const s = 0.0032 * this.gust, c = this.clock; this.g.view.quat.multiply(_q.set(s * Math.sin(c * 6.1 + Math.sin(c * 1.7)), s * 0.6 * Math.sin(c * 4.7), s * Math.sin(c * 3.9 + 2), 1).normalize()); }
  }

  // ---------- Darstellung ----------
  late(dt: number) {
    const g = this.g; if (!this.anchors.length) { if (this.look.enabled) this.look.reset(); return; } const cam = g.world.camera, dist = cam.distanceTo(this.mast);
    if (dist < 450 && g.mode !== 'dive' && g.mode !== 'cruise') { (this.rig ??= new Rig(g, this.mast, this.anchors, this.id)).update(this, dt); } else if (this.rig) { if (dist > 3000) { if (this.phase === 'aus') { this.drop(); this.seen = 2; this.look.reset(); return; } this.rig.dispose(); this.rig = null; } else this.rig.root.visible = false; }
    // Front: zieht mit fester Geschwindigkeit heran, über uns hinweg und verliert sich landeinwärts
    const Q = this.look, a = this.t - this.wait; if (this.phase === 'aus') this.out = Math.max(0, this.out - dt / 5); const k = this.phase === 'aus' ? this.out * this.kLast : (this.kLast = smoothstep(0, 9, this.t) * (1 - smoothstep(STORM.pass + 13, STORM.pass + 30, a))); if (k <= 0 && !Q.enabled) return;
    Q.front = -a * STORM.speed; Q.length = STORM.pass * STORM.speed; Q.k = k * (1 - smoothstep(1500, 5000, dist)); Q.wind = STORM.wind * Math.max(this.gust, 0.06); Q.rain = clamp(a < 0 ? 0.14 * smoothstep(-9, -1, a) + 0.86 * smoothstep(-1, 1.5, a) : 1 - 0.55 * smoothstep(9, 14, a) - 0.45 * smoothstep(14, 32, a), 0, 1); Q.spray = smoothstep(0.2, 0.75, this.gust); Q.update(this.mast, this.dir, this.seaR, dt); if (!Q.enabled) { if (this.phase === 'aus' || a > STORM.pass) Q.reset(); return; }
    // Unter der Wolke fehlt die Sonne, das Himmelslicht wird grau; die Belichtung darf das nicht ganz ausgleichen
    if (Q.dark > 0.001) { const D = Q.dark, s = U.uSunColor.value, y = U.uAmbSky.value; s.multiplyScalar(1 - 0.94 * D); y.multiplyScalar(1 - 0.3 * D); g.pipeline.sceneGain *= 1 - 0.6 * D; g.pipeline.sunVisible *= 1 - D; }
  }
  private kLast = 0; private rush = 0;
  /** Drehung des Masts aus der Senkrechten, wahr */
  private tilt(out: Quaternion) { const v = _d.copy(this.sway).addScaledVector(this.fallDir, this.lean), l = v.length(); return l < 1e-5 ? out.identity() : out.setFromAxisAngle(_w.crossVectors(_u.copy(this.mast).normalize(), v).normalize(), l); }
  /** Unruhe der Seile 0..1 */ get stir() { return Math.min(1, this.gust + this.sway.length() * 2 + (this.state === 'kippt' || this.state === 'hebt' ? 1 : 0)); }
}
const GRAV = 1.35; /** Auflage des liegenden Masts: Höhe am Mast, Halbmesser dort (Gurte, Schellen, Kopf) */ const REST = [[0.8, 0.135], [1.7, 0.135], [2.58, 0.145], [3.5, 0.135], [4.4, 0.15], [9, 0.08]];

// ====================================================================== Anker und Seile
/** Drei Anker (props/horchposten.glb, `anker`) und drei Abspannseile vom Kopf des Masts. Seile: ein Netz, auf der Karte zur Kamera gedreht, nie dünner als ein Bildpunkt */
/** Seile: ein Material für alle Masten, bleibt übersetzt */ const WU = { ...U, uPx: { value: 0.001 } }, WIRE = new ShaderMaterial({ uniforms: WU, transparent: true, side: DoubleSide, forceSinglePass: true, depthWrite: true, blending: CustomBlending, blendSrc: OneFactor, blendDst: OneMinusSrcAlphaFactor, vertexShader: `attribute vec3 aT; attribute float aS; uniform float uPx; varying float vS,vA; varying vec3 vN,vT; void main(){ vec3 p=(modelMatrix*vec4(position,1.)).xyz; float d=length(p), r=.0045, w=max(r,d*uPx); vec3 s=normalize(cross(aT,p)); vA=r/w; vS=aS; vT=aT; vN=normalize(cross(s,aT)); if(dot(vN,p)>0.) vN=-vN; p+=s*aS*w; gl_Position=projectionMatrix*viewMatrix*vec4(p,1.); }`, fragmentShader: `uniform vec3 uSunDir,uSunColor,uAmbSky,uAmbGround,uUp; varying float vS,vA; varying vec3 vN,vT; void main(){ vec3 t=normalize(vT), n=normalize(vN); float a=.35+.65*vA; float ts=dot(t,uSunDir); vec3 c=(uAmbSky*(.6+.4*dot(n,uUp))+uAmbGround*.4+uSunColor*sqrt(max(0.,1.-ts*ts))*.32)*vec3(.30,.29,.28)/3.14159; gl_FragColor=vec4(c*a,a); }` });
class Rig {
  readonly root = new Group(); tipH = STORM.tip; private wire: Mesh; private P = new Float32Array(3 * (N + 1) * 6); private T = new Float32Array(3 * (N + 1) * 6); private u; private an: Object3D[] = []; private k = [0, 0, 0]; private slack = [1.05, 1.05, 1.05]; private gnd: Float32Array; private rel: Vector3[]; private up = new Vector3(); private outw: Vector3[]; private side: Vector3[]; private first = true; private alive = true; private rot: number[]; private eye: Vector3[];
  constructor(private g: Game, private mast: Vector3, spots: Vector3[], private id: string) {
    const T = g.terrain, R = g.world.ref.R; this.up.copy(mast).normalize(); this.rel = spots.map((a) => a.clone().sub(mast)); this.outw = this.rel.map((a) => a.clone().addScaledVector(this.up, -a.dot(this.up)).normalize()); this.side = this.outw.map((a) => new Vector3().crossVectors(this.up, a)); this.rot = spots.map((_, i) => i * 1.9 + 0.4); this.eye = this.outw.map((o) => o.clone().multiplyScalar(0.18).addScaledVector(this.up, STORM.eye));
    this.gnd = new Float32Array(3 * (N + 1)); for (let w = 0; w < 3; w++) for (let i = 0; i <= N; i++) { _a.copy(this.rel[w]).multiplyScalar(i / N).add(mast); _b.copy(_a).normalize(); this.gnd[w * (N + 1) + i] = T ? _b.multiplyScalar(R + T.heightAt(_b)).sub(mast).dot(this.up) : 0; }
    const q = new BufferGeometry(), S = new Float32Array(3 * (N + 1) * 2), I: number[] = []; for (let w = 0, v = 0; w < 3; w++) for (let i = 0; i <= N; i++, v += 2) { S[v] = -1; S[v + 1] = 1; if (i) I.push(v - 2, v - 1, v, v, v - 1, v + 1); } q.setAttribute('position', new BufferAttribute(this.P, 3).setUsage(DynamicDrawUsage)); q.setAttribute('aT', new BufferAttribute(this.T, 3).setUsage(DynamicDrawUsage)); q.setAttribute('aS', new BufferAttribute(S, 1)); q.setIndex(I);
    this.u = WU; this.wire = new Mesh(q, WIRE); this.wire.frustumCulled = false; this.wire.name = 'abspannung'; this.wire.renderOrder = 9; this.root.add(this.wire); this.root.name = 'mast_anker'; g.scene.add(this.root);
    void g.assets.model('props/horchposten.glb').then((m) => { if (!this.alive) return; const sp = m.scene.getObjectByName('mast')?.getObjectByName('a_spitze'); if (sp) { m.scene.updateMatrixWorld(true); this.tipH = sp.getWorldPosition(_a).y; } this.eyes(m.scene); const src = m.scene.getObjectByName('anker'); if (!src) return; for (let i = 0; i < 3; i++) { const o = src.clone(true); o.position.set(0, 0, 0); o.traverse((c) => { if ((c as Mesh).isMesh) { c.castShadow = c.receiveShadow = true; } }); this.an.push(o); this.root.add(o); } this.first = true; }).catch((e) => console.warn('Anker', e));
  }
  /** Ösen am Mast (a_seil_0..2) nach seinem Kurs drehen und je dem nächsten Anker geben */
  private eyes(sc: Object3D) {
    const h = this.g.get('story')?.flags?.posts?.[this.id]?.h ?? 0, { east, north } = eastNorth(this.up), q = lookQuat(north.multiplyScalar(Math.cos(h)).addScaledVector(east, Math.sin(h)), this.up), E: Vector3[] = []; for (let i = 0; i < 3; i++) { const o = sc.getObjectByName('a_seil_' + i); if (o) E.push(o.getWorldPosition(new Vector3()).applyQuaternion(q)); } if (E.length < 3) return;
    let bs = -9; for (const p of [[0, 1, 2], [1, 2, 0], [2, 0, 1], [0, 2, 1], [2, 1, 0], [1, 0, 2]]) { const s = p.reduce((a, k, i) => a + E[k].dot(this.outw[i]), 0); if (s > bs) { bs = s; this.eye = p.map((k) => E[k]); } }
  }
  update(s: Storm, dt: number) {
    const g = this.g; this.root.visible = true; g.world.place(this.root, this.mast); this.u.uPx.value = Math.tan((g.camera.fov * Math.PI) / 360) / g.pipeline.h * 1.5; let busy = this.first || s.stir > 0.004;
    for (let i = 0; i < 3; i++) { const to = s.fixed[i] ? 1 : 0, was = this.k[i]; this.k[i] = this.first ? to : to > was ? Math.min(1, was + dt / 0.55) : to; if (this.k[i] !== was) busy = true; this.slack[i] = 1.05 - 0.0494 * smoothstep(0.25, 1, this.k[i]); }
    if (!busy) return; this.first = false;
    for (let i = 0; i < this.an.length; i++) { // liegend bereitgelegt → senkrecht eingetrieben, leicht vom Mast weggelehnt
      const o = this.an[i], k = this.k[i], e = k * k * (3 - 2 * k); o.quaternion.setFromUnitVectors(_y, this.up).multiply(_q2.setFromAxisAngle(_y, this.rot[i])); o.quaternion.premultiply(_q2.setFromAxisAngle(this.side[i], 1.42 + (0.2 - 1.42) * e)); o.position.copy(this.rel[i]).addScaledVector(this.up, 0.07 * (1 - e) + 0.12 * Math.sin(Math.PI * k)); }
    const t = g.time, stir = s.stir, crew = g.crew?.ropes, P = this.P, T = this.T;
    for (let w = 0, v = 0; w < 3; w++) {
      const tip = _tip.copy(this.eye[w]).applyQuaternion(s.lq).addScaledVector(this.up, s.lift()), e = this.k[w], b = _b.copy(this.rel[w]).addScaledVector(this.up, 0.1 + 0.25 * e).addScaledVector(this.outw[w], 0.35 - 0.28 * e), c = b.distanceTo(tip), L = Math.hypot(this.rel[w].length(), STORM.eye) * this.slack[w], len = Math.max(c * 1.0004, e > 0.99 && s.lean < 0.05 ? c * (1.0006 + 0.006 * (crew?.stir(w) ?? 0)) /* ein knarrendes Seil schlägt */ : L), sag = Math.sqrt(0.375 * c * (len - c)), loose = smoothstep(0.35, 1.4, sag), A = stir * (0.022 + 0.32 * loose), f = 9.5 - 6.8 * loose;
      for (let i = 0; i <= N; i++, v += 6) { const u = i / N, m = 4 * u * (1 - u), y = A * Math.sin(Math.PI * u) * Math.sin(t * f + w * 2.1) + A * 0.4 * Math.sin(2 * Math.PI * u) * Math.sin(t * f * 1.9 + w); _a.copy(tip).lerp(b, u).addScaledVector(this.up, -sag * m).addScaledVector(this.side[w], y + loose * 0.35 * Math.sin(u * 9 + w) * m); // schlaffes Seil liegt in Bögen am Boden
        const along = clamp(_a.dot(this.outw[w]) / this.rel[w].dot(this.outw[w]), 0, 1) * N, j = Math.min(N - 1, Math.floor(along)), q = w * (N + 1) + j, gy = this.gnd[q] + (this.gnd[q + 1] - this.gnd[q]) * (along - j) + 0.012, hy = _a.dot(this.up); if (hy < gy) _a.addScaledVector(this.up, gy - hy); P[v] = P[v + 3] = _a.x; P[v + 1] = P[v + 4] = _a.y; P[v + 2] = P[v + 5] = _a.z; }
      const o = v - (N + 1) * 6; for (let i = 0; i <= N; i++) { const p = o + Math.max(0, i - 1) * 6, n = o + Math.min(N, i + 1) * 6; _a.set(P[n] - P[p], P[n + 1] - P[p + 1], P[n + 2] - P[p + 2]).normalize(); const d = o + i * 6; T[d] = T[d + 3] = _a.x; T[d + 1] = T[d + 4] = _a.y; T[d + 2] = T[d + 5] = _a.z; }
    }
    this.wire.geometry.attributes.position.needsUpdate = this.wire.geometry.attributes.aT.needsUpdate = true;
  }
  dispose() { this.alive = false; this.g.scene.remove(this.root); this.wire.geometry.dispose(); this.root.clear(); }
}

// ====================================================================== Plätze
/** Woher der Wind weht: vom offenen Methan her. Ohne Meer: über den Mast auf das Schiff zu */
export function windFrom(g: Game, m: Vector3): Vector3 {
  const T = g.terrain, R = g.world.ref.R, u = m.clone().normalize(), { east, north } = eastNorth(u), sea = T?.field?.seaLevel, o = new Vector3(); if (T && sea !== undefined) for (const r of [40, 90, 180, 320]) for (let i = 0; i < 24; i++) { const a = (i / 24) * Math.PI * 2, d = _d.copy(east).multiplyScalar(Math.cos(a)).addScaledVector(north, Math.sin(a)); if (T.heightAt(_w.copy(u).multiplyScalar(R).addScaledVector(d, r).normalize()) < sea - 0.05) o.sub(d); }
  if (o.lengthSq() < 4) { o.copy(g.ship.pos).sub(m); o.addScaledVector(u, -o.dot(u)); if (o.lengthSq() < 1 || o.lengthSq() > 1e6) o.copy(north).negate(); } return o.normalize();
}
/** Drei Plätze rund 12 m um den Mast: flach, trocken, frei von Blöcken, nicht am Schiff, möglichst gleichmäßig und einer gegen den Wind */
export function anchorSpots(g: Game, m: Vector3, wind: Vector3): Vector3[] {
  const T = g.terrain, R = g.world.ref.R, u = m.clone().normalize(), { east, north } = eastNorth(u), sea = T?.field?.seaLevel, S = 36, rr = [0, -0.8, 0.8], pts: Vector3[] = [], cost: number[] = [], n = new Vector3(), rocks = g.get('rocks'), site = g.get('sites')?.site?.('ligeia')?.api, h0 = T ? T.heightAt(u) : 0;
  const at = (a: number, r: number, out = new Vector3()) => { out.copy(u).multiplyScalar(R).addScaledVector(east, Math.sin(a) * r).addScaledVector(north, Math.cos(a) * r).normalize(); return out.multiplyScalar(R + (T ? T.heightAt(out) : 0)); };
  for (let i = 0; i < S; i++) { let best: Vector3 | null = null, bc = 1e9; for (const d of rr) { const a = (i / S) * Math.PI * 2, r = STORM.ring + d, p = at(a, r), h = p.length() - R; let c = Math.abs(d) * 0.12;
      if (sea !== undefined) { c += 60 * smoothstep(sea + 0.3, sea + 0.1, h); for (const q of [4, 8]) if (at(a, q, _w).length() - R < sea + 0.05) c += 8; } if (T) c += 40 * smoothstep(0.94, 0.9, T.normalAt(p, 0.7, n).dot(u)) + 0.15 * Math.abs(h - h0) + 20 * smoothstep(3.2, 4.5, Math.abs(h - h0));
      if (g.ship.landed) { const s = p.distanceTo(g.ship.pos); c += 50 * smoothstep(11.5, 9.5, s) + smoothstep(16, 11, s); } for (const q of (rocks?.nearest?.(p, 1.1) ?? []) as { r: number }[]) if (q.r > 0.22) { c += 6; break; } if (site?.free && !site.free(p, 0.5)) c += 6; if (c < bc) { bc = c; best = p; } } pts.push(best!); cost.push(bc); }
  let win = [0, 12, 24], wc = 1e9; for (let b = 0; b < 12; b++) { const pick = [0, 1, 2].map((k) => { let bi = 0, bc = 1e9; for (let o = -3; o <= 3; o++) { const i = (b + k * 12 + o + S) % S, c = cost[i] + 0.09 * o * o; if (c < bc) { bc = c; bi = i; } } return { bi, bc }; }), up = Math.max(...pick.map((p) => -_w.copy(pts[p.bi]).sub(m).normalize().dot(wind))), c = pick.reduce((s, p) => s + p.bc, 0) + 0.8 * (1 - up); if (c < wc) { wc = c; win = pick.map((p) => p.bi); } }
  return win.map((i) => pts[i]);
}
const _a = new Vector3(), _b = new Vector3(), _d = new Vector3(), _w = new Vector3(), _u = new Vector3(), _x = new Vector3(), _s = new Vector3(), _tip = new Vector3(), _y = new Vector3(0, 1, 0), _q = new Quaternion(), _q2 = new Quaternion();
