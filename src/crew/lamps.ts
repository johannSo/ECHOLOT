import { Texture, Vector2, Vector3, Vector4, Matrix4, WebGLRenderTarget } from 'three';
import type { Game } from '../core/game'; import type { Pipeline, ScreenPass } from '../render/pipeline'; import { DEPTH_GLSL } from '../render/pipeline'; import { LOOKS } from '../world/looks';
const N = 3, NG = 6;
/* Licht fremder Lampen, ohne einen dritten Scheinwerfer im Spiel (jeder weitere hieße: alle Programme neu übersetzen). Aus der Tiefe folgt der Ort jedes Bildpunkts, aus ihren Ableitungen die Fläche, also trifft der Kegel Boden, Fels, Schiff und Leute wie der eigene. Feinheiten des Bodens kommen aus dem Bild selbst: Verhältnis zur Nachbarschaft */
const FRAG = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc; uniform vec2 uPx; uniform vec4 uP[${N}],uG[${NG}]; /*Ort,Stärke*/ uniform vec3 uD[${N}],uGd[${NG}]; uniform vec2 uCone;  uniform vec3 uAlb,uTint,uAbs; uniform float uAir,uSkip,uT; uniform mat4 uProj; ${DEPTH_GLSL}
vec3 at(vec2 u,out float s){ vec3 r=rayDir(u); s=sceneDist(u,r); return r*s; }
float cone(float c){ float s=smoothstep(uCone.x,uCone.y,c); return s*s; }
void main(){ vec3 c=texture(uSrc,vUv).rgb; float s; vec3 rd=rayDir(vUv); vec3 P=at(vUv,s); vec3 add=vec3(0.); bool solid=s<220.&&s>uSkip;
 vec3 n=vec3(0.),alb=uAlb; if(solid){ float a,b,e,f; vec3 X=at(vUv+vec2(uPx.x,0.),a),x=at(vUv-vec2(uPx.x,0.),b),Y=at(vUv+vec2(0.,uPx.y),e),y=at(vUv-vec2(0.,uPx.y),f); vec3 dx=abs(a-s)<abs(b-s)?X-P:P-x, dy=abs(e-s)<abs(f-s)?Y-P:P-y; n=normalize(cross(dx,dy)); if(dot(n,rd)>0.) n=-n;
  vec3 m=vec3(0.); for(int k=0;k<8;k++){ float q=float(k)*2.4; m+=texture(uSrc,vUv+vec2(cos(q),sin(q))*uPx*(3.+float(k)*1.7)).rgb; } float l0=dot(c,vec3(.3,.6,.1)),l1=dot(m,vec3(.0375,.075,.0125)); alb*=clamp((l0+1e-7)/(l1+1e-7),.45,1.9); }
 for(int i=0;i<${N};i++){ float I=uP[i].w; if(I<=0.) continue; vec3 L=uP[i].xyz, D=uD[i].xyz;
  if(solid){ vec3 d=P-L; float r2=dot(d,d); vec3 l=d/sqrt(r2+1e-5); float nl=dot(n,-l); vec3 T=exp(-uAbs*(sqrt(r2)+s)); add+=alb*T*(I*cone(dot(l,D))*max(0.,nl)*smoothstep(.02,.25,r2)/(r2+.05)/3.14159); }
  if(uAir>0.){ /* Dunst, Staub oder Wasser im Kegel */ float t0=max(0.,dot(L,rd)-9.),t1=min(s,dot(L,rd)+9.); if(t1>t0){ float j=.5+.3*(fract(52.98*fract(dot(gl_FragCoord.xy,vec2(.0671,.00584))+uT))-.5), tc=dot(L,rd), h=sqrt(max(dot(L,L)-tc*tc,0.)+.03), a0=atan((t0-tc)/h), a1=atan((t1-tc)/h); /* gleiche Winkel um die Lampe: 1/r² steckt im Schritt, kein Korn */ vec3 a=vec3(0.); for(int k=0;k<14;k++){ float t=tc+h*tan(mix(a0,a1,(float(k)+j)/14.)); vec3 d=rd*t-L; float r=length(d)+1e-4; a+=exp(-uAbs*(r+t))*cone(dot(d,D)/r); } float g=dot(rd,-D); add+=uTint*a*(I*uAir*(a1-a0)/(14.*h)*(.35+.9*pow(.5+.5*g,6.))); } }
 }
 for(int i=0;i<${NG};i++){ vec3 L=uG[i].xyz; float k=uG[i].w; if(k<=0.) continue; vec4 q=uProj*vec4(L,1.); if(q.w>.05){ /* Blick in die Lampe: kleiner Hof um das Glas, verdeckt, wenn etwas davor steht */ vec2 u=q.xy/q.w*.5+.5; if(all(lessThan(abs(u-.5),vec2(.52)))){ float D0=length(L), v=0.; for(int k=0;k<5;k++){ vec2 w=u+vec2(k==1?2.:k==2?-2.:0.,k==3?2.:k==4?-2.:0.)*uPx; vec3 r=rayDir(w); v+=sceneDist(w,r)>D0-.35?.2:0.; } float f=max(0.,dot(normalize(-L),uGd[i])); vec2 p=(vUv-u)/uPx.y*vec2(uPx.y/uPx.x,1.)*uPx.y; float r=length(p), z=max(.0013,.034/D0); add+=uTint*exp(-uAbs*D0)*k*v*(pow(f,3.)*.9+.05)*(.5*smoothstep(3.,14.,D0)*exp(-r*r/(z*z))+(.004+min(uAir*4.,.05))*z/(r+z*.6)*exp(-r*11.)); } } }
 o=vec4(c+add,1.); }`;
/** Lampen der anderen: nachts (oder unter dem Eis) als echtes Licht im Bild, am Tag aus */
export class FriendLight implements ScreenPass {
  enabled = false; private p = Array.from({ length: N }, () => new Vector4()); private d = Array.from({ length: N }, () => new Vector3()); private n = 0; private h = Array.from({ length: NG }, () => new Vector4()); private hd = Array.from({ length: NG }, () => new Vector3()); private m = 0; private proj = new Matrix4();
  readonly u: Record<string, { value: any }> = { uSrc: { value: null }, uDepth: { value: null }, uInvProjRot: { value: null }, uNear: { value: 0.05 }, uProj: { value: this.proj }, uP: { value: this.p }, uD: { value: this.d }, uG: { value: this.h }, uGd: { value: this.hd }, uCone: { value: new Vector2(0.868, 0.991) }, uAlb: { value: new Vector3(0.12, 0.12, 0.12) }, uTint: { value: new Vector3(1, 0.955, 0.88) }, uAbs: { value: new Vector3() }, uAir: { value: 0 }, uSkip: { value: 0 }, uT: { value: 0 }, uPx: { value: { x: 1, y: 1 } } };
  constructor(private g: Game, /** unter dem Eis erst nach dem Wasser: Flächen tragen ihre Schwächung schon */ readonly order = -20) { }
  init() { if (this.g.pipeline?.passes && !this.g.pipeline.passes.includes(this)) this.g.pipeline.passes.push(this); }
  clear() { this.n = this.m = 0; this.enabled = false; for (const p of this.p) p.w = 0; for (const p of this.h) p.w = 0; }
  /** Ort und Richtung in der Szene (Kamera = 0), Stärke wie SpotLight.intensity */
  put(pos: Vector3, dir: Vector3, I: number) { if (this.n >= N || I <= 0) return; this.p[this.n].set(pos.x, pos.y, pos.z, I); this.d[this.n++].copy(dir); this.enabled = true; }
  /** Blick ins Glas: Hof je Linse, k = Leuchtdichte */ glow(pos: Vector3, dir: Vector3, k: number) { if (this.m >= NG || k <= 0) return; this.h[this.m].set(pos.x, pos.y, pos.z, k); this.hd[this.m++].copy(dir); this.enabled = true; }
  /** an Land: Bodenfarbe und Dunst des Körpers */
  land(skip: number) { const b = this.g.world.ref, L = LOOKS[b.style ?? 'ice'] ?? LOOKS.ice, p = b.atmo?.p0 ?? 0, u = this.u; (u.uAlb.value as Vector3).set(...(L.tint as [number, number, number])); (u.uTint.value as Vector3).set(1, 0.955, 0.88); (u.uAbs.value as Vector3).set(0, 0, 0); u.uAir.value = p > 5e4 ? 0.012 : p > 50 ? 0.0022 : 0; u.uSkip.value = skip; }
  render(P: Pipeline, src: Texture, depth: Texture, dst: WebGLRenderTarget) { const u = this.u, c = this.g.camera; u.uSrc.value = src; u.uDepth.value = depth; u.uInvProjRot.value = P.invProjRot; u.uNear.value = c.near; u.uPx.value.x = 1 / P.w; u.uPx.value.y = 1 / P.h; u.uT.value = (u.uT.value + 0.618) % 1; this.proj.multiplyMatrices(c.projectionMatrix, _m.extractRotation(c.matrixWorld).invert()); P.draw(P.mat('freundlicht', FRAG, u), dst); }
}
const _m = new Matrix4();
