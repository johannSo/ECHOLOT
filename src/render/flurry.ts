import { AdditiveBlending, BufferAttribute, BufferGeometry, Color, LineSegments, ShaderMaterial, Vector3 } from 'three';
import type { Game } from '../core/game';
/** Nahfeld-Teilchen (Eiskristalle, Tröpfchen): Kasten um die Kamera mit Umlauf; ziehen Striche entsprechend der Relativgeschwindigkeit und Belichtungszeit. */
export class Flurry {
  readonly mesh: LineSegments; private u; private off = new Vector3(); private drift = new Vector3(); private last = new Vector3(); private has = false; private vel = new Vector3();
  constructor(n: number, private box = 64) {
    const p = new Float32Array(n * 6), e = new Float32Array(n * 2); let s = 12345; const r = () => ((s = (s * 16807) % 2147483647) / 2147483647); for (let i = 0; i < n; i++) { const a = [r(), r(), r()]; p.set([...a, ...a], i * 6); e.set([0, 1], i * 2); }
    const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(p, 3)); g.setAttribute('aEnd', new BufferAttribute(e, 1));
    this.u = { uOff: { value: this.off }, uVel: { value: new Vector3() }, uB: { value: box }, uK: { value: 0 }, uCol: { value: new Color(1, 1, 1) }, uMin: { value: 0 } };
    this.mesh = new LineSegments(g, new ShaderMaterial({ uniforms: this.u, transparent: true, depthWrite: false, blending: AdditiveBlending, premultipliedAlpha: true, vertexShader: /* glsl */ `attribute float aEnd; uniform vec3 uOff,uVel; uniform float uB,uK,uMin; varying float vA; void main(){ vec3 p=(fract(position-uOff)-.5)*uB; float d=length(p); float sz=.35+.65*fract(position.x*91.7+position.y*37.3); float len=length(uVel); p-=uVel*aEnd; vec4 v=viewMatrix*vec4(p,1.); vA=uK*sz*smoothstep(uB*.5,uB*.22,d)*smoothstep(uMin,uMin+3.,d)*(1.-aEnd*.7)*min(1.,6./d)/(1.+len*.9); gl_Position=projectionMatrix*v; }`, fragmentShader: `uniform vec3 uCol; varying float vA; void main(){ gl_FragColor=vec4(uCol*vA,0.); }` })); this.mesh.frustumCulled = false; this.mesh.visible = false; this.mesh.renderOrder = 20;
  }
  /** amount 0..1, lum = Leuchtdichte, wind = Eigenbewegung der Teilchen (m/s, Ref-Achsen) */
  update(g: Game, cam: Vector3, amount: number, lum: number, wind: Vector3, dt: number, col: [number, number, number], /** größte Strichlänge (m) */ maxLen = 2.2) {
    const on = amount > 0.004; this.mesh.visible = on; if (this.has && dt > 1e-5) this.vel.copy(cam).sub(this.last).divideScalar(dt).sub(wind); else this.vel.set(0, 0, 0); this.last.copy(cam); this.has = on; if (!on) return; this.drift.addScaledVector(wind, dt); const B = this.box, f = (x: number) => { const q = x / B; return q - Math.floor(q); }; this.off.set(f(cam.x - this.drift.x), f(cam.y - this.drift.y), f(cam.z - this.drift.z)); const v = this.u.uVel.value.copy(this.vel).multiplyScalar(-1 / 250); if (v.length() > maxLen) v.setLength(maxLen); this.u.uK.value = lum * Math.min(1, amount * 1.4); this.u.uCol.value.setRGB(...col); this.u.uMin.value = g.get('flight')?.cam === 'cockpit' && g.mode === 'flight' ? 7 : 2.5;
  }
}
