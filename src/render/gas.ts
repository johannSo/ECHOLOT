import { Group, Texture, Vector3, Vector4 } from 'three';
import type { Game, GameSystem } from '../core/game'; import { BODIES, BODY } from '../world/bodies'; import type { World } from '../world/world'; import type { BodyView } from './bodies';
import { smoothstep } from '../core/math'; import { blankTex, freeCpu, Globe, GLOBE_FRAG, loadTiles, northUp } from './globe'; import { U } from './shared'; import { EarthView } from './earth'; import { SunView } from './sun'; import { jupiterRings, neptuneRings, Rings, saturnProfile, uranusRings } from './rings';

/** Strukturfeld der Wolkendecke: identisch auf der Kugel (gas.ts) und im Volumen (clouds.ts), damit der Übergang beim Abstieg nahtlos ist.
 *  Kachelkoordinate q = (lon/2π·N, lat/2π·N·a). Drei Maßstäbe: ~18000, ~4000, ~800 km (Jupiter). */
export interface GasLook { /** Kacheln um den Äquator je Maßstab */ n: [number, number, number]; /** Kachelverhältnis Breite:Höhe */ a: [number, number, number]; amp: [number, number, number]; /** Konturscherung: Struktur folgt den Wirbeln der Karte */ shear: number; minK: number; lo: [number, number, number]; hi: [number, number, number]; relief: number; jets: number; sat: number; /** Farbabgleich der Karte */ gain: [number, number, number]; night: number }
export const GAS: Record<string, GasLook> = {
  jupiter: { n: [24, 112, 549], a: [2, 1.5, 1], amp: [0.05, 0.14, 0.26], shear: 2.2, minK: 0.94, lo: [0.62, 0.46, 0.34], hi: [1.10, 1.09, 1.08], relief: 0.9, jets: 17, sat: 1.24, gain: [1, 0.985, 0.97], night: 1e-5 },
  saturn: { n: [18, 84, 457], a: [3.4, 2.4, 1.2], amp: [0.045, 0.06, 0.09], shear: 1.2, minK: 0.90, lo: [0.72, 0.60, 0.44], hi: [1.05, 1.04, 1.03], relief: 0.25, jets: 11, sat: 1.18, gain: [1, 1, 1], night: 1.3e-3 },
  uranus: { n: [10, 40, 199], a: [4, 3, 1.5], amp: [0.012, 0.016, 0.05], shear: 0.4, minK: 0.86, lo: [0.8, 0.9, 0.92], hi: [1.03, 1.02, 1.02], relief: 0.08, jets: 4, sat: 2.3, gain: [1.08, 1.0, 0.99], night: 1e-4 },
  neptune: { n: [10, 44, 193], a: [3.4, 2.6, 1.3], amp: [0.025, 0.035, 0.07], shear: 0.7, minK: 0.97, lo: [0.84, 0.91, 0.96], hi: [1.05, 1.03, 1.02], relief: 0.14, jets: 5, sat: 2.0, gain: [0.99, 0.955, 1.10], night: 1e-4 },
  venus: { n: [7, 34, 170], a: [2.6, 2.4, 1.6], amp: [0.02, 0.03, 0.06], shear: 1.0, minK: 0.92, lo: [0.93, 0.86, 0.68], hi: [1.02, 1.02, 1.03], relief: 0.10, jets: 2, sat: 1.35, gain: [1.04, 1, 0.92], night: 2e-5 },
};
/** Farbkarten: klein für die Ferne (sonst color.webp), groß nur für Jupiter vorhanden */
const LO: Record<string, string> = { jupiter: 'color_2k.webp' }, HI: Record<string, string> = { jupiter: 'color.ktx2' };
/** Höhe der sichtbaren Wolkendecke über dem Bezugsradius */
export const DECK: Record<string, number> = { venus: 66e3 };
/** GLSL: Strukturwert -1..1 (Tracer) in drei Maßstäben. mdx/mdy = Ableitungen der Weltkarte (0..1) */
export const GAS_FIELD = /* glsl */ `
uniform sampler2D uTurb,uCld; uniform vec3 uTN,uTA,uAmp; uniform float uShear,uJets,uT;
vec2 gasShift(vec2 uv, float L){ float lat=(.5-uv.y)*3.14159265; float j=sin(lat*uJets+.6)+.6*sin(lat*uJets*1.73+2.); return vec2(L*uShear*.6+j*.35, L*uShear*.34); }
vec2 gasQ(int i, vec2 uv, vec2 sh){ float n=i==0?uTN.x:i==1?uTN.y:uTN.z, a=i==0?uTA.x:i==1?uTA.y:uTA.z; float jt=sh.x*(i==0?.35:i==1?1.:2.4); float drift=(sh.x)*uT*(i==0?.2:i==1?1.:4.9); return vec2(uv.x*n+jt+drift, uv.y*n*.5*a+sh.y*(i==0?.35:i==1?1.:2.4)); }
`;
const FRAG = /* glsl */ `precision highp float; ${GLOBE_FRAG} uniform sampler2D uMap; ${GAS_FIELD}
uniform float uMinK,uRelief,uNight,uFadeIn,uSat,uAir; uniform vec3 uRayT,uGain; uniform vec3 uLo,uHi; uniform vec4 uMoons[4];
#ifdef RINGS
uniform sampler2D uProf; uniform vec2 uR01;
#endif
#ifdef UVPAT
uniform sampler2D uUvp; uniform float uUvk;
#endif
vec2 mdx,mdy;
float gBl=0.; /* Weichzeichnung der Stromfäden aus der Nähe */
vec4 tq(int i, vec2 q){ float n=i==0?uTN.x:i==1?uTN.y:uTN.z, a=.5*(i==0?uTN.x*uTA.x:i==1?uTN.y*uTA.y:uTN.z*uTA.z); vec2 k=vec2(n,a); vec2 gx=mdx*k, gy=mdy*k; if(i>0&&gBl>0.){ gx=vec2(max(length(gx),gBl),0.); gy=vec2(0.,max(length(gy),gBl)); } return textureGrad(uTurb,q,gx,gy); }
void main(){
 vec3 d=normalize(vD), N=normalize(vec3(d.x,d.y/uFl,d.z)), V=-normalize(vPb), L=uSunB; vec2 uv=eqUv(d); eqD(uv,mdx,mdy); float mu=max(dot(N,V),.03), m0=dot(N,L);
 vec3 E=normalize(vec3(d.z,0.,-d.x)+vec3(1e-7,0.,0.)), Nn=cross(N,E); vec2 lt=vec2(dot(L,E),dot(L,Nn)); vec2 ls=normalize(lt+1e-5);
 // Verwirbelte Kartenabfrage: Bikubik-Unschärfe der 8k-Karte wird entlang der Strömung aufgebrochen
 vec3 soft=textureLod(uMap,uv,5.).rgb; float Lm=dot(soft,vec3(.3,.5,.2)); vec2 sh=gasShift(uv,Lm*2.);
 float pole=smoothstep(.90,.975,abs(d.y)); float fp=max(length(mdx),length(mdy)*.5); vec3 w=uAmp*(1.-pole)*vec3(1.,mix(.5,1.,smoothstep(.03,.004,fp*uTN.y)),mix(.18,1.,smoothstep(.022,.0025,fp*uTN.z))); // Feinstruktur erst, wenn sie größer als einige Bildpunkte ist
 gBl=.014*smoothstep(.012,.002,fp*uTN.z); vec2 q0=gasQ(0,uv,sh); vec4 A=tq(0,q0); q0+=0.; vec2 q1=gasQ(1,uv,sh)+(A.rg-.5)*.22; vec4 B=tq(1,q1); vec2 q2=gasQ(2,uv,sh)+(B.rg-.5)*.35; vec4 C=tq(2,q2);
 vec2 wob=(A.gr-.5)*.9+(B.gr-.5)*.7+(C.gr-.5)*.45; vec3 m=textureGrad(uMap,uv+wob*vec2(1./8192.,1./4096.)*1.5*(1.-pole),mdx,mdy).rgb; 
 vec3 m2=textureLod(uMap,uv,2.5).rgb; { /* stark vergrößert: Farbton aus der geglätteten Karte (Blockpackung kippt sonst zwischen Rosa und Grün), Zeichnung nur aus der Helligkeit */ float mg=smoothstep(2.2/8192.,.35/8192.,fp); vec3 mc=textureLod(uMap,uv+wob*.0012,4.2).rgb; const vec3 lw=vec3(.2126,.7152,.0722); m=mix(m,mc*clamp(dot(m,lw)/max(dot(mc,lw),1e-3),.5,1.8),mg); } float loc=clamp(length(m-m2)*7.+length(m2-soft)*2.2,0.,1.); float turb=smoothstep(.30,.75,textureGrad(uTurb,uv*vec2(5.,2.6)+sh*.05+.37,mdx*5.,mdy*5.).g*.6+loc*.8); float act=.22+.55*loc+.65*turb;
 // aus der Nähe: die Stromfäden sähen aus wie Marmorpapier; zurücknehmen und mit Wolkenballen füllen
 float nk=smoothstep(.012,.002,fp*uTN.z), cb=0., cr=0.; if(nk>0.){ vec2 kq=(q1*2.3+q2)*.9+(B.rg-.5)*.3, gk=vec2(uTN.y*2.3+uTN.z)*.9*vec2(1.,.5); vec2 g1=max(abs(mdx*gk),.007), g2=max(abs(mdy*gk),.007); vec4 K=textureGrad(uCld,kq,g1,g2), K2=textureGrad(uCld,kq+ls*vec2(.02,-.02),g1,g2), Kf=textureGrad(uCld,kq*3.7+.3,g1*2.,g2*2.); cb=((K.r-.5)*.8+(Kf.r-.5)*.45*K.r)*nk; cr=(K.r-K2.r)*nk; w.z*=1.-.72*nk; w.y*=1.-.35*nk; }
 float n=(A.r-.5)*w.x+(B.r-.5)*w.y+(C.r-.5)*w.z+cb*uAmp.y*.9; n*=act*1.7;
 // Relief: Helligkeitsunterschied in Sonnenrichtung (hohe Wolken = hell)
 vec4 B2=tq(1,q1+ls*vec2(.010,-.012)), C2=tq(2,q2+ls*vec2(.012,-.012)); float slope=length(lt); float rel=((B.r-B2.r)*w.y*1.5+(C.r-C2.r)*w.z*1.7+cr*uAmp.y*2.6)*uRelief*act*slope*(1.+1.6*smoothstep(.5,.0,m0));
 vec3 col=m*exp(n*1.25); col*=mix(vec3(1.),n<0.?uLo:uHi,clamp(abs(n)*2.4,0.,1.)*.62); col=clamp(col,0.,1.2)*uGain; float lu=dot(col,vec3(.2126,.7152,.0722)); col=max(lu+(col-lu)*uSat,0.);
 #ifdef UVPAT
 { float p=textureGrad(uUvp,uv,mdx,mdy).r; col*=mix(vec3(1.),mix(vec3(.80,.70,.50),vec3(1.05,1.05,1.06),smoothstep(.15,.85,p)),uUvk); } // schwaches Muster des UV-Absorbers
 #endif
 #ifdef CIRRUS
 { // Neptun: blasse Breitenbänder, dunkler Wirbel, langgezogene Methan-Zirren (nur aus der Ferne, nah übernimmt das Volumen)
  float la=asin(clamp(d.y,-1.,1.)), lo=uv.x*6.2831853; float bn=textureLod(uTurb,vec2(.31,uv.y*2.3),3.).r+.6*textureLod(uTurb,vec2(.77,uv.y*6.1),3.).g-.8; col*=1.+bn*vec3(.34,.20,.09);
  vec2 e=vec2(mod(lo-2.2+3.14159265,6.2831853)-3.14159265,la+.36)*vec2(cos(.36),1.)/vec2(.21,.095); e.y+=(A.r-.5)*.5; float r2=dot(e,e), sp=exp(-r2*r2*.8); col*=mix(vec3(1.),vec3(.76,.85,.92),sp*.75);
  vec2 ka=vec2(1.,30.), kb=vec2(2.,84.), qa=uv*ka+vec2(A.r*.05+sh.x*.4,A.g*.15), qb=uv*kb+vec2(B.r*.05+.4,B.g*.16);
  float f=textureGrad(uTurb,qa,mdx*ka*2.5,mdy*ka*2.5).r*.68+textureGrad(uTurb,qb,mdx*kb*2.,mdy*kb*2.).g*.32; float zone=exp(-pow((la+.60)/.13,2.))+.75*exp(-pow((la-.46)/.11,2.))+.45*exp(-pow((la+1.2)/.07,2.))+.10; float pt=smoothstep(.42,.66,textureLod(uTurb,vec2(uv.x*2.+.2,uv.y*3.),2.).b);
  float ci=smoothstep(.46,.80,f+(zone-.75)*.16)*min(zone,1.)*(.25+.75*pt)+exp(-pow(length((e-vec2(.1,-1.25))*vec2(.9,3.6)),2.))*smoothstep(.36,.62,f)*.9; col=mix(col,vec3(.80,.92,1.),clamp(ci,0.,1.)*.62*uAir); }
 #endif
 float mz=(m0+.045)/1.045; mz=mz>0.?mz*smoothstep(-.06,.10,m0):0.; float I=pow(max(mz,1e-5),uMinK)*pow(mu,uMinK-1.)*clamp(1.+rel*2.6,.35,1.8);
 float s=1.; vec3 P=vec3(d.x,d.y*uFl,d.z)*uRad;
 #ifdef RINGS
 if(P.y*L.y<0.){ float t=-P.y/L.y; float r=length(P.xz+L.xz*t); float u=(r-uR01.x)/(uR01.y-uR01.x); if(u>0.&&u<1.){ float pen=t*.00049/(uR01.y-uR01.x)*4096.; float fw=fwidth(r)/(uR01.y-uR01.x)*4096.; float tau=textureLod(uProf,vec2(u,.5),max(0.,log2(max(pen,fw)))).a; s*=exp(-tau/max(abs(L.y),.004)*.9); } }
 #endif
 for(int i=0;i<4;i++){ vec4 M=uMoons[i]; if(M.w<=0.) continue; vec3 o=M.xyz-P; float t=dot(o,L); if(t<0.) continue; float q=length(o-L*t), pe=t*.00093*.5; float um=smoothstep(M.w-pe,M.w+pe,q); s*=max(um,1.-min(1.,pow(M.w/max(pe,1.),2.))); }
 vec3 c=uE*col/PI*I*s;
 #ifdef RINGS
 // Ringschein auf der Nachtseite
 vec3 cn=mix(vec3(lu),col,.58); c+=uE*cn/PI*uNight*smoothstep(.0,.35,abs(d.y))*(1.-.6*abs(d.y))*smoothstep(.2,-.2,m0);
 #else
 c+=uE*col*uNight;
 #endif
 // dünne Rayleigh-Schicht über den Wolken (fern; nah übernimmt der Atmosphären-Durchgang)
 if(uAir>0.){ float mv=max(mu,.045), ms=max(m0+.05,.02); vec3 To=exp(-uRayT/mv), tt=uRayT*(1./mv+1./ms); vec3 La=uE*(3./(16.*PI))*(1.+pow(dot(V,L),2.))*ms/(ms+mv)*(1.-exp(-tt))*smoothstep(-.08,.12,m0)*1.5*s; c=mix(c,c*To+La,uAir); }
 gl_FragColor=vec4(c*rim(dot(N,V)),1.); }`;

export class GasView implements BodyView {
  readonly object = new Group(); ready = false; readonly globe: Globe; rings?: Rings; readonly look: GasLook; private lo: Texture | null = null; private hi: Texture | null = null; private st = { lo: false, hi: false, ring: false, uv: false }; private moons: string[];
  constructor(private g: Game, readonly id: string) {
    const b = BODY[id], L = (this.look = GAS[id]), z = blankTex(); this.globe = new Globe(b, b.R + (DECK[id] ?? 0), FRAG, { uMap: { value: z }, uTurb: { value: z }, uCld: { value: z }, uTN: { value: new Vector3(...L.n) }, uTA: { value: new Vector3(...L.a) }, uAmp: { value: new Vector3(...L.amp) }, uShear: { value: L.shear }, uJets: { value: L.jets }, uT: { value: 0 }, uTime: U.uTime, uMinK: { value: L.minK }, uRelief: { value: L.relief }, uGain: { value: new Vector3(...L.gain) }, uNight: { value: L.night }, uFadeIn: { value: 1 }, uSat: { value: L.sat }, uAir: { value: 1 }, uRayT: { value: new Vector3() }, uLo: { value: new Vector3(...L.lo) }, uHi: { value: new Vector3(...L.hi) }, uMoons: { value: [0, 1, 2, 3].map(() => new Vector4()) }, uProf: { value: null }, uUvp: { value: z }, uUvk: { value: 0 }, uR01: { value: null } }, id === 'saturn' ? { defines: { RINGS: 1 } } : id === 'venus' ? { defines: { UVPAT: 1 } } : id === 'neptune' ? { defines: { CIRRUS: 1 } } : {}); this.object.add(this.globe.mesh);
    this.moons = BODIES.filter((m) => m.parent === id && m.R > 4e5).slice(0, 4).map((m) => m.id);
  }
  get map(): Texture | null { return this.hi ?? this.lo; }
  want(px: number) {
    const a = this.g.assets, u = this.globe.u, id = this.id; if (px > 1.2 && !this.st.lo) { this.st.lo = true; Promise.all([a.texture(`bodies/${id}/${LO[id] ?? 'color.webp'}`), loadTiles(a)]).then(([t, k]) => { this.lo = northUp(t); if (!this.hi) u.uMap.value = t; u.uTurb.value = k.turb; u.uCld.value = k.clouds; this.ready = true; }).catch(() => setTimeout(() => (this.st.lo = false), 4000)); }
    if (px > 260 && !this.st.hi && this.ready) { this.st.hi = true; if (HI[id]) a.texture(`bodies/${id}/${HI[id]}`).then((t) => { this.hi = freeCpu(northUp(t)); u.uMap.value = t; }).catch(() => setTimeout(() => (this.st.hi = false), 6000)); }
    if (id === 'venus' && px > 20 && !this.st.uv) { this.st.uv = true; a.texture('bodies/venus/clouds_uv.webp', { srgb: false }).then((t) => { u.uUvp.value = northUp(t); u.uUvk.value = 0.42; }).catch(() => 0); }
    if (px < 40 && this.hi && this.hi !== this.lo) { const t = this.hi; this.hi = null; this.st.hi = false; u.uMap.value = this.lo; a.forget(`bodies/${id}/${HI[id]}`); t.dispose(); }
    if (px > 2 && !this.st.ring) { this.st.ring = true; const add = (r: Rings) => { this.rings = r; this.object.add(r.group); if (id === 'saturn') { u.uProf.value = r.profile.tex; u.uR01.value = r.u.uR01.value; } };
      if (id === 'saturn') { u.uR01.value = { x: 1, y: 2 }; saturnProfile(a).then((p) => add(new Rings(BODY.saturn, p))).catch(() => setTimeout(() => (this.st.ring = false), 5000)); } else if (id === 'uranus') add(new Rings(BODY.uranus, uranusRings(), { dust: 0.12 })); else if (id === 'neptune') add(new Rings(BODY.neptune, neptuneRings(), { dust: 0.75, arcs: true })); else if (id === 'jupiter') add(new Rings(BODY.jupiter, jupiterRings(), { dust: 0.9 })); }
  }
  update(w: World) {
    const G = this.globe, u = G.u; G.mesh.visible = G.place(w) && !(G.mesh.userData.hide && this.g.get('clouds')?.id === this.id); const at = BODY[this.id].atmo!, k = smoothstep(480 * at.hR, 200 * at.hR, G.h), en = this.g.atmos; u.uAir.value = this.id === 'venus' ? 0 : 1 - k; u.uRayT.value.set(...at.rayleigh).multiplyScalar(at.hR); if (en && en.body.id === this.id) en.strength = this.id === 'venus' ? 1 : k; u.uNight.value = this.look.night / Math.max(1, this.g.pipeline.sceneGain); u.uT.value = 0.22 * Math.sin(U.uTime.value / 2600); this.rings?.update(G);
    this.moons.forEach((m, i) => { const v = u.uMoons.value[i] as Vector4, p = _v.copy(w.bodyPos(m)).sub(w.bodyPos(this.id)).applyQuaternion(G.qi); v.set(p.x, p.y, p.z, BODY[m].R); });
  }
}
/** Registriert alle eigenen Himmelskörper-Ansichten und lädt deren Karten nach Bildgröße. */
export class GasSystem implements GameSystem {
  name = 'gas'; readonly views: Record<string, GasView> = {}; readonly earth: EarthView; private sun: SunView;
  constructor(private g: Game) { this.sun = new SunView(g); this.earth = new EarthView(g); g.bodies.setOverride('earth', this.earth); for (const id in GAS) { const v = (this.views[id] = new GasView(g, id)); g.bodies.setOverride(id, v); } }
  late() { const w = this.g.world, k = this.g.pipeline.h / Math.tan((this.g.view.fov * Math.PI) / 360); const px = (id: string) => (BODY[id].R / _v.copy(w.bodyPos(id)).sub(w.camera).length()) * k; this.earth.want(px('earth')); this.sun.update(px('sun')); for (const id in this.views) this.views[id].want(px(id)); }
}
const _v = new Vector3();
