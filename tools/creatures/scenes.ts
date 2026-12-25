import * as THREE from 'three';
import type { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import type { Creature, CreatureCtx } from '../../src/entities/creatures/types';
import { EurSinger } from '../../src/entities/creatures/eur_singer';
import { EurGrazer } from '../../src/entities/creatures/eur_grazer';
import { EncFan } from '../../src/entities/creatures/enc_fan';
import { VenusFilament } from '../../src/entities/creatures/venus_filament';
import { MarsMat } from '../../src/entities/creatures/mars_mat';
import { TitFilm } from '../../src/entities/creatures/tit_film';
import { TriChoir } from '../../src/entities/creatures/tri_choir';
import { JupFloater } from '../../src/entities/creatures/jup_floater';
import type { Medium } from '../../src/entities/creatures/flesh';

export interface Env { scene: THREE.Scene; renderer: THREE.WebGLRenderer; camera: THREE.PerspectiveCamera; gltf: GLTFLoader; base: string }
export interface SceneKit {
  creature: Creature; cam: THREE.Vector3; look: THREE.Vector3; voices: number; exposure?: number; fov?: number;
  update?(dt: number, ctx: CreatureCtx, cam: THREE.PerspectiveCamera): void;
}
const V = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);

/** lake under Europa's ice: only the capsule's lamps, blue-green extinction, marine snow */
function lake(env: Env, medium: Medium, off = 1.5, power = 34) {
  const { scene } = env;
  medium.extinction.set(0.085, 0.045, 0.04); medium.inscatter.setRGB(0.0010, 0.0042, 0.0075);
  scene.background = medium.inscatter.clone();
  scene.add(new THREE.HemisphereLight(0x88b0c8, 0x203040, 0.05));
  const lamps: THREE.SpotLight[] = [];
  for (const sx of [-1, 1]) {
    const l = new THREE.SpotLight(0xfff0dd, power, 60, 0.75, 0.8, 1.7); l.userData.off = V(sx * off, off * 0.35, -0.1);
    scene.add(l, l.target); lamps.push(l);
  }
  const n = 1400, p = new Float32Array(n * 3); for (let i = 0; i < n * 3; i++) p[i] = (Math.random() - 0.5) * 22;
  const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.BufferAttribute(p, 3));
  const snow = new THREE.Points(g, new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, uniforms: { uC: { value: V(0, 0, 0) } },
    vertexShader: `uniform vec3 uC; varying float a; void main(){ vec3 q = mod(position - uC + 11.0, 22.0) - 11.0; vec4 m = viewMatrix * vec4(q + uC,1.0); gl_Position = projectionMatrix*m; float d=-m.z; gl_PointSize = clamp(9.0/d, 1.0, 6.0); a = min(1.0, 9.0/d)*exp(-d*0.12)*smoothstep(0.3,1.5,d); }`,
    fragmentShader: `varying float a; void main(){ float r = length(gl_PointCoord-0.5)*2.0; gl_FragColor = vec4(vec3(0.5,0.62,0.66)*a*0.22*(1.0-smoothstep(0.3,1.0,r)),1.0); }`,
  })); snow.frustumCulled = false; scene.add(snow);
  return (_dt: number, ctx: CreatureCtx, cam: THREE.PerspectiveCamera) => {
    for (const l of lamps) { l.position.copy(l.userData.off).applyMatrix4(cam.matrixWorld); l.target.position.set(l.userData.off.x * 0.5, 0, -4).applyMatrix4(cam.matrixWorld); l.visible = true; l.intensity = ctx.lampOn ? power : 0; l.target.updateMatrixWorld(); }
    medium.inscatter.setRGB(0.0010, 0.0042, 0.0075).multiplyScalar(ctx.lampOn ? 1 : 0.12); (scene.background as THREE.Color).copy(medium.inscatter);
    (snow.material as THREE.ShaderMaterial).uniforms.uC.value.copy(cam.position);
  };
}

/** 1 bar level of Jupiter: ochre haze, cloud decks, soft but directional sun */
function jupiterAir(env: Env, medium: Medium, sun = V(-0.55, 0.42, -0.72)) {
  const { scene } = env; medium.extinction.set(0.00085, 0.0010, 0.00125); medium.inscatter.setRGB(0.42, 0.30, 0.18);
  sun.normalize(); const l = new THREE.DirectionalLight(0xfff0d8, 4.2); l.position.copy(sun).multiplyScalar(1000); scene.add(l);
  scene.add(new THREE.HemisphereLight(0xd8bf98, 0x7a4c2c, 1.1));
  const sky = new THREE.Mesh(new THREE.SphereGeometry(9000, 48, 32), new THREE.ShaderMaterial({ side: THREE.BackSide, depthWrite: false, uniforms: { s: { value: sun } },
    vertexShader: 'varying vec3 d; void main(){ d = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position + cameraPosition, 1.0); }',
    fragmentShader: `uniform vec3 s; varying vec3 d; float h(vec2 p){ return fract(sin(dot(p, vec2(127.1,311.7)))*43758.5); } float n(vec2 p){ vec2 i=floor(p),f=fract(p); f=f*f*(3.-2.*f); return mix(mix(h(i),h(i+vec2(1,0)),f.x),mix(h(i+vec2(0,1)),h(i+vec2(1,1)),f.x),f.y);} float fb(vec2 p){ float a=.5,r=0.; for(int i=0;i<6;i++){ r+=a*n(p); p=p*2.03+7.; a*=.5;} return r; }
      void main(){ vec3 v = normalize(d); vec3 c = mix(vec3(0.44,0.32,0.19), vec3(0.36,0.29,0.20), smoothstep(0.0,0.8,v.y)); c = mix(c, vec3(0.30,0.17,0.10), smoothstep(0.0,-0.7,v.y));
        float yy = abs(v.y) + 0.07; vec2 q = v.xz / yy; float k = fb(q * vec2(0.5, 1.3) + fb(q*1.7)*0.8); float w = smoothstep(0.02,0.25,abs(v.y)); c = mix(c, v.y > 0.0 ? vec3(0.66,0.56,0.42) : vec3(0.55,0.36,0.22), smoothstep(0.42,0.72,k)*0.6*w);
        float g = max(dot(v,s),0.0); c += vec3(1.0,0.82,0.55)*(0.35*pow(g,6.0)+1.2*pow(g,60.0)); gl_FragColor = vec4(c,1.0);
        #include <tonemapping_fragment>
        #include <colorspace_fragment>
      }` })); sky.frustumCulled = false; sky.renderOrder = -10; scene.add(sky);
}

export const SCENES: Record<string, (e: Env) => Promise<SceneKit>> = {
  async jup_floater(env) {
    const c = await JupFloater.load(env.base, env.gltf, {}); jupiterAir(env, c.medium);
    return { creature: c, cam: V(120, -40, 330), look: V(0, -30, 0), voices: 1, exposure: 0.85 };
  },
  async eur_grazer(env) {
    const h = (x: number, z: number) => 0.10 * Math.sin(x * 0.9 + 1) * Math.cos(z * 0.8) + 0.05 * Math.sin(x * 2.3 + z * 1.7);
    const c = await EurGrazer.load(env.base, env.gltf, { ceiling: h }); const up = lake(env, c.medium, 0.35, 2.2);
    const g = new THREE.PlaneGeometry(40, 40, 200, 200); g.rotateX(Math.PI / 2); const p = g.attributes.position; for (let i = 0; i < p.count; i++) p.setY(i, h(p.getX(i), p.getZ(i)) + 0.006 * Math.sin(p.getX(i) * 31) * Math.sin(p.getZ(i) * 27)); g.computeVertexNormals();
    const nt = await new THREE.TextureLoader().loadAsync(env.base + 'flesh_normal.webp'); nt.wrapS = nt.wrapT = THREE.RepeatWrapping; nt.repeat.set(9, 9);
    const ice = new THREE.MeshStandardMaterial({ color: 0x7e9aa8, roughness: 0.5, bumpMap: nt, bumpScale: 3 }); ice.onBeforeCompile = (s) => { s.uniforms.k = { value: c.medium.extinction }; s.uniforms.i = { value: c.medium.inscatter }; s.fragmentShader = s.fragmentShader.replace('void main() {', 'uniform vec3 k, i; void main() {').replace('#include <opaque_fragment>', '#include <opaque_fragment>\n vec3 T_ = exp(-k * length(vViewPosition)); gl_FragColor.rgb = gl_FragColor.rgb * T_ + i * (1.0 - T_);'); };
    env.scene.add(new THREE.Mesh(g, ice));
    return { creature: c, cam: V(1.5, -1.2, 1.5), look: V(0, -0.2, 0), voices: 1, exposure: 1, update: up };
  },
  async venus_filament(env) {
    const c = await VenusFilament.load(env.base, env.gltf, {}); c.medium.extinction.set(0.035, 0.040, 0.055); c.medium.inscatter.setRGB(0.62, 0.47, 0.23); const { scene } = env;
    const s = new THREE.DirectionalLight(0xffe8bf, 2.2); s.position.set(0.3, 1, -0.5); scene.add(s, new THREE.HemisphereLight(0xffe2ab, 0xb98a4c, 2.2));
    const sky = new THREE.Mesh(new THREE.SphereGeometry(9000, 32, 24), new THREE.ShaderMaterial({ side: THREE.BackSide, depthWrite: false, vertexShader: 'varying vec3 d; void main(){ d = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position + cameraPosition, 1.0); }',
      fragmentShader: `varying vec3 d; void main(){ vec3 v = normalize(d); vec3 c = mix(vec3(0.62,0.47,0.23), vec3(0.80,0.66,0.40), smoothstep(-0.1,0.9,v.y)); c = mix(c, vec3(0.42,0.27,0.11), smoothstep(0.1,-0.9,v.y)); c += vec3(0.5,0.42,0.28)*pow(max(dot(v,normalize(vec3(0.3,1.0,-0.5))),0.0),5.0); gl_FragColor = vec4(c,1.0);
        #include <tonemapping_fragment>
        #include <colorspace_fragment>
      }` })); sky.frustumCulled = false; sky.renderOrder = -10; scene.add(sky);
    return { creature: c, cam: V(0, 0, 0), look: V(0, 0, -5), voices: 1, exposure: 0.95 };
  },
  async enc_fan(env) {
    const w = (x: number, y: number) => 0.35 * Math.sin(x * 0.7 + 1) * Math.cos(y * 0.6) + 0.10 * Math.sin(x * 2.1 + y * 1.3) + 0.05 * Math.sin(y * 4.1 - x * 1.2);
    const c = await EncFan.load(env.base, env.gltf, { wallAt: w }); const { scene } = env; c.medium.extinction.set(0.03, 0.028, 0.026); c.medium.inscatter.setRGB(0.010, 0.014, 0.018); scene.background = c.medium.inscatter.clone();
    const g = new THREE.PlaneGeometry(30, 20, 150, 100); const p = g.attributes.position; for (let i = 0; i < p.count; i++) p.setZ(i, w(p.getX(i), p.getY(i)) + 0.008 * Math.sin(p.getX(i) * 23 + p.getY(i) * 11) * Math.sin(p.getY(i) * 19)); g.computeVertexNormals();
    const nt = await new THREE.TextureLoader().loadAsync(env.base + 'flesh_normal.webp'); nt.wrapS = nt.wrapT = THREE.RepeatWrapping; nt.repeat.set(7, 5);
    scene.add(new THREE.Mesh(g, new THREE.MeshStandardMaterial({ color: 0x9fb8c4, roughness: 0.45, bumpMap: nt, bumpScale: 1.6 })), new THREE.HemisphereLight(0xa8c8e0, 0x304050, 0.25));
    const l = new THREE.SpotLight(0xfff0dd, 4, 40, 0.7, 0.8, 1.7); scene.add(l, l.target); const back = new THREE.SpotLight(0xcfe4f5, 26, 40, 0.8, 0.9, 1.6); back.position.set(-3, 9, 1.5); back.target.position.set(0, 0, 0.6); scene.add(back, back.target);
    return { creature: c, cam: V(0, 0.2, 3.2), look: V(0, 0.4, 0), voices: 2, exposure: 1, update: (_d, x, cam) => { l.position.set(0.3, 0.25, 0).applyMatrix4(cam.matrixWorld); l.target.position.set(0, 0, -4).applyMatrix4(cam.matrixWorld); l.target.updateMatrixWorld(); l.intensity = x.lampOn ? 4 : 0; } };
  },
  async mars_mat(env) {
    const { scene } = env; const nz = (x: number, y: number) => 0.10 * Math.sin(x * 1.9 + 0.4) * Math.cos(y * 1.6) + 0.045 * Math.sin(x * 4.3 + y * 3.1) + 0.02 * Math.sin(y * 9.7 - x * 5.0) + 0.008 * Math.sin(x * 21 + 2 * Math.sin(y * 13)) - 0.10 * y;
    const surface = (u: number, v: number, p: THREE.Vector3, n: THREE.Vector3) => { const x = (u - 0.5) * 3.2, y = (v - 0.5) * 2.4 + 1.5, e = 0.01; p.set(x, y, nz(x, y)); n.set(-(nz(x + e, y) - nz(x - e, y)) / (2 * e), -(nz(x, y + e) - nz(x, y - e)) / (2 * e), 1).normalize(); };
    const c = await MarsMat.load(env.base, env.gltf, { surface }); scene.background = new THREE.Color(0.10, 0.055, 0.032);
    const g = new THREE.PlaneGeometry(9, 6, 180, 120); const p = g.attributes.position; for (let i = 0; i < p.count; i++) { const x = p.getX(i), y = p.getY(i) + 1.8; p.setXYZ(i, x, y, nz(x, y)); } g.computeVertexNormals();
    const nt = await new THREE.TextureLoader().loadAsync(env.base + 'flesh_normal.webp'); nt.wrapS = nt.wrapT = THREE.RepeatWrapping; nt.repeat.set(5, 3.4);
    scene.add(new THREE.Mesh(g, new THREE.MeshStandardMaterial({ color: 0x6b4634, roughness: 0.95, bumpMap: nt, bumpScale: 9 })), new THREE.HemisphereLight(0xe0b48c, 0x8a5a3c, 0.10));
    const l = new THREE.SpotLight(0xfff0dd, 11, 40, 0.62, 0.8, 1.7); scene.add(l, l.target);
    return { creature: c, cam: V(0, 1.6, 2.4), look: V(0, 1.5, 0), voices: 1, exposure: 1, update: (_d, x, cam) => { l.position.set(0.12, 0.1, 0).applyMatrix4(cam.matrixWorld); l.target.position.set(0, 0, -4).applyMatrix4(cam.matrixWorld); l.target.updateMatrixWorld(); l.intensity = x.lampOn ? 11 : 0; } };
  },
  async tit_film(env) {
    const { scene } = env; const c = await TitFilm.load(env.base, env.gltf, {}); c.medium.extinction.set(0.0016, 0.0022, 0.0034); c.medium.inscatter.copy(c.sky.horizon);
    scene.add(new THREE.HemisphereLight(0xffc27a, 0x3a2410, 1.5)); const s = new THREE.DirectionalLight(0xffcf90, 0.35); s.position.set(-0.6, 0.6, -0.8); scene.add(s);
    const skyF = 'vec3 skyT(vec3 d){ return mix(vec3(0.52,0.31,0.12), vec3(0.30,0.17,0.065), 1.0 - exp(-3.2 * abs(d.y))); }', OUT = '#include <tonemapping_fragment>\n#include <colorspace_fragment>\n';
    const sky = new THREE.Mesh(new THREE.SphereGeometry(9000, 32, 24), new THREE.ShaderMaterial({ side: THREE.BackSide, depthWrite: false, vertexShader: 'varying vec3 d; void main(){ d = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position + cameraPosition, 1.0); }', fragmentShader: skyF + 'varying vec3 d; void main(){ gl_FragColor = vec4(skyT(normalize(d)), 1.0);\n' + OUT + '}' })); sky.frustumCulled = false; sky.renderOrder = -10; scene.add(sky);
    const sw = 'float sea(vec2 p){ return 0.045*sin(dot(vec2(0.9,0.43),p)*6.28318/9.0-uTime*1.35*6.28318/9.0)+0.018*sin(dot(vec2(0.5,0.87),p)*6.28318/4.3-uTime*0.95*6.28318/4.3)+0.006*sin(dot(vec2(-0.3,0.95),p)*6.28318/2.1-uTime*0.66*6.28318/2.1); }';
    const g = new THREE.PlaneGeometry(500, 500, 220, 220); g.rotateX(-Math.PI / 2); const p = g.attributes.position; for (let i = 0; i < p.count; i++) { const x = p.getX(i) / 250, z = p.getZ(i) / 250; p.setX(i, 250 * x * Math.abs(x) ** 1.2 * 4); p.setZ(i, 250 * z * Math.abs(z) ** 1.2 * 4); }
    const T = { value: 0 }; scene.add(new THREE.Mesh(g, new THREE.ShaderMaterial({ uniforms: { uTime: T }, vertexShader: 'uniform float uTime; varying vec3 w;' + sw + 'void main(){ w = position; w.y = sea(w.xz); gl_Position = projectionMatrix * viewMatrix * vec4(w, 1.0); }',
      fragmentShader: 'uniform float uTime; varying vec3 w;' + skyF + sw + 'void main(){ vec3 V = normalize(cameraPosition - w); float e = 0.05; vec3 n = normalize(vec3(sea(w.xz) - sea(w.xz + vec2(e, 0.0)), e, sea(w.xz) - sea(w.xz + vec2(0.0, e)))); float f = 0.016 + 0.984 * pow(1.0 - max(dot(n, V), 0.0), 5.0); vec3 c = mix(vec3(0.030, 0.017, 0.008), skyT(reflect(-V, n)), f); c = mix(c, vec3(0.52,0.31,0.12), 1.0 - exp(-length(w - cameraPosition) * 0.0024)); gl_FragColor = vec4(c, 1.0);\n' + OUT + '}' })));
    return { creature: c, cam: V(0, 1.7, 9), look: V(0, 0.2, 0), voices: 3, exposure: 1.5, update: (_d, x) => { T.value = x.time; } };
  },
  async tri_choir(env) {
    const { scene } = env; const c = await TriChoir.load(env.base, env.gltf, {}); scene.background = new THREE.Color(0, 0, 0);
    const g = new THREE.PlaneGeometry(6000, 6000, 120, 120); g.rotateX(-Math.PI / 2); scene.add(new THREE.Mesh(g, new THREE.MeshStandardMaterial({ color: 0xc9b3a4, roughness: 1 })));
    const s = new THREE.DirectionalLight(0xfff6ea, 0.10); s.position.set(-0.7, 0.35, -0.6); scene.add(s, new THREE.HemisphereLight(0x8fb0d8, 0x201a18, 0.012));
    const n = 1800, p = new Float32Array(n * 3), k = new Float32Array(n * 3); for (let i = 0; i < n; i++) { const z = Math.random() * 1.02 - 0.02, a = Math.random() * 6.283, q = Math.sqrt(1 - z * z); p.set([q * Math.cos(a) * 9000, z * 9000, q * Math.sin(a) * 9000], i * 3); const b = 0.03 + 0.8 * Math.random() ** 9; k.set([b, b, b * 1.05], i * 3); }
    const sg = new THREE.BufferGeometry(); sg.setAttribute('position', new THREE.BufferAttribute(p, 3)); sg.setAttribute('color', new THREE.BufferAttribute(k, 3)); scene.add(new THREE.Points(sg, new THREE.PointsMaterial({ size: 1.6, sizeAttenuation: false, vertexColors: true })));
    return { creature: c, cam: V(0, 1.7, 0), look: V(0, 0.6, -10), voices: 5, exposure: 2.2 };
  },
  async eur_singer(env) {
    const c = await EurSinger.load(env.base, env.gltf, { count: 5, radius: 24 });
    return { creature: c, cam: V(0, 0, 0), look: V(0, 0, -5), voices: 1, exposure: 1, update: lake(env, c.medium) };
  },
};
