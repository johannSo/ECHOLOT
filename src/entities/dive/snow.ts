import { AdditiveBlending, BufferAttribute, BufferGeometry, Group, Points, ShaderMaterial, Vector3, Vector4 } from 'three';
import { U } from '../../render/shared';
import { hash } from './layout';
import { SPECK_GLSL, W } from './water';
/** Meeresschnee: zwei gekachelte Wolken um die Kamera (nah und dicht, fern und locker), dazu Funken, die bei Berührung aufleuchten. */
export class Snow {
  readonly group = new Group(); private u: Record<string, any>[] = []; private own: { dispose(): void }[] = []; private drift = new Vector3();
  constructor(q: number) {
    for (const [n, box, size, k] of [[Math.round(2600 * q), 9, 0.0032, 1], [Math.round(5200 * q), 34, 0.0085, 1]] as const) {
      const g = new BufferGeometry(), P = new Float32Array(n * 3), S = new Float32Array(n * 2); for (let i = 0; i < n; i++) { P[i * 3] = hash(i, 1 + box) * box; P[i * 3 + 1] = hash(i, 2 + box) * box; P[i * 3 + 2] = hash(i, 3 + box) * box; const h = hash(i, 4 + box); S[i * 2] = size * (0.45 + 0.7 * h + 3.2 * Math.max(0, h - 0.93) * 14); S[i * 2 + 1] = hash(i, 5 + box); } g.setAttribute('position', new BufferAttribute(P, 3)); g.setAttribute('aS', new BufferAttribute(S, 2));
      const u = { ...W, uLampPos: U.uLampPos, uLampDir: U.uLampDir, uLampCol: U.uLampCol, uLampCos: U.uLampCos, uTime: U.uTime, uOff: { value: new Vector3() }, uBox: { value: box }, uPx: { value: 500 }, uHole: { value: new Vector4(0, 0, 0, 1.5) }, uK: { value: k }, uStir: { value: 0 } };
      const m = new ShaderMaterial({ uniforms: u, transparent: true, depthWrite: false, blending: AdditiveBlending, vertexShader: /* glsl */ `attribute vec2 aS; uniform vec3 uOff; uniform vec4 uHole; uniform float uBox,uPx,uTime,uK,uStir; varying vec3 vC; varying float vSoft; ${SPECK_GLSL}
        void main(){ vec3 q=position+vec3(sin(uTime*.21+aS.y*40.),sin(uTime*.17+aS.y*70.),cos(uTime*.19+aS.y*55.))*.12; vec3 p=mod(q-uOff+uBox*.5,uBox)-uBox*.5; vec4 mv=viewMatrix*vec4(p,1.); gl_Position=projectionMatrix*mv; float d=length(p), dh=length(p-uHole.xyz); float px=uPx*aS.x/max(-mv.z,.05); vSoft=clamp(px/9.,0.,1.); float dr=clamp(px,2.4,26.); gl_PointSize=dr;
         float edge=smoothstep(uBox*.5,uBox*.36,max(max(abs(p.x),abs(p.y)),abs(p.z))); float cov=min(1.,(px*px)/(dr*dr)); vec3 s=speck(p)*.16*uK*cov*edge; s*=mix(1.,.35,smoothstep(8.,26.,px)); s/=1.+s*1.6; // sehr nahe Flocken: große, blasse Scheiben
         float fl=step(.965,aS.y)*uStir*smoothstep(3.6,1.6,dh)*pow(max(0.,sin(uTime*5.+aS.y*900.)),6.); s+=vec3(.12,.75,.9)*fl*1.6*cov; vC=s; if(dh<uHole.w) gl_Position=vec4(2.,2.,2.,1.); }`,
        fragmentShader: 'varying vec3 vC; varying float vSoft; void main(){ float r=length(gl_PointCoord-.5)*2.; float a=mix(smoothstep(1.,.0,r),smoothstep(1.,.6,r)*(.55+.45*smoothstep(.2,.95,r)),vSoft); gl_FragColor=vec4(vC*a,1.); }' });
      const p = new Points(g, m); p.frustumCulled = false; p.renderOrder = 20; this.group.add(p); this.u.push(u); this.own.push(g, m);
    }
  }
  /** cam lokal; hole = Kapselmitte kamerarelativ */
  update(dt: number, cam: Vector3, hole: Vector3, holeR: number, current: Vector3, px: number, stir: number, k: number) { this.drift.addScaledVector(current, dt); this.drift.y -= 0.018 * dt; for (const u of this.u) { const B = u.uBox.value; u.uOff.value.set(mod(cam.x - this.drift.x, B), mod(cam.y - this.drift.y, B), mod(cam.z - this.drift.z, B)); u.uHole.value.set(hole.x, hole.y, hole.z, holeR); u.uPx.value = px; u.uStir.value = stir; u.uK.value = k; } }
  dispose() { this.own.forEach((o) => o.dispose()); this.group.clear(); }
}
const mod = (a: number, b: number) => ((a % b) + b) % b;

/** Luftblasen: Entgasung beim Schmelzen, Durchbruch, Ballast. Steigen, wackeln, sammeln sich unter dem Eis. */
export class Bubbles {
  readonly obj: Points; private n = 260; private P = new Float32Array(this.n * 3); private S = new Float32Array(this.n * 2); private v = new Float32Array(this.n); private life = new Float32Array(this.n); private i = 0; private u: Record<string, any>; private g = new BufferGeometry(); private org = new Vector3(); private t = 0;
  constructor() {
    this.g.setAttribute('position', new BufferAttribute(this.P, 3)); this.g.setAttribute('aS', new BufferAttribute(this.S, 2)); this.u = { ...W, uLampPos: U.uLampPos, uLampDir: U.uLampDir, uLampCol: U.uLampCol, uLampCos: U.uLampCos, uO: { value: new Vector3() }, uPx: { value: 500 }, uDay: { value: 0 } };
    this.obj = new Points(this.g, new ShaderMaterial({ uniforms: this.u, transparent: true, depthWrite: false, blending: AdditiveBlending, vertexShader: `attribute vec2 aS; uniform vec3 uO; uniform float uPx,uDay; varying vec3 vC; varying float vR; ${SPECK_GLSL} void main(){ vec3 p=position+uO; vec4 mv=viewMatrix*vec4(p,1.); gl_Position=projectionMatrix*mv; float px=uPx*aS.x/max(-mv.z,.1); gl_PointSize=clamp(px,1.5,60.); vR=aS.y; vC=(speck(p)*.5+vec3(.1,.3,.4)*uDay)*min(1.,px*px/2.2)*step(.001,aS.x); vC/=1.+dot(vC,vec3(.9)); }`, fragmentShader: `varying vec3 vC; varying float vR; void main(){ vec2 q=(gl_PointCoord-.5)*2.; q.y*=-(1.+.25*vR); float r=length(q); if(r>1.) discard; float rim=smoothstep(.62,.96,r)*smoothstep(1.,.95,r), hi=smoothstep(.34,.0,length(q-vec2(-.32,.42))), lo=smoothstep(.5,.1,length(q-vec2(.2,-.5)))*.25; gl_FragColor=vec4(vC*(rim*.75+hi*2.2+lo+.03),1.); }` })); this.obj.frustumCulled = false; this.obj.renderOrder = 21;
  }
  emit(x: number, y: number, z: number, r: number, spread: number, v = 0.32) { const i = this.i = (this.i + 1) % this.n; this.P[i * 3] = x - this.org.x + (Math.random() - 0.5) * spread; this.P[i * 3 + 1] = y - this.org.y + (Math.random() - 0.5) * spread; this.P[i * 3 + 2] = z - this.org.z + (Math.random() - 0.5) * spread; this.S[i * 2] = r * (0.4 + 1.1 * Math.random() ** 2); this.S[i * 2 + 1] = Math.random(); this.v[i] = v * (0.7 + 0.6 * Math.random()); this.life[i] = 14; }
  clear() { this.S.fill(0); this.life.fill(0); }
  update(dt: number, cam: Vector3, px: number, ceil: (x: number, z: number) => number, day: number, slide = 0) {
    this.t += dt; if (this.org.distanceTo(cam) > 60) { const dx = this.org.x - cam.x, dy = this.org.y - cam.y, dz = this.org.z - cam.z; for (let i = 0; i < this.n; i++) { this.P[i * 3] += dx; this.P[i * 3 + 1] += dy; this.P[i * 3 + 2] += dz; } this.org.copy(cam); }
    for (let i = 0; i < this.n; i++) { if (this.life[i] <= 0) continue; this.life[i] -= dt; if (this.life[i] <= 0) { this.S[i * 2] = 0; continue; } const w = this.S[i * 2 + 1] * 40; this.P[i * 3] += Math.sin(this.t * 6 + w) * 0.06 * dt; this.P[i * 3 + 2] += Math.cos(this.t * 5.3 + w) * 0.06 * dt; let y = this.P[i * 3 + 1] + (this.v[i] + slide) * dt; const wx = this.P[i * 3] + this.org.x, wz = this.P[i * 3 + 2] + this.org.z; if (slide === 0 && Math.hypot(wx, wz) > 2.4) { const c = ceil(wx, wz) - this.org.y - 0.02; if (y > c) { y = c; this.v[i] = 0; } } this.P[i * 3 + 1] = y; }
    this.g.getAttribute('position').needsUpdate = this.g.getAttribute('aS').needsUpdate = true; this.u.uO.value.copy(this.org).sub(cam); this.u.uPx.value = px * 2; this.u.uDay.value = day;
  }
  dispose() { this.g.dispose(); (this.obj.material as ShaderMaterial).dispose(); this.obj.removeFromParent(); }
}
