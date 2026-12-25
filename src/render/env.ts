import { BackSide, BoxGeometry, Color, Mesh, PMREMGenerator, Scene, ShaderMaterial, Vector3, WebGLRenderer, WebGLRenderTarget } from 'three';
import { U } from './shared';
/** Umgebungslicht (IBL) aus einem winzigen analytischen Modell: Himmel, Planetenscheibe, Bodenreflex. */
export class EnvProbe {
  private pm: PMREMGenerator; private s = new Scene(); private rt: WebGLRenderTarget | null = null; private t = 99; private last = new Color(-1, 0, 0); private m: ShaderMaterial;
  /** Kosinus des Winkelradius des Planeten; 2 = kein Planet */ readonly planetDir = new Vector3(0, -1, 0); planetCos = 0; interior: Color | null = null;
  constructor(private r: WebGLRenderer) {
    this.pm = new PMREMGenerator(r); this.m = new ShaderMaterial({ side: BackSide, depthWrite: false, uniforms: { uAmbSky: U.uAmbSky, uAmbGround: U.uAmbGround, uUp: U.uUp, uSunDir: U.uSunDir, uSunColor: U.uSunColor, uPD: { value: this.planetDir }, uPC: { value: 0 } }, vertexShader: 'varying vec3 vD; void main(){ vD=position; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }', fragmentShader: `varying vec3 vD; uniform vec3 uAmbSky,uAmbGround,uUp,uSunDir,uSunColor,uPD; uniform float uPC; void main(){ vec3 d=normalize(vD); float c=dot(d,uPD); float g=smoothstep(uPC-.03,uPC+.03,c); vec3 sky=uAmbSky/3.1416*(1.+.6*pow(max(0.,1.-abs(dot(d,uUp))),3.)+.8*pow(max(0.,dot(d,uSunDir)),6.)); float cov=max(.0005,(1.-uPC)*.5+.0005); vec3 gr=uAmbGround/3.1416/max(.02,(1.-uPC*uPC)); vec3 n=normalize(-uPD*0.+ (d*c-uPD)); vec3 col=mix(sky,gr,g); gl_FragColor=vec4(max(col,uSunColor*2e-5),1.); }` });
    this.s.add(new Mesh(new BoxGeometry(2, 2, 2), this.m));
  }
  update(scene: Scene, dt: number, force = false) {
    this.t += dt; const c = U.uAmbGround.value, k = U.uAmbSky.value, sum = c.r + c.g * 2 + k.b * 3 + k.r; const ch = Math.abs(sum - this.last.r) > 0.08 * Math.max(1e-6, Math.abs(this.last.r)) || Math.abs(this.planetCos - this.last.g) > 0.04 || this.planetDir.distanceTo(_p) > 0.05;
    const l = this.last.r, jump = Math.max(sum, l) > 1.6 * Math.max(1e-9, Math.min(sum, l)); /* Sprung an einen anderen Ort: altes Licht wäre bis 400-mal zu hell */ if (!force && !((this.t > 0.4 || (jump && this.t > 0.05)) && ch) && this.rt) return; this.t = 0; this.last.setRGB(sum, this.planetCos, 0); _p.copy(this.planetDir); this.m.uniforms.uPC.value = this.planetCos;
    const cur = this.r.getRenderTarget(), ac = this.r.autoClear; this.r.autoClear = true; const n = this.pm.fromScene(this.s, 0, 0.1, 10, { size: 64 } as any); this.r.autoClear = ac; this.r.setRenderTarget(cur); this.rt?.dispose(); this.rt = n; scene.environment = n.texture;
  }
}
const _p = new Vector3(9, 9, 9);
