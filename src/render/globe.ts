import { BufferAttribute, BufferGeometry, Color, Matrix3, Matrix4, Mesh, Quaternion, ShaderMaterial, Texture, Vector3, Data3DTexture, RedFormat, UnsignedByteType, LinearFilter, LinearMipmapLinearFilter, RepeatWrapping, DataTexture, RGBAFormat } from 'three';
import type { World } from '../world/world'; import type { BodyDef } from '../world/bodies'; import type { Assets } from './assets';
/** Kamerazentrierte Kugelkappe: Ringe vom Nadir bis exakt zum Horizont. Dadurch glatte Silhouette in jeder Entfernung und metergenaue Lage (Rechnung relativ zur Kamera). */
const RINGS = 96, SEG = 256;
function capGeometry() {
  const p = new Float32Array((RINGS + 1) * (SEG + 1) * 3), ix = new Uint32Array(RINGS * SEG * 6); let o = 0;
  for (let i = 0; i <= RINGS; i++) for (let j = 0; j <= SEG; j++) { const a = (j % SEG) / SEG * Math.PI * 2; p[o++] = i / RINGS; p[o++] = Math.cos(a); p[o++] = Math.sin(a); }
  o = 0; for (let i = 0; i < RINGS; i++) for (let j = 0; j < SEG; j++) { const a = i * (SEG + 1) + j, b = a + SEG + 1; ix[o++] = a; ix[o++] = b; ix[o++] = a + 1; ix[o++] = a + 1; ix[o++] = b; ix[o++] = b + 1; }
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(p, 3)); g.setIndex(new BufferAttribute(ix, 1)); return g;
}
let geo: BufferGeometry | null = null;
export const GLOBE_VERT = /* glsl */ `
uniform vec3 uNad,uTan,uBit; uniform float uH,uRad,uThM,uFl; uniform mat3 uRot; varying vec3 vD,vPb;
void main(){ float th=uThM*position.x, s=sin(th*.5), sn=sin(th); vec3 t=uTan*position.y+uBit*position.z; vD=uNad*cos(th)+t*sn; vec3 p=uNad*(-uH-2.*uRad*s*s)+t*(uRad*sn); p.y*=uFl; vPb=p; gl_Position=projectionMatrix*viewMatrix*vec4(uRot*p,1.); }`;
/** Gemeinsame Fragment-Hilfen: Kartenkoordinaten mit nahtfreien Ableitungen */
export const GLOBE_FRAG = /* glsl */ `
varying vec3 vD,vPb; uniform float uFl,uRad,uH; uniform vec3 uSunB,uE; uniform float uTime;
const float PI=3.14159265;
vec2 eqUv(vec3 d){ return vec2(atan(-d.z,d.x)/6.2831853+.5,.5-asin(clamp(d.y,-1.,1.))/PI); } // Zeile 0 = Nordpol (KTX2-Lage)
void eqD(vec2 uv, out vec2 dx, out vec2 dy){ dx=dFdx(uv); dy=dFdy(uv); dx.x-=floor(dx.x+.5); dy.x-=floor(dy.x+.5); }
/* Kantenglättung am Kugelrand: Abstand zum Umriss in Bildpunkten ~ (N·V)²/2 */ float rim(float nv){ float q=nv*abs(nv); return clamp(q/max(fwidth(q),1e-7)+.1,0.,1.); }
`;
/** WebP-Karten in dieselbe Zeilenlage wie KTX2 bringen (Norden = v 0) */
export function northUp<T extends Texture>(t: T): T { if (!(t as any).isCompressedTexture && t.flipY) { t.flipY = false; t.needsUpdate = true; } return t; }
export function blankTex(r = 128, g = 128, b = 128, a = 255) { const t = new DataTexture(new Uint8Array([r, g, b, a]), 1, 1, RGBAFormat); t.needsUpdate = true; return t; }

export class Globe {
  readonly mesh: Mesh<BufferGeometry, ShaderMaterial>; readonly u: Record<string, { value: any }>; /** Kamera in Körperachsen (wahr) */ readonly camB = new Vector3(); readonly q = new Quaternion(); readonly qi = new Quaternion(); dist = 1e12; h = 1e12;
  constructor(readonly b: BodyDef, readonly R: number, frag: string, uniforms: Record<string, any>, opts: any = {}) {
    geo ??= capGeometry();
    this.u = { uNad: { value: new Vector3(0, 0, 1) }, uTan: { value: new Vector3(1, 0, 0) }, uBit: { value: new Vector3(0, 1, 0) }, uH: { value: 1 }, uRad: { value: R }, uThM: { value: 1.5 }, uFl: { value: 1 - b.flat }, uRot: { value: new Matrix3() }, uSunB: { value: new Vector3(1, 0, 0) }, uE: { value: new Color() }, ...uniforms };
    this.mesh = new Mesh(geo, new ShaderMaterial({ vertexShader: GLOBE_VERT, fragmentShader: frag, uniforms: this.u, ...opts })); this.mesh.frustumCulled = false; this.mesh.name = 'globe_' + b.id; this.mesh.matrixAutoUpdate = false;
  }
  /** Kamera- und Sonnenlage berechnen; false, wenn die Kamera unterhalb der Kugel ist */
  place(w: World): boolean {
    const p = w.bodyPos(this.b.id), u = this.u, fl = 1 - this.b.flat; this.q.copy(w.bodyQuat(this.b.id)); this.qi.copy(this.q).invert(); const c = this.camB.copy(w.camera).sub(p).applyQuaternion(this.qi); this.dist = c.length();
    const n = u.uNad.value.copy(c); n.y /= fl; const rc = n.length(); n.divideScalar(rc); this.h = rc - this.R; u.uRot.value.setFromMatrix4(_m.makeRotationFromQuaternion(this.q));
    const s = u.uSunB.value.copy(w.bodyPos('sun')).sub(p); s.normalize().applyQuaternion(this.qi); const e = w.sunE(p); u.uE.value.setRGB(e, e * 0.985, e * 0.955);
    if (this.h < 1) return false; const h = this.h; u.uH.value = h; u.uThM.value = Math.atan2(Math.sqrt(h * (2 * this.R + h)), this.R); const t = u.uTan.value.set(Math.abs(n.y) < 0.9 ? 0 : 1, Math.abs(n.y) < 0.9 ? 1 : 0, 0).cross(n).normalize(); u.uBit.value.crossVectors(n, t); return true;
  }
}
const _m = new Matrix4();
/** Strukturtexturen (tools/gas/tiles.py), einmalig geladen */
export interface Tiles { turb: Texture; clouds: Texture; noise: Data3DTexture }
let tiles: Promise<Tiles> | null = null;
/** Drei untereinander gespeicherte Graubilder zu einer RGB-Kachel zusammensetzen */
function unstack(t: Texture) {
  const im = t.image as any, n = im.width, c = new OffscreenCanvas(n, n * 3), x = c.getContext('2d', { willReadFrequently: true })!; x.drawImage(im, 0, 0); const s = x.getImageData(0, 0, n, n * 3).data, d = new Uint8Array(n * n * 4), k = n * n * 4; for (let i = 0; i < k; i += 4) { d[i] = s[i]; d[i + 1] = s[i + k]; d[i + 2] = s[i + 2 * k]; d[i + 3] = 255; }
  t.dispose(); const o = new DataTexture(d, n, n, RGBAFormat); o.wrapS = o.wrapT = RepeatWrapping; o.magFilter = LinearFilter; o.minFilter = LinearMipmapLinearFilter; o.generateMipmaps = true; o.anisotropy = 4; o.needsUpdate = true; return o;
}
export function loadTiles(a: Assets): Promise<Tiles> {
  return (tiles ??= Promise.all([a.texture('gas/turb.webp', { srgb: false, repeat: true, aniso: 4 }), a.texture('gas/clouds.webp', { srgb: false }).then(unstack), a.gunzip('gas/noise128.bin.gz')]).then(([turb, clouds, n]) => {
    const t = new Data3DTexture(new Uint8Array(n), 128, 128, 128); t.format = RedFormat; t.type = UnsignedByteType; t.wrapS = t.wrapT = t.wrapR = RepeatWrapping; t.magFilter = LinearFilter; t.minFilter = LinearMipmapLinearFilter; t.generateMipmaps = true; t.unpackAlignment = 1; t.needsUpdate = true; return { turb, clouds, noise: t };
  }).catch((e) => { tiles = null; throw e; }));
}
/** Bilddaten nach dem Hochladen aus dem Hauptspeicher werfen (8k-Karten: je 40–180 MB) */
export const freeCpu = <T extends Texture>(t: T) => { const u = t.onUpdate; t.onUpdate = (x: any) => { u?.call(t, x); const m = (t as any).mipmaps; if ((t as any).isCompressedTexture && m?.length) for (const l of m) l.data = null; }; return t; };
