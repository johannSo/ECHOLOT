import { Matrix4, Object3D, Quaternion, Vector3 } from 'three';
import type { Game, GameSystem } from '../core/game'; import { L } from '../core/i18n'; import { damp, dirToLatLon, latLonToDir, saturate, smoothstep } from '../core/math'; import type { CloudSystem } from '../render/clouds'; import { U } from '../render/shared'; import { floorAlt } from '../game/flight';
import type { CreatureCtx } from './creatures/types'; import type { VenusFilament } from './creatures/venus_filament'; import type { JupFloater } from './creatures/jup_floater'; import { makeMedium } from './creatures/flesh'; import { beatPhase, pulse } from './creatures/rhythm';

/** Leben und Wetter in den Wolkenwelten: Schwebfäden entlang der dunklen Venusschlieren, Schweberherde im Jupiter (Szene `jupiter_wolken`),
 *  Böen, wo die Wolken dicht sind, Außendruckwarnung an der Tiefengrenze. Zeichnet über clouds.addOverlay (nach den Wolken). */
export class CloudLife implements GameSystem {
  name = 'cloudlife'; /** Fäden am Auge 0..1 */ threads = 0; /** Böenstärke 0..1, Druckbelastung 0..1 */ gust = 0; stress = 0;
  readonly jupiter: Herd; private fil: VenusFilament | null = null; private busy = false; private haze = makeMedium(); private flow = new Vector3(); private last = new Vector3(); private lastRef = ''; private vel = new Vector3(); private ctx: CreatureCtx = makeCtx();
  constructor(private g: Game) { this.jupiter = new Herd(g); }
  /** für die Handlung (über clouds.scene) */ scene(id: string) { return id === 'jupiter_wolken' ? this.jupiter : null; }
  private get clouds() { return this.g.get<CloudSystem>('clouds'); }
  init() {
    const g = this.g, p = new Vector3(); g.get('scan')?.add({ id: 'schwebfaden', label: L('Fäden im Dunst', 'Threads in the haze'), log: 'leben_schwebfaden', life: true, radius: 9, range: 60, enabled: () => this.threads > 0.45, pos: () => (this.threads > 0.45 ? p.set(0, 0, -14).applyQuaternion(g.view.quat).add(g.view.pos) : null) });
  }
  onRef() { this.dropThreads(); this.jupiter.clear(); this.threads = 0; }
  update(dt: number) {
    const g = this.g, id = g.world.ref.id, s = g.ship; if (dt > 0) { if (id === 'venus') this.venus(dt); if (id === 'jupiter') this.jupiter.update(dt); if (g.mode === 'flight' && !s.landed && (id === 'venus' || g.world.ref.kind === 'gas')) this.weather(dt); else this.gust = this.stress = 0; }
  }
  // ---------- Böen und Druck ----------
  private weather(dt: number) {
    const g = this.g, s = g.ship, v = g.world.ref.id === 'venus', C = this.clouds, fl = g.get('flight') as any, t = g.time, deep = v ? smoothstep(49600, 47300, s.alt) : smoothstep(floorAlt(g.world.ref) + 9000, floorAlt(g.world.ref) + 1000, s.alt);
    /* auch klare Luft trägt Böen: Konvektionsschicht der Venus 48–60 km, Jupiter unterhalb der Wolkenobergrenze */ const air = v ? 0.55 * smoothstep(64000, 57000, s.alt) : 0.3 * smoothstep(16000, 2000, s.alt), want = saturate(Math.max((C.here ?? 0) * 1.15, air)) * (0.3 + 0.7 * Math.min(1, s.speed / 190)); this.gust = damp(this.gust, want, want > this.gust ? 1.6 : 0.7, dt); this.stress = damp(this.stress, deep, 1.5, dt);
    const lull = 0.45 + 0.55 * saturate(0.5 + 0.9 * Math.sin(t * 0.31 + 1.7 * Math.sin(t * 0.13))), k = this.gust * lull + this.stress * 0.35; if (k > 0.02) {
      if (fl) fl.shake = Math.max(fl.shake ?? 0, k * 0.34); const n = (a: number, b: number) => Math.sin(t * a + b) + 0.6 * Math.sin(t * a * 2.17 + b * 1.7);
      s.rate.x += n(1.9, 0.4) * 0.05 * k * dt; s.rate.z += n(1.5, 2.1) * 0.075 * k * dt; s.rate.y += n(1.1, 4.2) * 0.03 * k * dt; _u.copy(s.pos).normalize(); s.vel.addScaledVector(_u, n(0.9, 1.1) * 2.4 * k * dt);
    }
    if (this.stress > 0.12 && !s.warnings.includes('AUSSENDRUCK')) s.warnings.push('AUSSENDRUCK');
  }
  // ---------- Venus ----------
  private venus(dt: number) {
    const C = this.clouds, alt = this.g.altitude(this.g.view.pos), near = C.enabled && alt < 75e3; if (near && !this.fil && !this.busy && this.retry.due) void this.loadThreads(); if (this.fil && alt > 130e3) this.dropThreads();
    // außerhalb der Schlieren treiben nur vereinzelte Fäden
    const want = near ? smoothstep(0.02, 0.5, C.streakHere) * 0.94 + 0.05 * smoothstep(1800, 700, Math.abs(alt - 53200)) : 0; this.threads = this.fil ? damp(this.threads, want, 1.1, dt) : 0;
  }
  private async loadThreads() {
    this.busy = true; try { const g = this.g, { VenusFilament } = await import('./creatures/venus_filament'); const f = await VenusFilament.load(g.assets.base + 'creatures/', g.assets.gltf, { count: g.settings.quality === 'niedrig' ? 800 : 1700, box: 26, tangles: 28, medium: this.haze, droplets: 700, wind: new Vector3(0.7, 0.05, 0.25) }); if (g.world.ref.id !== 'venus') { f.dispose(); return; } f.amount = 0; f.object.visible = false; this.retry.ok(); this.fil = f; g.scene.add(f.object); this.clouds.addOverlay(f.object); void g.renderer.compileAsync(f.object, g.camera, g.scene).catch(() => { }); } catch (e) { this.retry.fail(); console.error('Schwebfäden', e); } finally { this.busy = false; }
  }
  private dropThreads() { if (!this.fil) return; this.clouds.removeOverlay(this.fil.object); this.fil.dispose(); this.fil = null; }
  late(dt: number) {
    const g = this.g, w = g.world, C = this.clouds, f = this.fil; if (!C) return; C.overlayZ = 40; if (w.ref.id === 'jupiter') this.jupiter.late(dt);
    if (!f) return; f.object.visible = this.threads > 0.01; if (!f.object.visible) { this.lastRef = ''; return; }
    // Scheinbare Strömung gedeckelt: bei Reisetempo wären die Fäden sonst nur ein Flackern
    frame(w.camera, _q); if (this.lastRef !== w.ref.id) { this.last.copy(w.camera); this.lastRef = w.ref.id; } if (dt > 0) { this.vel.copy(w.camera).sub(this.last).divideScalar(dt); const v = this.vel.length(); if (v > 1e4) this.vel.set(0, 0, 0); else this.vel.multiplyScalar(1 / (1 + v / 22)); this.flow.addScaledVector(this.vel.applyQuaternion(_q2.copy(_q).invert()), dt); for (const a of ['x', 'y', 'z'] as const) this.flow[a] -= 182 * Math.floor(this.flow[a] / 182); } this.last.copy(w.camera); // 182 = gemeinsames Vielfaches der Kachelweiten 26 und 7
    f.object.quaternion.copy(_q); f.object.position.copy(this.flow).applyQuaternion(_q).negate(); f.object.updateMatrixWorld(true);
    const inside = g.mode === 'flight' && (g.get('flight') as any)?.cam === 'cockpit'; f.amount = this.threads; f.near = inside ? 4.4 : 0.35; f.droplets = !inside; C.overlayZ = 9; const sc = U.uSunColor.value, sk = U.uAmbSky.value, k = 1 - 0.45 * C.streakHere; this.haze.extinction.setScalar(0.035); this.haze.inscatter.setRGB(0.27 * sk.r + 0.04 * sc.r, (0.25 * sk.g + 0.04 * sc.g) * k, (0.22 * sk.b + 0.035 * sc.b) * k * k); fill(this.ctx, g, f.object); f.update(dt, this.ctx);
  }
  private retry = new Retry();
}
/** Pause nach Ladefehlern: 3 s, dann doppelt so lang bis 30 s (Echtzeit) */
class Retry { private n = 0; private at = 0; get due() { return performance.now() >= this.at; } ok() { this.n = this.at = 0; } fail() { this.at = performance.now() + Math.min(30000, 3000 * 2 ** this.n++); } }

/** Schweberherde bei 1 bar. Setzt sich in freie Luft vor dem Schiff, bleibt dort, solange man in der Nähe ist. */
class Herd {
  ready = false; private want = false; private synced = 0; private syncTo = 0; private c: JupFloater | null = null; private busy = false; private placed = false; private pos = new Vector3(); private quat = new Quaternion(); private inv = new Quaternion(); private medium = makeMedium(); private off: number[] = []; private push: Vector3[] = []; private ctx = makeCtx(); private near = 0; private out = new Vector3(); private low = new Vector3(); private wait = 0;
  readonly api = { begin: () => { this.want = true; }, end: () => { this.want = false; this.syncTo = 0; }, sync: (on = true) => { this.syncTo = on ? 1 : 0; }, /** Mannschaft: wo die Herde beim Piloten steht [Breite, Länge, Abstand von der Mitte, Drehung], wievielter Platz */ where: () => (this.placed ? { v: [dirToLatLon(this.pos).lat, dirToLatLon(this.pos).lon, this.pos.length(), this.yaw], n: this.count } : null), put: (v: number[]) => { this.given = v; } };
  private yaw = 0; private count = 0; private given: number[] | null = null;
  private retry = new Retry();
  constructor(private g: Game) { }
  /** Entfernung zum nächsten Tier (m) */ get distance() { return this.placed ? this.near : Infinity; }
  /** 'schweber' = Tiermitte, 'schweber_ziel' = 220 m darunter: wer darauf zufliegt, hat das Tier über der Konsole und sieht die Fangarme von unten */
  anchor(n: string): Vector3 | null { const other = OTHERS[n]; if (other) return this.ready && this.placed ? this.world(other, new Vector3()) : null; if ((n !== 'schweber' && n !== 'schweber_ziel') || !this.ready || !this.placed) return null; if (n === 'schweber') return this.world(this.nearest(), this.out); const o = this.world(this.nearest(), this.low); return o.addScaledVector(_u.copy(o).normalize(), -220); }
  private world(i: number, out: Vector3) { return out.copy(this.c!.herd[i].position).applyQuaternion(this.quat).add(this.pos); }
  private nearest() { const s = this.g.mode === 'flight' ? this.g.ship.pos : this.g.view.pos, L = _v.copy(s).sub(this.pos).applyQuaternion(this.inv), H = this.c!.herd; let b = 0, bd = 1e12; for (let i = 0; i < H.length; i++) { if (H[i].diameter < 90) continue; const d = H[i].position.distanceTo(L); if (d < bd) { bd = d; b = i; } } this.near = bd; return b; }
  clear() { if (this.c) { const C = this.g.get<CloudSystem>('clouds'); C.clearing.r = 0; C.removeOverlay(this.c.object); this.c.dispose(); this.c = null; } this.ready = this.placed = false; this.synced = this.syncTo = 0; }
  update(dt: number) {
    const g = this.g, C = g.get<CloudSystem>('clouds'), s = g.ship, alt = g.altitude(g.view.pos); if (!C) return; if (!this.c) { if (!this.busy && this.retry.due && alt < (this.want ? 3e5 : 9e4)) void this.load(); return; } if (alt > 6e5) { this.clear(); return; } if (!this.ready) return; if (this.given) { const v = this.given; this.given = null; this.pos.copy(latLonToDir(v[0], v[1])).multiplyScalar(v[2]); this.stand(C, v[3]); }
    if (this.placed) C.clearing.r = Math.min(CLEAR, C.clearing.r + (dt * CLEAR) / 8); this.synced = damp(this.synced, this.syncTo, 0.5, dt); const H = this.c.herd; for (let i = 0; i < H.length; i++) H[i].delay = 0.05 * (this.off[i] % 1) + (1 - this.synced) * this.off[i];
    this.wait -= dt; if (!this.placed || (this.wait <= 0 && this.nearest() >= 0 && this.near > 26e3)) { if (this.wait <= 0) { this.wait = 0.5; if (C.enabled && alt < 26e3 && (!g.crew || g.crew.pilot)) this.place(C); } if (!this.placed) return; }
    // Haut gibt nach: Schiff und Tier drücken sich sanft auseinander
    if (g.mode === 'flight') { const L = _v.copy(s.pos).sub(this.pos).applyQuaternion(this.inv); for (let i = 0; i < H.length; i++) { const h = H[i], d = _d.copy(L).sub(h.position), l = d.length(), R = h.diameter * 0.5 + 9, pen = R - l; if (pen > 0 && l > 0.1) { d.divideScalar(l); this.push[i].addScaledVector(d, -Math.min(6, pen) * 0.35 * dt * (90 / h.diameter + 0.2)); d.applyQuaternion(this.quat); const vn = s.vel.dot(d); if (vn < 0) s.vel.addScaledVector(d, -vn * (1 - Math.exp(-dt * (2 + pen)))); s.vel.addScaledVector(d, Math.min(20, pen) * 1.5 * dt); } h.position.addScaledVector(this.push[i], dt); this.push[i].multiplyScalar(Math.exp(-dt * 0.35)); } }
  }
  private async load() {
    this.busy = true; try { const g = this.g, { JupFloater } = await import('./creatures/jup_floater'), low = g.settings.quality === 'niedrig'; const herd = HERD.map(([x, y, z, d]) => ({ position: new Vector3(x, y, z), diameter: d })); const c = await JupFloater.load(g.assets.base + 'creatures/', undefined, { herd, sinkers: low ? 300 : 700, sinkerBox: 420, medium: this.medium, seed: 9 });
      if (g.world.ref.id !== 'jupiter') { c.dispose(); return; } this.retry.ok(); this.c = c; this.off = herd.map((_, i) => (i * 0.618034 + 0.13) % 1); this.push = herd.map(() => new Vector3()); c.object.visible = false; g.scene.add(c.object); g.get<CloudSystem>('clouds').addOverlay(c.object); await Promise.race([g.renderer.compileAsync(c.object, g.camera, g.scene), new Promise((r) => setTimeout(r, 8000))]).catch(() => { }); this.ready = this.c === c;
    } catch (e) { this.retry.fail(); console.error('Schweber', e); } finally { this.busy = false; }
  }
  /** Freien Raum voraus suchen: wenig Wolke am Ort und auf der Sichtlinie, dahinter lieber eine dunkle Lücke als eine helle Wolkenwand, Sonne von der Seite */
  private place(C: CloudSystem) {
    C.clearing.r = 0; /* Platzsuche in den Wolken, wie sie wirklich stehen */
    const g = this.g, p = g.mode === 'flight' ? g.ship.pos : g.view.pos, up = _u.copy(p).normalize(), f = _f.set(0, 0, -1).applyQuaternion(g.mode === 'flight' ? g.ship.quat : g.view.quat); f.addScaledVector(up, -f.dot(up)); if (f.lengthSq() < 0.01) f.set(up.z, 0, -up.x); f.normalize(); const r = _r.crossVectors(f, up), R0 = p.length() - g.altitude(p); let best = -1e9;
    for (let i = 0; i < 90; i++) { const a = ((i % 15) / 14 - 0.5) * 2.0, dist = 6400 + 900 * (i % 3), h = [7000, 5500, 4200, 3000, 1500, 0][Math.floor(i / 15)]; const at = (d: number, hh: number) => _d.copy(p).addScaledVector(f, Math.cos(a) * d).addScaledVector(r, Math.sin(a) * d).setLength(R0 + hh); const h0 = Math.min(9000, g.altitude(p)); let q = -Math.abs(a) * 0.35 - (7000 - h) * 2e-4; /* möglichst auf Augenhöhe: das Schiff kommt aus 6,5 km, von oben gesehen fehlten Umriss und Fangarme */
      q -= C.density(at(dist, h)) * 5 + C.density(at(dist, h + 700)) * 2 + C.density(at(dist, h - 900)) * 2 + C.density(at(dist + 1100, h)) * 1.5 + C.density(at(dist - 1100, h)) * 2; for (let k = 1; k < 5; k++) q -= C.density(at((dist * k) / 5, h0 + ((h - h0) * k) / 5)) * 1.6; q -= 0.5 * Math.max(C.density(at(dist + 7000, h - 1500)), C.density(at(dist + 12000, h - 500))); const sun = U.uSunDir.value; q += 0.35 * (1 - Math.abs(sun.dot(f) * Math.cos(a) + sun.dot(r) * Math.sin(a))); if (q > best) { best = q; this.pos.copy(at(dist, h)); } }
    frame(this.pos, this.quat); this.inv.copy(this.quat).invert(); // Herde quer zur Blickrichtung ausrichten
    const L = _d.copy(p).sub(this.pos).applyQuaternion(this.inv); this.stand(C, Math.atan2(L.x, L.z));
  }
  private stand(C: CloudSystem, yaw: number) {
    frame(this.pos, this.quat); this.yaw = yaw; this.count++; this.quat.multiply(_q.setFromAxisAngle(_y, yaw)); this.inv.copy(this.quat).invert(); const H = this.c!.herd; for (let i = 0; i < H.length; i++) { H[i].position.set(HERD[i][0], HERD[i][1], HERD[i][2]); this.push[i].set(0, 0, 0); } this.placed = true; C.clearing.pos.copy(this.pos); this.nearest();
  }
  late(dt: number) {
    const c = this.c, g = this.g; if (!c) return; c.object.visible = this.placed; if (!this.placed) return; g.world.place(c.object, this.pos); c.object.quaternion.copy(this.quat); c.object.updateMatrixWorld(true);
    // Dunst davor kommt allein aus der Wolkenstufe (OVER in clouds.ts): this.medium bleibt klar
    const C = g.get<CloudSystem>('clouds'); if (dt > 0 || !this.near) this.nearest(); C.overlayZ = Math.max(60, this.near); fill(this.ctx, g, c.object); this.ctx.mood = this.synced > 0.5 ? 'answer' : 'calm'; c.update(dt, this.ctx);
  }
}
/** Halbmesser der Lichtung (m): reicht über den Anflug aus 7 km hinaus */ const CLEAR = 11000;
/** x quer, y Höhe, z auf den Betrachter zu, Durchmesser (m). Leittier mit Kälbern, lockerer Verband, ein Riese in der Wolke, ferne Tiere als Punkte. */
const HERD: [number, number, number, number][] = [
  [0, 0, 0, 210], [-150, -95, 95, 26], [-172, -60, 60, 17], [128, 118, 70, 34], [165, 78, 20, 12], [112, -160, 90, 21], [370, 190, -520, 128], [-560, -170, -380, 92], [-330, 330, -1150, 150], [1250, -420, -1500, 640], [760, 520, -2600, 170], [-1500, 120, -2900, 240], [-1720, 300, -3300, 110], [2700, 640, -5200, 260], [-900, 1050, -4600, 190], [-3300, -260, -6400, 330],
];
/** einzelne Tiere für mehrere Aufnahmen: ein großes weiter hinten, ein junges unter dem ersten */ const OTHERS: Record<string, number> = { schweber_2: 6, schweber_klein: 1 };
const makeCtx = (): CreatureCtx => ({ time: 0, pulse: 0, beatPhase: 0, playerPos: new Vector3(), lampPos: new Vector3(), lampDir: new Vector3(0, 0, -1), lampOn: false });
/** Y nach oben, X nach Osten */
function frame(p: Vector3, q: Quaternion) { const u = _a.copy(p).normalize(), e = _b.set(u.z, 0, -u.x); if (e.lengthSq() < 1e-6) e.set(1, 0, 0); e.normalize(); q.setFromRotationMatrix(_m.makeBasis(e, u, _c.crossVectors(e, u))); }
function fill(c: CreatureCtx, g: Game, o: Object3D) { const t = g.time; c.time = t; c.pulse = pulse(t); c.beatPhase = beatPhase(t); _n.copy(o.matrixWorld).invert(); c.playerPos.set(0, 0, 0).applyMatrix4(_n); const l = g.lamps[0]; c.lampOn = l.intensity > 0; c.lampPos.copy(l.position).applyMatrix4(_n); c.lampDir.copy(l.target.position).sub(l.position).transformDirection(_n); }
const _u = new Vector3(), _v = new Vector3(), _d = new Vector3(), _f = new Vector3(), _r = new Vector3(), _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _y = new Vector3(0, 1, 0), _q = new Quaternion(), _q2 = new Quaternion(), _m = new Matrix4(), _n = new Matrix4();
