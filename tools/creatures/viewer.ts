/** Kreaturen-Prüfstand: viewer.html?c=<name>. Automation: await window.ready; await window.shot({t,cam,look,fov}). */
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { MeshoptDecoder } from 'three/examples/jsm/libs/meshopt_decoder.module.js';
import { FullScreenQuad } from 'three/examples/jsm/postprocessing/Pass.js';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { SCENES, SceneKit } from './scenes';
import { beatPhase, pulse } from '../../src/entities/creatures/rhythm';
import type { CreatureCtx } from '../../src/entities/creatures/types';

const q = new URLSearchParams(location.search), name = q.get('c') ?? 'eur_singer', auto = q.has('auto');
const canvas = document.getElementById('c') as HTMLCanvasElement;
const renderer = new THREE.WebGLRenderer({ canvas, antialias: false, preserveDrawingBuffer: true, reversedDepthBuffer: true });
renderer.setPixelRatio(auto ? 1 : Math.min(devicePixelRatio, 1.5));
renderer.toneMapping = THREE.AgXToneMapping;
// like the engine: everything blends in linear HDR, tone mapping comes last
const hdr = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType, samples: 4, depthTexture: new THREE.DepthTexture(4, 4, THREE.FloatType) });
const quad = new FullScreenQuad(new THREE.ShaderMaterial({ depthTest: false, uniforms: { t: { value: hdr.texture } }, vertexShader: 'varying vec2 u; void main(){ u = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }', fragmentShader: 'uniform sampler2D t; varying vec2 u; void main(){ gl_FragColor = vec4(texture2D(t, u).rgb, 1.0);\n#include <tonemapping_fragment>\n#include <colorspace_fragment>\n}' }));
const draw = () => { renderer.info.autoReset = false; renderer.info.reset(); renderer.setRenderTarget(hdr); renderer.render(scene, camera); const s = { calls: renderer.info.render.calls, geo: renderer.info.memory.geometries, tex: renderer.info.memory.textures, tris: renderer.info.render.triangles }; renderer.setRenderTarget(null); quad.render(renderer); return s; };
const gltf = new GLTFLoader(); gltf.setMeshoptDecoder(MeshoptDecoder);
const scene = new THREE.Scene(), camera = new THREE.PerspectiveCamera(50, 1, 0.05, 20000);
document.getElementById('h')!.innerHTML = auto ? '' : Object.keys(SCENES).map((k) => `<a href="?c=${k}">${k}</a>`).join('');
const size = () => { renderer.setSize(innerWidth, innerHeight, false); camera.aspect = innerWidth / innerHeight; camera.updateProjectionMatrix(); const d = renderer.getDrawingBufferSize(new THREE.Vector2()); hdr.setSize(d.x, d.y); };
size(); addEventListener('resize', size);

let kit: SceneKit; let time = 0;
const ctx: CreatureCtx = { time: 0, pulse: 0, beatPhase: 0, playerPos: new THREE.Vector3(), lampPos: new THREE.Vector3(), lampDir: new THREE.Vector3(0, 0, -1), lampOn: true, mood: 'calm' };
function advance(dt: number) {
  time += dt; ctx.time = time; ctx.pulse = pulse(time, kit.voices); ctx.beatPhase = beatPhase(time);
  camera.updateMatrixWorld();
  ctx.playerPos.copy(camera.position); ctx.lampPos.copy(camera.position); camera.getWorldDirection(ctx.lampDir);
  kit.update?.(dt, ctx, camera); kit.creature.update(dt, ctx);
}
interface Shot { t?: number; cam?: number[]; look?: number[]; fov?: number; mood?: CreatureCtx['mood']; lamp?: boolean; exposure?: number; step?: number }
const w = window as unknown as Record<string, unknown>;
w.shot = async (s: Shot) => {
  if (s.fov) { camera.fov = s.fov; camera.updateProjectionMatrix(); }
  if (s.cam) camera.position.fromArray(s.cam); if (s.look) camera.lookAt(new THREE.Vector3().fromArray(s.look));
  if (s.mood) ctx.mood = s.mood; if (s.lamp !== undefined) ctx.lampOn = s.lamp; if (s.exposure) renderer.toneMappingExposure = s.exposure;
  const target = s.t ?? time; const step = s.step ?? 1 / 20; if (target > time) while (time < target - 1e-6) advance(Math.min(step, target - time)); else advance(0);
  return { ...draw(), time };
};
w.eval_ = (code: string) => new Function('kit', 'THREE', 'camera', 'ctx', 'scene', code)(kit, THREE, camera, ctx, scene);
w.ready = (async () => {
  const t0 = performance.now(); kit = await SCENES[name]({ scene, renderer, camera, gltf, base: '/assets/creatures/' });
  renderer.toneMappingExposure = kit.exposure ?? 1; scene.add(kit.creature.object);
  camera.fov = kit.fov ?? 50; camera.position.copy(kit.cam); camera.lookAt(kit.look); size();
  if (!auto) {
    const o = new OrbitControls(camera, canvas); o.target.copy(kit.look); let last = performance.now();
    renderer.setAnimationLoop((n) => { const dt = Math.min(0.1, (n - last) / 1000); last = n; o.update(); advance(dt); draw(); });
  }
  return performance.now() - t0;
})();
