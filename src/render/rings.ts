import { BufferAttribute, BufferGeometry, Color, DataTexture, DoubleSide, FloatType, Group, HalfFloatType, LinearFilter, LinearMipmapLinearFilter, Matrix3, Matrix4, Mesh, RGBAFormat, ShaderMaterial, Texture, Vector2, Vector3, DataUtils, CustomBlending, OneFactor, OneMinusSrcAlphaFactor } from 'three';
import type { Assets } from './assets'; import type { BodyDef } from '../world/bodies'; import type { Globe } from './globe'; import { NOISE_GLSL } from './shared';
/** Ringsysteme als analytische Ebene: optische Tiefe tau(r) aus Messprofil (Cassini UVIS), Einfachstreuung beidseits, Planetenschatten, Planetenschein,
 *  radiale und azimutale Feinstruktur bis hinunter zu einzelnen Klumpen beim Durchflug. */
export interface RingProfile { tex: Texture; /** m */ r0: number; r1: number; n: number }
const half = (d: Float32Array, n: number) => { const h = new Uint16Array(d.length); for (let i = 0; i < d.length; i++) h[i] = DataUtils.toHalfFloat(d[i]); const t = new DataTexture(h, n, 1, RGBAFormat, HalfFloatType); t.minFilter = LinearMipmapLinearFilter; t.magFilter = LinearFilter; t.generateMipmaps = true; t.needsUpdate = true; return t; };
const lin = (x: number) => (x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4);
/** Saturn: tau + Albedofarbe; RGBA = Albedo(linear), tau */
export async function saturnProfile(a: Assets): Promise<RingProfile> {
  const n = 4096; const [tb, bm] = await Promise.all([fetch(a.base + 'bodies/saturn/rings_tau.f32.bin').then((r) => { if (!r.ok) throw new Error('rings_tau'); return r.arrayBuffer(); }), fetch(a.base + 'bodies/saturn/rings.png').then((r) => r.blob()).then((b) => createImageBitmap(b, { premultiplyAlpha: 'none', colorSpaceConversion: 'none' }))]);
  // PNG hat Alpha = Deckung; über WebGL-freien Weg lesen: Farbe ist bei Alpha 0 belanglos
  const cv = new OffscreenCanvas(bm.width, 1), c = cv.getContext('2d')!; c.drawImage(bm, 0, 0); const px = c.getImageData(0, 0, bm.width, 1).data, tau = new Float32Array(tb), d = new Float32Array(n * 4); let lr = 0.4, lg = 0.35, lb = 0.3;
  // Farbe deckungsgewichtet glätten (vormultipliziertes 8-Bit-Alpha ist bei dünnen Ringen grob)
  for (let i = 0; i < n; i++) { const k = i * 4, al = px[k + 3], w = al > 150 ? 1 : al > 60 ? 4 : 14; let r = 0, g = 0, b = 0, s = 0; for (let j = Math.max(0, i - w); j <= Math.min(n - 1, i + w); j++) { const q = j * 4, a = px[q + 3]; if (a < 8) continue; r += lin(px[q] / 255) * a; g += lin(px[q + 1] / 255) * a; b += lin(px[q + 2] / 255) * a; s += a; } if (s > 20) { lr = r / s; lg = g / s; lb = b / s; } d[k] = lr; d[k + 1] = lg; d[k + 2] = lb; d[k + 3] = tau[i]; }
  return { tex: half(d, n), r0: 66900e3, r1: 140600e3, n };
}
/** Schmale Ringe (Uranus, Neptun, Jupiter): [Radius km, Breite km, tau, Albedo rgb] */
export function narrowProfile(r0: number, r1: number, rings: [number, number, number, [number, number, number]][]): RingProfile {
  const n = 4096, d = new Float32Array(n * 4), km = (r1 - r0) / 1e3 / n; for (let i = 0; i < n; i++) { const r = r0 / 1e3 + (i + 0.5) * km; let t = 1e-7, a = [0.05, 0.05, 0.05]; for (const [R, W, tau, c] of rings) { const w = Math.max(W, km * 1.2), k = Math.exp(-(((r - R) / w) ** 2) * 2) * tau * Math.min(1, W / w); t += k; if (k > 1e-6) a = c; } d.set([a[0], a[1], a[2], t], i * 4); } return { tex: half(d, n), r0, r1, n };
}
const g5: [number, number, number] = [0.05, 0.05, 0.05];
export const uranusRings = () => narrowProfile(36e6, 52e6, [[41837, 2, 0.3, g5], [42234, 2, 0.4, g5], [42570, 2.5, 0.3, g5], [44718, 8, 0.4, g5], [45661, 9, 0.4, g5], [47176, 3, 0.8, g5], [47627, 4, 1.2, g5], [48300, 6, 0.4, g5], [51149, 58, 1.4, g5], [39500, 1800, 0.0012, [0.3, 0.3, 0.3]]]);
export const neptuneRings = () => narrowProfile(40e6, 64e6, [[41900, 1500, 1.2e-4, [0.25, 0.22, 0.2]], [53200, 90, 0.004, [0.25, 0.22, 0.2]], [55200, 2200, 1e-4, [0.25, 0.22, 0.2]], [62932, 40, 0.009, [0.25, 0.22, 0.2]]]);
export const jupiterRings = () => narrowProfile(92e6, 1.29e8 + 4e6, [[112000, 9000, 3e-7, [0.3, 0.24, 0.18]], [126200, 2600, 5e-6, [0.3, 0.24, 0.18]]]);

const V = /* glsl */ `uniform vec3 uCamB; uniform mat3 uRot; uniform vec2 uR01; varying vec3 vP;
void main(){ float r=position.x>.5?uR01.y*1.0003:uR01.x*.9997; vec3 p=vec3(position.y*r,0.,position.z*r)-uCamB; vP=p; gl_Position=projectionMatrix*viewMatrix*vec4(uRot*p,1.); }`;
const F = /* glsl */ `precision highp float; varying vec3 vP; uniform vec3 uCamB,uSunB,uE,uCol; uniform vec2 uR01; uniform float uRc,uRad,uFl,uN,uDust,uSolid,uArcs; uniform sampler2D uProf; ${NOISE_GLSL}
const float PI=3.14159265;
float hg(float c,float g){ float q=1.+g*g-2.*g*c; return (1.-g*g)/(4.*PI*q*sqrt(q)); }
float n1(float x){ float i=floor(x),f=x-i; f=f*f*(3.-2.*f); return mix(h12(vec2(i,3.1)),h12(vec2(i+1.,3.1)),f)-.5; }
void main(){ vec3 rd=normalize(vP); float t=length(vP); if(abs(uCamB.y)>1.){ t=-uCamB.y/rd.y; if(!(t>0.)) t=length(vP); }
 // Radius numerisch stabil relativ zum Kameraradius
 vec2 c=uCamB.xz, h=rd.xz*t; float dr2=2.*dot(c,h)+dot(h,h); float r=sqrt(max(1.,uRc*uRc+dr2)); float dr=dr2/(uRc+r); r=uRc+dr; if(r<uR01.x||r>uR01.y) discard;
 float km=r*1e-3, fw=max(fwidth(km),1e-6)*.75; float u=(r-uR01.x)/(uR01.y-uR01.x); float tx=(uR01.y-uR01.x)*1e-3/uN; float lod=max(0.,log2(fw/tx)); vec4 P=textureLod(uProf,vec2(u,.5),lod); float tau=max(P.a,0.); vec3 alb=P.rgb;
 // radiale Feinstruktur unterhalb der Profilauflösung (Dichtewellen, Ringlein)
 float a=0.; { float f=.09; for(int i=0;i<7;i++){ float w=smoothstep(.6,.12,fw*f); if(w>0.) a+=w*n1(km*f+float(i)*17.3)*(i<3?.62:.5); f*=3.1; } } 
 float amp=.55*smoothstep(.004,.12,tau); tau*=exp(a*amp*1.5); alb*=1.+a*.16;
 // aus der Nähe: Eigengravitations-Klumpen (schräg gestreckt), dann Geröll
 vec2 pw=c+h; float close=smoothstep(3e5,2e4,t); if(close>0.){ vec2 er=normalize(pw), et=vec2(-er.y,er.x); float lat=dot(h,et); vec2 q=vec2(dr+uRc-floor(uRc/1e4)*1e4,lat); q=vec2(q.x*.94+q.y*.34,q.y*.94-q.x*.34); float fq=max(fwidth(q.x),fwidth(q.y)); float k=0.,s=1./2600.; for(int i=0;i<6;i++){ float w=smoothstep(.7,.15,fq*s); if(w>0.) k+=w*(vn2(vec2(q.x*s,q.y*s*.22)+float(i)*9.1)-.5)*.62; s*=3.4; } float cw=close*smoothstep(.02,.4,tau); tau*=exp(k*4.2*cw); alb*=clamp(1.+k*1.5*cw,.25,1.9); }
 if(uArcs>0.&&km>62800.&&km<63050.){ float an=atan(-pw.y,pw.x); tau*=1.+9.*smoothstep(.62,.8,vn2(vec2(an*2.2+3.,1.)))*step(0.,an)*step(an,.75); }
 float mu=max(abs(rd.y),2e-4), m0=max(abs(uSunB.y),6e-4); bool lit=uCamB.y*uSunB.y>0.; float ca=dot(-rd,uSunB); // cos Phasenwinkel
 float al=acos(clamp(ca,-1.,1.));
 // Phasenfunktion: Brocken streuen zurück (Oppositionsanstieg), Staub vorwärts
 float pb=(8./(3.*PI))*(sin(al)+(PI-al)*cos(al))*(1.+.55*exp(-al*22.))*.95; float dustf=clamp(uDust+(1.-smoothstep(0.,.03,tau))*.55+.07,0.,1.); float pd=4.*PI*(hg(-ca,.86)*.62+hg(-ca,.35)*.30); 
 float ph=mix(pb,pd,dustf);
 // Schatten des Planeten (Ellipsoid) mit Halbschatten
 vec3 X=vec3(pw.x,0.,pw.y), Xs=vec3(X.x,X.y/uFl,X.z)/uRad, Ls=vec3(uSunB.x,uSunB.y/uFl,uSunB.z); float ll=dot(Ls,Ls), bb=dot(Xs,Ls); float shd=1.; if(bb<0.){ float d2=dot(Xs,Xs)-bb*bb/ll; float pen=.0006+-bb*.00049; shd=smoothstep(1.-pen,1.+pen,sqrt(max(d2,0.))); }
 float tv=tau/mu, ts=tau/m0; float S=lit?(m0/(m0+mu))*(1.-exp(-tv-ts)):(abs(mu-m0)<.002*m0?ts*exp(-ts):m0/(mu-m0)*(exp(-tv)-exp(-ts)));
 // Mehrfachstreuung in dichten Ringen (hell bleibt auch die Rückseite des B-Rings leicht)
 float ms=lit?.16*(1.-exp(-tau*1.5)):.10*exp(-tau*.9)*(1.-exp(-tau*2.)); vec3 I=alb*uE/PI*shd*(ph*max(S,0.)*.25+ms*m0/(m0+.35));
 // Planetenschein: der beleuchtete Planet hellt den Ringschatten auf
 float hp=.5+.5*dot(normalize(X),uSunB); float sa=(uRad*uRad)/(r*r); I+=alb*uCol*uE/PI*sa*.16*hp*hp*(1.-exp(-tv))*(lit?1.:.45);
 float A=1.-exp(-tv); if(uSolid>.5?A<.62:A>=.62) discard; if(A<1e-7&&max(I.r,I.g)<uE.r*1e-8) discard; gl_FragColor=vec4(I,A); }`;
let ringGeo: BufferGeometry | null = null;
function geom() { if (ringGeo) return ringGeo; const n = 720, p = new Float32Array((n + 1) * 6), ix: number[] = []; for (let i = 0; i <= n; i++) { const a = (i % n) / n * Math.PI * 2; p.set([0, Math.cos(a), Math.sin(a), 1, Math.cos(a), Math.sin(a)], i * 6); if (i < n) { const k = i * 2; ix.push(k, k + 1, k + 2, k + 2, k + 1, k + 3); } } ringGeo = new BufferGeometry(); ringGeo.setAttribute('position', new BufferAttribute(p, 3)); ringGeo.setIndex(ix); return ringGeo; }
export class Rings {
  readonly group = new Group(); readonly u: Record<string, { value: any }>; private solid: Mesh; private soft: Mesh;
  constructor(readonly b: BodyDef, readonly profile: RingProfile, o: { dust?: number; arcs?: boolean } = {}) {
    this.u = { uCamB: { value: new Vector3() }, uRot: { value: new Matrix3() }, uR01: { value: new Vector2(profile.r0, profile.r1) }, uSunB: { value: new Vector3() }, uE: { value: new Color() }, uCol: { value: new Vector3(...b.albedo) }, uRc: { value: 1 }, uRad: { value: b.R }, uFl: { value: 1 - b.flat }, uN: { value: profile.n }, uDust: { value: o.dust ?? 0 }, uArcs: { value: o.arcs ? 1 : 0 }, uProf: { value: profile.tex } };
    // dichte Teile schreiben Tiefe (damit die Atmosphäre des Planeten nicht darüber liegt), dünne werden nur überblendet
    const mk = (solid: number) => { const m = new Mesh(geom(), new ShaderMaterial({ vertexShader: V, fragmentShader: F, uniforms: { ...this.u, uSolid: { value: solid } }, side: DoubleSide, transparent: true, depthWrite: solid === 1, blending: CustomBlending, blendSrc: OneFactor, blendDst: OneMinusSrcAlphaFactor })); m.frustumCulled = false; m.matrixAutoUpdate = false; m.renderOrder = 2 + (1 - solid); this.group.add(m); return m; };
    this.solid = mk(1); this.soft = mk(0); this.solid.visible = !o.dust; void this.soft;
  }
  update(globe: Globe) { const u = this.u; u.uCamB.value.copy(globe.camB); u.uRc.value = Math.hypot(globe.camB.x, globe.camB.z); u.uSunB.value.copy(globe.u.uSunB.value); u.uE.value.copy(globe.u.uE.value); u.uRot.value.setFromMatrix4(_m.makeRotationFromQuaternion(globe.q)); }
  /** optische Tiefe am Radius (m) – für Partikel beim Durchflug */
  tauAt(r: number) { const p = this.profile, i = Math.floor(((r - p.r0) / (p.r1 - p.r0)) * p.n); if (i < 0 || i >= p.n) return 0; return DataUtils.fromHalfFloat((p.tex.image as any).data[i * 4 + 3]); }
}
const _m = new Matrix4(); void FloatType;
