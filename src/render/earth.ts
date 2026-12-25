import { AdditiveBlending, Color, Group, Texture, Vector3 } from 'three';
import type { Game } from '../core/game'; import { BODY } from '../world/bodies'; import type { World } from '../world/world'; import type { BodyView } from './bodies';
import { blankTex, freeCpu, Globe, GLOBE_FRAG, loadTiles, northUp } from './globe'; import { NOISE_GLSL, U } from './shared'; import { Aurora } from './aurora';
/** Erde: Tageskarte, Meeresglanz (Cox-Munk/GGX), Wolkenschicht in 6 km Höhe mit Parallaxe, Eigen- und Bodenschatten, Stadtlichter, Mondlicht. Ein Zeichenaufruf. */
const FRAG = /* glsl */ `precision highp float; ${GLOBE_FRAG}
uniform sampler2D uDay,uNight,uWater,uCloud,uTile; uniform vec3 uMoonB,uMoonE; uniform float uDrift; 
const float HC=6500.;
vec2 mdx,mdy; // Ableitungen der Weltkarte
vec4 tile(vec2 uv, vec2 n, vec2 o){ return textureGrad(uTile,uv*n+o,mdx*n,mdy*n); }
/* gedrehte Lage gegen sichtbare Wiederholung */ vec4 tileR(vec2 uv, vec2 n){ const mat2 R=mat2(.7986,.6018,-.6018,.7986); return textureGrad(uTile,R*(uv*n),R*(mdx*n),R*(mdy*n)); }
float h2(vec2 p){ vec3 q=fract(vec3(p.xyx)*.1031); q+=dot(q,q.yzx+33.33); return fract((q.x+q.y)*q.z); }
/* Quellwolken: Kuppen je Zelle, Größe wächst mit der Bedeckung; benachbarte verschmelzen zu Blumenkohl. px = Bildpunkt in Zellen */
float puff(vec2 p, float cov, float px){ if(cov<.02) return 0.; if(px>.42) return cov*.62; vec2 i=floor(p), f=p-i; float m=0.; for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){ vec2 c=i+vec2(x,y); float h=h2(c+3.1), r=(.22+.62*h)*smoothstep(h*.42,h*.42+.34,cov); if(r<.03) continue; vec2 q=vec2(x,y)+.5+(vec2(h2(c+11.7),h2(c+29.3))-.5)*.9-f; float d=1.-dot(q,q)/(r*r); if(d>0.) m=max(m,smoothstep(.8*px,2.2*px,r)*smoothstep(0.,.95,d)*(.24+.95*r)); /* Kuppen unter zwei Bildpunkten blenden aus, statt zu blitzen */ } return mix(m,cov*.62,smoothstep(.16,.42,px)); }
float mpx; vec2 kP; // m je Bildpunkt; Meter je Karteneinheit (Ost, Nord), Breitenbänder gegen Zellenverzerrung
/* Wolkendicke 0..1 der tiefen Wolken: Satellitenkarte für die großen Systeme, darin je nach Gegend Haufenwolkenfelder, geschlossene Decken oder klare Luft.
   cir = Schleier hoher Federwolken 0..1 (eigene, halbdurchsichtige Schicht) */
float cloud(vec2 uv, float fine, out float cir){
 vec4 w4=tile(uv,vec2(31.,17.),vec2(0.)); vec2 w=w4.bg-.5; vec2 q=uv+w*vec2(.00045,.0005); float m=textureGrad(uCloud,q,mdx,mdy).r;
 vec2 n1=vec2(64.,37.), n2=vec2(290.,163.); vec4 a=textureGrad(uTile,uv*n1+vec2(.3,.1),max(abs(mdx*n1),.006),max(abs(mdy*n1),.006)); // auf ~6 Texel geweichzeichnet: die dunklen Adern der Kachel sähen aus wie Würmer
 float edge=m*(1.-m)*4., broken=smoothstep(.02,.13,m), e=(a.r-.5)*.62; cir=a.g;
 float v=m*1.12+e*(.46*edge+.16)*broken; v=mix(v,m*(.55+.9*cir),smoothstep(.45,.12,m)*.45);
 if(fine>0.){ vec4 b=textureGrad(uTile,(uv+w*.00006)*n2+vec2(.7,.2),max(abs(mdx*n2),.008),max(abs(mdy*n2),.008)), h=tile(uv,vec2(13.,8.),vec2(.37,.61));
  float conv=smoothstep(.34,.70,h.r*.7+w4.r*.3); // Gegend: 1 = Quellbewölkung, 0 = Schichtwolken oder klar
  float big=a.r*.6+w4.r*.4, mid=b.r*.6+a.r*.4; float cov=clamp(m*1.05+(big-.52)*(.55*edge+.12)*broken+conv*(1.-smoothstep(.05,.35,m))*max(0.,big-.52)*1.5,0.,1.);
  // Haufenwolken: Zellen in drei Größen, zu Haufen und Straßen geordnet; die kleinen sind dünn
  float cl=smoothstep(.30,.74,mid); vec2 P=uv*kP+w*1400.+(b.bg-.5)*vec2(5200.,3800.); float c1=cov*(.20+1.25*cl), p1=puff(P/4300.,c1,mpx/4300.), p2=puff(P/1500.+p1*.3+7.3,clamp(c1*(.55+.8*p1),0.,1.),mpx/1500.); float cu=p1*(.30+.50*cl)+p2*.30*(.30+p1);
  // aus der Umlaufbahn sind die kleinen Kuppen nur noch Bildpunkte: große Türme übernehmen die Form
  float w0=smoothstep(250.,800.,mpx); if(w0>0.){ float p0=puff(P/11500.+3.7,c1,mpx/11500.); cu=mix(cu,p0*(.36+.55*cl)+p1*.24*(.25+p0),w0); } cu*=smoothstep(0.,.10,cov);
  // Decke: glatter, mit Rissen und Wellen
  float deck=.30+.52*cov+(b.r-.5)*.20+(a.g-.5)*.12*(1.-conv)+cu*.20; float solid=smoothstep(mix(.40,.62,conv),mix(.66,.92,conv),cov+(b.r-.5)*.24); v=mix(v,mix(cu,deck,solid),fine);
  // Federwolken: lange Fasern mit weichen Rändern, vor allem am Rand der großen Systeme
  vec2 f1=vec2(33.,19.), f2=vec2(118.,66.); mat2 Rf=mat2(.94,.34,-.34,.94); vec2 fw=(uv+w*.0006)*Rf; float fa=textureGrad(uTile,fw*f1+.21,mdx*f1*1.5,mdy*f1*1.5).g, fb=textureGrad(uTile,fw*f2+.63,mdx*f2*1.5,mdy*f2*1.5).g; float cm=smoothstep(.44,.72,h.g*.45+w4.r*.35+h.b*.20)*(.30+.7*(1.-conv*.6))+.55*edge*smoothstep(.35,.7,w4.g); cir=mix(cir,clamp(cm,0.,1.)*smoothstep(.10,.95,fa*.62+fb*.38)*(.45+.55*fb),fine); }
 return clamp((v-.07)/.93,0.,1.); }
/* Lichtpunkte: ein Punkt je Zelle, Anteil besetzter Zellen = Dichte; unterhalb der Bildpunktgröße Mittelwert */
float dots(vec2 p, vec2 asp, float dn, float px){ vec2 i=floor(p); float s=0.; for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){ vec2 c=i+vec2(x,y); float h=h2(c); if(h>dn*.85+.02) continue; vec2 q=(c+.5+(vec2(h2(c+7.1),h2(c+3.7))-.5)*.8-p)*asp; float r=max(.13,px*.8); s+=exp(-dot(q,q)/(r*r))*.0169/(r*r)*(.25+2.4*pow(h2(c+19.3),3.)); } return mix(s*12.,.22,smoothstep(.55,1.3,px)); }
float ggx(float nh, float a2){ float d=nh*nh*(a2-1.)+1.; return a2/(PI*d*d); }
void main(){
 vec3 d=normalize(vD), N=normalize(vec3(d.x,d.y/uFl,d.z)), V=-normalize(vPb), L=uSunB; vec2 uv=eqUv(d); eqD(uv,mdx,mdy); { float cl=sqrt(max(1.-d.y*d.y,.004)); kP=vec2(4.0e7*exp2(floor(log2(cl)*2.+.5)*.5),2.0e7); vec2 K=vec2(4.0e7*cl,2.0e7); mpx=max(length(mdx*K),length(mdy*K)); } vec2 cs=vec2(1./max(.12,sqrt(1.-d.y*d.y))/6.2831853,-1./PI);
 vec3 E=normalize(vec3(d.z,0.,-d.x)+vec3(1e-7,0.,0.)), Nn=cross(N,E); // Ost, Nord
 float mu=max(dot(N,V),.02), m0=dot(N,L); float near=smoothstep(4.5e6,1.2e6,uH);
 // --- Wolken: Sehstrahl schneidet die Schicht über dem Bodenpunkt
 float s=(2.*uRad*HC+HC*HC)/(uRad*mu+sqrt(uRad*uRad*mu*mu+2.*uRad*HC+HC*HC)); vec2 vt=vec2(dot(V,E),dot(V,Nn))*s/uRad; vec2 cuv=uv+vt*cs; vec2 drift=vec2(uDrift,0.); cuv-=drift;
 float cir,c2; float c=cloud(cuv,near,cir); float tau=c*c*mix(34.,15.,near)+c*mix(2.2,1.0,near), cirA=cir*near; 
 // Eigenschatten: Dicke in Sonnenrichtung (Höhe wächst mit der Dicke)
 vec2 lt=vec2(dot(L,E),dot(L,Nn)); float lh=max(length(lt),1e-4), el=max(m0+.06,.035); vec2 ld=lt/lh*cs/uRad; float hz=c*7000.; float sh=0.; 
 for(int i=0;i<2;i++){ float r=i==0?4500.:15000.; float cc=cloud(cuv+ld*r,0.,c2); sh+=max(0.,cc*7000.-hz-r*el/lh*.8)*(i==0?.00032:.00024); }
 float r0=mix(1600.,700.,near), rs=max(r0,1.6*mpx); /* nie unter anderthalb Bildpunkten, sonst wird aus Relief Körnung */ float relief=clamp((c-cloud(cuv+ld*rs,near,c2))*lh*mix(2.5,4.2,near)*sqrt(r0/rs),-.75,.9); float self=exp(-sh)*(1.+relief*(.35+.65*(1.-clamp(m0,0.,1.))));
 // --- Bodenschatten der Wolken
 float sm=max(m0,.05), sL=(2.*uRad*HC+HC*HC)/(uRad*sm+sqrt(uRad*uRad*sm*sm+2.*uRad*HC+HC*HC)); vec2 suv=uv+lt*sL/uRad*cs-drift; float g=cloud(suv,near,c2); float gsh=mix(exp(-g*g*16.-g*1.4),1.,.10);
 // --- Boden
 vec2 wv=(tile(uv,vec2(420.,240.),vec2(.2)).rb-.5)*.55+(tileR(uv,vec2(1373.,811.)).rb-.5)*.3; vec2 px=wv/vec2(8192.,4096.)*2.2*near; vec3 day=textureGrad(uDay,uv+px,mdx,mdy).rgb, soft=textureLod(uDay,uv,3.).rgb; 
 float wat=textureGrad(uWater,uv+px*1.4,mdx,mdy).r; wat=smoothstep(.36,.64,wat); day=max(day+(day-soft)*.55*(1.-wat),day*.35); { float ly=dot(day,vec3(.2126,.7152,.0722)); day=mix(max(ly+(day-ly)*1.1,0.)*.95,day,wat); }
 vec4 l1=tile(uv,vec2(170.,96.),vec2(.4,.8)), l2=tileR(uv,vec2(1420.,805.)); float ln=(l1.b-.5)*.55+(l2.b-.5)*.55; day*=mix(1.+ln*near,1.,wat);
 float nl=max(m0,0.); float twi=smoothstep(-.10,.12,m0); 
 // Meer: Wind 2–12 m/s, Neigungsvarianz nach Cox & Munk
 vec4 wi=tile(uv,vec2(24.,13.),vec2(.15,.55)); float wind=mix(2.,12.,clamp(wi.g*.6+l1.b*.4,0.,1.)); float a2=.004+.0052*wind; vec3 H=normalize(L+V); float nh=max(dot(N,H),0.), vh=max(dot(V,H),0.), F=.02+.98*pow(1.-vh,5.); float F0=.02+.98*pow(1.-mu,5.)*.55;
 float G=1./(1.+.5*sqrt(a2)*(sqrt(1.-mu*mu)/mu+sqrt(max(0.,1.-m0*m0))/max(m0,.03))); float spec=ggx(nh,a2)*F*G/(4.*max(mu,.06))*smoothstep(-.02,.05,m0); 
 vec3 gr=day/PI*nl*gsh; vec3 sea=(day*.72*(1.-F0)/PI*nl+vec3(.020,.045,.085)*F0*nl)*mix(gsh,1.,.35)+spec*gsh*vec3(1.,.93,.82)*(.72+.35*l2.b+.21*tileR(uv,vec2(610.,347.)).b); gr=mix(gr,sea,wat);
 vec3 amb=day/PI*twi*vec3(.018,.03,.055)*(1.+gsh); vec3 col=uE*(gr+amb);
 // --- Nacht: Städte und Mondlicht
 float nf=smoothstep(.03,-.12,m0); if(nf>0.){ vec4 t1=tileR(uv,vec2(1900.,1073.)), t2=tile(uv,vec2(610.,347.),vec2(.3)); vec2 wn=(t2.rb-.5)*vec2(1.,.5)/4096.*2.2, tn=vec2(.5,.25)/4096.; vec3 ci=.5*(textureGrad(uNight,uv+wn+tn,mdx,mdy).rgb+textureGrad(uNight,uv+wn.yx*vec2(1.,-.5)-tn,mdx,mdy).rgb);
  float li=dot(ci,vec3(.4,.4,.2)); ci*=smoothstep(.0,.35,li)*.75+.25*li; float dens=clamp(li*1.4,0.,1.); vec2 K=vec2(4.0e7,2.0e7)*vec2(max(.2,sqrt(1.-d.y*d.y)),1.); float fm=length(vec2(length(mdx*K),length(mdy*K)))*.7; // m je Bildpunkt
  float pA=dots(uv*vec2(4.0e7,2.0e7)/1700.,vec2(K.x/4.0e7,1.),dens,fm/1700.), pB=dots(uv*vec2(4.0e7,2.0e7)/7100.+.37,vec2(K.x/4.0e7,1.),dens*.75,fm/7100.); 
  ci*=(pA+pB*1.1+.04*dens)*mix(.45,1.,dens); ci*=vec3(1.05,.92,.80);
  vec3 halo=textureLod(uNight,uv,3.5).rgb; 
  float ml=max(dot(N,uMoonB),0.); vec3 H2=normalize(uMoonB+V); float ms=ggx(max(dot(N,H2),0.),a2)*(.02+.98*pow(1.-max(dot(V,H2),0.),5.))/(4.*max(mu,.06))*wat; 
  col+=nf*(ci*exp(-tau*.35)*.13+halo*(1.-exp(-tau*.4))*.018*(.6+c))*uE.r*.1+uMoonE*(day/PI*ml+ms); col+=nf*uE*day*2e-6; }
 // --- Wolken darüber
 float T=exp(-tau*(.55+.35/max(mu,.25))), alb=tau/(tau+5.2); float mc=max(m0,0.); vec3 sunc=mix(vec3(1.,.55,.28),vec3(1.),smoothstep(-.02,.24,m0)); float wrap=smoothstep(-.075,.05,m0+c*.018); 
 float back=pow(max(dot(V,L),0.),8.)*.12, fwd=pow(max(-dot(V,L),0.),6.)*.5*(1.-c); 
 vec3 cl=uE*sunc*(alb*(.98+back)+fwd*alb)/PI*(mc*.94+.05*wrap)*self*1.12+uE*vec3(.028,.045,.075)*alb*twi*.8; 
 cl*=(.84+.2*(cir-.5)*(1.-c)*(1.-near)+.16*c)*mix(1.,.80+.28*smoothstep(.45,.95,c),near); float mlc=max(dot(N,uMoonB),0.); cl+=uMoonE*alb*.8/PI*mlc;
 col=col*T+cl; { float ac=1.-exp(-cirA*.62/max(mu,.22)); vec3 cc=uE*sunc/PI*(.62+.5*back+fwd*1.6)*(mc+.045*wrap)+uE*vec3(.02,.034,.058)*twi*.5+uMoonE*.4/PI*mlc; col=mix(col,cc,ac*.85); } gl_FragColor=vec4(col*rim(dot(N,V)),1.); }`;

export class EarthView implements BodyView {
  readonly object = new Group(); ready = false; readonly globe: Globe; private started = false; private glow: Globe; private aurora = new Aurora();
  constructor(private g: Game) {
    const b = BODY.earth, z = blankTex(0, 0, 0); this.globe = new Globe(b, b.R, FRAG, { uDay: { value: z }, uNight: { value: z }, uWater: { value: z }, uCloud: { value: z }, uTile: { value: z }, uMoonB: { value: new Vector3() }, uMoonE: { value: new Color() }, uDrift: { value: 0 }, uTime: U.uTime }); this.object.add(this.globe.mesh);
    // Airglow (Sauerstoff, 558 nm, ~95 km): dünne Schale, Weglänge analytisch
    this.glow = new Globe(b, b.R + 104e3, /* glsl */ `precision highp float; ${GLOBE_FRAG} ${NOISE_GLSL} uniform float uK;
    float seg(float b, float r, float R){ float q=R*R-b*b; return q>0.?sqrt(q):0.; }
    void main(){ vec3 rd=normalize(vPb); vec3 d=normalize(vD); float ca=dot(d,-rd); float imp=uRad*sqrt(max(0.,1.-ca*ca)); float R0=6.371e6; float R1=uRad-18e3; float a=sqrt(max(0.,uRad*uRad-imp*imp)), b=R1>imp?sqrt(R1*R1-imp*imp):0.; float ground=imp<R0?1.:2.; float len=(a-b)*ground; vec3 far=d+rd*(2.*a/uRad); vec3 mid=imp<R0?d:normalize(d+far); float m0=dot(mid,uSunB); float nf=smoothstep(-.02,-.22,m0); vec3 col=vec3(.30,1.,.38)*len*(.85+.3*vn3(mid*9.));  gl_FragColor=vec4(col*nf*uK*uE,1.); }`, { uK: { value: 2.6e-10 }, uTime: U.uTime }, { blending: AdditiveBlending, transparent: true, depthWrite: false }); this.glow.mesh.renderOrder = 5; this.object.add(this.glow.mesh, ...this.aurora.meshes);
  }
  /** Karten laden, sobald die Erde als Scheibe sichtbar wird */
  want(px: number) {
    const a = this.g.assets, u = this.globe.u; if (!this.started && px > 1.5) { this.started = true; Promise.all([a.texture('bodies/earth/day.ktx2'), a.texture('bodies/earth/clouds.ktx2', { srgb: false }), a.texture('bodies/earth/night.webp'), a.texture('bodies/earth/water.webp', { srgb: false }), loadTiles(a)]).then(([d, c, n, w, t]) => { for (const x of [d, c, n, w] as Texture[]) { x.anisotropy = 4; freeCpu(x); } u.uDay.value = d; u.uCloud.value = c; u.uNight.value = northUp(n); u.uWater.value = northUp(w); u.uTile.value = t.clouds; this.ready = true; }).catch((e) => { console.warn('Erde:', e); setTimeout(() => (this.started = false), 5000); }); }
  }
  update(w: World) {
    const G = this.globe, u = G.u; G.mesh.visible = G.place(w); u.uDrift.value = (U.uTime.value * 12 / 4.0e7) % 1;
    const m = _v.copy(w.bodyPos('moon')).sub(w.bodyPos('earth')).normalize(), s = _s.copy(w.bodyPos('sun')).sub(w.bodyPos('earth')).normalize(), ph = 0.5 - 0.5 * m.dot(s); u.uMoonB.value.copy(m).applyQuaternion(G.qi); const e = u.uE.value.r * 5e-4 * ph * ph; u.uMoonE.value.setRGB(e * 0.75, e * 0.86, e);
    this.aurora.update(G); const k = this.glow; k.mesh.visible = k.place(w) && G.h < 6e6;
  }
}
const _v = new Vector3(), _s = new Vector3();
