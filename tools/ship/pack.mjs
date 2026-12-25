// usage: node pack.mjs <work> <out.glb> [lod]
import fs from 'fs';
import { Document, NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS, KHRMaterialsEmissiveStrength, EXTTextureWebP, KHRMaterialsIOR } from '@gltf-transform/extensions';
import { meshopt } from '@gltf-transform/functions';
import { MeshoptEncoder, MeshoptDecoder } from 'meshoptimizer';
const [W, OUT, lod] = process.argv.slice(2); const S = lod ? '_lod' : '';
const g = JSON.parse(fs.readFileSync(`${W}/geo${S}.json`)); const bin = fs.readFileSync(`${W}/geo${S}.bin`);
const f32 = ([o, n]) => new Float32Array(bin.buffer.slice(bin.byteOffset + o, bin.byteOffset + o + n * 4));
const u32 = ([o, n]) => new Uint32Array(bin.buffer.slice(bin.byteOffset + o, bin.byteOffset + o + n * 4));
const u16 = ([o, n]) => new Uint16Array(bin.buffer.slice(bin.byteOffset + o, bin.byteOffset + o + n * 2));
const d = new Document(); d.getRoot().getAsset().generator = 'echolot tools/ship'; const b = d.createBuffer(); const sc = d.createScene('kormoran');
d.createExtension(EXTTextureWebP).setRequired(true); const ES = d.createExtension(KHRMaterialsEmissiveStrength);
const root = d.createNode(lod ? 'kormoran_lod1' : 'kormoran'); sc.addChild(root); d.getRoot().setDefaultScene(sc);
const tex = (n) => d.createTexture(n).setImage(fs.readFileSync(`${W}/${n}.webp`)).setMimeType('image/webp');
const pbr = (n) => { const o = tex(`${n}_orm${S}`); return d.createMaterial(n).setBaseColorTexture(tex(`${n}_base${S}`)).setMetallicRoughnessTexture(o).setOcclusionTexture(o).setNormalTexture(tex(`${n}_normal${S}`)).setMetallicFactor(1).setRoughnessFactor(1); };
const em = (n, col, str, t, base = [0.02, 0.02, 0.02, 1]) => { const m = d.createMaterial(n).setBaseColorFactor(base).setMetallicFactor(0).setRoughnessFactor(0.4).setEmissiveFactor(col).setExtension('KHR_materials_emissive_strength', ES.createEmissiveStrength().setEmissiveStrength(str)); if (t) m.setEmissiveTexture(tex(t)); return m; };
const mats = { hull: pbr('hull'), mech: pbr('mech') };
const M = {
  hull_static: mats.hull, hull_moving: mats.hull, mech_static: mats.mech, mech_moving: mats.mech, interior_dummy: mats.mech,
  canopy_glass: d.createMaterial('canopy_glass').setBaseColorFactor([0.012, 0.018, 0.02, 0.42]).setAlphaMode('BLEND').setMetallicFactor(0).setRoughnessFactor(0.04),
  engine_glow: em('engine_glow', [1, 0.62, 0.36], 0, null, [0.015, 0.013, 0.012, 1]).setDoubleSided(true), light_land: em('light_land', [1, 0.96, 0.88], 0, null, [0.55, 0.56, 0.58, 1]),
  light_nav: em('light_nav', [1, 1, 1], 3, 'pal_nav', [0.12, 0.12, 0.12, 1]), interior_glow: em('interior_glow', [1, 1, 1], 0.7, 'pal_int'),
};
let skin = null, jn = {};
if (g.groups.mech_moving) {
  const rig = d.createNode('rig'); root.addChild(rig); skin = d.createSkin('rig').setSkeleton(rig); const ibm = new Float32Array(16 * g.joints.length);
  g.joints.forEach((j, i) => { const n = d.createNode(j.name).setTranslation(j.t).setRotation(j.q); rig.addChild(n); skin.addJoint(n); jn[j.name] = n; ibm.set([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -j.pivot[0], -j.pivot[1], -j.pivot[2], 1], i * 16); });
  skin.setInverseBindMatrices(d.createAccessor().setType('MAT4').setArray(ibm).setBuffer(b));
}
for (const [n, e] of Object.entries(g.groups)) {
  const p = d.createPrimitive().setMaterial(M[n]).setIndices(d.createAccessor().setType('SCALAR').setArray(u32(e.idx)).setBuffer(b));
  const at = (s, t, a) => p.setAttribute(s, d.createAccessor().setType(t).setArray(a).setBuffer(b));
  at('POSITION', 'VEC3', f32(e.pos)); at('NORMAL', 'VEC3', f32(e.nrm)); if (n !== 'canopy_glass' && n !== 'engine_glow' && n !== 'light_land') at('TEXCOORD_0', 'VEC2', f32(e.uv));
  const node = d.createNode(n).setMesh(d.createMesh(n).addPrimitive(p)); root.addChild(node);
  if (n.endsWith('_moving')) { const j = u16(e.joint); const J = new Uint8Array(j.length * 4), w = new Uint8Array(j.length * 4); j.forEach((x, i) => { J[i * 4] = x - 1; w[i * 4] = 255; }); at('JOINTS_0', 'VEC4', J); p.setAttribute('WEIGHTS_0', d.createAccessor().setType('VEC4').setArray(w).setNormalized(true).setBuffer(b)); node.setSkin(skin); }
}
const qdir = (v) => { // rotate local -Z onto v, keep +Y up where possible
  const z = v.map((x) => -x); let up = Math.abs(v[1]) > 0.95 ? [0, 0, -1] : [0, 1, 0]; const cr = (a, c) => [a[1] * c[2] - a[2] * c[1], a[2] * c[0] - a[0] * c[2], a[0] * c[1] - a[1] * c[0]]; const nm = (a) => { const l = Math.hypot(...a); return a.map((q) => q / l); };
  const x = nm(cr(up, z)), y = cr(z, x); const m = [x, y, z], t = x[0] + y[1] + z[2]; let q;
  if (t > 0) { const s = Math.sqrt(t + 1) * 2; q = [(y[2] - z[1]) / s, (z[0] - x[2]) / s, (x[1] - y[0]) / s, s / 4]; } else if (x[0] > y[1] && x[0] > z[2]) { const s = Math.sqrt(1 + x[0] - y[1] - z[2]) * 2; q = [s / 4, (y[0] + x[1]) / s, (z[0] + x[2]) / s, (y[2] - z[1]) / s]; } else if (y[1] > z[2]) { const s = Math.sqrt(1 + y[1] - x[0] - z[2]) * 2; q = [(y[0] + x[1]) / s, s / 4, (z[1] + y[2]) / s, (z[0] - x[2]) / s]; } else { const s = Math.sqrt(1 + z[2] - x[0] - y[1]) * 2; q = [(z[0] + x[2]) / s, (z[1] + y[2]) / s, s / 4, (x[1] - y[0]) / s]; } return q;
};
if (!lod) for (const [n, [p, v]] of Object.entries(g.empties)) root.addChild(d.createNode(n).setTranslation(p).setRotation(qdir(v)));
if (skin) for (const c of g.clips) {
  if (lod && c.name !== 'gear' && c.name !== 'hatch') continue; const A = d.createAnimation(c.name); const T = d.createAccessor().setType('SCALAR').setArray(new Float32Array(c.times)).setBuffer(b);
  for (const [n, k] of Object.entries(c.tracks)) for (const [path, key, ty] of [['translation', 't', 'VEC3'], ['rotation', 'q', 'VEC4']]) {
    const s = d.createAnimationSampler().setInput(T).setOutput(d.createAccessor().setType(ty).setArray(new Float32Array(k[key].flat())).setBuffer(b)).setInterpolation('LINEAR'); A.addSampler(s).addChannel(d.createAnimationChannel().setTargetNode(jn[n]).setTargetPath(path).setSampler(s));
  }
}
await MeshoptEncoder.ready;
await d.transform(meshopt({ encoder: MeshoptEncoder, level: 'medium', quantizePosition: 16, quantizeTexcoord: 16, quantizeNormal: 12 }));
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.encoder': MeshoptEncoder, 'meshopt.decoder': MeshoptDecoder });
await io.write(OUT, d); console.log(OUT, (fs.statSync(OUT).size / 1e6).toFixed(2), 'MB');
