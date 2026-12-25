import { BufferAttribute, BufferGeometry, Color, DataTexture, FloatType, Mesh, NearestFilter, NormalBlending, Points, Quaternion, RedFormat, ShaderMaterial, Vector3 } from 'three';
import type { Game } from '../core/game'; import { warm } from './warm';
import { LAMP_GLSL, NOISE_GLSL, U } from './shared';
import { LOOKS } from '../world/looks';
import { eastNorth, lookQuat } from '../core/math';

/** Höhenraster unter dem Ring (Richtungen × Halbmesser), Reichweite (m) */ const NA = 48, NR = 14, RM = 11.5, SEG = 168, RING = 1300, BLOW = 130, GRAINS = RING + 4 * BLOW, END = 10;
/** Schalen des Staubwalls: Abstand hinter der Front (m), Höhe (m), Dichte */ const SHELL: [number, number, number][] = [[0, 0.15, 0.6], [0.05, 0.19, 0.9], [0.12, 0.2, 0.85], [0.2, 0.185, 0.65], [0.3, 0.16, 0.42], [0.42, 0.12, 0.22]];
/** Bodenstreifen: Abstand hinter der Front (negativ = davor) */ const BAND = [-0.3, -0.06, 0.15, 0.45, 0.9, 1.7, 3.4], /** Schatten des Walls, liegender Staubschleier */ SHADE = [0, 0.34, 0.42, 0.34, 0.13, 0.04, 0], VEIL = [0, 0.05, 0.3, 0.62, 0.5, 0.25, 0];
const HGT = /* glsl */ `uniform sampler2D uH; float ground(float a01, float r){ float x=fract(a01)*${NA}., y=clamp(r/${RM.toFixed(1)}*${NR - 1}.,0.,${NR - 1}.-.001); ivec2 i=ivec2(floor(x),floor(y)); vec2 f=vec2(fract(x),fract(y)); ivec2 j=ivec2((i.x+1)%${NA},min(i.y+1,${NR - 1})); i.x=i.x%${NA};
 return mix(mix(texelFetch(uH,i,0).r,texelFetch(uH,ivec2(j.x,i.y),0).r,f.x),mix(texelFetch(uH,ivec2(i.x,j.y),0).r,texelFetch(uH,j,0).r,f.x),f.y); }`;
const LIGHT = /* glsl */ `uniform vec3 uSunDir,uSunColor,uAmbSky,uAmbGround,uCol; uniform float uLit; ${LAMP_GLSL}
vec3 dust(vec3 rel){ vec3 V=normalize(-rel); float c=dot(-V,uSunDir); float ph=.6+.9*pow(.5+.5*c,5.)+.25*pow(.5-.5*c,3.); vec3 E=uSunColor*(ph*uLit*.55)+uAmbSky+uAmbGround*.5; for(int i=0;i<2;i++){ vec3 l; E+=lampIrradiance(i,rel,l)*.6; } return uCol*E/3.14159; }`;
/* Wall: dichte, knöchelhohe Schalen, die mit der Front laufen. Streifen: der Wall verschattet den Boden dahinter, dadurch liest sich der Ring auch auf hellem Grund */
const SV = /* glsl */ `attribute vec4 aS; /*Abstand hinter der Front, Höhe, Dichte, 0 = Streifen 1 = Wall*/ uniform float uR,uFall; varying vec4 vP; varying vec3 vC; varying vec2 vR; varying float vE; ${HGT}${NOISE_GLSL}${LIGHT}
void main(){ float a=position.x, th=a*6.28318531, sh=aS.w>.5?aS.x*clamp(uR/5.,.2,1.):aS.x, ph=aS.x*41., r=max(.02,uR-sh-(aS.w>.5?clamp(uR/5.,.25,1.)*(.05*sin(th*9.+uR*2.+ph)+.03*sin(th*23.-uR+ph*1.7)):0.)); float n=vn2(vec2(a*64.,uR*.55+aS.x*3.)); if(a>=.99999) n=vn2(vec2(0.,uR*.55+aS.x*3.));
 float h=aS.w>.5?aS.y*(.62+.62*n)*position.y*uFall:.012; vec3 p=vec3(cos(th)*r,ground(a,r)+h-(aS.w>.5?.02:0.),-sin(th)*r); vec4 w=modelMatrix*vec4(p,1.); vP=vec4(th*max(uR,1.),position.y,aS.z*step(aS.x+.03,uR),aS.w); vC=dust(w.xyz); vR=vec2(aS.y*step(aS.x+.03,uR),r); /* Schalen, die man von der Kante sieht, würden sich zu Glaskanten stapeln */ vec3 N=normalize(mat3(modelMatrix)*vec3(cos(th),0.,-sin(th))); vE=smoothstep(.02,.5,abs(dot(N,normalize(w.xyz)))); gl_Position=projectionMatrix*viewMatrix*w; float d=length(w.xyz); gl_Position.z*=d/(d-min(d*.5,(aS.w>.5?.0:.03)+.006*d)); }`;
const SF = /* glsl */ `varying vec4 vP; varying vec3 vC; varying vec2 vR; varying float vE; uniform float uK,uR; ${NOISE_GLSL}
void main(){ float a; if(vP.w>.5){ float n=vn2(vec2(vP.x*5.,uR*1.7+vP.y*1.3))*.6+vn2(vec2(vP.x*17.,uR*4.+vP.y*3.))*.4; float v=vP.y; a=vP.z*uK*smoothstep(1.,.25,v+(n-.5)*.7)*smoothstep(0.,.22,v)*(.45+1.1*n)*mix(.12,1.,vE); } else { /* Schleier in Streifen nach außen, darunter der Schatten des Walls */ float th=vP.x/max(uR,1.), n=vn2(vec2(th*19.,vR.y*.9))*.55+vn2(vec2(th*61.,vR.y*2.1))*.45; float f=vR.x*uK*smoothstep(.36,.78,n)*.8, s=vP.z*uK*(.75+.5*n); a=f+s*(1.-f); if(a<.004) discard; gl_FragColor=vec4(vC*(f/a),min(a,.96)); return; } if(a<.004) discard; gl_FragColor=vec4(vC,min(a,.96)); }`;
/* Körner: jedes fliegt eine Wurfparabel, die beginnt, wenn die Front darunter durchläuft. Alles folgt aus der Zeit, nichts wird je Bild geschrieben */
const GV = /* glsl */ `attribute vec4 aQ; attribute float aK; uniform float uT,uGrav,uPx,uAir,uV; uniform float uB[5]; varying vec4 vC; varying float vS; ${HGT}${LIGHT}
void main(){ vec4 q=aQ; vec3 z=fract(vec3(q.x*91.7+q.y*13.1,q.z*57.3+q.w*7.7,q.y*43.9+q.w*29.3)); float r0,t0,vr,ap,sz=.004+.016*z.x*z.x, al=.85; gl_Position=vec4(2.,2.,-1.,1.); gl_PointSize=0.; vC=vec4(0.); vS=0.;
 if(aK<.5){ r0=.25+${(END - 0.25).toFixed(2)}*sqrt(q.y); t0=uB[0]+r0/uV; vr=.6+3.6*q.z*q.z; ap=.03+.17*q.w; } else { float st=aK>3.5?1.:0.; r0=st>.5?.5+.7*q.y:.10+.16*q.y; t0=uB[int(aK+.5)]; vr=st>.5?.3+.9*q.z:.35+1.9*q.z; ap=(.04+.30*q.w*q.w)*(st>.5?.5:aK>2.5?1.25:.8); }
 float vz=sqrt(2.*uGrav*ap), t=uT-t0, L=2.*vz/uGrav; bool haze=uAir>0.&&z.z<.22; if(haze){ L=1.1+1.3*z.y; sz=.05+.07*z.x; al=.10; } if(t<0.||t>L) return; float k=t/L, r, h; if(haze){ float e=(1.-exp(-3.5*t))/3.5; r=r0+vr*e; h=.03+min(ap,.14)*(1.-exp(-5.*t))*(1.-.6*k); sz*=1.+2.2*t; al*=smoothstep(0.,.12,k)*(1.-k)*(1.-k); } else { r=r0+vr*t*(uAir>0.?1.-.25*k:1.); h=vz*t-.5*uGrav*t*t; al*=1.-smoothstep(.88,1.,k); }
 float a=q.x+(z.y-.5)*.02; vec4 w=modelMatrix*vec4(cos(a*6.28318531)*r,ground(a,r)+h,-sin(a*6.28318531)*r,1.); float d=max(.15,length(w.xyz)), px=sz*uPx/d; if(px<1.5){ al*=px*px/2.25; px=1.5; } gl_PointSize=min(px,160.); vS=haze?1.:0.; vC=vec4(dust(w.xyz),al*(haze?smoothstep(.6,2.2,d):smoothstep(.12,.5,d))); gl_Position=projectionMatrix*viewMatrix*w; }`;
const GF = /* glsl */ `varying vec4 vC; varying float vS; void main(){ vec2 p=gl_PointCoord*2.-1.; float r=dot(p,p); if(r>1.) discard; float a=vC.a*mix(1.,(1.-r)*(1.-r),vS); if(a<.002) discard; gl_FragColor=vec4(vC.rgb,a); }`;

/** Staub unter dem Hammer: drei Schläge und der flache Ring, der über den Boden läuft. Zwei Zeichenaufrufe, nur solange etwas fliegt */
export class DustRing {
  private wall: Mesh | null = null; private grains!: Points; private readonly h = new Float32Array(NA * NR); private tex!: DataTexture; private readonly at = new Vector3(1e99, 0, 0); private readonly q = new Quaternion(); private fill = NA * NR; private time = 100; private ring = -100; private last = -100; private readonly b = [-100, -100, -100, -100, -100]; private u: any; private body = '';
  constructor(private g: Game, /** Tempo der Front (m/s) */ private v = 9) { }
  private build() {
    const P: number[] = [], S: number[] = [], I: number[] = []; for (const s of BAND) for (let i = 0; i <= SEG; i++) { const b = BAND.indexOf(s); P.push(i / SEG, 0, 0); S.push(s, VEIL[b], SHADE[b], 0); } for (let j = 0; j + 1 < BAND.length; j++) for (let i = 0; i < SEG; i++) { const a = j * (SEG + 1) + i, c = a + SEG + 1; I.push(a, c, a + 1, a + 1, c, c + 1); }
    for (const [s, h, d] of [...SHELL].reverse()) { const o = P.length / 3; for (let k = 0; k < 2; k++) for (let i = 0; i <= SEG; i++) { P.push(i / SEG, k, 0); S.push(s, h, d, 1); } for (let i = 0; i < SEG; i++) { const a = o + i, c = a + SEG + 1; I.push(a, c, a + 1, a + 1, c, c + 1); } }
    const geo = new BufferGeometry(); geo.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); geo.setAttribute('aS', new BufferAttribute(new Float32Array(S), 4)); geo.setIndex(I);
    this.tex = new DataTexture(this.h, NA, NR, RedFormat, FloatType); this.tex.minFilter = this.tex.magFilter = NearestFilter; this.tex.needsUpdate = true;
    const u = (this.u = { ...U, uH: { value: this.tex }, uR: { value: 0 }, uFall: { value: 1 }, uK: { value: 1 }, uCol: { value: new Color() }, uLit: { value: 1 }, uT: { value: 0 }, uGrav: { value: 1.6 }, uPx: { value: 800 }, uAir: { value: 0 }, uV: { value: this.v }, uB: { value: this.b } });
    const mk = (vertexShader: string, fragmentShader: string) => new ShaderMaterial({ uniforms: u, vertexShader, fragmentShader, transparent: true, depthWrite: false, blending: NormalBlending, side: 2, forceSinglePass: true }); this.wall = new Mesh(geo, mk(SV, SF)); this.wall.renderOrder = 28; this.wall.name = 'staubring';
    const Q = new Float32Array(GRAINS * 4), K = new Float32Array(GRAINS); let s = 4711; const r = () => ((s = (s * 16807) % 2147483647) / 2147483647); for (let i = 0; i < GRAINS; i++) { for (let k = 0; k < 4; k++) Q[i * 4 + k] = r(); K[i] = i < RING ? 0 : 1 + Math.floor((i - RING) / BLOW); }
    const gg = new BufferGeometry(); gg.setAttribute('position', new BufferAttribute(new Float32Array(GRAINS * 3), 3)); gg.setAttribute('aQ', new BufferAttribute(Q, 4)); gg.setAttribute('aK', new BufferAttribute(K, 1)); this.grains = new Points(gg, mk(GV, GF)); this.grains.renderOrder = 30; this.grains.name = 'staubkorn';
    for (const m of [this.wall, this.grains]) { m.frustumCulled = false; m.visible = false; this.g.scene.add(m); }
  }
  /** Maschine steht da: Netz und Programm schon bereitlegen */ warm() { if (this.wall) return; this.build(); warm(this.g, this.wall!, this.grains); }
  /** Boden unter der Maschine abtasten; verteilt sich auf die Bilder der Ankerphase */
  prepare(p: Vector3) { if (this.at.distanceToSquared(p) < 1e-4 && this.body === this.g.world.ref.id) return; this.at.copy(p); this.body = this.g.world.ref.id; this.fill = 0; this.b.fill(-100); this.ring = this.last = -100; }
  private sample(n: number) {
    const t = this.g.terrain; if (!t || this.fill >= NA * NR) return; const l = this.at.length(), up = _u.copy(this.at).divideScalar(l), { east, north } = eastNorth(up, _e, _n); for (; n > 0 && this.fill < NA * NR; n--, this.fill++) { const i = this.fill % NA, j = Math.floor(this.fill / NA), a = (i / NA) * 6.283185307, r = (j / (NR - 1)) * RM; _p.copy(this.at).addScaledVector(east, Math.cos(a) * r).addScaledVector(north, Math.sin(a) * r); _p.setLength(t.R + t.heightAt(_p)); this.h[this.fill] = _p.sub(this.at).dot(up); }
    if (this.fill >= NA * NR && this.tex) this.tex.needsUpdate = true;
  }
  /** Schlag n (1…3), 4 = Rumpf sackt ab */ blow(p: Vector3, n: number) { this.prepare(p); this.b[n] = this.last = this.time; }
  launch(p: Vector3) { this.prepare(p); this.ring = this.b[0] = this.last = this.time; }
  late(dt: number, grav: number) {
    this.time += dt; const age = this.time - this.last, on = age < 2.6 && this.body === this.g.world.ref.id && !!this.g.terrain; if (this.fill < NA * NR && this.g.terrain) this.sample(on ? 1e9 : 70); if (!on) { if (this.wall) this.wall.visible = this.grains.visible = false; return; }
    if (!this.wall) this.build(); const g = this.g, u = this.u, b = g.world.ref, k = LOOKS[b.style ?? 'ice'] ?? LOOKS.ice, r = (this.time - this.ring) * this.v; if (this.at.lengthSq() < 1e30) { const up = _u.copy(this.at).normalize(), { east, north } = eastNorth(up, _e, _n); void east; lookQuat(north, up, this.q); /* x Ost, y oben, z Süd */ }
    for (const m of [this.wall!, this.grains]) { m.quaternion.copy(this.q); g.world.place(m, this.at); } (u.uCol.value as Color).setRGB(...k.tint).multiplyScalar(k.tint[0] < 0.2 ? 4.6 : k.tint[0] < 0.4 ? 2.4 : 1.5); u.uLit.value = g.terrain!.sunLit?.(this.at) ?? 1; u.uT.value = this.time; u.uGrav.value = grav; u.uAir.value = b.atmo && b.atmo.p0 > 50 ? 1 : 0; u.uPx.value = g.pipeline.h / (2 * Math.tan((g.view.fov * Math.PI) / 360));
    const end = Math.max(0, r - END) / this.v; this.wall!.visible = this.ring > -50 && end < 0.4; u.uR.value = Math.min(r, END + 0.25); u.uFall.value = Math.max(0, 1 - end * end * 9); u.uK.value = Math.min(1, r / 0.6) * (1 - Math.min(1, end / 0.35)) * (1.05 - 0.03 * Math.min(r, END)); this.grains.visible = true;
  }
  dispose() { if (!this.wall) return; for (const m of [this.wall, this.grains]) { this.g.scene.remove(m); m.geometry.dispose(); (m.material as ShaderMaterial).dispose(); } this.tex.dispose(); this.wall = null; }
}
const _u = new Vector3(), _e = new Vector3(), _n = new Vector3(), _p = new Vector3();
