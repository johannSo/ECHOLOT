import { NoBlending, LinearMipmapLinearFilter, HalfFloatType, RGBAFormat, GLSL3, BoxGeometry, BufferAttribute, BufferGeometry, Color, CustomBlending, Data3DTexture, DataTexture, DynamicDrawUsage, InstancedBufferAttribute, InstancedBufferGeometry, LinearFilter, LineSegments, Matrix3, Matrix4, Mesh, OneFactor, OneMinusSrcAlphaFactor, RedFormat, RepeatWrapping, RGFormat, Scene, ShaderMaterial, Texture, UnsignedByteType, Vector2, Vector3, Vector4, WebGLRenderTarget, BackSide, CylinderGeometry, FloatType, NearestFilter } from 'three';
import type { Game } from '../../core/game';
import { DEPTH_GLSL, type Pipeline, type ScreenPass } from '../../render/pipeline';
import { FS_VERT, LAMP_GLSL, U } from '../../render/shared';
import type { Port } from './exterior';

/** Kachelbares Rauschen 32³ (R grob, G fein), einmal erzeugt */
function noise3D(): Data3DTexture {
  const N = 32, d = new Uint8Array(N * N * N * 2), H = (n: number, s: number) => { const a = new Float32Array(n * n * n); let x = s; for (let i = 0; i < a.length; i++) { x = (x * 48271) % 2147483647; a[i] = x / 2147483647; } return a; };
  const lat = [4, 8, 16].map((n, i) => ({ n, a: H(n, 1234 + i * 777) })), S = (l: { n: number; a: Float32Array }, x: number, y: number, z: number) => { const n = l.n, X = x * n, Y = y * n, Z = z * n, i = X | 0, j = Y | 0, k = Z | 0, f = (t: number) => t * t * (3 - 2 * t), u = f(X - i), v = f(Y - j), w = f(Z - k), g = (a: number, b: number, c: number) => l.a[((c % n) * n + (b % n)) * n + (a % n)], L = (a: number, b: number, t: number) => a + (b - a) * t; return L(L(L(g(i, j, k), g(i + 1, j, k), u), L(g(i, j + 1, k), g(i + 1, j + 1, k), u), v), L(L(g(i, j, k + 1), g(i + 1, j, k + 1), u), L(g(i, j + 1, k + 1), g(i + 1, j + 1, k + 1), u), v), w); };
  for (let k = 0, o = 0; k < N; k++) for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) { const x = i / N, y = j / N, z = k / N, a = S(lat[0], x, y, z), b = S(lat[1], x, y, z), c = S(lat[2], x, y, z); d[o++] = 255 * (0.6 * a + 0.4 * b); d[o++] = 255 * (0.55 * b + 0.45 * c); }
  const t = new Data3DTexture(d, N, N, N); t.format = RGFormat; t.type = UnsignedByteType; t.minFilter = t.magFilter = LinearFilter; t.wrapS = t.wrapT = t.wrapR = RepeatWrapping; t.unpackAlignment = 1; t.needsUpdate = true; return t;
}
/** Riefen für die Bodenblätter: 256×64, umlaufend kachelbar, in Strömungsrichtung (v) weich, quer (u) fein. R fein, G breit */
function streakTex(): DataTexture {
  const W = 256, H = 64, d = new Uint8Array(W * H * 4); let s = 4711; const rnd = () => (s = (s * 48271) % 2147483647) / 2147483647, lat = (nu: number, nv: number) => { const a = new Float32Array(nu * nv).map(() => rnd()); return (x: number, y: number) => { const X = (x / W) * nu, Y = (y / H) * nv, i = X | 0, j = Y | 0, f = (t: number) => t * t * (3 - 2 * t), u = f(X - i), v = f(Y - j), g = (p: number, q: number) => a[(q % nv) * nu + (p % nu)]; return (g(i, j) * (1 - u) + g(i + 1, j) * u) * (1 - v) + (g(i, j + 1) * (1 - u) + g(i + 1, j + 1) * u) * v; }; };
  const f = [lat(128, 4), lat(64, 6), lat(32, 5), lat(256, 8)], b = [lat(16, 5), lat(9, 4), lat(40, 9)]; for (let y = 0, o = 0; y < H; y++) for (let x = 0; x < W; x++, o += 4) { d[o] = 255 * (0.34 * f[0](x, y) + 0.27 * f[1](x, y) + 0.2 * f[2](x, y) + 0.19 * f[3](x, y)); d[o + 1] = 255 * (0.5 * b[0](x, y) + 0.3 * b[1](x, y) + 0.2 * b[2](x, y)); d[o + 3] = 255; }
  const t = new DataTexture(d, W, H, RGBAFormat); t.wrapS = t.wrapT = RepeatWrapping; t.magFilter = LinearFilter; t.minFilter = LinearMipmapLinearFilter; t.generateMipmaps = true; t.anisotropy = 4; t.needsUpdate = true; return t;
}
const VIEW = /* glsl */ `uniform vec2 uRes; ${DEPTH_GLSL} float ign(vec2 p){ return fract(52.9829189*fract(dot(p,vec2(.06711056,.00583715)))); }`;

// ====================================================================== Abgasstrahlen
const EX_V = /* glsl */ `attribute vec3 iPos,iDir; attribute vec4 iA; /*Radius, Schub, Art 0 Haupt 1 Hub 2 Lage, Zufall*/ uniform mat4 uShip; uniform float uAtm; flat varying vec3 vRo; flat varying mat3 vM; flat varying vec4 vA; flat varying vec3 vG; /*w0, Zuwachs, Länge*/
void main(){ vec3 d=normalize(iDir), u=normalize(abs(d.y)<.9?cross(d,vec3(0.,1.,0.)):cross(d,vec3(1.,0.,0.))), v=cross(d,u); float r=iA.x, t=iA.y, rc=step(1.5,iA.z);
 float L=mix(mix(26.,15.,uAtm)*(.5+.5*t)*r/.76, mix(4.5,1.6,uAtm), rc); float g=mix(mix(.40,.035,uAtm),mix(.30,.07,uAtm),rc); vG=vec3(r*mix(.62,.60,uAtm),g,L);
 float W=2.5*(vG.x+g*L)+.02; vec3 p=iPos+(u*position.x+v*position.y)*2.*W+d*(position.z+.5)*L; vec4 w=uShip*vec4(p,1.); gl_Position=projectionMatrix*viewMatrix*w; mat3 R=mat3(uShip); vM=mat3(R*u,R*v,R*d); vRo=transpose(vM)*(-(uShip*vec4(iPos,1.)).xyz); vA=iA; }`;
const EX_F = /* glsl */ `precision highp float; flat varying vec3 vRo; flat varying mat3 vM; flat varying vec4 vA; flat varying vec3 vG; uniform float uAtm,uLum,uTime; ${VIEW}
void main(){ vec2 uv=gl_FragCoord.xy/uRes; vec3 rw=rayDir(uv); float tS=sceneDist(uv,rw); vec3 rd=transpose(vM)*rw, ro=vRo; float w0=vG.x, g=vG.y, L=vG.z, r0=vA.x, rc=step(1.5,vA.z);
 // Scheibe 0..L und Kegelmantel
 float iz=1./(abs(rd.z)<1e-4?1e-4:rd.z), za=(0.-ro.z)*iz, zb=(L-ro.z)*iz; float t0=max(0.,min(za,zb)), t1=min(tS,max(za,zb)); float a=2.4*w0, b=2.4*g; float A=dot(rd.xy,rd.xy)-b*b*rd.z*rd.z, k=a+b*ro.z, B=dot(ro.xy,rd.xy)-b*k*rd.z, C=dot(ro.xy,ro.xy)-k*k, D=B*B-A*C;
 if(A>0.){ if(D<0.) discard; D=sqrt(D); t0=max(t0,(-B-D)/A); t1=min(t1,(-B+D)/A); } else if(D>0.){ D=sqrt(D); float q1=(-B-D)/A,q2=(-B+D)/A; if(rd.z>0.) t0=max(t0,max(q1,q2)); else t1=min(t1,min(q1,q2)); }
 if(t1<=t0) discard; int N=rc>.5?6:STEPS; float ln=t1-t0, bias=smoothstep(.15,.9,abs(rd.z)), j=ign(gl_FragCoord.xy+fract(uTime*7.)*61.); vec3 col=vec3(0.); float Lc=r0*2.5, thr=vA.y, sd=vA.w*17.;
 for(int i=0;i<N;i++){ float u=(float(i)+j)/float(N), v=mix(u,u*u*u,bias), dt=ln*mix(1.,3.*u*u,bias)/float(N); float t=rd.z>0.?t0+ln*v:t1-ln*v; vec3 p=ro+rd*t; float z=max(p.z,0.), r=length(p.xy);
  // Vakuum: weit auffächernder, durchsichtiger Strahl; heller Kern an der Mündung, schwache Stoßglocke am Rand
  float w=w0+g*z, q=r/w, n=w0/w; float f=1.+.05*sin(uTime*61.+z*2.+sd)+.04*sin(uTime*97.-z*3.1+sd*2.); float eV=pow(n,3.9)*exp(-q*q); float qs=(q-1.18)/.22, sh=exp(-qs*qs)*n*n*.05*exp(-z/(r0*7.));
  vec3 cV=mix(vec3(.46,.54,1.),vec3(1.,.94,.9),smoothstep(.10,.75,n*exp(-q*q*.6)))*eV+vec3(.42,.55,1.)*sh; if(rc>.5) cV=vec3(.92,.95,1.)*eV*1.5;
  // Atmosphäre: eingeschnürt, Stoßrauten, turbulenter Rand
  vec3 cA=vec3(0.); if(uAtm>.02){ float ph=6.2831853*z/Lc, dk=exp(-z/(Lc*3.4)); float wa=w0*(1.-.24*dk*(.5-.5*cos(ph)))+.035*z, qa=r/wa; float edge=1.+.35*sin(uTime*47.-z*4.2/r0+sd+atan(p.y,p.x)*3.)*smoothstep(0.,L*.5,z)*min(qa,1.); float body=exp(-qa*qa*1.15*edge); float mach=pow(max(0.,.5+.5*cos(ph+2.4)),7.)*exp(-pow(r/(w0*.40),2.))*dk; cA=(vec3(.36,.42,.95)*.75+vec3(.85,.62,.72)*.45*dk)*body*exp(-z/(L*.42))+vec3(1.,.80,.62)*mach*1.25+vec3(1.,.9,.85)*exp(-qa*qa*2.)*exp(-z/(r0*.9))*.9; if(rc>.5) cA=vec3(.9,.93,1.)*body*exp(-z/(L*.3))*.9; }
  col+=mix(cV,cA,uAtm)*f*dt*smoothstep(L,L*.55,z); }
 float k2=rc>.5?6.:mix(1.9,3.,uAtm)*(.35+.65*thr)/r0*.62; gl_FragColor=vec4(col*k2*thr*uLum,0.); }`;

// ====================================================================== Staubfahne
/** Höhenfeld-Ausschnitt um den Auftreffpunkt */ export const HM = 32, HM_R = 64;
const DU_V = /* glsl */ `varying vec3 vP; void main(){ vP=position; vec4 w=modelMatrix*vec4(position,1.); gl_Position=projectionMatrix*viewMatrix*w; }`;
/* Zwei Anteile: dünne, sehr schnelle Blätter am Boden (überall) und – nur mit Luft – eine niedrige, rollende Staubwolke rund um das Schiff.
   Abfragen je Bildpunkt (halbe Auflösung): Blätter SHEET×3 (Höhe, Verlauf, Riefung), Wolke CLOUDS×1 (Höhe) und je getroffenem Schritt 4. */
const DU_F = /* glsl */ `precision highp float; precision highp sampler3D; varying vec3 vP; uniform mat3 uB; uniform vec3 uO; /*Auftreffpunkt relativ Kamera*/ uniform sampler2D uHM,uHist,uSt; uniform vec2 uJ; /*Strahlmitte im Höhenfeld*/ uniform sampler3D uN; uniform mat4 uShip; uniform vec4 uD; /*Menge, Obergrenze, Radius, Tempo*/ uniform vec4 uC; /*Wolke: Menge, Radius, Höhe, Alter*/ uniform float uHead,uGlow,uTime; uniform vec3 uCol,uSunDir,uSunColor,uAmbSky,uAmbGround,uWind; ${VIEW}${LAMP_GLSL}
float hist(float age){ return age>3.?0.:texture(uHist,vec2(uHead-age/3.2,.5)).r; }
float hgt(vec2 p){ return textureLod(uHM,(p+uJ)/${(2 * HM_R).toFixed(1)}+.5,0.).r; }
float sheetH(float r){ return .05+.021*r+(uC.x>0.?.05+.02*r:0.); }
/* Blätter: feine Riefen strahlen vom Auftreffpunkt weg; breitere Schwankungen nur schwach, sonst entstehen Speichen */
float sheet(vec2 p, float r, float h){ float I=hist(r/uD.w); if(I<.004) return 0.; float a=atan(p.y,p.x)*.1591549; vec2 n=texture(uSt,vec2(a*3.,(r-uTime*uD.w*.55)*.0125)).rg, m=texture(uSt,vec2(a*2.+.37+r*.0015,(r-uTime*uD.w*.36)*.021)).rg; float s=.30+1.5*smoothstep(.38,.78,n.r*.62+m.r*.38)*(.45+.9*m.g); return I*exp(-h/sheetH(r))/sheetH(r)*s*smoothstep(.7,3.2,r)*(3.2/(2.6+r))*smoothstep(uD.z,uD.z*.3,r); }
#ifdef BILLOW
/* Wolke: Walzen, die nach außen laufen, sich ablösen und absinken; unter dem Schiff bläst der Strahl frei */
float gN0=0.; float cloud(vec3 p, float h, bool lo){ vec3 w=p-uWind*uC.w; float r=length(w.xz), e=r/uC.y; if(e>1.25) return 0.; vec2 dr=w.xz/max(r,.1); float n0=lo?gN0:textureLod(uN,vec3(w.x,p.y*.6,w.z)*.021+vec3(-dr.x,0.,-dr.y)*uC.w*.012,0.).r; gN0=n0; float Hc=uC.z*(.25+1.1*smoothstep(.2,.85,e))*(.35+1.35*n0); float y=h/max(Hc,.2); if(y>1.) return 0.; vec3 q=vec3(w.x,p.y*1.25,w.z)*.075; q.xz-=dr*uC.w*.10*exp(-uC.w*.10); q.y-=uTime*.03; float n=textureLod(uN,q,0.).r; n=n*.58+(lo?.5:textureLod(uN,q*2.9+.31,0.).g)*.42; float ed=(1.-y*y)*smoothstep(1.25,.75,e)*mix(.35,1.,smoothstep(.12,.45,e)); return uC.x*max(0.,smoothstep(.70-.36*ed,.92-.22*ed,n))*ed*1.6; }
#endif
/* Schlagschatten des Rumpfs auf den Staub (Ellipsoid) */ float hull(vec3 w, vec3 L){ mat3 R=mat3(uShip); vec3 q=transpose(R)*(w-uShip[3].xyz)/vec3(3.,1.9,9.6), l=transpose(R)*L/vec3(3.,1.9,9.6); float t=max(0.,-dot(q,l)/dot(l,l)); return smoothstep(.82,1.25,length(q+l*t)); }
void main(){ vec2 uv=gl_FragCoord.xy/uRes; vec3 rw=rayDir(uv); float tS=sceneDist(uv,rw); mat3 T=transpose(uB); vec3 rd=T*rw, ro=T*(-uO); float R=uD.z, top=uD.y;
 float A=dot(rd.xz,rd.xz), B=dot(ro.xz,rd.xz), C=dot(ro.xz,ro.xz)-R*R, D=B*B-A*C; if(D<0.) discard; D=sqrt(D); float t0=max(0.,(-B-D)/A), t1=min(tS,(-B+D)/A); float iy=1./(abs(rd.y)<1e-4?1e-4:rd.y), a=(-9.-ro.y)*iy, b=(top+5.-ro.y)*iy; t0=max(t0,min(a,b)); t1=min(t1,max(a,b)); if(t1<=t0) discard;
 float j=ign(gl_FragCoord.xy+fract(uTime*3.)*47.); vec3 col=vec3(0.); float Tr=1.; float c=dot(rw,uSunDir), ph=.55+1.9*pow(max(c,0.),6.)+.35*pow(max(-c,0.),4.); bool lamp=uLampCol[0].r+uLampCol[1].r>1e-7; vec3 amb=uAmbSky*.75+uAmbGround*.5;
 bool gr=t1>=tS-.01;
#ifdef BILLOW
 // Wolke zuerst (liegt über den Blättern); Schritte auf die Schicht über dem Boden eingeengt
 if(uC.x>.003){ float hE=gr?hgt((ro+rd*t1).xz):-9.; float ct=max(uC.z*1.9,.6), c0=t0; if(gr&&rd.y<-.01) c0=max(t0,(hE+ct+2.-ro.y)*iy); float dt=(t1-c0)/float(CLOUDS); vec3 Ls=T*uSunDir; for(int i=0;i<CLOUDS;i++){ float t=c0+dt*(float(i)+j); vec3 p=ro+rd*t; float h=p.y-hgt(p.xz); if(h<-.5||h>ct) continue; h=max(h,0.); float d=cloud(p,h,false)*uD.x; if(d<.002) continue; float dl=cloud(p+Ls*1.6,h+Ls.y*1.6,true)*uD.x; vec3 w=rw*t; float sh=hull(w,uSunDir)*(.22+.78*exp(-dl*3.4-d*.8*max(0.,ct*.5-h)*.4)); vec3 E=uSunColor*(ph*.62*sh)+amb*(.55+.45*min(1.,h/ct*2.)); if(lamp){ vec3 l; E+=(lampIrradiance(0,w,l)+lampIrradiance(1,w,l))*.4; } float al=1.-exp(-d*dt); col+=Tr*al*uCol*E*.3183; Tr*=1.-al; if(Tr<.03) break; } }
#endif
 // Blätter: Schritte zum Boden hin verdichtet
 if(gr){ float x1=length((ro+rd*t1).xz), top2=sheetH(min(x1,R))*5.+.25; float s0=max(t0,t1-(top2+1.2)/max(-rd.y,.035)); float ln=t1-s0, Tb=Tr; float sum=0.; vec3 cs=vec3(0.); for(int i=0;i<SHEET;i++){ float x=1.-(float(i)+j)/float(SHEET), t=t1-ln*x*x, dt=2.*x*ln/float(SHEET); vec3 p=ro+rd*t; float h=max(p.y-hgt(p.xz),0.); float r=length(p.xz); float d=sheet(p.xz,r,h)*uD.x*(uC.x>.003?.12:.34); if(d<.0004) continue; vec3 w=rw*t; vec3 E=uSunColor*(ph*.80*mix(.06,1.,hull(w,uSunDir)))+amb; if(lamp){ vec3 l; E+=(lampIrradiance(0,w,l)+lampIrradiance(1,w,l))*.42; } E+=vec3(1.,.82,.74)*uGlow*2.6/(r*r+h*h+4.); float al=1.-exp(-d*dt); col+=Tr*al*uCol*E*.3183; Tr*=1.-al; } }
 if(Tr>.9985) discard; gl_FragColor=vec4(col,1.-Tr); }`;
/** Körner auf Wurfbahnen: Splitt, Eiskristalle */
const GR_V = /* glsl */ `attribute vec4 aS; attribute float aEnd; uniform vec3 uO; uniform mat3 uB; uniform float uT,uGrav,uDrag,uHead,uSpd,uK; uniform vec3 uSunColor,uSunDir,uAmbSky,uCol; uniform mat4 uShip; uniform sampler2D uHist,uHM; uniform vec2 uJ; varying vec4 vC;
float hull(vec3 w, vec3 L){ mat3 R=mat3(uShip); vec3 q=transpose(R)*(w-uShip[3].xyz)/vec3(3.,1.9,9.6), l=transpose(R)*L/vec3(3.,1.9,9.6); float t=max(0.,-dot(q,l)/dot(l,l)); return smoothstep(.9,1.4,length(q+l*t)); }
float h1(float x){ return fract(sin(x*127.1)*43758.5453); }
void main(){ float cyc=uT/3.+aS.x, n=floor(cyc), age=fract(cyc)*3.; float s1=h1(aS.y+n*.37),s2=h1(aS.z+n*.71),s3=h1(aS.w+n*.13); float ph=6.2831853*s1, v=uSpd*(.25+1.1*s2*s2), el=.03+.30*s3*s3*s3; float ag=max(0.,age-aEnd*.028); float k=uDrag, e=k>.01?(1.-exp(-k*ag))/k:ag; float r=1.2+2.*h1(s1*9.)+v*cos(el)*e, y=.05+v*sin(el)*e-(k>.01?uGrav*(ag/k-e/k):.5*uGrav*ag*ag); vec3 p=vec3(cos(ph)*r,0.,sin(ph)*r); float hm=texture2D(uHM,(p.xz+uJ)/${(2 * HM_R).toFixed(1)}+.5).r; p.y=y+hm; vec3 w=uO+uB*p; float I=texture2D(uHist,vec2(uHead-min(age,2.95)/3.2,.5)).r; float a=I*step(0.,y)*smoothstep(${HM_R.toFixed(1)},30.,r)*smoothstep(0.,.05,age)*uK; float d=length(w); a*=min(1.,14./d)*(.3+.7*h1(s2*5.+floor(uT*23.+s1*9.)*.5)); vC=vec4(uCol*(uSunColor*.5*hull(w,uSunDir)+uAmbSky)*.6,a*(1.-aEnd*.8)); gl_Position=a>.004?projectionMatrix*viewMatrix*vec4(w,1.):vec4(2.,2.,2.,1.); }`;
const GR_F = /* glsl */ `precision highp float; varying vec4 vC; ${VIEW} uniform float uZ; void main(){ vec2 uv=gl_FragCoord.xy/uRes; float d=texture(uDepth,uv).r; if(d>gl_FragCoord.z) discard; gl_FragColor=vec4(vC.rgb*vC.a,vC.a*.6); }`;

// ====================================================================== Eintrittsglut
const HT_V = /* glsl */ `uniform mat4 uShip; uniform vec3 uFlow; uniform vec4 uHeat; void main(){ vec3 e=vec3(6.6,5.6,12.6), t=-uFlow*(uHeat.z+9.); gl_Position=projectionMatrix*viewMatrix*uShip*vec4(mix(min(-e,-e+t),max(e,e+t),position+.5),1.); }`;
/* Abgelöste Bugstoßwelle vor Bauch und Nase plus langer, flackernder Nachlauf. Hülle: Schritte nach dem Abstand zum Rumpf (nur Rechnung, 1 Abfrage je Treffer); Nachlauf: WSTEPS×2 Abfragen. */
const HT_F = /* glsl */ `precision highp float; precision highp sampler3D; uniform mat4 uShip; uniform vec3 uFlow; /*Flugrichtung in Schiffsachsen*/ uniform vec4 uHeat; /*Stärke, Abstand der Stoßwelle am Staupunkt, Nachlauflänge, Querhalbmesser*/ uniform vec3 uHot,uMid,uCool; uniform float uTime,uLum; uniform sampler3D uN; ${VIEW}
const vec3 BC=vec3(0.,.1,-.2);
/** Abstand zur Rumpfform: Querschnitt als gerundetes Rechteck, zum Bug hin verjüngt wie das Modell (z -9.9 bis 9) */
float sd(vec3 p, out vec3 n){ float z=clamp(p.z,-9.8,9.), u=clamp((-3.-z)/6.9,0.,1.), k=sqrt(1.-u*u), hw=2.95*k, yT=mix(1.9,-.55,u*u), yB=mix(-1.4,-.7,u*u*u*u*u*u); vec2 c=vec2(0.,(yT+yB)*.5), h=vec2(hw,(yT-yB)*.5), l=p.xy-c; float r=min(h.x,h.y)*.85; vec2 q=abs(l)-h+r, m=max(q,0.); float ln=length(m), a=(ln+min(max(q.x,q.y),0.)-r)*sqrt(1.-.7*u*u), dz=p.z-z; vec2 la=ln>1e-4?m/ln*sign(l):(q.x>q.y?vec2(sign(l.x),0.):vec2(0.,sign(l.y)));
 n=abs(dz)>.001?normalize(vec3(la*max(a,0.),dz+sign(dz)*.3)):normalize(vec3(la*max(k,.25),-u)); return abs(dz)>.001?length(vec2(max(a,0.),dz)):a; }
void main(){ vec2 uv=gl_FragCoord.xy/uRes; vec3 rw=rayDir(uv); float tS=sceneDist(uv,rw); mat3 R=mat3(uShip); vec3 rd=transpose(R)*rw, ro=-transpose(R)*uShip[3].xyz; float j=ign(gl_FragCoord.xy+fract(uTime*5.)*53.); vec3 col=vec3(0.); float fk=.86+.14*sin(uTime*23.)*sin(uTime*37.+1.);
 // --- Stoßschicht: nur im Hüllkasten des Rumpfs
 { vec3 ex=vec3(6.6,5.6,12.6), iv=1./(rd+vec3(1e-5)), a=(-ex-ro)*iv, b=(ex-ro)*iv, mn=min(a,b), mx=max(a,b); float t=max(0.,max(mn.x,max(mn.y,mn.z))), te=min(tS,min(mx.x,min(mx.y,mx.z))); t+=j*.25;
  for(int i=0;i<HSTEPS;i++){ if(t>=te) break; vec3 p=ro+rd*t, n; float d=sd(p,n), w=dot(n,uFlow), s=dot(p-BC,-uFlow)+9.; float st=uHeat.y*(1.+.13*max(s,0.)+1.5*(1.-smoothstep(-.1,.8,w))); // Abstand der Stoßwelle wächst stromab und an den Flanken
   float x=d/st; float hh=abs(d-st*.8); float dt=clamp(hh*.55,.10+.04*st,1.6); dt=min(dt,te-t+.01);
   if(d>-.05&&x<1.35&&w>-.25){ float f2=textureLod(uN,vec3(p.xy*.42,dot(p,uFlow)*.10+uTime*3.1),0.).g; float edge=1.-smoothstep(.86,1.16,x+(f2-.5)*.16*smoothstep(.0,6.,s)); float lay=edge*(.42+.58*smoothstep(.15,.95,x)); float ws=smoothstep(-.02,1.,w); float I=ws*ws*(.10+.90*ws)*exp(-max(s,0.)*.075)*(.72+.56*f2); float hot=smoothstep(.45,.98,w)*exp(-max(s,0.)*.16); vec3 c=mix(mix(uCool,uMid,smoothstep(.12,.55,ws)),uHot,hot); col+=c*lay*I*dt*1.15/sqrt(st/uHeat.y); }
   t+=dt; } }
 // --- Nachlauf: Scherschichten lösen sich hinter der Kante, laufen auf die Achse zu und reißen in Fäden
 { vec3 A=BC+vec3(0.,.5,6.5*clamp(-uFlow.z*1.3,0.,1.)); vec3 o=ro-A; float od=dot(o,-uFlow), dd=dot(rd,-uFlow); vec3 op=o+uFlow*od, dp=rd+uFlow*dd; float RW=uHeat.w*1.9+.6, a=dot(dp,dp), b=dot(op,dp), c=dot(op,op)-RW*RW, D=b*b-a*c; if(D>0.&&a>1e-6){ D=sqrt(D); float t0=max(0.,(-b-D)/a), t1=min(tS,(-b+D)/a); float i0=(0.-od)/(abs(dd)<1e-4?1e-4:dd), i1=(uHeat.z-od)/(abs(dd)<1e-4?1e-4:dd); t0=max(t0,min(i0,i1)); t1=min(t1,max(i0,i1));
   if(t1>t0){ vec3 sx=normalize(abs(uFlow.y)<.9?cross(uFlow,vec3(0.,1.,0.)):cross(uFlow,vec3(1.,0.,0.))), sy=cross(uFlow,sx); float dt=(t1-t0)/float(WSTEPS); for(int i=0;i<WSTEPS;i++){ vec3 p=o+rd*(t0+dt*(float(i)+j)); float s=dot(p,-uFlow); vec2 q=vec2(dot(p,sx),dot(p,sy)); float L=uHeat.z; vec2 sw=(vec2(textureLod(uN,vec3(.13,.7,s*.012-uTime*.9),0.).r,textureLod(uN,vec3(.63,.2,s*.012-uTime*.9),0.).r)-.5)*min(s*.09,2.6); q+=sw; float r=length(q);
     float Rs=uHeat.w*mix(.92,.30,smoothstep(0.,L*.30,s))+.012*s; float n=textureLod(uN,vec3(q*.21,s*.021-uTime*3.4),0.).r, m=textureLod(uN,vec3(q*.75,s*.06-uTime*7.),0.).g; float fil=smoothstep(.40,.80,n*.55+m*.52); float ring=exp(-pow((r-Rs)/(.30*Rs+.12),2.)), core=exp(-r*r/(Rs*Rs*.5+.05))*smoothstep(L*.12,L*.34,s); float fall=exp(-s/(L*.26))*smoothstep(-.5,9.,s)*smoothstep(L,L*.7,s); 
     col+=mix(uMid,uCool,smoothstep(0.,L*.22,s))*(ring*.55+core*.75)*(.08+1.25*fil)*fall*dt*.17*fk; } } } }
 gl_FragColor=vec4(col*uHeat.x*uLum,0.); }`;

// ====================================================================== Scheinwerferkegel in Dunst
const BM_V = /* glsl */ `uniform vec4 uBox; /*Mitte relativ Kamera, Halbmesser*/ void main(){ gl_Position=projectionMatrix*viewMatrix*vec4(uBox.xyz+position*uBox.w*2.,1.); }`;
const BM_F = /* glsl */ `precision highp float; uniform vec4 uBox; uniform float uFog,uTime; ${VIEW}${LAMP_GLSL}
void main(){ vec2 uv=gl_FragCoord.xy/uRes; vec3 rd=rayDir(uv); float tS=sceneDist(uv,rd); vec3 col=vec3(0.); float B=dot(rd,uBox.xyz), C=dot(uBox.xyz,uBox.xyz)-uBox.w*uBox.w, D=B*B-C; if(D<=0.) discard; D=sqrt(D); float a=max(0.,B-D), b=min(tS,B+D); if(b<=a) discard; float j=ign(gl_FragCoord.xy+fract(uTime*3.)*31.);
 for(int k=0;k<2;k++){ if(uLampCol[k].r<=0.) continue; /* gleichwinklige Stützstellen um die Lampe */ float tc=dot(uLampPos[k],rd), h=max(.05,length(uLampPos[k]-rd*tc)), A0=atan((a-tc)/h), A1=atan((b-tc)/h); for(int i=0;i<8;i++){ float th=mix(A0,A1,(float(i)+j)/8.), t=tc+h*tan(th); vec3 l; vec3 E=lampIrradiance(k,rd*t,l); float dt=(A1-A0)/8.*(h*h+(t-tc)*(t-tc))/h; float c=dot(-l,rd); col+=E*dt*(.05+.25*pow(max(-c,0.),4.))*exp(-t*uFog*.6); } }
 gl_FragColor=vec4(col*uFog,0.); }`;

/** Halbe Auflösung kantentreu über das Bild legen: vier Abfragen, gewichtet nach Tiefenähnlichkeit */
const UPS = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc,uLo,uDepth; uniform vec2 uLoS;
void main(){ vec3 c=texture(uSrc,vUv).rgb; float d0=log2(texture(uDepth,vUv).r+1e-9); vec2 p=vUv*uLoS-.5, i=floor(p), f=p-i; vec4 s=vec4(0.); float W=0.; for(int y=0;y<2;y++)for(int x=0;x<2;x++){ vec2 q=i+vec2(x,y); vec2 u=(q+.5)/uLoS; float d=log2(texture(uDepth,u).r+1e-9); vec2 a=vec2(x,y)*2.-1.; float w=mix(1.-f.x,f.x,float(x))*mix(1.-f.y,f.y,float(y))*.8+.05; w/=.02+abs(d-d0)*3.; /* halber Bildpunkt nach außen: glättet das Streumuster der Schritte */ s+=mix(texelFetch(uLo,ivec2(clamp(q,vec2(0.),uLoS-1.)),0),texture(uLo,u+a*.5/uLoS),step(abs(d-d0),.25)*.75)*w; W+=w; } s/=W; o=vec4(c*(1.-clamp(s.a,0.,1.))+max(s.rgb,0.),1.); }`;
const premul = { transparent: true, depthTest: false, depthWrite: false, blending: CustomBlending, blendSrc: OneFactor, blendDst: OneMinusSrcAlphaFactor } as const;
/** Bildstufe des Schiffs: Strahlen, Staub, Hitze. Eigene kleine Szene über dem fertigen Bild; Tiefe kommt aus dem Tiefenbild (weiche Schnitte, Cockpitfenster). */
export class ShipFx implements ScreenPass {
  name = 'shipfx'; order = 14; enabled = false; readonly scene = new Scene(); /** weiche Volumen in halber Auflösung */ readonly soft = new Scene(); private lo?: WebGLRenderTarget; private ups?: ShaderMaterial; readonly noise = noise3D();
  private near = { uDepth: { value: null as Texture | null }, uInvProjRot: { value: new Matrix4() }, uNear: { value: 0.05 }, uRes: { value: new Vector2() } }; readonly ship = { value: new Matrix4() };
  // Strahlen
  readonly ex: Mesh; private exA: InstancedBufferAttribute; private n = 0; readonly exU = { uAtm: { value: 0 }, uLum: { value: 1 } }; readonly level: Float32Array;
  // Staub
  readonly dust: Mesh; readonly grains: LineSegments; readonly dU; readonly gU; readonly hist = new Uint8Array(64); private histT: DataTexture; private head = 0; private acc = 0; readonly hm: DataTexture;
  // Dunst
  readonly beam: Mesh; readonly bU;
  // Hitze
  readonly heat: Mesh; readonly hU;
  constructor(private g: Game, ports: Port[]) {
    const hi = g.settings.quality === 'hoch', low = g.settings.quality === 'niedrig'; this.n = ports.length; this.level = new Float32Array(this.n);
    const q = new InstancedBufferGeometry(), box = new BoxGeometry(1, 1, 1); q.index = box.index; q.setAttribute('position', box.attributes.position); const P = new Float32Array(this.n * 3), D = new Float32Array(this.n * 3), A = new Float32Array(this.n * 4); ports.forEach((p, i) => { const kind = /^eng_main/.test(p.name) ? 0 : /^eng_lift/.test(p.name) ? 1 : 2; p.pos.toArray(P, i * 3); p.dir.toArray(D, i * 3); A.set([kind === 0 ? 0.76 : kind === 1 ? 0.335 : 0.055, 0, kind, (i * 0.618) % 1], i * 4); });
    q.setAttribute('iPos', new InstancedBufferAttribute(P, 3)); q.setAttribute('iDir', new InstancedBufferAttribute(D, 3)); this.exA = new InstancedBufferAttribute(A, 4); this.exA.setUsage(DynamicDrawUsage); q.setAttribute('iA', this.exA); this.all = { P: P.slice(), D: D.slice(), A: A.slice() }; q.instanceCount = 0;
    this.ex = new Mesh(q, new ShaderMaterial({ ...premul, side: BackSide, vertexShader: EX_V, fragmentShader: EX_F, defines: { STEPS: hi ? 18 : low ? 9 : 13 }, uniforms: { ...U, ...this.near, ...this.exU, uShip: this.ship } }));
    this.histT = new DataTexture(this.hist, 64, 1, RedFormat, UnsignedByteType); this.histT.wrapS = RepeatWrapping; this.histT.minFilter = this.histT.magFilter = LinearFilter; this.histT.unpackAlignment = 1; this.hm = new DataTexture(new Float32Array(HM * HM), HM, HM, RedFormat, FloatType); this.hm.minFilter = this.hm.magFilter = g.renderer.extensions.has('OES_texture_float_linear') ? LinearFilter : NearestFilter; this.hm.needsUpdate = true;
    const shared = { uO: { value: new Vector3() }, uB: { value: new Matrix3() }, uHist: { value: this.histT }, uHM: { value: this.hm }, uJ: { value: new Vector2() }, uHead: { value: 0 }, uCol: { value: new Color(0.3, 0.3, 0.3) } };
    this.dU = { ...U, ...this.near, ...shared, uN: { value: this.noise }, uSt: { value: streakTex() }, uShip: this.ship, uD: { value: new Vector4(1, 3, 60, 28) }, uC: { value: new Vector4(0, 10, 5, 0) }, uGlow: { value: 0 }, uWind: { value: new Vector3() } };
    this.dust = new Mesh(new CylinderGeometry(1, 1, 1, 20), new ShaderMaterial({ ...premul, side: BackSide, vertexShader: DU_V, fragmentShader: DU_F, defines: { SHEET: hi ? 9 : low ? 5 : 7, CLOUDS: hi ? 16 : low ? 8 : 12 }, uniforms: this.dU })); this.dust.matrixAutoUpdate = false;
    const N = low ? 500 : 1100, gs = new BufferGeometry(), S = new Float32Array(N * 8), E = new Float32Array(N * 2); let s = 77; const r = () => (s = (s * 48271) % 2147483647) / 2147483647; for (let i = 0; i < N; i++) { const v = [r(), r() * 10, r() * 10, r() * 10]; S.set([...v, ...v], i * 8); E[i * 2 + 1] = 1; } gs.setAttribute('position', new BufferAttribute(new Float32Array(N * 6), 3)); gs.setAttribute('aS', new BufferAttribute(S, 4)); gs.setAttribute('aEnd', new BufferAttribute(E, 1));
    this.gU = { ...U, ...this.near, ...shared, uShip: this.ship, uT: { value: 0 }, uGrav: { value: 1.6 }, uDrag: { value: 0 }, uSpd: { value: 22 }, uK: { value: 0.5 } }; this.grains = new LineSegments(gs, new ShaderMaterial({ ...premul, vertexShader: GR_V, fragmentShader: GR_F, uniforms: this.gU }));
    this.hU = { ...U, ...this.near, uShip: this.ship, uN: { value: this.noise }, uFlow: { value: new Vector3(0, 0, -1) }, uHeat: { value: new Vector4(0, 0.4, 16, 3) }, uHot: { value: new Color(1, 0.74, 0.8) }, uMid: { value: new Color(1, 0.36, 0.52) }, uCool: { value: new Color(1, 0.3, 0.12) }, uLum: this.exU.uLum }; this.heat = new Mesh(new BoxGeometry(1, 1, 1), new ShaderMaterial({ ...premul, side: BackSide, vertexShader: HT_V, fragmentShader: HT_F, defines: { HSTEPS: hi ? 34 : low ? 18 : 26, WSTEPS: hi ? 14 : low ? 7 : 10 }, uniforms: this.hU }));
    this.bU = { ...U, ...this.near, uBox: { value: new Vector4(0, 0, 0, 40) }, uFog: { value: 0 } }; this.beam = new Mesh(new BoxGeometry(1, 1, 1), new ShaderMaterial({ ...premul, side: BackSide, vertexShader: BM_V, fragmentShader: BM_F, uniforms: this.bU }));
    for (const m of [this.dust, this.grains, this.beam, this.heat, this.ex]) { m.frustumCulled = false; m.visible = false; (m === this.grains || m === this.ex ? this.scene : this.soft).add(m); } this.dust.renderOrder = 1; this.grains.renderOrder = 2; this.heat.renderOrder = 3; this.ex.renderOrder = 4;
  }
  private all: { P: Float32Array; D: Float32Array; A: Float32Array };
  /** Nur zündende Düsen in den Puffer packen (level je Port) */
  pack() {
    const { P, D, A } = this.all, q = this.ex.geometry as InstancedBufferGeometry, p = q.attributes.iPos as InstancedBufferAttribute, d = q.attributes.iDir as InstancedBufferAttribute; let k = 0; for (let i = 0; i < this.n; i++) { const l = this.level[i]; if (l < 0.004) continue; for (let c = 0; c < 3; c++) { p.array[k * 3 + c] = P[i * 3 + c]; d.array[k * 3 + c] = D[i * 3 + c]; } for (let c = 0; c < 4; c++) this.exA.array[k * 4 + c] = c === 1 ? l : A[i * 4 + c]; k++; } q.instanceCount = k; this.ex.visible = k > 0; if (k) p.needsUpdate = d.needsUpdate = this.exA.needsUpdate = true;
  }
  /** Quellstärke in den Verlauf schreiben: Der Staub in Entfernung r stammt vom Zeitpunkt t − r/v, dadurch wandert jede Änderung nach außen */
  source(v: number, dt: number) { this.acc += dt; const b = Math.round(Math.min(1, v) * 255); while (this.acc >= 0.05) { this.acc -= 0.05; this.head = (this.head + 1) % 64; this.hist[this.head] = b; this.histT.needsUpdate = true; } this.hist[(this.head + 1) % 64] = 0; this.dU.uHead.value = (this.head - 0.5) / 64 + this.acc / 3.2; /* ein Schritt Verzug, damit nie über den Kopf hinaus interpoliert wird */ }
  get lingering() { for (let i = 0; i < 64; i++) if (this.hist[i]) return true; return false; }
  clearHist() { this.hist.fill(0); this.histT.needsUpdate = true; }
  resize(w: number, h: number) { const W = Math.max(2, Math.round(w / 2)), H = Math.max(2, Math.round(h / 2)); if (this.lo) this.lo.setSize(W, H); else this.lo = new WebGLRenderTarget(W, H, { type: HalfFloatType, format: RGBAFormat, minFilter: LinearFilter, magFilter: LinearFilter, depthBuffer: false }); }
  render(P: Pipeline, src: Texture, depth: Texture, dst: WebGLRenderTarget) {
    const n = this.near, r = P.r, cam = this.g.camera; n.uDepth.value = depth; n.uInvProjRot.value = P.invProjRot; n.uNear.value = cam.near; if (!this.lo) this.resize(P.w, P.h); const lo = this.lo!;
    if (this.dust.visible || this.heat.visible || this.beam.visible) {
      n.uRes.value.set(lo.width, lo.height); r.setRenderTarget(lo); r.setClearColor(0, 0); r.clear(true, false, false); r.render(this.soft, cam);
      const U0 = (this.ups ??= new ShaderMaterial({ glslVersion: GLSL3, vertexShader: FS_VERT.replace('varying', 'out'), fragmentShader: UPS, uniforms: { uSrc: { value: null }, uLo: { value: null }, uDepth: { value: null }, uLoS: { value: new Vector2() } }, depthTest: false, depthWrite: false, blending: NoBlending })).uniforms; U0.uSrc.value = src; U0.uLo.value = lo.texture; U0.uDepth.value = depth; U0.uLoS.value.set(lo.width, lo.height); P.draw(this.ups, dst);
    } else P.copy(src, dst);
    if (this.ex.visible || this.grains.visible) { n.uRes.value.set(P.w, P.h); r.setRenderTarget(dst); r.render(this.scene, cam); }
  }
}
