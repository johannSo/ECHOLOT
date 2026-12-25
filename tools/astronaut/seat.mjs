// astronaut.glb -> astronaut_seat.glb: harte Teile der Sitzenden für die Kabine (docs/CREW.md 12). Ohne Rucksack, schonend verkleinert, ohne Bilder und Bewegungen: Die kommen, wie alles andere, aus astronaut_lod1.glb.
// usage: node seat.mjs [error]
import { NodeIO, PropertyType } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dedup, prune, weld, simplifyPrimitive, meshopt } from '@gltf-transform/functions';
import { MeshoptDecoder, MeshoptEncoder, MeshoptSimplifier } from 'meshoptimizer';
import fs from 'fs';
const O = new URL('../../public/assets/astronaut/', import.meta.url).pathname, error = +(process.argv[2] || .0012);
await MeshoptDecoder.ready; await MeshoptEncoder.ready; await MeshoptSimplifier.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder, 'meshopt.encoder': MeshoptEncoder });
const doc = await io.read(O + 'astronaut.glb'), R = doc.getRoot(); doc.setLogger({ debug() {}, info() {}, warn: console.warn, error: console.error });
for (const a of R.listAnimations()) { a.listChannels().forEach((c) => c.dispose()); a.listSamplers().forEach((c) => c.dispose()); a.dispose(); } for (const t of R.listTextures()) t.dispose(); for (const m of R.listMaterials()) m.dispose();
const count = () => Object.fromEntries(R.listMeshes().map((m) => [m.getName(), m.listPrimitives().reduce((s, p) => s + p.getIndices().getCount() / 3, 0)]));
for (const n of R.listNodes()) { const m = n.getMesh(); if (m && m.getName() !== 'suit_hard') { n.getSkin()?.dispose(); m.dispose(); } }
for (const n of R.listNodes()) if (n.getMesh()?.getName() === 'suit_hard') {
  const b = n.getSkin().getInverseBindMatrices().getElement(0, []), p = n.getMesh().listPrimitives()[0], P = p.getAttribute('POSITION'), I = p.getIndices(), keep = [], v = [];
  const pack = (i) => { P.getElement(i, v); const x = v[0] * b[0] + b[12], y = v[1] * b[5] + b[13], z = v[2] * b[10] + b[14]; return z > .144 && y > .98 && Math.hypot(x, y - 1.685, z) > .205; };
  for (let i = 0; i < I.getCount(); i += 3) { const t = [0, 1, 2].map((k) => I.getScalar(i + k)); if (!t.every(pack)) keep.push(...t); } I.setArray(new Uint32Array(keep));
  /* zurück in echte Meter, sonst rechnet der Packer das alte Quantelmaß doppelt ein: Maß aus den Punkten in die Bindematrizen */ const F = new Float32Array(P.getCount() * 3); for (let i = 0; i < P.getCount(); i++) { P.getElement(i, v); F.set([v[0] * b[0] + b[12], v[1] * b[5] + b[13], v[2] * b[10] + b[14]], i * 3); } P.setNormalized(false).setArray(F);
  const B = n.getSkin().getInverseBindMatrices(), m = []; for (let i = 0; i < B.getCount(); i++) { B.getElement(i, m); const q = [0, 1, 2].map((c) => m.slice(c * 4, c * 4 + 4).map((x) => x / b[c * 5])), t = [0, 1, 2, 3].map((r) => m[12 + r] - q[0][r] * b[12] - q[1][r] * b[13] - q[2][r] * b[14]); B.setElement(i, [...q[0], ...q[1], ...q[2], ...t]); } console.log('ohne Rucksack', keep.length / 3);
}
await doc.transform(weld()); for (const m of R.listMeshes()) for (const p of m.listPrimitives()) simplifyPrimitive(p, { simplifier: MeshoptSimplifier, ratio: .02, error, lockBorder: false });
await doc.transform(dedup({ propertyTypes: [PropertyType.ACCESSOR] }), prune({ keepLeaves: true, keepAttributes: true }), meshopt({ encoder: MeshoptEncoder, level: 'medium', quantizePosition: 16, quantizeNormal: 10, quantizeTexcoord: 14, quantizeWeight: 8 }));
await io.write(O + 'astronaut_seat.glb', doc); console.log(JSON.stringify(count()), (fs.statSync(O + 'astronaut_seat.glb').size / 1024).toFixed(0) + ' KB');
