import { BufferAttribute, DataArrayTexture, DataTexture, DataUtils, DoubleSide, FloatType, FrontSide, Frustum, HalfFloatType, InstancedBufferAttribute, InstancedBufferGeometry, LinearFilter, Matrix4, Mesh, NearestFilter, PerspectiveCamera, RepeatWrapping, RGBAFormat, RGFormat, ShaderMaterial, Sphere, Texture, UniformsLib, UniformsUtils, Vector2, Vector3, Vector4 } from 'three';
import TerrainWorker from '../world/terrain.worker.ts?worker';
import { cubeDir, dirToCube, FACE_U, HeightField, HeightInit, RockJob } from '../world/height';
import type { World } from '../world/world';
import type { Assets } from './assets';
import { LAMP_GLSL, NOISE_GLSL, U } from './shared';
import { CASTER, type Cascade } from './csm';

const Q = 32, PN = Q + 3, NN = Q * 2 + 1, MAXL = 1536, MAX_LEVEL = 21, MAXV = 768, SH_N = 384, SH_K = 3, M1 = 1024, M2 = 2 ** 21, /** Maschenweiten der Netze: dieselbe Kachel wird gröber gezeichnet, solange die Abweichung unter einem Bildpunkt (Schatten: Texel) bleibt */ STEP = [1, 2, 4, 8];
interface Tile { key: string; f: number; level: number; ix: number; iy: number; m: number; state: 0 | 1 | 2; layer: number; c: Vector3; br: number; hc: number; hmin: number; hmax: number; dir: Vector3; tan: Vector3; bit: Vector3; u0: number; v0: number; size: number; used: number; pr: number; parent: Tile | null; kids: Tile[] | null; /** Quader um c in den Achsen tan, bit, dir (m) */ box: number[]; /** Abweichung der Netze mit 2-, 4-, 8facher Maschenweite (m) */ err: number[]; /** die acht Nachbarn derselben Stufe */ nb: Tile[] | null }

/** Oberflächenlook eines Körpers */
export interface SurfaceLook { base: string; second: string; rock: string; /** Kachelgrößen in m (0 = aus dem Manifest) */ baseSize: number; secondSize: number; rockSize: number; /** 0 Lambert … 1 Mondstaub (Lommel-Seeliger + Oppositionseffekt) */ lunar: number; rough: number; spec: number; /** Farbe des Bodens aus der Nähe und ihr Gewicht gegen die Weltkarte */ tint: [number, number, number]; tintMix: number; secondBias: number; rockSlope: number; bump: number; /** Lichtstreuung im Eis */ sss: number; saturation: number;
  /** Reliefdetail (public/assets/terrain/relief_*.webp) und Stärke */ relief: 'crater' | 'ice' | 'rock'; reliefK: number; /** Farbfaktoren für den Helligkeitskanal der Höhenfunktion bei +1 / −1 */ bright: [number, number, number]; dark: [number, number, number]; /** Glitzern von Eiskristallen */ glint: number; /** Nässe am Ufer: Stärke, Bandhöhe m */ wet: [number, number]; /** Farbkontrast der Detailtextur */ contrast: number; /** Gewicht der Reliefkachel in der Helligkeit */ reliefA: number; /** Gewicht des 13fachen Detailmaßstabs (0 bei gerichteten Rippeln) */ far: number;
  /** Geröll: GLB unter assets/props, Blöcke >1 m je m², Exponent, Häufung, Farbmischung zum Boden, Helligkeit, Staubauflage */ rocks: { glb: string; k: number; exp: number; clump: number; tint: number; gain: number; dust: number } | null;
  /** Farbfaktor der beiden Bodenarten (z. B. dunkler Sand / heller Schutt auf dem Mars) */ tintA: [number, number, number]; tintB: [number, number, number]; /** Bildton in Bodennähe: Belichtung, Kontrast */ tone: [number, number]; /** Farbe des gespiegelten Horizonthimmels gegenüber dem Himmelsmittel */ skyTint: [number, number, number]; /** Schichtung im Fels: Stärke, Mächtigkeit m */ strata: [number, number]; /** Farbkorrektur über alles (gleicht den Farbstich der Tonwertkurve aus) */ cast: [number, number, number];
  /** Blick aus der Höhe (ab wenigen km, blendet unterhalb ganz aus): n Verstärkung der Hangneigung, grain Gewicht der skalenfreien Reliefkachel (sie sieht aus jeder Höhe gleich aus und nimmt sonst den Maßstab), map Kontrast der Weltkarte gegen ihr Umfeld (<1 beruhigt), cav Gewicht des Hohlraumterms, dark Vertiefung dunkler Einheiten, sat Sättigung der Karte, hue Farbfaktor (gleicht den Dunst aus) */ aerial: { n: number; grain: number; map: number; cav: number; dark: number; sat: number; hue: [number, number, number] } | null;
  /** rostrote Salze in Rissen und Rillen (Europa) */ salt: number }

export const TERRAIN_VERT_PARS = /* glsl */ `
precision highp sampler2DArray;
in vec4 aOff; in vec4 aDet; in vec4 aTan; uniform sampler2DArray uPos;
vec4 tpos(ivec2 g,int l){ return texelFetch(uPos, ivec3(g,l),0); }
/* Geomorphing: ungerade Punkte gleiten auf die Kante des doppelt so weiten Netzes, bevor dieses (oder die Elternkachel) übernimmt. sc = Entfernungsmaß, st = Maschenweite */
float morphOf(float d,float s){ return clamp((d/s-1.42)/.5,0.,1.); }
void terrainVertex(float sc, int st, out vec3 rel, out vec4 P, out vec2 grid){
  ivec2 g=ivec2(position.xy); int l=int(aOff.w+.5); P=tpos(g,l); vec2 a=clamp(vec2(g)-1.,0.,32.); grid=a; bool skirt=g.x==0||g.y==0||g.x==34||g.y==34;
  float m=morphOf(length(aOff.xyz+P.xyz),sc);
  ivec2 od=ivec2(a)&st; if(!skirt&&m>0.&&(od.x+od.y)>0){ vec4 A=tpos(g-od,l),B=tpos(g+od,l); P=mix(P,(A+B)*.5,m); }
  rel=aOff.xyz+P.xyz; }
`;
/** Fernschatten: Schattenhöhenkarten in drei Stufen um die Kamera (Berge werfen kilometerlange Schatten) */
export const FARSH_GLSL = /* glsl */ `
uniform highp sampler2DArray uShTex; uniform vec4 uShO[3]; uniform vec3 uShE[3]; uniform vec3 uShN[3]; uniform vec3 uShU[3]; uniform float uSunAng;
float farShadow(vec3 rel, vec3 up, float fp){ float s=1., w=1., lod=length(rel)*.0016+fp*.1; // Ungenauigkeit des fernen Gitters
 for(int k=0;k<3;k++){ if(uShO[k].w<=0.) continue; vec2 q=vec2(dot(up,uShE[k]),dot(up,uShN[k]))*uShO[k].w; float e=max(abs(q.x),abs(q.y)); if(e>.96||dot(up,uShU[k])<.2) continue;
  vec2 t=textureLod(uShTex,vec3(q*.5+.5,float(k)),0.).rg; float z=dot(rel-uShO[k].xyz,uShU[k]), tol=.3+lod+uPlanet.w/uShO[k].w*(2.*.05/384.), b=t.g*uSunAng+.5*tol; float v=smoothstep(-b,b,z-t.r+tol); float a=smoothstep(.96,k==2?.75:.5,e); s-=w*a*(1.-v); w*=1.-a; if(w<=.01) break; }
 return s; }
`;
/** Reflexionsmodell für alle Böden und Steine. M = (Mondanteil, Rauheit, Spiegelanteil, Streuung im Eis). Ergebnis inkl. cosθ. */
export const SURF_GLSL = /* glsl */ `
uniform vec4 uShine;
vec3 surfBRDF(vec3 alb, vec3 N, vec3 V, vec3 L, vec4 M){
 // weicher Terminator: Unebenheit unterhalb der Pixelgröße, sonst flimmern flache Lichteinfälle
 float NoL=dot(N,L), nl=max(.5*(NoL+sqrt(NoL*NoL+.010))-.006,0.)*smoothstep(-.24,.02,NoL), nv=max(dot(N,V),.03), cg=clamp(dot(L,V),-1.,1.), g=acos(cg);
 float opp=1.+.75/(1.+tan(min(g,3.)*.5)/.07);                          // Schattenverbergung (Hapke B0, h)
 float ls=2.*nl/(nl+nv)*.62*opp*mix(1.,.62,smoothstep(0.,2.4,g));      // Lommel-Seeliger mit Phasenabfall
 vec3 df=vec3(mix(nl,ls,M.x));
 if(M.w>0.){ float w=max(0.,(NoL+.32)/1.32); df=mix(df,w*w*vec3(.80,.90,1.)+nl*.12,M.w); }
 vec3 H=normalize(L+V); float nh=max(dot(N,H),0.),a2=M.y*M.y; a2*=a2; float D=a2/(3.14159*pow(nh*nh*(a2-1.)+1.,2.)), k=M.y*.5+.1, G=1./((nl*(1.-k)+k)*(nv*(1.-k)+k)*4.), F=.04+.96*pow(1.-max(dot(H,V),0.),5.);
 return alb*RECIPROCAL_PI*df+vec3(min(nl*D*G*F*M.z,8.)); }
/* Himmelslicht am Hang: gleichmäßig oder, bei Planetenschein, aus Richtung des Planeten (ausgedehnte Quelle, weiche Kante) */
float skyVis(vec3 N, vec3 up){ float h=.5+.5*dot(N,up); if(uShine.w<=.01) return h; float x=dot(N,uShine.xyz)+.16, a=.5*(x+sqrt(x*x+.05))/1.2, b=max(.16,(dot(up,uShine.xyz)+.22)/1.22); return mix(h,.18+.82*min(a/b,2.6),uShine.w); }
vec3 kanal(float a, vec3 hi, vec3 lo){ return a>0.?mix(vec3(1.),hi,a):mix(vec3(1.),lo,-a); }
`;
export const CSM_SEL = /* glsl */ `
#if defined( USE_SHADOWMAP ) && NUM_DIR_LIGHT_SHADOWS > 2
#define CSM_S(i) getShadow(directionalShadowMap[i],directionalLightShadows[i].shadowMapSize,1.,directionalLightShadows[i].shadowBias,directionalLightShadows[i].shadowRadius,vDirectionalShadowCoord[i])
/* nur die nötigen Kaskaden abtasten; die nächstgröbere kennt auch entferntere Schattenwerfer */
float sunCsm(){ float e0=csmEdge(vDirectionalShadowCoord[0]),e1=csmEdge(vDirectionalShadowCoord[1]),e2=csmEdge(vDirectionalShadowCoord[2]); float s=1.;
 if(e1<1.){ s=CSM_S(1); if(e0<1.) s=min(s,mix(CSM_S(0),1.,smoothstep(.85,1.,e0))); if(e1>.85&&e2<1.) s=mix(s,CSM_S(2),smoothstep(.85,1.,e1)); return s; }
 if(e2<1.) return mix(CSM_S(2),1.,smoothstep(.85,1.,e2)); return 1.; }
#else
float sunCsm(){ return 1.; }
#endif
`;
const VERT = /* glsl */ `
${'#include <common>'}
${'#include <shadowmap_pars_vertex>'}
${TERRAIN_VERT_PARS}
in vec4 aPar; in vec4 aDet2;
uniform vec4 uPlanet; uniform vec3 uSunDir; uniform sampler2DArray uNrm; out vec3 vRel; out vec3 vDir; out vec2 vGrid; flat out ivec2 vLay; flat out vec2 vQuad; out vec3 vDet; out vec2 vDet2; flat out vec3 vAx; out float vH; flat out float vMs;
const vec3 FU[6]=vec3[6](vec3(0.,0.,-1.),vec3(0.,0.,1.),vec3(1.,0.,0.),vec3(1.,0.,0.),vec3(1.,0.,0.),vec3(-1.,0.,0.));
void main(){ vec3 rel; vec4 P; vec2 g; terrainVertex(aDet2.w,int(aDet2.z+.5),rel,P,g); vec3 pos=rel; if(position.x<.5||position.y<.5||position.x>33.5||position.y>33.5) rel=aOff.xyz+tpos(ivec2(clamp(position.xy,1.,33.)),int(aOff.w+.5)).xyz; /* Schürzen werden beleuchtet wie die Kachelkante, sonst schimmern sie als dunkle Haarlinie durch */ vRel=rel; vDir=(rel-uPlanet.xyz)/uPlanet.w; vGrid=g/32.; vLay=ivec2(aOff.w+.5,aPar.z+.5); vQuad=aPar.xy; vH=P.w; vAx=FU[int(aPar.w+.5)]; vMs=aTan.w;
 vDet=vec3(aDet.xy+g/32.*aDet.z, P.w); vDet2=aDet2.xy+g/32.*aDet.z; vec4 worldPosition=vec4(rel,1.);
 gl_Position=projectionMatrix*viewMatrix*vec4(pos,1.);
 #if defined(USE_SHADOWMAP) && NUM_DIR_LIGHT_SHADOWS > 0
  // Versatz längs der wahren Flächennormalen und nur so weit, wie die Fläche gegen das Licht geneigt ist: sonst verschatten sich Steilwände in den groben Kaskaden selbst
  vec3 up=normalize(vDir), Tu=normalize(vAx-up*dot(vAx,up)); vec2 nt=texelFetch(uNrm,ivec3(ivec2(g+.5)*2,vLay.x),0).xy; vec3 un=normalize(Tu*nt.x+cross(up,Tu)*nt.y+up*sqrt(max(.02,1.-dot(nt,nt)))); float nl=clamp(dot(un,uSunDir),0.,1.), k=.35+1.35*sqrt(1.-nl*nl);
  for(int i=0;i<NUM_DIR_LIGHT_SHADOWS;i++) vDirectionalShadowCoord[i]=directionalShadowMatrix[i]*(worldPosition+vec4(un*directionalLightShadows[i].shadowNormalBias*k,0.));
 #endif
}`;
const FRAG = /* glsl */ `
precision highp sampler2DArray;
${'#include <common>'}
${'#include <packing>'}
${'#include <lights_pars_begin>'}
${'#include <shadowmap_pars_fragment>'}
in vec3 vRel; in vec3 vDir; in vec2 vGrid; flat in ivec2 vLay; flat in vec2 vQuad; in vec3 vDet; in vec2 vDet2; flat in vec3 vAx; in float vH; flat in float vMs;
uniform sampler2DArray uNrm, uDetA, uDetN; uniform sampler2D uMap, uRelief; uniform float uMapV; uniform vec3 uSunDir, uSunColor, uAmbSky, uAmbGround; uniform vec4 uPlanet; uniform vec3 uSizes; uniform vec3 uMeans; uniform vec3 uRange; uniform vec4 uL1; /*lunar, rough, spec, bump*/ uniform vec4 uTint; uniform vec4 uL2; /*secondBias, rockSlope, sss, sat*/ uniform vec4 uL3; /*reliefK, glint, contrast, feinste Reliefoktave log2 m*/ uniform vec3 uBright, uDark, uTintA, uTintB, uSkyTint, uCast; uniform float uTime, uSea, uMapGain, uPix; uniform vec4 uWet; uniform vec2 uStrata; uniform vec4 uFern; /*Höhenblick: Neigung, Reliefkorn, Kartenkontrast−1, Hohlraum*/ uniform vec3 uFern2; /*Tiefe dunkler Einheiten, Gewicht, Sättigung−1*/ uniform vec3 uFernC; uniform float uSalt;
${LAMP_GLSL}${NOISE_GLSL}${SURF_GLSL}${FARSH_GLSL}${CSM_SEL}
float morphOf(float d,float s){ return clamp((d/s-1.42)/.5,0.,1.); }
/* Gitterdrehung (2,1;-1,2): bleibt über Kachelgrenzen periodisch */
const mat2 R2=mat2(2.,-1.,1.,2.);
/* periodisches Rauschen (P Zellen): Bodenkoordinaten laufen nach 1024 m um, sonst schnitte dort eine gerade Naht durch den Boden */
float vnp(vec2 p,float P){ vec2 i=floor(p),f=p-i; f=f*f*(3.-2.*f); vec2 a=mod(i,P),b=mod(i+1.,P); return mix(mix(h12(a),h12(vec2(b.x,a.y)),f.x),mix(h12(vec2(a.x,b.y)),h12(b),f.x),f.y); }
struct Det{ vec3 a; float h; vec2 n; float ao; /* Saum der Risse 0…1 (nur mit uSalt) */ };
/* Detailsatz in zwei Maßstäben; der feine wird stellenweise versetzt, damit sich nichts wiederholt */
Det detail(vec2 p, vec2 dx, vec2 dy, float l, float sz, float mean, float dist){
 float f=smoothstep(sz*55.,sz*8.,dist); mat2 Q=l>1.5?mat2(1.):R2; /* Fels: Schichtung bleibt waagerecht */ vec2 q=Q*p, dpx=dx/sz, dpy=dy/sz; float s2=max(1.,floor(1024./(sz*13.)+.5))/1024.;
 vec4 a1=vec4(vec3(mean),.5); vec3 n1=vec3(0.,0.,1.); if(uWet.w>0.){ vec2 qx=Q*dx*s2,qy=Q*dy*s2; a1=textureGrad(uDetA,vec3(q*s2,l),qx,qy); n1=textureGrad(uDetN,vec3(q*s2,l),qx,qy).xyz*2.-1.; } vec2 m1=l>1.5?n1.xy:vec2(2.*n1.x-n1.y,n1.x+2.*n1.y)/2.236;
 vec4 a0=vec4(vec3(mean),.5); vec3 n0=vec3(0.,0.,1.);
 if(f>0.){ float v=vnp(p/8.,128.)*6., i=floor(v), w=smoothstep(.38,.62,v-i); vec2 o0=vec2(h12(vec2(i,l)),h12(vec2(l+3.,i))), o1=vec2(h12(vec2(i+1.,l)),h12(vec2(l+3.,i+1.)));
  if(w<.99){ a0=textureGrad(uDetA,vec3(p/sz+o0,l),dpx,dpy); n0=textureGrad(uDetN,vec3(p/sz+o0,l),dpx,dpy).xyz*2.-1.; }
  if(w>.01){ vec4 b=textureGrad(uDetA,vec3(p/sz+o1,l),dpx,dpy); vec3 c=textureGrad(uDetN,vec3(p/sz+o1,l),dpx,dpy).xyz*2.-1.; a0=w<.99?mix(a0,b,w):b; n0=w<.99?mix(n0,c,w):c; } }
 float rim=0.; if(f>0.&&uSalt>0.&&l<.5){ float v=vnp(p/8.,128.)*6., i=floor(v+.5); vec3 c=vec3(p/sz+vec2(h12(vec2(i,l)),h12(vec2(l+3.,i))),l); float lp=log2(max(length(dpx),length(dpy))*1024.), lo=max(3.6,lp); rim=f*smoothstep(5.2,3.4,lp)*smoothstep(0.,.13,abs(v-floor(v)-.5))*smoothstep(.01,.09,textureLod(uDetA,c,lo+2.4).a-textureLod(uDetA,c,lo).a); }
 Det d; d.a=mix(vec3(1.),a0.rgb/mean,f)*mix(vec3(1.),a1.rgb/mean,.55*uWet.w); d.h=mix(.5,a0.a,f)*.75+mix(.5,a1.a,uWet.w)*.25; d.n=n0.xy/max(n0.z,.35)*f+m1/max(n1.z,.35)*.55*uWet.w; d.ao=rim; return d; }
/* skalenfreies Relief: zwei benachbarte Oktaven derselben Kachel, stets etwa 1 Texel je Pixel */
vec3 relief(vec2 p1, vec2 p2, vec3 up, float px, out float str){
 float L=max(uL3.w,log2(px*860.)), i=floor(L), f=L-i; vec3 r=vec3(0.); vec3 a=abs(up); float mx=max(a.x,max(a.y,a.z)), mi=a.x+a.y+a.z-mx-min(a.x,min(a.y,a.z)); float edge=(.785398-atan(mi/mx))*uPlanet.w;
 vec2 d1x=dFdx(p2), d1y=dFdy(p2);
 for(int k=0;k<2;k++){ float o=i+float(k), P=exp2(o), w=k==0?1.-f:f; vec2 p=(P>1000.?p2:p1)/P, gx=d1x/P, gy=d1y/P; bool odd=mod(o,2.)>.5; if(odd){ p=vec2(p.y,-p.x)+.37; gx=vec2(gx.y,-gx.x); gy=vec2(gy.y,-gy.x); }
  vec3 t=textureGrad(uRelief,p,gx,gy).xyz*2.-1.; if(odd) t.xy=vec2(-t.y,t.x); r+=t*w*clamp(edge/(P*.12),0.,1.); }
 str=1.; return r; }
void main(){
 vec3 V=normalize(-vRel); float dist=length(vRel); vec3 up=normalize(vDir), Tu=normalize(vAx-up*dot(vAx,up)), Bu=cross(up,Tu);
 vec4 nt=texture(uNrm,vec3((vGrid*64.+.5)/65.,float(vLay.x))); float mo=morphOf(dist,vMs); if(mo>0.) nt=mix(nt,texture(uNrm,vec3(((vQuad+vGrid)*32.+.5)/65.,float(vLay.y))),mo);
 float cav=nt.z, ch=nt.w; float nq=dot(nt.xy,nt.xy); vec3 Ng=normalize((Tu*nt.x+Bu*nt.y)*(1.+uFern.x/(1.+4.*nq))+up*sqrt(max(.02,1.-nq))); // aus der Höhe flache Hänge überzeichnen, steile lassen
 // am Umriss zeigen interpolierte Normalen sonst vom Betrachter weg (dunkle Säume)
 { float q=dot(Ng,V); if(q<.06) Ng=normalize(Ng+V*(.06-q)); }
 // Weltkarte
 vec2 uv=vec2(atan(-up.z,up.x)/6.28318530718+.5, uMapV*asin(clamp(up.y,-1.,1.))/3.14159265359+.5); vec2 dx=dFdx(uv),dy=dFdy(uv); dx.x-=floor(dx.x+.5); dy.x-=floor(dy.x+.5); vec3 macro=textureGrad(uMap,uv,dx,dy).rgb*uMapGain;
 // aus der Höhe: Farbton aus der weichen Karte (die scharfe zeigt vergrößert ihre Kompressionsblöcke), Zeichnung aus der Helligkeit gegen das Umfeld
 if(uFern2.y>0.){ vec3 mb=textureLod(uMap,uv,3.+max(0.,log2(float(textureSize(uMap,0).x)*max(length(dx),length(dy))+1e-6))).rgb*uMapGain; const vec3 lw=vec3(.2126,.7152,.0722); mb=max(mix(vec3(dot(mb,lw)),mb,1.+uFern2.z),0.)*uFernC; macro=mix(macro,mb*pow(clamp(dot(macro,lw)/max(dot(mb,lw),.004),.35,2.),1.+uFern.z),uFern2.y); }
 vec3 B=normalize(cross(Ng,Tu)), T=cross(B,Ng); float slope=1.-dot(Ng,up), NoV=max(dot(Ng,V),.05), px=dist*uPix/sqrt(NoV), pr=max(dist*uPix,dist*uPix/(NoV*9.)); // pr: Breite quer zum Blick (anisotrope Filterung übernimmt die Tiefe), sonst zerlaufen Strukturen zu Schlieren
 float rs; vec3 rl=relief(vDet.xy,vDet2,up,pr,rs); float rk=uL3.x*mix(uL3.w<1.5?1.:.8,1.,smoothstep(20.,300.,dist))*smoothstep(20.5,18.5,log2(pr*860.))*uFern.y; rl*=rk; ch+=rl.z*uWet.z;
 // Schichtung je Pixel aus der Höhe: bleibt scharf, wo die Normalenkacheln gröber sind als der Bildschirm
 if(uStrata.x>0.){ vec2 hd=vec2(dot(Ng,Tu),dot(Ng,Bu)); float sl=length(hd), n1=vnp(vDet2/512.,4096.), n2=vnp(vDet2/128.,16384.), n3=vnp(vDet2/32.,65536.); hd/=max(sl,1e-3);
  // Staub deckt flache Stellen zu; an Hängen liegen die Bänke frei
  float q=uStrata.x*smoothstep(-.5,-.2,ch)*smoothstep(80.,20.,px)*smoothstep(.42,.72,n1*.5+n2*.32+n3*.2+min(sl,.3)*.75), hw=vH+16.*n1+4.*n2;
  if(q>.01) for(int k=0;k<3;k++){ float L=uStrata.y*(k==0?4.:k==1?1.:.23), t=hw/L; t+=.35*sin(t*1.7)+.25*sin(t*.61+1.); float w=fwidth(t), vis=q*(k==0?.6:1.)*(1.-smoothstep(.12,.42,w)); if(vis<=.01) continue; float i=floor(t), f=t-i, e=smoothstep(1.-max(w*1.5,.10),1.,f), a=h12(vec2(i,float(k))), b=h12(vec2(i+1.,float(k))), st=smoothstep(.02,.1,sl); ch+=vis*((mix(a,b,e)-.5)*.75-.3*smoothstep(.16+w,0.,f)*st); rl.xy-=hd*smoothstep(1.-max(w*3.,.2),1.-w,f)*st*vis*.5; } }
 vec3 ddx=dFdx(vDet),ddy=dFdy(vDet); float near=smoothstep(uSizes.x*260.,uSizes.x*40.,dist); vec3 dc=vec3(1.); float dh=.5, wr=0., dl=1.; vec2 dn=vec2(0.), sp=vec2(0.); float rim=0.; float micro=1., lay=0.;
 if(near>0.){
  Det D; D.a=vec3(1.); D.h=.5; D.n=vec2(0.); D.ao=0.;
  float v=vnp(vDet.xy/32.,32.)*.55+vnp(vDet.xy/8.+17.,128.)*.45, ws=smoothstep(.46,.60,v+uL2.x+cav*.25);
  if(ws<.97){ D=detail(vDet.xy,ddx.xy,ddy.xy,0.,uSizes.x,uMeans.x,dist); D.a*=uTintA; rim=D.ao*(1.-ws); }
  if(ws>.03){ Det d=detail(vDet.xy+31.7,ddx.xy,ddy.xy,1.,uSizes.y,uMeans.y,dist); d.a*=uTintB; if(ws<.97) ws=smoothstep(.25,.75,ws+(d.h-D.h)*.6); else ws=1.; D.a=mix(D.a,d.a,ws); D.h=mix(D.h,d.h,ws); D.n=mix(D.n,d.n,ws); lay=step(.5,ws); }
  wr=smoothstep(uL2.y,uL2.y+.08,slope+(D.h-.5)*.05+cav*.03); if(wr>.003){ Det d; float bx=smoothstep(-.12,.12,abs(dot(Ng,Tu))-abs(dot(Ng,Bu)));
   // stets seitlich projiziert: Schichtung läuft so waagerecht um den Hang
   { if(bx<.98) { d=detail(vDet.xz,ddx.xz,ddy.xz,2.,uSizes.z,uMeans.z,dist); d.n.y*=-sign(dot(Ng,Bu)); } if(bx>.02){ Det e=detail(vDet.yz,ddx.yz,ddy.yz,2.,uSizes.z,uMeans.z,dist); e.n=vec2(-sign(dot(Ng,Tu))*e.n.y,e.n.x); if(bx<.98){ d.a=mix(d.a,e.a,bx); d.h=mix(d.h,e.h,bx); d.n=mix(d.n,e.n,bx); } else d=e; } } D.a=mix(D.a,d.a,wr); D.h=mix(D.h,d.h,wr); D.n=mix(D.n,d.n*.7,wr); }
  dc=D.a; dh=D.h; dn=D.n*near; }
 vec2 gr=rl.xy*(1.-.3*near)-dn*uL1.w; vec3 N=normalize(Ng-T*gr.x-B*gr.y); { float q=dot(N,V); if(q<.04) N=normalize(N+V*(.04-q)); }
 // Farbe: Weltkarte gibt Grundton, Höhenfunktion helle/dunkle Einheiten, Detail die Körnung
 dl=dot(dc,vec3(.3333)); vec3 alb=macro; float tw=uTint.a*smoothstep(6000.,60.,dist); alb=mix(alb,uTint.rgb*(.6+.4*dot(macro,vec3(.3333))/max(.02,dot(uTint.rgb,vec3(.3333)))),tw);
 alb*=kanal(clamp(ch,-1.,1.),uBright,pow(uDark,vec3(1.+uFern2.x))); alb*=mix(vec3(1.),pow(max(mix(vec3(dl),dc,.6),.05),vec3(uL3.z)),near); alb*=1.+cav*(.10+uFern.w);
 if(uSalt>0.){ float a=smoothstep(.36,.62,vnp(vDet.xy/8.+5.,128.)*.55+vnp(vDet.xy/32.,32.)*.45), g=max(max(smoothstep(-.05,-.32,cav),smoothstep(.34,.26,dh))*smoothstep(20.,6.,dist),rim); alb*=mix(vec3(1.),mix(uDark,uDark*uDark,g),uSalt*min(1.,g*(.75+.35*a)+.1*a*near)); } // kräftig im Riss, zum Saum hin blasser; stellenweise nur ein Hauch
 alb*=uCast; float lum=dot(alb,vec3(.2126,.7152,.0722)); alb=max(mix(vec3(lum),alb,uL2.w),0.);
 vec4 M=vec4(uL1.x,clamp(uL1.y*(.85+.3*dh),.06,1.),uL1.z,uL2.z*(1.-.6*wr));
 if(uWet.x>0.){ float w=uWet.x*max(smoothstep(uSea+uWet.y,uSea+uWet.y*.1,vH+(dh-.5)*.5), .55*smoothstep(-.25,-.8,ch)); w*=smoothstep(.75,.35,dh)*.6+.4; alb*=mix(1.,.42,w); M.y=mix(M.y,.17,w); M.z=mix(M.z,1.,w); N=normalize(mix(N,Ng,w*.6)); /* unter der Flüssigkeit spiegelt der Grund nicht, das tut deren Oberfläche (sites/ligeia.ts) */ M.z*=mix(1.,smoothstep(uSea-.05,uSea,vH),smoothstep(40000.,20000.,dist)); }
 // Sonne: Kaskaden, Fernschatten, Körperhorizont
 float gn=dot(Ng,uSunDir), sh=gn>-.12?sunCsm():0., fp=dist*uPix/NoV, fg=.2*smoothstep(5000.,30000.,fp); sh*=smoothstep(-.03-fg,.05-fg*.5,gn); if(sh>0.) sh*=farShadow(vRel+Ng*6.,up,fp);
 sh*=smoothstep(-.09,0.,dot(up,uSunDir)+.045);
 #ifdef MICRO
 // Kleinschatten der Krümel und Kiesel: kurzer Marsch durch das Höhenbild des feinen Maßstabs
 if(sh>0.&&dist<14.&&wr<.5){ vec3 L=uSunDir; float lz=max(dot(L,Ng),.05); vec2 st=vec2(dot(L,T),dot(L,B)); float sz=lay>.5?uSizes.y:uSizes.x, hr=lay>.5?uRange.y:uRange.x; vec2 p=lay>.5?vDet.xy+31.7:vDet.xy; float v=vnp(p/8.,128.)*6., i=floor(v+.5); vec2 o=vec2(h12(vec2(i,lay)),h12(vec2(lay+3.,i))); float lod=max(0.,log2(px/(sz/1024.))); if(lod<3.5){ float h0=textureLod(uDetA,vec3(p/sz+o,lay),lod).a, j=h12(gl_FragCoord.xy), len=hr*.8/lz*length(st); vec2 dir=st/max(length(st),1e-3); float occ=0.; len=min(len,.22);
  for(int k=0;k<6;k++){ float t=(float(k)+.25+.75*j)/6.; t*=t; float q=textureLod(uDetA,vec3((p+dir*len*t)/sz+o,lay),lod).a; occ=max(occ,((q-h0)*hr-len*t*lz/max(length(st),1e-3))/(hr*.22+len*t*.12)); } sh*=1.-.85*clamp(occ,0.,1.)*smoothstep(14.,7.,dist)*smoothstep(3.5,2.,lod); } }
 #endif
 vec3 Li=uSunColor*sh; vec3 col=surfBRDF(alb,N,V,uSunDir,M)*Li;
 // Glitzern: einzelne Kristallfacetten im Pixelraster
 if(uL3.y>0.&&dist<60.&&sh>0.){ float gs=exp2(ceil(log2(max(px*1.6,.004)))); vec2 c=floor(vDet.xy/gs); vec3 r=vec3(h12(c),h12(c+71.3),h12(c+153.7)); vec3 gN=normalize(N+(T*(r.x-.5)+B*(r.y-.5))*1.5); float gh=dot(gN,normalize(uSunDir+V)); vec2 f=fract(vDet.xy/gs)-.5; col+=Li*uL3.y*smoothstep(.9990,.9999,gh)*step(.55,r.z)*smoothstep(.25,.02,dot(f,f))*3.*smoothstep(60.,15.,dist); }
 // Umgebung: Himmel + Boden-/Planetenlicht, Hohlraumterm; im Eis bleibt Schatten bläulich hell
 float ao=clamp(1.+cav*(.5-.6*uL2.z),.45,1.)*mix(1.,.55+.9*dh,.5*near), hs=skyVis(N,up); float ha=.5+.5*dot(normalize(N+Ng),up); vec3 am=(uAmbSky*hs+uAmbGround*(.09+.71*(1.-ha)))*ao; col+=alb*RECIPROCAL_PI*am*(1.+M.w*vec3(-.05,-.02,.17));
 { vec3 R=reflect(-V,N); float fr=(.04+.96*pow(1.-max(dot(N,V),0.),5.))*M.z*(1.-M.y*.8); col+=uAmbSky*uSkyTint*fr*smoothstep(-.1,.3,dot(R,up))*RECIPROCAL_PI; }
 for(int i=0;i<2;i++){ vec3 L; vec3 E=lampIrradiance(i,vRel,L); if(E.r+E.g+E.b>0.) col+=surfBRDF(alb,N,V,L,M)*E; }
 gl_FragColor=vec4(col,1.);
}`;
const DEPTH_VERT = /* glsl */ `${TERRAIN_VERT_PARS} void main(){ vec3 rel; vec4 P; vec2 g; terrainVertex(aTan.w,1,rel,P,g); gl_Position=projectionMatrix*viewMatrix*vec4(rel,1.); }`;

/** Zusatzdaten zu Look und Karten (Albedoskala, Mittelwerte der Detailsätze, Reliefkachel) */
export interface TerrainExtras { gain: number; means: [number, number, number]; tiles: [number, number, number]; ranges: [number, number, number]; relief: Texture | null }
export async function loadExtras(A: Assets, id: string, look: SurfaceLook): Promise<TerrainExtras> {
  const x: TerrainExtras = { gain: 1, means: [0.5, 0.5, 0.5], tiles: [look.baseSize || 2, look.secondSize || 2, look.rockSize || 4], ranges: [0.03, 0.03, 0.1], relief: null };
  try { const m = await A.json('bodies/manifest.json'), e = m[id] ?? m.bodies?.[id]; x.gain = e?.color?.albedoScale ?? 1; } catch { /* Karte ohne Skala */ }
  try { const m = await A.json('surface/manifest.json'), S = m.sets ?? m; [look.base, look.second, look.rock].forEach((n, i) => { const e = S[n]; if (!e) return; x.means[i] = e.albedoMeanLinear ?? 0.214; if (![look.baseSize, look.secondSize, look.rockSize][i]) x.tiles[i] = e.tileMeters ?? x.tiles[i]; x.ranges[i] = e.heightRangeMeters ?? x.ranges[i]; }); } catch { /* neutral */ }
  try { x.relief = await A.texture(`terrain/relief_${look.relief}.webp`, { srgb: false, repeat: true }); } catch (e) { console.warn('Relief', e); } return x;
}
/** Uniforms des Fernschattens; Steine und andere Materialien binden dieselben Objekte ein */
export type FarShadowUniforms = Record<'uShTex' | 'uShO' | 'uShE' | 'uShN' | 'uShU' | 'uSunAng', { value: any }>;
interface Patch { half: number; c: Vector3; e: Vector3; n: Vector3; sun: Vector3; data: Float32Array | null; busy: boolean; next: { c: Vector3; e: Vector3; n: Vector3; sun: Vector3 } | null }

/** Nahtloses Kugel-Gelände: Quadtree je Würfelseite, eine Draw-Call-Instanz für alle Kacheln. */
export class Terrain {
  readonly mesh: Mesh; readonly mat: ShaderMaterial; readonly field: HeightField; look: SurfaceLook; readonly farU: FarShadowUniforms; /** Bildhöhe in Pixeln (setzt Game) */ viewH = 900;
  private roots: Tile[] = []; private workers: Worker[] = []; private busy: number[] = []; private queue: Tile[] = []; private free: number[] = []; private vis: Tile[] = []; private cast: Tile[] = [];
  private byKey = new Map<string, Tile>(); private loaded: Tile[] = []; private posTex: DataArrayTexture; private nrmTex: DataArrayTexture; private shTex: DataArrayTexture; private geos: InstancedBufferGeometry[] = []; private parts: Mesh[] = []; /** Schattennetze je Kaskade und Maschenweite */ private casters: { mesh: Mesh; geo: InstancedBufferGeometry; k: number; n: number }[] = []; private dm!: ShaderMaterial; private patches: Patch[] = []; private rockCb = new Map<string, (d: Float64Array) => void>();
  private frame = 0; private uploads: any[] = []; private renderer: any = null; private disposed = false;
  /** LOD-Faktor: Kachel wird geteilt, wenn sie näher als lod·Kantenlänge ist */ lod = 1.8; /** Anpassung, falls der Kachelvorrat nicht reicht */ private fit = 1; drawn = 0; pending = 0; /** zulässige Netzabweichung im Bild (Bildpunkte) */ tol = 2.2; /** Bereich um die Kamera vollständig verfeinert */ nearReady = false; /** gröbere Netze in den Schattenkarten */ castTol = 1; /** Netz je Kaskade·4 + Stufe (−1: die feinste vorhandene) */ private cst = new Int8Array(12).fill(-1); /** gezeichnete Kacheln, denen feinere noch fehlen */ private rough: Tile[] = []; readonly R: number;
  constructor(readonly init: HeightInit, colorMap: Texture, look: SurfaceLook, detA: DataArrayTexture | null, detN: DataArrayTexture | null, workers = 3, extras?: TerrainExtras) {
    this.R = init.R; this.field = new HeightField(init); this.look = look; const R = this.R;
    this.posTex = new DataArrayTexture(null as any, PN, PN, MAXL); Object.assign(this.posTex, { format: RGBAFormat, type: FloatType, minFilter: NearestFilter, magFilter: NearestFilter, internalFormat: 'RGBA32F' });
    this.nrmTex = new DataArrayTexture(null as any, NN, NN, MAXL); Object.assign(this.nrmTex, { format: RGBAFormat, type: HalfFloatType, minFilter: LinearFilter, magFilter: LinearFilter, internalFormat: 'RGBA16F' });
    this.shTex = new DataArrayTexture(null as any, SH_N, SH_N, SH_K); Object.assign(this.shTex, { format: RGFormat, type: FloatType, minFilter: LinearFilter, magFilter: LinearFilter, internalFormat: 'RG32F' });
    for (const t of [this.posTex, this.nrmTex, this.shTex]) { (t.source as any).dataReady = false; t.needsUpdate = true; } for (let i = MAXL - 1; i >= 0; i--) this.free.push(i);
    const p = new Float32Array(PN * PN * 3); for (let b = 0; b < PN; b++) for (let a = 0; a < PN; a++) { p[(b * PN + a) * 3] = a; p[(b * PN + a) * 3 + 1] = b; }
    const pa = new BufferAttribute(p, 3), index = STEP.map((st) => { const q = [0], I: number[] = []; for (let a = 1; a <= Q + 1; a += st) q.push(a); q.push(PN - 1); for (let b = 0; b < q.length - 1; b++) for (let a = 0; a < q.length - 1; a++) { const A = q[b] * PN, B = q[b + 1] * PN, x = q[a], y = q[a + 1]; I.push(A + x, A + y, B + y, A + x, B + y, B + x); } return new BufferAttribute(new Uint16Array(I), 1); });
    const mk = (names: string[], st: number, max: number) => { const g = new InstancedBufferGeometry(); g.setAttribute('position', pa); g.setIndex(index[st]); for (const n of names) { const a = new InstancedBufferAttribute(new Float32Array(max * 4), 4); a.setUsage(35048); g.setAttribute(n, a); } g.instanceCount = 0; return g; };
    this.geos = STEP.map((_, i) => mk(['aOff', 'aDet', 'aTan', 'aPar', 'aDet2'], i, MAXV));
    const X = extras ?? { gain: 1, means: [0.214, 0.214, 0.214], tiles: [2, 2, 4], ranges: [0.03, 0.03, 0.1], relief: null }, q = (s: number) => M1 / Math.max(1, Math.round(M1 / s)), v3 = () => [0, 1, 2].map(() => new Vector3());
    this.farU = { uShTex: { value: this.shTex }, uShO: { value: [0, 1, 2].map(() => new Vector4()) }, uShE: { value: v3() }, uShN: { value: v3() }, uShU: { value: v3() }, uSunAng: { value: 0.00465 } };
    const un = { ...UniformsUtils.clone(UniformsLib.lights), ...U, ...this.farU, uPos: { value: this.posTex }, uNrm: { value: this.nrmTex }, uDetA: { value: detA ?? flat(54, 54, 54, 128) }, uDetN: { value: detN ?? flat(128, 128, 255, 255) }, uMap: { value: colorMap }, uRelief: { value: X.relief ?? flat2() }, uMapV: { value: (colorMap as any)?.isCompressedTexture ? -1 : 1 }, uMapGain: { value: X.gain }, uPix: { value: 0.001 }, uSizes: { value: new Vector3(...X.tiles.map(q)) }, uMeans: { value: new Vector3(...(detA ? X.means : [0.2122, 0.2122, 0.2122])) }, uRange: { value: new Vector3(...X.ranges) }, uL1: { value: new Vector4() }, uL2: { value: new Vector4() }, uL3: { value: new Vector4() }, uBright: { value: new Vector3() }, uDark: { value: new Vector3() }, uTintA: { value: new Vector3(1, 1, 1) }, uTintB: { value: new Vector3(1, 1, 1) }, uSkyTint: { value: new Vector3(1, 1, 1) }, uStrata: { value: new Vector2() }, uCast: { value: new Vector3(1, 1, 1) }, uFern: { value: new Vector4(0, 1, 0, 0) }, uFern2: { value: new Vector3() }, uFernC: { value: new Vector3(1, 1, 1) }, uSalt: { value: 0 }, uTint: { value: new Vector4() }, uSea: { value: init.seaLevel ?? -1e9 }, uWet: { value: new Vector4(0, 1, 0, 0) } };
    this.mat = new ShaderMaterial({ vertexShader: VERT, fragmentShader: FRAG, uniforms: un, lights: true, side: FrontSide, defines: { MICRO: '' } }); this.setLook(look);
    this.parts = this.geos.map((g, i) => { const m = new Mesh(g, this.mat); m.frustumCulled = false; m.receiveShadow = true; m.castShadow = false; m.name = i ? 'terrain_' + STEP[i] : 'terrain'; m.renderOrder = 5; return m; }); this.mesh = this.parts[0]; this.mesh.add(...this.parts.slice(1));
    // Schattenwerfer: je Kaskade eigene Auswahl und eigene Zeichenebene (render/csm.ts), auch hinter der Kamera
    const dm = (this.dm = new ShaderMaterial({ vertexShader: DEPTH_VERT, fragmentShader: 'void main(){ gl_FragColor=vec4(1.); }', uniforms: { uPos: { value: this.posTex } }, side: DoubleSide }));
    for (const [k, st] of [[0, 0], [0, 1], [0, 2], [1, 0], [1, 1], [1, 2], [1, 3], [2, 1], [2, 2], [2, 3]]) { const geo = mk(['aOff', 'aTan'], st, MAXV), mesh = new Mesh(geo, dm); mesh.customDepthMaterial = dm; mesh.frustumCulled = false; mesh.castShadow = true; mesh.layers.set(CASTER + k); mesh.name = 'terrainShadow'; mesh.visible = false; this.mesh.add(mesh); this.casters.push({ mesh, geo, k, n: 0 }); this.cst[k * 4 + st] = this.casters.length - 1; }
    for (let i = 0; i < workers; i++) { const w = new TerrainWorker(); w.onerror = (e) => console.error('Terrain-Worker', e.message, e.lineno); w.onmessage = (e) => this.onMsg(i, e.data); w.postMessage({ t: 'init', init }); this.workers.push(w); this.busy.push(0); }
    for (const h of [6000, 48000, Math.min(400000, R * 0.55)]) this.patches.push({ half: Math.min(h, R * 0.55), c: new Vector3(), e: new Vector3(), n: new Vector3(), sun: new Vector3(), data: null, busy: false, next: null });
    for (let f = 0; f < 6; f++) this.roots.push(this.mk(null, f, 0, 0, 0));
  }
  setLook(l: SurfaceLook) { this.look = l; const u = this.mat.uniforms; u.uL1.value.set(l.lunar, l.rough, l.spec, l.bump); u.uL2.value.set(l.secondBias, l.rockSlope, l.sss, l.saturation); u.uL3.value.set(l.reliefK, l.glint, l.contrast * 0.55, l.relief === 'crater' ? 1 : l.relief === 'rock' ? 1.6 : 2.6); u.uTint.value.set(...l.tint, l.tintMix); u.uBright.value.set(...l.bright); u.uDark.value.set(...l.dark); u.uTintA.value.set(...l.tintA); u.uTintB.value.set(...l.tintB); u.uSkyTint.value.set(...l.skyTint); u.uStrata.value.set(...l.strata); u.uCast.value.set(...l.cast); u.uSalt.value = l.salt; u.uWet.value.set(l.wet[0], l.wet[1], l.reliefA, l.far); }
  private mk(parent: Tile | null, f: number, level: number, ix: number, iy: number): Tile {
    const size = 2 / (1 << level), u0 = -1 + ix * size, v0 = -1 + iy * size, d = [0, 0, 0]; cubeDir(f, u0 + size / 2, v0 + size / 2, d); const dir = new Vector3(d[0], d[1], d[2]), A = FACE_U[f], tan = new Vector3(A[0], A[1], A[2]); tan.addScaledVector(dir, -tan.dot(dir)).normalize(); const m = (size * Math.PI * this.R) / 4;
    const t: Tile = { key: `${f}/${level}/${ix}/${iy}`, f, level, ix, iy, m, state: 0, layer: -1, c: dir.clone().multiplyScalar(this.R + (parent?.hc ?? 0)), br: m * 0.72, hc: parent?.hc ?? 0, hmin: parent?.hmin ?? 0, hmax: parent?.hmax ?? 0, dir, tan, bit: new Vector3().crossVectors(dir, tan), u0, v0, size, used: 0, pr: 0, parent, kids: null, box: [], err: [], nb: null };
    this.byKey.set(t.key, t); return t;
  }
  private onMsg(w: number, m: any) {
    if (this.disposed) return; if (m.t === 'tile') { this.busy[w]--; const t = this.byKey.get(m.key); if (!t || t.state !== 1) return; m.tile = t; this.uploads.push(m); }
    else if (m.t === 'rocks') { this.busy[w]--; const cb = this.rockCb.get(m.key); this.rockCb.delete(m.key); cb?.(m.data); }
    else if (m.t === 'shade') { const p = this.patches[m.k]; p.busy = false; if (!p.next) return; p.c.copy(p.next.c); p.e.copy(p.next.e); p.n.copy(p.next.n); p.sun.copy(p.next.sun); p.next = null; p.data = m.data; this.texLayer(this.shTex, m.k, SH_N, 'RG', 'FLOAT', m.data); }
  }
  private texLayer(tex: DataArrayTexture, layer: number, n: number, fmt: 'RG' | 'RGBA', type: 'FLOAT' | 'HALF_FLOAT', data: ArrayBufferView) {
    const r = this.renderer, gl: WebGL2RenderingContext = r.getContext(), p = r.properties.get(tex); r.state.bindTexture(gl.TEXTURE_2D_ARRAY, p.__webglTexture); gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false); gl.pixelStorei(gl.UNPACK_ALIGNMENT, 4); gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, layer, n, n, 1, gl[fmt], gl[type], data); r.state.unbindTexture();
  }
  private upload(m: any): boolean {
    const t: Tile = m.tile; let layer = this.free.pop();
    if (layer === undefined) { // ältestes Blatt verdrängen
      let o: Tile | null = null, oi = -1; for (let i = 0; i < this.loaded.length; i++) { const q = this.loaded[i]; if (q.used < this.frame - 30 && q.level > 2 && !(q.kids && q.kids.some((k) => k.state === 2)) && (!o || q.used < o.used)) { o = q; oi = i; } } if (!o) return false; layer = o.layer; o.state = 0; o.layer = -1; this.loaded[oi] = this.loaded[this.loaded.length - 1]; this.loaded.pop(); }
    this.texLayer(this.posTex, layer, PN, 'RGBA', 'FLOAT', m.pos); this.texLayer(this.nrmTex, layer, NN, 'RGBA', 'HALF_FLOAT', m.nrm);
    t.layer = layer; t.state = 2; t.c.set(m.cx, m.cy, m.cz); t.br = m.br; t.hc = m.hc; t.hmin = m.hmin; t.hmax = m.hmax; t.box = m.box; t.err = m.err; t.used = this.frame; this.loaded.push(t); return true;
  }
  /** Abstand der Kamera zum Quader der Kachel */
  private near(t: Tile, C: Vector3) { const x = C.x - t.c.x, y = C.y - t.c.y, z = C.z - t.c.z, h = t.m * 0.5, a = Math.max(0, Math.abs(x * t.tan.x + y * t.tan.y + z * t.tan.z) - h), b = Math.max(0, Math.abs(x * t.bit.x + y * t.bit.y + z * t.bit.z) - h), w = x * t.dir.x + y * t.dir.y + z * t.dir.z, hi = t.hmax - t.hc, lo = t.hmin - t.hc - (t.m * t.m * 0.25) / this.R, c = w > hi ? w - hi : w < lo ? lo - w : 0; return Math.sqrt(a * a + b * b + c * c); }
  private loading = true;
  /** Soll die Kachel im Abstand dn geteilt werden? */ private wants(t: Tile, dn: number, lod: number, up: Vector3, hz: number) { return dn < t.m * lod && t.level < MAX_LEVEL && t.m / (Q * 2) > 0.3 && (t.level < 2 || Math.acos(Math.min(1, Math.max(-1, t.dir.dot(up)))) < hz + t.br / this.R + 0.12); }
  private tileAt(f: number, u: number, v: number, level: number): Tile { let t = this.roots[f]; while (t.level < level) { const n = 2 << t.level, x = Math.min(n - 1, Math.max(0, Math.floor(((u + 1) / 2) * n))), y = Math.min(n - 1, Math.max(0, Math.floor(((v + 1) / 2) * n))); t = this.kidsOf(t)[(x & 1) + 2 * (y & 1)]; } return t; }
  /** Erst feiner zeigen, wenn ringsum alles, was ebenfalls verfeinert werden soll, auf derselben Stufe steht. Sonst stoßen beim Laden Kacheln aneinander, die mehrere Stufen auseinanderliegen: Kuppen, Krater und Landeflächen fehlen in der groben, es entstehen Stufen und Gruben von vielen Metern mit nackten Schürzen. */
  private balanced(t: Tile, C: Vector3, lod: number, up: Vector3, hz: number): boolean {
    if (t.level < 2) return true; if (!t.nb) { t.nb = []; for (let j = -1; j < 2; j++) for (let i = -1; i < 2; i++) { if (!i && !j) continue; cubeDir(t.f, t.u0 + t.size * (0.5 + i), t.v0 + t.size * (0.5 + j), _c); const q = dirToCube(_c[0], _c[1], _c[2]); t.nb.push(this.tileAt(q.f, q.u, q.v, t.level)); } }
    for (const n of t.nb) if (n.state !== 2 && this.wants(n.parent!, this.near(n.parent!, C), lod, up, hz)) return false; return true;
  }
  private kidsOf(t: Tile): Tile[] { return (t.kids ??= [0, 1, 2, 3].map((k) => this.byKey.get(`${t.f}/${t.level + 1}/${t.ix * 2 + (k & 1)}/${t.iy * 2 + (k >> 1)}`) ?? this.mk(t, t.f, t.level + 1, t.ix * 2 + (k & 1), t.iy * 2 + (k >> 1)))); }
  /** Kachelkette unter einem Punkt (wahr) auf einen Schlag anfordern statt Stufe für Stufe: der Boden unter Schiff und Figur steht so zuerst */
  private chain(p: Vector3, lod: number) {
    const l = p.length(), q = dirToCube(p.x / l, p.y / l, p.z / l); let t = this.roots[q.f]; const h = Math.max(0, l - this.R - (this.field.height(p.x / l, p.y / l, p.z / l, 50)));
    while (t.level < MAX_LEVEL && (t.level < 2 || (h < t.m * lod && t.m / (Q * 2) > 0.3))) { let next = t; const n = 2 << t.level, x = Math.min(n - 1, Math.floor(((q.u + 1) / 2) * n)), y = Math.min(n - 1, Math.floor(((q.v + 1) / 2) * n)); for (const k of this.kidsOf(t)) { k.used = this.frame; if (k.state === 0) { k.pr = -1 + k.level * 0.02; this.queue.push(k); } if (k.ix === x && k.iy === y) next = k; } if (next === t) break; t = next; }
  }
  /** weitere Orte, deren Boden bevorzugt geladen wird (Schiff, voraussichtlicher Landepunkt; wahre Positionen) */ readonly focus: Vector3[] = [];
  /** wahre Kameraposition (Ref-Achsen); shadows: Kaskaden, von denen die fälligen eigene Schattennetze bekommen */
  update(world: World, cam: PerspectiveCamera, renderer: any, shadows: Cascade[] = [], budget = this.nearReady ? 6 : 16) {
    this.renderer = renderer; this.frame++; const pr = renderer.properties;
    if (!pr.get(this.posTex).__webglTexture) for (const t of [this.posTex, this.nrmTex, this.shTex]) renderer.initTexture(t);
    if (this.uploads.length > 1) this.uploads.sort(byTile); for (let i = 0; i < budget && this.uploads.length; i++) { const u = this.uploads.shift(); if (!this.upload(u)) { u.tile.state = 0; this.fit = Math.max(0.6, this.fit * 0.985); } } if (this.free.length > 250 && this.fit < 1) this.fit = Math.min(1, this.fit + 0.002);
    const C = world.camera, R = this.R, cd = C.length(), up = _u.copy(C).divideScalar(cd), px = (this.mat.uniforms.uPix.value = (2 * Math.tan((cam.fov * Math.PI) / 360)) / this.viewH), hF = cd - R, fern = smooth(250, 5000, hF) * (1 - smooth(0.6 * R, 1.4 * R, hF)), ae = this.look.aerial, un = this.mat.uniforms;
    if (ae && fern > 0) { un.uFern.value.set(fern * ae.n, 1 + fern * (ae.grain - 1), fern * (ae.map - 1), fern * ae.cav); un.uFern2.value.set(fern * ae.dark, fern, ae.sat - 1); un.uFernC.value.set(...ae.hue); } else { un.uFern.value.set(0, 1, 0, 0); un.uFern2.value.set(0, 0, 0); }
    _pm.multiplyMatrices(cam.projectionMatrix, cam.matrixWorldInverse); _fr.setFromProjectionMatrix(_pm, 2000, (cam as any).reversedDepth);
    this.queue.length = this.vis.length = this.cast.length = this.rough.length = 0; const lod = this.lod * this.fit * (1 + 0.8 * fern), /* aus der Höhe liegen nur 30–50 Kacheln im Bild und jeder Normalentexel bedeckte 4–8 Bildpunkte: dort ist Platz für mehr */ horizon = Math.acos(Math.min(1, (R - 12000 * Math.min(1, R / 1e6)) / Math.max(cd, R)));
    const emit = (t: Tile, dn: number) => {
      t.pr = dn; if (t.level > 1) { const ang = Math.acos(Math.min(1, Math.max(-1, t.dir.dot(up)))); if (ang > horizon + t.br / R + Math.acos(Math.min(1, R / (R + Math.max(0, t.hmax)))) + 0.01) return; }
      if (dn < 2800) this.cast.push(t); if (this.inView(t, C)) this.vis.push(t);
    };
    let hole = false; const visit = (t: Tile): void => {
      t.used = this.frame; const dn = t.level < 2 ? 0 : this.near(t, C); let short = false;
      if (this.wants(t, dn, lod, up, horizon)) {
        const kids = this.kidsOf(t); let ok = true; for (const k of kids) { k.used = this.frame; if (k.state !== 2) { ok = false; if (k.state === 0) this.queue.push(k); } } if (ok && this.loading && !this.balanced(t, C, lod, up, horizon)) ok = false; if (ok || t.state !== 2) { for (const k of kids) if (k.state === 2) visit(k); if (ok) return; } short = true;
      }
      if (t.state === 2) { emit(t, dn); if (short && (dn < 1500 || t.m * lod > dn * 3)) this.rough.push(t); } else { hole = true; if (t.state === 0) this.queue.push(t); }
    };
    for (const r of this.roots) visit(r); let near = !hole; for (const t of this.rough) if (t.pr < 60 || t.m * lod > t.pr * 3) near = false; this.nearReady = near; this.loading = !near || this.rough.length > 0;
    // je Kachel das gröbste Netz, dessen Abweichung unter einem Bildpunkt bleibt; Normalen und Farbe bleiben davon unberührt
    this.vis.sort(byPr); const n = Math.min(MAXV, this.vis.length), tol = this.tol * px; this.cnt.fill(0);
    for (let i = 0; i < n; i++) { const t = this.vis[i], e = t.err, m = tol * Math.max(1, t.pr), k = e[2] < m ? 3 : e[1] < m ? 2 : e[0] < m ? 1 : 0, at = this.geos[k].attributes as any, q = this.cnt[k]++ * 4, O = at.aOff.array, D = at.aDet.array, X = at.aTan.array, P = at.aPar.array, E = at.aDet2.array, p = t.parent && t.parent.state === 2 ? t.parent : null, uu = ((t.u0 * Math.PI) / 4) * R, vv = ((t.v0 * Math.PI) / 4) * R;
      O[q] = t.c.x - C.x; O[q + 1] = t.c.y - C.y; O[q + 2] = t.c.z - C.z; O[q + 3] = t.layer; E[q + 2] = STEP[k]; E[q + 3] = Math.min(k ? 1e12 : p ? t.m * lod : 1e12, k < 3 ? e[k] / (tol * 1.92) : 1e12); D[q] = mod(uu, M1); D[q + 1] = mod(vv, M1); D[q + 2] = t.m; D[q + 3] = t.level; E[q] = mod(uu, M2); E[q + 1] = mod(vv, M2); X[q] = t.tan.x; X[q + 1] = t.tan.y; X[q + 2] = t.tan.z; X[q + 3] = p ? t.m * lod : 1e12; P[q] = t.ix & 1; P[q + 1] = t.iy & 1; P[q + 2] = p ? p.layer : t.layer; P[q + 3] = t.f; }
    this.drawn = n; for (let k = 0; k < this.geos.length; k++) { const c = this.cnt[k], g = this.geos[k]; g.instanceCount = c; if (k) this.parts[k].visible = c > 0; if (c) for (const a of MAIN) flush(g.attributes[a] as InstancedBufferAttribute, c); }
    for (const c of this.casters) { if (shadows[c.k]?.due) c.n = 0; c.mesh.visible = false; } for (let k = 0; k < shadows.length; k++) if (shadows[k].due) this.shadowTiles(shadows[k], k, C, lod);
    // Aufträge nach Dringlichkeit: im Verhältnis zur eigenen Größe Nächstes zuerst, Sichtbares vor Unsichtbarem
    for (const t of this.queue) { _s.center.copy(t.c).sub(C); _s.radius = t.br * 1.3; t.pr = this.near(t, C) / t.m + t.level * 0.03 + (_fr.intersectsSphere(_s) ? 0 : 1.6); } if (cd - R < 60000) { this.chain(C, lod); for (const p of this.focus) this.chain(p, lod); }
    if (this.queue.length) { this.queue.sort(byPr); for (const t of this.queue) { if (t.state !== 0) continue; const w = this.idle(); if (w < 0) break; t.state = 1; this.busy[w]++; this.workers[w].postMessage({ t: 'tile', key: t.key, f: t.f, level: t.level, ix: t.ix, iy: t.iy }); } }
    this.shade(world, C, cd);
    this.pending = this.queue.length + this.uploads.length; for (const b of this.busy) this.pending += b;
  }
  private cnt = new Int32Array(STEP.length);
  /** Quader der Kachel gegen die vier Seiten des Blickfelds */
  private inView(t: Tile, C: Vector3): boolean {
    const q = t.box, T = t.tan, B = t.bit, D = t.dir, a = (q[0] + q[1]) / 2, b = (q[2] + q[3]) / 2, c = (q[4] + q[5]) / 2, x = t.c.x - C.x + T.x * a + B.x * b + D.x * c, y = t.c.y - C.y + T.y * a + B.y * b + D.y * c, z = t.c.z - C.z + T.z * a + B.z * b + D.z * c, hx = (q[1] - q[0]) / 2, hy = (q[3] - q[2]) / 2, hz = (q[5] - q[4]) / 2;
    for (let i = 0; i < 4; i++) { const N = _fr.planes[i].normal; if (N.x * x + N.y * y + N.z * z + _fr.planes[i].constant < -(Math.abs(N.dot(T)) * hx + Math.abs(N.dot(B)) * hy + Math.abs(N.dot(D)) * hz) - 0.5) return false; } return true;
  }
  /** Schattenwerfer einer Kaskade: nur Kacheln im Lichtquader, Maschenweite nach Texelgröße */
  private shadowTiles(s: Cascade, k: number, C: Vector3, lod: number) {
    const { x: X, y: Y, z: Z, f, e, depth } = s, tol = s.texel * [0.5, 1, 0.8][k] * this.castTol;
    for (const t of this.cast) { const q = t.box, T = t.tan, B = t.bit, D = t.dir, a = (q[0] + q[1]) / 2, b = (q[2] + q[3]) / 2, c = (q[4] + q[5]) / 2, ox = t.c.x - C.x, oy = t.c.y - C.y, oz = t.c.z - C.z, x = ox + T.x * a + B.x * b + D.x * c - f.x, y = oy + T.y * a + B.y * b + D.y * c - f.y, z = oz + T.z * a + B.z * b + D.z * c - f.z, hx = (q[1] - q[0]) / 2, hy = (q[3] - q[2]) / 2, hz = (q[5] - q[4]) / 2;
      if (Math.abs(x * X.x + y * X.y + z * X.z) > e + Math.abs(X.dot(T)) * hx + Math.abs(X.dot(B)) * hy + Math.abs(X.dot(D)) * hz || Math.abs(x * Y.x + y * Y.y + z * Y.z) > e + Math.abs(Y.dot(T)) * hx + Math.abs(Y.dot(B)) * hy + Math.abs(Y.dot(D)) * hz) continue; const w = x * Z.x + y * Z.y + z * Z.z, r = Math.abs(Z.dot(T)) * hx + Math.abs(Z.dot(B)) * hy + Math.abs(Z.dot(D)) * hz; if (w - r > depth || w + r < -1.2 * depth) continue;
      let st = t.err[2] < tol ? 3 : t.err[1] < tol ? 2 : t.err[0] < tol ? 1 : 0, i = this.cst[k * 4 + st]; while (i < 0) i = this.cst[k * 4 + (k === 2 ? ++st : --st)]; const n = this.casters[i]; if (n.n >= MAXV) continue; const o = n.n++ * 4, O = (n.geo.attributes.aOff as InstancedBufferAttribute).array, N = (n.geo.attributes.aTan as InstancedBufferAttribute).array;
      O[o] = ox; O[o + 1] = oy; O[o + 2] = oz; O[o + 3] = t.layer; N[o + 3] = t.parent && t.parent.state === 2 ? t.m * lod : 1e12; }
    for (const c of this.casters) if (c.k === k && c.n) { c.mesh.visible = true; c.geo.instanceCount = c.n; flush(c.geo.attributes.aOff as InstancedBufferAttribute, c.n); flush(c.geo.attributes.aTan as InstancedBufferAttribute, c.n); }
  }
  /** Steht der Boden um p (wahr) im Umkreis r in seiner endgültigen Stufe? */
  settled(p: Vector3, r: number): boolean { for (const t of this.rough) { const q = r + t.br; if (t.c.distanceToSquared(p) < q * q) return false; } return this.nearReady; }
  private idle() { let w = 0; for (let i = 1; i < this.busy.length; i++) if (this.busy[i] < this.busy[w]) w = i; return this.busy[w] >= 3 ? -1 : w; }
  /** Geröllzelle im Worker berechnen lassen; false = gerade keine Kapazität */
  requestRocks(j: RockJob, cb: (d: Float64Array) => void): boolean { if (this.queue.length > 24) return false; const w = this.idle(); if (w < 0) return false; this.busy[w]++; this.rockCb.set(j.key, cb); this.workers[w].postMessage({ t: 'rocks', ...j }); return true; }
  private shade(world: World, C: Vector3, cd: number) {
    const u = this.farU, sun = world.sunDir; u.uSunAng.value = 0.00465 * (1.496e11 / world.sunDist); let wait = false;
    for (let k = SH_K - 1; k >= 0; k--) { const p = this.patches[k]; _v.copy(C).multiplyScalar(this.R / cd);
      if (!p.busy && !wait) { const far = p.data ? _v.distanceTo(p.c) / p.half : 9, turn = p.data ? 1 - p.sun.dot(sun) : 9; if ((far > 0.32 || turn > 6e-6) && (k === 2 || cd - this.R < p.half * 3)) { const c = _v.clone(), up = c.clone().normalize(), e = new Vector3(up.z, 0, -up.x); if (e.lengthSq() < 1e-6) e.set(1, 0, 0); e.normalize(); const n = new Vector3().crossVectors(up, e).normalize(); p.busy = true; p.next = { c, e, n, sun: sun.clone() }; this.workers[0].postMessage({ t: 'shade', k, id: this.frame, n: SH_N, half: p.half, u: up.toArray(), e: e.toArray(), nn: n.toArray(), sun: sun.toArray() }); } }
      wait ||= p.busy; if (p.data && 1 - p.sun.dot(sun) > 1e-3) p.data = null; /* Zeitsprung: Schatten vom alten Sonnenstand (z. B. Nacht) verwerfen */ const o = u.uShO.value[k] as Vector4; if (!p.data) { o.w = 0; continue; } o.set(p.c.x - C.x, p.c.y - C.y, p.c.z - C.z, this.R / p.half); u.uShE.value[k].copy(p.e); u.uShN.value[k].copy(p.n); u.uShU.value[k].copy(p.c).divideScalar(this.R); }
  }
  /** Sonnenanteil 0…1 am wahren Punkt p nach Fernschatten (Berge, Kraterwände > ~50 m) */
  sunLit(p: Vector3): number {
    const l = p.length(); for (const q of this.patches) { if (!q.data) continue; const x = ((p.dot(q.e) / l) * this.R / q.half) * 0.5 + 0.5, y = ((p.dot(q.n) / l) * this.R / q.half) * 0.5 + 0.5; if (x < 0.02 || y < 0.02 || x > 0.98 || y > 0.98 || p.dot(q.c) < 0) continue;
      const a = x * SH_N - 0.5, b = y * SH_N - 0.5, i = Math.floor(a), j = Math.floor(b), fx = a - i, fy = b - j, o = (j * SH_N + i) * 2, w = SH_N * 2, d = q.data, S = (k: number) => (d[o + k] * (1 - fx) + d[o + 2 + k] * fx) * (1 - fy) + (d[o + w + k] * (1 - fx) + d[o + w + 2 + k] * fx) * fy; const z = p.dot(q.c) / this.R - this.R, tol = 0.3 + (q.half * 0.1) / SH_N, t = S(1) * this.farU.uSunAng.value + 0.5 * tol, v = Math.min(1, Math.max(0, (z - S(0) + tol) / (2 * t) + 0.5)); return v * v * (3 - 2 * v); } return 1;
  }
  /** Geländehöhe (m über Bezugsradius) unter einer wahren Position */
  heightAt(p: Vector3, spacing = 0.3): number { const l = p.length(); return this.field.height(p.x / l, p.y / l, p.z / l, spacing); }
  /** Höhe über Grund */
  altitude(p: Vector3): number { const l = p.length(); return l - this.R - this.field.height(p.x / l, p.y / l, p.z / l, 0.3); }
  normalAt(p: Vector3, eps = 0.5, out = new Vector3()): Vector3 {
    const l = p.length(), up = _n0.copy(p).divideScalar(l), e = _n1.set(up.z, 0, -up.x); if (e.lengthSq() < 1e-9) e.set(1, 0, 0); e.normalize(); const n = _n2.crossVectors(up, e), k = eps / this.R;
    const H = (a: number, b: number) => { const x = up.x + e.x * a + n.x * b, y = up.y + e.y * a + n.y * b, z = up.z + e.z * a + n.z * b, q = 1 / Math.hypot(x, y, z); return this.field.height(x * q, y * q, z * q, 0.3); };
    const dx = (H(k, 0) - H(-k, 0)) / (2 * eps), dy = (H(0, k) - H(0, -k)) / (2 * eps); return out.copy(up).addScaledVector(e, -dx).addScaledVector(n, -dy).normalize();
  }
  dispose() { this.disposed = true; for (const w of this.workers) w.terminate(); this.posTex.dispose(); this.nrmTex.dispose(); this.shTex.dispose(); for (const g of this.geos) g.dispose(); for (const c of this.casters) c.geo.dispose(); this.mat.dispose(); this.dm.dispose(); }
}
const smooth = (a: number, b: number, x: number) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
function flat(r: number, g: number, b: number, a: number) { const t = new DataArrayTexture(new Uint8Array([r, g, b, a, r, g, b, a, r, g, b, a]), 1, 1, 3); t.needsUpdate = true; return t; }
function flat2() { const t = new DataTexture(new Uint8Array([128, 128, 128, 255]), 1, 1); t.wrapS = t.wrapT = RepeatWrapping; t.needsUpdate = true; return t; }
const MAIN = ['aOff', 'aDet', 'aTan', 'aPar', 'aDet2'], flush = (a: InstancedBufferAttribute, n: number) => { a.clearUpdateRanges(); a.addUpdateRange(0, n * 4); a.needsUpdate = true; };
const byTile = (a: any, b: any) => a.tile.pr - b.tile.pr, byPr = (a: Tile, b: Tile) => a.pr - b.pr, mod = (a: number, m: number) => ((a % m) + m) % m;
const _u = new Vector3(), _v = new Vector3(), _s = new Sphere(), _fr = new Frustum(), _pm = new Matrix4(), _n0 = new Vector3(), _n1 = new Vector3(), _n2 = new Vector3(), _c = [0, 0, 0]; void DataUtils;
