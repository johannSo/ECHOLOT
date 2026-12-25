import { Vector3, type BufferGeometry, type Mesh, type Object3D } from 'three';
import type { CrewGame, MarkApi, Slot } from './types'; import { SiteRef, type PosFn } from '../story/ctx'; import { L } from '../core/i18n';
/** Urteil über einen Landeplatz (docs/CREW.md 5.5). slope in rad: darunter steht das Schiff ruhig; aufsetzen kann es bis 0,36 (flight.ts) */ export const LAND = { slope: 0.17, site: 14, far: 160 };
/** Hier wird nach der Landung gearbeitet (Anker, Ersatz in m Ost/Nord wie in den Etappen): Stünde das Schiff darauf, läge die Leiter vor dem Ding. Gilt auch, solange der Schauplatz noch lädt */ const WORK: Record<string, [string, number, number]> = { daedalus: ['rack', 22, 14], conamara: ['capsule', 55, 25], damascus: ['crack', 45, 40], ligeia: ['shore', 60, 40], triton_feld: ['klopfer', 26, 46] }, CLEAR = 24;
/** Landemarke der Köpfe samt Urteil. Jeder Rechner urteilt selbst, aus demselben Gelände; gilt die Marke, ist sie für alle das Ziel, auch für die Landeautomatik */
export class Mark implements MarkApi {
  name = 'mark'; private pos: Vector3 | null = null; private at: PosFn = () => this.pos; private from: Slot = 0; private shown = false; private work: { id: string; at: PosFn } | null = null; /** letztes Urteil in Worten (Anzeige am Kopf) */ verdict: { text: string; ok: boolean; t: number } | null = null;
  constructor(readonly g: CrewGame) { }
  init() { const e = this.g.events; e.on('touchdown', () => this.down()); e.on('story', () => this.clear()); }
  onRef() { this.clear(); }
  landing(): PosFn | null { return this.pos ? this.at : null; }
  clear(): void { this.pos = null; if (this.shown) { this.shown = false; this.g.get('ui')?.marker?.('landung', null); } }
  /** wird gerade ein Landeplatz gesucht? */ private get wanted() { const g = this.g, S = g.get('story'); return g.mode === 'flight' && !g.ship.landed && !!g.terrain && g.surfaceId === g.world.ref.id && g.world.ref.landable && (!!S?.landTarget || S?.goal?.kind === 'land' || !!S?.done); }
  take(from: Slot, pos: Vector3): boolean {
    if (!this.wanted) return false; const g = this.g, C = g.crew, m = C.members.find((x) => x.slot === from); if (!m || m.lost || m.body || !Number.isFinite(pos.lengthSq())) return false; const T = g.terrain!, p = pos.clone().setLength(g.world.ref.R + T.heightAt(_n.copy(pos).normalize())), no = this.judge(p), say = (t: string) => (m.me ? t : `${m.name}: ${t}`);
    if (no) { if (m.me) { this.verdict = { text: no, ok: false, t: g.time }; g.get('ui')?.notify?.(no); } return false; } this.pos = p; this.from = from; const t = L('Flach genug', 'Flat enough'); if (m.me) this.verdict = { text: t, ok: true, t: g.time }; g.get('ui')?.notify?.(m.me ? t : say(L('Hier landen. Flach genug', 'Land here. Flat enough')));
    const A = g.get('flight')?.auto; if (C.pilot && A && !A.remote && g.ship.radarAlt > 60) A.target = p.clone(); /* so tief sucht die Automatik nicht mehr um */ if (!g.get('story')?.landTarget) { this.shown = true; g.get('ui')?.marker?.('landung', { pos: this.at, label: L('Landeplatz', 'Landing spot'), kind: 'target', minDist: 15 }); } return true;
  }
  /** null = gut, sonst der Grund */
  private judge(p: Vector3): string | null {
    const g = this.g, S = g.get('story') as any, T = g.terrain!, sea = T.field?.seaLevel, pid = S?.landPlace as string | null | undefined, pad = pid ? (S.ctx?.pad?.(pid)?.() as Vector3 | null) : null; if (pad && pad.distanceTo(p) > LAND.far) return L('Zu weit weg', 'Too far');
    if (sea !== undefined && p.length() - g.world.ref.R < sea + 0.5) return L('Da ist kein fester Boden', 'There is no solid ground there'); if (this.solid(p) || (pid && this.busy(pid, p))) return L('Zu nah an der Station', 'Too close to the site'); const up = _u.copy(p).normalize(); /* unter dem ganzen Schiff, nicht nur in der Mitte */ let s = Math.acos(Math.min(1, T.normalAt(p, 5, _n).dot(up))); _e.set(up.z, 0, -up.x); if (_e.lengthSq() < 1e-6) _e.set(1, 0, 0); _e.normalize(); _f.crossVectors(up, _e); for (let k = 0; k < 4; k++) { const a = (k * Math.PI) / 2, q = _q.copy(p).addScaledVector(_e, Math.cos(a) * 5).addScaledVector(_f, Math.sin(a) * 5); s = Math.max(s, 0.8 * Math.acos(Math.min(1, T.normalAt(q, 3, _n).dot(up)))); } return s > LAND.slope ? L('Zu steil', 'Too steep') : null;
  }
  /** zu dicht an der Stelle, an der gleich alle arbeiten? */ private busy(pid: string, p: Vector3): boolean { const w = WORK[pid]; if (!w) return false; if (this.work?.id !== pid) this.work = { id: pid, at: new SiteRef(this.g.get('story') as any, pid).at(w[0], w[1], w[2]) }; const q = this.work.at(); return !!q && q.distanceTo(p) < CLEAR; }
  /** Bauten des Schauplatzes, aufgestellte Posten, Maschinen näher als erlaubt */
  private solid(p: Vector3): boolean {
    const g = this.g, E = g.get('eva'); for (const c of (E?.colliders ?? []) as Set<{ mesh: Mesh; origin: Vector3 }>) { const geo = c.mesh.geometry as BufferGeometry; if (!geo?.boundingSphere) geo?.computeBoundingSphere?.(); if (!geo?.boundingSphere) continue; let root: Object3D = c.mesh; while (root.parent && root.parent.type !== 'Scene') root = root.parent; c.mesh.updateWorldMatrix(true, false); const k = c.mesh.matrixWorld.getMaxScaleOnAxis(), r = geo.boundingSphere.radius * k; if (r > 60) continue; /* Fels und Höhlen sind Boden, kein Bau */ if (_q.copy(geo.boundingSphere.center).applyMatrix4(c.mesh.matrixWorld).add(c.origin).sub(root.position).distanceTo(p) < r + LAND.site) return true; }
    for (const m of g.get('machines')?.list?.values?.() ?? []) if (m.placed && m.pos.distanceTo(p) < LAND.site) return true; return false;
  }
  private down() { const p = this.pos; if (!p) return; const g = this.g, up = _u.copy(p).normalize(), d = _q.copy(g.ship.pos).sub(p); d.addScaledVector(up, -d.dot(up)); const m = Math.round(d.length()); if (m < 400) g.get('ui')?.notify?.(m < 2 ? L('Genau auf der Marke', 'Right on the mark') : L(`${m} m neben der Marke`, `${m} m from the mark`)); if (this.shown) this.clear(); }
}
const _n = new Vector3(), _u = new Vector3(), _e = new Vector3(), _f = new Vector3(), _q = new Vector3();
