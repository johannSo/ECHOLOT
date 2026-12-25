import { Color, MeshStandardMaterial, ShaderChunk, Texture, Vector2, Vector3, Vector4, WebGLRenderTarget } from 'three';
import { DEPTH_GLSL, Pipeline, ScreenPass } from '../../render/pipeline';
import { NOISE_GLSL, U } from '../../render/shared';
import { pulseGLSL } from '../creatures/rhythm';
/** Wasseroptik: Absorption steckt in den Materialien (Lampe → Fläche → Auge), Streulicht rechnet WaterPass auf halber Auflösung dazu. */
export const NBIO = 8, NSH = 3;
const v4 = (n: number) => Array.from({ length: n }, () => new Vector4(0, 0, 0, 1)), col = (n: number) => Array.from({ length: n }, () => new Color(0, 0, 0));
export const W = {
  /** Schwächung je Meter: Rot ist nach wenigen Metern fort */ uWExt: { value: new Vector3(0.17, 0.045, 0.034) },
  /** Streuung je Meter */ uWSca: { value: 0.0007 },
  /** Kamera lokal */ uCamL: { value: new Vector3() },
  /** Druckwellen (Ping, Puls): Mittelpunkt kamerarelativ, Radius */ uShell: { value: v4(NSH) }, uShellC: { value: col(NSH) },
  /** Leuchtquellen im Wasser: kamerarelativ, w = Größe */ uBio: { value: v4(NBIO) }, uBioC: { value: col(NBIO) },
  /** Grundhelligkeit des Wassers */ uWAmb: { value: new Color(0, 0, 0) },
  /** Taktphase; Wrack lokal; Reichweite der erwachten Decke; Leuchtstärke der Spuren */ uWBeat: { value: 0 }, uNer: { value: new Vector3() }, uAwake: { value: 0 }, uTrail: { value: 1 },
};
const PARS = /* glsl */ `
uniform vec3 uWExt,uCamL,uNer; uniform vec4 uShell[${NSH}]; uniform vec3 uShellC[${NSH}]; uniform float uWBeat,uAwake,uTrail; varying vec3 vWr;
${NOISE_GLSL}
${pulseGLSL(1).replace('crPulse', 'wPulse')}
/* Druckwelle auf Flächen: Mikroben leuchten auf, wo sie durchläuft */
vec3 wShell(vec3 p){ vec3 s=vec3(0.); for(int i=0;i<${NSH};i++){ float d=length(p-uShell[i].xyz)-uShell[i].w; s+=uShellC[i]*(d>0.?exp(-d*d*1.4):exp(d*.28)); } return s; }
/* Leuchtender Rasen in den Rissen: helle Adern, Nebenäste, einzelne Kolonien */
float wFilm(vec2 q){ vec2 w=q+vec2(vn2(q*.11),vn2(q*.11+9.))*7.; float a=1.-abs(vn2(w*.16)*2.-1.), b=1.-abs(vn2(w*.47+4.)*2.-1.), c=vn2(q*3.1), e=vn2(q*11.); float v=smoothstep(.962,1.,a)+.6*smoothstep(.96,1.,b)*smoothstep(.55,.9,a); float g=smoothstep(.36,.74,e*.55+vn2(q*29.)*.45); return v*(.4+1.3*c*c)*(.12+1.75*g)+smoothstep(.80,.97,vn2(q*5.3+17.))*smoothstep(.7,.95,a)*.7; }
`;
/** Macht ein Standard-/Gewebematerial wassertauglich. glow: GLSL, darf `wGlow` (vec3) erhöhen; `wL` = lokale Position */
export function waterize<T extends MeshStandardMaterial>(m: T, o: { key: string; glow?: string; sss?: [number, number, number]; pars?: string; vpars?: string; vmain?: string; color?: string; uniforms?: Record<string, any> }): T {
  const prev = m.onBeforeCompile, key = m.customProgramCacheKey();
  m.onBeforeCompile = (sh, r) => {
    prev.call(m, sh, r); Object.assign(sh.uniforms, W, o.uniforms ?? {});
    sh.vertexShader = sh.vertexShader.replace('#include <common>', `#include <common>\nvarying vec3 vWr;\n${o.vpars ?? ''}`).replace('#include <project_vertex>', `#include <project_vertex>\nvWr=transpose(mat3(viewMatrix))*mvPosition.xyz;\n${o.vmain ?? ''}`);
    const sss = o.sss ? `reflectedLight.directDiffuse+=directLight.color*diffuseColor.rgb*vec3(${o.sss.map((x) => x.toFixed(4))});` : '';
    const L = ShaderChunk.lights_fragment_begin.replace('getPointLightInfo( pointLight, geometryPosition, directLight );', 'getPointLightInfo( pointLight, geometryPosition, directLight );\ndirectLight.color*=exp(-uWExt*distance(pointLight.position,geometryPosition));').replace('getSpotLightInfo( spotLight, geometryPosition, directLight );', `getSpotLightInfo( spotLight, geometryPosition, directLight );\ndirectLight.color*=exp(-uWExt*distance(spotLight.position,geometryPosition));`).replace(/RE_Direct\( directLight, geometryPosition[^;]*;/g, (s) => `${s}\n${sss}`);
    let f = sh.fragmentShader.replace('#include <common>', `#include <common>\n${PARS}\n${o.pars ?? ''}`).replace('#include <lights_fragment_begin>', L).replace('#include <opaque_fragment>', `${o.glow ? `{ vec3 wGlow=vec3(0.), wL=vWr+uCamL; ${o.glow}\n outgoingLight+=wGlow; }` : ''}\n#include <opaque_fragment>\ngl_FragColor.rgb*=exp(-uWExt*length(vWr));`);
    if (o.color) f = f.replace('#include <color_fragment>', `#include <color_fragment>\n{ vec3 wL=vWr+uCamL; ${o.color} }`);
    sh.fragmentShader = f;
  };
  m.customProgramCacheKey = () => key + '|w:' + o.key; return m;
}

const LIGHTS = /* glsl */ `
uniform vec3 uWExt; uniform vec4 uShell[${NSH}]; uniform vec3 uShellC[${NSH}]; uniform vec4 uBio[${NBIO}]; uniform vec3 uBioC[${NBIO}];
uniform vec3 uLampPos[2]; uniform vec3 uLampDir[2]; uniform vec3 uLampCol[2]; uniform vec2 uLampCos[2];
float hg(float c,float g){ float k=1.+g*g-2.*g*c; return (1.-g*g)/(k*sqrt(k)); }
`;
/** Beleuchtung eines Schwebteilchens an p (kamerarelativ); für Punktwolken */
export const SPECK_GLSL = LIGHTS + /* glsl */ `
vec3 speck(vec3 p){ float t=length(p); vec3 vd=p/max(t,.01), s=vec3(0.); for(int i=0;i<2;i++){ vec3 v=p-uLampPos[i]; float r=length(v); v/=max(r,.01); float k=smoothstep(uLampCos[i].y,uLampCos[i].x,dot(v,uLampDir[i])); s+=uLampCol[i]*k*k/(r*r+.2)*exp(-uWExt*r)*(.55+.45*hg(-dot(v,vd),.5)); }
 for(int i=0;i<${NBIO};i++){ vec3 v=p-uBio[i].xyz; float r2=dot(v,v); s+=uBioC[i]*1.4/(r2+uBio[i].w)*exp(-uWExt*sqrt(r2)); }
 for(int i=0;i<${NSH};i++){ float d=length(p-uShell[i].xyz)-uShell[i].w; s+=uShellC[i]*9.*(d>0.?exp(-d*d*2.):exp(d*.7)); } return s*exp(-uWExt*t); }
`;
const MARCH = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; ${DEPTH_GLSL} ${NOISE_GLSL} ${LIGHTS}
uniform float uWSca,uT0,uTime,uMilk; uniform vec3 uWAmb,uCamL;
void main(){ vec3 rd=rayDir(vUv); float t1=min(sceneDist(vUv,rd),160.), t0=uT0; if(t1<=t0){ o=vec4(0.); return; } vec3 L=vec3(0.); float jit=fract(52.9829189*fract(dot(gl_FragCoord.xy,vec2(.06711056,.00583715)))+uTime*7.3);
 // Lampenkegel: Stützstellen gleichmäßig im Winkel zur Lampe (hebt 1/r² auf), darum reichen wenige
 for(int i=0;i<2;i++){ vec3 lp=uLampPos[i]; float tc=dot(lp,rd), D=max(.12,length(lp-rd*tc)), a=atan((t0-tc)/D), b=atan((min(t1,60.)-tc)/D); if(b<=a) continue; vec3 s=vec3(0.);
  for(int k=0;k<STEPS;k++){ float t=tc+D*tan(mix(a,b,(float(k)+jit)/float(STEPS))); vec3 p=rd*t, v=p-lp; float r=length(v); v/=r; float c=smoothstep(uLampCos[i].y,uLampCos[i].x,dot(v,uLampDir[i])); if(c<=0.) continue; vec3 q=p+uCamL; float n=.45+.75*vn3(q*.42+vec3(0.,uTime*.03,0.))+.35*vn3(q*1.7); s+=c*c*n*n*(r*r/(r*r+3.))*exp(-uWExt*(t+r))*hg(-dot(v,rd),.35); }
  L+=uLampCol[i]*s*(b-a)/(D*float(STEPS)); }
 L*=vec3(.62,.96,1.)*uWSca*uMilk*(1.+uMilk*.15);
 // Höfe um Leuchtendes: geschlossenes Integral einer Punktquelle
 for(int i=0;i<${NBIO};i++){ if(uBioC[i].r+uBioC[i].g+uBioC[i].b<=0.) continue; vec3 lp=uBio[i].xyz; float tc=dot(lp,rd), D=length(lp-rd*tc)+sqrt(uBio[i].w), g=(atan((t1-tc)/D)-atan((t0-tc)/D))/D; L+=uBioC[i]*max(g,0.)*exp(-uWExt*max(0.,min(tc,t1)))*uWSca*32.; }
 // Druckwelle im Wasser: Schnittpunkte mit dünner Schale
 for(int i=0;i<${NSH};i++){ vec3 k=uShellC[i]; if(k.g+k.b<=0.) continue; vec3 c=uShell[i].xyz; float R=uShell[i].w, b=dot(c,rd), q=R*R-dot(c,c)+b*b; if(q<=0.) continue; float s=sqrt(q), w=.034*min(R/max(s,.5),4.)*(.35+.65*smoothstep(0.,14.,abs(length(c)-R))); if(b-s>t0&&b-s<t1) L+=k*w*exp(-uWExt*.6*(b-s)); if(b+s>t0&&b+s<t1) L+=k*w*exp(-uWExt*.6*(b+s)); }
 // Grundschimmer: unter der Decke eine Spur heller
 float up=rd.y*.5+.5; L+=uWAmb*(1.-exp(-(t1-t0)*.022))*(.25+1.1*up*up*up)*exp(uCamL.y*.012)*(.8+.4*vn3(rd*2.6+uCamL*.02)); o=vec4(L,1.); }`;
const ADD = /* glsl */ `precision highp float; in vec2 vUv; out vec4 o; uniform sampler2D uSrc,uL,uDepth; uniform vec2 uLo; uniform float uNear;
void main(){ float d0=log(texture(uDepth,vUv).r+uNear*.004); vec2 p=vUv*uLo, i=floor(p); vec3 L=vec3(0.); float w=0.; for(int y=-1;y<2;y++)for(int x=-1;x<2;x++){ vec2 c=i+vec2(x,y)+.5, q=c/uLo, f=max(vec2(0.),1.-abs(p-c)/1.5); float d=log(texture(uDepth,q+.25/vec2(textureSize(uDepth,0))).r+uNear*.004)-d0, k=f.x*f.y/(.002+d*d*8.)+1e-5; L+=texture(uL,q).rgb*k; w+=k; } vec4 c=texture(uSrc,vUv); o=vec4(c.rgb+L/w,c.a); }`;
export class WaterPass implements ScreenPass {
  order = 5; enabled = false; /** Strahl beginnt erst außerhalb der Kapsel */ t0 = 0; near = 0.05; /** Trübung (Schmelzwasser im Schacht > 1) */ milk = 1; private rt?: WebGLRenderTarget;
  constructor(private steps: number) { }
  resize(w: number, h: number) { this.rt?.setSize(Math.max(1, w >> 1), Math.max(1, h >> 1)); }
  render(p: Pipeline, src: Texture, depth: Texture, dst: WebGLRenderTarget) {
    this.rt ??= p.rt(p.w >> 1, p.h >> 1); const m = p.mat('waterMarch', MARCH.replace(/STEPS/g, String(this.steps)), { uDepth: { value: null }, uInvProjRot: { value: p.invProjRot }, uNear: { value: 0.05 }, uT0: { value: 0 }, uMilk: { value: 1 }, uTime: U.uTime, uLampPos: U.uLampPos, uLampDir: U.uLampDir, uLampCol: U.uLampCol, uLampCos: U.uLampCos, ...W }); m.uniforms.uDepth.value = depth; m.uniforms.uNear.value = this.near; m.uniforms.uT0.value = this.t0; m.uniforms.uMilk.value = this.milk; p.draw(m, this.rt);
    const a = p.mat('waterAdd', ADD, { uSrc: { value: null }, uL: { value: null }, uDepth: { value: null }, uLo: { value: new Vector2() }, uNear: { value: 0.05 } }); a.uniforms.uSrc.value = src; a.uniforms.uL.value = this.rt.texture; a.uniforms.uDepth.value = depth; a.uniforms.uNear.value = this.near; a.uniforms.uLo.value.set(this.rt.width, this.rt.height); p.draw(a, dst);
  }
  dispose() { this.rt?.dispose(); this.rt = undefined; }
}
