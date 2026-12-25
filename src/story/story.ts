import { Quaternion, Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game';
import { BODIES, BODY } from '../world/bodies'; import { JD_START } from '../world/world'; import { PLACE } from '../world/places';
import { clearSave, loadSave, storeSave } from '../core/settings'; import { clamp, damp, latLonToDir, lookQuat } from '../core/math';
import { Radio } from './radio'; import { Barks } from './barks'; import { CANCEL, Ctx, inText, Goal, PosFn, SiteRef } from './ctx'; import { MISSIONS } from './missions'; import { addPois } from './poi'; import { Bot } from './autoplay'; import type { Prop } from './prop'; import { schuerferBack } from './schuerfer'; import { Carry } from './carry'; import { FreeRoam } from './free'; import { L, dec } from '../core/i18n'; import { CREW, CrewCtx } from './crew'; import { Bord } from './crew/bord'; import { roam } from './crew/frei';
export interface Stage { id: string; /** Etappe, bei der nach Laden wieder eingestiegen wird; false = kein eigener Speicherpunkt */ save?: string | false; /** Etappe spielt hier: wer wegfliegt, bekommt den Rückweg angezeigt */ at?: { body: string; place?: string }; /** Kennung des Postens, der in dieser Etappe aufgestellt wird: Spielstände dahinter bekommen ihn geschenkt */ built?: string; run(c: Ctx): Promise<void> }
export interface Mission { id: string; title: string; place?: string; stages: Stage[] }
export interface Save { v: 1; step: string; stage?: string; title: string; date: string; done: boolean; flags: Record<string, any>; log: string[]; scanned: string[]; heard: string[]; jd: number; playTime: number; receiver: boolean; ship: { ref: string; pos: number[]; quat: number[]; fuel: number; gear: number; landed: boolean; lights: boolean } }
/** Tag für die Anzeige des Spielstands; ein unmögliches Datum darf das Speichern nicht verhindern */ const day = (d: Date) => (Number.isFinite(d.getTime()) ? d.toISOString().slice(0, 10) : '');
const FREE = () => L('Freies Erkunden', 'Free exploration');
interface Waiter { check: () => unknown; res: (v: boolean) => void; rej: (e: unknown) => void; token: number; left: number }
const GROUP: Record<string, number> = { moon: 0, earth: 0, jupiter: 4, io: 4, ganymede: 4, callisto: 4, europa: 5, saturn: 6, uranus: 8, neptune: 9, pluto: 99, charon: 99 };
/** Handlung: führt die Missionen als abbrechbare async-Abläufe in Spielzeit, speichert an jeder Etappe, fängt Unfälle ab. */
export class Story implements GameSystem {
  name = 'story'; readonly radio: Radio; readonly barks: Barks; flags: Record<string, any> = {}; mission: Mission | null = null; stage: Stage | null = null; /** Handlung abgeschlossen */ done = false; running = false; goal: Goal = { kind: 'wait' }; nav: { body: string; place?: string } | null = null; /** Mannschaft: so lange (s) muss die nächste Reise dauern, damit Gespräch und Fund hineinpassen */ trip: (() => number) | null = null; landTarget: PosFn | null = null; /** Mannschaft: der Ort dazu, für alle gleich, gleich was einer gerade zu tun hat */ landPlace: string | null = null; cine = false; choosing = false; /** Unfallsequenz läuft */ recovering = false; playTime = 0; dt = 0; token = 0; readonly errors: string[] = []; readonly debug: { autoplay: (o?: any) => Promise<any>; bot: Bot | null };
  /** getragene und bleibend abgestellte Dinge */ readonly carry: Carry; readonly roam: FreeRoam; /** Einzelstücke der laufenden Etappe (ctx.prop) */ readonly props = new Set<Prop>();
  private waiters: Waiter[] = []; private sites = new Map<string, SiteRef>(); private objT: any = null; private objH: any = null; private objShown = ''; private objAcc = 0; private lookPos: PosFn | null = null; private lookW = 0; private lookWant = 0; private lookFov = 1; private lastDir = new Vector3(0, 0, -1); private lastShip: Save['ship'] | null = null;
  /** Zählung, Kurswünsche, Schritt halten: nur im gemeinsamen Spiel */ private bord_: Bord | null = null; get bord(): Bord { return (this.bord_ ??= new Bord(this)); }
  constructor(readonly g: Game) { this.radio = new Radio(g); this.barks = new Barks(g, this); this.carry = new Carry(g); this.roam = new FreeRoam(g, this); this.debug = { bot: null, autoplay: (o) => (this.debug.bot = new Bot(g, this)).run(o) }; }
  init() {
    const g = this.g, e = g.events; addPois(g); this.barks.init(); this.roam.init();
    e.on('travel', (t) => this.travel(t)); e.on('crash', (p) => void this.crash(p?.v ?? 0)); e.on('autoland', (on) => { const f = g.get('flight'); if (on && f?.auto && !f.auto.target) { const t = this.landTarget?.(); if (t) f.auto.target = t.clone(); } }); e.on('cruiseEnd', () => this.autosave()); e.on('eva:enter', () => this.autosave()); e.on('log', () => this.autosave()); addEventListener('pagehide', () => this.autosave());
  }
  get step() { return this.done ? 'free' : this.mission?.id ?? null; }
  /** Index der laufenden Hauptmission */ get index() { return this.done ? 99 : this.mission ? MISSIONS.indexOf(this.mission) : 0; }

  // ---------- Start, Laden, Speichern ----------
  private titleOf(s: { step: string; done: boolean; title?: string }) { return s.done ? FREE() : MISSIONS.find((m) => m.id === s.step)?.title ?? s.title ?? ''; }
  hasSave(): { step: string; title: string; date: string; done: boolean; playTime: number } | null { const s = this.g.crew ? null : loadSave<Save>(); return s?.v === 1 && (s.done || MISSIONS.some((m) => m.id === s.step)) ? { step: s.step, title: this.titleOf(s) /* nie der gespeicherte Text: er steht in der Sprache von damals */, date: s.date, done: s.done, playTime: s.playTime } : null; }
  async newGame() { if (!this.g.crew) clearSave(); this.reset(); this.flags = {}; this.done = false; this.playTime = 0; const g = this.g, w = g.world, s = g.ship, log = g.get('log'); log?.restore?.([]); g.get('scan')?.done.clear(); this.radio.heard.clear(); w.jd = JD_START; w.update(0); if (w.ref.id !== 'earth') g.setRef('earth'); w.update(0); orbitStart(g); s.fuel = 0.92; s.gear = s.gearTarget = 0; s.landed = s.lights = s.decoupled = false; this.cue('new_game'); g.setMode('flight'); void this.play('m0'); }
  /** from: Spielstand der Mannschaft (crew/card.ts); allein gilt der eigene */
  async continueGame(from?: Save | null) {
    const d = this.g.crew ? from : loadSave<Save>(); if (!d || d.v !== 1) return this.newGame(); this.reset(); const g = this.g, w = g.world, s = g.ship; g.pipeline.fade = 0; this.flags = d.flags ?? {}; schuerferBack(g, this.flags.machines); this.done = d.done; this.playTime = d.playTime ?? 0; g.get('log')?.restore?.(d.log ?? []); const sc = g.get('scan'); if (sc) { sc.done.clear(); for (const i of d.scanned ?? []) sc.done.add(i); } this.radio.heard.clear(); for (const h of d.heard ?? []) this.radio.heard.add(h); g.get('receiver')?.toggle?.(!!d.receiver);
    w.jd = d.jd; w.update(0); if (w.ref.id !== d.ship.ref) g.setRef(d.ship.ref); w.update(0); const q = d.ship; s.pos.fromArray(q.pos); s.quat.fromArray(q.quat); s.vel.set(0, 0, 0); s.rate.set(0, 0, 0); s.fuel = Math.max(0.3, q.fuel); s.gear = s.gearTarget = q.gear > 0.5 ? 1 : 0; s.landed = q.landed; s.lights = q.lights; s.decoupled = false; g.setMode('flight'); g.pipeline.resetExposure = true; this.recovering = true;
    const wait = w.ref.landable && s.pos.length() < w.ref.R * 1.05; await this.sys(() => !wait || g.surfaceReady, 25); await this.sysDelay(0.4); this.recovering = false; if (this.done || d.step !== 'm0' || (d.stage && d.stage !== 'boot')) void this.fade(1, 1.4) /* der Anfang blendet selbst auf */; if (this.done) this.free(); else void this.play(d.step, d.stage);
  }
  /** Speichern und zurück zum Titel: ein Neuladen räumt jeden Zustand sicher ab */
  quitToMenu() { this.autosave(); if (this.g.crew) { this.g.crew.leave(); return; } location.reload(); }
  private snapShip(): Save['ship'] | null { const g = this.g, s = g.ship; if (g.mode === 'cruise' || this.recovering) return this.lastShip; return (this.lastShip = { ref: g.world.ref.id, pos: s.pos.toArray(), quat: s.quat.toArray(), fuel: s.fuel, gear: s.gear, landed: s.landed, lights: s.lights }); }
  autosave() { if (this.mission && this.running) this.save(this.saveStage); else if (this.done) this.save(); }
  private saveStage?: string;
  save(stage: string | undefined = this.done ? undefined : this.saveStage) { if (stage) this.saveStage = stage; const g = this.g, ship = this.snapShip(); if (!ship) return; const st = this.done ? FREE() : this.mission?.title ?? ''; const d: Save = { v: 1, step: this.step ?? 'm0', stage, title: st, date: day(g.world.date()), done: this.done, flags: this.flags, log: g.get('log')?.list?.() ?? [], scanned: [...(g.get('scan')?.done ?? [])], heard: [...this.radio.heard], jd: g.world.jd, playTime: this.playTime, receiver: !!g.get('receiver')?.on, ship }; if (g.crew) g.crew.keep(d); else storeSave(d); g.events.emit('save', { step: d.step, stage }); }
  ctx: Ctx | null = null;
  private reset() { if (this.bord_) this.bord_.gating = false; this.token++; this.carry.drop(); for (const i of this.freePts.splice(0)) this.g.get('scan')?.remove(i); this.ctx?.dispose(); this.ctx = null; this.radio.clear(); const w = this.waiters; this.waiters = []; for (const x of w) if (x.token >= 0) x.rej(CANCEL); this.sites.clear(); this.nav = this.away = null; this.landTarget = this.landPlace = null; this.setObjective(null); this.goal = { kind: 'wait' }; this.running = false; this.look(null); }

  // ---------- Ablauf ----------
  /** Alter Spielstand, der über eine Bau-Etappe schon hinaus ist: der Posten steht trotzdem */
  private built(step: string, stage?: string) { const P = this.g.get('posts'); if (P) for (const m of MISSIONS) for (const s of m.stages) { if (m.id === step && (!stage || s.id === stage || !m.stages.some((q) => q.id === stage))) return; if (s.built && !P.has(s.built)) P.grant(s.built); } }
  /** Zu einer Mission/Etappe springen (Entwicklung, Laden) */
  go(step: string, stage?: string) { if (step === 'free') { this.reset(); this.free(); void this.fade(1, 1.5); return; } return this.play(step, stage); }
  async play(step: string, stage?: string) {
    this.reset(); this.built(step, stage); const tk = this.token; this.running = true; this.done = false; let i = Math.max(0, MISSIONS.findIndex((m) => m.id === step)); let from = stage;
    for (; i < MISSIONS.length; i++) {
      let m = MISSIONS[i]; this.mission = m; let j = from ? Math.max(0, m.stages.findIndex((s) => s.id === from)) : 0; from = undefined;
      for (; j < m.stages.length; j++) {
        if (this.g.crew) { const at = await this.gate(i, j, tk); if (!at) return; while (i < at[0]) this.flags['done_' + MISSIONS[i++].id] = true; if (at[0] >= MISSIONS.length) { this.free(true); return; } i = at[0]; j = at[1]; if (m !== MISSIONS[i]) { this.sites.clear(); this.mission = m = MISSIONS[i]; } }
        const st = m.stages[j]; this.stage = st; if (st.save !== false) { this.saveStage = st.save ?? st.id; if (this.g.crew) try { this.save(this.saveStage); } catch (e) { console.error('Speichern', e); } else this.save(this.saveStage); } this.g.events.emit('story', { step: m.id, stage: st.id, title: m.title });
        for (let n = 0; n < 2; n++) { const run = this.g.crew ? CREW[`${m.id}/${st.id}`] : null, c = (this.ctx = run ? new CrewCtx(this, tk) : new Ctx(this, tk)); try { await (run ? run(c as CrewCtx) : st.run(c)); if (tk !== this.token) return; break; } catch (e) { if (e === CANCEL || tk !== this.token) return; const t = `${m.id}/${st.id}: ${(e as any)?.stack ?? e}`; this.errors.push(t); console.error('Mission', t); await this.sysDelay(1); } finally { c.dispose(); } }
      }
      this.flags['done_' + m.id] = true; this.sites.clear();
    }
    this.free();
  }
  /** Tor vor jeder Etappe: Der Host zählt weiter, alle anderen übernehmen seine Etappe. null = abgebrochen */ private follows = false;
  private async gate(i: number, j: number, tk: number): Promise<[number, number] | null> { const C = this.g.crew!, B = this.bord, f = this.follows; this.follows = false; C.fast = false; B.gating = true; let at: [number, number] | null = null; try { at = await C.gate(i, j); } finally { if (tk === this.token) B.gating = false; } if (!at || tk !== this.token) return null; B.run = C.at.run; if (f && !C.host && MISSIONS[at[0]]) C.fast = true; return at; }
  /** An die Stelle springen, an der der Host gerade ist, und dort nachholen (Einstieg, Wiederkehr, Abstand) */
  follow() { const C = this.g.crew; if (!C) return; const { i, j } = C.at, m = MISSIONS[i], up = () => { if (this.g.pipeline.fade < 1) void this.fade(1, 1); }; this.follows = true; if (!m) { this.reset(); this.follows = true; this.free(); up(); return; } void this.play(m.id, m.stages[Math.min(j, m.stages.length - 1)].id); up(); }
  /** Nach (oder ohne) Handlung bleibt das Leben auffindbar: Messpunkte an den Fundorten */
  private lifePoints() {
    const sc = this.g.get('scan'), log = this.g.get('log'); if (!sc) return; const add = (id: string, pos: PosFn, radius: number, range: number, label: string) => { const l = 'leben_' + id; if (!sc.has(id) && !log?.has?.(l)) { sc.add({ id, pos, radius, range, label, log: l, life: true }); this.freePts.push(id); } };
    add('rostschleier', this.site('candor').at('biofilm', -85, 70, 1.5), 1.6, 9, L('Belag an der Wand', 'Coating on the wall')); add('faecher', this.site('damascus').at('fans', 70, 60, 1.4), 2, 14, L('Fächerkolonie', 'Fan colony')); add('filmtreiber', this.site('ligeia').at('film', 85, 60, 0.3), 4, 60, L('Schimmernde Haut', 'Shimmering skin')); add('lichtchor', this.site('triton_feld').at('klareis', 20, 40, 0.1), 9, 45, L('Licht im Eis', 'Light in the ice')); const herd = this.site('jupiter_wolken').at('schweber', 0, 0, 0, true); add('schweber', () => (this.g.world.ref.id === 'jupiter' ? herd() : null), 120, 2200, L('Schwebendes Wesen', 'Floating creature'));
  } private freePts: string[] = [];
  private free(entered = false) { if (this.g.crew && !entered) { void this.freeCrew(); return; } this.built('free'); this.done = true; this.running = false; this.stage = null; this.lifePoints(); this.cue('free'); this.g.events.emit('story', { step: 'free', stage: '', title: FREE() }); this.save(); if (this.g.crew) { const c = new CrewCtx(this, this.token); this.ctx = c; roam(c); } }
  /** Freies Erkunden ist für die Mannschaft die letzte „Etappe“ (Mission 11) */ private async freeCrew() { const tk = this.token, at = await this.gate(MISSIONS.length, 0, tk); if (!at) return; const m = MISSIONS[at[0]]; if (m) void this.play(m.id, m.stages[at[1]]?.id); else this.free(true); }
  site(id: string) { let s = this.sites.get(id); if (!s) this.sites.set(id, (s = new SiteRef(this, id))); return s; }
  cue(id: string) { this.g.events.emit('cue', { id }); }
  waitFor(cond: () => unknown, timeout: number, token: number): Promise<boolean> { return new Promise((res, rej) => this.waiters.push({ check: cond, res, rej, token, left: timeout })); }
  private sys(cond: () => unknown, timeout = Infinity) { return this.waitFor(cond, timeout, -1); }
  private sysDelay(sec: number) { let t = 0; return this.sys(() => (t += this.dt) >= sec); }
  fade(to: 0 | 1, sec: number): Promise<unknown> { const g = this.g, ui = g.get('ui'); if (ui?.fade) return Promise.race([ui.fade(to, sec), this.sysDelay(sec + 2)]); const a = g.pipeline.fade; let t = 0; return this.sys(() => { t = Math.min(1, t + this.dt / Math.max(0.01, sec)); g.pipeline.fade = a + (to - a) * t; return t >= 1; }); }

  // ---------- Schleife ----------
  late() { for (const p of this.props) p.late(); this.carry.late(); }
  update(dt: number) {
    const g = this.g; this.dt = dt; if (dt > 0 && g.mode !== 'menu' && g.mode !== 'boot') {
      this.playTime += dt; this.radio.update(dt); this.barks.update(dt); this.carry.update(dt); this.roam.update(dt); if (g.crew) this.bord.update(dt); this.keys();
      const halt = this.recovering || (!!g.crew && this.bord.down), w = this.waiters; if (w.length) { let done: Waiter[] | null = null; for (let i = w.length - 1; i >= 0; i--) { const x = w[i]; if (x.token >= 0 && halt) continue; let r: unknown; try { r = x.check(); } catch (e) { w.splice(i, 1); x.rej(e); continue; } x.left -= dt; if (r || x.left <= 0) { w.splice(i, 1); (done ??= []).push(x); (x as any).ok = !!r; } } if (done) for (let i = done.length - 1; i >= 0; i--) done[i].res((done[i] as any).ok); }
      this.objAcc += dt; if (this.objAcc > 0.4) { this.objAcc = 0; this.checkAway(); this.showObjective(); }
    } this.assist(dt);
  }
  /** Landeautomatik gewünscht, während das Gelände noch lädt */ private wantAuto: string | null = null;
  private keys() {
    const g = this.g, i = g.input; if (g.get('ui')?.menuOpen) return; /* Gamepad: A startet den Reiseflug, wenn gerade nichts zu benutzen ist */ const padA = i.padTap('interact'); if (g.mode === 'cruise') { if (i.pressed('cruise') || padA) { if (g.crew) this.bord.vote(); else g.get('cruise')?.skip(); } return; } if (g.mode !== 'flight') return;
    if (g.get('guide')?.used) return; if (i.pressed('cruise') || (padA && this.nav && !g.ship.landed && !g.get('interact')?.current && !g.get('flight')?.locked)) { if (this.nav) this.travel(this.nav); else g.get('ui')?.openMap?.(); } if (g.crew && !g.crew.pilot) return;
    if (i.pressed('autoland') && !g.get('flight')?.auto && !g.ship.landed && g.input.held('brake') < 0.5) { if (!g.world.ref.landable) this.note(g.world.ref.id === 'earth' ? L('Für die Erde fehlt uns der Hitzeschutz. Nur Umlaufbahn.', "We don't have the heat shield for Earth. Orbit only.") : g.world.ref.id === 'venus' ? L('Am Venusboden überlebt das Schiff nicht. Nur die Wolken.', "The ship wouldn't survive on the surface of Venus. Clouds only.") : g.world.ref.kind === 'rocky' ? L(`Auf ${g.world.ref.name} ist keine Landung vorgesehen.`, `No landing is planned on ${inText(g.world.ref.id)}.`) : L(`${g.world.ref.name} hat keinen Boden, auf dem wir stehen könnten.`, `There is no ground on ${inText(g.world.ref.id)} for us to stand on.`)); else if (!g.terrain) { if (g.world.camera.length() < 9 * g.world.ref.R) { this.wantAuto = g.world.ref.id; g.get('ui')?.notify?.(L('Landeautomatik tastet den Boden ab', 'Autoland is scanning the ground')); } else this.note(L('Für die Landeautomatik sind wir noch zu weit weg.', "We're still too far away for autoland.")); } }
    if (this.wantAuto && (this.wantAuto !== g.world.ref.id || g.terrain)) { if (g.terrain && g.surfaceId === this.wantAuto && !g.get('flight')?.auto) g.get('flight')?.startAuto(null); this.wantAuto = null; }
  }
  private note(t: string) { this.g.get('ui')?.notify?.(t, 'warn'); }

  // ---------- Navigation ----------
  /** Ist der Kurs freigegeben? Das äußere System öffnet sich mit der Handlung. */
  canTravel(body: string, place?: string): { ok: boolean; reason?: string } {
    const b = BODY[body]; if (!b) return { ok: false, reason: L('Unbekanntes Ziel', 'Unknown destination') }; if (this.done) return { ok: true }; const n = this.index; if (this.nav?.body === body) return { ok: true }; let need = GROUP[body] ?? (b.parent && b.parent !== 'sun' ? GROUP[b.parent] ?? 2 : 2); if (n === 0 && body !== 'moon') need = Math.max(need, 1); const pm = place ? PLACE[place]?.mission : undefined; if (pm) need = Math.max(need, MISSIONS.findIndex((m) => m.id === pm)); if (n >= need) return { ok: true };
    return { ok: false, reason: need >= 99 ? L('So weit reicht unser Treibstoff erst nach Abschluss der Mission.', "Our fuel won't stretch that far until the mission is complete.") : need <= 2 || (need === 3 && n < 2) ? L('Erst der Speicherkern vom Mond. Darmstadt wartet.', 'First the memory core from the Moon. Darmstadt is waiting.') : need === 3 ? L('Candor Chasma kommt nach der Venus. Erst die Vergleichsmessung dort.', 'Candor Chasma comes after Venus. First the comparison reading at Venus.') : need === 5 && n === 4 ? L('Erst unter Jupiters Wolken. Danach ist Europa dran.', "Below Jupiter's clouds first. Europa comes after that.") : need <= 5 ? L('Darmstadt gibt Jupiter erst frei, wenn die Peilung steht.', "Darmstadt won't clear us for Jupiter until we have the bearing.") : need <= 7 ? L('Dorthin haben wir noch keinen Grund. Folge zuerst dem Signal.', 'We have no reason to go there yet. Follow the signal first.') : L('Zu weit draußen. Folge zuerst dem Echo.', 'Too far out. Follow the echo first.') };
  }
  /** Bereit für den Reiseflug? */
  canLaunch(): { ok: boolean; reason?: string } { const g = this.g, s = g.ship; if (g.crew && g.mode !== 'eva' && g.crew.active.some((m) => m.body && !m.body.dive)) return { ok: false, reason: L('Erst müssen alle an Bord sein.', 'Everyone has to be on board first.') }; if (g.mode === 'eva') return { ok: false, reason: L('Erst zurück an Bord.', 'Back on board first.') }; if (this.step === 'm0' && this.stage && this.stage.id !== 'kurs') return { ok: false, reason: this.stage.id === 'boot' ? L('Erst die Bordsysteme hochfahren.', "Power up the ship's systems first.") : L('Erst die Einweisung abschließen.', 'Finish the briefing first.') }; if (s.landed) return { ok: false, reason: L('LEER  Abheben, danach T  Reiseflug', 'LEER  lift off, then T  cruise') }; if (g.world.ref.landable && s.alt < 4000) return { ok: false, reason: L(`Auf 4 km steigen, dann T  Reiseflug (${dec(s.alt / 1000)} km)`, `Climb to 4 km, then T  cruise (${dec(s.alt / 1000)} km)`) }; return { ok: g.mode === 'flight' }; }
  travel(t: { body: string; place?: string }) {
    const g = this.g; if (g.mode === 'cruise') return false; if (g.crew && !g.crew.pilot) return this.bord.suggest(t); const a = this.canTravel(t.body, t.place); if (!a.ok) { this.note(a.reason!); return false; } const l = this.canLaunch(); if (!l.ok) { if (l.reason) this.note(l.reason); return false; } if (!t.place && this.nav?.body === t.body) t = this.nav; if (t.body === g.world.ref.id && !t.place) { this.note(L(`Wir sind schon bei ${BODY[t.body].name}.`, `We're already at ${inText(t.body)}.`)); return false; }
    this.autosave(); if (g.get('flight')) g.get('flight').cancelAuto?.(); const X = g.get('cruise'), long = g.crew && this.trip && this.nav?.body === t.body && X && t.body !== g.world.ref.id ? Math.max(X.estimate(t.body).dist < 3e9 ? 22 : 36, this.trip()) : undefined; return !!X?.start({ body: t.body, place: t.place }, long);
  }

  // ---------- Unfall ----------
  private async crash(v: number) {
    if (this.recovering || (this.g.crew && !this.g.crew.pilot)) return; this.recovering = true; const g = this.g, s = g.ship, f = g.get('flight'); f && (f.locked = true); g.pipeline.hurt = 1; f?.addShake?.(1.6); this.cue('crash'); await this.fade(0, 0.35); await this.sysDelay(1.5);
    s.landed = false; f?.place?.(s.pos.clone().normalize(), Math.min(3500, g.world.ref.R * 0.02 + 600), 0); s.gear = s.gearTarget = 1; s.fuel = Math.max(0.45, s.fuel); f?.cancelAuto?.(); await this.sysDelay(0.3); g.pipeline.hurt = 0; if (f) f.locked = false; this.recovering = false; void this.fade(1, 1.2); if (!g.crew) void this.radio.say('bark_crash'); else if (g.crew.host) this.radio.shout('bark_crash'); void v;
  }

  // ---------- Anzeige ----------
  setObjective(t: any, h: any = null) { this.objT = t; this.objH = h; this.showObjective(); } /** gesetzter Auftrag samt Tastenzeile */ get shownObjective(): [any, any] { return [this.objT, this.objH]; }
  /** Spieler hat den Ort der Etappe verlassen */ away: { body: string; place?: string } | null = null;
  /** Ziel für Anzeige und Bot, berücksichtigt den Rückweg */ get activeGoal(): Goal { return this.away ? { kind: 'travel', ...this.away } : this.goal; }
  /** Einweisung, Peilen, Stille: keine Nebenaufgaben (Körper vermessen) anbieten */ get lesson() { const k = this.goal.kind; return (this.step === 'm0' && this.stage?.id !== 'kurs') || k === 'quiet' || k === 'still' || k === 'aim'; }
  private checkAway() { const a = this.stage?.at, g = this.g, off = !!a && this.running && g.world.ref.id !== a.body && (g.mode === 'flight' || g.mode === 'cruise' || g.mode === 'eva') && (!this.nav || this.nav === this.away); if (off && !this.away) { this.away = this.nav = a!; } else if (!off && this.away) { if (this.nav === this.away) this.nav = null; this.away = null; } }
  private showObjective() { if (this.away) { const b = BODY[this.away.body].name, foot = this.g.mode === 'eva', k = 'away' + b + this.g.ship.landed + foot; if (k !== this.objShown) { this.objShown = k; this.g.get('ui')?.objective?.(L(`Zurück: ${b}`, `Back to ${inText(this.away.body)}`), foot ? L('Zurück an Bord, dann Reiseflug', 'Back on board, then cruise') : this.g.ship.landed ? L('LEER  Abheben, danach T  Reiseflug', 'LEER  lift off, then T  cruise') : L('T  Reiseflug   ·   M  Systemkarte', 'T  cruise   ·   M  system map')); } return; } const t = typeof this.objT === 'function' ? this.objT() : this.objT, h0 = typeof this.objH === 'function' ? this.objH() : this.objH, h = t ? this.g.get('guide')?.hint?.(h0) ?? h0 : h0, k = `${t}|${h}`; if (k === this.objShown) return; this.objShown = k; this.g.get('ui')?.objective?.(t, h ?? undefined); this.g.events.emit('objective', { text: t, hint: h }); }
  /** weiche Blickführung in Breitbild-Momenten (Gewicht < 1: der Spieler behält die Kontrolle) */
  look(p: PosFn | null, w = 0.6, fov = 0.86) { this.lookPos = p; this.lookWant = p ? w : 0; if (p) this.lookFov = fov; }
  private lookQ = new Quaternion();
  private assist(dt: number) {
    const v = this.g.view; this.lookW = damp(this.lookW, this.lookWant, 0.9, dt); if (this.lookW < 0.003) return; const p = this.lookPos?.(); if (p) { _d.copy(p).sub(v.pos); if (_d.lengthSq() > 0.01) this.lastDir.copy(_d.normalize()); } turnView(v.quat, this.lastDir, this.g.mode === 'eva' || this.g.mode === 'dive' ? _up.copy(v.pos).normalize() : _up.set(0, 1, 0).applyQuaternion(v.quat), clamp(this.lookW, 0, 1), this.lookQ); v.fov *= 1 + (this.lookFov - 1) * Math.min(1, this.lookW / 0.6);
  }
}
/** Startlage: 412 km über dem Pazifik auf der Tagseite, Erde im Rücken */
/** Blick um w zum Ziel drehen: Seite und Höhe getrennt um die Senkrechte, damit der Horizont nie kippt (slerp würde rollen) */
export function turnView(q: Quaternion, to: Vector3, up: Vector3, w: number, tmp: Quaternion) {
  const f = _tf.set(0, 0, -1).applyQuaternion(q), e0 = Math.asin(clamp(f.dot(up), -1, 1)), e1 = clamp(Math.asin(clamp(to.dot(up), -1, 1)), -1.35, 1.35); const h0 = _h0.copy(f).addScaledVector(up, -f.dot(up)), h1 = _h1.copy(to).addScaledVector(up, -to.dot(up)); if (h0.lengthSq() < 1e-4) return; h0.normalize(); if (h1.lengthSq() < 1e-4) h1.copy(h0); else h1.normalize();
  lookQuat(f, up, tmp); q.premultiply(tmp.invert()); // Rest: Schwanken und Rollen der Kamera bleibt erhalten
  const az = Math.atan2(_tc.crossVectors(h0, h1).dot(up), h0.dot(h1)) * w, el = e0 + (e1 - e0) * w; h0.applyAxisAngle(up, az).multiplyScalar(Math.cos(el)).addScaledVector(up, Math.sin(el)); lookQuat(h0, up, tmp); q.premultiply(tmp);
}
const _tf = new Vector3(), _h0 = new Vector3(), _h1 = new Vector3(), _tc = new Vector3();
/** Erstes Bild: Morgen über dem Zentralpazifik, tiefe Sonne links oben, der Erdrand quer im unteren Drittel */
function orbitStart(g: Game) {
  const w = g.world, s = g.ship, up = latLonToDir(8, -166), sun = w.sunDir.clone().addScaledVector(up, -w.sunDir.dot(up)).normalize().applyAxisAngle(up, -0.4), p = -0.13;
  s.pos.copy(up).multiplyScalar(w.ref.R + 4.12e5); s.vel.set(0, 0, 0); s.rate.set(0, 0, 0); lookQuat(sun.multiplyScalar(Math.cos(p)).addScaledVector(up, Math.sin(p)).normalize(), up, s.quat); g.get('flight')?.resetHead?.(); g.pipeline.resetExposure = true;
}
const _d = new Vector3(), _up = new Vector3(); void BODIES;
