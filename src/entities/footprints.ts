import { BufferAttribute, BufferGeometry, CustomBlending, DataTexture, DstColorFactor, DynamicDrawUsage, InstancedBufferAttribute, InstancedBufferGeometry, LinearFilter, LinearMipmapLinearFilter, Mesh, Points, RGBAFormat, ShaderMaterial, UniformsLib, UniformsUtils, UnsignedByteType, Vector2, Vector3, ZeroFactor, NormalBlending, ClampToEdgeWrapping, Color } from 'three';
import type { Game, GameSystem } from '../core/game';
import type { Eva, StepEvent } from '../game/eva';
import { LAMP_GLSL, NOISE_GLSL, U } from '../render/shared';
import { LOOKS } from '../world/looks';
import { noise3 } from '../world/height';
import { clamp, saturate } from '../core/math';

const MAX = 400, QW = 0.25, QL = 0.44, HLO = -0.040, HHI = 0.014, DUST = 4000;
/** Weichheit des Bodens: 0 = keine Abdrücke */
const SOFT: Record<string, number> = { moon: 1, mercury: 1, callisto: 0.9, miranda: 0.9, mars: 0.85, enceladus: 0.95, triton: 0.6, ganymede: 0.6, io: 0.7, titan: 0.35, europa: 0 };
/** Staub je Tritt, Farbe kommt aus dem Look */ const DUSTY: Record<string, number> = { moon: 1, mercury: 1, callisto: 0.9, miranda: 1, mars: 0.8, enceladus: 1, triton: 0.7, ganymede: 0.6, io: 0.7, titan: 0.12, europa: 0.25 };

/** Relief eines Überschuh-Abdrucks (Maße nach AS11-40-5877): Rand, neun Querrippen, aufgeworfener Saum. RG = Normale, B = Höhe, A = Deckung */
function bootTexture(): DataTexture {
  const W = 256, H = 448, h = new Float32Array(W * H), cov = new Float32Array(W * H), px = QW / W, py = QL / H; const ss = (a: number, b: number, x: number) => { const t = saturate((x - a) / (b - a)); return t * t * (3 - 2 * t); };
  const half = (y: number) => 0.0655 + 0.0085 * ss(-0.02, 0.09, y) - 0.004 * ss(-0.05, 0.0, y) * (1 - ss(0.0, 0.06, y));
  for (let j = 0; j < H; j++) for (let i = 0; i < W; i++) {
    const x0 = (i + 0.5) * px - QW / 2, y = (j + 0.5) * py - QL / 2, x = x0 - 0.007 * ss(-0.02, 0.16, y), hw = half(y), L = 0.166; // Umriss: abgerundete Enden
    const rE = 0.062, ey = Math.abs(y) - (L - rE); let d: number; if (ey > 0) { const u = Math.max(0, Math.abs(x) - (hw - rE)); d = Math.hypot(u, ey) - rE; } else d = Math.abs(x) - hw;
    const n1 = noise3(x0 * 95, y * 95, 1.3, 5), n2 = noise3(x0 * 260, y * 260, 4.1, 6), n3 = noise3(x0 * 32, y * 32, 7.7, 9); d += 0.0013 * n1 + 0.0007 * n2 + 0.0018 * n3;
    let z: number; if (d < 0) { // Sohle
      const tilt = -0.0035 * Math.cos((y / L) * 3), inner = ss(-0.0105, -0.0135, d), p = (y + L) / 0.0345, f = p - Math.floor(p), bar = ss(0.0, 0.07, f) - ss(0.70, 0.76, f);
      z = -0.026 + tilt - inner * (1 - bar) * 0.0085 + 0.0006 * n2 + 0.0012 * n3 * inner; z += 0.0265 * ss(-0.0052, 0.0, d); if (n3 > 0.38 && y > 0.09) z += 0.006 * (n3 - 0.38); }
    else { const crumb = Math.max(0, n1 * 0.6 + n2 * 0.5 + 0.25); z = 0.0085 * Math.exp(-d / 0.011) * (0.3 + 1.5 * crumb) + 0.0040 * crumb * Math.exp(-d / 0.022); }
    h[j * W + i] = z; cov[j * W + i] = d < 0 ? 1 : Math.exp(-Math.max(0, d - 0.004) / 0.012) * ss(0.045, 0.02, d); if (i < 3 || j < 3 || i > W - 4 || j > H - 4) cov[j * W + i] = 0;
  }
  const out = new Uint8Array(W * H * 4); const at = (i: number, j: number) => h[clamp(j, 0, H - 1) * W + clamp(i, 0, W - 1)];
  for (let j = 0; j < H; j++) for (let i = 0; i < W; i++) { const sx = (at(i + 1, j) - at(i - 1, j)) / (2 * px), sy = (at(i, j + 1) - at(i, j - 1)) / (2 * py), l = Math.hypot(sx, sy, 1), k = (j * W + i) * 4; out[k] = 127.5 - (127.5 * sx) / l; out[k + 1] = 127.5 - (127.5 * sy) / l; out[k + 2] = saturate((h[j * W + i] - HLO) / (HHI - HLO)) * 255; out[k + 3] = cov[j * W + i] * 255; }
  const t = new DataTexture(out, W, H, RGBAFormat, UnsignedByteType); t.generateMipmaps = true; t.minFilter = LinearMipmapLinearFilter; t.magFilter = LinearFilter; t.wrapS = t.wrapT = ClampToEdgeWrapping; t.anisotropy = 8; t.needsUpdate = true; return t;
}

const PV = /* glsl */ `
#include <common>
#include <shadowmap_pars_vertex>
attribute vec3 iPos, iDir, iNrm; attribute vec4 iPar; /*Seite, Stärke, Zeit, Zufall*/ uniform float uT; varying vec2 vUv; varying vec3 vRel, vT, vB, vN; varying vec2 vS;
void main(){ vN=iNrm; vB=normalize(iDir-iNrm*dot(iDir,iNrm)); vT=cross(vB,vN); vec2 Q=position.xy*2.1; vUv=vec2(iPar.x>0.?Q.x:-Q.x,Q.y)+.5; vS=vec2(iPar.y*smoothstep(0.,.12,uT-iPar.z),iPar.w);
 vec4 worldPosition=modelMatrix*vec4(iPos+vT*Q.x*${QW.toFixed(3)}+vB*Q.y*${QL.toFixed(3)}+vN*.004,1.); vRel=worldPosition.xyz; gl_Position=projectionMatrix*viewMatrix*worldPosition;
 float d=length(vRel); gl_Position.z*=d/(d-min(d*.5,.03+.006*d)); // Tiefe umgekehrt: etwas vor das Gelände ziehen
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*(worldPosition+vec4(vN*directionalLightShadows[i].shadowNormalBias*1.5,0.));
 #endif
}`;
/* Der Abdruck multipliziert das Gelände mit dem Verhältnis der Beleuchtung (Relief zu ebener Fläche): Albedo und fremde Schatten bleiben so exakt erhalten. */
const PF = /* glsl */ `
#include <common>
#include <packing>
#include <lights_pars_begin>
#include <shadowmap_pars_fragment>
varying vec2 vUv; varying vec3 vRel, vT, vB, vN; varying vec2 vS; uniform sampler2D uTex; uniform vec3 uSunDir, uSunColor, uAmbSky, uAmbGround, uUp; uniform vec2 uLook; /*lunar, sss*/ uniform vec3 uDist;
${LAMP_GLSL}${NOISE_GLSL}
const vec2 SZ=vec2(${QW.toFixed(3)},${QL.toFixed(3)}); float lod; float hgt(vec2 u){ return mix(${HLO.toFixed(3)},${HHI.toFixed(3)},textureLod(uTex,u,lod).b); }
float shade(vec3 N, vec3 L, vec3 V){ float nl=max(dot(N,L),0.), nv=max(dot(N,V),.05); float d=mix(nl,2.*nl/(nl+nv)*.72,uLook.x); return mix(d,max(0.,(dot(N,L)+.35)/1.35)*.86,uLook.y); }
void main(){
 float dist=length(vRel); vec3 V=-vRel/dist;
 // Aufgewühlter Boden rund um den Tritt ist dunkler als die unberührte Kruste (so wirken Apollo-Spuren von weitem)
 vec2 hq=(vUv-.5)*vec2(.95,1.); float hn=vn2(vUv*7.+vS.y*37.)*.6+vn2(vUv*19.+vS.y*11.)*.4; float halo=vS.x*(1.-smoothstep(.42,1.02,length(hq)*1.1+(hn-.5)*.9)); vec3 hd=mix(vec3(1.),uDist,halo);
 vec2 dxu=dFdx(vUv), dyu=dFdy(vUv); vec3 T=normalize(vT), B=normalize(vB), N0=normalize(vN); float side=vS.y<0.?-1.:1.; vec3 Tm=T*side; // gespiegelter Fuß
 vec3 vt=vec3(dot(V,Tm),dot(V,B),max(dot(V,N0),.2)); vec2 u=vUv, dx=dxu, dy=dyu;
 // Rand erst hinter der Parallaxe: Der vertiefte Teil verschiebt sich um bis zu 8 cm über das Bildfeld der Vorlage hinaus
 if(any(greaterThan(abs(vUv-.5),.5+.054*abs(vt.xy)/vt.z/SZ))){ if(halo<.01) discard; gl_FragColor=vec4(hd,1.); return; }
 { vec2 q=dxu*vec2(256.,448.), w=dyu*vec2(256.,448.); lod=max(0.,.5*log2(max(max(dot(q,q),dot(w,w)),1e-6))-1.); }
 if(dist<14.){ float z=${HHI.toFixed(3)}; vec2 st=-vt.xy/vt.z/SZ*(.054/10.); u=vUv+st*(-2.6); for(int i=0;i<10;i++){ if(hgt(u)>=z) break; z-=.0054; u+=st; } } if(any(greaterThan(abs(u-.5),vec2(.496)))){ if(halo<.01) discard; gl_FragColor=vec4(hd,1.); return; }
 vec4 t=textureGrad(uTex,u,dx,dy); float m=t.a*vS.x; if(m<.004){ gl_FragColor=vec4(hd,1.); return; } vec2 nx=t.rg*2.-1.; vec3 nt=vec3(nx,sqrt(max(.02,1.-dot(nx,nx)))); vec3 N=normalize(Tm*nt.x+B*nt.y+N0*nt.z); float h=mix(${HLO.toFixed(3)},${HHI.toFixed(3)},t.b);
 vec3 L=uSunDir; float gl=dot(N0,L); float sh=gl>-.05?csmShadow():0.; vec3 lt=vec3(dot(L,Tm),dot(L,B),gl); float self=1.;
 if(lt.z>.01&&dist<30.){ vec2 sd=lt.xy/SZ; float tn=(${HHI.toFixed(3)}-h)/lt.z; tn=min(tn,.2); float j=h12(gl_FragCoord.xy)*.6, pw=.4*max(length(dyu*SZ),length(dxu*SZ)); for(int i=0;i<12;i++){ float s=tn*(float(i)+.25+j)/12.; float over=hgt(u+sd*s)-(h+lt.z*s+.0004); self=min(self,1.-smoothstep(0.,.0016+s*.012+pw,over)); } }
 float ao=clamp(1.+(h-.0)*16.,.45,1.); float hs=.5+.5*dot(N0,uUp); vec3 amb=(uAmbSky*hs+uAmbGround*(1.-hs)); vec3 ambN=uAmbSky*(.5+.5*dot(N,uUp))+uAmbGround*(.5-.5*dot(N,uUp));
 // Nachbarwände werfen Licht in den Schatten zurück
 vec3 S=uSunColor*sh/PI; vec3 a=S*shade(N0,L,V)+amb, b=S*(shade(N,L,V)*self+.05*max(gl,0.))+ambN*ao;
 for(int i=0;i<2;i++){ vec3 l; vec3 E=lampIrradiance(i,vRel,l)/PI; a+=E*shade(N0,l,V); b+=E*shade(N,l,V); }
 vec3 r=(b+1e-7)/(a+1e-7); float inside=smoothstep(-.004,-.014,h); r*=mix(.93,1.07,inside); gl_FragColor=vec4(mix(vec3(1.),clamp(r,0.,2.6),m)*hd,1.); }`;

const DV = /* glsl */ `
attribute vec3 aVel; attribute vec4 aA; /*Geburt, Dauer, Größe, Zufall*/ attribute vec4 aB; /*Deckung, Wachstum, Licht, Art*/ uniform float uT, uGrav, uPx, uDrag; uniform vec3 uUpA, uWind, uSunDir, uSunColor, uAmbSky, uAmbGround, uCol; varying vec4 vC; varying float vSoft;
${LAMP_GLSL}
void main(){ float t=uT-aA.x; if(t<0.||t>aA.y){ gl_Position=vec4(2.,2.,-1.,1.); gl_PointSize=0.; vC=vec4(0.); return; } float gas=aB.w; float k=gas>.5?6.:uDrag; vec3 mv; if(k>.01){ float e=(1.-exp(-k*t))/k; mv=aVel*e+(gas>.5?vec3(0.):uWind*(t-e)-uUpA*.10*t*t); } else mv=aVel*t-uUpA*(.5*uGrav*t*t);
 vec4 w=modelMatrix*vec4(position+mv,1.); gl_Position=projectionMatrix*viewMatrix*w; float d=max(.15,length(w.xyz)); float sz=aA.z+aB.y*t; float px=sz*uPx/d; float dens=pow(aA.z/sz,2.); float a=aB.x*mix(1.,dens,.8); float q=t/aA.y; a*=k>.01?smoothstep(0.,.08,q)*pow(1.-q,1.3):(1.-smoothstep(.9,1.,q)); a*=smoothstep(.12,.5,d); if(px<1.4){ a*=px*px/1.96; px=1.4; } gl_PointSize=min(px,220.); vSoft=aA.z>.012?1.:0.;
 vec3 V=normalize(-w.xyz); float c=dot(-V,uSunDir); float ph=.55+.9*pow(.5+.5*c,5.)+.25*pow(.5-.5*c,3.); vec3 E=uSunColor*ph*aB.z*.5+uAmbSky+uAmbGround*.5; for(int i=0;i<2;i++){ vec3 l; E+=lampIrradiance(i,w.xyz,l)*.6; } vec3 col=gas>.5?vec3(.8,.86,.92):uCol; vC=vec4(col*E/3.14159,a); }`;
const DF = /* glsl */ `varying vec4 vC; varying float vSoft; void main(){ vec2 p=gl_PointCoord*2.-1.; float r=dot(p,p); if(r>1.) discard; float a=vC.a*mix(1.,(1.-r)*(1.-r),vSoft); if(a<.0015) discard; gl_FragColor=vec4(vC.rgb,a); }`;

/** Spuren im Boden und Staub von den Stiefeln */
export class Footprints implements GameSystem {
  name = 'footprints'; count = 0; private head = 0; private mesh!: Mesh; private geo!: InstancedBufferGeometry; private aPos!: InstancedBufferAttribute; private aDir!: InstancedBufferAttribute; private aNrm!: InstancedBufferAttribute; private aPar!: InstancedBufferAttribute; private readonly anchor = new Vector3(); private soft = 1; private dusty = 1; private mat!: ShaderMaterial;
  private pts!: Points; private dGeo!: BufferGeometry; private dHead = 0; private dMat!: ShaderMaterial; private lastDust = -99; private jetAcc = 0; private airless = true;
  constructor(private g: Game) { }
  /** Abdruck-Material für alte Spuren an Schauplätzen (gleiche Attribute iPos/iDir/iNrm/iPar) */ get material() { return this.mat; }
  init() {
    const g = this.g, q = (this.geo = new InstancedBufferGeometry()); q.setAttribute('position', new BufferAttribute(new Float32Array([-0.5, -0.5, 0, 0.5, -0.5, 0, 0.5, 0.5, 0, -0.5, 0.5, 0]), 3)); q.setIndex([0, 1, 2, 0, 2, 3]);
    const I = (n: number) => { const a = new InstancedBufferAttribute(new Float32Array(MAX * n), n); a.setUsage(DynamicDrawUsage); return a; }; q.setAttribute('iPos', (this.aPos = I(3))); q.setAttribute('iDir', (this.aDir = I(3))); q.setAttribute('iNrm', (this.aNrm = I(3))); q.setAttribute('iPar', (this.aPar = I(4))); q.instanceCount = 0;
    this.mat = new ShaderMaterial({ vertexShader: PV, fragmentShader: PF, lights: true, transparent: true, depthWrite: false, blending: CustomBlending, blendSrc: DstColorFactor, blendDst: ZeroFactor, uniforms: { ...UniformsUtils.clone(UniformsLib.lights), ...U, uTex: { value: bootTexture() }, uT: { value: 0 }, uLook: { value: new Vector2(1, 0) }, uDist: { value: new Color(0.78, 0.77, 0.76) } } });
    this.mesh = new Mesh(q, this.mat); this.mesh.frustumCulled = false; this.mesh.receiveShadow = true; this.mesh.renderOrder = 6; this.mesh.name = 'footprints'; this.mesh.visible = false; g.scene.add(this.mesh);
    const d = (this.dGeo = new BufferGeometry()), D = (n: number) => { const a = new BufferAttribute(new Float32Array(DUST * n), n); a.setUsage(DynamicDrawUsage); return a; }; d.setAttribute('position', D(3)); d.setAttribute('aVel', D(3)); d.setAttribute('aA', D(4)); d.setAttribute('aB', D(4)); (d.attributes.aA.array as Float32Array).fill(-1e3);
    this.dMat = new ShaderMaterial({ vertexShader: DV, fragmentShader: DF, transparent: true, depthWrite: false, blending: NormalBlending, uniforms: { ...U, uT: { value: 0 }, uGrav: { value: 1.6 }, uPx: { value: 800 }, uDrag: { value: 0 }, uUpA: { value: new Vector3() }, uWind: { value: new Vector3() }, uCol: { value: new Color(0.12, 0.115, 0.105) } } });
    this.pts = new Points(d, this.dMat); this.pts.frustumCulled = false; this.pts.renderOrder = 30; this.pts.visible = false; this.pts.name = 'stiefelstaub'; g.scene.add(this.pts);
    g.events.on('step', (e: StepEvent) => this.onStep(e)); g.events.on('surface', () => this.setup()); this.setup();
  }
  private setup() {
    const b = this.g.world.ref, st = b.style ?? 'ice', L = LOOKS[st] ?? LOOKS.ice; this.soft = SOFT[st] ?? 0.5; this.dusty = DUSTY[st] ?? 0.4; this.mat.uniforms.uLook.value.set(L.lunar, L.sss); (this.dMat.uniforms.uCol.value as Color).setRGB(...L.tint).multiplyScalar(L.tint[0] < 0.2 ? 5.5 : L.tint[0] < 0.4 ? 2.6 : 1.6); /* einzelne Körner streuen heller als die poröse Fläche */ const at = b.atmo; this.airless = !at || at.p0 < 50; (this.mat.uniforms.uDist.value as Color).setRGB(...(st === 'mars' ? [0.6, 0.53, 0.47] : L.sss > 0.2 ? [0.76, 0.82, 0.9] : [0.44, 0.435, 0.43]) as [number, number, number]); this.dMat.uniforms.uDrag.value = this.airless ? 0 : at!.p0 > 1e4 ? 5 : 2.6; this.clear();
  }
  clear() { this.count = this.head = 0; if (this.geo) this.geo.instanceCount = 0; }
  onRef() { this.clear(); this.lastDust = -99; }
  private rebase(p: Vector3) { // Anker nachziehen, damit Float32 genau bleibt
    if (this.count && this.anchor.distanceToSquared(p) < 4e6) return; if (!this.count) { this.anchor.copy(p); return; } const d = _a.copy(this.anchor).sub(p), A = this.aPos.array as Float32Array; for (let i = 0; i < this.count; i++) { A[i * 3] += d.x; A[i * 3 + 1] += d.y; A[i * 3 + 2] += d.z; } this.aPos.clearUpdateRanges(); this.aPos.needsUpdate = true; this.anchor.copy(p); this.lastDust = -99;
  }
  /** Abdruck setzen: Ort (wahr), Laufrichtung, Bodennormale */
  add(pos: Vector3, dir: Vector3, n: Vector3, left: boolean, strength: number) {
    const t = this.g.terrain; if (!t) return; this.rebase(pos); const i = this.head; this.head = (i + 1) % MAX; this.count = Math.min(MAX, this.count + 1); this.geo.instanceCount = this.count; const l = pos.length(), k = (t.R + t.heightAt(pos)) / l;
    this.aPos.setXYZ(i, pos.x * k - this.anchor.x, pos.y * k - this.anchor.y, pos.z * k - this.anchor.z); this.aDir.setXYZ(i, dir.x, dir.y, dir.z); this.aNrm.setXYZ(i, n.x, n.y, n.z); this.aPar.setXYZW(i, left ? -1 : 1, strength, this.g.time, left ? -(0.2 + Math.random() * 0.8) : 0.2 + Math.random() * 0.8);
    for (const a of [this.aPos, this.aDir, this.aNrm, this.aPar]) { a.addUpdateRange(i * a.itemSize, a.itemSize); a.needsUpdate = true; }
  }
  /** Tritt eines Mitspielers (crew/figures.ts): dieselben Spuren, derselbe Staub */ friend(e: StepEvent) { this.onStep(e); }
  private onStep(e: StepEvent) {
    if (e.surface === 'metal' || e.surface === 'rock' || e.kind === 'ladder') return; const t = this.g.terrain; if (!t) return; const up = _u.copy(e.pos).normalize(); e.pos.setLength(t.R + t.heightAt(e.pos)); const n = t.normalAt(e.pos, 0.22, _n), slope = n.dot(up);
    if (this.soft > 0 && slope > 0.84 && e.kind !== 'scuff' && !(e.kind === 'jump' || e.kind === 'hop')) { const a = (Math.random() - 0.5) * 0.12 + (e.foot === 'L' ? 0.1 : -0.1), r = _b.crossVectors(e.dir, up), d = _d.copy(e.dir).multiplyScalar(Math.cos(a)).addScaledVector(r, -Math.sin(a)); this.add(e.pos, d, n, e.foot === 'L', this.soft * (0.86 + 0.14 * e.power)); }
    if (this.dusty > 0) this.kick(e, up, n);
  }
  /** Staub folgt im Vakuum exakten Wurfparabeln, in Luft bremst er und treibt ab */
  private kick(e: StepEvent, up: Vector3, n: Vector3) {
    const g = this.g, eva = g.get<Eva>('eva'), gr = eva.grav, big = e.kind === 'land' ? 1.7 : e.kind === 'jump' ? 1.5 : e.kind === 'lope' ? 1 : e.kind === 'scuff' ? 1.2 : 0.55, N = Math.round((this.airless ? 210 : 34) * this.dusty * big * (0.4 + e.power)), lit = eva.clearRay(_c.copy(e.pos).addScaledVector(up, 0.25), g.world.sunDir, 40) < 39 ? 0 : 1; const sp = e.vel.length(), f = sp > 0.2 ? _d.copy(e.vel).addScaledVector(up, -e.vel.dot(up)).normalize() : _d.copy(e.dir), side = _b.crossVectors(f, up);
    // Langsamer in kleiner Schwerkraft: die Flugweite bleibt überschaubar
    const V = (this.airless ? 0.42 + 0.34 * Math.sqrt(gr) : 0.7) * (0.6 + 0.9 * e.power);
    for (let i = 0; i < N; i++) { const radial = e.kind === 'land' || e.kind === 'jump', a = Math.random() * 6.283, w = (Math.random() + Math.random() + Math.random()) / 1.5 - 1; const el = 0.16 + 0.75 * Math.random() * Math.random(); _a.set(0, 0, 0);
      if (radial) _a.addScaledVector(f, Math.cos(a)).addScaledVector(side, Math.sin(a)); else _a.addScaledVector(f, 0.9).addScaledVector(side, w * 0.95).normalize(); _c.copy(e.pos).addScaledVector(_a, radial ? 0.12 : 0.1 + 0.08 * Math.random()).addScaledVector(side, radial ? 0 : w * 0.05).addScaledVector(n, 0.012); const v = V * (0.35 + 0.95 * Math.random()); _a.multiplyScalar(v * Math.cos(el)).addScaledVector(up, v * Math.sin(el)); if (!radial) _a.addScaledVector(f, 0.12 * sp);
      const fine = i % 3 !== 0; if (this.airless) { const life = Math.min(9, (2 * _a.dot(up) + 0.02) / gr + 0.02); this.emit(_c, _a, life, fine ? 0.014 + 0.022 * Math.random() : 0.003 + 0.004 * Math.random(), fine ? 0.2 : 0.9, fine ? 0.11 : 0, lit, 0); }
      else this.emit(_c, _a, fine ? 1.1 + 1.4 * Math.random() : 0.35, fine ? 0.07 + 0.09 * Math.random() : 0.004 + 0.004 * Math.random(), fine ? 0.05 : 0.7, fine ? 0.22 : 0, lit, 0); }
  }
  private emit(p: Vector3, v: Vector3, life: number, size: number, alpha: number, grow: number, lit: number, kind: number) {
    const t = this.g.time; if (t - this.lastDust > 12) { this.dAnchor.copy(p); (this.dGeo.attributes.aA.array as Float32Array).fill(-1e3); this.dHead = 0; this.dirty = true; this.dFrom = 0; this.dN = DUST + 1; } this.lastDust = t; const i = this.dHead; this.dHead = (i + 1) % DUST; const A = this.dGeo.attributes as Record<string, BufferAttribute>, o = this.dAnchor; A.position.setXYZ(i, p.x - o.x, p.y - o.y, p.z - o.z); A.aVel.setXYZ(i, v.x, v.y, v.z); A.aA.setXYZW(i, t % 4096, life, size, Math.random()); A.aB.setXYZW(i, alpha, grow, lit, kind); if (!this.dirty) { this.dirty = true; this.dFrom = i; this.dN = 0; } this.dN++;
  }
  private readonly dAnchor = new Vector3(); private dirty = false; private dFrom = 0; private dN = 0;
  /** Kaltgas: kurze, kaum sichtbare Strahlen aus Eiskristallen */
  private jets(dt: number) {
    const e = this.g.get<Eva>('eva'); if (!e?.active || e.jet.lengthSq() < 0.03) return; this.jetAcc += dt * 150 * Math.min(1, e.jet.length() * 1.6); const back = _d.copy(e.face).negate(), side = _b.crossVectors(e.face, e.up), j = _n.copy(e.jet).normalize(); while (this.jetAcc > 1) { this.jetAcc--; const s = Math.random() < 0.5 ? -1 : 1; _c.copy(e.pos).addScaledVector(e.up, 1.32 - 0.2 * j.dot(e.up)).addScaledVector(back, 0.33).addScaledVector(side, s * 0.24); _a.copy(j).multiplyScalar(-(7 + 6 * Math.random())); _a.x += Math.random() - 0.5; _a.y += Math.random() - 0.5; _a.z += Math.random() - 0.5; _a.add(e.vel); this.emit(_c, _a, 0.16 + 0.14 * Math.random(), 0.018, 0.07, 0.9, 1, 1); }
  }
  late(dt: number) {
    const g = this.g, w = g.world; this.jets(dt); const near = this.count > 0 && g.surfaceReady && w.camera.distanceTo(this.anchor) < 3500; this.mesh.visible = near; if (near) { w.place(this.mesh, this.anchor); this.mat.uniforms.uT.value = g.time; }
    const on = g.time - this.lastDust < 10; this.pts.visible = on; if (on) { const u = this.dMat.uniforms, up = _u.copy(this.dAnchor).normalize(), eva = g.get<Eva>('eva'); w.place(this.pts, this.dAnchor); u.uT.value = g.time % 4096; u.uGrav.value = eva?.grav ?? 1.6; u.uUpA.value.copy(up); u.uPx.value = g.pipeline.h / (2 * Math.tan((g.view.fov * Math.PI) / 360)); if (!this.airless) u.uWind.value.set(up.z, 0, -up.x).normalize().multiplyScalar(w.ref.id === 'titan' ? 0.4 : 1.6); if (this.dirty) { const wrap = this.dFrom + this.dN > DUST; for (const k in this.dGeo.attributes) { const a = (this.dGeo.attributes as any)[k] as BufferAttribute; a.clearUpdateRanges(); if (!wrap) a.addUpdateRange(this.dFrom * a.itemSize, this.dN * a.itemSize); a.needsUpdate = true; } this.dirty = false; } }
  }
}
const _a = new Vector3(), _b = new Vector3(), _c = new Vector3(), _d = new Vector3(), _u = new Vector3(), _n = new Vector3();
