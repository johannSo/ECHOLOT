import { AdditiveBlending, BufferAttribute, Color, InstancedBufferAttribute, InstancedBufferGeometry, Mesh, ShaderMaterial, Vector3, Vector4 } from 'three';
import type { Game } from '../core/game'; import { warm } from './warm';
import { NOISE_GLSL } from './shared';

/** Funken je Stoß, Stöße, die sich überlagern dürfen */ const N = 44, BURST = 3, GLOW = 3;
/* Art: 0 Lichthof, 1 Strahl, 2 Funke. Alles in einem Aufruf, additiv, kamerarelative Achsen */
const V = /* glsl */ `attribute vec4 iA; attribute float iK; uniform vec3 uP[${GLOW}]; uniform vec4 uC[${GLOW}]; uniform float uS[${GLOW}]; uniform vec3 uA,uE; uniform vec4 uBeam; /*Stärke, Zeit, Ladung, Störung*/ uniform vec3 uO[${BURST}]; uniform float uT0[${BURST}]; uniform float uT,uGrav,uPix; uniform vec3 uUpA,uSpark; varying vec2 vU; varying vec4 vC; varying vec2 vQ;
void main(){ vU=position.xy; vC=vec4(0.); vQ=vec2(iK,0.); gl_Position=vec4(2.,2.,-1.,1.);
 if(iK<.5){ int i=int(iA.x+.5); if(uC[i].a<=0.) return; vec4 v=viewMatrix*vec4(uP[i],1.); if(v.z>-.05) return; float s=uS[i]; vC=uC[i]; v.xy+=position.xy*s; v.z+=min(.12,-v.z*.5); gl_Position=projectionMatrix*v; return; }
 if(iK<1.5){ if(uBeam.x<=0.) return; vec3 a=(viewMatrix*vec4(uA,1.)).xyz, b=(viewMatrix*vec4(uE,1.)).xyz; float k=(iA.x+position.y*.5+.5)/12.; vec3 p=mix(a,b,k); if(p.z>-.06) p.z=-.06; vec3 dir=normalize(b-a), sd=normalize(cross(dir,normalize(p))); float w=max(.020+.012*uBeam.z,uPix*2.2*-p.z); p+=sd*position.x*w; vU.y=k; vQ.y=length(uE-uA); vC=vec4(1.); gl_Position=projectionMatrix*vec4(p,1.); return; }
 int b=int(iA.x+.5); float t=uT-uT0[b], life=.25+.95*fract(iA.y*7.3+iA.z*3.1); if(t<0.||t>life) return; float a=iA.y*6.2831853, z=iA.z*2.-1.; vec3 d=vec3(sqrt(max(0.,1.-z*z))*vec2(cos(a),sin(a)),z); vec3 v=d*(.5+4.2*iA.w*iA.w)*(.6+.8*fract(iA.y*31.7+iA.z*17.))+uUpA*(.4+1.4*fract(iA.y*13.3)), p=uO[b]+d*.05*iA.w+v*t-uUpA*(.5*uGrav*t*t); vec3 vv=v-uUpA*uGrav*t; float len=.004+.0085*length(vv);
 vec3 q=(viewMatrix*vec4(p,1.)).xyz, vd=mat3(viewMatrix)*vv; vec3 u=normalize(vd+1e-4), sd=normalize(cross(u,normalize(q))); float w=max(.0026,uPix*.9*-q.z); q+=u*position.y*len+sd*position.x*w; float c=1.-t/life; vC=vec4(mix(vec3(1.,.20,.03),vec3(1.,.66,.30),c*c*c)*uSpark,c); gl_Position=projectionMatrix*vec4(q,1.); }`;
const F = /* glsl */ `varying vec2 vU; varying vec4 vC; varying vec2 vQ; uniform vec4 uBeam; uniform vec3 uBC; ${NOISE_GLSL}
void main(){ float x=abs(vU.x); vec3 c; if(vQ.x<.5){ float r=length(vU); if(r>1.) discard; float g=pow(1.-r,2.6)*.42+pow(max(0.,1.-r*3.),2.)*1.1; c=vC.rgb*g*vC.a; }
 else if(vQ.x<1.5){ float m=vU.y*vQ.y, core=smoothstep(.30,.0,x), halo=pow(1.-x,2.5)*.22; float run=.72+.28*sin(m*7.-uBeam.y*26.)*sin(m*2.3-uBeam.y*9.); float ends=smoothstep(0.,.02,vU.y)*mix(1.,smoothstep(1.,.96,vU.y),1.); float br=uBeam.w>0.?step(.45,vn2(vec2(m*3.+uBeam.y*31.,uBeam.y*17.)))*smoothstep(1.,.2,vU.y*1.6):1.; c=mix(uBC,vec3(1.),core*.55)*(core+halo)*run*ends*br*uBeam.x*(1.+.8*uBeam.z); }
 else { c=vC.rgb*(1.-x)*(1.-abs(vU.y))*vC.a; } gl_FragColor=vec4(c,0.); }`;

/** Leuchtendes am Schürfer in einem Zeichenaufruf: Messstrahl, Lichthof der Lampe und des Trichters, Funken */
export class Sparks {
  private mesh: Mesh | null = null; private u: any; private time = 100; private readonly o = Array.from({ length: BURST }, () => new Vector3()); private readonly t0 = [-100, -100, -100]; private next = 0; private readonly gp = Array.from({ length: GLOW }, () => new Vector3()); private readonly gc = Array.from({ length: GLOW }, () => new Vector4()); private readonly gs = [0, 0, 0]; private jam = 0; private pow = 0;
  /** Stärke des Strahls (Freunde im gemeinsamen Spiel: schwächer) */ k = 1; /** Lampenfarbe des Strahls */ readonly tint = new Color(0.32, 0.86, 1);
  constructor(private g: Game) { }
  private build() {
    const n = GLOW + 12 + N * BURST, geo = new InstancedBufferGeometry(), A = new Float32Array(n * 4), K = new Float32Array(n); let s = 991; const r = () => ((s = (s * 16807) % 2147483647) / 2147483647); for (let i = 0; i < n; i++) { const k = i < GLOW ? 0 : i < GLOW + 12 ? 1 : 2; K[i] = k; A.set(k === 0 ? [i, 0, 0, 0] : k === 1 ? [i - GLOW, 0, 0, 0] : [(i - GLOW - 12) % BURST, r(), r(), r()], i * 4); }
    geo.setAttribute('position', new BufferAttribute(new Float32Array([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0]), 3)); geo.setIndex([0, 1, 2, 0, 2, 3]); geo.setAttribute('iA', new InstancedBufferAttribute(A, 4)); geo.setAttribute('iK', new InstancedBufferAttribute(K, 1)); geo.instanceCount = n;
    this.u = { uP: { value: this.gp }, uC: { value: this.gc }, uS: { value: this.gs }, uA: { value: new Vector3() }, uE: { value: new Vector3() }, uBeam: { value: new Vector4() }, uO: { value: Array.from({ length: BURST }, () => new Vector3()) }, uT0: { value: this.t0 }, uT: { value: 0 }, uGrav: { value: 1.6 }, uPix: { value: 0.001 }, uUpA: { value: new Vector3(0, 1, 0) }, uSpark: { value: new Vector3() }, uBC: { value: this.tint } };
    this.mesh = new Mesh(geo, new ShaderMaterial({ uniforms: this.u, vertexShader: V, fragmentShader: F, transparent: true, depthWrite: false, blending: AdditiveBlending, premultipliedAlpha: true, side: 2, forceSinglePass: true })); this.mesh.frustumCulled = false; this.mesh.renderOrder = 40; this.mesh.name = 'strahl'; this.mesh.visible = false; this.g.scene.add(this.mesh);
  }
  /** Maschine steht da: Netz und Programm schon bereitlegen */ warm() { if (this.mesh) return; this.build(); warm(this.g, this.mesh!); }
  burst(p: Vector3) { const i = this.next++ % BURST; this.o[i].copy(p); this.t0[i] = this.time; }
  broke() { this.jam = 0.38; }
  /** Lichthof i (0 Lampe, 1 Trichter, 2 Scanner): wahrer Ort, Farbe, Stärke, Größe (m) */
  glow(i: number, p: Vector3, c: Color, k: number, size: number) { this.gp[i].copy(p).sub(this.g.world.camera); this.gc[i].set(c.r, c.g, c.b, k * this.g.pipeline.refLum); this.gs[i] = size; }
  clear() { for (const c of this.gc) c.w = 0; }
  /** from/to kamerarelativ bzw. wahr; on = Strahl brennt */
  late(dt: number, up: Vector3, grav: number, on: boolean, from: Vector3, to: Vector3, charge: number) {
    this.time += dt; this.jam = Math.max(0, this.jam - dt); this.pow += ((on ? 1 : 0) - this.pow) * (1 - Math.exp(-(on ? 18 : 26) * dt)); const broken = this.jam > 0, lit = this.pow > 0.02 || broken, spark = this.t0.some((t) => this.time - t < 1.3), halo = this.gc.some((c) => c.w > 0), vis = lit || spark || halo; if (!vis) { if (this.mesh) this.mesh.visible = false; return; }
    if (!this.mesh) this.build(); const u = this.u, g = this.g, L = g.pipeline.refLum; this.mesh!.visible = true; u.uA.value.copy(from); u.uE.value.copy(to).sub(g.world.camera); u.uBeam.value.set(lit ? (broken ? 2.2 * (this.jam / 0.38) : 1.7 * this.pow) * L * this.k : 0, this.time % 100, charge, broken ? 1 : 0); this.tint.setRGB(broken ? 1 : 0.32, broken ? 0.42 : 0.86, broken ? 0.14 : 1); for (let i = 0; i < BURST; i++) u.uO.value[i].copy(this.o[i]).sub(g.world.camera); u.uT.value = this.time; u.uGrav.value = grav; u.uUpA.value.copy(up); u.uSpark.value.setScalar(L * 5); u.uPix.value = (2 * Math.tan((g.view.fov * Math.PI) / 360)) / g.pipeline.h;
  }
  dispose() { if (!this.mesh) return; this.g.scene.remove(this.mesh); this.mesh.geometry.dispose(); (this.mesh.material as ShaderMaterial).dispose(); this.mesh = null; }
}
