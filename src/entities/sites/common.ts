/** Schauplätze – gemeinsame Basis und Werkzeuge.
 *
 *  NEUEN SCHAUPLATZ SCHREIBEN: Datei `src/entities/sites/<placeId>.ts`, Dateiname = id aus world/places.ts, `export default class X extends SiteBase`.
 *  index.ts findet sie von selbst (import.meta.glob) und lädt/entlädt sie nach Abstand. Es gibt je Ort genau ein Objekt für die ganze Spielzeit:
 *  Spielzustand (offen/geschlossen …) in Feldern der Klasse halten und am Ende von build() anwenden – die Szene kann entladen und neu gebaut werden.
 *
 *    class SiteBase implements Site
 *      root: Group            alles Sichtbare hier hinein; Achsen lokal: X = Ost, Y = oben, Z = SÜD, Ursprung = Boden am Ort (places.ts), Meter
 *      origin, quat           wahre Lage des Ursprungs (Doubles, Ref-Achsen) und Drehung lokal → Ref
 *      api: any               Methoden für die Story (docs/STORY_HOOKS.md); im Konstruktor belegen, sie dürfen vor build() gerufen werden
 *      async build()          einmal je Laden: Modelle holen, root füllen, Anker/Hindernisse/LOD anmelden. Danach werden Shader vorab übersetzt
 *      update(dt), late(dt)   nur solange geladen; late: Kamera steht fest, root ist schon gesetzt (matrixWorld aktuell)
 *      clear()                räumt root, Hindernisse, own(...) ab; bei eigenen Zuständen überschreiben und super.clear() rufen
 *    Boden:   ground(x,z) → lokales y des Geländes (inkl. Kugelkrümmung); normal(x,z,out); alb(x,z) Helligkeitskanal; put(obj,x,z,{h,rot,tilt,sink}) auf den Boden setzen
 *    Punkte:  toWorld(x,y,z,out) lokal → wahr · toLocal(p,out) wahr → lokal · setAnchor(name,x,z,h=0) auf dem Boden · setAnchorAt(name,x,y,z) frei
 *    Laden:   model('props/x.glb') → eigene Kopie der Szene (geteilte Geometrie/Materialien, wird NICHT entsorgt) · own(...) = bei clear() entsorgen
 *    Dinge:   solid(mesh, surface) = Hindernis/begehbar für eva (BVH), unsichtbar schalten bleibt dem Aufrufer · lod(obj, bis, ab=0) sichtbar nur in diesem Kameraabstand
 *             clearRocks(x,z,r) = hier kein Streugeröll · shadow(obj, wirft, empfängt) · ctx(obj, stimmen) = CreatureCtx in Objektachsen (Spieler, Lampe, Puls)
 *    Boden & Fels mit GENAU dem Look des Geländes (gleiche Farbe, Körnung, Reflexion, Schatten – keine Naht):
 *             groundPatch({x0,z0,w,d,step,height(x,z,y0),occ?,hole?}) → Mesh: eigenes Bodenstück (Sandkeil, Höhlenboden, Trampelpfad). height() bekommt die Geländehöhe
 *                 und gibt die neue zurück; am Rand leicht UNTER y0 enden lassen, dann ist der Übergang unsichtbar. `hole` = Quads weglassen
 *             rockMat({map, normalMap, …}) → Material für GLB-Felsen/Eisblöcke: Fuß und Staubauflage nehmen die örtliche Bodenfarbe an.
 *                 Geometrien dafür mit prepRock(mesh|geometry, matrix) vorbereiten (Attribut aG: Höhe über Boden, Himmelsanteil, Bodenhelligkeit)
 *             rockField({glb, items:[{x,z,size,rot?,v?,sink?,squash?}]}) → ein Mesh (1 Draw Call) aus Steinen eines Satzes + Hindernis für die großen
 *             occ-Volumen: `vol: await this.volume(url aus import './data/x_occ.bin?url', {min,max,grid,matrix})` an groundPatch/rockMat geben → Himmelslicht im Inneren von Höhlen/Spalten
 *                 stimmt je Pixel (gebacken mit tools/sites/bake_occ.mjs); vol.open(p) = Offenheit 0..1 auf der CPU, damit dimmt index die Umgebung der Figur (site.indoor)
 *             ruts([[x,z]…]) Fahrspur · prints(wege, einzelne) alte Stiefelspuren · cable(punkte, r) Kabel am Boden · tube, smoothPath, merge, pick
 *             new SkyMap(g, this) + SKYMAP_GLSL: echter Himmel als Spiegelbild (update() je Bild)
 *    Grube/Hügel im Gelände: Pad mit `add: true` in places.ts (Feld pads des Ortes) – hebt/senkt additiv um `raise`, Rechteck hx/hz mit Drehung rot, Rand r0…r1, Versatz off [O, N].
 *             Beispiel Spalte: { lat, lon, add: true, off: [45, 40], hx: 7, hz: 31, r0: 1, r1: 5, raise: -27 }. Kollision nimmt überall die höhere Fläche von Gelände und Mesh.
 */
import { DataUtils, HalfFloatType, OrthographicCamera, PlaneGeometry, RepeatWrapping, Scene, WebGLRenderTarget, CustomBlending, DstColorFactor, InstancedBufferAttribute, InstancedBufferGeometry, Sphere, Vector2, ZeroFactor, BufferAttribute, BufferGeometry, Color, Data3DTexture, LinearFilter, Matrix3, RGBAFormat, FrontSide, Group, Matrix4, Mesh, MeshStandardMaterial, Object3D, Quaternion, Side, ShaderMaterial, Texture, Vector3, Vector4 } from 'three';
import type { Game } from '../../core/game';
import { Assets } from '../../render/assets';
import type { Place } from '../../world/places';
import type { Terrain } from '../../render/terrain';
import { CSM_SEL, FARSH_GLSL, SURF_GLSL } from '../../render/terrain';
import { ATMO_COMMON, ATMO_LUT_FN } from '../../render/atmosphere';
import { LAMP_GLSL, NOISE_GLSL, U } from '../../render/shared';
import { dirToCube, FACE_U } from '../../world/height';
import { eastNorth, latLonToDir, smoothstep } from '../../core/math';
import type { Collider, Surface } from '../../game/eva';
import { beatPhase, pulse, type CreatureCtx } from '../creatures';

export interface Site { place: Place; origin: Vector3; quat: Quaternion; /** wahre Position oder null (unbekannt/nicht geladen) */ anchor(name: string): Vector3 | null; api: any; ready: boolean }
export interface PatchOpts { x0: number; z0: number; w: number; d: number; step: number; /** neue Höhe (lokales y); y0 = Gelände */ height(x: number, z: number, y0: number): number; /** Himmelsanteil 0..1 */ occ?(x: number, z: number): number; /** true = hier keine Fläche */ hole?(x: number, z: number): boolean; surface?: Surface | null; name?: string; vol?: OccVolume }
export interface RockMatOpts { map: Texture; normalMap: Texture; orm?: Texture | null; /** mittlere lineare Leuchtdichte der Farbtextur */ mean?: number; /** 0 = eigene Farbe, 1 = ganz Bodenfarbe (Textur nur als Helligkeit) */ tint?: number; gain?: number; dust?: number; /** Staubkeil am Fuß bis zu dieser Höhe (m) */ foot?: number; vertexColors?: boolean; bump?: number; /** Eis: Lichtstreuung */ sss?: number; rough?: number; spec?: number; side?: Side; color?: [number, number, number]; vol?: OccVolume; /** gegen sichtbare Kacheln: zwei versetzte Proben, Stärke der Schichttönung, senkrechter Maßstab (1/m) */ strata?: [number, number]; /** Sickerstelle: Mittelpunkt (lokal) und Radius, feuchter Glanz in senkrechten Rinnspuren */ wet?: [number, number, number, number] }
export interface RockItem { x: number; z: number; size: number; rot?: number; /** Variante */ v?: number; /** Einsinktiefe als Anteil der Größe */ sink?: number; squash?: number; /** Höhe statt Gelände */ y?: number; occ?: number }

export abstract class SiteBase implements Site {
  readonly root = new Group(); readonly origin = new Vector3(); readonly quat = new Quaternion(); api: any = {}; ready = false; /** gerade im Aufbau/geladen für dieses Gelände */ T: Terrain | null = null;
  private inv = new Quaternion(); private anchors = new Map<string, Vector3>(); private lods: { o: Object3D; near: number; far: number }[] = []; private cols: Collider[] = []; private owned: { dispose(): void }[] = []; /** geteilte GLB-Szenen, deren Grafikspeicher clear() freigibt */ private shared = new Set<Object3D>(); private rocks: { c: Vector3; r: number }[] = [];
  constructor(readonly g: Game, readonly place: Place) { this.root.name = 'site_' + place.id; this.root.visible = false; }
  abstract build(): Promise<void>;
  update?(dt: number): void; late?(dt: number): void;
  /** Lage aus dem Gelände bestimmen (ruft index.ts vor build) */
  locate(T: Terrain) { this.T = T; const u = latLonToDir(this.place.lat, this.place.lon), { east, north } = eastNorth(u); this.origin.copy(u).multiplyScalar(T.R + T.heightAt(u)); this.quat.setFromRotationMatrix(new Matrix4().makeBasis(east, u, north.negate())); this.inv.copy(this.quat).invert(); this.root.quaternion.copy(this.quat); this.root.position.copy(this.origin).sub(this.g.world.camera); this.root.updateMatrixWorld(true); }
  clear() {
    this.ready = false; this.root.visible = false; for (const c of this.cols) this.g.get('eva')?.colliders.delete(c); const R = this.g.get('rocks'); for (const q of this.rocks) R?.exclude?.delete(q); if (this.rocks.length) R?.refresh?.();
    for (const o of this.owned) o.dispose(); for (const m of this.shared) Assets.release(m); this.shared.clear(); this.cols = []; this.rocks = []; this.owned = []; this.lods = []; this.anchors.clear(); this.root.clear(); this.T = null;
  }

  // ---------- Punkte ----------
  toWorld(x: number, y: number, z: number, out = new Vector3()) { return out.set(x, y, z).applyQuaternion(this.quat).add(this.origin); }
  toLocal(p: Vector3, out = new Vector3()) { return out.copy(p).sub(this.origin).applyQuaternion(this.inv); }
  dirToWorld(v: Vector3) { return v.applyQuaternion(this.quat); } dirToLocal(v: Vector3) { return v.applyQuaternion(this.inv); }
  /** Sonnenrichtung in lokalen Achsen */ sunLocal(out = new Vector3()) { return this.dirToLocal(out.copy(this.g.world.sunDir)); }
  anchor(name: string): Vector3 | null { const a = this.anchors.get(name); return a && this.ready ? this.toWorld(a.x, a.y, a.z) : null; }
  setAnchor(name: string, x: number, z: number, h = 0) { this.setAnchorAt(name, x, this.ground(x, z) + h, z); }
  setAnchorAt(name: string, x: number, y: number, z: number) { this.anchors.set(name, new Vector3(x, y, z)); }
  /** Bodenhöhe als lokales y unter/über (x,z) */
  ground(x: number, z: number): number { const T = this.T!, p = this.toWorld(x, 0, z, _a), l = p.length(); const h = T.field.height(p.x / l, p.y / l, p.z / l, 0.3); p.multiplyScalar((T.R + h) / l); return this.toLocal(p, _b).y; }
  /** Helligkeitskanal des Bodens −1..1 an der Stelle */
  alb(x: number, z: number) { this.ground(x, z); return this.T!.field.alb; }
  normal(x: number, z: number, out = new Vector3(), e = 0.4) { const a = this.ground(x + e, z) - this.ground(x - e, z), b = this.ground(x, z + e) - this.ground(x, z - e); return out.set(-a, 2 * e, -b).normalize(); }
  /** Objekt auf den Boden stellen; tilt 0..1 = Anpassung an die Hangneigung, rot um die Hochachse (0 = wie modelliert, Vorderseite +Z = Süd), h Zusatzhöhe */
  put<O extends Object3D>(o: O, x: number, z: number, p: { h?: number; rot?: number; tilt?: number; e?: number } = {}): O {
    o.position.set(x, this.ground(x, z) + (p.h ?? 0), z); o.quaternion.setFromAxisAngle(_y, p.rot ?? 0); if (p.tilt) { this.normal(x, z, _n, p.e ?? 0.6).lerp(_y, 1 - p.tilt).normalize(); o.quaternion.premultiply(_q.setFromUnitVectors(_y, _n)); } if (!o.parent) this.root.add(o); o.updateMatrixWorld(true); return o; }

  // ---------- Anmelden ----------
  /** eigene Kopie der GLB-Szene; Geometrien und Materialien bleiben geteilt im Assetspeicher */
  async model(path: string): Promise<Group> { const m = await this.g.assets.model(path); this.shared.add(m.scene); const s = m.scene.clone(true); s.updateMatrixWorld(true); return s; }
  own<X extends { dispose(): void }>(o: X): X { this.owned.push(o); return o; }
  solid(mesh: Mesh, surface: Surface = 'rock') { const c: Collider = { mesh, origin: this.origin, surface }; this.cols.push(c); this.g.get('eva')?.colliders.add(c); return c; }
  lod(o: Object3D, far: number, near = 0) { this.lods.push({ o, near, far }); }
  clearRocks(x: number, z: number, r: number) { const q = { c: this.toWorld(x, this.ground(x, z), z), r }; this.rocks.push(q); const R = this.g.get('rocks'); R?.exclude?.add(q); R?.refresh?.(); }
  shadow(o: Object3D, cast = true, receive = true) { o.traverse((m) => { if ((m as Mesh).isMesh) { m.castShadow = cast; m.receiveShadow = receive; } }); return o; }
  /** Eingaben für Kreaturen in den Achsen von o; Vektoren werden wiederverwendet */
  ctx(o: Object3D, voices = 1, mood?: CreatureCtx['mood']): CreatureCtx {
    const g = this.g, c = this._ctx, L = g.lamps[0]; o.updateWorldMatrix(true, false); _m.copy(o.matrixWorld).invert(); c.time = g.time; c.pulse = pulse(g.time, voices); c.beatPhase = beatPhase(g.time); c.mood = mood;
    c.playerPos.copy(g.mode === 'eva' && g.get('eva')?.active ? g.get('eva').pos : g.view.pos).sub(g.world.camera).applyMatrix4(_m); c.lampOn = !!L && L.intensity > 1e-7; c.lampPos.copy(L.position).applyMatrix4(_m); c.lampDir.copy(L.target.position).sub(L.position).transformDirection(_m); return c; }
  private _ctx: CreatureCtx = { time: 0, pulse: 0, beatPhase: 0, playerPos: new Vector3(), lampPos: new Vector3(), lampDir: new Vector3(0, 0, -1), lampOn: false };
  /** ruft index.ts jedes Bild vor late() */
  frame() { const C = this.g.world.camera; this.root.position.copy(this.origin).sub(C); this.root.updateMatrixWorld(true); for (const l of this.lods) { _a.setFromMatrixPosition(l.o.matrixWorld); const d = _a.length(); l.o.visible = d < l.far && d >= l.near; } }

  /** Offenheit zum Himmel 0..1 am Spieler; <1 dimmt Umgebungslicht der Standardmaterialien (Figur). Setzt der Schauplatz in late() */ indoor = 1;
  async volume(url: string, o: VolOpts): Promise<OccVolume> {
    const r = await fetch(url), raw = await r.blob(), d = new Uint8Array(await new Response(raw.stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer()); if (d.length !== o.grid[0] * o.grid[1] * o.grid[2] * 8) throw new Error(`${url}: falsche Größe`); return this.own(new OccVolume(d, o, this.quat)); }

  /** Umgebungslicht einzelner Standardmaterialien (Lebewesen in Höhlen) dimmen; in late() rufen, weil das Umgebungsbild neu gerechnet wird */
  dimEnv(o: Object3D, k: number) { const e = this.g.scene.environment; for (const c of o.children) { const m = (c as Mesh).material as MeshStandardMaterial | undefined; if (m && 'envMapIntensity' in m) { m.envMap = e; m.envMapIntensity = k; } } }

  // ---------- Boden ----------
  /** Eigenes Bodenstück mit dem Material des Geländes (siehe Kopf) */
  groundPatch(o: PatchOpts): Mesh {
    const nx = Math.max(1, Math.round(o.w / o.step)), nz = Math.max(1, Math.round(o.d / o.step)), N = (nx + 1) * (nz + 1), P = new Float32Array(N * 3), D = new Float32Array(N * 3), D2 = new Float32Array(N * 2), G = new Float32Array(N * 3), T = this.T!, R = T.R, idx: number[] = [];
    let bu = NaN, bv = 0, cu = 0, cv = 0, face = 0; const k = (Math.PI / 4) * R;
    for (let j = 0, i = 0; j <= nz; j++) for (let a = 0; a <= nx; a++, i++) { const x = o.x0 + (o.w * a) / nx, z = o.z0 + (o.d * j) / nz, y0 = this.ground(x, z), al = T.field.alb, y = o.height(x, z, y0); P[i * 3] = x; P[i * 3 + 1] = y; P[i * 3 + 2] = z;
      const w = this.toWorld(x, y, z, _a), l = w.length(), c = dirToCube(w.x / l, w.y / l, w.z / l); if (Number.isNaN(bu)) { face = c.f; bu = Math.floor((c.u * k) / 1024) * 1024; bv = Math.floor((c.v * k) / 1024) * 1024; cu = mod(bu, 2097152) - bu; cv = mod(bv, 2097152) - bv; }
      D[i * 3] = c.u * k - bu; D[i * 3 + 1] = c.v * k - bv; D[i * 3 + 2] = l - R; D2[i * 2] = c.u * k + cu; D2[i * 2 + 1] = c.v * k + cv; G[i * 3] = al; G[i * 3 + 1] = o.occ ? o.occ(x, z) : 1; }
    for (let j = 0; j < nz; j++) for (let a = 0; a < nx; a++) { if (o.hole?.(o.x0 + (o.w * (a + 0.5)) / nx, o.z0 + (o.d * (j + 0.5)) / nz)) continue; const i = j * (nx + 1) + a, q = i + nx + 1; if ((a + j) & 1) idx.push(i, q, i + 1, i + 1, q, q + 1); else idx.push(i, q, q + 1, i, q + 1, i + 1); }
    // Hohlraumterm wie im Geländearbeiter: Krümmung über den Punktabstand
    for (let j = 1; j < nz; j++) for (let a = 1; a < nx; a++) { const i = j * (nx + 1) + a, Y = (q: number) => P[q * 3 + 1]; G[i * 3 + 2] = Math.max(-1, Math.min(1, ((Y(i) * 4 - Y(i + 1) - Y(i - 1) - Y(i + nx + 1) - Y(i - nx - 1)) / (4 * o.step)) * 3)); }
    const geo = new BufferGeometry(); geo.setAttribute('position', new BufferAttribute(P, 3)); geo.setAttribute('aDet', new BufferAttribute(D, 3)); geo.setAttribute('aDet2', new BufferAttribute(D2, 2)); geo.setAttribute('aG', new BufferAttribute(G, 3)); geo.setIndex(idx); geo.computeVertexNormals(); geo.computeBoundingSphere();
    const mat = groundMat(T, face, o.vol), m = new Mesh(geo, mat); m.name = o.name ?? 'patch'; m.castShadow = false; m.receiveShadow = true; m.renderOrder = 5; this.own(geo); this.own(mat); this.root.add(m); if (o.surface !== null) this.solid(m, o.surface ?? this.g.get('eva')?.surface ?? 'regolith'); return m;
  }

  // ---------- Alte Spuren, Kabel ----------
  /** Fahrspur entlang Punkten [Ost, Süd]: liegt als Abzug auf dem Gelände und moduliert nur dessen Licht. Textur: Fahrt entlang V */
  async ruts(pts: [number, number][], o: { width?: number; normal?: string; color?: string; strength?: number } = {}): Promise<Mesh> {
    const W = o.width ?? 2.6, a = this.g.assets, [c, n] = await Promise.all([a.texture(o.color ?? 'props/rover_tracks_c.webp', { srgb: false, repeat: true, aniso: 8 }), a.texture(o.normal ?? 'props/rover_tracks_n.webp', { srgb: false, repeat: true, aniso: 8 })]), P: number[] = [], N: number[] = [], T: number[] = [], uv: number[] = [], K: number[] = [], idx: number[] = [], path = smoothPath(pts, 0.4), X = 8; let len = 0;
    path.forEach((q, i) => { const e = path[Math.min(path.length - 1, i + 1)], b = path[Math.max(0, i - 1)], dx = e[0] - b[0], dz = e[1] - b[1], l = Math.hypot(dx, dz) || 1, rx = -dz / l, rz = dx / l; if (i) len += Math.hypot(q[0] - path[i - 1][0], q[1] - path[i - 1][1]); const k = Math.min(1, i / 8, (path.length - 1 - i) / 8);
      for (let j = 0; j <= X; j++) { const s = (j / X - 0.5) * W, x = q[0] + rx * s, z = q[1] + rz * s; P.push(x, this.ground(x, z), z); this.normal(x, z, _n, 0.4); N.push(_n.x, _n.y, _n.z); T.push(rx, 0, rz); uv.push(j / X, len / W); K.push(k); if (i && j) { const v = i * (X + 1) + j; idx.push(v, v - 1, v - X - 2, v, v - X - 2, v - X - 1); } } });
    const g = this.own(new BufferGeometry()); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setAttribute('normal', new BufferAttribute(new Float32Array(N), 3)); g.setAttribute('aT', new BufferAttribute(new Float32Array(T), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(uv), 2)); g.setAttribute('aK', new BufferAttribute(new Float32Array(K), 1)); g.setIndex(idx); g.computeBoundingSphere();
    const m = new Mesh(g, this.own(rutMaterial(this.T!, c, n, o.strength ?? 1))); m.renderOrder = 5; m.receiveShadow = true; m.name = 'fahrspur'; this.root.add(m); return m;
  }
  /** Alte Stiefelspuren: Schritte entlang Punkten [Ost, Süd]; `extra` = einzelne Tritte [x, z, Richtung] */
  prints(paths: [number, number][][], extra: [number, number, number][] = [], rnd: () => number = Math.random): Mesh | null {
    const mat = this.g.get('footprints')?.material as ShaderMaterial | undefined; if (!mat) return null; const S: [number, number, number, number][] = [];
    for (const q of paths) { const p = smoothPath(q, 0.08); let acc = 0, left = 1; for (let i = 1; i < p.length; i++) { const dx = p[i][0] - p[i - 1][0], dz = p[i][1] - p[i - 1][1], l = Math.hypot(dx, dz); acc += l; if (acc < 0.62 + 0.2 * rnd()) continue; acc = 0; left = -left; const s = left * (0.1 + 0.05 * rnd()), a = Math.atan2(dx, -dz) + (rnd() - 0.5) * 0.22 + left * 0.1; S.push([p[i][0] - (dz / l) * s, p[i][1] + (dx / l) * s, a, left]); } }
    for (const e of extra) S.push([e[0], e[1], e[2], rnd() < 0.5 ? -1 : 1]); const n = S.length, g = this.own(new InstancedBufferGeometry()), I = [new Float32Array(n * 3), new Float32Array(n * 3), new Float32Array(n * 3), new Float32Array(n * 4)];
    g.setAttribute('position', new BufferAttribute(new Float32Array([-0.5, -0.5, 0, 0.5, -0.5, 0, 0.5, 0.5, 0, -0.5, 0.5, 0]), 3)); g.setIndex([0, 1, 2, 0, 2, 3]); let R = 0;
    S.forEach(([x, z, a, l], i) => { I[0].set([x, this.ground(x, z), z], i * 3); R = Math.max(R, Math.hypot(x, z)); this.dirToWorld(_a.set(Math.sin(a), 0, -Math.cos(a))).toArray(I[1], i * 3); this.dirToWorld(this.normal(x, z, _n, 0.25)).toArray(I[2], i * 3); I[3].set([l, 0.72 + 0.2 * rnd(), -1e3, l * (0.2 + 0.8 * rnd())], i * 4); });
    ['iPos', 'iDir', 'iNrm', 'iPar'].forEach((k, i) => g.setAttribute(k, new InstancedBufferAttribute(I[i], i === 3 ? 4 : 3))); g.instanceCount = n; g.boundingSphere = new Sphere(new Vector3(), R + 2); const m = new Mesh(g, mat); m.renderOrder = 6; m.receiveShadow = true; m.name = 'alte_spuren'; this.root.add(m); return m;
  }
  /** Kabel am Boden als Geometrie (mehrere mit merge() verbinden) */
  cable(pts: [number, number][], r: number, o: { step?: number; sink?: number; wander?: number; seed?: number; /** Höhe über Boden an Anfang/Ende */ h0?: number; h1?: number } = {}): BufferGeometry {
    const p = smoothPath(pts, o.step ?? 0.45), s = o.seed ?? 0, w = o.wander ?? 0.12; return tube(p.map(([x, z], i) => { const k = i / (p.length - 1), b = Math.sin(Math.PI * k), X = x + w * b * Math.sin(i * 0.31 + s) + w * 0.5 * b * Math.sin(i * 0.83 + s * 2.1), Z = z + w * b * Math.cos(i * 0.27 + s * 1.7); return new Vector3(X, this.ground(X, Z) + r * (1 - (o.sink ?? 0.7) * (0.5 + 0.5 * Math.sin(i * 0.19 + s))) + (o.h0 ?? 0) * Math.max(0, 1 - k * p.length / 3) + (o.h1 ?? 0) * Math.max(0, 1 - (1 - k) * p.length / 3), Z); }), r, 6);
  }

  // ---------- Fels ----------
  rockMat(o: RockMatOpts): ShaderMaterial { return this.own(rockMaterial(this.T!, o)); }
  /** Attribut aG (Höhe über Gelände, Himmelsanteil, Helligkeitskanal) je Punkt; matrix: Geometrie → lokale Achsen. Ergebnis ist eine eigene Kopie. every: Gelände nur auf diesem Raster abtasten */
  prepRock(src: BufferGeometry, matrix: Matrix4, occ?: (p: Vector3, i: number) => number, every = 0.5): BufferGeometry {
    const g = src.clone(); g.applyMatrix4(matrix); const p = g.getAttribute('position'), n = p.count, A = new Float32Array(n * 3), grid = new Map<number, [number, number]>(), at = (i: number, j: number) => { const k = (i + 50000) * 100003 + j; let v = grid.get(k); if (!v) { const y = this.ground(i * every, j * every); v = [y, this.T!.field.alb]; grid.set(k, v); } return v; };
    for (let i = 0; i < n; i++) { _c.fromBufferAttribute(p as BufferAttribute, i); const u = _c.x / every, v = _c.z / every, a = Math.floor(u), b = Math.floor(v), f = u - a, h = v - b, q = at(a, b), r = at(a + 1, b), s = at(a, b + 1), t = at(a + 1, b + 1), M = (k: 0 | 1) => (q[k] * (1 - f) + r[k] * f) * (1 - h) + (s[k] * (1 - f) + t[k] * f) * h; A[i * 3] = _c.y - M(0); A[i * 3 + 1] = occ ? occ(_c, i) : 1; A[i * 3 + 2] = M(1); }
    g.setAttribute('aG', new BufferAttribute(A, 3)); return this.own(g);
  }
  /** Einzelne Blöcke eines Steinsatzes (props/rocks_*.glb, titan_cobbles, ice_blocks_chaos) als ein Mesh; Blöcke ab `solidFrom` m sind Hindernisse */
  async rockField(o: { glb: string; items: RockItem[]; mat?: Partial<RockMatOpts>; /** ab dieser Größe das feine Netz */ hiFrom?: number; solidFrom?: number; name?: string; surface?: Surface }): Promise<Group> {
    const src = await this.g.assets.model(o.glb); this.shared.add(src.scene); src.scene.updateMatrixWorld(true); const hi: Mesh[] = [], lo: Mesh[] = []; src.scene.traverse((q) => { const m = q as Mesh; if (m.isMesh) (/lod1/.test(m.name) || /lod1/.test(m.parent?.name ?? '') ? lo : hi).push(m); });
    const cols: BufferGeometry[] = [], M = new Matrix4(), S = new Vector3(), q = new Quaternion(); const parts: { g: BufferGeometry; m: Matrix4; occ: number; key: string }[] = [];
    o.items.forEach((it, i) => { const v = (it.v ?? i * 7 + 3) % hi.length, big = it.size >= (o.hiFrom ?? 0.5), m = big ? hi[v] : lo[v] ?? hi[v], y = it.y ?? this.ground(it.x, it.z); this.normal(it.x, it.z, _n, Math.max(0.3, it.size * 0.4)).lerp(_y, 0.35).normalize(); q.setFromAxisAngle(_y, it.rot ?? i * 2.4).premultiply(_q.setFromUnitVectors(_y, _n)); M.compose(_a.set(it.x, y - it.size * (it.sink ?? 0.12), it.z), q, S.set(it.size, it.size * (it.squash ?? 1), it.size)).multiply(m.matrixWorld); parts.push({ g: m.geometry, m: M.clone(), occ: it.occ ?? 1, /* Kacheln von 24 m, getrennt nach Größe: aussortierbar, und fern werfen nur Blöcke Schatten, die der Kaskade etwas bedeuten */ key: `${Math.round(it.x / 24)}/${Math.round(it.z / 24)}/${it.size < 0.3 ? 0 : it.size < 2 ? 1 : 2}` }); if (it.size >= (o.solidFrom ?? 0.45)) { const c = pick((lo[v] ?? hi[v]).geometry, ['position']); c.applyMatrix4(M.clone().multiply(_m.copy(m.matrixWorld).invert()).multiply((lo[v] ?? hi[v]).matrixWorld)); cols.push(c); } });
    const sm = hi[0].material as MeshStandardMaterial, mat = this.rockMat({ map: sm.map!, normalMap: sm.normalMap!, orm: sm.roughnessMap ?? sm.aoMap, ...o.mat }), by = new Map<string, BufferGeometry[]>(), mesh = new Group(); mesh.name = o.name ?? 'blocks'; this.root.add(mesh);
    for (const p of parts) { const g = this.prepRock(pick(p.g, ['position', 'normal', 'uv']), p.m, p.occ === 1 ? undefined : () => p.occ, 0.4); by.get(p.key)?.push(g) ?? by.set(p.key, [g]); }
    for (const [key, gs] of by) { const m = new Mesh(this.own(merge(gs)), mat), lim = [20, 200, 1e9][+key.slice(-1)], c = m.geometry.index!.count; m.name = 'steine'; m.castShadow = m.receiveShadow = true; m.onBeforeShadow = (_r, _o, _c, sc: any) => { m.geometry.setDrawRange(0, sc.right > lim ? 0 : c); }; m.onAfterShadow = () => m.geometry.setDrawRange(0, Infinity); mesh.add(m); }
    Object.defineProperty(mesh, 'castShadow', { get: () => mesh.children[0]?.castShadow ?? false, set: (v: boolean) => { for (const m of mesh.children) m.castShadow = v; } });
    if (cols.length) { const c = new Mesh(this.own(merge(cols))); c.visible = false; c.name = 'blocks_collider'; this.root.add(c); this.solid(c, o.surface ?? 'rock'); } return mesh;
  }
}

export interface VolOpts { min: Vector3; max: Vector3; grid: [number, number, number]; /** Lage des Modells in Schauplatzachsen */ matrix: Matrix4 }
/** Gebackene Himmels- und Bodensicht im Inneren eines Modells (tools/sites/bake_occ.mjs) */
export class OccVolume {
  readonly u: Record<string, { value: any }>; private inv: Matrix4; private g: [number, number, number]; private sz: Vector3;
  constructor(private d: Uint8Array, private o: VolOpts, siteQuat: Quaternion) {
    const [x, y, z] = (this.g = o.grid), n = x * y * z * 4, tex = (a: Uint8Array) => { const t = new Data3DTexture(a as any, x, y, z); t.format = RGBAFormat; t.minFilter = t.magFilter = LinearFilter; t.unpackAlignment = 4; t.needsUpdate = true; return t; }; this.inv = o.matrix.clone().invert(); this.sz = o.max.clone().sub(o.min);
    const rot = new Matrix3().setFromMatrix4(this.inv).multiply(new Matrix3().setFromMatrix4(new Matrix4().makeRotationFromQuaternion(siteQuat.clone().invert()))); this.u = { uOs: { value: tex(d.slice(0, n)) }, uOg: { value: tex(d.slice(n, n * 2)) }, uOv: { value: this.inv }, uOn: { value: rot }, uO0: { value: o.min }, uO1: { value: this.sz } }; }
  /** Himmelsanteil 0..1 an einem Punkt in Schauplatzachsen (1 = im Freien) */
  open(p: Vector3): number { const [x, y, z] = this.g, q = _d.copy(p).applyMatrix4(this.inv).sub(this.o.min).divide(this.sz); if (q.x < 0 || q.y < 0 || q.z < 0 || q.x >= 1 || q.y >= 1 || q.z >= 1) return 1; const e = Math.max(Math.abs(q.x - 0.5), Math.abs(q.y - 0.5), Math.abs(q.z - 0.5)) * 2, a = this.d[((Math.floor(q.z * z) * y + Math.floor(q.y * y)) * x + Math.floor(q.x * x)) * 4] / 255, v = Math.min(1, a * 2) * (0.22 + 0.78 * smoothstep(0.02, 0.32, a)); /* wie dk im Shader */ return e > 0.9 ? v + (1 - v) * (e - 0.9) * 10 : v; }
  dispose() { this.u.uOs.value.dispose(); this.u.uOg.value.dispose(); }
}
const VOL_GLSL = /* glsl */ `
uniform highp sampler3D uOs,uOg; uniform mat4 uOv; uniform mat3 uOn; uniform vec3 uO0,uO1;
/* Umgebungslicht am Punkt p (Schauplatzachsen) mit Normale n (Szene): Himmel und besonnter Boden, soweit man sie von hier sieht */
vec3 volAmb(vec3 p, vec3 n, vec3 open, out float sky){ vec3 m=uOn*n, q=((uOv*vec4(p,1.)).xyz+m*.6-uO0)/uO1, e=abs(q-.5)*2.; float w=smoothstep(1.,.88,max(e.x,max(e.y,e.z))); sky=1.; if(w<=0.) return open; vec4 a=textureLod(uOs,q,0.), b=textureLod(uOg,q,0.);
 float s=max(a.x+dot(a.yzw*2.-1.,m),0.), g=max(b.x+dot(b.yzw*2.-1.,m),0.); float dk=mix(.22,1.,smoothstep(.02,.32,a.x)); s=max(s-.02,0.)*dk; g=max(g-.02,0.)*dk; sky=mix(1.,min(1.,a.x*2.)*dk,w); return mix(open,uAmbSky*s+uAmbGround*.8*g+(uAmbSky*a.x+uAmbGround*b.x)*.10*dk,w); }
`;

/** Der echte Himmel (Atmosphärenmodell) als kleine Karte in Schauplatzachsen – für Spiegelungen auf Flüssigkeit. U: Azimut, V: Wurzel der Höhe */
export class SkyMap {
  readonly rt = new WebGLRenderTarget(64, 32, { type: HalfFloatType, format: RGBAFormat, minFilter: LinearFilter, magFilter: LinearFilter, wrapS: RepeatWrapping, depthBuffer: false }); readonly u = { uSkyM: { value: this.rt.texture }, uSkX: { value: new Vector3() }, uSkY: { value: new Vector3() }, uSkZ: { value: new Vector3() } };
  private sun = new Vector3(); private px = new Uint16Array(64 * 32 * 4); private m: ShaderMaterial | null = null; private q: Mesh; private s = new Scene(); private c = new OrthographicCamera(); ready = false;
  constructor(private g: Game, private site: SiteBase) { this.q = new Mesh(new PlaneGeometry(2, 2)); this.q.frustumCulled = false; this.s.add(this.q); site.dirToWorld(this.u.uSkX.value.set(1, 0, 0)); site.dirToWorld(this.u.uSkY.value.set(0, 1, 0)); site.dirToWorld(this.u.uSkZ.value.set(0, 0, 1)); }
  /** je Bild rufen; rechnet nur neu, wenn die Sonne weitergewandert ist. true = neu */
  update(): boolean {
    const g = this.g, A = g.atmos; if (!A || !A.uniforms.uTlut.value || (this.ready && this.sun.dot(g.world.sunDir) > 0.99998)) return false; this.sun.copy(g.world.sunDir);
    this.m ??= new ShaderMaterial({ depthTest: false, depthWrite: false, uniforms: { ...A.uniforms, ...this.u, uSunDir: U.uSunDir, uSunE: { value: U.uSunRaw.value }, uRo: { value: this.site.origin } }, vertexShader: 'varying vec2 vUv; void main(){ vUv=uv; gl_Position=vec4(position.xy,0.,1.); }', fragmentShader: `precision highp float; varying vec2 vUv; ${ATMO_COMMON}${ATMO_LUT_FN} uniform vec3 uSkX,uSkY,uSkZ,uSunDir,uSunE,uRo;
void main(){ float az=(vUv.x-.5)*2.*PI, el=max(vUv.y*vUv.y,.0002)*PI*.5; vec3 rd=normalize((uSkX*sin(az)-uSkZ*cos(az))*cos(el)+uSkY*sin(el)), ro=uRo+uSkY*2.; float len=raySph2(ro,rd,uRt).y, c=dot(rd,uSunDir), pr=phR(c), pm=phM(c,uG), prev=0.; vec3 T=vec3(1.), L=vec3(0.);
 for(int i=0;i<40;i++){ float a=(float(i)+1.)/40., s1=a*a, mid=mix(prev,s1,.5), dt=(s1-prev)*len; vec3 p=ro+rd*mid*len; prev=s1; float r=length(p); vec3 sr,sm,ex; medium(max(0.,r-uRg),sr,sm,ex); float mu=dot(p,uSunDir)/r; vec3 st=exp(-ex*dt), S=sunT(r,mu)*(sr*pr+sm*pm)+msLut(r,mu)*(sr+sm); L+=T*(S-S*st)/max(ex,vec3(1e-12)); T*=st; } gl_FragColor=vec4(L*uSunE,1.); }` });
    this.q.material = this.m; const r = g.renderer, cur = r.getRenderTarget(); r.setRenderTarget(this.rt); r.render(this.s, this.c); r.setRenderTarget(cur); r.readRenderTargetPixels(this.rt, 0, 0, 64, 32, this.px); return (this.ready = true);
  }
  /** Leuchtdichte in Richtung (Azimut 0 = Nord, π/2 = Ost; Höhe), beides Radiant */
  at(az: number, el: number, out: Color): Color { const x = mod(Math.floor((az / (2 * Math.PI) + 0.5) * 64), 64), y = Math.min(31, Math.floor(Math.sqrt(Math.max(0, el) / (Math.PI / 2)) * 32)), i = (y * 64 + x) * 4, h = DataUtils.fromHalfFloat; return out.setRGB(h(this.px[i]), h(this.px[i + 1]), h(this.px[i + 2])); }
  dispose() { this.rt.dispose(); this.m?.dispose(); this.q.geometry.dispose(); }
}
export const SKYMAP_GLSL = /* glsl */ `uniform sampler2D uSkyM; uniform vec3 uSkX,uSkY,uSkZ;
vec3 skyMap(vec3 d){ float e=asin(clamp(dot(d,uSkY),0.,1.)); return texture(uSkyM,vec2(atan(dot(d,uSkX),-dot(d,uSkZ))/6.283185+.5,sqrt(e/1.570796))).rgb; }
`;

// ---------- Geometrie ----------
/** Weicher Weg (Catmull-Rom) durch Punkte, gleichmäßig abgetastet */
export function smoothPath(p: [number, number][], step: number): [number, number][] {
  const o: [number, number][] = []; for (let i = 0; i < p.length - 1; i++) { const a = p[Math.max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.min(p.length - 1, i + 2)], n = Math.max(1, Math.round(Math.hypot(c[0] - b[0], c[1] - b[1]) / step)); for (let k = 0; k < n; k++) { const t = k / n, f = (q: 0 | 1) => 0.5 * (2 * b[q] + (c[q] - a[q]) * t + (2 * a[q] - 5 * b[q] + 4 * c[q] - d[q]) * t * t + (3 * b[q] - a[q] - 3 * c[q] + d[q]) * t * t * t); o.push([f(0), f(1)]); } } o.push(p[p.length - 1]); return o; }
/** Rohr entlang Punkten (position, normal, uv) */
export function tube(p: Vector3[], r: number, sides = 5): BufferGeometry {
  const P: number[] = [], N: number[] = [], U: number[] = [], I: number[] = [], t = new Vector3(), a = new Vector3(), b = new Vector3(); let len = 0;
  p.forEach((q, i) => { t.copy(p[Math.min(p.length - 1, i + 1)]).sub(p[Math.max(0, i - 1)]).normalize(); if (i) len += q.distanceTo(p[i - 1]); a.set(0, 1, 0); if (Math.abs(t.y) > 0.9) a.set(1, 0, 0); b.crossVectors(t, a).normalize(); a.crossVectors(b, t); for (let k = 0; k <= sides; k++) { const w = (k / sides) * Math.PI * 2, c = Math.cos(w), s = Math.sin(w), x = a.x * c + b.x * s, y = a.y * c + b.y * s, z = a.z * c + b.z * s; P.push(q.x + x * r, q.y + y * r, q.z + z * r); N.push(x, y, z); U.push(k / sides, len); if (i && k) { const v = i * (sides + 1) + k; I.push(v, v - 1, v - sides - 2, v, v - sides - 2, v - sides - 1); } } });
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); g.setAttribute('normal', new BufferAttribute(new Float32Array(N), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(U), 2)); g.setIndex(I); return g; }
/** Kopie mit nur diesen Attributen als float32 (Quantisierung aufgelöst) */
export function pick(g: BufferGeometry, names: string[]): BufferGeometry { const o = new BufferGeometry(); for (const n of names) { const a = g.getAttribute(n) as BufferAttribute; if (!a) continue; const s = a.itemSize, F = new Float32Array(a.count * s); for (let i = 0; i < a.count; i++) for (let k = 0; k < s; k++) F[i * s + k] = a.getComponent(i, k); o.setAttribute(n, new BufferAttribute(F, s)); } if (g.index) o.setIndex(new BufferAttribute(Uint32Array.from(g.index.array), 1)); return o; }
/** Geometrien mit gleichen Attributen (float32) zusammenfügen */
export function merge(gs: BufferGeometry[]): BufferGeometry { let nv = 0, ni = 0; for (const g of gs) { nv += g.getAttribute('position').count; ni += g.index ? g.index.count : g.getAttribute('position').count; } const o = new BufferGeometry(), I = new Uint32Array(ni); for (const n of Object.keys(gs[0].attributes)) { const s = gs[0].getAttribute(n).itemSize, F = new Float32Array(nv * s); let k = 0; for (const g of gs) { const a = g.getAttribute(n) as BufferAttribute; F.set(a.array as Float32Array, k); k += a.count * s; } o.setAttribute(n, new BufferAttribute(F, s)); } let v = 0, k = 0; for (const g of gs) { const c = g.getAttribute('position').count; if (g.index) for (let i = 0; i < g.index.count; i++) I[k++] = g.index.getX(i) + v; else for (let i = 0; i < c; i++) I[k++] = i + v; v += c; } o.setIndex(new BufferAttribute(I, 1)); o.computeBoundingSphere(); return o; }

// ---------- Materialien ----------
const SHADOW_V = /* glsl */ `
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*vec4(vRel+NRM*directionalLightShadows[i].shadowNormalBias*1.4,1.);
 #endif`;
/** Fragmentprogramm des Geländes, aber Normale/Hohlraum/Helligkeit kommen aus den Punkten statt aus der Kachel */
function groundMat(T: Terrain, face: number, vol?: OccVolume): ShaderMaterial {
  const F = T.mat.fragmentShader, a = F.indexOf('vec4 nt=texture(uNrm'), e = ';', i = F.indexOf('vec3 Ng=normalize(', a), b = i < 0 ? -1 : F.indexOf(e, i); if (a < 0 || b < 0) throw new Error('Bodenstück: Geländeshader hat sich geändert');
  let f = F.slice(0, a) + 'float cav=vPc.z, ch=vPc.x; vec3 Ng=normalize(vPn);' + F.slice(b + e.length); f = f.replace('in vec3 vRel;', 'in vec3 vRel; in vec3 vPn; in vec3 vPc;').replace('float ao=clamp(', 'float ao=vPc.y*clamp(').replace('float fr=(', 'float fr=vPc.y*('); const u = FACE_U[face];
  if (vol) { const am = 'vec3 am=(uAmbSky*hs+uAmbGround*(.09+.71*(1.-ha)))*ao;'; if (!f.includes(am)) throw new Error('Bodenstück: Umgebungslicht im Geländeshader geändert'); f = f.replace('in vec3 vRel;', 'in vec3 vLs; in vec3 vRel;').replace('void main(){\n vec3 V=', VOL_GLSL + 'void main(){\n vec3 V=').replace(am, 'float vs; vec3 am=volAmb(vLs,N,uAmbSky*hs+uAmbGround*(.09+.71*(1.-ha)),vs)*ao;').replace('float fr=vPc.y*(', 'float fr=vPc.y*vs*('); if (!f.includes('volAmb(vec3')) throw new Error('Bodenstück: main nicht gefunden'); }
  const m = new ShaderMaterial({ vertexShader: `#include <common>
#include <shadowmap_pars_vertex>
in vec3 aDet; in vec2 aDet2; in vec3 aG; uniform vec4 uPlanet; out vec3 vRel; out vec3 vDir; out vec2 vGrid; flat out ivec2 vLay; flat out vec2 vQuad; out vec3 vDet; out vec2 vDet2; flat out vec3 vAx; out float vH; flat out float vMs; out vec3 vPn; out vec3 vPc; out vec3 vLs;
void main(){ vLs=position; vRel=(modelMatrix*vec4(position,1.)).xyz; vDir=(vRel-uPlanet.xyz)/uPlanet.w; vPn=normalize(mat3(modelMatrix)*normal); vPc=aG; vGrid=vec2(0.); vLay=ivec2(0); vQuad=vec2(0.); vDet=aDet; vDet2=aDet2; vH=aDet.z; vMs=1e12; vAx=vec3(${u.map((v) => v.toFixed(1)).join(',')}); vec3 NRM=vPn; gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.);${SHADOW_V}
}`, fragmentShader: f, uniforms: vol ? { ...T.mat.uniforms, ...vol.u } : T.mat.uniforms, lights: true, side: FrontSide, defines: { ...T.mat.defines } }); m.name = 'site-ground'; return m;
}
/** Fahrspur als Abzug: multipliziert das Gelände mit dem Verhältnis Relief/ebener Boden (wie footprints.ts), Schatten und Albedo bleiben exakt */
function rutMaterial(T: Terrain, c: any, n: any, k: number): ShaderMaterial {
  return new ShaderMaterial({ transparent: true, depthWrite: false, blending: CustomBlending, blendSrc: DstColorFactor, blendDst: ZeroFactor, lights: true, uniforms: { ...T.mat.uniforms, uC: { value: c }, uN: { value: n }, uK: { value: new Vector3(k, T.look.lunar, 0) } }, vertexShader: `#include <common>
#include <shadowmap_pars_vertex>
in vec3 aT; in float aK; out vec3 vRel,vN,vT; out vec2 vUv; out float vK;
void main(){ vRel=(modelMatrix*vec4(position,1.)).xyz; vN=mat3(modelMatrix)*normal; vT=mat3(modelMatrix)*aT; vUv=uv; vK=aK; vec3 NRM=normalize(vN); gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.); float d=length(vRel); gl_Position.z*=d/(d-min(d*.5,.03+.008*d));${SHADOW_V}
}`, fragmentShader: `precision highp sampler2DArray;
#include <common>
#include <packing>
#include <lights_pars_begin>
#include <shadowmap_pars_fragment>
in vec3 vRel,vN,vT; in vec2 vUv; in float vK; uniform sampler2D uC,uN; uniform vec3 uK,uSunDir,uSunColor,uAmbSky,uAmbGround;
${LAMP_GLSL}${NOISE_GLSL}${CSM_SEL}
float shade(vec3 N, vec3 L, vec3 V){ float nl=max(dot(N,L),0.), nv=max(dot(N,V),.05); return mix(nl,2.*nl/(nl+nv)*.72,uK.y); }
void main(){ float dist=length(vRel); vec3 V=-vRel/dist, N0=normalize(vN), T=normalize(vT-N0*dot(vT,N0)), B=cross(T,N0);
 float wear=vn2(vUv*vec2(1.3,.9)+3.)*.6+vn2(vUv*vec2(5.,3.7))*.4; vec4 c=texture(uC,vUv); float a=c.a*uK.x*vK*smoothstep(.12,.5,wear), far=smoothstep(60.,18.,dist); if(a<.004) discard; vec2 nt=(texture(uN,vUv).xy*2.-1.)*1.7*(.4+.6*far); vec3 N=normalize(T*nt.x-B*nt.y+N0);
 vec3 L=uSunDir; float gl=dot(N0,L), sh=gl>-.05?sunCsm():0.; vec3 S=uSunColor*sh/PI, am=uAmbSky*.8+uAmbGround*.2; vec3 p=S*shade(N0,L,V)+am, q=S*shade(N,L,V)+am*.92;
 for(int i=0;i<2;i++){ vec3 l; vec3 E=lampIrradiance(i,vRel,l)/PI; p+=E*shade(N0,l,V); q+=E*shade(N,l,V); }
 vec3 r=clamp((q+1e-7)/(p+1e-7),0.,2.4)*mix(.80,.70,wear); gl_FragColor=vec4(mix(vec3(1.),r,a),1.); }` });
}
/** Fels/Eisblock: Reflexionsmodell, Schatten und Bodenfarbe wie Gelände und Geröll. uv, normal, aG (prepRock) nötig, color optional */
export function rockMaterial(T: Terrain, o: RockMatOpts): ShaderMaterial {
  const L = T.look, r = L.rocks, un = { ...T.mat.uniforms, uPlanet: U.uPlanet, uCol: { value: o.map }, uNor: { value: o.normalMap }, uOrm: { value: o.orm ?? null }, uR: { value: new Vector4(o.tint ?? r?.tint ?? 0.6, o.dust ?? r?.dust ?? 0.5, o.gain ?? r?.gain ?? 1, o.foot ?? 0.35) }, uR2: { value: new Vector4(o.mean ?? 0.2, o.bump ?? 1, o.sss ?? L.sss * 0.7, 0) }, uSf: { value: new Vector4(L.lunar * 0.75, o.rough ?? L.rough, o.spec ?? L.spec, 0) }, uCl: { value: new Color(...(o.color ?? [1, 1, 1])) }, uSt: { value: new Vector2(...(o.strata ?? [0, 1])) }, uWet: { value: new Vector4(...(o.wet ?? [0, 0, 0, 1])) }, ...(o.vol?.u ?? {}) };
  const m = new ShaderMaterial({ uniforms: un, lights: true, side: o.side ?? FrontSide, ...(o.side !== undefined ? { shadowSide: o.side } : {}), defines: { ...(o.orm ? { ORM: '' } : {}), ...(o.vertexColors ? { VCOL: '' } : {}), ...(o.vol ? { VOL: '' } : {}), ...(o.strata ? { STRATA: '' } : {}), ...(o.wet ? { WET: '' } : {}) }, vertexShader: `#include <common>
#include <shadowmap_pars_vertex>
in vec3 aG; uniform vec4 uPlanet; out vec3 vRel; out vec3 vN; out vec2 vUv; out vec3 vG; out vec3 vL;
#ifdef VCOL
in vec4 color; out vec3 vC;
#endif
void main(){ vRel=(modelMatrix*vec4(position,1.)).xyz; vN=mat3(modelMatrix)*normal; vUv=uv; vG=aG; vL=position; vec3 NRM=normalize(vN);
#ifdef VCOL
 vC=color.rgb;
#endif
 gl_Position=projectionMatrix*viewMatrix*vec4(vRel,1.);${SHADOW_V}
}`, fragmentShader: `precision highp sampler2DArray;
#include <common>
#include <packing>
#include <lights_pars_begin>
#include <shadowmap_pars_fragment>
in vec3 vRel; in vec3 vN; in vec2 vUv; in vec3 vG; in vec3 vL;
#ifdef VCOL
in vec3 vC;
#endif
uniform sampler2D uCol,uNor,uOrm,uMap; uniform float uMapV,uMapGain; uniform vec4 uTint,uR,uR2,uSf,uL2,uPlanet; uniform vec3 uCast,uBright,uDark,uTintA,uTintB,uCl,uSunDir,uSunColor,uAmbSky,uAmbGround;
${LAMP_GLSL}${NOISE_GLSL}${SURF_GLSL}${FARSH_GLSL}${CSM_SEL}
uniform vec2 uSt;
#ifdef WET
uniform vec4 uWet;
#endif
#ifdef VOL
${VOL_GLSL}
#endif
void main(){ vec3 V=normalize(-vRel), up=normalize(vRel-uPlanet.xyz), N=normalize(vN); if(!gl_FrontFacing) N=-N; float dist=length(vRel); vec3 Nv=N;

 vec2 uv0=vUv; vec3 nt; vec4 orm=vec4(1.,.95,0.,1.);
#ifdef STRATA
 // zwei versetzte Proben, Grenzen liegen in flachen Linsen: Bänke laufen durch, Kacheln fallen nicht auf
 vec2 gx=dFdx(vUv), gy=dFdy(vUv); float dv=vn3(vL*vec3(.11,.32,.11)+7.)*5., di=floor(dv), dw=smoothstep(.35,.65,dv-di); vec2 o0=vec2(h12(vec2(di,3.)),h12(vec2(di,9.))), o1=vec2(h12(vec2(di+1.,3.)),h12(vec2(di+1.,9.)));
 vec3 t=mix(textureGrad(uCol,vUv+o0,gx,gy).rgb,textureGrad(uCol,vUv+o1,gx,gy).rgb,dw)*uCl; nt=mix(textureGrad(uNor,vUv+o0,gx,gy).xyz,textureGrad(uNor,vUv+o1,gx,gy).xyz,dw);
 { float wy=vL.y+1.6*vn3(vL*vec3(.05,.02,.05))+.35*vn3(vL*vec3(.4,.1,.4)), a=vn2(vec2(wy*uSt.y,3.7)), b=vn2(vec2(wy*uSt.y*4.3,8.1)), c=vn3(vL*vec3(.16,.09,.16)); float k=(a-.5)*1.1+(b-.5)*.6+(c-.5)*.5; t*=1.+uSt.x*k; float tl0=dot(t,vec3(.3333)); t=mix(t,vec3(tl0)*vec3(1.06,.98,.92),uSt.x*.55*smoothstep(.45,.75,1.-a)); }
#else
 vec3 t=texture(uCol,vUv).rgb*uCl; nt=texture(uNor,vUv).xyz;
#endif
#ifdef ORM
 orm=texture(uOrm,vUv);
#endif
#ifdef VCOL
 t*=vC;
#endif
 { vec3 m=nt*2.-1.; m.xy*=uR2.y; vec3 q0=dFdx(vRel),q1=dFdy(vRel); vec2 s0=dFdx(vUv),s1=dFdy(vUv); vec3 q1p=cross(q1,N),q0p=cross(N,q0); vec3 A=q1p*s0.x+q0p*s1.x,B=q1p*s0.y+q0p*s1.y; float d=max(dot(A,A),dot(B,B)); if(d>0.){ d=inversesqrt(d)*(gl_FrontFacing?1.:-1.); N=normalize(A*m.x*d+B*m.y*d+N*max(m.z,.2)); } }
 // örtliche Bodenfarbe wie im Gelände
 vec2 uv=vec2(atan(-up.z,up.x)/6.28318530718+.5,uMapV*asin(clamp(up.y,-1.,1.))/3.14159265359+.5); vec3 g=textureLod(uMap,uv,0.).rgb*uMapGain; g=mix(g,uTint.rgb*(.6+.4*dot(g,vec3(.3333))/max(.02,dot(uTint.rgb,vec3(.3333)))),uTint.a*smoothstep(6000.,60.,dist))*kanal(clamp(vG.z,-1.,1.),uBright,uDark)*mix(uTintA,uTintB,.5);
 float gl=dot(g,vec3(.3333)), tl=dot(t,vec3(.3333))/uR2.x; vec3 alb=mix(t*uR.z,g*tl*uR.z,uR.x);
 float n2=vn2(vUv*46.)*.6+vn3(vL*2.3)*.4, du=uR.y*smoothstep(.55,.95,dot(N,up)+(n2-.5)*.6), ft=smoothstep(uR.w,uR.w*.1,vG.x+(n2-.5)*uR.w*.9); alb=mix(alb,g*(.8+.4*n2),clamp(max(du*.8,ft),0.,1.)); N=normalize(mix(N,up,ft*.5)); alb*=uCast; float lum=dot(alb,vec3(.2126,.7152,.0722)); alb=max(mix(vec3(lum),alb,uL2.w),0.);
 float gn=dot(Nv,uSunDir), sh=gn>-.15?sunCsm():0.; if(sh>0.) sh*=farShadow(vRel+Nv*2.,up,0.); sh*=smoothstep(-.09,0.,dot(up,uSunDir)+.045)*smoothstep(-.08,.06,gn);
 vec4 M=vec4(uSf.x,clamp(uSf.y*orm.g,.1,1.),uSf.z*(1.-max(du,ft)),uR2.z); float occ=vG.y, ao=orm.r*occ*mix(.6,1.,smoothstep(0.,.3,vG.x));
#ifdef WET
 { float w=smoothstep(1.,.35,length(vL-uWet.xyz)/uWet.w); if(w>0.){ w*=smoothstep(.5,.8,vn3(vL*vec3(6.,1.2,6.))*.55+vn3(vL*vec3(21.,2.6,21.))*.45); M.y=mix(M.y,.58,w); M.z=mix(M.z,.24,w); alb*=1.-.35*w; } }
#endif
 vec3 col=surfBRDF(alb,N,V,uSunDir,M)*uSunColor*sh; vec3 am=uAmbSky*skyVis(N,up)+uAmbGround*(.09+.55*(.5-.5*dot(N,up)));
#ifdef VOL
 float vs; am=volAmb(vL,normalize(mix(Nv,N,.7)),am,vs);
#endif
 col+=alb*RECIPROCAL_PI*am*ao*(1.+M.w*vec3(-.05,-.02,.17));
 for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L); if(E.r+E.g+E.b>0.) col+=surfBRDF(alb,N,V,L,M)*E; }
 gl_FragColor=vec4(col,1.); }` }); m.name = 'site-rock'; return m;
}
const mod = (a: number, m: number) => ((a % m) + m) % m;
const _d = new Vector3(), _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _n = new Vector3(), _y = new Vector3(0, 1, 0), _q = new Quaternion(), _m = new Matrix4();
