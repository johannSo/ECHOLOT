// usage: node pack.mjs <work> <out.glb>
import fs from 'fs';
import { Document, NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS, KHRMaterialsEmissiveStrength, EXTTextureWebP } from '@gltf-transform/extensions';
import { meshopt } from '@gltf-transform/functions';
import { MeshoptEncoder, MeshoptDecoder } from 'meshoptimizer';
const [W, OUT] = process.argv.slice(2), prims = JSON.parse(fs.readFileSync(`${W}/geo.json`)), bin = fs.readFileSync(`${W}/geo.bin`);
const arr = (T, r) => { const [o, n] = r; return new T(bin.buffer.slice(bin.byteOffset + o, bin.byteOffset + o + n * 4)); };
const d = new Document(); d.getRoot().getAsset().generator = 'echolot tools/cockpit'; const b = d.createBuffer(), sc = d.createScene('cockpit'); d.getRoot().setDefaultScene(sc); d.createExtension(EXTTextureWebP).setRequired(true); const ES = d.createExtension(KHRMaterialsEmissiveStrength);
const root = d.createNode('cockpit'); sc.addChild(root); const cache = {}; const tex = (n) => (cache[n] ??= d.createTexture(n).setImage(fs.readFileSync(`${W}/${n}.webp`)).setMimeType('image/webp')); const mats = {};
const lit = (m) => { m.setOcclusionTexture(tex('light')); m.getOcclusionTextureInfo().setTexCoord(1); return m; };
const pbr = (n, t) => lit(d.createMaterial(n).setBaseColorTexture(tex(`${t}_base`)).setMetallicRoughnessTexture(tex(`${t}_orm`)).setNormalTexture(tex(`${t}_normal`)).setMetallicFactor(1).setRoughnessFactor(1));
const em = (m, c, s) => m.setEmissiveFactor(c).setExtension('KHR_materials_emissive_strength', ES.createEmissiveStrength().setEmissiveStrength(s));
const mat = (n) => (mats[n] ??= n === 'atlas' ? pbr('panel', 'panel') : ['paint', 'quilt', 'blanket', 'canvas'].includes(n) ? pbr(n, n)
  : n === 'glass' ? d.createMaterial('glass').setBaseColorTexture(tex('glass_base')).setAlphaMode('BLEND').setRoughnessFactor(0.35).setMetallicFactor(0)
  : n === 'screen' ? em(d.createMaterial('screen').setBaseColorFactor([0.004, 0.005, 0.006, 1]).setRoughnessFactor(0.16).setMetallicFactor(0), [1, 1, 1], 0)
  : n === 'flood_lamps' ? em(d.createMaterial(n).setBaseColorFactor([0.7, 0.68, 0.62, 1]).setRoughnessFactor(0.5).setMetallicFactor(0), [1, 0.72, 0.46], 0)
  : em(d.createMaterial(n.slice(4)).setBaseColorTexture(tex('panel_base')).setBaseColorFactor([0.16, 0.16, 0.16, 1]).setEmissiveTexture(tex('panel_base')).setRoughnessFactor(0.4).setMetallicFactor(0), [1, 1, 1], 0));
const count = {}; for (const p of prims) count[p.node] = (count[p.node] ?? 0) + 1;
for (const p of prims) {
  const q = d.createPrimitive().setMaterial(mat(p.mat)).setIndices(d.createAccessor().setType('SCALAR').setArray(arr(Uint32Array, p.idx)).setBuffer(b)); const at = (s, t, r) => q.setAttribute(s, d.createAccessor().setType(t).setArray(arr(Float32Array, r)).setBuffer(b));
  at('POSITION', 'VEC3', p.pos); at('NORMAL', 'VEC3', p.nrm); if (!['screen', 'flood_lamps'].includes(p.mat)) at('TEXCOORD_0', 'VEC2', p.uv0); else if (p.mat === 'screen') at('TEXCOORD_0', 'VEC2', p.uv0); if (['atlas', 'paint', 'quilt', 'blanket', 'canvas'].includes(p.mat)) at('TEXCOORD_1', 'VEC2', p.uv1);
  if (p.col) { const c = arr(Float32Array, p.col), n = c.length / 3, o = new Uint8Array(n * 4); for (let i = 0; i < n; i++) { for (let k = 0; k < 3; k++) o[i * 4 + k] = Math.round(c[i * 3 + k] * 255); o[i * 4 + 3] = 255; } q.setAttribute('COLOR_0', d.createAccessor().setType('VEC4').setArray(o).setNormalized(true).setBuffer(b)); }
  const name = p.node === 'static' ? `cabin_${p.mat === 'atlas' ? 'panel' : p.mat}` : count[p.node] > 1 ? `${p.node}_${p.mat}` : p.node; root.addChild(d.createNode(name).setTranslation(p.t).setMesh(d.createMesh(name).addPrimitive(q)));
}
await MeshoptEncoder.ready; await d.transform(meshopt({ encoder: MeshoptEncoder, level: 'medium', quantizePosition: 16, quantizeTexcoord: 16, quantizeNormal: 10 }));
await new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.encoder': MeshoptEncoder, 'meshopt.decoder': MeshoptDecoder }).write(OUT, d);
console.log(OUT, (fs.statSync(OUT).size / 1e6).toFixed(2), 'MB', d.getRoot().listNodes().map((n) => n.getName()).join(' ')); for (const t of d.getRoot().listTextures()) console.log(' ', t.getName(), t.getSize().join('x'), (t.getImage().byteLength / 1e3).toFixed(0) + ' kB');
