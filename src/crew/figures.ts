import { Group, Mesh, MeshStandardMaterial, Object3D, SkinnedMesh, Vector3 } from 'three';
import type { CrewGame, Figure, FiguresApi, Member, Slot, Who } from './types'; import { CARRY, colorOf } from './types'; import type { StepEvent } from '../game/eva';
import { Fig, kit, type Kit } from './figure'; import { crewSuit, newSuit, SKIN, type Suit } from './suit'; import { saturate } from '../core/math'; import { GLB, HOLD } from '../story/carry'; import { folder } from '../entities/antenna'; import { FriendLight } from './lamps'; import { Sparks } from '../render/sparks'; import { U } from '../render/shared';
/** weiter weg sieht man niemanden mehr */ const SIGHT = 4000, RIGHT = 0.5;
interface One { fig: Fig; /** 0..1 zu sehen */ show: number; /** 0..1: tritt in einer Filmszene aus dem Bild, wenn sie genau davor steht */ clear: number; carry: number; phase: number; air: boolean; vDown: number; play: { clip: string; t: number; dur: number } | null; seen: boolean; b: Member['body']; /** Messstrahl, erst gebaut, wenn er brennt */ ray: Sparks | null; rayK: number; /** Horn der Maschine */ aimAt: Vector3 }
/** Die anderen zu Fuß (docs/CREW.md 12): je Person eine Figur (figure.ts), dort, wo sie wirklich ist, mit Spuren, Staub und Schritten. Dazu dieselben Zeichen am eigenen Anzug. Ohne Modell (Prüfstand, noch am Laden) tut nichts davon etwas */
export class Figures implements FiguresApi {
  name = 'figures'; private kit: Kit | null = null; private ones = new Map<Who, One>(); private slots = new Map<Slot, Who>(); private own: { suit: Suit; who: Who; skin: MeshStandardMaterial[] } | null = null; private queue = new Map<Slot, string>(); private t = 0;
  private readonly ev: StepEvent = { kind: 'walk', foot: 'R', surface: 'regolith', power: 0, pos: new Vector3(), dir: new Vector3(), normal: new Vector3(), vel: new Vector3() };
  /** Licht der anderen Lampen im Bild */ readonly light: FriendLight; constructor(readonly g: CrewGame) { this.light = new FriendLight(g); }
  init() { this.light.init(); void kit(this.g).then((k) => { this.kit = k; }).catch((e) => console.warn('Figuren der Mannschaft', e)); }
  onRef() { for (const o of this.ones.values()) { o.fig.reset(); o.show = 0; } }
  /** Figur dieses Platzes, solange sie zu sehen ist; Ursprung = Füße */ at(slot: Slot): Object3D | null { const o = this.one(slot); return o && o.show > 0 ? o.fig.group : null; }
  /** die Figur selbst (Schild, Strahl, Lampen) */ fig(slot: Slot): Fig | null { const o = this.one(slot); return o && o.show > 0 ? o.fig : null; } /** 0..1: wie weit die Figur gerade aus dem Bild tritt (0 = weg); ohne Figur 1 */ clear(slot: Slot): number { const o = this.one(slot); return o ? o.clear : 1; } private one(slot: Slot) { const w = this.slots.get(slot); return w ? this.ones.get(w) ?? null : null; }
  play(slot: Slot, clip: string): void { const e = this.g.get('eva'); if (slot === this.g.crew.me) { if (e?.active && !e.locked) void e.playClip(clip); return; } this.queue.set(slot, clip); }
  /** Dauer eines Clips in s */ private len(n: string) { const i = this.kit!.info; return n === 'kneel_scan' ? (i.kneel_scan_in?.duration ?? 0) + (i.kneel_scan?.duration ?? 0) + (i.kneel_scan_out?.duration ?? 0) : i[n]?.duration ?? 1; }

  update(dt: number) {
    const g = this.g, C = g.crew, K = this.kit; if (!K) { this.queue.clear(); return; } this.t += dt; this.mine(); this.slots.clear(); const wet = g.mode === 'dive', cam = g.view.pos, seen = new Set<One>();
    for (const m of C.members) {
      if (m.me) continue; const b = m.body, here = !!b && !b.dive && !wet && !m.lost && g.mode !== 'cruise' && g.mode !== 'menu', d = here ? b.pos.distanceTo(cam) : Infinity, on = here && d < SIGHT; let o = this.ones.get(m.who); if (!o) { if (!on) continue; o = { fig: new Fig(g, K, m.who), show: 0, clear: 1, carry: 0, phase: 0, air: false, vDown: 0, play: null, seen: false, b: null, ray: null, rayK: 0, aimAt: new Vector3() }; g.scene.add(o.fig.group); this.ones.set(m.who, o); } this.slots.set(m.slot, m.who); seen.add(o);
      if (on) { const f = C.figure(m.slot); o.b = b; o.fig.far = d; const q = this.queue.get(m.slot); if (q && !b.clip) o.play = { clip: q, t: 0, dur: this.len(q) }; if (o.play && ((o.play.t += dt) >= o.play.dur || b.clip || b.state !== 'ground')) o.play = null; if (!o.seen) o.fig.reset(); this.load(o, m.carry); this.beam(o, m, f); o.fig.step(b, f, dt, m.gap >= 1.2, C.help.fallen(m.slot), o.play?.clip ?? b.clip, o.play?.t ?? b.clipT); this.steps(o, m, dt); }
      o.seen = on; o.show = on ? Math.min(1, o.show + dt * 2.2) : wet || !b ? Math.max(0, o.show - dt * 2.8) : 0;
    }
    for (const o of this.ones.values()) if (!seen.has(o)) { o.seen = false; o.show = 0; } this.queue.clear();
  }
  late(dt: number) { this.dark(); const C = this.g.crew, wet = this.g.mode === 'dive'; for (const m of C.members) { const w = m.me ? null : this.slots.get(m.slot), o = w ? this.ones.get(w) : null; if (!o) continue; const G = o.fig.group; if (o.show <= 0 || wet || !o.b) { G.visible = false; continue; } o.clear = this.inside(o) ? 0 : Math.max(0, Math.min(1, o.clear + (this.blocks(o.fig) ? -dt : dt) * 1.4)); o.fig.suit.uCv.value = o.show * o.clear; o.fig.late(dt, m.name, o.b, m.o2); G.visible = o.clear > 0 && this.inView(o.fig); this.shine(o, m); this.ray(o, m, dt); } for (const [w, o] of this.ones) if (![...this.slots.values()].includes(w)) o.fig.group.visible = false; }
  /** Filmszene: Die Kamera schaut für alle auf dasselbe, ausweichen kann niemand. Wer dann dicht davorsteht, verdeckte den ganzen Himmel */
  private blocks(f: Fig) { const g = this.g; if (f.far > 3.5 || !g.get('story')?.cine) return false; /* je näher, desto breiter: Wer eine Armlänge seitlich steht, hat den Rucksack noch im Bild, auch wenn seine Mitte draußen ist */ const c = g.camera, wide = Math.atan(Math.tan((c.fov * Math.PI) / 360) * Math.hypot(1, c.aspect)) + 0.03; _c.set(0, 0, -1).applyQuaternion(c.quaternion); _b.copy(f.pos).normalize(); for (const h of [0.5, 1.2, 1.8]) { _a.copy(f.pos).addScaledVector(_b, h).sub(g.world.camera); const d = _a.length(); if (d < 0.8 || _a.angleTo(_c) - Math.asin(Math.min(1, 0.55 / d)) < wide) return true; } return false; }
  /** Zu mehreren steigen alle zugleich dieselbe Leiter hinab, und unten stehen sie einen Augenblick auf demselben Fleck: Steckt die Kamera im Anzug eines anderen, sähe man ihn von innen. Er kommt sanft wieder, sobald Platz ist */
  private inside(o: One) { const g = this.g, f = o.fig, e = g.get('eva'); if (f.far > 3 || g.mode !== 'eva' || !e?.active) return false; if (e.state === 'ladder' && o.b!.state === 'ladder' && e.pos.distanceTo(f.pos) < 1.6) return true; const u = _b.copy(f.pos).normalize(); _a.copy(g.view.pos).sub(f.pos); const h = _a.dot(u); return h > -0.3 && h < 2.3 && _a.addScaledVector(u, -h).length() < 0.5; }
  /** weit weg und hinter der Kamera: gar nicht erst zeichnen. Nah bleibt sie stehen, ihr Schatten kann ins Bild fallen */
  private inView(f: Fig) { if (f.far < 40) return true; const g = this.g; _a.copy(f.pos).sub(g.world.camera); return _a.dot(_b.set(0, 0, -1).applyQuaternion(g.camera.quaternion)) > -2; }

  // ---------- Strahl, Last ----------
  private beam(o: One, m: Member, f: Figure | null) { let p: Vector3 | null = null; if (m.beam >= 16) { const M = this.g.get('machines'), a = m.beam === 17 ? M?.list?.get('zwei') : M?.active; if (a?.placed) p = o.aimAt.copy(a.horn()); } o.fig.aim = p ? (o.fig.aim ?? new Vector3()).copy(p) : null; o.fig.scanning = !!f?.scanning; }
  /** Strahl eines Freundes zur Maschine: derselbe wie der eigene (schuerfer.ts), nur schwächer, damit der eigene vorn bleibt */
  private ray(o: One, m: Member, dt: number) { const g = this.g, on = o.fig.scanning && m.beam >= 16 && !!o.fig.aim && o.show > 0.5; if (!on && !o.ray) return; const s = (o.ray ??= new Sparks(g)); s.k = 0.55; s.clear(); if (on) s.glow(2, _a.copy(o.fig.muzzle).add(g.world.camera), s.tint, 0.8, 0.04); s.late(dt, o.b!.up, 1.6, on, o.fig.muzzle, o.aimAt, m.fill); }
  /** Am hellen Tag sieht man fremdes Lampenlicht am Boden nicht: Der Bildschritt läuft nur bei Nacht oder in tiefer Dämmerung */ private night = 0;
  private dark() { const g = this.g, L = this.light; L.clear(); if (g.mode === 'dive') return; const s = U.uSunDir.value as Vector3, up = _a.copy(g.view.pos).normalize(), b = g.world.ref, thick = (b.atmo?.p0 ?? 0) > 5e4; this.night = 1 - saturate((s.dot(up) + (thick ? 0.02 : -0.01)) / 0.09); if (b.id === 'titan') this.night = 1; L.land(g.mode === 'eva' ? 0 : 3); }
  private shine(o: One, m: Member) { const g = this.g, f = o.fig, b = o.b!; if (this.night <= 0 || !b.lamp || m.gap >= 3 || f.far > 900) return; const E = Math.max(1e-6, U.uSunRaw.value.r); _b.copy(b.fwd).multiplyScalar(Math.cos(b.pitch)).addScaledVector(b.up, Math.sin(b.pitch) - 0.05).normalize(); if (f.far < 90) this.light.put(f.lampAt, _b, 6.8 * Math.pow(E / 10, 0.72) * this.night * o.show); for (const l of f.lens) this.light.glow(l, _b, g.pipeline.refLum * 0.9 * o.show * (1 - 0.8 * f.lie)); }
  private load(o: One, n: number) {
    if (n === o.carry) return; o.carry = n; o.fig.cargo = null; const p = CARRY[n as 0]; if (!p) return; const want = n; void this.g.assets.model(GLB).then((s) => { const x = s.scene.getObjectByName(p); if (!x || o.carry !== want) return; const c = x.clone(true), H = HOLD[p as keyof typeof HOLD], w = new Group(), t = new Group(); c.position.set(-H.grip[0], -H.grip[1], -H.grip[2]); c.traverse((q) => { if ((q as Mesh).isMesh) q.castShadow = q.receiveShadow = true; }); t.rotation.set(H.rx, H.ry, 0); t.add(c); w.add(t); w.userData.wide = p === 'quelle' ? 0.24 : p === 'antenne' ? 0.14 : 0.13; if (p === 'antenne') folder(c).set(1); o.fig.cargo = w; }).catch(() => { /* leere Hand ist kein Fehler */ });
  }

  // ---------- Schritte ----------
  /** Aus dem gezeigten Gangbild: Spuren, Staub und das Ereignis für den Ton, genau wenn der Fuß aufsetzt */
  private steps(o: One, m: Member, dt: number) {
    const b = o.b!, G = b.gait, air = b.state === 'air' && !o.fig.hit, was = o.phase; o.phase = G.phase; if (dt <= 0) return; if (air) o.vDown = Math.max(0, -b.vel.dot(b.up)); if (air !== o.air) { o.air = air; if (!air) { const p = saturate(0.15 + o.vDown / 4.5); this.emit(o, m, 'land', 'R', p); if (o.vDown > 0.6) this.emit(o, m, 'land', 'L', p * 0.9); } else if (b.vel.dot(b.up) > 0.3) this.emit(o, m, 'jump', 'R', 0.6); return; }
    if (b.state === 'ladder') { if (was < RIGHT !== G.phase < RIGHT) this.emit(o, m, 'ladder', G.phase < RIGHT ? 'L' : 'R', 0.35); return; } if (air || G.speed < 0.15 || m.gap > 1.2) return; let adv = G.phase - was; adv -= Math.round(adv); if (adv <= 0 || adv > 0.4) return; const full = G.phase < was, right = (was < G.right || full) && G.phase >= G.right && was - (full ? 1 : 0) < G.right; if (full || right) this.emit(o, m, G.lope > 0.5 ? 'lope' : 'walk', right ? 'R' : 'L', saturate(0.18 + G.speed * 0.17));
  }
  private emit(o: One, m: Member, kind: StepEvent['kind'], foot: 'L' | 'R', power: number) {
    const g = this.g, e = this.ev, b = o.b!, T = g.terrain, metal = kind === 'ladder' || (!!T && Math.abs(T.altitude(b.pos)) > 0.3); e.kind = kind; e.foot = foot; e.power = power; e.surface = metal ? 'metal' : g.get('eva')?.surface ?? 'regolith'; e.dir.copy(b.face); e.normal.copy(b.up); e.vel.copy(b.vel); o.fig.sole(foot, e.pos); g.events.emit('crew:step', { slot: m.slot, step: e }); if (o.fig.far < 160) g.get('footprints')?.friend?.(e);
  }

  // ---------- Eigene Figur ----------
  /** Dieselben Binden, dasselbe Band, dieselbe Linie am Helm wie bei den anderen */
  private mine() {
    const g = this.g, A = g.get('astronaut'), m = g.crew.my; if (!A?.ready || !A.group) return; let o = this.own; if (!o) {
      const S = newSuit(m.color || colorOf(m.who), m.who), done = new Set<MeshStandardMaterial>(), skin: MeshStandardMaterial[] = []; A.group.traverse((x: any) => { const t = x.material as MeshStandardMaterial; if (!x.isMesh || !t || done.has(t)) return; done.add(t); if (/^skin/.test(t.name)) skin.push(t); if (!/^suit_(soft|hard)/.test(t.name)) return; crewSuit(t, S, /hard/.test(t.name) ? 'hard' : 'soft', x as SkinnedMesh); }); o = this.own = { suit: S, who: m.who, skin }; this.tint(o); }
    if (o.who !== m.who) { o.who = m.who; o.suit.uCc.value.set(colorOf(m.who)); o.suit.uCk.value = newSuit(m.color, m.who).uCk.value; this.tint(o); } o.suit.uCg.value = g.pipeline.refLum * 0.75;
  }
  private tint(o: { who: Who; skin: MeshStandardMaterial[] }) { for (const s of o.skin) s.color.setRGB(...SKIN[o.who]); }
}
const _a = new Vector3(), _b = new Vector3(), _c = new Vector3();
