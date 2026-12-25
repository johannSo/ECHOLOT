import { CustomBlending, DoubleSide, GLSL3, InstancedBufferAttribute, InstancedBufferGeometry, BufferAttribute, Mesh, NoBlending, OneFactor, OneMinusSrcAlphaFactor, Scene, ShaderMaterial, Texture, Vector2, Vector3, Vector4, WebGLRenderTarget } from 'three';
import type { Game } from '../core/game'; import { warmPass, warmScene } from './warm';
import { DEPTH_GLSL, type Pipeline, type ScreenPass } from './pipeline';
import { FS_VERT, NOISE_GLSL, U } from './shared';

/** Böenfront (Titan) als Lage im Raum: Band senkrecht zur Windrichtung. Gemeinsame Uniforms, damit auch das Methanmeer (sites/ligeia.ts) die Wand spiegelt und erst hinter der Front rau wird. */
export const SQ = {
  /** Windrichtung (waagerecht, Szenenachsen) */ uSqW: { value: new Vector3(1, 0, 0) }, /** quer dazu */ uSqX: { value: new Vector3(0, 0, 1) },
  /** Front vor der Kamera in Windrichtung (m, negativ = Kamera steht schon im Sturm), Kamerahöhe über dem Methan, Stärke 0…1 (0 = nichts), Tiefe des Bandes (m) */ uSqA: { value: new Vector4(1e4, 2, 0, 264) },
  /** mittlere Leuchtdichte im Dunst */ uSqC: { value: new Vector3() }, /** Zeit im Sturm (steht in der Pause), Querlage der Kamera (m) */ uSqT: { value: new Vector4() }, /** Richtung zur Sonne entlang uSqW und uSqX: der Dunst in der Ferne ist auf ihrer Seite hell, gegenüber dunkler */ uSqS: { value: new Vector2() },
};
/** Braucht vn2 (NOISE_GLSL) und uUp. squall(): Strahl ab ro (relativ zur Kamera), Ergebnis = Eigenlicht (mit Deckung malgenommen), Deckung */
export const SQUALL_GLSL = /* glsl */ `uniform vec3 uSqW,uSqX,uSqC; uniform vec4 uSqA,uSqT; uniform vec2 uSqS;
float sqF(float q){ return q<=0.?0.:q<24.?q*q/48.:q-12.; }
float sqSide(vec3 p){ return uSqA.x+dot(p,uSqW); }
vec4 squall(vec3 ro, vec3 rd, float tS){
 float w=dot(rd,uSqW), y=dot(rd,uUp), x=dot(rd,uSqX), s=sqSide(ro), h=max(.3,uSqA.y+dot(ro,uUp)), X=dot(ro,uSqX)+uSqT.y, L=uSqA.w, tt=uSqT.x; float iw=1./(abs(w)<1e-3?(w<0.?-1e-3:1e-3):w); vec4 A=vec4(0.); float P=1.;
 // gleichmäßiger Regendunst im Band, oben offen: Weglänge genau, daher ohne Körnung
 s+=16.*(vn2(vec2((X+x*clamp(-s*iw,0.,700.))*.045,tt*.35))-.5); float ta=-s*iw, tb=(-L-s)*iw, t0=max(0.,min(ta,tb)), t1=min(tS,max(ta,tb)); if(y>0.) t1=min(t1,190./max(y,1e-4)); if(y<0.) t1=min(t1,(h+3.)/-y); float len=max(0.,t1-t0), far=exp(-t0/3400.);
 float q0=-s-w*t0, od=abs(w)>.02?abs(sqF(q0-w*len)-sqF(q0))/abs(w):len*clamp(q0/24.,0.,1.); // Kante zerlappt, Dichte wächst über 24 m
 float side=smoothstep(5200.,900.,abs(x)*t0), he=h+y*t0, top=150.+70.*vn2(vec2((X+x*t0)*.0052,4.1)), hm=h+y*(t0+.35*len), a=(1.-exp(-od*(.0175+.009*exp(-max(hm,0.)/18.))))*side*(t0>1.?smoothstep(top,top-75.,he):1.); /* endet seitlich und oben zerfasert; von außen dünner, damit die Schauer Gestalt behalten */ a*=1.-.4*smoothstep(0.,90.,t0); /* Ferne nimmt Kontrast, nicht Deckung */ vec3 c=uSqC*mix(1.02+.5*(w*uSqS.x+x*uSqS.y),mix(.13,.70,smoothstep(0.,170.,hm)),far); A+=vec4(c,1.)*a; P*=1.-a;
 // Regenschleier: vier senkrechte Ebenen hintereinander, die vorderste mit der wirbelnden Gischtkante
 for(int i=0;i<4;i++){ float sp=i==0?-3.:i==1?-34.:i==2?-88.:-176., t=(sp-s)*iw; if(t<=0.||t>=tS*1.02) continue; float H=h+y*t, l=X+x*t, k=float(i)*17.3; if(H<-4.||H>1500.) continue;
  float near=smoothstep(5200.,900.,abs(x)*t)*smoothstep(4.,60.,t)*exp(-t/3400.)*smoothstep(tS*1.02,tS*.97,t); float n=vn2(vec2((l+H*.16)*.017+k,H*.0021+tt*.05))*.65+vn2(vec2((l+H*.16)*.071-k,H*.006+tt*.21))*.35;
  float q=.66*smoothstep(.30,.80,n)*smoothstep(230.,90.,H); vec3 cc=uSqC*mix(.13,.34,smoothstep(0.,180.,H));
  if(i==0){ float hn=7.+17.*vn2(vec2(l*.019,tt*.33))+8.*vn2(vec2(l*.083+tt*.4,tt*.6)), e=smoothstep(hn,hn*.25,H)*(.62+.38*vn2(vec2(l*.16-tt*.7,H*.22-tt*.9))); q=max(q,.9*e); cc=mix(cc,uSqC*(.24+.62*smoothstep(0.,hn,H)),e*.85); }
  if(i==1){ float b=vn2(vec2(l*.0061+3.,1.7))*60., m=smoothstep(80.+b,150.+b,H)*exp(-max(H-150.,0.)/(110.+b)); q=max(q,.72*m); cc=mix(cc,uSqC*mix(.30,.75,smoothstep(120.,420.,H)),m); }
  q*=near; A+=vec4(cc,1.)*q; P*=1.-q; }
 // Böenkragen: tiefe dunkle Wolkenrolle, die der Front vorausläuft; von unten gesehen eine Decke mit ausgefranster Kante
 { float t=(74.-s)*iw; if(t>0.&&t<tS){ float H=h+y*t, l=X+x*t, b=34.*vn2(vec2(l*.0062,2.3))+12.*vn2(vec2(l*.033,tt*.06)), lum=vn2(vec2(l*.017+tt*.02,H*.04-tt*.07)); float q=smoothstep(82.+b,98.+b,H)*smoothstep(200.+b,125.+b,H)*(.6+.4*lum)*smoothstep(10.,110.,t)*smoothstep(5200.,900.,abs(x)*t)*exp(-t/3400.)*.92; A+=vec4(uSqC*(mix(.12,.60,smoothstep(88.+b,190.+b,H))+.20*(lum-.5)),1.)*q; P*=1.-q; } }
 if(y>.004){ float t=(118.-h)/y; if(t>0.&&t<tS){ float sd=s+w*t, l=X+x*t, e=74.+46.*(vn2(vec2(l*.0062,2.3))-.5)+24.*(vn2(vec2(l*.03,sd*.03))-.5), n=smoothstep(.22,.80,vn2(vec2(l*.008+7.+sd*.004,sd*.024-tt*.07))*.62+vn2(vec2(l*.029,sd*.066-tt*.17))*.38); float q=smoothstep(e,e-52.,sd)*smoothstep(-L-190.,-L+10.,sd)*(.52+.42*n)*exp(-t/2600.); A+=vec4(uSqC*mix(.07,.52,n),1.)*q; P*=1.-q; } }
 float o=(1.-P)*uSqA.z; return vec4(A.rgb/max(A.a,1e-4)*o,o); }`;
const FRAG = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc; uniform vec3 uUp; ${NOISE_GLSL}${DEPTH_GLSL}${SQUALL_GLSL}
void main(){ vec3 c=texture(uSrc,vUv).rgb, rd=rayDir(vUv); float d=sceneDist(vUv,rd); vec4 q=squall(vec3(0.),rd,d);
 // Gischtfahnen: Schleier, die dicht über dem Boden mit dem Wind ziehen
 float g=uSqT.z; if(g>.01&&d<140.){ vec3 p=rd*d; float u=dot(p,uSqW)+uSqT.w, l=dot(p,uSqX)+uSqT.y; l+=1.1*vn2(vec2(u*.13,l*.3)); float n=(vn2(vec2(u*.21,l*1.9))*.45+vn2(vec2(u*.55+9.,l*5.3))*.33+vn2(vec2(u*1.7,l*11.))*.22*smoothstep(30.,8.,d))*(.55+.75*vn2(vec2(u*.07,l*.12+3.))); float a=g*.42*smoothstep(.30,.86,n)*smoothstep(1.2,4.,d)*smoothstep(140.,45.,d)*smoothstep(-.35,-.75,dot(p,uUp)); c=mix(c,uSqC*.8,a); }
 c=mix(c,min(c,uSqC*5.),q.a); /* Sonnenglitzern jenseits der Wand sticht sonst durch */ o=vec4(c*(1.-q.a)+q.rgb,1.); }`;
/* Methantropfen: bis 1 cm groß, fallen in Titans Luft nur 1,6 m/s, der Wind treibt sie fast waagerecht. Kasten um die Kamera mit Umlauf, ein Aufruf; Tiefe prüft der Fragmentteil selbst, weil nach dem Dunst gezeichnet wird */
const DROP_V = /* glsl */ `in vec4 aR; out vec2 vQ; out float vA,vD; uniform vec3 uOff,uVel; uniform vec4 uB; uniform vec2 uPx; void main(){ vec3 p=(fract(aR.xyz-uOff)-.5)*uB.x; float d=length(p), sz=(.0032+.0040*aR.w*aR.w)*2., on=smoothstep(0.,.12,uB.y-fract(aR.w*7.31+aR.x*3.7)); vec3 v=uVel*uB.z; float l=length(v); vec3 ax=l>1e-5?v/l:vec3(0.,1.,0.), sd=normalize(cross(ax,p)+1e-6); float wd=max(sz,d*uPx.x); vQ=position.xy; vD=d; vA=on*smoothstep(uB.x*.5,uB.x*.36,d)*smoothstep(.35,.9,d)*min(1.,sz/wd)*sqrt(sz/(sz+.5*l)); p+=sd*position.x*wd*.5+ax*position.y*(l+wd)*.5; gl_Position=projectionMatrix*viewMatrix*vec4(p,1.); }`;
const DROP_F = /* glsl */ `precision highp float; in vec2 vQ; in float vA,vD; out vec4 o; uniform vec2 uPx; uniform vec4 uRes; ${DEPTH_GLSL} uniform vec3 uSqC; void main(){ vec2 uv=gl_FragCoord.xy*uRes.xy; float r=dot(vQ,vQ); if(r>1.) discard; if(sceneDist(uv,rayDir(uv))<vD) discard; /* Kugellinse: Himmel steht unten im Tropfen, der Rand ist dunkel */ float k=mix(.35,1.75,smoothstep(.8,.0,r)); float a=vA*smoothstep(1.,.55,r); o=vec4(uSqC*k*a,a*.85); }`;

/** Zeichnet Front, Dunst, Gischt und Regen. Steht still und kostet nichts, solange `on` falsch ist. */
export class Squall implements ScreenPass {
  order = 9; enabled = false; /** Front bis zur Mitte (m), Stärke, Regen, Gischt, Wind am Boden (m/s) */ front = 900; k = 0; rain = 0; spray = 0; wind = 0; length = 264;
  /** Verdunklung am Ort der Kamera 0…1 */ dark = 0; private m: ShaderMaterial | null = null; private dm: ShaderMaterial | null = null; private rs = new Scene(); private drift = new Vector3(); private vel = new Vector3(); private last = new Vector3(); private has = false; private run = 0;
  constructor(private g: Game, private n = 3200) { }
  /** mid = Mitte (Mast), w = Windrichtung; beides wahr. seaR = Radius der Methanfläche */
  update(mid: Vector3, w: Vector3, seaR: number, dt: number) {
    const cam = this.g.world.camera, up = U.uUp.value, a = SQ.uSqA.value, t = SQ.uSqT.value, C = SQ.uSqC.value, sky = U.uAmbSky.value, sun = U.uSunColor.value; _d.copy(cam).sub(mid); SQ.uSqW.value.copy(w).addScaledVector(up, -w.dot(up)).normalize(); SQ.uSqX.value.crossVectors(up, SQ.uSqW.value); SQ.uSqS.value.set(U.uSunDir.value.dot(SQ.uSqW.value), U.uSunDir.value.dot(SQ.uSqX.value));
    const s = _d.dot(SQ.uSqW.value) + this.front; a.set(s, Math.max(0.5, cam.length() - seaR), this.k, this.length); this.run += this.wind * dt; t.set(t.x + dt, _d.dot(SQ.uSqX.value), this.spray * this.k, _d.dot(SQ.uSqW.value) - this.run);
    const e = Math.max(0, up.dot(U.uSunDir.value)); C.set(sky.r + sun.r * e * 0.6, sky.g + sun.g * e * 0.6, sky.b + sun.b * e * 0.6).multiplyScalar(0.24); C.y *= 0.76; C.z *= 0.47;
    const S = (x: number, y: number, v: number) => { const q = Math.min(1, Math.max(0, (v - x) / (y - x))); return q * q * (3 - 2 * q); }; this.dark = (0.6 * S(560, 90, s) + 0.4 * S(130, -30, s)) * S(-this.length - 25, -this.length + 90, s) * this.k; this.enabled = this.k > 0.002;
    // Regen: Fallgeschwindigkeit 1,6 m/s, Wind; Striche entstehen aus der Bewegung gegen die Kamera
    if (this.has && dt > 1e-5) this.vel.copy(cam).sub(this.last).divideScalar(-dt); else this.vel.set(0, 0, 0); if (this.vel.lengthSq() > 900) this.vel.set(0, 0, 0); this.last.copy(cam); this.has = true; _v.copy(w).multiplyScalar(this.wind).addScaledVector(up, -1.6); this.drift.addScaledVector(_v, dt); this.vel.add(_v);
  }
  private build(p: Pipeline) {
    this.m = new ShaderMaterial({ glslVersion: GLSL3, vertexShader: FS_VERT.replace('varying', 'out'), fragmentShader: FRAG, depthTest: false, depthWrite: false, blending: NoBlending, uniforms: { ...SQ, uUp: U.uUp, uSrc: { value: null }, uDepth: { value: null }, uInvProjRot: { value: p.invProjRot }, uNear: { value: 0.05 } } });
    const G = new InstancedBufferGeometry(), R = new Float32Array(this.n * 4); let q = 4711; for (let i = 0; i < R.length; i++) R[i] = (q = (q * 48271) % 2147483647) / 2147483647; G.setAttribute('position', new BufferAttribute(new Float32Array([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0]), 3)); G.setIndex([0, 1, 2, 0, 2, 3]); G.setAttribute('aR', new InstancedBufferAttribute(R, 4)); G.instanceCount = this.n;
      this.dm = new ShaderMaterial({ glslVersion: GLSL3, vertexShader: DROP_V, fragmentShader: DROP_F, side: DoubleSide, forceSinglePass: true, depthTest: false, depthWrite: false, transparent: true, blending: CustomBlending, blendSrc: OneFactor, blendDst: OneMinusSrcAlphaFactor, uniforms: { uOff: { value: new Vector3() }, uVel: { value: this.vel }, uB: { value: new Vector4(15, 0, 1 / 110, 0) }, uPx: { value: new Vector2() }, uRes: { value: new Vector4() }, uSqC: SQ.uSqC, uDepth: { value: null }, uInvProjRot: { value: p.invProjRot }, uNear: { value: 0.05 } } }); const o = new Mesh(G, this.dm); o.frustumCulled = false; this.rs.add(o); return this.m;
  }
  /** vor dem Sturm: beide Programme schon übersetzen */
  warm(p: Pipeline) { if (this.m) return; warmPass(this.g, this.build(p)); warmScene(this.g, this.rs); }
  render(p: Pipeline, src: Texture, depth: Texture, dst: WebGLRenderTarget) {
    const g = this.g, m = this.m ?? this.build(p);
    m.uniforms.uSrc.value = src; m.uniforms.uDepth.value = depth; m.uniforms.uNear.value = g.camera.near; p.draw(m, dst); if (this.rain * this.k < 0.004) return;
    const u = this.dm!.uniforms, B = u.uB.value.x, f = (x: number) => { const y = x / B; return y - Math.floor(y); }, c = g.world.camera; u.uOff.value.set(f(c.x - this.drift.x), f(c.y - this.drift.y), f(c.z - this.drift.z)); u.uB.value.y = this.rain * this.k; u.uPx.value.x = (1.6 * Math.tan((g.camera.fov * Math.PI) / 360) * 2) / p.h; u.uRes.value.set(1 / p.w, 1 / p.h, 0, 0); u.uDepth.value = depth; u.uNear.value = g.camera.near;
    p.r.setRenderTarget(dst); p.r.render(this.rs, g.camera);
  }
  /** Ruhe; Netz und Programme bleiben für den nächsten Sturm */
  reset() { this.enabled = false; this.k = 0; SQ.uSqA.value.z = 0; SQ.uSqT.value.set(0, 0, 0, 0); this.run = 0; this.has = false; this.drift.set(0, 0, 0); }
}
const _d = new Vector3(), _v = new Vector3();
