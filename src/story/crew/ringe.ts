import { AdditiveBlending, BufferAttribute, BufferGeometry, Mesh, ShaderMaterial, Vector3 } from 'three';
import type { Game } from '../../core/game'; import { damp, eastNorth } from '../../core/math'; import { warm } from '../../render/warm';
const V = /* glsl */ `attribute vec3 aK; varying vec3 vK; void main(){ vK=aK; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }`;
/* aK: Abstand von der Linie −1..1, Winkel, innen */ const F = /* glsl */ `uniform vec3 uC; uniform float uL,uW,uT; varying vec3 vK; void main(){ float x=vK.x*vK.x, line=exp(-x*160.), halo=exp(-x*9.)-.0001234; float run=.75+.25*sin(vK.y*3.-uT*.8); vec3 c=uC*(line*(.7+uW)*run+halo*(.05+.16*uW))+vec3(1.)*line*uW*.35; gl_FragColor=vec4(c*uL,0.); }`;
/** Ein Kreis aus Licht auf dem Eis (docs/CREW.md 9.2): Wer hineintritt, sagt damit, was er will; je mehr darin stehen, desto heller. Liegt auf dem Gelände, ohne es zu beleuchten */
export class LightRing {
  readonly mesh: Mesh<BufferGeometry, ShaderMaterial>; private at = new Vector3(); private made = false; private glow = 0; private k = 0; private t = 0;
  constructor(private g: Game, /** wahrer Ort; darf erst später feststehen */ private pos: () => Vector3 | null, private r: number, color: [number, number, number], /** so hoch liegt der Ort über der Fläche (m) */ private over = 0) {
    this.mesh = new Mesh(new BufferGeometry(), new ShaderMaterial({ uniforms: { uC: { value: new Vector3(...color) }, uL: { value: 0 }, uW: { value: 0 }, uT: { value: 0 } }, vertexShader: V, fragmentShader: F, transparent: true, depthWrite: false, blending: AdditiveBlending, premultipliedAlpha: true, side: 2, forceSinglePass: true, polygonOffset: true, polygonOffsetFactor: -4, polygonOffsetUnits: -4 }));
    const m = this.mesh; m.name = 'lichtkreis'; m.frustumCulled = false; m.visible = false; m.renderOrder = 8; /* erst beim Zeichnen steht die Kamera fest */ const up = m.updateMatrixWorld.bind(m); m.updateMatrixWorld = (f) => { if (this.made) g.world.rel(this.at, m.position); up(f); }; g.scene.add(m);
  }
  /** Kreis auf das Gelände legen: 128 Teile, quer sieben Punkte */
  private build(p: Vector3) {
    const T = this.g.terrain, R = this.g.world.ref.R, N = 128, W = [-1, -0.45, -0.15, 0, 0.15, 0.45, 1], P: number[] = [], K: number[] = [], I: number[] = [], q = new Vector3(); if (!T) return; this.at.copy(p); /* das klare Eis ist eine eigene Fläche über dem Gelände */ const base = p.length() - this.over; const { east, north } = eastNorth(q.copy(p).normalize().clone());
    for (let i = 0; i <= N; i++) for (const w of W) { const a = (i / N) * Math.PI * 2, d = this.r + w * 0.55; q.copy(p).addScaledVector(east, Math.sin(a) * d).addScaledVector(north, Math.cos(a) * d); q.setLength(Math.max(R + T.heightAt(q), base) + 0.03).sub(p); P.push(q.x, q.y, q.z); K.push(w, a, 0); }
    const n = W.length; for (let i = 0; i < N; i++) for (let j = 0; j < n - 1; j++) { const a = i * n + j; I.push(a, a + 1, a + n, a + n, a + 1, a + n + 1); } const G = this.mesh.geometry; G.setAttribute('position', new BufferAttribute(new Float32Array(P), 3)); G.setAttribute('aK', new BufferAttribute(new Float32Array(K), 3)); G.setIndex(I); this.made = true; warm(this.g, this.mesh);
  }
  /** je Bild: `n` stehen darin, `on` = zeigen */
  update(dt: number, n: number, on = true) { const p = this.made ? this.at : this.pos(); if (!p) return; if (!this.made) this.build(p); if (!this.made) return; this.t += dt; this.k = damp(this.k, on ? 1 : 0, 2, dt); this.glow = damp(this.glow, Math.min(1, n * 0.45), 3, dt); const u = this.mesh.material.uniforms; u.uL.value = (this.g.pipeline?.refLum ?? 1) * 0.5 * this.k; u.uW.value = this.glow; u.uT.value = this.t; this.mesh.visible = this.k > 0.01; }
  dispose() { this.g.scene.remove(this.mesh); this.mesh.geometry.dispose(); this.mesh.material.dispose(); }
}
