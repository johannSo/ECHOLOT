import { Vector3 } from 'three';
import type { Story } from './story';
import { BODY } from '../world/bodies'; import { PLACE } from '../world/places';
import { clamp, eastNorth, fmtDist, latLonToDir } from '../core/math';
import type { Source } from '../game/receiver'; import type { Machine } from '../game/machines'; import type { Placing, PostKind } from '../game/posts'; import { EN, L } from '../core/i18n'; import { Prop } from './prop'; import { duelHint } from './schuerfer';
/** Name im Fließtext: englisch „the Moon“, „the Sun“ */ export const inText = (id: string) => (EN && (id === 'moon' || id === 'sun') ? 'the ' : '') + BODY[id].name;
export const CANCEL = Symbol('abgebrochen');
/** wahre Position oder null, wenn gerade nicht am Ort */ export type PosFn = () => Vector3 | null;
type Txt = string | null | (() => string | null);
/** Maschinenlesbares Ziel: Anzeige, Karte und Durchlauf-Bot lesen es */
export interface Goal { kind: 'wait' | 'travel' | 'land' | 'exit' | 'enter' | 'walk' | 'use' | 'scan' | 'align' | 'thrust' | 'alt' | 'fly' | 'aim' | 'still' | 'lampOff' | 'lookDown' | 'receiver' | 'dive' | 'choice' | 'liftoff' | 'quiet' /* Mannschaft: Taste `id` drücken oder halten (vorher auf `pos` zielen) · im Takt drücken */ | 'key' | 'tap'; pos?: PosFn; r?: number; body?: string; place?: string; id?: string; min?: number; max?: number; /** T führt bis ganz ans Ziel, nicht nur in die Nähe */ close?: boolean }
/** Schauplatz mit Ersatzpunkten: funktioniert auch, bevor (oder falls nie) die Szene geladen ist. */
export class SiteRef {
  site: any = null; private queue: [string, any[]][] = []; private cache = new Map<string, { v: Vector3; t: number; real: boolean }>();
  constructor(private s: Story, readonly id: string) { const ok = (x: any) => { this.site = x; if (x) for (const [n, a] of this.queue.splice(0)) this.call(n, a); }; try { const r = s.g.get('sites')?.whenReady?.(id); if (r?.then) r.then(ok, () => { }); } catch { /* unbekannter Ort */ } if (!this.site) { const c = s.g.get('clouds')?.scene?.(id); if (c) ok(c); } }
  private call(n: string, a: any[]) { try { const f = this.site?.api?.[n]; if (typeof f === 'function') return f.apply(this.site.api, a); } catch (e) { console.warn('Schauplatz', this.id, n, e); } }
  /** api-Methode rufen; vor dem Laden wird sie nachgeholt */
  api(n: string, ...a: any[]): any { if (!this.site) { this.queue.push([n, a]); return; } return this.call(n, a); }
  /** Anker; Ersatz: e/n Meter Ost/Nord vom Ort, h über Grund */
  at(name: string, e = 0, n = 0, h = 1.2, live = false): PosFn {
    const place = PLACE[this.id], g = this.s.g; return () => {
      if (place && g.world.ref.id !== place.body) return null; const c = this.cache.get(name), now = g.time; if (c && !live && now - c.t < (c.real ? 1.5 : 0.7)) return c.v; let v: Vector3 | null = null; if (this.site) { try { v = this.site.anchor?.(name) ?? null; } catch { v = null; } } const real = !!v; if (!v) { if (!place) return null; v = ground(g, place.lat, place.lon, e, n, h); }
      if (c) { c.v.copy(v); c.t = now; c.real = real; return c.v; } const k = v.clone(); this.cache.set(name, { v: k, t: now, real }); return k;
    };
  }
}
/** Geländepunkt: Versatz in Metern Ost/Nord */
export function ground(g: Story['g'], lat: number, lon: number, e = 0, n = 0, h = 0): Vector3 { const R = g.world.ref.R, d = latLonToDir(lat, lon); const { east, north } = eastNorth(d); d.addScaledVector(east, e / R).addScaledVector(north, n / R).normalize(); const H = g.terrain && g.surfaceId === g.world.ref.id ? g.terrain.heightAt(d) : 0; return d.multiplyScalar(R + H + h); }

/** Werkzeug einer Missionsetappe. Alles, was sie anlegt, verschwindet mit ihr; jeder await bricht ab, wenn die Etappe verworfen wird. */
export class Ctx {
  protected off: (() => void)[] = []; protected markers = new Set<string>(); protected items = new Set<string>(); protected dead = false;
  constructor(readonly s: Story, readonly token: number) { }
  get g() { return this.s.g; } get ui(): any { return this.g.get('ui'); } get eva(): any { return this.g.get('eva'); } get dive(): any { return this.g.get('dive'); } get rx(): any { return this.g.get('receiver'); } get flags() { return this.s.flags; }
  protected alive() { if (this.dead || this.token !== this.s.token) throw CANCEL; }
  dispose() { if (this.dead) return; this.dead = true; this.off.forEach((f) => f()); this.off.length = 0; for (const m of this.markers) this.ui?.marker?.(m, null); for (const i of this.items) { this.g.get('interact')?.remove(i); } this.markers.clear(); this.items.clear(); this.objective(null); this.goal({ kind: 'wait' }); this.ui?.prompt?.('mission', null); if (this.s.cine) this.endCine(); this.s.landTarget = null; }
  on(ev: string, f: (p: any) => void) { this.off.push(this.g.events.on(ev, f)); }

  // ---------- Warten ----------
  /** true = erfüllt, false = Zeit abgelaufen */
  async until(cond: () => unknown, timeout = Infinity): Promise<boolean> { this.alive(); const r = await this.s.waitFor(cond, timeout, this.token); this.alive(); return r; }
  delay(sec: number) { let t = 0; return this.until(() => (t += this.s.dt * (this.s.radio.hurry ? 10 : 1)) >= sec); }
  async event(ev: string, filter: (p: any) => boolean = () => true, timeout = Infinity) { let hit = false; const off = this.g.events.on(ev, (p) => { if (filter(p)) hit = true; }); try { return await this.until(() => hit, timeout); } finally { off(); } }
  /** fremdes Promise, abbrechbar und mit Zeitgrenze (Spielzeit) */
  async ext(p: unknown, timeout = 60) { let d = false; Promise.resolve(p).then(() => (d = true), (e) => { console.warn('Story', e); d = true; }); return this.until(() => d, timeout); }
  /** Bedingung aufsummiert halten; Fortschritt als Anzeige */
  async hold(cond: () => boolean, sec: number, label: string, timeout = Infinity, decay = 0.35) { let p = 0, shown = -1; const r = await this.until(() => { p = clamp(p + (cond() ? this.s.dt : -this.s.dt * decay) / sec, 0, 1); const k = Math.round(p * 40); if (k !== shown) { shown = k; this.ui?.prompt?.('mission', label, { progress: p }); } return p >= 1; }, timeout); this.ui?.prompt?.('mission', null); return r; }

  // ---------- Stimme und Anzeige ----------
  async say(...ids: string[]) { this.alive(); await this.ext(this.s.radio.say(ids), 400); }
  /** spricht im Hintergrund weiter */
  talk(...ids: string[]): Promise<void> { return this.s.radio.say(ids); }
  spoken() { return this.until(() => !this.s.radio.busy, 200); }
  objective(t: Txt, hint: Txt = null) { this.s.setObjective(t, hint); }
  goal(g: Goal) { this.s.goal = g; this.g.events.emit('story:goal', g); }
  marker(id: string, pos: PosFn | null, label = '', kind: 'goal' | 'ship' | 'poi' | 'life' | 'target' = 'goal', minDist = 0, edge?: boolean, /** nur eine Richtung: ohne Entfernung */ bare?: boolean) { if (pos) { this.markers.add(id); this.ui?.marker?.(id, { pos, label, kind, minDist, edge, ...(bare ? { bare } : null) }); } else { this.markers.delete(id); this.ui?.marker?.(id, null); } }
  cue(id: string) { this.s.cue(id); } title(big: string, small?: string, sec = 5) { try { void this.ui?.title?.(big, small, sec); } catch { /* Anzeige fehlt */ } }
  unlock(...ids: string[]) { for (const i of ids) this.g.get('log')?.unlock(i); }
  notify(t: string) { this.ui?.notify?.(t, 'info'); }
  source(s: Source | null) { const r = this.rx; if (r) r.source = s; if (s) this.off.push(() => { if (r && r.source === s) r.source = null; }); }
  /** Breitbild mit weicher Blickführung; der Spieler kann weiter umsehen */
  async cine(look: PosFn | null, fn: () => Promise<void>, o: { w?: number; fov?: number } = {}) { this.beginCine(look, o); try { await fn(); } finally { if (!this.dead) this.endCine(); } }
  beginCine(look: PosFn | null, o: { w?: number; fov?: number } = {}) { this.s.cine = true; this.ui?.letterbox?.(true); this.ui?.hud?.(false); this.s.look(look, o.w ?? 0.6, o.fov ?? 0.86); }
  endCine() { this.s.cine = false; this.ui?.letterbox?.(false); this.ui?.hud?.(true); this.s.look(null); }
  /** Zeitsprung in Schwarz */
  async later(text: string, hours: number) { await this.ext(this.s.fade(0, 1.4), 4); this.g.world.jd += hours / 24; this.g.world.update(0); this.title(text, undefined, 3.2); await this.delay(3.6); await this.ext(this.s.fade(1, 1.6), 4); }

  // ---------- Orte ----------
  site(id: string) { return this.s.site(id); }
  /** wirklich am Körper (und Ort)? */
  at(body: string, place?: string) { const g = this.g; if (g.world.ref.id !== body || g.mode === 'cruise') return false; if (!place) return g.ship.pos.length() < BODY[body].R * 40; const p = PLACE[place]; return g.ship.pos.angleTo(latLonToDir(p.lat, p.lon, _t)) < (place === 'damascus' ? 1.9 : 0.62) /* Ankunft dort im Gegenlicht, weit neben dem Ort (cruise.ts) */ && g.ship.pos.length() < BODY[body].R * 9; }
  dist(pos: PosFn, from: Vector3 = this.g.ship.pos) { const p = pos(); return p ? p.distanceTo(from) : Infinity; }
  /** Reiseflug zum nächsten Hauptziel. Umwege zu freien Welten sind jederzeit erlaubt. */
  async travel(body: string, place?: string, o: { text?: string; depart?: string[]; near?: string[] } = {}) {
    if (this.at(body, place)) return; const g = this.g, s = this.s, nm = o.text ?? L(`Kurs auf ${BODY[body].name}`, `Course for ${inText(body)}`); s.nav = { body, place }; let said = false, close = false;
    this.goal({ kind: 'travel', body, place }); this.objective(nm, () => { if (g.mode === 'eva') return L('Zurück an Bord, dann Reiseflug', 'Back on board, then cruise'); if (g.mode === 'cruise') return null; const l = s.canLaunch(); return g.ship.landed ? L('LEER  Abheben, danach T  Reiseflug', 'LEER  lift off, then T  cruise') : l.ok ? L('T  Reiseflug starten   ·   M  Systemkarte', 'T  start cruise   ·   M  system map') : l.reason!; });
    await this.until(() => { const c = g.get('cruise'); if (c?.active && c.target?.body === body) { if (!said && o.depart) { said = true; void s.radio.say(o.depart); } if (!close && o.near && c.progress > 0.74) { close = true; void s.radio.say(o.near); } } return this.at(body, place); }); s.nav = null;
  }
  /** Landepunkt des Ortes */ pad(pid: string): PosFn { const site = this.site(pid); return pid === 'daedalus' ? site.at('landing', 0, -90, 0) : pid === 'triton_feld' ? site.at('landing', 0, -80, 0) : site.at('landing', 0, 0, 0); }
  /** Landen in Gehweite; weite Landungen werden erkannt und korrigiert */
  async land(pid: string, o: { max?: number; low?: string; text?: string } = {}) {
    const g = this.g, s = g.ship, P = PLACE[pid], goal = this.pad(pid), max = o.max ?? 450; let low = false;
    for (;;) {
      if (!this.at(P.body)) await this.travel(P.body, pid); if (s.landed && this.dist(goal) < max) return; this.s.landTarget = goal; this.marker('goal', goal, P.name, 'goal');
      if (s.landed) { this.goal({ kind: 'liftoff' }); this.objective(() => L(`Zu weit entfernt: ${fmtDist(this.dist(goal))} bis ${P.name}`, `Too far away: ${fmtDist(this.dist(goal))} to ${P.name}`), L('LEER  Abheben   ·   B  Landeautomatik zum Ziel', 'LEER  lift off   ·   B  autoland at the target')); await this.until(() => !s.landed || !this.at(P.body)); }
      else { this.goal({ kind: 'land', place: pid, pos: goal }); this.objective(o.text ?? L(`Landen: ${P.name}`, `Land: ${P.name}`), () => (!this.g.terrain ? L('W  Zum Marker fliegen   ·   X  Bremse', 'W  fly to the marker   ·   X  brake') : s.alt > 9000 ? L('Zum Marker sinken   ·   B  Landeautomatik', 'Descend to the marker   ·   B  autoland') : s.gearTarget < 0.5 ? L('G  Fahrwerk ausfahren   ·   B  Landeautomatik', 'G  lower landing gear   ·   B  autoland') : L('C  sinken   ·   LEER  steigen   ·   B  Automatik', 'C  descend   ·   LEER  climb   ·   B  autoland'))); await this.until(() => { if (!low && s.alt < 7000 && o.low) { low = true; void this.s.radio.say(o.low); } return s.landed || !this.at(P.body); }); }
      this.marker('goal', null); this.s.landTarget = null;
    }
  }
  async onFoot(pid: string, land: { max?: number } = {}) {
    const g = this.g; if (!this.eva) return; for (;;) { if (this.eva.active && g.world.ref.id === PLACE[pid].body) return; await this.land(pid, land); this.goal({ kind: 'exit' }); this.objective(L('Aussteigen', 'Step outside'), L('F  Schleuse öffnen', 'F  open the airlock')); await this.until(() => (this.eva.active && !this.eva.locked) || !g.ship.landed); }
  }
  /** hint: Zeile, die Vorrang vor dem Hinweis zur Leiter hat (Maschine am Weg) */
  async aboard(text = L('Zurück zur Kormoran', 'Back to the Kormoran'), hint: () => string | null = () => null) { if (!this.eva?.active) { await this.until(() => this.g.mode === 'flight' || this.g.mode === 'cruise', 10); return; } this.goal({ kind: 'enter' }); this.marker('goal', () => this.eva.hatchPos?.() ?? this.g.ship.pos, 'Kormoran', 'ship'); this.objective(text, () => hint() ?? (this.eva.pos.distanceTo(this.eva.hatchPos()) < 8 ? L('F  Einsteigen an der Leiter', 'F  climb aboard at the ladder') : L('Die Leiter ist links am Bug', 'The ladder is on the left, by the bow'))); await this.until(() => !this.eva.active && this.g.mode === 'flight'); this.marker('goal', null); this.objective(null); }
  protected reach(pos: PosFn, r: number) { const e = this.eva; if (!e?.active) return false; const p = pos(); if (!p) return false; const d = _t.copy(p).sub(e.pos), u = _u.copy(e.pos).normalize(), v = d.dot(u); return Math.abs(v) < 12 && d.addScaledVector(u, -v).length() < r; }
  async goTo(pid: string, pos: PosFn, r: number, text: string, label = '', hint: Txt = null) { if (!this.eva) return; for (;;) { await this.onFoot(pid); this.goal({ kind: 'walk', pos, r }); this.objective(text, hint); this.marker('goal', pos, label || text, 'goal'); await this.until(() => this.reach(pos, r) || !this.eva.active); this.marker('goal', null); if (this.eva.active) return; } }
  /** Etwas vor Ort benutzen */
  async use(pid: string, id: string, pos: PosFn, label: string, o: { hold?: number; radius?: number; text?: string; clip?: string; mark?: string } = {}) {
    const it = this.g.get('interact'); if (!it || !this.eva) return; let used = false; this.items.add(id); it.add({ id, pos, radius: o.radius ?? 2.6, label, hold: o.hold ?? 0.8, modes: ['eva'], enabled: () => !this.eva.locked, use: () => { used = true; } });
    while (!used) { await this.onFoot(pid); this.goal({ kind: 'use', id, pos, r: o.radius ?? 2.6 }); this.objective(o.text ?? label, null); this.marker('goal', pos, o.mark ?? label, 'goal'); await this.until(() => used || !this.eva.active); } it.remove(id); this.items.delete(id); this.marker('goal', null); this.objective(null); if (o.clip) await this.ext(this.eva.playClip?.(o.clip), 6);
  }
  /** Taste F halten, ohne Ort (Cockpit, Kapsel) */
  async press(id: string, label: string, hold = 1, modes: any[] = ['flight'], text?: string) { const it = this.g.get('interact'); if (!it) return; let used = false; this.items.add(id); it.add({ id, pos: () => this.g.view.pos, radius: 1e9, anywhere: true, label, hold, modes, use: () => { used = true; } }); this.goal({ kind: 'use', id }); if (text) this.objective(text, L('F  gedrückt halten', 'F  hold')); await this.until(() => used); it.remove(id); this.items.delete(id); if (text) this.objective(null); this.goal({ kind: 'wait' }); }
  async scan(p: { id: string; pos: PosFn; radius: number; range: number; label: string; log: string; life?: boolean; time?: number; text?: string; hint?: string }, timeout = Infinity, /** Fundort zu Fuß: wer weggeht, bekommt den Rückweg gezeigt */ pid?: string) { const sc = this.g.get('scan'); if (!sc || sc.has(p.id)) { this.unlock(p.log); return; } sc.add(p); this.off.push(() => sc.remove(p.id));
    do { if (pid) await this.onFoot(pid); this.goal({ kind: 'scan', id: p.id, pos: p.pos, r: p.range }); this.marker('scan', p.pos, p.label, p.life ? 'life' : 'poi', 0, true); this.objective(p.text ?? L(`Vermessen: ${p.label}`, `Scan: ${p.label}`), p.hint ?? L('R  halten und Ziel in der Bildmitte behalten', 'R  hold and keep the target centred')); await this.until(() => sc.has(p.id) || (pid && !this.eva?.active), timeout); this.marker('scan', null); } while (pid && this.eva && !sc.has(p.id));
    this.objective(null); this.unlock(p.log); this.goal({ kind: 'wait' }); }
  /** Horcher einschalten lassen */
  async receiverOn() { const r = this.rx; if (!r || r.on) return; this.goal({ kind: 'receiver' }); this.objective(L('Horcher einschalten', 'Switch on the Listener'), L('N  Horcher', 'N  Listener')); await this.until(() => r.on, 45); if (!r.on) r.toggle(true); this.objective(null); }
  /** Horcher auf eine Quelle richten und halten */
  async listen(src: Source, sec: number, text: string, o: { cone?: number; label?: string; timeout?: number; mark?: string; hint?: string } = {}) { await this.receiverOn(); this.source(src); const cone = o.cone ?? 0.2, r = this.rx; this.goal({ kind: 'aim', pos: src.pos, r: cone * 0.5 }); this.objective(text, o.hint ?? L('Blick auf den stärksten Ausschlag richten', 'Look towards the strongest reading')); if (o.mark) this.marker('aim', src.pos, o.mark, 'target'); const ok = await this.hold(() => !r || r.angle < cone, sec, o.label ?? L('Peilung', 'Bearing'), o.timeout ?? 150); this.marker('aim', null); this.objective(null); this.goal({ kind: 'wait' }); return ok; }

  // ---------- Kampf und Bauen (docs/ACTION.md) ----------
  /** Im nächsten schwarzen Augenblick (Ausstieg) rechnen, was sonst sichtbar ruckelt; steht die Figur schon draußen, sofort */
  dark(fn: () => unknown) { let done = false; const go = () => { if (done) return; done = true; try { fn(); } catch (e) { console.warn('Vorbereitung', e); } }; if (this.g.mode === 'eva') go(); else this.on('mode', (m) => { if (m?.to === 'eva') go(); }); }
  /** Einzelnes Teil ins Gelände legen, bis `hide()` oder die Etappe endet */
  prop(node: string, pos: PosFn, o: ConstructorParameters<typeof Prop>[4] = {}, glb = 'props/horchposten.glb'): { hide(): void } { const p = new Prop(this.g, glb, node, pos, o); this.s.props.add(p); this.off.push(() => { this.s.props.delete(p); p.dispose(); }); return { hide: () => { p.shown = false; } }; }
  /** Schürfer abschalten: Ziel ist der offene Trichter, sonst die Maschine. true = sie ist aus. Einsteigen unterbricht, Treffer bleiben */
  async fight(pid: string, m: Machine | null, o: { text?: string; label?: string; /** true = die Etappe geht ohne Sieg weiter */ optional?: () => boolean } = {}): Promise<boolean> {
    const e = this.eva; if (!m || !e) return true; const body = PLACE[pid].body, here = () => m.placed && this.g.world.ref.id === body, walk: Goal = { kind: 'walk', id: m.id, pos: () => (here() ? m.pos : null), r: 5 }, beam: Goal = { kind: 'scan', id: m.id, pos: () => (here() ? m.horn() : null), r: 8 };
    while (!m.off && !o.optional?.()) { await this.onFoot(pid); if (m.off) break; this.g.get('machines')?.wake(m.id); this.objective(o.text ?? L('Den Schürfer abschalten', 'Shut down the prospector'), () => (m.pos.distanceTo(e.pos) < 25 ? duelHint(this.g, m) : /* noch weit: gehen, T */ null)); this.marker('goal', beam.pos!, o.label ?? L('Schürfer', 'Prospector'), 'target', /* nah dran übernimmt die Anzeige am Trichter (machines.ts) */ 12); let now: Goal | null = null; await this.until(() => { const q = m.open && here() && m.horn().distanceTo(e.pos) < 12 ? beam : walk; if (q !== now) this.goal((now = q)); return m.off || !e.active || o.optional?.(); }); this.marker('goal', null); }
    this.objective(null); this.goal({ kind: 'wait' }); return m.off;
  }
  /** Posten nach Gehör aufstellen: Vorschau, Empfang und Annahme macht posts.ts; hier Auftrag, Automatik (T geht bis hin) und nach 45 s Suche eine Marke. Ergebnis: Fußpunkt */
  async placeByEar(pid: string, o: { id: string; body: string; kind: PostKind; best: PosFn; src?: { voices: number; tone?: boolean }; text: string; /** Name der späten Marke */ label: string; hint?: Txt }): Promise<Vector3> {
    const P = this.g.get('posts'), e = this.eva; if (!P || !e) return (o.best() ?? this.g.view.pos).clone(); if (!P.has(o.id)) {
      await this.onFoot(pid); await this.receiverOn(); let t = 0, alone = 0, spare: Vector3 | null = null; /* findet sich gar kein Platz, gilt der, an dem man steht: niemand bleibt hängen */ const best: PosFn = () => { const b = o.best(); if (b) { alone = 0; return b; } return alone > 6 && e.active ? (spare ??= e.pos.clone()) : null; };
      const p: Placing = P.place({ id: o.id, body: o.body, kind: o.kind, best, src: o.src ?? { voices: 1 } }); this.off.push(() => p.cancel()); const hint = () => (!this.rx?.on ? L('N  Horcher einschalten', 'N  switch on the Listener') : p.word === null ? L('F  gedrückt halten', 'F  hold') : (typeof o.hint === 'function' ? o.hint() : o.hint) ?? (o.src?.tone ? L('Geh dahin, wo der Ton am klarsten klingt', 'Go to where the tone is clearest') : L('Geh dahin, wo der Herzschlag am klarsten ist', 'Go to where the heartbeat is clearest')));
      while (!p.done) { await this.onFoot(pid); this.goal({ kind: 'walk', id: o.id, pos: best, r: 2, close: true }); this.objective(o.text, hint); let mark = false; await this.until(() => { alone += this.s.dt; if (!mark && (t += this.s.dt) > 45) { mark = true; this.marker('goal', best, o.label, 'goal', 4); } return p.done || !e.active; }); this.marker('goal', null); }
      this.objective(null); this.goal({ kind: 'wait' }); await this.until(() => !e.clip, 5);
    } return (P.at(o.id) ?? o.best() ?? e.pos).clone();
  }
}
const _t = new Vector3(), _u = new Vector3();
