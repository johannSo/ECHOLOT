import { AdditiveBlending, Color, DepthTexture, FloatType, GLSL3, HalfFloatType, LinearFilter, Matrix4, Mesh, NearestFilter, NoBlending, NoToneMapping, OrthographicCamera, PerspectiveCamera, PlaneGeometry, RedFormat, RGBAFormat, Scene, ShaderMaterial, Texture, UnsignedByteType, Vector2, Vector3, Vector4, WebGLRenderer, WebGLRenderTarget, LinearSRGBColorSpace } from 'three';
import { tier } from './quality';
import { FS_VERT, NOISE_GLSL, U } from './shared';
import { Atmosphere, SKY_FRAG } from './atmosphere';
import type { World } from '../world/world';
import type { Settings } from '../core/settings';

/** Vollbildstufen anderer Module (Wolken, Fontänen, Wasser …). Wird nach der Atmosphäre, vor Bloom gerufen. */
export interface ScreenPass { order: number; enabled: boolean; render(p: Pipeline, src: Texture, depth: Texture, dst: WebGLRenderTarget): void; resize?(w: number, h: number): void }
export const DEPTH_GLSL = /* glsl */ `
uniform sampler2D uDepth; uniform mat4 uInvProjRot; uniform float uNear;
/* Reversed-Z: tiefe=near/z. Liefert Strahlrichtung (Szenenachsen, Kamera=0) und Streckenlänge */
vec3 rayDir(vec2 uv){ vec4 v=uInvProjRot*vec4(uv*2.-1.,.5,1.); return normalize(v.xyz/v.w); }
float sceneDist(vec2 uv, vec3 rd){ float d=texture(uDepth,uv).r; vec3 f=normalize((uInvProjRot*vec4(0.,0.,.5,1.)).xyz); return d<=0.?1e13:uNear/d/max(.05,dot(rd,f)); }
`;
const COMPOSE = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc,uL,uT,uDepth; uniform vec2 uLo; uniform float uNear;
// Abstand im Logarithmus, ab 300 km gesättigt: ferne Kämme ähneln eher dem Himmel als dem nahen Boden
void main(){ vec4 s0=texture(uSrc,vUv); vec3 c=s0.rgb; float d0=texture(uDepth,vUv).r; vec2 p=vUv*uLo-.5, i=floor(p), f=p-i; vec3 L=vec3(0.),T=vec3(0.); float W=0.;
 for(int y=0;y<2;y++)for(int x=0;x<2;x++){ vec2 q=(i+vec2(x,y)+.5)/uLo; float d=texture(uDepth,q+.25/vec2(textureSize(uDepth,0))).r; float w=(x==0?1.-f.x:f.x)*(y==0?1.-f.y:f.y); float dd=abs(log((d+uNear*3.3e-6)/(d0+uNear*3.3e-6))); w*=1./(1e-3+dd*dd*40.)+1e-4; vec3 l=texture(uL,q).rgb, t=texture(uT,q).rgb;
  if(d>0.&&d0>0.){ float r=clamp(d/d0,.05,20.); vec3 a=1.-t, t2=pow(max(t,1e-6),vec3(r)); l*=mix((1.-t2)/max(a,1e-5),vec3(r),step(a,vec3(.004))); t=t2; } // Dunst auf die eigene Entfernung umrechnen: schmale Kämme trifft die halbe Auflösung nicht
  else if(d0>0.){ float r=clamp(uNear/d0/3e4,0.,1.); vec3 a=1.-t, t2=pow(max(t,1e-6),vec3(r)); l*=mix((1.-t2)/max(a,1e-5),vec3(r),step(a,vec3(.004))); t=t2; } // Seile und Streben vor dem Himmel: alle vier Nachbarn sehen nur Himmel, sein Licht läge sonst über dem nahen Ding
  L+=l*w; T+=t*w; W+=w; }

 L/=W; T/=W;
 // Umriss gegen den Himmel: die gemittelte Kantenfarbe enthält schwarzen Himmel, dessen Streulicht sonst fehlt (dunkler Saum)
 vec2 e=1./vec2(textureSize(uSrc,0)); float near=uNear/2e3;
 // Nahes vor dem Himmel: Deckung steht im Alphakanal, der freie Rest zeigt Himmel. Trifft die Tiefenprobe daneben, bleibt der Anteil des dünnen Dings trotzdem stehen
 if(d0>near||d0<=0.){ float a=min(s0.a,1.); if(d0>0.?a<.996:a>.004){ float m=0., hi=1.; for(int k=0;k<9;k++){ float z=texture(uDepth,vUv+(vec2(k%3,k/3)-1.)*e).r; m=max(m,z); hi=min(hi,z); }
   if(m>near&&hi<=0.){ vec3 S=vec3(0.); float n=0.; for(int s=1;s<9&&n==0.;s+=2) for(int k=0;k<16;k++){ vec2 q=(i+.5+(vec2(k%4,k/4)-1.5)*float(s)+.5)/uLo; if(texture(uDepth,q+.25/vec2(textureSize(uDepth,0))).r<=0.){ S+=texture(uL,q).rgb; n++; } } /* nur Proben, die wirklich Himmel sehen; im Gitterwerk notfalls weiter außen */
    if(n>0.){ if(d0>0.) L+=S/n*(1.-a); else { T=mix(T,vec3(1.),smoothstep(0.,.25,a)); L=S/n*(1.-a); } } } } }
 else { vec2 g=vec2(0.); for(int k=0;k<4;k++){ vec2 q=k<2?vec2(float(k)*2.-1.,0.):vec2(0.,float(k)*2.-5.); if(texture(uDepth,vUv+q*e).r<=0.) g+=q; }
  if(dot(g,g)>0.){ g=normalize(g)*e; float cov=clamp(dot(c,vec3(1.))/max(dot(texture(uSrc,vUv-g*2.).rgb,vec3(1.)),1e-7),0.,1.); L=mix(texture(uL,vUv+g*3.).rgb,L,cov*max(step(2e5,uNear/d0),smoothstep(0.,.2,max(T.r,max(T.g,T.b))))); } }
 o=vec4(c*T+L,1.); }`;
const COPY = `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc; void main(){ o=texture(uSrc,vUv); }`;
const DOWN = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc; uniform vec2 uPx; uniform float uFirst;
vec3 s(vec2 d){ vec3 c=max(texture(uSrc,vUv+d*uPx).rgb,0.); if(uFirst>0.){ c=min(c,vec3(6e4)); c/=1.+max(c.r,max(c.g,c.b))*uFirst; } return c; }
void main(){ vec3 c=s(vec2(0.))*.125; c+=(s(vec2(-2,-2))+s(vec2(2,-2))+s(vec2(-2,2))+s(vec2(2,2)))*.03125; c+=(s(vec2(0,-2))+s(vec2(0,2))+s(vec2(-2,0))+s(vec2(2,0)))*.0625; c+=(s(vec2(-1,-1))+s(vec2(1,-1))+s(vec2(-1,1))+s(vec2(1,1)))*.125; if(uFirst>0.) c/=max(1e-4,1.-min(.9999,max(c.r,max(c.g,c.b))*uFirst)); o=vec4(c,1.); }`;
const UP = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc; uniform vec2 uPx; uniform float uW;
void main(){ vec3 c=texture(uSrc,vUv).rgb*.25; for(int i=0;i<4;i++){ vec2 a=vec2(i&1,i>>1)*2.-1.; c+=texture(uSrc,vUv+a*uPx).rgb*.0625; } c+=(texture(uSrc,vUv+vec2(uPx.x,0.)).rgb+texture(uSrc,vUv-vec2(uPx.x,0.)).rgb+texture(uSrc,vUv+vec2(0.,uPx.y)).rgb+texture(uSrc,vUv-vec2(0.,uPx.y)).rgb)*.125; o=vec4(c*uW,1.); }`;
/* Belichtungsmessung: mittenbetont, dunkle Pixel zählen kaum (wie Spotmessung auf das beleuchtete Motiv).
   Lichterschutz: hellstes viertel Prozent des Bildes (Histogramm, ohne Sonnenscheibe samt Hof und Spiegelungen) bleibt unter ~80 % Ausgabe, sonst brennen besonnte Planeten hinter dunkler Kabine aus. uFloor: so viel der ungeschützten Belichtung bleibt mindestens (Bodennähe, dort greift der Schutz auch erst bei ~85 %). Ausgabe r = Belichtung, g = ungeschützt, b = Lichterwert */
const METER = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc, uPrev; uniform sampler2D uSmall; uniform float uRef, uRate, uMin, uMax, uReset, uFloor, uGain; uniform vec3 uSun;
void main(){ float s=0.,w=0.; for(int y=0;y<14;y++)for(int x=0;x<20;x++){ vec2 q=(vec2(x,y)+.5)/vec2(20.,14.); float l=dot(texture(uSrc,q).rgb,vec3(.2126,.7152,.0722)); vec2 d=(q-.5)*vec2(1.5,1.7); float k=exp(-dot(d,d)*1.8)*smoothstep(uRef*.0004,uRef*.03,l)+.002; l=min(l,uRef*2.); s+=log(max(l,uRef*1e-5))*k; w+=k; }
 float L=exp(s/w), e0=clamp(.16/max(L,1e-9),uMin,uMax);
 float h[32]; for(int i=0;i<32;i++) h[i]=0.; for(int y=0;y<36;y++)for(int x=0;x<64;x++){ vec2 q=(vec2(x,y)+.5)/vec2(64.,36.), ds=(q-uSun.xy)*vec2(1.78,1.); if(uSun.z>0.&&dot(ds,ds)<.007) continue; vec3 c=texture(uSmall,q).rgb; float l=mix(dot(c,vec3(.2126,.7152,.0722)),max(c.r,max(c.g,c.b)),.3)/uRef; if(l<1.6) h[int(clamp((log2(max(l,1e-6))+8.)*3.6,0.,31.))]+=1./2304.; }
 float hi=0.,wd=0.,a=0.; for(int i=31;i>=0;i--){ float b=a+h[i]; if(a<.0025&&b>=.0025) hi=uRef*exp2((float(i)+1.-(.0025-a)/h[i])/3.6-8.); if(b>=.04){ wd=uRef*exp2((float(i)+1.-(.04-a)/h[i])/3.6-8.); break; } a=b; } float gd=min(1.,uFloor/.6); hi=max(hi,wd*1.9*(1.-gd)); /* große gleichmäßige Flächen (Uranus) wirken schon bei 80 % weiß: höchstens ~70 % */
 float e=clamp(min(e0,max(mix(1.1,1.8,gd)/max(hi*uGain,1e-9),e0*uFloor)),uMin,uMax); float p=texture(uPrev,vec2(.5)).r; float r=e<p?min(1.,uRate*(e<e0*.97?4.:2.2)):uRate; o=vec4(uReset>.5||!(p>0.)?e:exp(mix(log(p),log(e),r)),e0,hi,1.); }`;
const FINAL = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc,uBloom,uExp; uniform vec2 uRes; uniform float uTime,uBloomK,uGrain,uVig,uFade,uAb,uExpK,uHurt; uniform vec3 uGradeLift,uGradeGain; uniform float uSat,uCon; uniform vec4 uSunS; uniform sampler2D uDep; uniform vec3 uSunC; uniform float uDirt; uniform vec3 uFadeCol;
${NOISE_GLSL}
/* AgX (Troy Sobotka, Näherung nach Benjamin Wrensch, MIT) */
vec3 agx(vec3 v){ const mat3 M=mat3(.842479062253094,.0423282422610123,.0423756549057051,.0784335999999992,.878468636469772,.0784336,.0792237451477643,.0791661274605434,.879142973793104); v=M*v; v=clamp(log2(max(v,1e-10)),-12.47393,4.026069); v=(v+12.47393)/16.5; vec3 x2=v*v,x4=x2*x2; return 15.5*x4*x2-40.14*x4*v+31.96*x4-6.868*x2*v+.4298*x2+.1191*v-.00232; }
vec3 agxE(vec3 v){ const mat3 M=mat3(1.19687900512017,-.0528968517574562,-.0529716355144438,-.0980208811401368,1.15190312990417,-.0980434501171241,-.0990297440797205,-.0989611768448433,1.15107367264116); return M*v; }
vec3 hdr(vec2 u){ return texture(uSrc,u).rgb; }
void main(){ vec2 c=vUv-.5; float r2=dot(c,c); vec3 col; if(uAb>0.){ vec2 d=c*r2*uAb; col=vec3(hdr(vUv+d).r,hdr(vUv).g,hdr(vUv-d).b); } else col=hdr(vUv);
 vec3 bl=texture(uBloom,vUv).rgb/6.; col=mix(col,bl,uBloomK);
 // Sonnenblende: Beugungsstern + Halo, nur wenn die Sonne sichtbar ist
 if(uSunS.z>0.){ vec2 q=(vUv-uSunS.xy)*vec2(uRes.x/uRes.y,1.); float d=length(q), a=atan(q.y,q.x); float ln=.62+.38*sin(a*2.3+1.1)*sin(a*5.+.6); /* Strahlen verschieden lang */ float st=pow(abs(cos(a*3.+.4)),220.)*.5+pow(abs(cos(a*3.+1.45)),500.)*.5; float g=.00055/(d*d+.0006)*exp(-d*9.)+st*.009*ln/(d+.02)*exp(-d*6.5/ln)+.003*exp(-d*9.); vec2 gh=(vec2(.5)-uSunS.xy); float f=0.; for(int i=0;i<4;i++){ vec2 p=(vUv-(uSunS.xy+gh*(1.25+float(i)*.42)))*vec2(uRes.x/uRes.y,1.); float rr=.018+.022*float(i); f+=smoothstep(rr,rr*.86,length(p))*.0009; } float oc=1.; if(all(lessThan(abs(uSunS.xy-.5),vec2(.5)))){ oc=0.; /* Schiff, Figur und Gelände verdecken die Blendung */ for(int i=0;i<9;i++){ float k=float(i)*2.4; oc+=texture(uDep,uSunS.xy+vec2(cos(k)*uRes.y/uRes.x,sin(k))*.0021*sqrt(float(i))).r<=1e-9?1.:0.; } oc/=9.; } col+=uSunC*(g+f)*uSunS.z*uSunS.w*oc*pow(max(1.,texture(uExp,vec2(.5)).r*uExpK*uSunC.g*.3),-.8); /* lang belichtete Gegenlichtbilder (Saturns Nachtseite) nicht überstrahlen */ }
 col*=texture(uExp,vec2(.5)).r*uExpK; col*=1.-uVig*smoothstep(.12,.72,r2*1.6);
 vec3 x=agx(col); float l=dot(x,vec3(.2126,.7152,.0722)); x=pow(max(x*uGradeGain+uGradeLift*(1.-x),0.),vec3(uCon)); l=dot(x,vec3(.2126,.7152,.0722)); x=l+(x-l)*uSat; x=agxE(x); x=clamp(x,0.,1.);
 float gr=h12(gl_FragCoord.xy+fract(uTime*7.31)*vec2(311.,173.))+h12(gl_FragCoord.xy*1.37+fract(uTime*3.77)*vec2(97.,411.))-1.; x+=gr*uGrain*(1.-l*.6); 
 if(uHurt>0.) x=mix(x,vec3(dot(x,vec3(.33)))*vec3(.6,.1,.05),uHurt*smoothstep(.05,.6,r2));
 x=mix(uFadeCol,x,uFade); o=vec4(x,dot(x,vec3(.299,.587,.114))); }`;
const FXAA = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc,uDep; uniform vec2 uPx; uniform float uSharp,uKeep,uNear;
// 1/z ist auf Ebenen linear im Bild: zweite Differenz ≠ 0 heißt echte Umrisskante. Texturkörnung bleibt so scharf, statt zu Schlieren zu verlaufen
/* Näher als 2,5 m (Bildschirme und Beschriftung der Kabine) glättet nur die Umrisse, sonst zerfällt kleine Schrift */ float edge(){ float d=texture(uDep,vUv).r; vec2 a=vec2(uPx.x,0.),b=vec2(0.,uPx.y); float h=abs(texture(uDep,vUv-a).r+texture(uDep,vUv+a).r-2.*d),v=abs(texture(uDep,vUv-b).r+texture(uDep,vUv+b).r-2.*d); return max(h,v)/max(d,1e-12); }
float L(vec2 d){ return texture(uSrc,vUv+d*uPx).a; }
void main(){ vec4 m=texture(uSrc,vUv); float a=L(vec2(-1,-1)),b=L(vec2(1,-1)),c=L(vec2(-1,1)),d=L(vec2(1,1)); float mn=min(m.a,min(min(a,b),min(c,d))),mx=max(m.a,max(max(a,b),max(c,d))); if(mx-mn<max(.05,mx*.12)||((mx-mn<uKeep||texture(uDep,vUv).r>uNear*.4)&&edge()<.03)){ vec3 n=(texture(uSrc,vUv+vec2(uPx.x,0.)).rgb+texture(uSrc,vUv-vec2(uPx.x,0.)).rgb+texture(uSrc,vUv+vec2(0.,uPx.y)).rgb+texture(uSrc,vUv-vec2(0.,uPx.y)).rgb)*.25; o=vec4(max(m.rgb+(m.rgb-n)*uSharp,0.),1.); return; }
 vec2 dir=vec2(-((a+b)-(c+d)),((a+c)-(b+d))); float rd=max((a+b+c+d)*.03125,.0078125); float rc=1./(min(abs(dir.x),abs(dir.y))+rd); dir=clamp(dir*rc,-8.,8.)*uPx; vec3 A=.5*(texture(uSrc,vUv+dir*(1./3.-.5)).rgb+texture(uSrc,vUv+dir*(2./3.-.5)).rgb); vec4 b1=texture(uSrc,vUv-dir*.5),b2=texture(uSrc,vUv+dir*.5); vec3 B=A*.5+.25*(b1.rgb+b2.rgb); float lb=dot(B,vec3(.299,.587,.114)); o=vec4(lb<mn||lb>mx?A:B,1.); }`;

export class Pipeline {
  w = 1; h = 1; scale = 1; main!: WebGLRenderTarget; private ping!: WebGLRenderTarget; private sky!: WebGLRenderTarget; private bloom: WebGLRenderTarget[] = []; private ldr!: WebGLRenderTarget; private exp: WebGLRenderTarget[] = [];
  private q: Mesh; private qs = new Scene(); private qc = new OrthographicCamera(-1, 1, 1, -1, 0, 1); private mats: Record<string, ShaderMaterial> = {};
  passes: ScreenPass[] = [];
  /** Steuergrößen */ bloomK = 0.045; fade = 1; fadeColor = new Color(0, 0, 0); hurt = 0; exposureBias = 1; /** Bodennaher Bildton (setzt das Gelände je Körper, sonst 1 / 1,09) */ sceneGain = 1; contrast = 1.09; /** Texturkontrast, der an der Kantenglättung vorbeigeht (nur über festem Boden) */ keepGrain = 0; vignette = 0.42; saturation = 1.12; lift = new Vector3(0, 0, 0); gain = new Vector3(1, 1, 1); resetExposure = true; expMin = 0; expMax = 1e9; aberration = 0.0016; adaptRate = 1.1; /** Lichterschutz von Hand: 0 voll, 1 aus, null = nach Ort */ protect: number | null = null; /** Anteil von exposureBias, den das Spiel selbst setzt (Wolkenwelten): zählt beim Lichterschutz mit. Die Korrektur im Fotomodus nicht. */ autoBias = 1;
  /** Referenz-Leuchtdichte für die Messung (weiße Fläche in der Sonne am Ort) */ refLum = 3; sunVisible = 0; /** Blendstern (sun.ts nimmt ihn vor der großen Scheibe zurück) */ flareK = 1;
  readonly invProjRot = new Matrix4();
  constructor(readonly r: WebGLRenderer, private settings: Settings) { r.toneMapping = NoToneMapping; r.outputColorSpace = LinearSRGBColorSpace; r.autoClear = false; this.q = new Mesh(new PlaneGeometry(2, 2)); this.q.frustumCulled = false; this.qs.add(this.q); }
  mat(key: string, frag: string, uniforms: Record<string, any>, blend: any = NoBlending) { return (this.mats[key] ??= new ShaderMaterial({ glslVersion: GLSL3, vertexShader: FS_VERT.replace('varying', 'out'), fragmentShader: frag, uniforms, depthTest: false, depthWrite: false, blending: blend, transparent: blend !== NoBlending })); }
  /** Vollbild-Dreieck mit Material in Ziel rendern */
  draw(m: ShaderMaterial, target: WebGLRenderTarget | null) { this.q.material = m; this.r.setRenderTarget(target); this.r.render(this.qs, this.qc); }
  rt(w: number, h: number, o: any = {}) { const t = new WebGLRenderTarget(Math.max(1, w | 0), Math.max(1, h | 0), { type: HalfFloatType, format: RGBAFormat, minFilter: LinearFilter, magFilter: LinearFilter, depthBuffer: false, ...o }); return t; }
  resize(cssW: number, cssH: number, scale: number) {
    const Q = tier(this.settings), dpr = Math.min(devicePixelRatio || 1, Q.dpr), W = Math.max(2, Math.round(cssW * dpr)), H = Math.max(2, Math.round(cssH * dpr)); this.r.setPixelRatio(1); this.r.setSize(W, H, false); this.scale = scale; this.w = Math.max(2, Math.round(W * scale)); this.h = Math.max(2, Math.round(H * scale)); const { w, h } = this;
    for (const t of [this.main, this.ping, this.sky, this.ldr, ...this.bloom]) t?.dispose();
    const dt = new DepthTexture(w, h, FloatType); dt.minFilter = dt.magFilter = NearestFilter; const S = Q.msaa;
    this.main = this.rt(w, h, { depthBuffer: true, depthTexture: dt, samples: S }); this.ping = this.rt(w, h); this.sky = this.rt(w / Q.skyDiv, h / Q.skyDiv, { count: 2 }); this.ldr = this.rt(w, h, { type: UnsignedByteType });
    this.bloom = []; for (let i = 0, a = w / 2, b = h / 2; i < 6 && b > 6; i++, a /= 2, b /= 2) this.bloom.push(this.rt(a, b)); if (!this.exp.length) this.exp = [this.rt(1, 1, { type: FloatType, minFilter: NearestFilter, magFilter: NearestFilter }), this.rt(1, 1, { type: FloatType, minFilter: NearestFilter, magFilter: NearestFilter })];
    for (const p of this.passes) p.resize?.(w, h);
  }
  render(scene: Scene, cam: PerspectiveCamera, world: World, atmos: Atmosphere | null, dt: number) {
    const r = this.r; U.uTime.value += dt; this.invProjRot.copy(cam.projectionMatrix).premultiply(_m.identity()); 
    r.setRenderTarget(this.main); r.setClearColor(0, 0); r.clear(true, true, false); r.render(scene, cam);
    // inverse Projektion * Kamerarotation (Kamera sitzt im Ursprung)
    this.invProjRot.copy(cam.projectionMatrixInverse).premultiply(_m.extractRotation(cam.matrixWorld));
    let cur = this.main, nxt = this.ping; const depth = this.main.depthTexture!;
    const swap = () => { const src = cur; cur = nxt; nxt = src === this.main ? (this.ping2 ??= this.rt(this.w, this.h)) : src; if (this.ping2 && (this.ping2.width !== this.w || this.ping2.height !== this.h)) this.ping2.setSize(this.w, this.h); };
    if (atmos) {
      const b = atmos.body, m = this.mat('sky', SKY_FRAG, { uDepth: { value: null }, uInvProjRot: { value: this.invProjRot }, uCam: { value: new Vector3() }, uSunDir: U.uSunDir, uSunE: { value: new Vector3() }, uNear: { value: cam.near }, uJit: { value: new Vector2() }, uFlat: { value: 0 }, uPoleY: { value: new Vector3(0, 1, 0) }, uSteps: { value: 14 }, uRg: { value: 1 }, uRt: { value: 1 }, uRay: { value: null }, uHr: { value: 1 }, uMie: { value: null }, uMieAbs: { value: null }, uHm: { value: 1 }, uG: { value: 0 }, uAbs: { value: null }, uAbsL: { value: null }, uGroundAlb: { value: null }, uTlut: { value: null }, uMlut: { value: null }, uStr: { value: 1 } });
      for (const k in atmos.uniforms) m.uniforms[k].value = atmos.uniforms[k].value; m.uniforms.uDepth.value = depth; m.uniforms.uNear.value = cam.near; const c = world.bodyPos(b.id); m.uniforms.uCam.value.copy(world.camera).sub(c); m.uniforms.uPoleY.value.set(0, 1, 0).applyQuaternion(world.bodyQuat(b.id)); m.uniforms.uFlat.value = b.flat; const E = U.uSunRaw.value; m.uniforms.uSunE.value.set(E.r, E.g, E.b); m.uniforms.uSteps.value = tier(this.settings).sky;
      this.draw(m, this.sky); const c2 = this.mat('compose', COMPOSE, { uSrc: { value: null }, uL: { value: null }, uT: { value: null }, uDepth: { value: null }, uLo: { value: new Vector2() }, uNear: { value: 0 } }); c2.uniforms.uSrc.value = cur.texture; c2.uniforms.uNear.value = cam.near; c2.uniforms.uL.value = this.sky.textures[0]; c2.uniforms.uT.value = this.sky.textures[1]; c2.uniforms.uDepth.value = depth; c2.uniforms.uLo.value.set(this.sky.width, this.sky.height); this.draw(c2, nxt); swap();
    }
    for (const p of this.passes.sort((a, b) => a.order - b.order)) if (p.enabled) { p.render(this, cur.texture, depth, nxt); swap(); }
    // Bloom
    const D = this.mat('down', DOWN, { uSrc: { value: null }, uPx: { value: new Vector2() }, uFirst: { value: 0 } }), B = this.bloom; let s: Texture = cur.texture, sw = this.w, sh = this.h;
    for (let i = 0; i < B.length; i++) { D.uniforms.uSrc.value = s; D.uniforms.uPx.value.set(1 / sw, 1 / sh); D.uniforms.uFirst.value = i === 0 ? 1 / Math.max(1e-6, this.refLum * 40) : 0; this.draw(D, B[i]); s = B[i].texture; sw = B[i].width; sh = B[i].height; }
    _v.copy(U.uSunDir.value).applyMatrix4(_m.copy(cam.matrixWorldInverse)); const front = _v.z < 0; _v.applyMatrix4(cam.projectionMatrix); const on = front && Math.abs(_v.x) < 1.3 && Math.abs(_v.y) < 1.3; const sx = _v.x * 0.5 + 0.5, sy = _v.y * 0.5 + 0.5;
    const M = this.mat('meter', METER, { uSrc: { value: null }, uPrev: { value: null }, uRef: { value: 1 }, uRate: { value: 1 }, uMin: { value: 0 }, uMax: { value: 1 }, uReset: { value: 0 }, uSmall: { value: null }, uFloor: { value: 0 }, uGain: { value: 1 }, uSun: { value: new Vector3() } }); { /* Bodennähe und Wolkeninneres: der Schutz greift nur gemildert, sonst würden Nachtlandschaften schwarz */
      const b = world.ref, k = (world.camera.length() - b.R) / b.R, gas = b.kind === 'gas' || b.id === 'venus', t = Math.min(1, Math.max(0, gas ? (k - 0.012) / 0.03 : (k - 0.03) / 0.27)); M.uniforms.uSmall.value = B[Math.min(2, B.length - 1)].texture; M.uniforms.uGain.value = this.sceneGain * this.autoBias; M.uniforms.uSun.value.set(sx, sy, on ? this.sunVisible : 0);
      M.uniforms.uFloor.value = this.protect ?? (b.kind === 'star' ? 1 : b.landable || gas ? 0.6 * (1 - t * t * (3 - 2 * t)) : 0); } M.uniforms.uSrc.value = B[Math.min(2, B.length - 1)].texture; M.uniforms.uPrev.value = this.exp[0].texture; M.uniforms.uRef.value = this.refLum; M.uniforms.uRate.value = 1 - Math.exp(-dt * this.adaptRate); M.uniforms.uMin.value = Math.max(this.expMin, 0.1 / this.refLum); M.uniforms.uMax.value = Math.min(this.expMax, 60 / this.refLum); M.uniforms.uReset.value = this.resetExposure ? 1 : 0; this.resetExposure = false; this.draw(M, this.exp[1]); this.exp.reverse();
    const Up = this.mat('up', UP, { uSrc: { value: null }, uPx: { value: new Vector2() }, uW: { value: 1 } }, AdditiveBlending); for (let i = B.length - 1; i > 0; i--) { Up.uniforms.uSrc.value = B[i].texture; Up.uniforms.uPx.value.set(1 / B[i].width, 1 / B[i].height); Up.uniforms.uW.value = 1; this.draw(Up, B[i - 1]); }
    const F = this.mat('final', FINAL, { uSrc: { value: null }, uBloom: { value: null }, uExp: { value: null }, uRes: { value: new Vector2() }, uTime: U.uTime, uBloomK: { value: 0 }, uGrain: { value: 0 }, uVig: { value: 0 }, uFade: { value: 1 }, uFadeCol: { value: this.fadeColor }, uAb: { value: 0 }, uExpK: { value: 1 }, uHurt: { value: 0 }, uGradeLift: { value: this.lift }, uGradeGain: { value: this.gain }, uSat: { value: 1 }, uCon: { value: 1.09 }, uSunS: { value: new Vector4() }, uDep: { value: null }, uSunC: { value: new Vector3() }, uDirt: { value: 0 } }); const u = F.uniforms;
    u.uSrc.value = cur.texture; u.uBloom.value = B[0].texture; u.uExp.value = this.exp[0].texture; u.uRes.value.set(this.w, this.h); u.uBloomK.value = this.bloomK / 1; u.uGrain.value = this.settings.grain ? 0.016 : 0; u.uVig.value = this.vignette; u.uFade.value = this.fade; u.uAb.value = this.aberration; u.uExpK.value = this.exposureBias * this.sceneGain; u.uCon.value = this.contrast; u.uHurt.value = this.hurt; u.uSat.value = this.saturation;
    const E = U.uSunRaw.value; u.uDep.value = depth; u.uSunS.value.set(sx, sy, on ? this.sunVisible : 0, this.flareK); u.uSunC.value.set(U.uSunColor.value.r, U.uSunColor.value.g, U.uSunColor.value.b); void E;
    this.draw(F, this.ldr); const X = this.mat('fxaa', FXAA, { uSrc: { value: null }, uDep: { value: null }, uPx: { value: new Vector2() }, uSharp: { value: 0.18 }, uKeep: { value: 0 }, uNear: { value: 0.1 } }); X.uniforms.uNear.value = cam.near; X.uniforms.uKeep.value = this.keepGrain; X.uniforms.uSharp.value = tier(this.settings).sharp; X.uniforms.uSrc.value = this.ldr.texture; X.uniforms.uDep.value = depth; X.uniforms.uPx.value.set(1 / this.w, 1 / this.h); this.draw(X, null);
  }
  private ping2?: WebGLRenderTarget;
  copy(src: Texture, dst: WebGLRenderTarget) { const m = this.mat('copy', COPY, { uSrc: { value: null } }); m.uniforms.uSrc.value = src; this.draw(m, dst); }
}
const _m = new Matrix4(), _v = new Vector3(); void RedFormat;
