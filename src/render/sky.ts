import { AdditiveBlending, BackSide, BufferAttribute, BufferGeometry, Group, Mesh, Points, Quaternion, ShaderMaterial, SphereGeometry, SRGBColorSpace, Texture, TextureLoader, Vector3, LinearMipmapLinearFilter } from 'three';
import { BODIES } from '../world/bodies';
import type { World } from '../world/world';
import { U } from './shared';
/** Echter Sternenhimmel (Hipparcos), Milchstraße (Gaia/NASA SVS), Planeten als Lichtpunkte, Sonnenscheibe. Alles in unendlicher Tiefe (z=0 bei Reversed-Z). */
const STAR_V = /* glsl */ `attribute vec4 aCol; uniform float uPx,uGain,uTwinkle,uTime; varying vec3 vC; varying float vS; void main(){ vec4 p=projectionMatrix*mat4(mat3(modelViewMatrix))*vec4(position,1.); p.z=0.; gl_Position=p; float f=pow(10.,-.4*aCol.a)*uGain; 
 // helle Sterne wachsen minimal in der Fläche, Energie bleibt erhalten
 float s=clamp(1.15+1.1*pow(f/uGain,.32),1.2,4.6)*uPx; float tw=1.+uTwinkle*sin(uTime*(7.+fract(position.x*91.)*9.)+position.y*400.)*.5; gl_PointSize=max(s,1.6); vS=gl_PointSize; vC=aCol.rgb*pow(f/uGain,.72)*uGain*tw; }`;
const STAR_F = `varying vec3 vC; varying float vS; void main(){ vec2 d=(gl_PointCoord-.5)*2.; float r=dot(d,d); if(r>1.) discard; float g=exp(-r*3.6)*(1.-r); gl_FragColor=vec4(vC*g,0.); }`; // Himmel schreibt Alpha 0: nach dem Zusammenrechnen der Teilpixel ist Alpha dann die Deckung der Dinge davor (pipeline.ts, COMPOSE)
export class Sky {
  readonly group = new Group(); private stars?: Points; private mw?: Mesh; private pl: Points; private plMat: ShaderMaterial; sun: Mesh; readonly q = new Quaternion();
  /** 0..1 – Helligkeit des Sternenfelds (Kunstgriff, siehe README) */ gain = 1; pixelScale = 1; hidden = new Set<string>();
  private mk() { return new ShaderMaterial({ vertexShader: STAR_V, fragmentShader: STAR_F, uniforms: { uPx: { value: 1 }, uGain: { value: 1 }, uTwinkle: { value: 0 }, uTime: U.uTime }, blending: AdditiveBlending, premultipliedAlpha: true, depthWrite: false, transparent: true }); }
  constructor() {
    this.group.renderOrder = -100; const n = BODIES.length, g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(n * 3), 3)); g.setAttribute('aCol', new BufferAttribute(new Float32Array(n * 4), 4)); this.plMat = this.mk(); this.pl = new Points(g, this.plMat); this.pl.frustumCulled = false; this.pl.renderOrder = -90;
    this.sun = new Mesh(new SphereGeometry(1, 48, 32), new ShaderMaterial({ uniforms: { uB: { value: 1 }, uTime: U.uTime }, vertexShader: 'varying vec3 vN; varying vec3 vP; void main(){ vN=normalize(mat3(modelMatrix)*normal); vec4 w=modelMatrix*vec4(position,1.); vP=w.xyz; gl_Position=projectionMatrix*viewMatrix*w; }', fragmentShader: 'varying vec3 vN; varying vec3 vP; uniform float uB; void main(){ float mu=max(0.,dot(normalize(vN),-normalize(vP))); vec3 ld=1.-vec3(.42,.58,.78)*(1.-mu); gl_FragColor=vec4(vec3(1.,.96,.9)*ld*uB,1.); }' })); this.sun.renderOrder = -80; this.sun.frustumCulled = false; this.group.add(this.pl, this.sun);
  }
  async load(base: string) {
    const buf = new Float32Array(await (await fetch(base + 'sky/stars.bin')).arrayBuffer()), n = buf.length / 7, p = new Float32Array(n * 3), c = new Float32Array(n * 4);
    for (let i = 0; i < n; i++) { const o = i * 7; p.set(buf.subarray(o, o + 3), i * 3); c[i * 4] = buf[o + 4]; c[i * 4 + 1] = buf[o + 5]; c[i * 4 + 2] = buf[o + 6]; c[i * 4 + 3] = buf[o + 3]; }
    const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(p, 3)); g.setAttribute('aCol', new BufferAttribute(c, 4)); this.stars = new Points(g, this.mk()); this.stars.frustumCulled = false; this.stars.renderOrder = -95; this.group.add(this.stars);
    const t: Texture = await new TextureLoader().loadAsync(base + 'sky/milkyway.webp'); t.colorSpace = SRGBColorSpace; t.minFilter = LinearMipmapLinearFilter; t.anisotropy = 4;
    this.mw = new Mesh(new SphereGeometry(1, 64, 32), new ShaderMaterial({ side: BackSide, depthWrite: false, uniforms: { uT: { value: t }, uGain: { value: 1 } }, vertexShader: 'varying vec3 vD; void main(){ vD=position; vec4 p=projectionMatrix*mat4(mat3(modelViewMatrix))*vec4(position,1.); p.z=0.; gl_Position=p; }', fragmentShader: 'varying vec3 vD; uniform sampler2D uT; uniform float uGain; void main(){ vec3 d=normalize(vD); vec2 uv=vec2(atan(-d.z,d.x)/6.2831853+.5,.5+asin(clamp(d.y,-1.,1.))/3.14159265); vec2 dx=dFdx(uv),dy=dFdy(uv); dx.x-=floor(dx.x+.5); dy.x-=floor(dy.x+.5); vec3 c=textureGrad(uT,uv,dx,dy).rgb; gl_FragColor=vec4(c*uGain,0.); }' })); this.mw.frustumCulled = false; this.mw.renderOrder = -100; this.group.add(this.mw);
  }
  update(w: World, refLum: number, fovPx: number) {
    this.group.position.set(0, 0, 0); if (this.stars) this.stars.quaternion.copy(w.inertToRef); if (this.mw) this.mw.quaternion.copy(w.inertToRef);
    const g = 0.42 * refLum * this.gain, px = this.pixelScale; if (this.stars) { const u = (this.stars.material as ShaderMaterial).uniforms; u.uGain.value = g; u.uPx.value = px; } if (this.mw) (this.mw.material as ShaderMaterial).uniforms.uGain.value = 0.012 * refLum * this.gain;
    this.plMat.uniforms.uGain.value = g; this.plMat.uniforms.uPx.value = px;
    const P = this.pl.geometry.attributes.position as BufferAttribute, C = this.pl.geometry.attributes.aCol as BufferAttribute; const sun = _s.copy(w.bodyPos('sun')).sub(w.camera);
    BODIES.forEach((b, i) => { const r = _v.copy(w.bodyPos(b.id)).sub(w.camera), d = r.length(); const pxs = (b.R / d) * fovPx; if (b.kind === 'star' || pxs > 1.2 || b.id === w.ref.id || this.hidden.has(b.id)) { C.setW(i, 99); return; } const ds = _u.copy(w.bodyPos('sun')).sub(w.bodyPos(b.id)), sd = ds.length(), ca = -ds.dot(r) / (sd * d), a = Math.acos(Math.max(-1, Math.min(1, ca))), ph = (Math.sin(a) + (Math.PI - a) * Math.cos(a)) / Math.PI; const flux = b.geoAlbedo * (b.R / d) ** 2 * Math.max(ph, 1e-4) * (1.495978707e11 / sd) ** 2, m = -26.74 - 2.5 * Math.log10(Math.max(flux, 1e-30)); P.setXYZ(i, r.x / d, r.y / d, r.z / d); const l = Math.max(...b.albedo); C.setXYZW(i, b.albedo[0] / l, b.albedo[1] / l, b.albedo[2] / l, Math.max(-5, m)); });
    P.needsUpdate = C.needsUpdate = true;
    const sd = sun.length(); this.sun.position.copy(sun); this.sun.scale.setScalar(6.957e8); (this.sun.material as ShaderMaterial).uniforms.uB.value = Math.min(6e4, refLum * 9000); void sd;
  }
}
const _v = new Vector3(), _u = new Vector3(), _s = new Vector3();
