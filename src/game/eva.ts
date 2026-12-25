import { Box3, BoxGeometry, BufferAttribute, BufferGeometry, CylinderGeometry, DoubleSide, Line3, Matrix4, Mesh, Object3D, Quaternion, Ray, Vector3 } from 'three';
import { MeshBVH } from 'three-mesh-bvh';
import type { Game, GameSystem } from '../core/game';
import { clamp, damp, eastNorth, lookQuat, saturate, smoothstep } from '../core/math';
import { U } from '../render/shared';
import { VisorPass } from '../entities/visor'; import { L } from '../core/i18n';

/** Hindernis: Mesh mit BVH (wird sonst angelegt). `origin` = wahre Position des obersten Elternobjekts (oder des Meshs selbst). */
export interface Collider { mesh: Mesh; origin: Vector3; surface?: Surface }
export type Surface = 'regolith' | 'sand' | 'ice' | 'snow' | 'gravel' | 'metal' | 'rock';
export type StepKind = 'walk' | 'lope' | 'jump' | 'land' | 'hop' | 'ladder' | 'scuff';
export interface StepEvent { kind: StepKind; foot: 'L' | 'R'; surface: Surface; /** 0..1 */ power: number; pos: Vector3; dir: Vector3; normal: Vector3; vel: Vector3 }
/** Gangbild: vom Regler vorgegeben, von Kamera und Figur gemeinsam benutzt */
export interface Gait { /** 0..1 über einen Zyklus wie in clips.json: 0 = linker Fuß setzt auf; rechter bei `right` */ phase: number; right: number; /** Zyklen je Sekunde */ rate: number; /** 0 Gehen … 1 federnder Lauf (Links, rechts, Flug – wie auf Apollo-Filmen) */ lope: number; /** 0..1 Bewegungsanteil */ move: number; speed: number; /** Weg je Zyklus (m) */ stride: number; /** Flughöhe im Lauf (m) */ rise: number }
/** Bodenanteil des Laufzyklus (Clip lope_moon: Abheben bei 0,62 von 1,467 s) */ export const LOPE_UP = 0.423, LOPE_RIGHT = 0.136;
interface Tween { t: number; dur: number; fn: (k: number) => void; res: () => void }
interface ColEntry { c: Collider; bvh: MeshBVH; m: Matrix4; inv: Matrix4; ox: number; oy: number; oz: number; scale: number; center: Vector3; radius: number; ref: string; live: boolean }

const JUMP_WIND = 0.2, HOP_CONTACT = 0.45, EYE = 1.69, HEIGHT = 1.9, RAD = 0.36, STEP_UP = 0.36, O2_SECONDS = 1500, MICRO = 0.3;
const SURF: Record<string, Surface> = { moon: 'regolith', mercury: 'regolith', mars: 'sand', io: 'snow', europa: 'ice', ganymede: 'regolith', callisto: 'regolith', titan: 'gravel', enceladus: 'snow', miranda: 'regolith', triton: 'snow', ice: 'ice' };

/** Laufen: Figur auf echtem Kugelgelände mit echter Schwerkraft. Am Boden kinematisch geführt, in der Luft reine Ballistik plus Kaltgasdüsen. */
export class Eva implements GameSystem {
  name = 'eva'; active = false; readonly pos = new Vector3(); readonly vel = new Vector3(); /** Lage des Körpers (Blick −Z = Laufrichtung der Figur) */ readonly quat = new Quaternion(); readonly up = new Vector3(0, 1, 0);
  /** Blickrichtung (tangential) und Rumpfrichtung */ readonly fwd = new Vector3(0, 0, -1); readonly face = new Vector3(0, 0, -1); pitch = 0; view: 'first' | 'third' = 'first';
  o2 = 1; /** umgeworfen, liest und löscht help.ts */ knocked = false; /** gemeinsames Spiel: 0..1 liegt auf dem Rücken (help.ts) */ lie = 0; /** Puffer der Kaltgasdüsen */ gas = 1; lamp = false; visor = false; locked = false; exertion = 0; state: 'ground' | 'air' | 'slide' | 'ladder' = 'ground'; get grounded() { return this.state === 'ground' || this.state === 'slide'; }
  readonly gait: Gait = { phase: 0, right: 0.5, rate: 0, lope: 0, move: 0, speed: 0, stride: 1.6, rise: 0 }; /** Neigung der Figur gegen die Senkrechte (Leiter) */ tilt = 0; readonly colliders = new Set<Collider>(); /** aktuelle Bodenneigung */ readonly normal = new Vector3(0, 1, 0);
  /** lokale Schwerkraft m/s² */ grav = 1.62; airTime = 0; /** Düsenschub (Ref-Achsen, m/s²) für Effekte und Ton */ readonly jet = new Vector3(); floorSurface: Surface = 'regolith'; surface: Surface = 'regolith';
  /** Kopf-Nachlauf für Helmrand */ readonly headLag = { x: 0, y: 0 }; /** Einmal-Clip läuft */ clip: string | null = null; /** gefederte Kamerasenke nach Landungen */ dip = 0; /** Höhenversatz: glättet Stufen */ visOff = 0; /** Drehrate des Rumpfs */ turn = 0; readonly accel = new Vector3();
  /** Autopilot für Drehbuch/Tests */ goal: { pos: Vector3; run: boolean; stop: number; res: (ok: boolean) => void; t: number } | null = null;
  /** Einstieg in Schiffsachsen (aus ship.glb: LB, eva_spawn) */ readonly hatch = { top: new Vector3(-2.8, -0.36, -3.26), bottom: new Vector3(-3.34, -2.95, -3.26), out: new Vector3(-1, 0, 0) };
  readonly eye = new Vector3(); readonly pass: VisorPass; private dipV = 0; private pend = { x: 0, y: 0 }; private tweens: Tween[] = []; private cols = new Map<Collider, ColEntry>(); private near: ColEntry[] = []; jumpT = -1; private airborneCheck = 0; private recover = 0; private hopT = 0; private hopAir = 2; private warned = 0; private busy = false; private boom = 3.1; private boomCur = 3.1; private camPos = new Vector3(); private camInit = false; private breath = 0; private prevVel = new Vector3(); private shipCol: Collider; private stepSide: 'L' | 'R' = 'R'; private wantRun = false; private lampFlick = 0; private prompting: string | null = null; private slideS = 0; private zoomHold = 0;
  private readonly ev: StepEvent = { kind: 'walk', foot: 'R', surface: 'regolith', power: 0, pos: new Vector3(), dir: new Vector3(), normal: new Vector3(), vel: new Vector3() };
  constructor(private g: Game) { this.pass = new VisorPass(this); this.shipCol = { mesh: shipProxy(), origin: g.ship.pos, surface: 'metal' }; }
  init() { const g = this.g; g.pipeline.passes.push(this.pass); g.events.on('surface', () => { this.surface = SURF[g.world.ref.style ?? 'ice'] ?? 'regolith'; }); g.events.on('mode', (e) => { if (e.from === 'eva') this.leave(); if (e.to === 'eva' && !this.active) this.arrive(); }); this.registerInteract(); }
  onRef(_f: string, to: string) { const w = this.g.world; w.convert(this.pos, this.quat, [this.vel, this.fwd, this.face, this.up, this.normal], to); w.convert(this.camPos, null, [], to); if (this.goal) w.convert(this.goal.pos, null, [], to); this.cols.clear(); }

  /** Kurs in Radiant: 0 = Nord, π/2 = Ost */
  get yaw() { eastNorth(this.up, _e, _n); return Math.atan2(this.fwd.dot(_e), this.fwd.dot(_n)); }
  set yaw(a: number) { eastNorth(this.up, _e, _n); this.fwd.copy(_n).multiplyScalar(Math.cos(a)).addScaledVector(_e, Math.sin(a)).normalize(); this.face.copy(this.fwd); }
  get speed() { return this.gait.speed; }

  // ---------- Ein- und Aussteigen ----------
  private registerInteract() {
    const g = this.g, it = g.get('interact'); if (!it?.add) return; this.prompting = 'interact';
    it.add({ id: 'ship_hatch', pos: () => this.hatchPos(), radius: 3, anywhere: true, label: L('Einsteigen', 'Climb aboard'), modes: ['eva'], enabled: () => this.active && !this.locked && !this.busy && g.ship.landed, use: () => void this.enter() });
    /* Punkt am Rand der Reichweite: jedes echte Ziel in der Nähe gewinnt */ it.add({ id: 'ship_recall', pos: () => _rc.copy(this.pos).addScaledVector(this.up, 50), radius: 60, anywhere: true, hold: 1.5, label: L('Von LOT zurückholen lassen', 'Let LOT bring you back'), modes: ['eva'], enabled: () => this.active && !this.locked && !this.busy && this.stranded() && !g.get('story')?.cine, use: () => void this.rescue(true) });
    it.add({ id: 'ship_exit', pos: () => g.view.pos, radius: 60, label: L('Aussteigen', 'Step outside'), modes: ['flight'], enabled: () => this.canExit(), use: () => void this.exit() });
  }
  /** Weit weg oder tief unter dem Schiff: LOT darf den Anzug auf Wunsch zurücksteuern (Miranda: fünf Kilometer Klippe) */
  private stranded() { const s = this.g.ship; return s.landed && (this.pos.distanceTo(s.pos) > 700 || this.pos.length() < s.pos.length() - 100); } private toldRecall = false;
  canExit() { const g = this.g; return !g.get('story')?.recovering && g.mode === 'flight' && g.ship.landed && !this.busy && !!g.terrain && g.surfaceReady && g.world.ref.landable === true; }
  /** Von den Füßen gerissen: v = neue Geschwindigkeit (wahr). Wirkt nur, wenn die Figur frei steht oder fliegt */
  knock(v: Vector3): boolean { if (!this.active || this.locked || this.busy || this.state === 'ladder') return false; if (this.goal) { this.goal.res(false); this.goal = null; } this.vel.copy(v); this.state = 'air'; this.airTime = 0; this.jumpT = -1; this.lastFloor = this.pos.length() - this.g.world.ref.R; this.pos.addScaledVector(this.up, 0.01); this.dipV -= 0.9; this.hopAir = 0.8; this.pend.x = this.pend.y = 0; this.knocked = true; return true; }
  /** Höhe der Sohlen über dem Boden (m) */ get footH() { return this.grounded ? 0 : Math.max(0, this.pos.length() - this.g.world.ref.R - this.lastFloor); }
  /** Punkt vor der Leiter in Brusthöhe */
  hatchPos(out = _hp) { const s = this.g.ship; return out.copy(this.hatch.bottom).addScaledVector(this.hatch.out, 0.35).setY(this.hatch.bottom.y + 1.2).applyQuaternion(s.quat).add(s.pos); }
  private fade(to: 0 | 1, sec: number): Promise<void> { const ui = this.g.get('ui'), p = this.g.pipeline; if (ui?.fade) return ui.fade(to, sec); const a = p.fade; return this.tween(sec, (k) => { p.fade = a + (to - a) * k; }); }
  /** Ablauf in Spielzeit (auch in Tests mit festem Schritt) */
  tween(dur: number, fn: (k: number) => void = () => {}): Promise<void> { return new Promise((res) => this.tweens.push({ t: 0, dur, fn, res })); }

  async exit(): Promise<void> {
    const g = this.g, s = g.ship; if (this.busy || this.active || !s.landed) return; this.busy = true; this.locked = true; const fl = g.get('flight'), wasLocked = fl?.locked; if (fl) fl.locked = true; s.hatchTarget = 1; g.events.emit('hatch', true);
    try {
      await this.fade(0, 0.9); await this.tween(0.6); this.vel.set(0, 0, 0); this.gas = 1; this.dip = this.dipV = this.visOff = 0; this.pitch = -0.12; this.ladderPose(1); this.active = true; this.state = 'ladder'; this.lampAuto = this.g.get('story')?.step !== 'm9'; /* auf Triton gehört die Dunkelheit zur Szene */ g.setMode('eva'); if (s.hatch < 1) s.hatch = 1; g.pipeline.resetExposure = true; const f = this.fade(1, 1.3);
      let rung = 0; await this.tween(3.8, (k) => { const q = k * k * (3 - 2 * k); this.ladderPose(1 - q); const r = Math.floor(q * 6); if (r > rung) { rung = r; this.emitStep('ladder', r & 1 ? 'L' : 'R', 0.35, 'metal'); } }); await f;
      this.state = 'ground'; this.tilt = 0; const p = _v.copy(this.hatch.bottom).addScaledVector(this.hatch.out, 0.62).applyQuaternion(s.quat).add(s.pos); this.pos.copy(p); this.snap(); this.emitStep('land', 'L', 0.45); this.dipV = -0.5; g.events.emit('eva:exit'); await this.tween(0.35);
    } finally { this.locked = false; this.busy = false; if (fl && !wasLocked) fl.locked = false; }
  }
  /** k=1 oben, 0 = letzter Tritt über dem Boden; Gesicht zum Rumpf */
  private ladderPose(k: number) {
    const s = this.g.ship, h = this.hatch, d = _v.copy(h.top).sub(h.bottom).normalize(); _w.copy(h.bottom).addScaledVector(d, 0.28 + k * 1.25).addScaledVector(h.out, 0.42).applyQuaternion(s.quat).add(s.pos); this.pos.copy(_w); this.up.copy(this.pos).normalize(); this.fwd.copy(h.out).negate().applyQuaternion(s.quat); this.tangent(this.fwd); this.face.copy(this.fwd); this.gait.phase = ((0.28 + k * 1.25) / 0.3) % 1; this.tilt = 0.2; lookQuat(this.face, this.up, this.quat);
  }
  async enter(): Promise<void> {
    const g = this.g; if (this.busy || !this.active) return; this.busy = true; this.locked = true; try { await this.fade(0, 0.8); this.active = false; g.ship.hatchTarget = 0; g.events.emit('hatch', false); g.setMode('flight'); this.o2 = this.gas = 1; this.warned = 0; g.events.emit('eva:enter'); g.pipeline.resetExposure = true; await this.tween(0.5); await this.fade(1, 1.1); } finally { this.locked = false; this.busy = false; }
  }
  /** Sauerstoff aus: LOT holt den Anzug per Fernsteuerung zurück */
  async rescue(asked = false) { const g = this.g; if (this.busy) return; g.events.emit('eva:rescue'); this.locked = true; await this.fade(0, 2.2); if (g.ship.landed) { this.o2 = 0.1; this.locked = false; await this.enter(); g.get('ui')?.notify?.(L('LOT hat den Anzug zurück zum Schiff gesteuert. Sauerstoff aufgefüllt.', 'LOT steered the suit back to the ship. Oxygen refilled.'), asked ? 'info' : 'warn'); } else { /* Schiff steht nicht mehr am Boden: direkt an Bord */ this.locked = false; this.active = false; g.ship.hatchTarget = 0; this.o2 = this.gas = 1; this.warned = 0; g.setMode('flight'); g.pipeline.resetExposure = true; await this.fade(1, 1); } }
  /** Helmlampe von selbst im Schlagschatten luftleerer Welten, bei Nacht und in Höhlen; ein Tastendruck übernimmt bis zum nächsten Ausstieg */ lampAuto = true; private darkT = 0; private lampChk = 0; private dark = false;
  private autoLamp(dt: number) {
    if (!this.lampAuto || dt <= 0) return; if ((this.lampChk -= dt) < 0) { this.lampChk = 0.25; const g = this.g, raw = Math.max(1e-9, U.uSunRaw.value.g), open = Math.min(1, ...((g.get('sites')?.slots ?? []) as any[]).map((x) => (x.site?.ready ? x.site.indoor : 1))), sun = U.uSunColor.value.g > raw * 1e-4 && this.clearRay(this.eye, U.uSunDir.value, 60) > 59 ? U.uSunColor.value.g : 0; this.dark = (sun + U.uAmbSky.value.g * open) / raw < 0.0025; }
    this.darkT = clamp(this.darkT + (this.dark ? dt : -dt * 0.6), 0, 1.2); if (this.dark && this.darkT > 0.7 && !this.lamp) { this.lamp = true; this.g.events.emit('lights', true); } else if (this.darkT <= 0 && this.lamp) { this.lamp = false; this.g.events.emit('lights', false); }
  }
  /** Schnitt an die Leiter: Der Rückweg ist bekannt, niemand muss ihn zweimal gehen */
  async toLadder(): Promise<void> {
    const g = this.g, s = g.ship; if (this.busy || this.locked || !this.active || !s.landed) return; this.busy = this.locked = true; try { await this.fade(0, 0.6); this.goal?.res(false); this.goal = null; this.pos.copy(this.hatch.bottom).addScaledVector(this.hatch.out, 2.1).applyQuaternion(s.quat).add(s.pos); this.vel.set(0, 0, 0); this.drive = 0; this.state = 'ground'; this.fwd.copy(this.hatch.out).negate().applyQuaternion(s.quat); this.pitch = 0; this.pend.x = this.pend.y = 0; this.up.copy(this.pos).normalize(); this.tangent(this.fwd); this.face.copy(this.fwd); this.snap(); this.camInit = false; g.pipeline.resetExposure = true; g.events.emit('eva:ladder'); await this.tween(0.35); await this.fade(1, 0.8); } finally { this.locked = this.busy = false; }
  }
  /** genaueren Schiffskörper übernehmen (shipView) */ setShipBody(c: Collider) { this.cols.delete(this.shipCol); this.shipCol = c; }
  private leave() { this.active = false; for (const l of this.g.lamps) l.intensity = 0; this.pass.enabled = false; this.goal?.res(false); this.goal = null; if (this.prompting === 'own') this.g.get('ui')?.prompt?.('eva', null); }
  /** Modus wurde von außen gesetzt (Drehbuch, Tests): neben das Schiff stellen, falls noch keine Pose gesetzt ist */
  private arrive() { this.active = true; if (this.pos.distanceTo(this.g.ship.pos) > 5e4) { const s = this.g.ship; this.pos.copy(this.hatch.bottom).addScaledVector(this.hatch.out, 0.9).applyQuaternion(s.quat).add(s.pos); this.fwd.copy(this.hatch.out).applyQuaternion(s.quat); this.snap(); } this.camInit = false; }
  /** Figur absetzen. heading: 0 = Nord, im Uhrzeigersinn */
  setPose(p: Vector3, heading?: number) { const y = heading ?? this.yaw; this.pos.copy(p); this.up.copy(p).normalize(); this.yaw = y; this.vel.set(0, 0, 0); this.state = 'ground'; this.snap(); this.camInit = false; this.visOff = this.dip = this.dipV = 0; }
  /** Einmal-Animation; blockiert die Steuerung. Löst auf, wenn sie fertig ist. */
  async playClip(name: string): Promise<void> { const dur = this.g.get('astronaut')?.duration?.(name) ?? CLIP_T[name] ?? 1.5; const l = this.locked; this.locked = true; this.clip = name; await this.tween(dur); this.clip = null; this.locked = l; }
  /** Zum Ziel laufen (Drehbuch/Tests) */
  goTo(pos: Vector3, o: { run?: boolean; stop?: number } = {}): Promise<boolean> { this.goal?.res(false); return new Promise((res) => { this.goal = { pos: pos.clone(), run: !!o.run, stop: o.stop ?? 1.2, res, t: 0 }; }); }

  // ---------- Schleife ----------
  update(dt: number) {
    const g = this.g, s = g.ship; for (let i = 0; i < this.tweens.length; i++) { const t = this.tweens[i]; t.t += dt; const k = t.dur > 0 ? Math.min(1, t.t / t.dur) : 1; t.fn(k); if (k >= 1) { this.tweens.splice(i--, 1); t.res(); } }
    if (!g.get('shipView')) { const d = s.hatchTarget - s.hatch; s.hatch += Math.sign(d) * Math.min(Math.abs(d), dt / 4); }
    if (this.prompting !== 'interact') this.ownPrompt();
    if (g.mode !== 'eva') { this.pass.enabled = false; return; }
    this.grav = g.world.ref.mu / this.pos.lengthSq(); const inp = g.input, ctl = !this.locked && !this.busy && dt > 0;
    if (inp.pressed('view')) { this.view = this.view === 'first' ? 'third' : 'first'; this.camInit = false; g.events.emit('camera', this.view); } if (inp.pressed('lights')) { this.lamp = !this.lamp; this.lampAuto = false; g.events.emit('lights', this.lamp); } this.autoLamp(dt); if (inp.pressed('visor')) { this.visor = !this.visor; g.events.emit('visor', this.visor); }
    this.look(dt);
    if (dt > 0 && this.state !== 'ladder') { this.collectColliders(); const n = Math.max(1, Math.ceil(dt / 0.0125)), h = dt / n; this.steer(ctl, dt); for (let i = 0; i < n; i++) this.integrate(h); this.after(dt); }
    this.life(dt); const fig = g.get('astronaut'); if (fig?.ready) { if (dt > 0) { fig.animate(this, dt); fig.arms(this, dt); } } this.camera(dt);
  }
  private tangent(v: Vector3) { v.addScaledVector(this.up, -v.dot(this.up)); return v.lengthSq() > 1e-12 ? v.normalize() : v.copy(eastNorth(this.up, _e, _n).north); }
  private look(dt: number) {
    const L = this.g.input.look(), p = this.pend; if (dt > 0 && !this.goal) { p.x += L.x; p.y += L.y; }
    const k = 1 - Math.exp(-dt * 24), ax = p.x * k, ay = p.y * k; p.x -= ax; p.y -= ay; this.up.copy(this.pos).normalize(); this.tangent(this.fwd); this.fwd.applyQuaternion(_q.setFromAxisAngle(this.up, -ax)); this.pitch = clamp(this.pitch - ay, -1.35, 1.35); if (this.goal && dt > 0) { p.x = p.y = 0; this.pitch = damp(this.pitch, -0.04, 1.6, dt); } /* wer geführt wird, sieht nach vorn */
    const l = this.headLag; l.x = clamp(damp(l.x + ax * 0.55, 0, 6.5, dt), -0.16, 0.16); l.y = clamp(damp(l.y + ay * 0.55, 0, 6.5, dt), -0.12, 0.12);
  }

  // ---------- Bewegung ----------
  /** 0..1: Schwung auf dem Weg zu einem fernen Ziel */ drive = 0; private readonly wish = new Vector3(); private wantUp = 0; private wantDown = 0;
  /** Höchsttempo nach Schwerkraft: am Boden begrenzt durch Froude-Zahl und Standfestigkeit */
  static speeds(gr: number): [number, number] { return gr < MICRO ? [0.95, 1.5] : [clamp(1.25 + 0.28 * Math.sqrt(gr), 1.3, 1.85), clamp(2.35 + 0.42 * Math.sqrt(gr), 2.4, 3.6)]; }
  /** Absprunggeschwindigkeit im Raumanzug: Mond ≈ 0,45 m Höhe wie bei Apollo 16 */
  static jumpV(gr: number) { return gr < MICRO ? 0.42 + 0.3 * gr : 0.72 + 0.4 * Math.sqrt(gr); }
  static accel(gr: number) { return clamp(0.75 + 1.05 * gr, 0.8, 6.5); }
  private steer(ctl: boolean, dt: number) {
    const g = this.g, i = g.input; let x = 0, z = 0; this.wantRun = false; this.wantUp = this.wantDown = 0; const G = this.goal;
    if (G) { const d = _v.copy(G.pos).sub(this.pos); d.addScaledVector(this.up, -d.dot(this.up)); const l = d.length(); G.t += dt; if (l < G.stop) { this.goal = null; G.res(true); } else { d.divideScalar(l); const c = clamp(this.fwd.dot(d), -1, 1), sg = Math.sign(_w.crossVectors(d, this.fwd).dot(this.up)) || 1; this.fwd.applyQuaternion(_q.setFromAxisAngle(this.up, -sg * Math.min(Math.acos(c), 2.4 * dt))); z = c > 0.5 ? 1 : 0.15; this.wantRun = G.run && l > 5; if (l < 3) z *= 0.6; } }
    else if (ctl) { x = i.axis('left', 'right'); z = i.axis('back', 'forward'); this.wantRun = i.held('boost') > 0.3; this.wantUp = i.held('up'); this.wantDown = i.held('down'); if (i.pressed('up') && this.grounded && this.jumpT < 0 && this.recover < 0.25) this.jumpT = JUMP_WIND; }
    { /* Schwung: Wer eine Weile geradeaus auf ein fernes Ziel zugeht, kommt von selbst ins Laufen, der Anzug hilft mit; nah am Ziel wird es wieder ruhig */ const U = g.get('guide'), far = U?.has && z > 0.5 ? U.toward(this.fwd, true) * smoothstep(8, 18, U.dist) : 0; this.drive = damp(this.drive, far, far > this.drive ? 0.75 : 2.6, dt); if (this.drive > 0.45) this.wantRun = true; }
    const l = Math.hypot(x, z); if (l > 1) { x /= l; z /= l; } const rt = _r.crossVectors(this.fwd, this.up); this.wish.copy(this.fwd).multiplyScalar(z).addScaledVector(rt, x * 0.92); if (z < 0) this.wish.multiplyScalar(0.72);
  }
  /** Bodenhöhe über Bezugsradius: Gelände oder begehbares Mesh bis Stufenhöhe */
  private floorN = new Vector3(); private onMesh = false;
  private floorH(p: Vector3, reach: number): number {
    const t = this.g.terrain; let h = t ? t.heightAt(p) : 0; this.onMesh = false; if (this.near.length) { const r = p.length(); _ray.origin.copy(p).multiplyScalar((r + 0.95) / r); _ray.direction.copy(p).multiplyScalar(-1 / r); for (const e of this.near) { _lr.copy(_ray).applyMatrix4(e.inv); const hit = e.bvh.raycastFirst(_lr, DoubleSide, 0, (0.95 + reach) / e.scale); if (!hit) continue; const y = r + 0.95 - hit.distance * e.scale - this.g.world.ref.R; if (y > h && y < r - this.g.world.ref.R + STEP_UP + 0.02) { h = y; this.onMesh = true; this.floorSurface = e.c.surface ?? 'metal'; this.floorN.copy(hit.face!.normal).transformDirection(e.m); if (this.floorN.dot(_ray.direction) > 0) this.floorN.negate(); } } }
    if (!this.onMesh) this.floorSurface = this.surface; return h;
  }
  private snap() { this.up.copy(this.pos).normalize(); this.tangent(this.fwd); this.tangent(this.face); this.collectColliders(); const R = this.g.world.ref.R; this.pos.copy(this.up).multiplyScalar(R + this.floorH(this.pos, 3)); this.groundNormal(); lookQuat(this.face, this.up, this.quat); }
  private groundNormal() { const t = this.g.terrain; if (this.onMesh) this.normal.copy(this.floorN); else if (t) t.normalAt(this.pos, 0.45, this.normal); else this.normal.copy(this.up); }
  private integrate(h: number) {
    const g = this.g, R = g.world.ref.R, gr = this.grav, p = this.pos, v = this.vel, up = this.up.copy(p).normalize(); this.jet.set(0, 0, 0);
    const [walk, run0] = Eva.speeds(gr), micro = gr < MICRO, run = run0 * (1 + (micro ? 1.9 : 0.5) * this.drive); this.recover = Math.max(0, this.recover - h);
    if (this.grounded) {
      const n = this.normal, cosS = clamp(n.dot(up), 0.05, 1), tan = Math.sqrt(1 - cosS * cosS) / cosS; v.addScaledVector(up, -v.dot(up)); // waagerechter Anteil
      const down = _d.copy(n).addScaledVector(up, -cosS); if (down.lengthSq() > 1e-8) down.normalize(); const wl = this.wish.length(); const uphill = wl > 0.01 ? -this.wish.dot(down) / wl * tan : 0;
      const slope = uphill > 0 ? 1 - 0.8 * smoothstep(0.12, 0.72, uphill) : 1 - 0.25 * smoothstep(0.15, 0.7, -uphill); let target = (this.wantRun ? run : walk) * slope * (this.recover > 0 ? 0.35 : 1); if (micro) target *= 0.35 + 0.4 * this.drive;
      this.slideS = damp(this.slideS, tan > 0.78 ? 1 : tan < 0.66 ? 0 : this.slideS, 9, h); const slip = this.slideS;
      const dv = _w.copy(this.wish).multiplyScalar(target).sub(v), dl = dv.length(), a = Eva.accel(gr) * (micro ? 1.6 : 1) * (1 - 0.8 * slip) * (wl < 0.05 ? 1.15 : 1); if (dl > 1e-6) v.addScaledVector(dv, Math.min(1 - Math.exp(-7 * h), (a * h) / dl));
      if (slip > 0.01) v.addScaledVector(down, slip * gr * cosS * Math.max(0, tan - 0.5) * cosS * h); this.state = slip > 0.4 && v.length() > 0.35 ? 'slide' : 'ground';
      // Absprung: Hüpfen in Mikroschwerkraft, sonst Sprungtaste
      if (this.jumpT >= 0) { this.jumpT -= h; if (this.jumpT < 0) { this.takeoff(Eva.jumpV(gr), 'jump'); return; } } else if (micro && wl > 0.1 && this.recover <= 0) { this.hopT += h; if (this.hopT > HOP_CONTACT) { this.hopT = 0; const tv = (this.wantRun ? run : walk) * slope; v.lerp(_w.copy(this.wish).multiplyScalar(tv), 0.75); this.takeoff(this.wantRun ? 0.24 : 0.17, 'hop'); return; } }
      const sp = v.length(), before = p.length(); if (sp > 1e-4) { _p0.copy(p); p.addScaledVector(v, h); this.collide(); p.setLength(before); let hf = this.floorH(p, STEP_UP); const dy = R + hf - before, pred = (-n.dot(v) / cosS) * h;
        if (dy > Math.max(0.03, sp * h * 1.7) && !this.onMesh) { p.copy(_p0); const a2 = v.dot(down); if (a2 < 0) v.addScaledVector(down, -a2 * 1.02); hf = this.floorH(p, STEP_UP); p.setLength(R + hf); } // zu steil
        else if (dy < -STEP_UP) { p.setLength(before); this.vel.addScaledVector(up, Math.min(0, pred / h)); this.state = 'air'; this.airTime = 0; } else { p.setLength(R + hf); this.visOff = clamp(this.visOff - (dy - pred), -0.4, 0.4); } this.shore(p, v); }
      else { const hf = this.floorH(p, STEP_UP); if (before - R - hf > 0.05) this.state = 'air'; else p.setLength(R + hf); }
    } else {
      // Freier Flug: exakte Parabel, dazu Düsen und (Titan, Mars) Luftwiderstand
      this.airTime += h; const a = _w.copy(up).multiplyScalar(-gr), lim = micro ? 0.5 : 0.95, wl = this.wish.length(), usable = this.gas > 0.004 && !this.locked; const hAG = p.length() - R - this.lastFloor;
      if (this.wantUp > 0.3 && usable && this.airTime > 0.12) { this.jet.copy(up).multiplyScalar(lim).addScaledVector(this.wish, lim * 0.45); this.gas -= h / 4.5; }
      else { if (wl > 0.1 && usable) { const vh = _d.copy(v).addScaledVector(up, -v.dot(up)), tv = _s.copy(this.wish).multiplyScalar(this.wantRun ? run : walk).sub(vh); if (tv.length() > 0.12) { this.jet.addScaledVector(tv.normalize(), 0.24); this.gas -= h / 24; } } else if (micro && usable && this.airTime > 0.5) { const vh = _d.copy(v).addScaledVector(up, -v.dot(up)), l = vh.length(); if (l > 0.12) { this.jet.addScaledVector(vh, -0.3 / l); this.gas -= h / 24; } }
        if (this.wantDown > 0.3 && usable) { this.jet.addScaledVector(up, -lim); this.gas -= h / 9; } else if (micro && this.airTime > 1.1 && hAG > 0.35 && !this.locked) this.jet.addScaledVector(up, -0.14); } // Lageregelung drückt sanft zurück
      this.gas = Math.max(0, this.gas); a.add(this.jet); const at = g.atmos; if (at && at.body.id === g.world.ref.id) { const rho = (1.2 * at.density(g.world.ref.R > 0 ? Math.max(0, p.length() - R) : 0) * (at.body.atmo!.p0 / at.body.atmo!.t0)) / 352, sp = v.length(); a.addScaledVector(v, -Math.min(4, (0.5 * rho * 0.7 * sp) / 180)); }
      p.addScaledVector(v, h).addScaledVector(a, 0.5 * h * h); v.addScaledVector(a, h); this.collide(); const hf = this.floorH(p, 0.04); this.lastFloor = hf; if (p.length() - R <= hf) { p.setLength(R + hf); this.land(); }
      if (this.gas < 1 && this.jet.lengthSq() < 0.03) this.gas = Math.min(1, this.gas + h / 30);
    }
    if (this.grounded && this.gas < 1) this.gas = Math.min(1, this.gas + h / 7);
  }
  private lastFloor = 0;
  /** Nicht tiefer als knietief in Methan waten */
  private shore(p: Vector3, v: Vector3) { const sea = this.g.terrain?.field.seaLevel; if (sea === undefined) return; const d = sea - (p.length() - this.g.world.ref.R); if (d < 0.32) return; const n = _d.copy(this.normal).addScaledVector(this.up, -this.normal.dot(this.up)); if (n.lengthSq() > 1e-8) { n.normalize(); const out = v.dot(n); if (out > 0) v.addScaledVector(n, -out); p.copy(_p0); } }
  private takeoff(vz: number, kind: 'jump' | 'hop') { const s = this.normal.dot(this.vel) / Math.max(0.3, this.normal.dot(this.up)); this.vel.addScaledVector(this.up, vz - Math.min(0, s) * 0.6 - Math.max(0, s) * 0.6); this.state = 'air'; this.airTime = 0; this.jumpT = -1; this.dipV += 0.25; this.hopAir = (2 * vz) / this.grav; this.lastFloor = this.pos.length() - this.g.world.ref.R; this.pos.addScaledVector(this.up, 0.002); if (kind === 'hop') this.stepSide = this.stepSide === 'L' ? 'R' : 'L'; this.emitStep(kind, this.stepSide, kind === 'jump' ? 0.7 : 0.25); }
  private land() {
    this.groundNormal(); const n = this.normal, vn = Math.max(0, -this.vel.dot(n)), vt = this.vel.addScaledVector(n, vn); this.state = 'ground'; const hard = saturate(vn / 6), air = this.airTime; this.airTime = 0; this.hopT = 0; vt.addScaledVector(this.up, -vt.dot(this.up)); vt.multiplyScalar(1 - 0.35 * smoothstep(1.2, 5, vn)); this.dipV -= Math.min(2.6, vn * 0.85); if (vn > 3.4) this.recover = Math.min(1.1, 0.12 * vn); if (air < 0.09 && vn < 0.3) return;
    this.emitStep('land', 'R', saturate(0.18 + vn / 4)); if (air > 0.5 || vn > 0.6) this.emitStep('land', 'L', saturate(0.12 + vn / 5)); if (hard > 0.95) { this.g.pipeline.hurt = Math.min(1, this.g.pipeline.hurt + 0.5 + (vn - 5.7) * 0.05); this.g.events.emit('eva:hardland', { v: vn }); }
  }
  /** Gangbild, Ablösen an Kuppen, Körperrichtung, Federung */
  private after(dt: number) {
    const g = this.g, v = this.vel, up = this.up.copy(this.pos).normalize(), G = this.gait, gr = this.grav; this.tangent(this.fwd); this.tangent(this.face);
    const vh = _w.copy(v).addScaledVector(up, -v.dot(up)), sp = vh.length(); G.speed = sp; this.accel.lerp(_v.copy(v).sub(this.prevVel).divideScalar(Math.max(dt, 1e-4)), 1 - Math.exp(-8 * dt)); this.prevVel.copy(v);
    if (this.grounded) {
      this.groundNormal(); // Kuppe: fällt das Gelände schneller als eine Wurfparabel, hebt man ab
      const vs = -this.normal.dot(vh) / Math.max(0.2, this.normal.dot(up)), tau = 0.3; if (sp > 1.2 && gr >= MICRO && !this.onMesh && g.terrain) { _v.copy(this.pos).addScaledVector(vh, tau); const drop = g.terrain.heightAt(_v) - (this.pos.length() - g.world.ref.R); if (vs * tau - 0.5 * gr * tau * tau - drop > 0.1) this.airborneCheck += dt; else this.airborneCheck = 0; if (this.airborneCheck > 0.03) { this.airborneCheck = 0; v.addScaledVector(up, vs); this.state = 'air'; this.airTime = 0; this.lastFloor = this.pos.length() - g.world.ref.R; } }
    }
    // Schrittfolge: Zyklusdauer folgt der Froude-Ähnlichkeit (∝ √g), Schrittlänge wächst mit dem Tempo
    const fr = (sp * sp) / (Math.max(gr, 0.05) * 0.92), lope = gr < MICRO || fr > (G.lope > 0.5 ? 0.72 : 0.98) ? 1 : 0; G.lope = damp(G.lope, lope, 7, dt); /* Umschlag mit Hysterese, damit sich die Clips nicht dauerhaft mischen */ G.right = 0.5 + (LOPE_RIGHT - 0.5) * G.lope; G.move = damp(G.move, this.grounded ? smoothstep(0.08, 0.6, sp) : 0, 9, dt);
    if (gr >= MICRO) {
      const rw = 0.714 * Math.pow(clamp(sp, 0.25, 4) / 1.45, 0.62), rl = 0.682 * Math.sqrt(gr / 1.62) * Math.pow(clamp(sp, 0.6, 4) / 1.7, 0.38); G.rate = this.grounded && sp > 0.08 ? rw + (rl - rw) * G.lope : 0; if (G.rate > 0) G.stride = sp / G.rate; const tAir = G.rate > 0 ? (1 - LOPE_UP) / G.rate : 0; G.rise = damp(G.rise, Math.min(0.2, (gr * tAir * tAir) / 8), 8, dt); if (this.state === 'slide') G.rate *= 0.25;
      if (G.rate > 0) { const a = G.phase; G.phase += G.rate * dt; const full = G.phase >= 1, right = a < G.right && G.phase >= G.right; if (full) G.phase -= 1; if (full || right) { this.stepSide = right ? 'R' : 'L'; this.emitStep(G.lope > 0.5 ? 'lope' : 'walk', this.stepSide, saturate(0.16 + sp * 0.16 + gr * 0.03 + (full && G.lope > 0.5 ? 0.12 : 0))); } }
    } else { G.rate = 0; G.rise = 0; G.phase = this.grounded ? (this.hopT > 0 ? (0.8125 + 0.359 * (this.hopT / HOP_CONTACT)) % 1 : 0.0) : 0.172 + 0.64 * saturate(this.airTime / Math.max(0.6, this.hopAir)); }
    if (this.state === 'slide' && Math.random() < dt * 5) this.emitStep('scuff', this.stepSide, 0.3);
    // Rumpf dreht in Laufrichtung; rückwärts bleibt er dem Blick zugewandt
    const want = _v.copy(this.fwd), back = sp > 0.25 && vh.dot(this.fwd) < -0.35 * sp && this.view === 'first'; if (sp > 0.25 && this.grounded) want.copy(vh).multiplyScalar(back ? -1 : 1).normalize(); let ang = Math.atan2(_d.crossVectors(this.face, want).dot(up), this.face.dot(want)); const la = Math.atan2(_d.crossVectors(this.face, this.fwd).dot(up), this.face.dot(this.fwd));
    if (sp <= 0.25) { if (this.view === 'third' || this.locked) ang = 0; /* im Stand frei um die Figur blicken */ else if (Math.abs(la) < 0.5 && Math.abs(this.turn) < 0.05) ang = 0; } const w = clamp(ang * 5, sp > 0.25 ? -3.6 : -1.9, sp > 0.25 ? 3.6 : 1.9) * (this.grounded ? 1 : 0.35); this.turn = damp(this.turn, w, 11, dt); this.face.applyQuaternion(_q.setFromAxisAngle(up, this.turn * dt)); this.tangent(this.face); lookQuat(this.face, up, this.quat); this.backward = back;
    this.dipV += (-this.dip * 95 - this.dipV * 13.5) * Math.min(dt, 0.03); this.dip = clamp(this.dip + this.dipV * Math.min(dt, 0.03), -0.32, 0.08); this.visOff = damp(this.visOff, 0, 11, dt);
  }
  backward = false;
  private emitStep(kind: StepKind, foot: 'L' | 'R', power: number, surface?: Surface) {
    const e = this.ev, s = foot === 'L' ? -1 : 1; e.kind = kind; e.foot = foot; e.power = power; e.surface = surface ?? this.floorSurface; e.dir.copy(this.face); e.normal.copy(this.normal); e.vel.copy(this.vel); _r.crossVectors(this.face, this.up); const lead = kind === 'walk' || kind === 'lope' ? (this.backward ? -1 : 1) * Math.min(0.34, 0.2 * this.gait.speed) : 0.02; e.pos.copy(this.pos).addScaledVector(_r, s * (kind === 'lope' ? 0.095 : 0.125)).addScaledVector(this.face, lead); if (this.footAt && kind !== 'ladder') this.footAt(foot, e.pos); this.g.events.emit('step', e);
  }
  /** Figur liefert den echten Fußpunkt, sobald sie geladen ist */ footAt: ((foot: 'L' | 'R', out: Vector3) => void) | null = null;

  // ---------- Kollision ----------
  private collectColliders() {
    this.near.length = 0; if (this.g.ship.landed) this.checkCol(this.shipCol, true); for (const c of this.colliders) this.checkCol(c, false); if (this.cols.size > this.colliders.size + 1) for (const c of this.cols.keys()) if (c !== this.shipCol && !this.colliders.has(c)) this.cols.delete(c);
  }
  private checkCol(c: Collider, ship: boolean) {
    let e = this.cols.get(c); const o = c.origin, ref = this.g.world.ref.id;
    if (!e || e.ox !== o.x || e.oy !== o.y || e.oz !== o.z || e.ref !== ref || ship) {
      const geo = c.mesh.geometry as BufferGeometry & { boundsTree?: MeshBVH }; if (!e) { const bvh = geo.boundsTree ?? (geo.boundsTree = new MeshBVH(geo)); e = { c, bvh, m: new Matrix4(), inv: new Matrix4(), ox: 0, oy: 0, oz: 0, scale: 1, center: new Vector3(), radius: 0, ref, live: false }; this.cols.set(c, e); }
      if (ship) e.m.compose(this.g.ship.pos, this.g.ship.quat, _one); else { let root: Object3D = c.mesh; while (root.parent && root.parent !== this.g.scene && root.parent.type !== 'Scene') root = root.parent; c.mesh.updateWorldMatrix(true, false); e.m.copy(c.mesh.matrixWorld); const q = e.m.elements; q[12] += o.x - root.position.x; q[13] += o.y - root.position.y; q[14] += o.z - root.position.z; }
      e.inv.copy(e.m).invert(); e.scale = e.m.getMaxScaleOnAxis(); if (!geo.boundingSphere) geo.computeBoundingSphere(); e.center.copy(geo.boundingSphere!.center).applyMatrix4(e.m); e.radius = geo.boundingSphere!.radius * e.scale; e.ox = o.x; e.oy = o.y; e.oz = o.z; e.ref = ref;
    }
    if (e.center.distanceTo(this.pos) < e.radius + 3) this.near.push(e);
  }
  /** Kapsel aus Hindernissen schieben und Geschwindigkeit an der Wand abgleiten lassen */
  private collide() {
    this.g.get('rocks')?.push?.(this.pos, this.vel, this.up, RAD); if (!this.near.length) return; const p = this.pos, up = this.up;
    for (const e of this.near) {
      const r = RAD / e.scale; _seg.start.copy(p).addScaledVector(up, STEP_UP + RAD).applyMatrix4(e.inv); _seg.end.copy(p).addScaledVector(up, HEIGHT - RAD).applyMatrix4(e.inv); _s.copy(_seg.start); _box.makeEmpty().expandByPoint(_seg.start).expandByPoint(_seg.end); _box.min.addScalar(-r); _box.max.addScalar(r);
      e.bvh.shapecast({ intersectsBounds: (b) => b.intersectsBox(_box), intersectsTriangle: (tri) => { const d = tri.closestPointToSegment(_seg, _t1, _t2); if (d < r) { const dir = _t2.sub(_t1); if (d < 1e-6) tri.getNormal(dir); else dir.divideScalar(d); _seg.start.addScaledVector(dir, r - d); _seg.end.addScaledVector(dir, r - d); } return false; } });
      const push = _d.copy(_seg.start).applyMatrix4(e.m).sub(_v.copy(_s).applyMatrix4(e.m)); const l = push.length(); if (l < 1e-5) continue; if (this.grounded) push.addScaledVector(up, -push.dot(up)); p.add(push); push.divideScalar(l); const vn = this.vel.dot(push); if (vn < 0) this.vel.addScaledVector(push, -vn);
    }
  }
  /** freie Strecke von a in Richtung d (für Kameraarm) */
  clearRay(a: Vector3, d: Vector3, max: number): number { let m = max; for (const e of this.near) { _lr.origin.copy(a); _lr.direction.copy(d); _lr.applyMatrix4(e.inv); const hit = e.bvh.raycastFirst(_lr, DoubleSide, 0, m / e.scale); if (hit) m = Math.min(m, hit.distance * e.scale); } return m; }

  // ---------- Versorgung ----------
  private life(dt: number) {
    const g = this.g, effort = saturate(this.gait.speed / 3.2) * (this.grounded ? 1 : 0.3); this.exertion = damp(this.exertion, effort, effort > this.exertion ? 0.12 : 0.06, dt); this.breath += dt * (0.23 + 0.32 * this.exertion); g.pipeline.hurt = damp(g.pipeline.hurt, 0, 0.9, dt);
    if (this.stranded()) { if (!this.toldRecall && this.grounded) { this.toldRecall = true; g.get('ui')?.notify?.(L('Kein Weg zurück? F  halten: LOT steuert den Anzug zum Schiff.', 'No way back? F  hold: LOT steers the suit to the ship.')); } } else this.toldRecall = false;
    const near = g.ship.landed && this.pos.distanceTo(this.hatchPos()) < 3.2; if (near) this.o2 = Math.min(1, this.o2 + dt / 12); else if (!this.locked) this.o2 = Math.max(0, this.o2 - (dt / O2_SECONDS) * (0.8 + 0.5 * this.exertion));
    const lv = this.o2 < 0.05 ? 3 : this.o2 < 0.12 ? 2 : this.o2 < 0.25 ? 1 : 0; if (lv > this.warned) { this.warned = lv; g.events.emit('eva:o2', { level: lv, o2: this.o2 }); g.get('ui')?.notify?.(['', L('Sauerstoff unter 25 %. Rückweg zum Schiff einplanen.', 'Oxygen below 25%. Plan your way back to the ship.'), L('Sauerstoff 12 %. Zurück zum Schiff.', 'Oxygen at 12%. Back to the ship.'), g.crew?.members.some((m) => !m.me && !m.lost && !!m.body && !m.body.dive && m.body.pos.distanceTo(this.pos) < 200) ? L('Die Luft ist fast leer. Die anderen können dir welche geben.', 'Almost out of air. The others can give you some of theirs.') : L('Sauerstoff kritisch. LOT bereitet die Rückholung vor.', 'Oxygen critical. LOT is preparing to bring you back.')][lv], 'warn'); } else if (lv < this.warned && this.o2 > 0.4) this.warned = 0; if (this.o2 <= 0 && !this.busy && !this.locked && !g.crew?.help.fall()) void this.rescue();
  }
  private ownPrompt() { const g = this.g, ui = g.get('ui'); if (g.get('interact')?.add) { this.registerInteract(); return; } this.prompting = 'own'; const out = this.canExit(), inn = g.mode === 'eva' && this.active && !this.busy && !this.locked && g.ship.landed && this.pos.distanceTo(this.hatchPos()) < 2.6; ui?.prompt?.('eva', out ? L('Aussteigen', 'Step outside') : inn ? L('Einsteigen', 'Climb aboard') : null, { key: 'F' }); if (g.input.pressed('interact')) { if (out) void this.exit(); else if (inn) void this.enter(); } }

  // ---------- Kamera ----------
  /** Kopfversatz aus dem Gangbild: Standphase federt, Flugphase ist eine echte Parabel */
  bobY() { const G = this.gait, q = G.phase, walk = -0.02 * Math.cos(q * 4 * Math.PI), f = (q - LOPE_UP) / (1 - LOPE_UP), lope = q < LOPE_UP ? -(0.03 + 0.012 * G.speed) * Math.sin((Math.PI * q) / LOPE_UP) : 4 * G.rise * f * (1 - f); return this.grav < MICRO ? 0 : G.move * (walk + (lope - walk) * G.lope); }
  private camera(dt: number) {
    const g = this.g, v = g.view, up = this.up, G = this.gait; v.fov = g.settings.fov; const third = this.view === 'third'; const rt = _r.crossVectors(this.fwd, up).normalize(); const dir = _f.copy(this.fwd).multiplyScalar(Math.cos(this.pitch)).addScaledVector(up, Math.sin(this.pitch));
    const ast = g.get('astronaut'), fig = ast?.ready ? ast : null; const sway = fig ? fig.headDelta.x / 0.022 : Math.sin(G.phase * 2 * Math.PI) * G.move, bob = this.bobY(); const br = Math.sin(this.breath * 2 * Math.PI);
    let y = EYE + this.visOff + this.dip * (fig ? 0.35 : 1) + bob + br * 0.0035 + (this.jumpT >= 0 ? -0.05 : 0), fx = 0; if (fig) { const d = fig.headDelta; y += d.y - bob * fig.gaitWeight; fx = d.z; } // Kopfbahn aus der Animation ersetzt die gerechnete
    // Augpunkt sitzt vor dem Halsgelenk
    this.eye.copy(this.pos).addScaledVector(up, y - 0.1 + 0.1 * Math.cos(this.pitch) + 0.08 * Math.sin(this.pitch)).addScaledVector(this.fwd, 0.08 * Math.cos(this.pitch) - 0.1 * Math.sin(this.pitch) + 0.03 + fx).addScaledVector(rt, sway * 0.022);
    if (this.lie > 0) this.eye.addScaledVector(up, -(fig ? 0.42 : 1.2) * this.lie).addScaledVector(this.face, -1.15 * this.lie); /* der Kopf liegt hinter den Füßen */
    this.pass.enabled = !third; this.pass.update(dt);
    if (!third) { v.near = 0.05; v.pos.copy(this.eye); const roll = clamp(sway, -2, 2) * 0.004 + clamp(this.accel.dot(rt) * -0.0035, -0.02, 0.02); lookQuat(dir, _u2.copy(up).addScaledVector(rt, roll), v.quat); v.focusOn = false; this.camInit = false; }
    else {
      v.near = 0.12; this.boom = clamp(this.boom * (1 + g.input.wheel * 0.1), 1.5, 9); const tgt = _t3.copy(this.pos).addScaledVector(up, 1.92 + this.visOff * 0.6 + this.dip * 0.5); if (!this.camInit || this.camPos.distanceToSquared(tgt) > 100) { this.camPos.copy(tgt); this.camInit = true; this.boomCur = this.boom; } else { // Feder folgt der Figur, in der Senkrechten weicher
        const d = _v.copy(tgt).sub(this.camPos), dv = d.dot(up); d.addScaledVector(up, -dv); const sp = this.vel.length(), kh = 9 + sp * 0.8; this.camPos.addScaledVector(d, 1 - Math.exp(-kh * dt)).addScaledVector(up, dv * (1 - Math.exp(-6 * dt))); }
      const off = 0.6 * smoothstep(8, 2.5, this.boom), base = _s.copy(this.camPos).addScaledVector(rt, off); const back = _d.copy(dir).negate(); let max = this.clearRay(base, back, this.boom + 0.3) - 0.3; const t = g.terrain, R = g.world.ref.R; if (t) for (let i = 1; i <= 4; i++) { const l = (this.boom * i) / 4; if (l > max) break; _v.copy(base).addScaledVector(back, l); if (t.altitude(_v) < 0.28) { const l0 = (this.boom * (i - 1)) / 4; max = Math.min(max, l0 + (l - l0) * 0.4); break; } } void R;
      max = Math.max(0.7, max); this.boomCur = max < this.boomCur ? damp(this.boomCur, max, 18, dt) : damp(this.boomCur, max, 3, dt); v.pos.copy(base).addScaledVector(back, this.boomCur); if (t) { const h = t.altitude(v.pos); if (h < 0.3) v.pos.addScaledVector(up, 0.3 - h); }
      lookQuat(_v.copy(base).addScaledVector(dir, 6).sub(v.pos), up, v.quat); v.focus.copy(this.pos).addScaledVector(up, 0.8).addScaledVector(dir, 2.2); v.focusOn = true;
    }
  }
  /** Weltpunkte der Lampen: von der Figur, sonst seitlich am Helm */
  late(dt: number) {
    const g = this.g; if (g.mode !== 'eva') return; const on = this.lamp ? 1 : 0; this.lampFlick = damp(this.lampFlick, on, on ? 14 : 22, dt);
    const E = Math.max(1e-6, U.uSunRaw.value.r), I = 3.4 * Math.pow(E / 10, 0.72) * this.lampFlick, up = this.up, rt = _r.crossVectors(this.fwd, up).normalize(), dir = _f.copy(this.fwd).multiplyScalar(Math.cos(this.pitch)).addScaledVector(up, Math.sin(this.pitch));
    for (let i = 0; i < 2; i++) { const l = g.lamps[i], s = i ? 1 : -1; if (I < 1e-7) { l.intensity = 0; continue; } l.color.setRGB(1, 0.955, 0.88); l.angle = 0.52; l.penumbra = 0.75; l.decay = 2; l.distance = 0; l.intensity = I; _v.copy(this.eye).addScaledVector(rt, s * 0.16).addScaledVector(up, 0.09).addScaledVector(dir, 0.1); g.world.place(l, _v); l.target.position.copy(l.position).addScaledVector(dir, 5).addScaledVector(rt, s * 0.35).addScaledVector(up, -0.25); l.updateMatrixWorld(); l.target.updateMatrixWorld(); }
  }
  /** 0..1 Atemzug (für Beschlag und Ton) */ get breathPhase() { return this.breath % 1; }
}
/** Ausholzeit vor dem Absprung */ export const JUMP_WINDUP = JUMP_WIND;
const CLIP_T: Record<string, number> = { interact: 1.8, kneel_scan: 4, look_down: 2.5, look_up: 3, climb_ladder: 3, idle: 2 };

/** Vereinfachter Schiffskörper für Kollision: Rumpf, Triebwerksblock, vier Beine mit Tellern, Leiter (Maße aus tools/ship/hull.py) */
function shipProxy(): Mesh {
  const parts: BufferGeometry[] = [], box = (x: number, y: number, z: number, w: number, h: number, d: number) => { const b = new BoxGeometry(w, h, d); b.translate(x, y, z); parts.push(b); };
  const rod = (a: Vector3, b: Vector3, r: number) => { const l = a.distanceTo(b), c = new CylinderGeometry(r, r, l, 8), q = new Quaternion().setFromUnitVectors(new Vector3(0, 1, 0), b.clone().sub(a).normalize()); c.applyQuaternion(q); c.translate((a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2); parts.push(c); };
  box(0, 0.35, -6.9, 2.6, 2.1, 3.4); box(0, 0.35, 0, 4.9, 2.5, 10.6); box(0, 0.3, 6.9, 5.6, 2.2, 3.6);
  for (const s of [-1, 1]) { const V = (x: number, y: number, z: number) => new Vector3(x * s, y, z); rod(V(1.6, -0.9, -5.15), V(2.72, -2.78, -5.45), 0.16); rod(V(2.14, -0.9, 5.25), V(3.72, -2.78, 5.7), 0.18); for (const f of [V(2.72, -2.9, -5.45), V(3.72, -2.9, 5.7)]) { const c = new CylinderGeometry(0.42, 0.5, 0.2, 12); c.translate(f.x, f.y, f.z); parts.push(c); } }
  box(-3.0, -1.7, -3.26, 0.16, 2.4, 0.5);
  let nv = 0, ni = 0; for (const p of parts) { nv += p.attributes.position.count; ni += p.index!.count; } const P = new Float32Array(nv * 3), I = new Uint32Array(ni); let v = 0, k = 0; for (const p of parts) { P.set(p.attributes.position.array as Float32Array, v * 3); const ix = p.index!; for (let j = 0; j < ix.count; j++) I[k++] = ix.getX(j) + v; v += p.attributes.position.count; p.dispose(); }
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(P, 3)); g.setIndex(new BufferAttribute(I, 1)); return new Mesh(g);
}
const _one = new Vector3(1, 1, 1), _e = new Vector3(), _n = new Vector3(), _v = new Vector3(), _w = new Vector3(), _d = new Vector3(), _s = new Vector3(), _r = new Vector3(), _f = new Vector3(), _p0 = new Vector3(), _u2 = new Vector3(), _t1 = new Vector3(), _t2 = new Vector3(), _t3 = new Vector3(), _hp = new Vector3(), _q = new Quaternion(), _ray = new Ray(), _lr = new Ray(), _seg = new Line3(), _box = new Box3();
const _rc = new Vector3();
