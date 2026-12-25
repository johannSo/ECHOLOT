import { BufferGeometry, DirectionalLight, Matrix4, Mesh, Object3D, Scene, Sphere, ShaderChunk, Vector3, WebGLRenderer, PCFShadowMap } from 'three';
import { U } from './shared';
/** Drei Schattenkaskaden als DirectionalLights. Der globale ShaderChunk-Patch sorgt dafür, dass die Sonne nur EINMAL beleuchtet
 *  und pro Pixel die feinste passende Kaskade gewählt wird. Gilt damit automatisch für alle Standard-/Physical-Materialien. */
export const CSM_GLSL = /* glsl */ `
#if defined( USE_SHADOWMAP ) && NUM_DIR_LIGHT_SHADOWS > 2
float csmEdge(vec4 c){ vec3 a=abs(c.xyz/c.w-.5)*2.; return max(max(a.x,a.y),a.z); }
float csmShadow(){
  float e0=csmEdge(vDirectionalShadowCoord[0]), e1=csmEdge(vDirectionalShadowCoord[1]), e2=csmEdge(vDirectionalShadowCoord[2]);
  float s=1.;
  if(e2<1.) s=mix(getShadow(directionalShadowMap[2],directionalLightShadows[2].shadowMapSize,1.,directionalLightShadows[2].shadowBias,directionalLightShadows[2].shadowRadius,vDirectionalShadowCoord[2]),1.,smoothstep(.85,1.,e2));
  if(e1<1.){ float q=getShadow(directionalShadowMap[1],directionalLightShadows[1].shadowMapSize,1.,directionalLightShadows[1].shadowBias,directionalLightShadows[1].shadowRadius,vDirectionalShadowCoord[1]); s=mix(q,s,smoothstep(.85,1.,e1)); }
  if(e0<1.){ float q=getShadow(directionalShadowMap[0],directionalLightShadows[0].shadowMapSize,1.,directionalLightShadows[0].shadowBias,directionalLightShadows[0].shadowRadius,vDirectionalShadowCoord[0]); s=mix(q,s,smoothstep(.85,1.,e0)); }
  return s; }
#else
float csmShadow(){ return 1.; }
#endif
`;
let patched = false;
export function patchChunks() {
  if (patched) return; patched = true;
  const C = ShaderChunk as any;
  C.shadowmap_pars_fragment += CSM_GLSL;
  const src: string = C.lights_fragment_begin, a = src.indexOf('#if ( NUM_DIR_LIGHTS > 0 ) && defined( RE_Direct )');
  if (a < 0) throw new Error('CSM-Patch: Chunk hat sich geändert');
  const b = src.indexOf('#endif', src.indexOf('#pragma unroll_loop_end', a)) + 6;
  C.lights_fragment_begin = src.slice(0, a) + `
#if ( NUM_DIR_LIGHTS > 0 ) && defined( RE_Direct )
  getDirectionalLightInfo( directionalLights[ 0 ], directLight );
  directLight.color *= receiveShadow ? csmShadow() : 1.0;
  RE_Direct( directLight, geometryPosition, geometryNormal, geometryViewDir, geometryClearcoatNormal, material, reflectedLight );
#endif` + src.slice(b);
}
/** Zeichenebenen eigener Schattennetze: Objekte nur auf Ebene CASTER+k werfen allein in Kaskade k Schatten und erscheinen nicht im Bild */
export const CASTER = 20;
export interface Cascade { light: DirectionalLight; /** halbe Kante, Texelgröße, Tiefe zur Sonne hin (m) */ e: number; texel: number; depth: number; /** Achsen des Lichtraums und Mitte (kamerarelativ, zum Zeitpunkt der letzten Festlegung) */ x: Vector3; y: Vector3; z: Vector3; f: Vector3; /** wird in diesem Bild neu gezeichnet */ due: boolean; m0: Matrix4; /** wahre Kameraposition der gültigen / der angeforderten Karte */ at: Vector3; at1: Vector3; f0: Vector3; wait: boolean; valid: boolean; age: number; off: boolean }
export interface ShadowView { /** kamerarelativer Punkt, um den die Kaskaden liegen; forward verschiebt sie in Blickrichtung */ focus: Vector3; forward: Vector3; /** wahre Kameraposition, Bezugskörper */ camera: Vector3; ref: string; layers: number; /** kein direktes Licht (Nacht, unter Eis) */ dark: boolean; /** hoch über Grund oder ohne Gelände: Fernkaskade ohne Empfänger */ high: boolean }
/** Kaskaden des Spiels für die Auswahl der Schattenwerfer */ let CS: Cascade[] = []; let thinAt = 2;
/** Drahtnetze (Antennen, Kabel): sehr wenig Fläche gegen den umschreibenden Ball. Einmal je Geometrie gemessen. */
const THIN = new WeakMap<BufferGeometry, boolean>();
export const markThin = (g: BufferGeometry, t: boolean) => THIN.set(g, t);
export function thin(g: BufferGeometry): boolean {
  let t = THIN.get(g); if (t !== undefined) return t; const p = g.attributes.position, ix = g.index, n = ix ? ix.count : p.count, st = 3 * Math.max(1, Math.floor(n / 9000)); let A = 0; const a = _f, b = _g, c = _h; for (let i = 0; i + 2 < n; i += st) { const k = (j: number) => (ix ? ix.getX(j) : j); a.fromBufferAttribute(p as any, k(i)); b.fromBufferAttribute(p as any, k(i + 1)).sub(a); c.fromBufferAttribute(p as any, k(i + 2)).sub(a); A += b.cross(c).length() / 2; }
  A *= st / 3; if (!g.boundingSphere) g.computeBoundingSphere(); const r = g.boundingSphere!.radius; t = A < 0.25 * r * r; THIN.set(g, t); return t;
}
/** Schwere Netze werfen in einer groben Kaskade nur Schatten, wenn sie oder ihr Schatten über die nächstfeinere hinausreichen; Drähte unterhalb der Texelgröße gar nicht. Aufrufen, wenn ein Modell in die Szene kommt. */
export function thriftyCasters(root: Object3D, min = 1500) {
  root.traverse((o) => { const m = o as Mesh; if (!m.isMesh || !m.castShadow || (m as any).isSkinnedMesh || (m as any).isInstancedMesh || m.onBeforeShadow !== Object3D.prototype.onBeforeShadow) return; const g = m.geometry, n = (g.index ?? g.attributes.position).count; if (n < min * 3 || (g as any).isInstancedBufferGeometry || Array.isArray(m.material)) return;
    m.onBeforeShadow = (_r, _o, _c, sc) => { const k = CS.findIndex((q) => q.light.shadow.camera === (sc as unknown)); if (k > 0 && skip(m, k)) { keep.set(m, [g.drawRange.start, g.drawRange.count]); g.setDrawRange(0, 0); } }; m.onAfterShadow = () => { const d = keep.get(m); if (d) { g.setDrawRange(d[0], d[1]); keep.delete(m); } }; });
}
const keep = new Map<Mesh, [number, number]>(), _sp = new Sphere();
function skip(m: Mesh, k: number): boolean {
  if (k >= thinAt && thin(m.geometry)) return true; const q = CS[k - 1]; if (q.off || !m.geometry.boundingSphere) return false; _sp.copy(m.geometry.boundingSphere).applyMatrix4(m.matrixWorld); const s = Math.max(0.05, U.uSunDir.value.dot(U.uUp.value)), len = (2 * _sp.radius * Math.sqrt(Math.max(0, 1 - s * s))) / s;
  return _sp.center.distanceTo(q.f) + _sp.radius + len < q.e * (k === 1 ? 0.75 : 0.5);
}
/** Braucht die Karte dieser Schattenkamera einen Körper (Ball c, r; Kamera = 0)? Er und sein Schatten haben im Lichtraum dasselbe x und y: Liegt er ganz in der feinen Karte, trägt sie ihn allein; liegt er ganz daneben, bleibt er dort weg. Der Rand (0,75 statt 0,85) lässt der mittleren Zeit, die nicht jedes Bild neu entsteht */
export function wants(sc: unknown, c: Vector3, r: number): boolean {
  const k = CS.findIndex((q) => q.light.shadow.camera === sc), q = CS[0]; if (k < 0 || k > 1) return k < 0; if (q.off || !q.valid) return true; _g.copy(c).sub(q.f); const d = Math.max(Math.abs(_g.dot(q.x)), Math.abs(_g.dot(q.y)));
  return k === 0 ? d - r < q.e : d + r > q.e * 0.75 || U.uSunDir.value.dot(U.uUp.value) < 0.06; /* sehr flache Sonne: der Schatten reicht über die Tiefe der feinen Karte hinaus */
}
export class SunShadows {
  lights: DirectionalLight[] = []; readonly cascades: Cascade[] = [];
  /** Halbe Kantenlänge der Kaskaden in m; wird je nach Situation gesetzt */ extents = [9, 70, 900];
  /** Bilder zwischen zwei Durchgängen der Fernkaskade */ farEvery = 24; /** Takt der mittleren */ midEvery = 2; /** Reichweite der mittleren (Faktor) */ reach = 1; /** ab dieser Kaskade entfallen Drähte */ set thin(k: number) { thinAt = k; } private n = 0; private ref = ''; private sun = new Vector3();
  constructor(scene: Scene, r: WebGLRenderer, size = 2048) {
    CS = this.cascades; patchChunks(); r.shadowMap.enabled = true; r.shadowMap.type = PCFShadowMap;
    for (let i = 0; i < 3; i++) { const l = new DirectionalLight(0xffffff, 1); l.castShadow = true; l.shadow.mapSize.set(size, size); l.shadow.radius = i === 0 ? 1.8 : 1.3; l.shadow.autoUpdate = false; l.matrixAutoUpdate = true; scene.add(l, l.target); this.lights.push(l);
      this.cascades.push({ light: l, e: 1, texel: 1, depth: 60, x: new Vector3(1, 0, 0), y: new Vector3(0, 1, 0), z: new Vector3(0, 0, 1), f: new Vector3(), due: false, m0: new Matrix4(), at: new Vector3(), at1: new Vector3(), f0: new Vector3(), wait: false, valid: false, age: 1e9, off: false }); }
  }
  /** Alles neu zeichnen (Zeitsprung, neuer Schauplatz) */ invalidate() { for (const c of this.cascades) c.valid = false; }
  /** Legt fest, welche Kaskaden dieses Bild neu zeichnet. Die feine folgt jedes Bild, die mittlere jedes zweite, die ferne selten; dazwischen wandert nur die Schattenmatrix mit der Kamera. */
  update(v: ShadowView) {
    const S = U.uSunDir.value; this.n++; if (v.ref !== this.ref || this.sun.dot(S) < 1 - 2e-7) { if (v.ref !== this.ref || this.sun.dot(S) < 1 - 1e-5) this.invalidate(); else this.cascades[2].age += 6; this.ref = v.ref; this.sun.copy(S); }
    for (let i = 0; i < 3; i++) {
      const q = this.cascades[i], l = q.light, s = l.shadow, e = this.size(i), c = s.camera; c.layers.mask = v.layers | (1 << (CASTER + i));
      if (q.wait && !s.needsUpdate) { q.wait = false; q.m0.copy(s.matrix); q.at.copy(q.at1); q.valid = true; q.age = 0; } q.age++;
      const f = _f.copy(v.focus).addScaledVector(v.forward, e * 0.55), moved = q.valid ? _g.copy(v.camera).sub(q.at).add(f).sub(q.f0).length() : 1e9;
      const off = v.dark || (i === 2 && v.high); let due = !q.valid || q.e !== e || i === 0 || (i === 1 ? this.n % this.midEvery === 0 || moved > e * 0.3 : moved > e * 0.12 || (this.n % this.midEvery === 1 && (q.age > this.farEvery || moved > Math.min(e * 0.03, this.size(1) * 0.3))));
      if (off) { due = false; if (s.map) { s.needsUpdate = q.wait = q.due = false; q.valid = false; q.off = true; s.matrix.set(0, 0, 0, 9, 0, 0, 0, 9, 0, 0, 0, 9, 0, 0, 0, 1); continue; } due = true; } q.off = false; // einmal muss jede Karte angelegt werden
      if (s.needsUpdate) due = true; q.due = due; if (!due) { s.matrix.copy(q.m0).multiply(_m.makeTranslation(_g.copy(v.camera).sub(q.at))); continue; }
      const depth = Math.max(60, e * 4), texel = (2 * e) / s.mapSize.x; q.e = e; q.depth = depth; q.texel = texel; q.z.copy(S); q.x.set(0, 1, 0).cross(S); if (q.x.lengthSq() < 1e-8) q.x.set(1, 0, 0); q.x.normalize(); q.y.crossVectors(S, q.x);
      // auf ganze Texel der wahren Lage einrasten: Schattenkanten stehen still, während man geht
      const a = v.camera.dot(q.x) + f.dot(q.x), b = v.camera.dot(q.y) + f.dot(q.y); f.addScaledVector(q.x, Math.round(a / texel) * texel - a).addScaledVector(q.y, Math.round(b / texel) * texel - b); q.f.copy(f); q.f0.copy(v.focus).addScaledVector(v.forward, e * 0.55); q.at1.copy(v.camera);
      l.position.copy(f).addScaledVector(S, depth); l.target.position.copy(f); if (c.right !== e || c.far !== depth * 2.2) { c.left = c.bottom = -e; c.right = c.top = e; c.near = 0.1; c.far = depth * 2.2; c.updateProjectionMatrix(); }
      s.normalBias = texel * 1.6; s.bias = -(texel * 0.6) / (depth * 2.2); l.updateMatrixWorld(); l.target.updateMatrixWorld(); s.needsUpdate = true; q.wait = true;
    }
  }
  /** halbe Kante der Kaskade i */ size(i: number) { return i === 1 ? this.extents[1] * this.reach : this.extents[i]; }
  /** Lichtfarbe der Standardmaterialien; lit = Anteil nach Bergschatten */
  light(lit: number) { for (const l of this.lights) { l.color.copy(U.uSunColor.value).multiplyScalar(lit); l.intensity = 1; } }
}
const _f = new Vector3(), _g = new Vector3(), _h = new Vector3(), _m = new Matrix4();
