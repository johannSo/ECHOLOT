import { Color, Group, Mesh, ShaderMaterial, SphereGeometry, Texture, Vector3, Vector4, DataTexture } from 'three';
import { BufferGeometry, Object3D } from 'three';
import { BODIES, BODY, BodyDef } from '../world/bodies';
import type { World } from '../world/world';
import { bodyPath, type Assets } from './assets';
import { NOISE_GLSL, U } from './shared';
/** Ferne Himmelskörper als Kugeln. Der Ref-Körper mit aktivem Gelände wird ausgeblendet. Gas-/Wolkenplaneten bekommen eigene Klassen (GasGiant, EarthView) über `override`. */
const V = /* glsl */ `varying vec3 vN,vP,vL; varying vec2 vUv; void main(){ vUv=uv; vL=normalize(position); vN=normalize(mat3(modelMatrix)*(normal)); vec4 w=modelMatrix*vec4(position,1.); vP=w.xyz; gl_Position=projectionMatrix*viewMatrix*w; }`;
const F = /* glsl */ `varying vec3 vN,vP,vL; varying vec2 vUv; uniform sampler2D uMap; uniform float uMapV; uniform vec3 uToSun; uniform vec3 uE; uniform float uLunar; uniform vec4 uOcc; uniform vec4 uShine; uniform vec3 uShineC; ${NOISE_GLSL}
void main(){ vec3 d=normalize(vL); vec2 uv=vec2(atan(-d.z,d.x)/6.2831853+.5,.5+uMapV*asin(clamp(d.y,-1.,1.))/3.14159265); vec2 dx=dFdx(uv),dy=dFdy(uv); dx.x-=floor(dx.x+.5); dy.x-=floor(dy.x+.5); vec3 a=textureGrad(uMap,uv,dx,dy).rgb; vec3 N=normalize(vN),Vv=normalize(-vP); float nl=max(0.,dot(N,uToSun)),nv=max(.03,dot(N,Vv)); float g=acos(clamp(dot(uToSun,Vv),-1.,1.)); float opp=1.+.75/(1.+tan(min(g,3.)*.5)/.07); float f=mix(nl,2.*nl/(nl+nv)*.62*opp*mix(1.,.72,g/3.1416),uLunar);
 float sh=1.; if(uOcc.w>0.){ vec3 o=uOcc.xyz-vP; float t=dot(o,uToSun); if(t>0.){ float q=length(o-uToSun*t); sh=smoothstep(uOcc.w*.985,uOcc.w*1.01,q); } }
 vec3 c=a/3.14159*(uE*f*sh+uShineC*max(0.,dot(N,uShine.xyz))*uShine.w); gl_FragColor=vec4(c,1.); }`;
export interface BodyView { object: Group | Mesh; update(world: World, dt: number): void; dispose?(): void; ready: boolean }
export class BodiesView {
  readonly group = new Group(); private views = new Map<string, { mesh: Mesh; b: BodyDef; tex: Texture | null; loading: boolean }>(); overrides = new Map<string, BodyView>(); terrainFor: string | null = null; private geo = new SphereGeometry(1, 96, 64);
  constructor(private assets: Assets) {
    for (const b of BODIES) { if (b.kind === 'star') continue; const c = new Uint8Array([...b.albedo.map((x) => Math.round(255 * Math.pow(x, 1 / 2.2))), 255]), t = new DataTexture(c, 1, 1); t.colorSpace = 'srgb'; t.needsUpdate = true;
      const m = new Mesh(this.geo, new ShaderMaterial({ vertexShader: V, fragmentShader: F, uniforms: { uMap: { value: t }, /* KTX2 hat die Nordzeile bei v=0 */ uMapV: { value: 1 }, uToSun: { value: new Vector3() }, uE: { value: new Color() }, uLunar: { value: b.kind === 'rocky' && b.geoAlbedo < 0.35 && !b.atmo ? 1 : 0 }, uOcc: { value: new Vector4() }, uShine: { value: new Vector4() }, uShineC: { value: new Color() } } })); m.scale.set(b.R, b.R * (1 - b.flat), b.R); m.name = 'body_' + b.id; m.visible = false; this.group.add(m); this.views.set(b.id, { mesh: m, b, tex: null, loading: false }); }
  }
  setOverride(id: string, v: BodyView) { this.overrides.set(id, v); this.group.add(v.object); }
  update(w: World, fovPx: number, dt: number) {
    const sunP = w.bodyPos('sun'); let near: string | null = null, nd = 1e99; const r0 = w.camera.length(), R0 = w.ref.R, dip = this.terrainFor ? Math.acos(Math.min(1, (R0 * (R0 < 4e5 ? 0.95 : 0.985)) / r0)) : 9;
    for (const [id, v] of this.views) {
      const p = w.bodyPos(id), d = _a.copy(p).sub(w.camera).length(), px = (v.b.R / d) * fovPx, o = this.overrides.get(id); if (d / v.b.R < nd) { nd = d / v.b.R; near = id; }
      // unter dem Horizont des Geländes (samt Ringen): nicht zeichnen
      const below = dip < 1.5 && Math.asin(Math.max(-1, Math.min(1, _a.dot(w.camera) / (d * r0)))) + Math.asin(Math.min(1, (v.b.R * (v.b.kind === 'gas' ? 2.6 : 1.05)) / d)) < -dip; const vis = px > 0.8 && this.terrainFor !== id && !below; if (o) { o.object.visible = vis && o.ready; if (o.object.visible) { o.update(w, dt); coarse(o.object, px < 900 && d > v.b.R * 3); } } v.mesh.visible = vis && !(o && o.ready); if (!v.mesh.visible) continue;
      w.place(v.mesh, p); v.mesh.quaternion.copy(w.bodyQuat(id)); const u = (v.mesh.material as ShaderMaterial).uniforms; u.uToSun.value.copy(sunP).sub(p); const sd = u.uToSun.value.length(); u.uToSun.value.divideScalar(sd); u.uE.value.setScalar(w.sunE(p)); u.uE.value.g *= 0.985; u.uE.value.b *= 0.96;
      // Finsternis/Planetenlicht vom Elternkörper bzw. größten Mond
      const par = v.b.parent && v.b.parent !== 'sun' ? BODY[v.b.parent] : null; if (par) { const pp = _a.copy(w.bodyPos(par.id)).sub(w.camera); u.uOcc.value.set(pp.x, pp.y, pp.z, par.R); const to = _b.copy(w.bodyPos(par.id)).sub(p), dd = to.length(); to.divideScalar(dd); const ph = 0.5 + 0.5 * to.dot(_c.copy(u.uToSun.value).negate()); u.uShine.value.set(to.x, to.y, to.z, par.geoAlbedo * (par.R / dd) ** 2 * ph); u.uShineC.value.setRGB(...par.albedo).multiplyScalar(w.sunE(p) / Math.max(...par.albedo)); }
      if (px > 6 && !v.loading && !o) { v.loading = true; this.loadTex(id, false).then((t) => { if (t) { v.tex = t; u.uMap.value = t; u.uMapV.value = (t as any).isCompressedTexture ? -1 : 1; } }); }
    }
    return near;
  }
  /** kleine Karte für Fernsicht; fällt auf die volle Karte zurück */
  async loadTex(id: string, full: boolean): Promise<Texture | null> { try { return await this.assets.texture(full ? await this.fullPath(id) : `bodies/${id}/color_lo.webp`); } catch { try { return await this.assets.texture(await this.fullPath(id)); } catch (e) { console.warn('Karte fehlt', id, e); return null; } } }
  private async fullPath(id: string) { for (const f of ['bodies/manifest.json', 'bodies/manifest_sky.json']) { try { const m = await this.assets.json(f), e = m[id] ?? m.bodies?.[id]; if (e?.color) { const n = e.color.file; return bodyPath(id, n); } } catch { /* nächste */ } } return `bodies/${id}/color.webp`; }
}
const _a = new Vector3(), _b = new Vector3(), _c = new Vector3(); void U;

/** Kugelkappen (globe.ts, 96 Ringe × 256 Teile = 49 000 Dreiecke) in der Ferne mit 24 × 128 zeichnen: Die Farbe wird je Bildpunkt gerechnet, der Umriss weicht unter 0,15 Bildpunkte ab. Gleiche Eckpunkte, eigener Index. */
const CO = new WeakMap<BufferGeometry, BufferGeometry>(), FULL = new WeakMap<BufferGeometry, BufferGeometry>();
function coarse(o: Object3D, on: boolean) {
  const m = (/^globe_/.test(o.name) ? o : o.children.find((c) => /^globe_/.test(c.name))) as Mesh | undefined; if (!m?.isMesh) return; const g = m.geometry; if (FULL.has(g) === on) return; if (!on) { m.geometry = FULL.get(g)!; return; }
  let q = CO.get(g); if (!q) { if (g.index?.count !== 96 * 256 * 6) return; const ix: number[] = []; for (let i = 0; i < 96; i += 4) for (let j = 0; j < 256; j += 2) { const a = i * 257 + j, b = a + 4 * 257; ix.push(a, b, a + 2, a + 2, b, b + 2); } q = new BufferGeometry(); q.setAttribute('position', g.attributes.position); q.setIndex(ix); CO.set(g, q); FULL.set(q, g); } m.geometry = q;
}
