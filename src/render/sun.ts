import { AdditiveBlending, Mesh, PlaneGeometry, Quaternion, ShaderMaterial, SphereGeometry, Texture, Vector3 } from 'three';
import type { Game } from '../core/game'; import { northUp } from './globe'; import { NOISE_GLSL, U } from './shared';
/** Sonnenoberfläche aus der Nähe: Photosphäre mit Flecken, Granulation (Kachel ~ 35 Mm), Fackeln am Rand, Randverdunkelung nach Wellenlänge (SDO/HMI). Ersetzt das Material der Himmelsscheibe, sobald sie flächig sichtbar wird. */
const V = /* glsl */ `varying vec3 vL,vN,vP; void main(){ vL=position; vN=normalize(mat3(modelMatrix)*normal); vec4 w=modelMatrix*vec4(position,1.); vP=w.xyz; gl_Position=projectionMatrix*viewMatrix*w; }`;
const F = /* glsl */ `precision highp float; varying vec3 vL,vN,vP; uniform sampler2D uPh,uFac,uGr; uniform float uB,uTime,uD,uN; ${NOISE_GLSL}
void main(){ vec3 d=normalize(vL), N=normalize(vN); float mu=clamp(dot(N,-normalize(vP)),0.,1.); vec2 uv=vec2(atan(-d.z,d.x)/6.2831853+.5,.5-asin(clamp(d.y,-1.,1.))/3.14159265); vec2 dx=dFdx(uv),dy=dFdy(uv); dx.x-=floor(dx.x+.5); dy.x-=floor(dy.x+.5);
 float ph=textureGrad(uPh,uv,dx,dy).r*1.06; float fac=textureGrad(uFac,uv,dx,dy).r; 
 vec2 k=vec2(146.,73.); vec2 g=uv*k; float t=uTime*.012; vec2 w=vec2(vn2(g*9.+t),vn2(g*9.+7.-t))*.05; float a=textureGrad(uGr,g+w,dx*k,dy*k).r, b=textureGrad(uGr,g*2.7+w*1.7+t*.3,dx*k*2.7,dy*k*2.7).r; float gr=mix(a,b,.35); gr=1.+(gr-.72)*.85*smoothstep(.12,.5,ph)*sqrt(mu+.05);
 vec3 ld=vec3(1.-.44*(1.-mu)-.06*(1.-mu)*(1.-mu),1.-.60*(1.-mu)-.08*(1.-mu)*(1.-mu),1.-.78*(1.-mu)-.08*(1.-mu)*(1.-mu)); vec3 c=vec3(1.,.955,.885)*ld; vec3 spot=mix(vec3(1.,.62,.36),vec3(1.),smoothstep(.15,.9,ph)); c*=ph*spot*gr*(1.+fac*.9*pow(1.-mu,1.2)); 
 // Netz der Supergranulen, warme Tönung des Sonnenfilters zum Rand hin
 float sn=vn3(d*34.+vec3(0.,t*.2,0.))*.6+vn3(d*71.)*.4; c*=1.+(sn-.5)*.16*uN*mu; c*=mix(vec3(1.),mix(vec3(1.10,.70,.27),vec3(1.10,.90,.55),pow(mu,.8)),uN); gl_FragColor=vec4(max(c,0.)*uB*uD,1.); }`;
/* Rand: rote Chromosphäre, Protuberanzen, Korona mit Strahlen (stark überhöht, wie hinter einer Kegelblende) */
const CV = /* glsl */ `varying vec2 vQ; void main(){ vQ=position.xy; gl_Position=projectionMatrix*viewMatrix*modelMatrix*vec4(position,1.); }`;
const CF = /* glsl */ `precision highp float; varying vec2 vQ; uniform float uB,uD,uN,uTime,uLimb; uniform vec3 uAx; ${NOISE_GLSL}
void main(){ float q=length(vQ), r=q/uLimb; if(r<.996||q>.5*7.) discard; vec2 n=vQ/q; float x=r-1., t=uTime*.004; float eq=1.-pow(abs(dot(n,normalize(uAx.xy+1e-4))),2.);
 float ray=vn3(vec3(n*2.2,1.7+t))*.55+vn3(vec3(n*6.5,4.1))*.3+vn3(vec3(n*19.,x*.8+2.))*.15; float co=(pow(r,-7.)*.55+pow(r,-3.2)*.16*smoothstep(.25,.85,ray*(.55+.75*eq)))*(.55+.9*ray)*smoothstep(3.4,1.6,q);
 float base=smoothstep(.60,.80,vn3(vec3(n*3.1,8.3+t))*.65+vn3(vec3(n*9.,2.2))*.35); float h=.02+.085*vn3(vec3(n*7.,5.)); vec2 w=vec2(vn3(vec3(n*26.,x*30.+t*8.)),vn3(vec3(n*33.,x*44.-t*6.))); float pr=base*smoothstep(h,h*.25,x+.03*(w.x-.5))*smoothstep(.36,.75,w.y*.6+w.x*.4+.25*exp(-x*60.));
 float ch=exp(-x*170.)*(.75+.5*vn3(vec3(n*160.,1.))); vec3 c=vec3(1.,.90,.78)*co*.11+vec3(1.,.25,.11)*(ch*.45+pr*.62); gl_FragColor=vec4(c*uB*uD*uN,0.); }`;
export class SunView {
  private m?: ShaderMaterial; private on = false; private busy = false; private lit = false;
  private halo?: Mesh; private hu = { uB: { value: 1 }, uD: { value: 1 }, uN: { value: 0 }, uTime: U.uTime, uLimb: { value: 1 }, uAx: { value: new Vector3(0, 1, 0) } };
  constructor(private g: Game) { }
  update(px: number) {
    const sky = this.g.sky, w = this.g.world; if (px > 14 && !this.busy) { this.busy = true; const a = this.g.assets; Promise.all([a.texture('bodies/sun/photosphere.webp', { srgb: false }), a.texture('bodies/sun/faculae.webp', { srgb: false }), a.texture('bodies/sun/granulation.webp', { srgb: false, repeat: true })]).then(([p, f, r]: Texture[]) => { northUp(p); northUp(f); this.m = new ShaderMaterial({ vertexShader: V, fragmentShader: F, uniforms: { uPh: { value: p }, uFac: { value: f }, uGr: { value: r }, uB: (sky.sun.material as ShaderMaterial).uniforms.uB, uTime: U.uTime, uD: { value: 1 }, uN: { value: 0 } } }); }).catch(() => setTimeout(() => (this.busy = false), 8000)); }
    if (this.m && !this.on) { this.on = true; sky.sun.material = this.m; sky.sun.geometry.dispose(); sky.sun.geometry = new SphereGeometry(1, 192, 96); this.halo = new Mesh(new PlaneGeometry(7, 7), new ShaderMaterial({ vertexShader: CV, fragmentShader: CF, uniforms: this.hu, blending: AdditiveBlending, transparent: true, depthWrite: false, premultipliedAlpha: true })); this.halo.renderOrder = -79; this.halo.frustumCulled = false; this.halo.visible = false; sky.group.add(this.halo); } if (this.on) { sky.sun.quaternion.copy(w.bodyQuat('sun')); // große Scheibe: Leuchtdichte auf abbildbare Werte zurücknehmen (wie ein Sonnenfilter)
      const n = Math.min(1, Math.max(0, (px - 30) / 110)); this.m!.uniforms.uD.value = Math.pow(0.0009, n); this.m!.uniforms.uN.value = n; this.g.pipeline.flareK = 1 - 0.985 * n;
      const h = this.halo!, u = this.hu, q = 6.957e8 / sky.sun.position.length(); h.visible = n > 0.02; if (h.visible) { h.position.copy(sky.sun.position); h.scale.copy(sky.sun.scale); h.quaternion.copy(this.g.camera.quaternion); u.uB.value = this.m!.uniforms.uB.value; u.uD.value = this.m!.uniforms.uD.value; u.uN.value = n; u.uLimb.value = 1 / Math.sqrt(Math.max(0.05, 1 - q * q)); u.uAx.value.set(0, 1, 0).applyQuaternion(sky.sun.quaternion).applyQuaternion(_q.copy(this.g.camera.quaternion).invert()); }
      if (n > 0) { this.lit = true; this.g.pipeline.exposureBias = 1 + 3.2 * n; } else if (this.lit) { this.lit = false; this.g.pipeline.exposureBias = 1; } } }
}
const _q = new Quaternion();
