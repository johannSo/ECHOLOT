import { CanvasTexture, Color, LinearFilter, MeshStandardMaterial, SRGBColorSpace, Vector3, type SkinnedMesh } from 'three';
import type { Who } from './types'; import { WHO } from './types';
/** Zeichen der Mannschaft am Anzug (docs/CREW.md 12): Binden an beiden Oberarmen, Band am Rucksack, feine Leuchtlinie am Helmrand, Anzeige auf der Brust. Der Anzug bleibt weißgrau. Zahl der dunklen Ringe in der Binde = Person, damit die Farbe nie das einzige Zeichen ist */
export interface Suit { uCc: { value: Color }; /** Ringe in der Binde, 1..4 */ uCk: { value: number }; /** Leuchtlinie am Helm */ uCg: { value: number }; /** Licht des Rings auf dem Gesicht */ uCf: { value: number }; /** 0..1 da: Ein- und Ausblenden */ uCv: { value: number }; }
export const newSuit = (color: string, who: Who): Suit => ({ uCc: { value: new Color(color) }, uCk: { value: WHO.indexOf(who) + 1 }, uCg: { value: 0 }, uCf: { value: 0 }, uCv: { value: 1 } });
/** Haut je Person, multipliziert mit der gemalten: Unter vier Helmen soll nicht viermal dasselbe Gesicht sitzen */
export const SKIN: Record<Who, [number, number, number]> = { mika: [1, 1, 1], robin: [1.06, 0.93, 0.86], kim: [0.36, 0.25, 0.19], sascha: [0.8, 0.66, 0.54] };
const VC = '\nvarying vec3 vCb,vNb; uniform vec3 uCs,uCo;', FC = `
varying vec3 vCb,vNb; uniform vec3 uCc; uniform float uCk,uCg,uCv,uCf;
float crewRing(float x,float w){ return smoothstep(w,w*.55,abs(x)); }`;
/** Einblenden im Raster: kein durchsichtiges Netz, das Sortierung bräuchte */ const FADE = '\nif(uCv<.996&&fract(52.9829189*fract(dot(gl_FragCoord.xy,vec2(.06711056,.00583715))))>=uCv) discard;';
/** Material um die Zeichen erweitern; vorhandene Eingriffe bleiben. part: soft und hard tragen Farbe, plain blendet nur mit ein */
export function crewSuit(m: MeshStandardMaterial, S: Suit, part: 'soft' | 'hard' | 'face' | 'plain', mesh: SkinnedMesh) {
  /* Netzdaten → Ruhelage der Figur: Jedes Netz ist für sich gequantelt, sein Maß steckt in der eigenen Bindematrix der Wurzel */ const M = mesh.skeleton?.boneInverses[0]?.elements, at = { uCs: { value: M ? new Vector3(M[0], M[5], M[10]) : new Vector3(1, 1, 1) }, uCo: { value: M ? new Vector3(M[12], M[13], M[14]) : new Vector3() } };
  const was = m.onBeforeCompile, own = was !== MeshStandardMaterial.prototype.onBeforeCompile; m.onBeforeCompile = (s, r) => {
    if (own) was.call(m, s, r); Object.assign(s.uniforms, S, at); s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>' + VC).replace('#include <begin_vertex>', '#include <begin_vertex>\nvCb=position*uCs+uCo; vNb=normal;');
    let f = s.fragmentShader.replace('#include <common>', '#include <common>' + FC).replace('#include <clipping_planes_fragment>', '#include <clipping_planes_fragment>' + FADE);
    if (part === 'face') f = f.replace('#include <emissivemap_fragment>', `#include <emissivemap_fragment>
/* kleines Licht im Visierring: Man soll sehen, wer neben einem sitzt */ { vec3 n=normalize(vNb), a=vec3(0.,1.80,-.17)-vCb, b=vec3(0.,1.56,-.17)-vCb; totalEmissiveRadiance+=diffuseColor.rgb*vec3(1.,.93,.84)*uCf*(max(0.,dot(n,normalize(a)))*.72+max(0.,dot(n,normalize(b)))*.28)*smoothstep(1.5,1.62,vCb.y); }`);
    if (part === 'soft' || part === 'hard') f = f.replace('#include <map_fragment>', `#include <map_fragment>
{ vec3 q=vec3(abs(vCb.x),vCb.yz), A=vec3(.198,1.44,.012), D=vec3(.149,-.241,-.029); float t=dot(q-A,D)/dot(D,D), r=length(q-A-D*t), w=max(fwidth(t),.004); float on=step(r,.14)*step(.2,q.x);
 float band=on*smoothstep(.30,.30+w,t)*smoothstep(.66,.66-w,t), dark=on*max(crewRing(t-.30,.022+w*.5),crewRing(t-.66,.022+w*.5)); for(float i=1.;i<uCk;i+=1.) dark=max(dark,band*crewRing(t-.30-.36*i/uCk,.018));
 float pack=step(.185,vCb.z)*step(q.x,.27), y=vCb.y-1.335, v=max(fwidth(y),.0015); float pb=pack*smoothstep(-.045,-.045+v,y)*smoothstep(.045,.045-v,y); dark=max(dark,pack*max(crewRing(y+.045,.005+v*.5),crewRing(y-.045,.005+v*.5)));
 float l=clamp(dot(diffuseColor.rgb,vec3(.3,.6,.1))*1.5,.35,1.1); diffuseColor.rgb=mix(diffuseColor.rgb,uCc*l*.92,max(band,pb)*.94); diffuseColor.rgb*=1.-.82*dark; }`);
    if (part === 'hard') f = f.replace('#include <emissivemap_fragment>', `#include <emissivemap_fragment>
{ /* Vorderkante des Visierrings: r 0,16, oben 2 cm weiter vorn als unten */ vec2 e=vCb.xy-vec2(0.,1.685); float r=length(e), d=length(vec2(r-.16,vCb.z+.1185+.011*e.y/r)), w=max(fwidth(d),.0006); totalEmissiveRadiance+=uCc*uCg*smoothstep(.0065+w,.0035,d); }`);
    s.fragmentShader = f;
  }; m.customProgramCacheKey = () => 'mannschaft_' + part + (own ? was.toString() : ''); m.needsUpdate = true;
}
/** Anzeige auf der Brust: Farbe, Anfangsbuchstabe, Luft in zehn Strichen */
export class Badge {
  readonly tex: CanvasTexture; private cv = document.createElement('canvas'); private shown = '';
  constructor(private color: string) { this.cv.width = 128; this.cv.height = 64; const t = (this.tex = new CanvasTexture(this.cv)); t.flipY = false; t.colorSpace = SRGBColorSpace; t.minFilter = LinearFilter; t.generateMipmaps = false; }
  draw(name: string, o2: number) {
    const n = Math.max(0, Math.min(10, Math.ceil(o2 * 10))), k = name + n; if (k === this.shown) return; this.shown = k; const c = this.cv.getContext('2d')!; c.fillStyle = '#050607'; c.fillRect(0, 0, 128, 64); c.fillStyle = this.color; c.fillRect(0, 0, 46, 64); c.fillStyle = '#0a0b0c'; c.font = '600 46px Barlow, sans-serif'; c.textAlign = 'center'; c.textBaseline = 'middle'; c.fillText([...name.trim()][0]?.toUpperCase() ?? '', 23, 35);
    for (let i = 0; i < 10; i++) { c.fillStyle = i < n ? (o2 < 0.25 ? '#FF7A33' : '#EDE6D6') : 'rgba(237,230,214,.16)'; c.fillRect(56 + i * 7, 20, 4, 26); } this.tex.needsUpdate = true;
  }
  dispose() { this.tex.dispose(); }
}
