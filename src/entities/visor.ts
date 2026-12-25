import { Texture, Vector2, Vector3, Vector4, WebGLRenderTarget } from 'three';
import type { Pipeline, ScreenPass } from '../render/pipeline';
import { NOISE_GLSL, U } from '../render/shared';
import { damp } from '../core/math';
import type { Eva } from '../game/eva';

/** Blick aus dem Helm: unscharfer Rand, Mikrokratzer (nur im Gegenlicht sichtbar), Atembeschlag, Spiegelung des Innenrands, Goldvisier. */
const FRAG = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc, uDep; uniform vec2 uRes; uniform vec2 uLag; uniform vec3 uSunV; uniform vec3 uSunColor, uAmbSky, uAmbGround; uniform float uDown; uniform vec4 uP; /*Beschlag, Gold, Sonne sichtbar, tan(fov/2)*/ uniform float uTime; uniform vec2 uPx;
${NOISE_GLSL}
float seg(vec2 p, float ang, float len, float w){ vec2 d=vec2(cos(ang),sin(ang)); float a=clamp(dot(p,d),-len,len); return smoothstep(w,0.,length(p-d*a)); }
/* Kratzer glänzen nur quer zur Richtung der Sonne: daraus entstehen Kreisbögen um sie */
float scratch(vec2 q, vec2 s, float sc, float w){ vec2 g=q*sc, i=floor(g), f=fract(g)-.5; float h=h12(i+3.7), h2=h12(i+91.3); if(h2>.34) return 0.; float a=h*6.2832; vec2 c=(vec2(h12(i+11.),h12(i+23.))-.5)*.4; float l=seg(f-c,a,.12+.2*h2,w); vec2 r=normalize(q-s+1e-4); float al=abs(dot(r,vec2(-sin(a),cos(a)))); return l*pow(al,14.)*(.35+h); }
void main(){
 float asp=uRes.x/uRes.y; vec2 n=(vUv-.5)*2.*vec2(asp,1.), q=n+uLag*vec2(-1.,1.)*1.6; vec2 e=vec2(asp*1.045+.03,1.12); vec2 k=abs((q-vec2(0.,.045+uDown))/e); float d=pow(pow(k.x,3.4)+pow(k.y,3.4),1./3.4)-1.; // <0 = Scheibe
 vec3 c=texture(uSrc,vUv).rgb; vec3 rd=normalize(vec3(n*uP.w,-1.)); float cs=dot(rd,uSunV), ang=acos(clamp(cs,-1.,1.)); vec2 sp=uSunV.xy/max(.05,-uSunV.z)/uP.w; float front=smoothstep(-.15,.35,-uSunV.z)*uP.z;
 { vec2 su=sp/vec2(asp,1.)*.5+.5; if(front>0.&&uSunV.z<0.&&all(lessThan(abs(su-.5),vec2(.5)))){ float oc=0.; for(int i=0;i<5;i++){ float a=float(i)*2.4; oc+=texture(uDep,su+vec2(cos(a)/asp,sin(a))*.0016*float(i)).r<=1e-9?.2:0.; } front*=oc; } }
 // leichte Verzeichnung am Scheibenrand
 float edge=smoothstep(-.22,0.,d); if(edge>0.){ c=mix(c,texture(uSrc,vUv-(vUv-.5)*edge*edge*.018).rgb,.85); }
 // Beschlag unten und seitlich, folgt dem Atem
 float low=smoothstep(.45,1.2,-q.y+abs(q.x)*.12/asp)*smoothstep(-.42,-.02,d+.08*vn2(q*3.)); float fg=clamp(uP.x*low*(.75+.5*vn2(q*3.+7.)),0.,.7); if(fg>.003){ vec3 b=vec3(0.); for(int i=0;i<6;i++){ float a=float(i)*1.047+h12(gl_FragCoord.xy)*6.28; b+=texture(uSrc,vUv+vec2(cos(a),sin(a))*uPx*(5.+16.*h12(gl_FragCoord.yx+float(i)))).rgb; } vec3 lit=(uAmbGround+uAmbSky)*.10+uSunColor*front*(.003+.03*pow(max(cs,0.),6.)); c=mix(c,b/6.*.86+lit*.5,fg); }
 // Staubschleier und Kratzer im Gegenlicht
 float veil=exp(-ang*4.2)*.0042+exp(-ang*1.4)*.00022; float dust=.72+.42*vn2(q*2.3+4.)*vn2(q*31.)+.25*vn2(q*7.); c+=uSunColor*front*veil*dust; float s=scratch(q,sp,5.,.012)+.7*scratch(q+3.1,sp+3.1,11.,.02)+.6*scratch(q*mat2(.8,-.6,.6,.8)+9.,sp*mat2(.8,-.6,.6,.8)+9.,7.3,.012); c+=uSunColor*front*s*(.020*exp(-ang*3.6)+.00022);
 // Goldvisier fährt von oben ein; Kante mit dünner Reflexion
 if(uP.y>0.){ float yE=mix(1.35,-1.5,uP.y)+.10*q.x*q.x/(asp*asp); float g=smoothstep(-.012,.012,q.y-yE); c*=mix(vec3(1.),vec3(.36,.285,.165),g); c+=vec3(1.,.72,.34)*(uAmbGround+uAmbSky)*(.02*exp(-abs(q.y-yE)*90.)+.0035*g*(.4+edge)); }
 // Spiegelung des Innenrands in der Scheibe
 vec3 amb=uAmbGround*(.5-.5*clamp(q.y,-1.,1.))+uAmbSky*(.5+.5*clamp(q.y,-1.,1.)); c+=amb*.010*exp(-abs(d+.085)*70.)*smoothstep(-.9,.9,q.y*.4+abs(q.x)/asp);
 // Rand: Dichtlippe, dann heller Innenring; liegt wenige cm vor dem Auge, also unscharf
 float rim=smoothstep(-.016,.020,d); if(rim>0.){ vec2 nd=normalize(q/e/e); float side=dot(nd,normalize(uSunV.xy+1e-4)); float seal=smoothstep(.052,.034,d); vec3 L=amb*.32+uSunColor*uP.z*(.010+.028*smoothstep(-.1,1.,-side)*smoothstep(-.5,.6,-uSunV.z)); vec3 al=mix(vec3(.30,.295,.28)*(.8+.35*vn2(q*26.)),vec3(.030,.031,.034),seal); float ridge=exp(-pow((d-.062)*70.,2.))*.7-exp(-pow((d-.048)*90.,2.))*.6; vec3 rc=al*L*(1.+ridge)*exp(-max(0.,d-.05)*5.5); rc+=L*.035*exp(-pow((d-.012)*95.,2.)); c=mix(c,rc,rim); }
 o=vec4(max(c,0.),1.); }`;

export class VisorPass implements ScreenPass {
  order = 90; enabled = false; private fog = 0; private gold = 0; private readonly sunV = new Vector3(); private readonly lag = new Vector2(); private readonly P = new Vector4(); private readonly res = new Vector2(); private readonly px = new Vector2();
  constructor(private e: Eva) { }
  update(dt: number) {
    const e = this.e, b = e.breathPhase, ex = Math.max(0, Math.sin((b - 0.45) * Math.PI * 2)); // Ausatmen beschlägt, Lüfter klärt
    this.fog = damp(this.fog, 0.05 + ex * (0.10 + 0.55 * e.exertion) + (e.o2 < 0.12 ? 0.25 : 0), ex > 0.1 ? 1.4 : 0.55, dt); this.gold = damp(this.gold, e.visor ? 1 : 0, 4.5, dt); if (this.gold < 0.004 && !e.visor) this.gold = 0;
  }
  render(p: Pipeline, src: Texture, depth: Texture, dst: WebGLRenderTarget) {
    const g = (this.e as any).g, m = p.mat('visor', FRAG, { uSrc: { value: null }, uDep: { value: null }, uRes: { value: this.res }, uPx: { value: this.px }, uLag: { value: this.lag }, uDown: { value: 0 }, uSunV: { value: this.sunV }, uSunColor: U.uSunColor, uAmbSky: U.uAmbSky, uAmbGround: U.uAmbGround, uP: { value: this.P }, uTime: U.uTime });
    this.sunV.copy(U.uSunDir.value).transformDirection(g.camera.matrixWorldInverse); this.lag.set(this.e.headLag.x, this.e.headLag.y); this.res.set(p.w, p.h); this.px.set(1 / p.w, 1 / p.h); this.P.set(this.fog, this.gold, p.sunVisible, Math.tan((g.camera.fov * Math.PI) / 360)); m.uniforms.uSrc.value = src; m.uniforms.uDep.value = depth; const pt = this.e.pitch; m.uniforms.uDown.value = 0.5 * Math.max(0, (-pt - 0.55) / 0.8) ** 1.3 - 0.16 * Math.max(0, (pt - 0.5) / 0.8); p.draw(m, dst);
  }
}
