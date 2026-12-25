import { Color, DataTexture, FloatType, GLSL3, HalfFloatType, LinearFilter, Matrix4, Mesh, NoBlending, OrthographicCamera, PlaneGeometry, RGBAFormat, Scene, ShaderMaterial, Texture, Vector2, Vector3, Vector4, WebGLRenderTarget, WebGLRenderer } from 'three';
import type { AtmoParams, BodyDef } from '../world/bodies';
import { FS_VERT } from './shared';

/** Physikalische Atmosphäre nach Hillaire 2020 (Transmittance-LUT, Mehrfachstreu-LUT) + Ray-Marching gegen die Szenentiefe.
 *  Eine einzige Vollbild-Stufe deckt Blick aus dem All, Himmel am Boden und Luftperspektive ab. */
export const ATMO_COMMON = /* glsl */ `
uniform float uRg, uRt; uniform vec3 uRay; uniform float uHr; uniform vec3 uMie, uMieAbs; uniform float uHm, uG; uniform vec3 uAbs; uniform vec2 uAbsL; uniform vec3 uGroundAlb;
const float PI=3.14159265359;
void medium(float h, out vec3 sr, out vec3 sm, out vec3 ext){ float dr=exp(-h/uHr), dm=exp(-h/uHm), da=max(0.,1.-abs(h-uAbsL.x)/uAbsL.y); sr=uRay*dr; sm=uMie*dm; ext=sr+sm+uMieAbs*dm+uAbs*da; }
/* numerisch stabil: h = Höhe, statt r^2-R^2 */
float raySph(vec3 ro, vec3 rd, float R){ float b=dot(ro,rd); float r=length(ro); float c=(r-R)*(r+R); float d=b*b-c; if(d<0.) return -1.; d=sqrt(d); float t0=-b-d,t1=-b+d; return t0>0.?t0:(t1>0.?t1:-1.); }
vec2 raySph2(vec3 ro, vec3 rd, float R){ float b=dot(ro,rd); float r=length(ro); float c=(r-R)*(r+R); float d=b*b-c; if(d<0.) return vec2(-1.); d=sqrt(d); return vec2(-b-d,-b+d); }
float phR(float c){ return 3./(16.*PI)*(1.+c*c); }
float phM(float c, float g){ float g2=g*g; return 3./(8.*PI)*((1.-g2)*(1.+c*c))/((2.+g2)*pow(max(1e-4,1.+g2-2.*g*c),1.5)); }
vec2 tUv(float r, float mu){ float H=sqrt(max(0.,uRt*uRt-uRg*uRg)); float rho=sqrt(max(0.,r*r-uRg*uRg)); float disc=r*r*(mu*mu-1.)+uRt*uRt; float d=max(0.,-r*mu+sqrt(max(0.,disc))); float dmin=uRt-r,dmax=rho+H; return vec2((d-dmin)/max(1.,dmax-dmin), rho/H); }
`;
export const ATMO_LUT_FN = /* glsl */ `
uniform sampler2D uTlut, uMlut;
vec3 sunT(float r, float mu){ float s=sqrt(max(0.,1.-(uRg/r)*(uRg/r))); float vis=smoothstep(-0.012,0.012,mu+s); return texture2D(uTlut, tUv(r,mu)).rgb*vis; }
vec3 msLut(float r, float mu){ return texture2D(uMlut, vec2(mu*.5+.5, clamp((r-uRg)/(uRt-uRg),0.,1.))).rgb; }
`;
const T_FRAG = /* glsl */ `precision highp float; varying vec2 vUv; ${ATMO_COMMON}
void main(){ float H=sqrt(uRt*uRt-uRg*uRg), rho=H*vUv.y, r=sqrt(rho*rho+uRg*uRg); float dmin=uRt-r,dmax=rho+H,d=dmin+vUv.x*(dmax-dmin); float mu=d<=0.?1.:(H*H-rho*rho-d*d)/(2.*r*d); mu=clamp(mu,-1.,1.);
 vec3 ro=vec3(0.,r,0.), rd=vec3(sqrt(1.-mu*mu),mu,0.); vec3 od=vec3(0.); const int N=64; float dt=d/float(N); for(int i=0;i<N;i++){ float h=length(ro+rd*(float(i)+.5)*dt)-uRg; vec3 a,b,e; medium(max(0.,h),a,b,e); od+=e*dt; } gl_FragColor=vec4(exp(-od),1.); }`;
const M_FRAG = /* glsl */ `precision highp float; varying vec2 vUv; ${ATMO_COMMON} uniform sampler2D uTlut;
vec3 sunT(float r, float mu){ float s=sqrt(max(0.,1.-(uRg/r)*(uRg/r))); float vis=smoothstep(-0.012,0.012,mu+s); return texture2D(uTlut, tUv(r,mu)).rgb*vis; }
void main(){ float cs=vUv.x*2.-1.; vec3 sd=vec3(sqrt(max(0.,1.-cs*cs)),cs,0.); float r=uRg+max(.0005,min(.9995,vUv.y))*(uRt-uRg); vec3 ro=vec3(0.,r,0.); vec3 L2=vec3(0.),f=vec3(0.); const int SQ=8;
 for(int i=0;i<SQ;i++) for(int j=0;j<SQ;j++){ float th=PI*(float(i)+.5)/float(SQ), ph=acos(1.-2.*(float(j)+.5)/float(SQ)); vec3 rd=vec3(cos(2.*th)*sin(ph),cos(ph),sin(2.*th)*sin(ph));
  float tg=raySph(ro,rd,uRg), tt=raySph(ro,rd,uRt); float tm=tg>0.?tg:tt; vec3 th3=vec3(1.),l=vec3(0.),lf=vec3(0.); const int N=20; float dt=tm/float(N);
  for(int k=0;k<N;k++){ vec3 p=ro+rd*(float(k)+.3)*dt; float pr=length(p); vec3 sr,sm,ex; medium(max(0.,pr-uRg),sr,sm,ex); vec3 st=exp(-ex*dt), sc=sr+sm; vec3 T=sunT(pr,dot(p,sd)/pr); vec3 e=max(ex,vec3(1e-12)); lf+=th3*(sc-sc*st)/e; l+=th3*(sc*T/(4.*PI)-sc*T/(4.*PI)*st)/e; th3*=st; }
  if(tg>0.){ vec3 p=ro+rd*tg; float mu=dot(normalize(p),sd); l+=th3*sunT(uRg,mu)*max(0.,mu)*uGroundAlb/PI; }
  L2+=l; f+=lf; }
 L2/=float(SQ*SQ); f/=float(SQ*SQ); gl_FragColor=vec4(L2/(1.-min(f,vec3(.985))),1.); }`;

function shadowGLSL() { return ''; }
/** Vollbild: rgb = Einstreuung, a = mittlere Transmission; zweites Ziel vermeidet Farbtransmission -> wir kodieren Transmission farbig in MRT */
export const SKY_FRAG = /* glsl */ `precision highp float; precision highp sampler2D;
in vec2 vUv; layout(location=0) out vec4 oL; layout(location=1) out vec4 oT;
#define texture2D texture
${ATMO_COMMON}${ATMO_LUT_FN}${shadowGLSL()}
uniform sampler2D uDepth; uniform mat4 uInvProjRot; uniform vec3 uCam; uniform vec3 uSunDir; uniform vec3 uSunE; uniform float uNear; uniform vec2 uJit; uniform float uFlat; uniform vec3 uPoleY; uniform int uSteps; uniform float uStr;
float ign(vec2 p){ return fract(52.9829189*fract(dot(p,vec2(.06711056,.00583715)))); }
void main(){
 vec4 v=uInvProjRot*vec4(vUv*2.-1.,.5,1.); vec3 rd=normalize(v.xyz/v.w);
 float d=texture(uDepth,vUv+.25/vec2(textureSize(uDepth,0))).r; // reversed Z: near/z. Versatz: Mitte liegt genau zwischen vier Texeln, gleiche Wahl wie beim Zusammensetzen
 vec3 fwd=normalize((uInvProjRot*vec4(0.,0.,.5,1.)).xyz); float tScene = d<=0. ? 1e12 : uNear/d/max(.05,dot(rd,fwd));
 // Abplattung: Raum entlang der Polachse strecken
 vec3 ro=uCam; vec3 k=vec3(1.); if(uFlat>0.){ float s=1./(1.-uFlat); ro+=uPoleY*dot(ro,uPoleY)*(s-1.); rd+=uPoleY*dot(rd,uPoleY)*(s-1.); }
 float rl=length(rd); rd/=rl; tScene*=rl;
 vec2 sp=raySph2(ro,rd,uRt); if(sp.y<=0.){ oL=vec4(0.); oT=vec4(1.); return; }
 float t0=max(0.,sp.x), t1=min(sp.y,tScene); float tg=length(ro)<uRg?-1.:raySph(ro,rd,uRg-uRg*2e-4); if(tg>0.){ if(tScene>1e11) t1=min(t1,tg); else if(tScene>tg*.965) t1=mix(t1,min(sp.y,tg),smoothstep(5e4,3e5,tg)); }
 float kv=0.; if(abs(uRg-2.57473e6)<10.&&length(ro)-uRg<2e4&&tScene<1e11){ kv=smoothstep(3e3,2e4,tScene); t1=mix(t1,sp.y,kv); } // Titan am Boden: fernes Gelände geht ohne Strich in die Himmelsfarbe über
 if(t1<=t0){ oL=vec4(0.); oT=vec4(1.); return; }
 float c=dot(rd,uSunDir), pr=phR(c), pm=phM(c,uG); vec3 T=vec3(1.),L=vec3(0.); float j=sp.x>0.?.5:ign(gl_FragCoord.xy+uJit); bool dn=sp.x>0.&&t1<sp.y*.999; int N=uSteps; float len=t1-t0; float prev=0.;
 for(int i=0;i<N;i++){ float a=(float(i)+1.)/float(N); 
  // feinere Schritte nahe der Kamera, wenn wir innen sind
  float s1 = sp.x<0. ? a*a : dn ? 1.-(1.-a)*(1.-a) : a; float mid=mix(prev,s1,.3+.4*j); float dt=(s1-prev)*len; vec3 p=ro+rd*(t0+mid*len); prev=s1; float r=length(p); vec3 sr,sm,ex; medium(max(0.,r-uRg),sr,sm,ex); float mu=dot(p,uSunDir)/r;
  vec3 st=exp(-ex*dt); vec3 S=sunT(r,mu)*(sr*pr+sm*pm)+msLut(r,mu)*(sr+sm); L+=T*(S-S*st)/max(ex,vec3(1e-12)); T*=st; }
 T*=1.-kv;
 // dichter Dunst (Titan): aus der Höhe ist der Boden nicht zu erkennen, nur sein mittleres Licht kommt durch
 bool veil=abs(uRg-2.57473e6)<10.; // Titan
 if(veil&&tScene<1e11){ float k=smoothstep(6e4,1.6e5,length(ro)-uRg); vec3 p=ro+rd*t1; float r=length(p); k*=1.-smoothstep(1.5e4,3e4,r-uRg); if(k>0.){ float mu=dot(p,uSunDir)/r; vec3 E=sunT(uRg,mu)*max(0.,mu)+msLut(uRg,mu)*PI; L+=T*k*E*uGroundAlb/PI; T*=1.-k; } }
 if(veil&&length(ro)>uRt-1.) L*=1.-.10*smoothstep(.05,.75,dot(normalize(ro+rd*t1),uPoleY)); // Norden etwas dunkler
 if(veil&&length(ro)>uRt-1.&&tg<0.){ vec3 q=ro-rd*dot(ro,rd); float h=(length(q)-uRg-5.0e5)/1.1e4; L+=vec3(.42,.54,.88)*.008*exp(-h*h)*smoothstep(-.25,.35,dot(normalize(q),uSunDir)); } // abgesetzte Dunstschicht am Rand
 oL=vec4(L*uSunE*uStr,1.); oT=vec4(mix(vec3(1.),T,uStr),1.);
}`;

export class Atmosphere {
  /** Stärke des Vollbild-Durchgangs 0..1 (Gasplaneten blenden aus der Ferne auf eine analytische Hülle im Kugel-Shader um) */ set strength(k: number) { this.uniforms.uStr.value = k; }
  readonly uniforms: Record<string, { value: any }>;
  tLut?: WebGLRenderTarget; mLut?: WebGLRenderTarget;
  constructor(readonly body: BodyDef) {
    const a = body.atmo!;
    this.uniforms = { uRg: { value: body.R + (a.base ?? 0) }, uRt: { value: body.R + a.top }, uRay: { value: new Vector3(...a.rayleigh) }, uHr: { value: a.hR }, uMie: { value: new Vector3(...a.mie) }, uMieAbs: { value: new Vector3(...a.mieAbs) }, uHm: { value: a.hM }, uG: { value: a.g }, uAbs: { value: new Vector3(...a.abs) }, uAbsL: { value: new Vector2(a.absC, a.absW) }, uGroundAlb: { value: new Vector3(...a.ground) }, uStr: { value: 1 }, uTlut: { value: null }, uMlut: { value: null } };
  }
  build(r: WebGLRenderer) {
    const mk = (w: number, h: number) => new WebGLRenderTarget(w, h, { type: HalfFloatType, format: RGBAFormat, minFilter: LinearFilter, magFilter: LinearFilter, depthBuffer: false });
    this.tLut = mk(256, 64); this.mLut = mk(32, 32);
    const q = new Mesh(new PlaneGeometry(2, 2)), s = new Scene(), c = new OrthographicCamera(); q.frustumCulled = false; s.add(q); const prev = r.getRenderTarget();
    const run = (frag: string, t: WebGLRenderTarget) => { q.material = new ShaderMaterial({ vertexShader: FS_VERT, fragmentShader: frag, uniforms: this.uniforms, depthTest: false, depthWrite: false, blending: NoBlending }); r.setRenderTarget(t); r.render(s, c); (q.material as ShaderMaterial).dispose(); };
    run(T_FRAG, this.tLut); this.uniforms.uTlut.value = this.tLut.texture; run(M_FRAG, this.mLut); this.uniforms.uMlut.value = this.mLut.texture; r.setRenderTarget(prev); q.geometry.dispose();
  }
  dispose() { this.tLut?.dispose(); this.mLut?.dispose(); }

  // ---- CPU-Seite: Sonnenfarbe, Himmelslicht, Dichte ----
  private ext(h: number, o: number[]) { const a = this.body.atmo!; if (a.base) h = Math.max(0, h - a.base); const dr = Math.exp(-h / a.hR), dm = Math.exp(-h / a.hM), da = Math.max(0, 1 - Math.abs(h - a.absC) / a.absW); for (let i = 0; i < 3; i++) o[i] = a.rayleigh[i] * dr + (a.mie[i] + a.mieAbs[i]) * dm + a.abs[i] * da; }
  /** Transmission Richtung Sonne ab Höhe h bei cos(Zenit) mu */
  sunTransmittance(h: number, mu: number, out: Color): Color {
    const R = this.body.R, top = R + this.body.atmo!.top, r = R + Math.max(0, h); if (r >= top) { const b0 = r * mu; if (b0 > 0) return out.setRGB(1, 1, 1); }
    const b = r * mu, disc = b * b - (r - top) * (r + top); if (disc < 0) return out.setRGB(1, 1, 1);
    const hor = -Math.sqrt(Math.max(0, 1 - (R / r) ** 2)); const vis = Math.min(1, Math.max(0, (mu - hor + 0.005) / 0.01)); if (vis <= 0) return out.setRGB(0, 0, 0);
    const tt = -b + Math.sqrt(disc), N = 40, od = [0, 0, 0], e = [0, 0, 0]; for (let i = 0; i < N; i++) { const s0 = (i / N) ** 2 * tt, s1 = ((i + 1) / N) ** 2 * tt, t = (s0 + s1) / 2, rr = Math.sqrt(r * r + t * t + 2 * r * t * mu); this.ext(Math.max(0, rr - R), e); for (let k = 0; k < 3; k++) od[k] += e[k] * (s1 - s0); }
    return out.setRGB(vis * Math.exp(-od[0]), vis * Math.exp(-od[1]), vis * Math.exp(-od[2]));
  }
  /** grobe diffuse Himmelsbestrahlung (E/E_sonne) am Boden/in der Höhe h; mu = cos Sonnenzenit */
  skyIrradiance(h: number, mu: number, out: Color): Color {
    const a = this.body.atmo!; if (a.base) h = Math.max(0, h - a.base); const m = Math.max(0, mu + 0.12) / 1.12; const v: number[] = [];
    for (let i = 0; i < 3; i++) { const ts = a.rayleigh[i] * a.hR * Math.exp(-h / a.hR) + a.mie[i] * a.hM * Math.exp(-h / a.hM), ta = a.mieAbs[i] * a.hM * Math.exp(-h / a.hM) + a.abs[i] * a.absW, t = ts * (1 - 0.6 * a.g * (a.mie[i] > a.rayleigh[i] ? 1 : 0)); 
      // Zwei-Strom: gesamte Transmission (direkt+diffus) minus direkter Anteil
      const w = ts / Math.max(1e-9, ts + ta), tot = 1 / (1 + 0.75 * t * (1 - 0.5 * this.body.atmo!.ground[i])) * Math.exp(-Math.sqrt(3 * (1 - w)) * (ts + ta) * 0.6), dir = Math.exp(-(ts + ta) / Math.max(0.08, mu)); v.push(Math.max(0, (tot * m - dir * Math.max(0, mu))) * Math.min(1, 1.2) + 0.0); }
    return out.setRGB(v[0], v[1], v[2]);
  }
  density(h: number) { const a = this.body.atmo!; return Math.exp(-Math.max(0, h) / a.hR); }
  pressure(h: number) { return this.body.atmo!.p0 * Math.exp(-h / this.body.atmo!.hR); }
}
void DataTexture; void FloatType; void GLSL3; void Matrix4; void Vector4; export type { Texture };
