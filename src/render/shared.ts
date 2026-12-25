import { Color, DataTexture, FloatType, Matrix4, Quaternion, RGBAFormat, Texture, Vector2, Vector3, Vector4 } from 'three';
/** Global geteilte Uniforms. In jedes eigene Material mit `uniforms: { ...U, eigene }` referenzieren (gleiche Objekte!). */
const dummy = new DataTexture(new Float32Array([1, 1, 1, 1]), 1, 1, RGBAFormat, FloatType); dummy.needsUpdate = true;
export const U = {
  uTime: { value: 0 },
  /** Richtung zur Sonne (Szenenachsen) */ uSunDir: { value: new Vector3(0, 1, 0) },
  /** Sonnenbestrahlung am Kameraort inkl. Atmosphären-Transmission (linear RGB) */ uSunColor: { value: new Color(10, 10, 10) },
  /** dito ohne Atmosphäre */ uSunRaw: { value: new Color(10, 10, 10) },
  /** diffuse Umgebungsbestrahlung aus dem Himmel (oben) und vom Boden/Planeten (unten) */ uAmbSky: { value: new Color(0, 0, 0) }, uAmbGround: { value: new Color(0, 0, 0) },
  /** Licht vom Elternkörper: Richtung, Anteil am Himmelslicht 0…1 (steckt schon in uAmbSky, gibt ihm nur eine Richtung) */ uShine: { value: new Vector4(0, 1, 0, 0) },
  /** lokales Oben */ uUp: { value: new Vector3(0, 1, 0) },
  /** Zentrum des Ref-Körpers relativ zur Kamera, Radius */ uPlanet: { value: new Vector4(0, 0, 0, 1) },
  /** bis zu 2 Scheinwerfer: Position (kamerarelativ), Richtung, Farbe*Stärke (cd), cos(innen), cos(außen) */
  uLampPos: { value: [new Vector3(), new Vector3()] }, uLampDir: { value: [new Vector3(0, 0, -1), new Vector3(0, 0, -1)] }, uLampCol: { value: [new Color(0, 0, 0), new Color(0, 0, 0)] }, uLampCos: { value: [new Vector2(0.9, 0.7), new Vector2(0.9, 0.7)] },
};
export const LAMP_GLSL = /* glsl */ `
uniform vec3 uLampPos[2]; uniform vec3 uLampDir[2]; uniform vec3 uLampCol[2]; uniform vec2 uLampCos[2];
vec3 lampIrradiance(int i, vec3 p, out vec3 L){ vec3 d = uLampPos[i]-p; float r2 = dot(d,d)+0.05; L = d/sqrt(r2); float c = dot(-L,uLampDir[i]); float s = smoothstep(uLampCos[i].y,uLampCos[i].x,c); return uLampCol[i]*(s*s/r2); }
`;
export const NOISE_GLSL = /* glsl */ `
float h13(vec3 p){ p=fract(p*.1031); p+=dot(p,p.zyx+31.32); return fract((p.x+p.y)*p.z); }
float h12(vec2 p){ vec3 q=fract(vec3(p.xyx)*.1031); q+=dot(q,q.yzx+33.33); return fract((q.x+q.y)*q.z); }
float vn3(vec3 p){ vec3 i=floor(p),f=fract(p); f=f*f*(3.-2.*f); return mix(mix(mix(h13(i),h13(i+vec3(1,0,0)),f.x),mix(h13(i+vec3(0,1,0)),h13(i+vec3(1,1,0)),f.x),f.y),mix(mix(h13(i+vec3(0,0,1)),h13(i+vec3(1,0,1)),f.x),mix(h13(i+vec3(0,1,1)),h13(i+vec3(1,1,1)),f.x),f.y),f.z); }
float vn2(vec2 p){ vec2 i=floor(p),f=fract(p); f=f*f*(3.-2.*f); return mix(mix(h12(i),h12(i+vec2(1,0)),f.x),mix(h12(i+vec2(0,1)),h12(i+vec2(1,1)),f.x),f.y); }
`;
export const FS_VERT = /* glsl */ `varying vec2 vUv; void main(){ vUv=uv; gl_Position=vec4(position.xy,0.,1.); }`;
export type { Matrix4, Quaternion, Texture };
