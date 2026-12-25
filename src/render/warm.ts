import { BufferAttribute, BufferGeometry, Mesh, PlaneGeometry, Scene, type Material, type Object3D } from 'three';
import type { Game } from '../core/game';
/** Programme vorab übersetzen, damit der erste Schlag, Riss oder Blitz kein Bild kostet: stößt nur an, der Treiber arbeitet nebenher. Wirkt nur, solange dieselben Materialien weiterleben. Durchsichtige zweiseitige Materialien dazu mit `forceSinglePass`, sonst zeichnet three sie in zwei Durchgängen mit zwei Programmen */
export function warm(g: Game, ...list: Object3D[]) { for (const o of list) try { g.renderer?.compile?.(o, g.camera, g.scene); } catch (e) { console.warn('Vorab übersetzen', o.name, e); } }
/* three unterscheidet Programme nach vorhandenen Attributen (Lage, Normale) und Zahl der Lichter: die Stellvertreter müssen darin dem echten Netz gleichen */
let dot: BufferGeometry | null = null, quad: PlaneGeometry | null = null;
/** Material, dessen Netz erst später entsteht (eigene Attribute ohne Normalen) */ export function warmMaterial(g: Game, m: Material) { if (!dot) { dot = new BufferGeometry(); dot.setAttribute('position', new BufferAttribute(new Float32Array(9), 3)); } warm(g, new Mesh(dot, m)); }
/** Vollbildpass (Pipeline.draw): eigene Szene ohne Lichter */ export function warmPass(g: Game, m: Material) { const s = new Scene(); s.add(new Mesh((quad ??= new PlaneGeometry(2, 2)), m)); warmScene(g, s); }
/** eigene Szene ohne Lichter */ export function warmScene(g: Game, s: Scene) { try { g.renderer?.compile?.(s, g.camera); } catch (e) { console.warn('Vorab übersetzen', e); } }
