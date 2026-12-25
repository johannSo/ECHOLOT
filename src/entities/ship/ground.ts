import { BufferAttribute, BufferGeometry, Color, CustomBlending, DstColorFactor, DynamicDrawUsage, Mesh, ShaderMaterial, UniformsLib, UniformsUtils, Vector2, Vector3, Vector4, ZeroFactor } from 'three';
import type { Game } from '../../core/game';
import { eastNorth } from '../../core/math';
import { LAMP_GLSL, NOISE_GLSL, U } from '../../render/shared';

const RINGS = 34, SEG = 72, RMAX = 30;
const V = /* glsl */ `
#include <common>
#include <shadowmap_pars_vertex>
uniform vec3 uE,uUpL,uS; varying vec3 vRel; varying vec2 vP; attribute vec2 aP; attribute vec3 aN; varying vec3 vN;
void main(){ vP=aP; vN=aN; vec4 worldPosition=modelMatrix*vec4(position,1.); vRel=worldPosition.xyz; gl_Position=projectionMatrix*viewMatrix*worldPosition; float d=length(vRel); gl_Position.z*=d/(d-min(d*.4,.02+.004*d));
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*(worldPosition+vec4(vN*directionalLightShadows[i].shadowNormalBias*1.5,0.));
 #endif
}`;
/* Multipliziert das Gelände: Umgebungsverdeckung unter dem Rumpf wirkt nur auf Himmelslicht, Ausblasspuren und Teller-Mulden auf alles. */
const F = /* glsl */ `
#include <common>
#include <packing>
#include <lights_pars_begin>
#include <shadowmap_pars_fragment>
varying vec3 vRel,vN; varying vec2 vP; uniform vec3 uE,uS,uSunDir,uSunColor,uAmbSky,uAmbGround,uUp,uScour; uniform vec4 uFeet[4]; /*x,z,Tiefe,Radius*/ uniform vec2 uAx; /*Bugrichtung in der Ebene*/ uniform vec3 uK; /*Schiff da, Spur, weich*/ uniform float uSeed;
${LAMP_GLSL}${NOISE_GLSL}
float box(vec2 p, vec2 b){ vec2 q=abs(p)-b; return length(max(q,0.))+min(max(q.x,q.y),0.); }
void main(){ float r=length(vP), a=atan(vP.y,vP.x); vec3 N=normalize(vN); vec2 s=vec2(dot(vP,vec2(-uAx.y,uAx.x)),dot(vP,uAx)); // Schiffsachsen: x rechts, y nach vorn
 float hull=box(s-vec2(0.,.4),vec2(1.6,7.6)); float ao=1.-uK.x*(.62*smoothstep(3.4,-2.4,hull));
 vec3 m=vec3(1.); float soft=uK.z, dent=0., rim=0.; vec3 Nd=N; for(int i=0;i<4;i++){ vec2 d=s-uFeet[i].xy; float l=length(d), R=uFeet[i].w; float nn=vn2(d*9.+uSeed+float(i)*7.)*.10; ao*=1.-uK.x*(.60*exp(-pow(max(l-R*.75,0.)/.26,1.2))); float q=(l-R-nn*.6); rim+=soft*exp(-q*q/.0085)*step(0.,q+.12); dent+=soft*exp(-pow(max(q,0.)/.10,2.)); if(q>-.16&&q<.42){ vec2 g=d/max(l,.01); float x=(q-.10)/.085, sl=x*exp(-x*x*.75)*soft*.85; vec2 w=g.y*uAx+g.x*vec2(-uAx.y,uAx.x); Nd=normalize(Nd+(uE*w.x+uS*w.y)*sl*(.6+.8*vn2(d*23.))); } }
 // Radiale Ausblasspuren: feines Material fort, gröberes und helleres bleibt; Strahlen reißen nach außen auf
 float st=vn2(vec2(a*7.+uSeed,r*.10+3.))*.55+vn2(vec2(a*23.+uSeed*2.,r*.23))*.45; float st2=vn2(vec2(a*61.,r*.55+uSeed)); float reach=smoothstep(27.,3.5,r+(st-.5)*17.); float core=smoothstep(6.8,1.2,r+(st-.5)*3.5); float sc=uK.y*reach*(.25+.75*smoothstep(.30,.72,st*.75+st2*.25))*smoothstep(${RMAX.toFixed(1)},${(RMAX * 0.6).toFixed(1)},r); m*=mix(vec3(1.),uScour,sc); m*=mix(1.,.80+.14*st2,uK.y*core*.85);
 // Beleuchtungsverhältnis
 float nl=max(dot(N,uSunDir),0.); float sh=nl>0.?csmShadow():0.; vec3 S=uSunColor*sh/PI; float hs=.5+.5*dot(N,uUp); vec3 amb=uAmbSky*hs+uAmbGround*(1.-hs)*.6+uSunColor*nl*.012; vec3 A=S*nl+amb, B=S*max(dot(Nd,uSunDir),0.)*mix(1.,.8,min(1.,dent*.6))+amb*ao; for(int i=0;i<2;i++){ vec3 l; vec3 E=lampIrradiance(i,vRel,l)/PI; A+=E*max(dot(N,l),0.); B+=E*max(dot(Nd,l),0.); }
 m*=clamp((B+1e-7)/(A+1e-7),0.,1.7); gl_FragColor=vec4(m,1.); }`;

/** Bodenkontakt: Verdeckung unter dem Rumpf, eingesunkene Teller, Ausblasspur. Ein geländefolgendes Netz, das den Boden multipliziert (1 Zeichenaufruf). */
export class GroundMark {
  readonly mesh: Mesh; readonly origin = new Vector3(); private e = new Vector3(); private s = new Vector3(); private up = new Vector3(); private built = 0; private body = ''; private there = 0; private scour = 0; readonly u; private P: BufferAttribute; private N: BufferAttribute; live = false; want = 0;
  constructor(private g: Game) {
    const geo = new BufferGeometry(), n = RINGS * SEG + 1, aP = new Float32Array(n * 2), ix: number[] = []; for (let i = 0; i < RINGS; i++) { const r = RMAX * Math.pow((i + 1) / RINGS, 1.55); for (let j = 0; j < SEG; j++) { const a = ((j + (i & 1) * 0.5) / SEG) * 2 * Math.PI, k = 1 + i * SEG + j; aP[k * 2] = Math.cos(a) * r; aP[k * 2 + 1] = Math.sin(a) * r; } }
    const id = (i: number, j: number) => 1 + i * SEG + ((j + SEG) % SEG); for (let j = 0; j < SEG; j++) ix.push(0, id(0, j + 1), id(0, j)); for (let i = 0; i < RINGS - 1; i++) for (let j = 0; j < SEG; j++) { const o = i & 1; const a = id(i, j), b = id(i, j + 1), c = id(i + 1, j), d = id(i + 1, j + 1); if (o) ix.push(a, b, d, a, d, c); else ix.push(a, b, c, b, d, c); }
    this.P = new BufferAttribute(new Float32Array(n * 3), 3); this.N = new BufferAttribute(new Float32Array(n * 3), 3); this.P.setUsage(DynamicDrawUsage); this.N.setUsage(DynamicDrawUsage); geo.setAttribute('position', this.P); geo.setAttribute('aN', this.N); geo.setAttribute('aP', new BufferAttribute(aP, 2)); geo.setIndex(ix);
    this.u = { ...UniformsUtils.clone(UniformsLib.lights), ...U, uE: { value: this.e }, uS: { value: this.s }, uUpL: { value: this.up }, uFeet: { value: [0, 1, 2, 3].map(() => new Vector4()) }, uAx: { value: new Vector2(0, 1) }, uK: { value: new Vector3() }, uScour: { value: new Color(1.2, 1.2, 1.2) }, uSeed: { value: 3.7 } };
    this.mesh = new Mesh(geo, new ShaderMaterial({ vertexShader: V, fragmentShader: F, lights: true, transparent: true, depthWrite: false, side: 2, blending: CustomBlending, blendSrc: DstColorFactor, blendDst: ZeroFactor, uniforms: this.u })); this.mesh.frustumCulled = false; this.mesh.receiveShadow = true; this.mesh.renderOrder = 5; this.mesh.visible = false; this.mesh.name = 'landespur';
  }
  /** neuer Landeplatz: Netz wird über einige Bilder verteilt an das Gelände gelegt */
  start(center: Vector3, fwd: Vector3, scour: [number, number, number], strength: number, soft: number) {
    this.origin.copy(center); this.up.copy(center).normalize(); eastNorth(this.up, this.e, this.s); this.s.negate(); const l = center.length(), t = this.g.terrain!; this.origin.multiplyScalar((t.R + t.heightAt(center)) / l); this.built = 0; this.live = true; this.body = this.g.world.ref.id; this.there = 0; this.scour = strength; this.want = 1; this.u.uScour.value.setRGB(...scour); this.u.uK.value.set(0, 0, soft); this.u.uSeed.value = (Math.abs(center.x + center.z) % 97) + 1; const a = this.u.uAx.value as Vector2; a.set(fwd.dot(this.e), fwd.dot(this.s)).normalize();
  }
  /** Schiffsachse neu ausrichten */ turn(fwd: Vector3) { (this.u.uAx.value as Vector2).set(fwd.dot(this.e), fwd.dot(this.s)).normalize(); }
  /** Teller i an der wahren Position p mit Halbmesser r eindrücken */
  foot(i: number, p: Vector3, r: number) { const a = this.u.uAx.value as Vector2, e = _p.copy(p).sub(this.origin).dot(this.e), s = _p.dot(this.s); (this.u.uFeet.value[i] as Vector4).set(e * -a.y + s * a.x, e * a.x + s * a.y, 0, r); }
  /** Teller i ohne Abdruck */ noFoot(i: number) { (this.u.uFeet.value[i] as Vector4).set(1e3, 1e3, 0, 0.1); }
  /** Stärke der Ausblasspur nachführen */ set scourTo(v: number) { this.scour = Math.max(this.scour, v); }
  clear() { this.live = false; this.mesh.visible = false; }
  private build(n: number) {
    const t = this.g.terrain!, aP = this.mesh.geometry.attributes.aP.array as Float32Array, P = this.P.array as Float32Array, N = this.N.array as Float32Array, tot = this.P.count, end = Math.min(tot, this.built + n);
    for (let i = this.built; i < end; i++) { const x = aP[i * 2], z = aP[i * 2 + 1]; _p.copy(this.origin).addScaledVector(this.e, x).addScaledVector(this.s, z); const r = _p.length(), h = t.heightAt(_p); _p.multiplyScalar((t.R + h) / r); t.normalAt(_p, 0.35, _n); _n.toArray(N, i * 3); _p.sub(this.origin).toArray(P, i * 3); } this.built = end; if (end === tot) { this.P.needsUpdate = this.N.needsUpdate = true; }
  }
  update(dt: number, ship: number) {
    const g = this.g; if (!this.live || g.world.ref.id !== this.body || !g.terrain || g.surfaceId !== this.body) { this.mesh.visible = false; return; } if (this.built < this.P.count) this.build(180); const ok = this.built >= this.P.count; this.mesh.visible = ok && g.world.camera.distanceToSquared(this.origin) < 4e6; if (!ok) return;
    const k = this.u.uK.value as Vector3; this.there += (ship - this.there) * (1 - Math.exp(-dt * 5)); k.x = this.there; k.y += (this.scour - k.y) * (1 - Math.exp(-dt * 1.2)); g.world.place(this.mesh, this.origin);
  }
}
const _p = new Vector3(), _n = new Vector3();
