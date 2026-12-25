// Records how three.js lights spheres with the environment of src/render/env.ts, for the check EnvMatchesThree.
//   SIZE=1400x900 godot/tools/gpu-lock.sh godot/tools/offscreen.sh node godot/tools/envref.mjs     writes godot/goldens/env.json
import fs from 'node:fs';
import { ensureServer, launch, openGame, ROOT } from './webscene.mjs';

const stop = await ensureServer(), browser = await launch(), game = await openGame(browser);
const data = await game.page.evaluate(async () => {
  const code = await (await fetch('/src/render/env.ts')).text();
  const T = await import(code.match(/from "(\/[^"]*three\.js[^"]*)"/)[1]); // the copy of three.js the game uses
  const { EnvProbe } = await import('/src/render/env.ts'), { U } = await import('/src/render/shared.ts');
  const r = window.__echolot.renderer, N = 64;
  const unit = (x, y, z) => new T.Vector3(x, y, z).normalize();
  const cases = {
    // Earth fills half of the view, blue sky light, sun from the side
    orbit: { sky: [0.12, 0.13, 0.11], ground: [0.55, 0.62, 0.75], up: unit(0.3, 0.9, 0.3), sun: unit(0.8, 0.4, -0.2), sunColor: [10, 9.85, 9.55], cos: 0.54 },
    // On the Moon: hardly any sky, bright ground up to the horizon
    ground: { sky: [0.004, 0.004, 0.005], ground: [0.4, 0.38, 0.34], up: unit(-0.2, 1, 0.1), sun: unit(-0.5, 0.35, 0.6), sunColor: [10, 9.85, 9.55], cos: 0 },
  };
  const materials = [[1, 0], [0.5, 0], [0.1, 1], [0.3, 1], [0.5, 1], [0.8, 1], [1, 1]]; // roughness, metalness; all white
  const points = [[0, 0], [0.7, 0], [-0.7, 0], [0, 0.7], [0, -0.7], [0.45, 0.45], [-0.45, -0.45]]; // x, y of the normal as the camera at +Z sees it
  const target = new T.WebGLRenderTarget(N, N, { type: T.FloatType }), out = { materials, points, cases: {} };
  const camera = new T.OrthographicCamera(-1, 1, 1, -1, 0.1, 10); camera.position.z = 5; camera.updateMatrixWorld();
  if (r.capabilities.reversedDepthBuffer) camera.reversedDepth = true; camera.updateProjectionMatrix();
  for (const [name, c] of Object.entries(cases)) {
    U.uAmbSky.value.setRGB(...c.sky); U.uAmbGround.value.setRGB(...c.ground); U.uUp.value.copy(c.up); U.uSunDir.value.copy(c.sun); U.uSunColor.value.setRGB(...c.sunColor);
    const scene = new T.Scene(), probe = new EnvProbe(r);
    probe.planetDir.copy(c.up).negate(); probe.planetCos = c.cos; probe.update(scene, 1, true);
    const values = [];
    for (const [roughness, metalness] of materials) {
      const mesh = new T.Mesh(new T.SphereGeometry(1, 256, 128), new T.MeshStandardMaterial({ color: 0xffffff, roughness, metalness })); scene.add(mesh);
      r.setRenderTarget(target); r.setClearColor(0, 0); r.clear(); r.render(scene, camera);
      const px = new Float32Array(N * N * 4); r.readRenderTargetPixels(target, 0, 0, N, N, px);
      values.push(points.map(([x, y]) => { const o = (Math.floor((y + 1) / 2 * N) * N + Math.floor((x + 1) / 2 * N)) * 4; return [...px.slice(o, o + 3)]; }));
      scene.remove(mesh);
    }
    out.cases[name] = { ...c, up: c.up.toArray(), sun: c.sun.toArray(), values };
  }
  return out;
});
fs.writeFileSync(ROOT + '/godot/goldens/env.json', JSON.stringify({ about: 'godot/tools/envref.mjs: light from the surroundings on white spheres, values[material][point] = linear rgb. Pixel centres of a 64 x 64 picture, sphere fills it, camera at +Z', ...data }) + '\n');
if (game.errors.size) console.log([...game.errors]);
await game.close(); await browser.close(); stop();
