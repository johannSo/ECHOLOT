import { BufferAttribute, CustomBlending, DstColorFactor, DynamicDrawUsage, InstancedBufferAttribute, InstancedBufferGeometry, Mesh, ShaderMaterial, Vector3, ZeroFactor } from 'three';
import type { Game } from '../core/game'; import { warm } from './warm';
import { NOISE_GLSL, U } from './shared';

const MAX = 360, LEN = 0.16, W = 0.17;
const V = /* glsl */ `attribute vec3 iP,iD,iN; attribute vec2 iS; /*Weg, Stärke*/ varying vec2 vU; varying float vS; varying vec3 vR,vT,vB,vN; void main(){ vN=normalize(iN); vB=normalize(iD-vN*dot(iD,vN)); vT=cross(vB,vN); vU=vec2(position.x,iS.x+position.y*${(LEN / 2).toFixed(3)}); vS=iS.y; vec4 w=modelMatrix*vec4(iP+vT*position.x*${(W / 2 + 0.03).toFixed(3)}+vB*position.y*${(LEN / 2 + 0.004).toFixed(3)}+vN*.004,1.); vR=w.xyz; gl_Position=projectionMatrix*viewMatrix*w; float d=length(vR); gl_Position.z*=d/(d-min(d*.5,.03+.006*d)); }`;
/* Mal-Abzug wie die Stiefelspuren: verdichteter Boden, Stollen quer zur Fahrt als Relief gegen die Sonne */
const F = /* glsl */ `varying vec2 vU; varying float vS; varying vec3 vR,vT,vB,vN; uniform vec3 uSunDir,uSunColor,uAmbSky,uAmbGround; ${NOISE_GLSL}
void main(){ float x=abs(vU.x)*1.35, e=vn2(vec2(vU.y*9.,vU.x*3.+7.))*.22, in_=smoothstep(1.02+e*.5,.86+e*.4,x), rim=smoothstep(1.34,1.1,x)*(1.-in_); if(in_+rim<.01) discard; float p=vU.y/.052+abs(vU.x)*.9, f=fract(p), far=smoothstep(16.,5.,length(vR)); float s=(smoothstep(0.,.14,f)-smoothstep(.55,.7,f)), ds=(f<.2?-1.:f>.5&&f<.72?1.:0.)*.55*in_*far; float sd=sign(vU.x)*rim*.5; vec3 N=normalize(vN+vB*ds+vT*sd);
 vec3 S=uSunColor/3.14159, a=(uAmbSky+uAmbGround*.3)*.8; float g=max(dot(vN,uSunDir),0.); vec3 q=S*max(dot(N,uSunDir),0.)+a*(.72+.28*s), b=S*g+a; vec3 r=(q+1e-7)/(b+1e-7)*mix(1.,mix(.80,.70+.12*s,far),in_); gl_FragColor=vec4(mix(vec3(1.),clamp(r,0.,1.9),vS*(in_+rim*.8)),1.); }`;
/** Radspuren: ein Ringpuffer für alle Maschinen, ein Zeichenaufruf */
export class Tracks {
  private mesh: Mesh | null = null; private geo!: InstancedBufferGeometry; private A: InstancedBufferAttribute[] = []; private n = 0; private head = 0; private readonly at = new Vector3(); private body = '';
  constructor(private g: Game) { }
  private build() {
    const q = (this.geo = new InstancedBufferGeometry()); q.setAttribute('position', new BufferAttribute(new Float32Array([-1, -1, 0, 1, -1, 0, 1, 1, 0, -1, 1, 0]), 3)); q.setIndex([0, 1, 2, 0, 2, 3]); this.A = [['iP', 3], ['iD', 3], ['iN', 3], ['iS', 2]].map(([k, s]) => { const a = new InstancedBufferAttribute(new Float32Array(MAX * (s as number)), s as number); a.setUsage(DynamicDrawUsage); q.setAttribute(k as string, a); return a; });
    this.mesh = new Mesh(q, new ShaderMaterial({ uniforms: { ...U }, vertexShader: V, fragmentShader: F, transparent: true, depthWrite: false, blending: CustomBlending, blendSrc: DstColorFactor, blendDst: ZeroFactor })); this.mesh.frustumCulled = false; this.mesh.renderOrder = 5.5; this.mesh.name = 'radspur'; this.g.scene.add(this.mesh);
  }
  /** Maschine steht da: Netz und Programm schon bereitlegen */ warm() { if (this.mesh) return; this.build(); warm(this.g, this.mesh!); }
  static readonly step = LEN;
  add(p: Vector3, dir: Vector3, way: number, k: number) {
    const t = this.g.terrain, id = this.g.world.ref.id; if (!t) return; if (!this.mesh) this.build(); if (this.body !== id || !this.n || this.at.distanceToSquared(p) > 9e4) { this.body = id; this.at.copy(p); this.n = this.head = 0; } const i = this.head; this.head = (i + 1) % MAX; this.n = Math.min(MAX, this.n + 1); this.geo.instanceCount = this.n;
    _p.copy(p).setLength(t.R + t.heightAt(p)); t.normalAt(_p, 0.25, _n); _p.sub(this.at); const [P, D, N, S] = this.A; P.setXYZ(i, _p.x, _p.y, _p.z); D.setXYZ(i, dir.x, dir.y, dir.z); N.setXYZ(i, _n.x, _n.y, _n.z); S.setXY(i, way % 5.2, k); for (const a of this.A) { a.addUpdateRange(i * a.itemSize, a.itemSize); a.needsUpdate = true; }
  }
  late() { if (!this.mesh) return; const w = this.g.world, on = this.n > 0 && this.body === w.ref.id && this.g.surfaceReady && w.camera.distanceTo(this.at) < 900; this.mesh.visible = on; if (on) w.place(this.mesh, this.at); }
}
const _p = new Vector3(), _n = new Vector3();
