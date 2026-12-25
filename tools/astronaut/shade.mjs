// astronaut_lod1.glb -> astronaut_shade.glb: ein grobes Netz aus Stoff und harten Teilen, das nur den Schatten der Mitspieler wirft (docs/CREW.md 12). Nur Orte und Gelenke.
// usage: node shade.mjs [error]
import { NodeIO, PropertyType } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dedup, prune, weld, simplifyPrimitive, meshopt } from '@gltf-transform/functions';
import { MeshoptDecoder, MeshoptEncoder, MeshoptSimplifier } from 'meshoptimizer';
import fs from 'fs';
const O = new URL('../../public/assets/astronaut/', import.meta.url).pathname, error = +(process.argv[2] || .004);
await MeshoptDecoder.ready; await MeshoptEncoder.ready; await MeshoptSimplifier.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder, 'meshopt.encoder': MeshoptEncoder });
const doc = await io.read(O + 'astronaut_lod1.glb'), R = doc.getRoot(); doc.setLogger({ debug() {}, info() {}, warn: console.warn, error: console.error });
for (const a of R.listAnimations()) { a.listChannels().forEach((c) => c.dispose()); a.listSamplers().forEach((c) => c.dispose()); a.dispose(); } for (const t of R.listTextures()) t.dispose(); for (const m of R.listMaterials()) m.dispose();
const N = ['suit_soft', 'suit_hard'].map((n) => R.listNodes().find((x) => x.getMesh()?.getName() === n)); for (const n of R.listNodes()) if (n.getMesh() && !N.includes(n)) { n.getSkin()?.dispose(); n.getMesh().dispose(); }
const names = (n) => n.getSkin().listJoints().map((j) => j.getName()), J0 = names(N[0]), pos = [], jo = [], we = [], ix = []; let bind = null;
for (const n of N) { const B = n.getSkin().getInverseBindMatrices(), b = B.getElement(0, []), p = n.getMesh().listPrimitives()[0], P = p.getAttribute('POSITION'), J = p.getAttribute('JOINTS_0'), W = p.getAttribute('WEIGHTS_0'), I = p.getIndices(), map = names(n).map((x) => J0.indexOf(x)), at = pos.length / 3, v = [], m = []; if (map.includes(-1)) throw new Error('andere Gelenke');
  for (let i = 0; i < P.getCount(); i++) { P.getElement(i, v); pos.push(v[0] * b[0] + b[12], v[1] * b[5] + b[13], v[2] * b[10] + b[14]); J.getElement(i, v); jo.push(...v.map((x) => map[x])); W.getElement(i, v); we.push(...v); } for (let i = 0; i < I.getCount(); i++) ix.push(I.getScalar(i) + at);
  /* Quantelmaß aus den Bindematrizen nehmen; danach müssen beide Netze dieselben haben */ const all = []; for (let i = 0; i < B.getCount(); i++) { B.getElement(i, m); const q = [0, 1, 2].map((c) => m.slice(c * 4, c * 4 + 4).map((x) => x / b[c * 5])), t = [0, 1, 2, 3].map((r) => m[12 + r] - q[0][r] * b[12] - q[1][r] * b[13] - q[2][r] * b[14]); all[map[i]] = [...q[0], ...q[1], ...q[2], ...t]; } if (bind) { const d = Math.max(...all.flatMap((a, i) => a.map((x, k) => Math.abs(x - bind[i][k])))); if (d > .002) throw new Error('Bindung weicht ab: ' + d); } else bind = all; }
const buf = R.listBuffers()[0], acc = (t, a) => doc.createAccessor().setType(t).setArray(a).setBuffer(buf), prim = doc.createPrimitive().setAttribute('POSITION', acc('VEC3', new Float32Array(pos))).setAttribute('JOINTS_0', acc('VEC4', new Uint8Array(jo))).setAttribute('WEIGHTS_0', acc('VEC4', new Float32Array(we))).setIndices(acc('SCALAR', new Uint32Array(ix)));
N[1].getSkin().dispose(); N[1].getMesh().dispose(); N[1].dispose(); N[0].getMesh().dispose(); N[0].setName('schatten').setMesh(doc.createMesh('schatten').addPrimitive(prim)); const B = N[0].getSkin().getInverseBindMatrices(); bind.forEach((m, i) => B.setElement(i, m));
await doc.transform(weld()); simplifyPrimitive(prim, { simplifier: MeshoptSimplifier, ratio: .02, error, lockBorder: false });
await doc.transform(dedup({ propertyTypes: [PropertyType.ACCESSOR] }), prune({ keepLeaves: true, keepAttributes: true }), meshopt({ encoder: MeshoptEncoder, level: 'medium', quantizePosition: 14, quantizeWeight: 8 }));
await io.write(O + 'astronaut_shade.glb', doc); console.log('Dreiecke', ix.length / 3, '->', R.listMeshes()[0].listPrimitives()[0].getIndices().getCount() / 3, (fs.statSync(O + 'astronaut_shade.glb').size / 1024).toFixed(0) + ' KB');
