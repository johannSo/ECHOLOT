import { Vector3 } from 'three';
import { OFFLINE } from '../../render/assets'; import { chunkStatic } from '../../render/chunk'; import { thriftyCasters } from '../../render/csm';
import type { Game, GameSystem } from '../../core/game';
import { latLonToDir } from '../../core/math';
import { PLACES } from '../../world/places';
import type { Site, SiteBase } from './common';
export type { Site } from './common';
type Mod = { default: new (g: Game, p: (typeof PLACES)[number]) => SiteBase };
const MODS = import.meta.glob<Mod>(['./*.ts', '!./index.ts', '!./common.ts']);
const NEAR = 40000, FAR = 60000;
interface Slot { id: string; body: string; dir: Vector3; site: SiteBase | null; busy: boolean; wait: ((s: Site) => void)[]; /** Fehlversuche in Folge, nächster Versuch (performance.now) */ fails: number; next: number }

/** Schauplätze: lädt ab 40 km Abstand, entlädt ab 60 km, bei Körperwechsel oder neuem Gelände. Schnittstelle: common.ts */
export class Sites implements GameSystem {
  name = 'sites'; private slots: Slot[] = [];
  constructor(private g: Game) { for (const p of PLACES) if (MODS[`./${p.id}.ts`]) this.slots.push({ id: p.id, body: p.body, dir: latLonToDir(p.lat, p.lon), site: null, busy: false, wait: [], fails: 0, next: 0 }); g.events.on('surface', () => this.dropAll()); }
  /** Löst auf, sobald die Szene steht (lädt erst in der Nähe). Das Objekt bleibt über Entladen/Neuladen hinweg dasselbe */
  whenReady(id: string): Promise<Site> { const s = this.slots.find((q) => q.id === id); if (!s) return Promise.reject(new Error('kein Schauplatz: ' + id)); return s.site?.ready ? Promise.resolve(s.site) : new Promise((r) => s.wait.push(r)); }
  /** geladener Schauplatz oder null */
  site(id: string): Site | null { const s = this.slots.find((q) => q.id === id)?.site; return s?.ready ? s : null; }
  private dropAll() { for (const s of this.slots) { if (s.site?.ready) s.site.clear(); s.fails = s.next = 0; } }
  onRef() { this.dropAll(); }
  update(dt: number) {
    const g = this.g, w = g.world, T = g.surfaceId === w.ref.id && g.surfaceReady ? g.terrain : null;
    for (const s of this.slots) {
      const here = s.body === w.ref.id && !!T && g.mode !== 'cruise', d = here ? Math.sqrt(Math.max(0, g.view.pos.distanceToSquared(_v.copy(s.dir).multiplyScalar(T!.R)))) : Infinity;
      if (s.site?.ready) { if (d > FAR || s.site.T !== T) { s.site.clear(); g.scene.remove(s.site.root); } else s.site.update?.(dt); }
      else if (d > FAR) s.fails = s.next = 0; else if (!s.busy && d < NEAR && performance.now() >= s.next) void this.load(s);
    }
  }
  private async load(s: Slot) {
    const g = this.g, T = g.terrain!; s.busy = true; try {
      if (!s.site) s.site = new (await MODS[`./${s.id}.ts`]()).default(g, PLACES.find((p) => p.id === s.id)!); const q = s.site; q.locate(T); await q.build(); if (g.terrain !== T || g.world.ref.id !== s.body) { q.clear(); return; }
      chunkStatic(q.root, (o) => q.own(o)); thriftyCasters(q.root); g.scene.add(q.root); q.frame(); await compile(g, q); if (g.terrain !== T || g.world.ref.id !== s.body) { q.clear(); g.scene.remove(q.root); return; }
      q.ready = true; q.root.visible = true; s.fails = 0; g.events.emit('site', { id: s.id }); for (const r of s.wait.splice(0)) r(q);
    } catch (e) { s.next = performance.now() + Math.min(30000, 1000 * 2 ** ++s.fails); if (s.fails === 2) g.get('ui')?.notify?.(OFFLINE, 'warn'); console.error('Schauplatz', s.id, e); s.site?.clear(); if (s.site) g.scene.remove(s.site.root); } finally { s.busy = false; }
  }
  late(dt: number) {
    let ind = 1; for (const s of this.slots) if (s.site?.ready) { s.site.frame(); s.site.late?.(dt); ind = Math.min(ind, s.site.indoor); }
    // Umgebungslicht der Standardmaterialien (Figur, Schiff) folgt der Himmelssicht am Spieler
    const S = this.g.scene; if (ind < 0.999 || this.dim) { S.environmentIntensity += (ind - S.environmentIntensity) * Math.min(1, dt * 5); this.dim = ind < 0.999 || S.environmentIntensity < 0.995; if (!this.dim) S.environmentIntensity = 1; }
  }
  private dim = false;
}
/** Programme vor dem ersten Bild übersetzen, sonst ruckt es beim Anflug */
async function compile(g: Game, s: SiteBase) { const r = g.renderer, v = s.root.visible; s.root.visible = true; try { await Promise.race([r.compileAsync(s.root, g.camera, g.scene), new Promise((q) => setTimeout(q, 8000))]); } catch (e) { console.warn('Vorübersetzen', e); } s.root.visible = v; }
const _v = new Vector3();
